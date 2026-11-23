using Slfx77.Multitool.Core.Documents;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Turns an <see cref="AssetNode" /> into a gallery-sized RGBA thumbnail.
///     <para>
///         Decoding is <see cref="AssetImageDecoding" />'s, shared with the full-size preview, so the
///         tile and the preview pane cannot disagree on palettes or frames; this class only scales.
///     </para>
///     <para>
///         Multi-frame sources (a Daggerfall TEXTURE set, a six-direction FRM) thumbnail as their
///         FIRST frame. The gallery shows one cell per file, not per frame; the preview pane is
///         where every frame is reachable.
///     </para>
///     <para>
///         A movie thumbnails as its poster: the frame its player shows at Shared's default poster
///         position, through <see cref="VideoPosterProducer" /> and the player's own decoders. A movie
///         this build has no decoder for (Bink 2) is declined with its reason, without a read.
///     </para>
/// </summary>
internal static class AssetThumbnailSource
{
    /// <summary>The localization key of the reason a Bink 2 movie has no poster.</summary>
    internal const string Bink2DeclinedKey = "AssetGallery_Bink2NoDecoder";

    /// <summary>The localization key of the preview pane's reason a Bink 2 movie has no preview; its argument is the name.</summary>
    internal const string Bink2PreviewKey = "AssetPreview_Bink2NoDecoder";

    /// <summary>
    ///     Kinds whose stored pixels are a picture: textures and sprites. The image decoders and the image
    ///     preview surface take exactly these; a movie's poster is a thumbnail, not an image preview.
    /// </summary>
    public static bool IsPicture(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Kind is AssetNodeKind.Texture or AssetNodeKind.Sprite;
    }

    /// <summary>
    ///     Kinds this class can produce a thumbnail for: every picture, and every movie this build plays (its
    ///     poster frame). A movie it lists but cannot decode (<see cref="IsUndecodableMovie" />) is admitted too, so its
    ///     tile states the reason. Anything else gets an icon, not a thumbnail.
    /// </summary>
    public static bool CanRender(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return IsPicture(node) || AssetVideoPosterSource.CanRender(node) || IsUndecodableMovie(node);
    }

    /// <summary>
    ///     True for a movie this build lists but has no decoder for, judged by kind and name without reading a byte: a
    ///     Bink 2 movie (<c>.bk2</c>; 14 in Fallout 4 and 36 in Starfield, every one opening with <c>KB2</c>). Its tile is
    ///     declined with the reason (<see cref="Bink2DeclinedKey" />) where it showed a bare glyph.
    /// </summary>
    internal static bool IsUndecodableMovie(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Kind == AssetNodeKind.Video &&
               Path.GetExtension(node.Name).Equals(".bk2", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Decodes and scales one node to fit <paramref name="cellPixels" />, or returns null when the
    ///     node has no picture in it.
    ///     <para>
    ///         Returns null rather than throwing for a file this build cannot decode yet. A gallery
    ///         over a retail install will always contain formats a given milestone has not reached,
    ///         and one undecodable file must not take out the whole view.
    ///     </para>
    /// </summary>
    public static RgbaThumbnail? TryRender(
        AssetBrowseSession session, AssetNode node, int cellPixels, DdsThumbnailProducer? persistentDds = null,
        double deviceScale = 1, CancellationToken cancellationToken = default) =>
        TryRender(session, node, cellPixels, persistentDds, deviceScale, cancellationToken, out _);

    /// <summary>
    ///     Decodes and scales one node exactly as the shorter overload does, and also reports what was
    ///     decoded: the full first-frame size and the frame count, for a caption that describes the
    ///     asset rather than its thumbnail. <paramref name="imageInfo" /> is null when nothing could be
    ///     described; a DDS header or a movie that opened can be described even when no picture decodes.
    ///     A movie renders its poster without persistence; <see cref="Render" /> takes a persistent producer.
    /// </summary>
    public static RgbaThumbnail? TryRender(
        AssetBrowseSession session, AssetNode node, int cellPixels, DdsThumbnailProducer? persistentDds,
        double deviceScale, CancellationToken cancellationToken, out AssetImageInfo? imageInfo)
    {
        var result = Render(session, node, cellPixels, persistentDds, null, deviceScale, cancellationToken);
        imageInfo = result.ImageInfo;
        return result.Thumbnail;
    }

    /// <summary>
    ///     Decodes and scales one node and reports everything its gallery tile shows: the picture, the asset's
    ///     stored size and frame count, a movie's duration and tracks, and a specific reason when a movie has
    ///     no poster. Pictures decode exactly as <see cref="TryRender(AssetBrowseSession, AssetNode, int, DdsThumbnailProducer?, double, CancellationToken)" />
    ///     always has.
    /// </summary>
    /// <param name="session">The opened source the node belongs to.</param>
    /// <param name="node">Any node; one <see cref="CanRender" /> refuses yields <see cref="AssetThumbnailResult.None" />.</param>
    /// <param name="cellPixels">The maximum pixel edge passed to <see cref="ThumbnailScaler" />.</param>
    /// <param name="persistentDds">The persistent DDS/DDX producer, or null to decode every texture directly.</param>
    /// <param name="videoPosters">The persistent poster producer, or null to render posters without persistence.</param>
    /// <param name="deviceScale">The captured presentation scale; it is part of persistent identities only.</param>
    /// <param name="cancellationToken">Observed between steps; cancellation is never reported as a missing picture.</param>
    internal static AssetThumbnailResult Render(
        AssetBrowseSession session, AssetNode node, int cellPixels, DdsThumbnailProducer? persistentDds,
        VideoPosterProducer? videoPosters, double deviceScale, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(cellPixels);

        if (!CanRender(node))
        {
            return AssetThumbnailResult.None;
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (IsUndecodableMovie(node))
        {
            return new AssetThumbnailResult(null, null, null, DocumentText.Resource(Bink2DeclinedKey), false)
            {
                Declined = true
            };
        }

        if (!IsPicture(node))
        {
            return (videoPosters ?? VideoPosterProducer.Uncached)
                .TryRender(session, node, cellPixels, deviceScale, cancellationToken);
        }

        // A DDS or DDX by name, or a nameless texture the tree's content sniff named from its DDS head.
        if (AssetImageDecoding.TakesTextureDecode(node))
        {
            return (persistentDds ?? DdsThumbnailProducer.Uncached).Render(session, node, cellPixels, deviceScale, cancellationToken);
        }

        var decoded = AssetImageDecoding.TryDecode(session, node, cancellationToken: cancellationToken);
        if (decoded is not { Frames.Count: > 0 })
        {
            // A texture the shared decode declines or fails with a stated reason keeps that reason on this route too.
            return decoded is { Diagnostic: { } stated }
                ? new AssetThumbnailResult(null, null, null, stated, false) { Declined = decoded.Declined }
                : AssetThumbnailResult.None;
        }

        cancellationToken.ThrowIfCancellationRequested();
        var frames = decoded.Frames;
        var first = frames[0];
        var thumbnail = ThumbnailScaler.Fit(new RgbaThumbnail(first.Width, first.Height, first.Rgba), cellPixels);
        var approximation = decoded.ApproximationReason is { } reason
            ? DocumentText.Resource(AssetTextureDecoding.DdxApproximateKey, reason)
            : null;
        return new AssetThumbnailResult(thumbnail, new AssetImageInfo(first.Width, first.Height, frames.Count),
            null, approximation, false);
    }
}
