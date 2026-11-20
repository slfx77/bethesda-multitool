using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds;

/// <summary>
///     The top view of a world scene (textured 2D maps design, sections 0 and 3.1): the up-facing front of every surface of
///     the very scene document the 3D view draws, its models lowered with the 3D view's own Shared Core policy, collected
///     into an immutable <see cref="TopDownSurfaceSet" /> that every adapter's 2D map renders through
///     <see cref="TopDownRasterizer" />.
/// </summary>
/// <remarks>
///     <para>
///         Per instance of the scene (<see cref="WorldSceneDocument.Instances" />), in order: the model is loaded through the
///         adapter's own read (never the scene's content provider, whose loads wait on the same gate a map build may hold),
///         lowered exactly as the composer lowers it, <c>WorldSceneLayerLowering.Lower</c> with the hidden sets and then
///         <c>WorldSceneSourceLowering.Lower</c>, without point sampling (<see cref="Lower" />), and walked by
///         <see cref="TopDownSurfaceBuilder" /> at the instance's transform. A model that fails to load or lower leaves the
///         set without that instance and a census entry with the reason, so the map still opens.
///     </para>
///     <para>
///         <see cref="WorldSceneDocument.Billboards" /> and <see cref="WorldSceneDocument.ChunkSource" /> are not read:
///         no classic adapter streams chunks, and billboards are markers on a map. A billboard node inside a model is
///         skipped, unless the adapter lays it flat (<see cref="TopDownBuildOptions.LayBillboard" />: Daggerfall's
///         flats, drawn as their sprites, <c>DaggerfallTopViewFlats</c>).
///     </para>
/// </remarks>
internal static class WorldTopDown
{
    /// <summary>Builds a scene's surface set (see the type remarks).</summary>
    /// <param name="scene">The scene document; its frame is the map's.</param>
    /// <param name="loadModel">The adapter's model read, by the instance's model key; null for a key it cannot read.</param>
    /// <param name="options">The adapter's options; their hidden sets include the top view's own.</param>
    /// <param name="cancellationToken">Cancels the build.</param>
    /// <returns>The surface set.</returns>
    public static async Task<TopDownSurfaceSet> BuildAsync(WorldSceneDocument scene,
        Func<string, CancellationToken, ValueTask<ModelDocument?>> loadModel, TopDownBuildOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(loadModel);
        ArgumentNullException.ThrowIfNull(options);
        var builder = new TopDownSurfaceBuilder(TopDownProjection.FromCoordinates(scene.Coordinates, scene.WorldUp),
            options);
        var lowered = new Dictionary<string, (ModelDocument? Document, string? Reason)>(StringComparer.Ordinal);
        foreach (var instance in scene.Instances)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!lowered.TryGetValue(instance.ModelKey, out var model))
            {
                model = await LoadAsync(instance.ModelKey, loadModel, options, cancellationToken).ConfigureAwait(false);
                lowered.Add(instance.ModelKey, model);
            }

            if (model.Document is { } document)
            {
                builder.Add(document, instance.Transform, cancellationToken);
            }
            else
            {
                builder.Fail(instance.ModelKey, model.Reason ?? "the model is unavailable");
            }
        }

        return builder.Build(cancellationToken);
    }

    /// <summary>
    ///     Lowers a model as the 3D view's composer lowers it, without point sampling: its layer sets by the world view's
    ///     policy with <paramref name="hiddenSets" /> turned off, then its source forms.
    /// </summary>
    /// <param name="document">The model.</param>
    /// <param name="modelKey">Its key, for messages.</param>
    /// <param name="hiddenSets">The layer sets turned off.</param>
    /// <param name="cancellationToken">Cancels the lowering.</param>
    /// <returns>The lowered document.</returns>
    /// <exception cref="InvalidDataException">A layer-set member is outside the model's node domain.</exception>
    /// <exception cref="NotSupportedException">The model carries a source form the lowering refuses.</exception>
    public static ModelDocument Lower(ModelDocument document, string? modelKey, IReadOnlySet<string> hiddenSets,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(hiddenSets);
        var layers = WorldSceneLayerLowering.Lower(document, modelKey, hiddenSets, cancellationToken);
        return WorldSceneSourceLowering.Lower(layers.Document, modelKey, cancellationToken).Document;
    }

    private static async Task<(ModelDocument? Document, string? Reason)> LoadAsync(string modelKey,
        Func<string, CancellationToken, ValueTask<ModelDocument?>> loadModel, TopDownBuildOptions options,
        CancellationToken cancellationToken)
    {
        try
        {
            var document = await loadModel(modelKey, cancellationToken).ConfigureAwait(false);
            return document is null
                ? (null, "the adapter has no model for this key")
                : (Lower(document, modelKey, options.HiddenLayerSets, cancellationToken), null);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or NotSupportedException
                                          or UnauthorizedAccessException or InvalidOperationException
                                          or ArgumentException)
        {
            return (null, error.Message);
        }
    }
}
