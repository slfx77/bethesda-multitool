using System.Security.Cryptography;
using System.Text;
using Slfx77.Multitool.Core.Caching;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Worlds;
using Slfx77.Multitool.WinUI.Direct3D12.Scenes;
using Slfx77.Multitool.WinUI.Images;
using Slfx77.Multitool.WinUI.Worlds;

namespace BethesdaMultitool;

/// <summary>Renders PSP catalog maps from the existing source-start camera through the application's single cache.</summary>
/// <remarks>
///     Borrows one exact source; the Maps pane awaits host thumbnail retirement before releasing it. The producer
///     serializes native capture and retains failed retirement for retry. This does not construct actor portraits or
///     independent object tiles: embedded skinned placements remain the source renderer's stored bind-pose geometry.
///     The capture request is framed by the source's framing scene (<see cref="ClassicWorldSource.LoadSceneFramingAsync" />,
///     which for Oblivion PSP reads no geometry), and the full scene loads only inside the producer's acquisition, on a
///     cache miss, so a gallery of stored tiles decodes no zone (psp-map-and-picking design review M-1).
/// </remarks>
internal sealed class ClassicWorldThumbnailProvider(ClassicWorldSource source) : IWorldCatalogThumbnailProvider
{
    private readonly ClassicWorldSource _source = source ?? throw new ArgumentNullException(nameof(source));
    private readonly NativeSceneThumbnailProducer _producer = new(ApplicationThumbnailStorage.Thumbnails);

    /// <inheritdoc />
    public DocumentText Description => DocumentText.Resource("World.Catalog.StartView");

    /// <inheritdoc />
    public bool CanRender(WorldEntry entry) => _source.Profile.Game == BethesdaGame.OblivionPsp &&
        entry.HasScene3D && entry.SourceGeneration == _source.CurrentGeneration;

    /// <inheritdoc />
    public async ValueTask<ThumbnailContent?> RenderAsync(WorldEntry entry, int pixels, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!CanRender(entry)) return null;
        var key = await _source.GetThumbnailKeyAsync(entry, cancellationToken).ConfigureAwait(false);
        if (key is null)
            return ThumbnailContent.Declined(DocumentText.Resource("World.Catalog.ThumbnailUnavailable"));
        var framing = await _source.LoadSceneFramingAsync(entry, cancellationToken).ConfigureAwait(false);
        if (framing is null)
            return ThumbnailContent.Declined(DocumentText.Resource("World.Catalog.ThumbnailUnavailable"));
        RequireEntry(framing, entry);

        var request = ClassicWorldNativeCapture.CreateThumbnailRequest(framing.Document, pixels);
        var image = await _producer.GetAsync(RecipeKey(key), async token =>
        {
            var presentation = await _source.LoadSceneAsync(entry, token).ConfigureAwait(false) ??
                throw new InvalidDataException("The world source returned no scene for an entry it framed.");
            RequireEntry(presentation, entry);
            var model = await ClassicWorldNativeCapture.ComposeThumbnailAsync(presentation,
                _source.HiddenLayerSets, token).ConfigureAwait(false);
            return await NativeOffscreenCapture.AdoptInSourceCoordinatesAsync(model, null)
                .ConfigureAwait(false);
        }, request, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return new ThumbnailContent(image);
    }

    /// <summary>Refuses a scene the source returned for another entry or generation.</summary>
    private static void RequireEntry(WorldScenePresentation presentation, WorldEntry entry)
    {
        if (!string.Equals(presentation.Entry.Id, entry.Id, StringComparison.Ordinal) ||
            presentation.Entry.SourceGeneration != entry.SourceGeneration)
            throw new InvalidDataException("The world source returned the scene of another entry.");
    }

    /// <summary>Completes source identity with this composition recipe; Shared adds the exact capture state and pixels.</summary>
    private ThumbnailCacheKey RecipeKey(ThumbnailCacheKey dependencies)
    {
        using var hash = SHA256.Create();
        using var stream = new CryptoStream(Stream.Null, hash, CryptoStreamMode.Write);
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write("bmt/psp-map-start/native/v1");
        writer.Write(dependencies.Digest);
        var layers = _source.HiddenLayerSets.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        writer.Write(layers.Length);
        foreach (var layer in layers) writer.Write(layer);
        writer.Flush();
        stream.FlushFinalBlock();
        return new ThumbnailCacheKey(hash.Hash!);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync() => _producer.DisposeAsync();
}
