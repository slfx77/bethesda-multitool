namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Loads a picture node at full size through the shared <see cref="AssetImageDecoding" />
///     decoder. The gallery uses automatic palette routing; the preview can select an explicit
///     Arena screen palette without changing the gallery.
/// </summary>
internal static class AssetImagePreviewSource
{
    /// <summary>
    ///     The largest frame the pane will hold resident, in pixels: 4096 x 4096, or 64 MiB of RGBA
    ///     before the presenter's own premultiplied copy and bitmap. Larger frames are declined with
    ///     <c>AssetPreview_TooLarge</c> rather than decoded into three copies of a picture the pane
    ///     would downscale anyway.
    /// </summary>
    internal const long MaximumFramePixels = 16_777_216;

    /// <summary>The localization key of the decline a frame above <see cref="MaximumFramePixels" /> earns.</summary>
    internal const string TooLargeReasonKey = "AssetPreview_TooLarge";

    /// <summary>
    ///     Decodes every frame of <paramref name="node" /> at its stored size, or returns null when the
    ///     node is not a picture kind, has no bytes, or will not decode. A decodable asset with a frame
    ///     above <see cref="MaximumFramePixels" /> comes back declined, describing the asset's first frame
    ///     so the message can quote the size. A texture the shared decode declines or fails with a stated
    ///     reason comes back with no frames and that reason (<see cref="AssetImagePreview.Reason" />).
    /// </summary>
    /// <param name="session">The opened source the node belongs to.</param>
    /// <param name="node">The selected leaf.</param>
    /// <param name="cancellationToken">Checked before and after the decode; the decode itself is not interruptible.</param>
    /// <param name="arenaPaletteSource">An explicit Arena screen source, or null for automatic routing.</param>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken" /> was signaled.</exception>
    internal static AssetImagePreview? TryLoad(AssetBrowseSession session, AssetNode node, CancellationToken cancellationToken,
        string? arenaPaletteSource = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(node);
        cancellationToken.ThrowIfCancellationRequested();
        if (!AssetThumbnailSource.IsPicture(node))
        {
            return null;
        }

        var decoded = AssetImageDecoding.TryDecode(session, node, arenaPaletteSource,
            includePaletteChoices: true, cancellationToken: cancellationToken, includeMipLevels: true);
        cancellationToken.ThrowIfCancellationRequested();
        if (decoded is not { Frames.Count: > 0 })
        {
            // A texture the shared decode declines or fails with a stated reason says why here, as its tile does.
            return decoded is { Diagnostic: { } reason } ? AssetImagePreview.Unavailable(reason) : null;
        }

        var frames = decoded.Frames;
        var first = frames[0];
        var info = new AssetImageInfo(first.Width, first.Height, frames.Count);
        foreach (var frame in frames)
        {
            if ((long)frame.Width * frame.Height > MaximumFramePixels)
            {
                return AssetImagePreview.Declined(TooLargeReasonKey, info);
            }
        }

        return new AssetImagePreview(frames, info, null, decoded.PaletteSources, decoded.PaletteChoices)
        {
            IsMipChain = decoded.IsMipChain,
            MipChainReason = decoded.MipChainReason,
            ApproximationReason = decoded.ApproximationReason,
            Animation = decoded.Animation,
            TextureDraws = decoded.TextureDraws
        };
    }
}
