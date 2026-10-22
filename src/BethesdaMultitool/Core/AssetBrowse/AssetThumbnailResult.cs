using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Everything one gallery decode hands its tile: the fitted picture, what the asset is, a movie's browse
///     metadata, and, when there is no picture for a reason more specific than "no preview", that reason, or beside a
///     picture that is not exact, its label.
/// </summary>
/// <param name="Thumbnail">The fitted RGBA picture, or null when none was produced.</param>
/// <param name="ImageInfo">
///     The asset's stored size and frame count for the caption. A movie that opened but whose poster frame did not
///     decode still carries it.
/// </param>
/// <param name="Media">A movie's duration, track counts and size, or null for a picture or a movie never opened.</param>
/// <param name="Diagnostic">
///     Without a picture: why there is none, when the gallery should say so specifically (a decline, a failed conversion).
///     Beside a picture: its approximation label (an Xbox 360 DDX whose base level the DDX gate does not pass), which the
///     tile's tooltip and accessibility help text carry. Null otherwise.
/// </param>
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
    ///     True when the producer chose not to draw the asset, with <see cref="Diagnostic" /> as its reason: a movie above
    ///     the poster ceiling, one the player's strict decoder declines, or a Bink 2 movie (this build has no decoder for
    ///     it); a texture this build has no exact reader for (Oblivion's Xbox 360 XDDO and XDDC, an Xbox 360 DDX format
    ///     byte DDXConv does not map exactly). The gallery then keeps the tile's declined glyph (a movie its film, a picture
    ///     its own declined glyph, <see cref="AssetKindGlyphs.DeclinedFor" />) and shows the reason, where an asset that
    ///     would not decode shows the failure marker.
    /// </summary>
    internal bool Declined { get; init; }
}
