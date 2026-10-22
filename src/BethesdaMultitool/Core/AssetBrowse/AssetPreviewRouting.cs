using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     Decides, once per selection and without reading a byte, which preview surface a node goes to.
///     <para>
///         Every predicate consulted here is byte-free. The one thing a name cannot settle is a mesh or
///         level: Daggerfall's ARCH3D records are named by object id with no extension and classify as
///         <see cref="AssetNodeKind.Model" /> by the tree's content sniff (<see cref="AssetNodeKind.Raw" /> in a
///         tree built without it), so those fall to <see cref="AssetPreviewSurface.ContentProbe" />
///         and the caller asks the mesh and level probes, which read the file head, last.
///     </para>
///     <para>
///         A file that opens an entry of the Map Viewer is not rendered here (assets preview rework D2): with a
///         <see cref="AssetMapTargetKind.WorldEntry" /> target, a node that would show nothing or go to the probes shows
///         the map card instead. Its own picture, sound, movie or sky keeps its preview, and a
///         <see cref="AssetMapTargetKind.Classic2D" /> target (no world adapter) keeps the probes' render.
///     </para>
///     <para>
///         A Daggerfall quest's .QBN or .QRC is its quest page (<see cref="AssetPreviewSurface.Quest" />, decided by
///         <see cref="DaggerfallQuestPreviewSource.IsCandidate" /> from the name and the source's profile): one
///         byte-free Daggerfall route before the Text fallback, so the same extensions in any other source still show
///         nothing, and before the map card, as the file's own preview.
///     </para>
/// </summary>
internal static class AssetPreviewRouting
{
    /// <summary>Routes a node by its kind, name and source opening; first match wins.</summary>
    /// <param name="snapshot">The current source opening, or null when no source is attached.</param>
    /// <param name="node">The selected tree node.</param>
    /// <param name="nativeDocumentAvailable">
    ///     Whether the pane's native document preview is attached; it presents Shadowkey's pack slots, so without it a pack
    ///     falls to the probes.
    /// </param>
    /// <param name="mapTarget">The node's Map Viewer target (<see cref="AssetMapTarget.Resolve" />), or null for none.</param>
    /// <returns>The surface to show; <see cref="AssetPreviewSurface.ContentProbe" /> means "ask the probes".</returns>
    internal static AssetPreviewSurface Select(BrowserSnapshot? snapshot, AssetNode node, bool nativeDocumentAvailable,
        AssetMapTarget? mapTarget = null)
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

        // A Daggerfall quest file is its quest page; the same extensions elsewhere keep the Text fallback below.
        if (DaggerfallQuestPreviewSource.IsCandidate(snapshot, node))
        {
            return AssetPreviewSurface.Quest;
        }

        var surface = node.Kind switch
        {
            // Archives, plugins, text and saves have no preview; a sound or movie this build does not
            // play is not going to turn out to be a mesh either.
            AssetNodeKind.Archive or AssetNodeKind.Plugin or AssetNodeKind.Text or AssetNodeKind.Save
                or AssetNodeKind.Audio or AssetNodeKind.Video => AssetPreviewSurface.None,
            // Model and Map (the extension-less Daggerfall meshes included), Raw, and models.huge without the native
            // preview.
            _ => AssetPreviewSurface.ContentProbe
        };

        // A map the Map Viewer opens (a BoS level's .DDF or .CLP, an Arena .MIF, Daggerfall's MAPS.BSA) shows its card,
        // never a render here; every surface above is the file's own preview and wins.
        return mapTarget is { Kind: AssetMapTargetKind.WorldEntry } ? AssetPreviewSurface.MapCard : surface;
    }
}
