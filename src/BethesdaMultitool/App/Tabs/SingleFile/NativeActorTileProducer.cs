using System.Diagnostics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool;

/// <summary>Draws complete source-bound actors through the live renderer on a fixed capture thread.</summary>
/// <remarks>
/// The route retains the actor service until every draw returns. Prepared scenes own geometry and generated textures;
/// the native session independently owns texture-source leases from the captured source plan until native retirement.
/// Each uncached draw creates and retires its own graphics context. The fixed capture thread also retries any failed
/// retirement; its disposal must succeed after route drain and before the gallery releases the actor service.
/// Qualified humanoids receive a camera-only portrait; creatures and unresolved rigs retain the full frame.
/// No eye gaze or Skyrim idle is synthesized.
/// </remarks>
internal sealed class NativeActorTileProducer : IActorTileProducer, IAsyncDisposable
{
    private readonly NpcBrowserService _service;
    private readonly ActorNativeCaptureWorker _worker;

    /// <summary>Borrows the exact service already retained by the gallery route and its foreground-priority scheduler.</summary>
    internal NativeActorTileProducer(NpcBrowserService service, ActorThumbnailRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(service);
        if (recipe.Renderer != ActorThumbnailRecipe.NativeFullActorRenderer ||
            recipe.Revision != ActorThumbnailRecipe.NativeFullActorRevision || recipe.HeadOnly ||
            recipe.NoEquip || recipe.NoWeapon || recipe.Azimuth != 45f || recipe.Elevation != 0f ||
            recipe.PreviewPlayerLevel is not null || recipe.CellPixels > 4096)
        {
            throw new ArgumentException("Native actor tiles require the complete initial-pose actor recipe.", nameof(recipe));
        }
        _service = service;
        Recipe = recipe;
        _worker = new ActorNativeCaptureWorker(RenderCore, NpcNativeCapture12.RetryRetirementOnCurrentThread);
    }

    /// <inheritdoc />
    public ActorThumbnailRecipe Recipe { get; }

    /// <inheritdoc />
    public ActorTileResult Render(NpcListItem actor, CancellationToken cancellationToken)
    {
        return _worker.Render(actor, cancellationToken);
    }

    /// <summary>Drains and retires the fixed capture owner; failed native cleanup remains retryable there.</summary>
    public ValueTask DisposeAsync() => _worker.DisposeAsync();

    private ActorTileResult RenderCore(NpcListItem actor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        cancellationToken.ThrowIfCancellationRequested();
        var started = Stopwatch.GetTimestamp();
        var scene = actor.IsCreature
            ? _service.BuildCreatureViewerScene(actor.FormId, cancellationToken: cancellationToken)
            : _service.BuildViewerScene(actor.FormId, new NpcCompositionOptions
            {
                HeadOnly = false,
                IncludeEquipment = true,
                IncludeWeapon = true,
                BindPose = false
            }, cancellationToken: cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (scene is null)
        {
            return ActorTileResult.Declined(actor.IsCreature
                ? NpcSpriteActorTileProducer.NoCreatureGeometryReason
                : NpcSpriteActorTileProducer.NoGeometryReason);
        }
        // Existing composition applies authored KF poses where supported and explicitly keeps Skyrim in bind pose.
        var sprite = NpcNativeCapture12.CapturePrepared(scene, Recipe.CellPixels, portrait: true, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        Logger.Instance.Info("[ActorGallery] native full-actor tile formId=0x{0:X8}, size={1}, elapsedMs={2:F1}, independent context retired.",
            actor.FormId, Recipe.CellPixels, Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        return ActorTileResult.Drawn(new DecodedImage(sprite.Width, sprite.Height, sprite.Pixels));
    }
}
