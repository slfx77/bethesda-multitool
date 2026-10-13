using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Decides, once per selection and without reading a byte, which preview surface a node goes to.
///     <para>
///         Every predicate consulted here is byte-free. The one thing a name cannot settle is a mesh or
///         level: Daggerfall's ARCH3D records are named by object id with no extension and classify as
///         <see cref="AssetNodeKind.Raw" />, so those fall to <see cref="AssetPreviewSurface.ContentProbe" />
///         and the caller asks the mesh and level probes, which read the file head, last. A Brotherhood of Steel level is
///         routed by its name pair (a <c>.DDF</c> and a <c>.CLP</c> of one stem in one directory), which reads no byte either.
///     </para>
/// </summary>
internal static class AssetPreviewRouting
{
    /// <summary>Routes a node by its kind, name and source opening; first match wins.</summary>
    /// <param name="snapshot">The current source opening, or null when no source is attached.</param>
    /// <param name="node">The selected tree node.</param>
    /// <param name="nativeDocumentAvailable">
    ///     Whether the pane's native document preview is attached; it presents Shadowkey's pack slots and Brotherhood of
    ///     Steel levels, so without it neither is routed and both fall to the probes or to no preview.
    /// </param>
    /// <returns>The surface to show; <see cref="AssetPreviewSurface.ContentProbe" /> means "ask the probes".</returns>
    internal static AssetPreviewSurface Select(BrowserSnapshot? snapshot, AssetNode node, bool nativeDocumentAvailable)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Kind == AssetNodeKind.Folder)
        {
            return AssetPreviewSurface.None;
        }

        // An actor's name is a display name, never a file name, so no name rule below may claim it.
        if (node.Kind == AssetNodeKind.Actor)
        {
            return AssetPreviewSurface.Actor;
        }

        if (nativeDocumentAvailable && ShadowkeyPackPreviewSource.IsCandidate(node))
        {
            return AssetPreviewSurface.ShadowkeyPack;
        }

        // A BoS level's .DDF (a Raw leaf) and its level .CLP (an Archive leaf) by the name pair in their directory; the
        // preview reads the content (one level record whose world is a section of the clump) and states a decline there.
        if (nativeDocumentAvailable && BosLevelPreviewSource.IsCandidate(node))
        {
            return AssetPreviewSurface.BosLevel;
        }

        if (ClassicVideoRouting.Select(snapshot, node) == ClassicVideoRoute.Native)
        {
            return AssetPreviewSurface.NativeVideo;
        }

        if (AssetAudioSource.CanPlay(node))
        {
            return AssetPreviewSurface.Audio;
        }

        // Sky before Image: SKY*.DAT classifies as a Sprite, and the backdrop is the better view of it.
        if (ClassicSkySource.IsSky(node))
        {
            return AssetPreviewSurface.Sky;
        }

        if (AssetThumbnailSource.IsPicture(node))
        {
            return AssetPreviewSurface.Image;
        }

        return node.Kind switch
        {
            // Archives, plugins, text and saves have no preview; a sound or movie this build does not
            // play is not going to turn out to be a mesh either.
            AssetNodeKind.Archive or AssetNodeKind.Plugin or AssetNodeKind.Text or AssetNodeKind.Save
                or AssetNodeKind.Audio or AssetNodeKind.Video => AssetPreviewSurface.None,
            // Model, Map, Raw (the extension-less Daggerfall meshes, a BoS .DDF without the native preview) and
            // models.huge without the native preview.
            _ => AssetPreviewSurface.ContentProbe
        };
    }
}
