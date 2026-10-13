using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Everything one gallery decode hands its tile: the fitted picture, what the asset is, a movie's browse
///     metadata, and, when there is no picture for a reason more specific than "no preview", that reason.
/// </summary>
/// <param name="Thumbnail">The fitted RGBA picture, or null when none was produced.</param>
/// <param name="ImageInfo">
///     The asset's stored size and frame count for the caption. A movie that opened but whose poster frame did not
///     decode still carries it.
/// </param>
/// <param name="Media">A movie's duration, track counts and size, or null for a picture or a movie never opened.</param>
/// <param name="Diagnostic">Why there is no picture when the gallery should say so specifically, or null.</param>
/// <param name="CacheHit">True only when the pixels came from persistent storage, for scoped diagnostics.</param>
internal sealed record AssetThumbnailResult(
    RgbaThumbnail? Thumbnail,
    AssetImageInfo? ImageInfo,
    MediaFileMetadata? Media,
    DocumentText? Diagnostic,
    bool CacheHit)
{
    /// <summary>No picture, no description and no specific reason: the gallery's ordinary "no preview".</summary>
    internal static AssetThumbnailResult None { get; } = new(null, null, null, null, false);

    /// <summary>
    ///     True when the producer chose not to draw the asset (a movie above the poster ceiling, or one the player's
    ///     strict decoder declines), with <see cref="Diagnostic" /> as its reason. The gallery then keeps the tile's own
    ///     glyph and shows the reason, where an asset that would not decode shows the failure marker.
    /// </summary>
    internal bool Declined { get; init; }
}
