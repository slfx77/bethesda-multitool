using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Media.Sprite;
using Slfx77.Multitool.Core.Documents;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     What the preview pane shows for a picture asset: every decoded frame at full size, the
///     description a caption quotes, or a decline reason when the asset was decodable but is not shown.
/// </summary>
/// <param name="Frames">Every frame in decoder order; empty when declined.</param>
/// <param name="Info">The first frame's stored size and the frame count; null when nothing was decoded.</param>
/// <param name="DeclineReasonKey">A localization key naming why the frames are withheld, or null when they are shown.</param>
/// <param name="PaletteSources">The actual palette source of each decoded frame, when applicable.</param>
/// <param name="PaletteChoices">Reachable Arena screen sources; null for other formats, empty for embedded/non-colour art.</param>
internal sealed record AssetImagePreview(IReadOnlyList<AssetImageFrame> Frames, AssetImageInfo? Info, string? DeclineReasonKey,
    IReadOnlyList<string>? PaletteSources = null, IReadOnlyList<string>? PaletteChoices = null)
{
    /// <summary>Whether each frame represents a stored texture level in descending resolution.</summary>
    internal bool IsMipChain { get; init; }
    internal string? MipChainReason { get; init; }

    /// <summary>Whether the frames are withheld; <see cref="DeclineReasonKey" /> then says why.</summary>
    internal bool IsDeclined => DeclineReasonKey is not null;

    /// <summary>
    ///     Why the shown picture's base level is not exact (an Xbox 360 DDX conversion whose level 0 the DDX gate does not
    ///     pass, in the gate's words), which the pane's status line states beside the size; null when it is exact.
    /// </summary>
    internal string? ApproximationReason { get; init; }

    /// <summary>
    ///     Why there is no picture, when the shared texture decode states it (the tile states the same text): an Oblivion
    ///     Xbox 360 texture or an Xbox 360 DDX format DDXConv does not map exactly, declined, or a DDX conversion that
    ///     failed. The pane shows it in place of its generic "no preview"; null otherwise.
    /// </summary>
    internal DocumentText? Reason { get; init; }

    /// <summary>What the preview plays (SpriteRenderPipeline's), or null.</summary>
    internal SpriteAnimation? Animation { get; init; }

    /// <summary>
    ///     How the game draws each frame of a Daggerfall TEXTURE.nnn, which the line under the palette panel states
    ///     (<see cref="SpriteIndexZeroText" />); null for every other picture.
    /// </summary>
    internal IReadOnlyList<DaggerfallTextureDraw>? TextureDraws { get; init; }

    /// <summary>A preview with no frames and a reason, optionally describing the asset that was declined.</summary>
    /// <param name="key">The localization key of the decline message.</param>
    /// <param name="info">The declined asset's description, when it was decoded far enough to have one.</param>
    internal static AssetImagePreview Declined(string key, AssetImageInfo? info = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return new AssetImagePreview(Array.Empty<AssetImageFrame>(), info, key);
    }

    /// <summary>A preview with no frames whose decode stated why there is no picture (<see cref="Reason" />).</summary>
    /// <param name="reason">The decode's stated reason.</param>
    internal static AssetImagePreview Unavailable(DocumentText reason)
    {
        ArgumentNullException.ThrowIfNull(reason);
        return new AssetImagePreview(Array.Empty<AssetImageFrame>(), null, null) { Reason = reason };
    }
}
