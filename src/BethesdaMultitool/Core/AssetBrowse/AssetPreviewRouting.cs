using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Utils;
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
///         A file that opens in the Map Viewer is not rendered here (assets preview rework D2, and outside an installed
///         game the owner's rule of 2026-10-27): with any target, a world entry or a file the classic 2D pane opens, a node
///         that would show nothing or go to the probes shows the map card instead. Its own picture, sound, movie or sky
///         keeps its preview, and a file the 2D pane could not open has no target, so the probes still decide it. Outside
///         an installed game an Arena .MIF level or .RMD wilderness block keeps the probes, which build its 3D view
///         (<see cref="KeepsArenaLevelPreview" />, the owner's decision of 2026-10-28), and shows the card only when they
///         decline it (<see cref="WhenProbesDecline" />).
///     </para>
///     <para>
///         A Daggerfall quest's .QBN or .QRC is its quest page (<see cref="AssetPreviewSurface.Quest" />, decided by
///         <see cref="DaggerfallQuestPreviewSource.IsCandidate" /> from the name and the source's profile): one
///         byte-free Daggerfall route before the Text fallback, so the same extensions in any other source still show
///         nothing, and before the map card, as the file's own preview.
///     </para>
///     <para>
///         A Fallout <c>.MSG</c> message file is its table (<see cref="AssetPreviewSurface.Messages" />) and a Fallout
///         <c>.INT</c> script its statement listing (<see cref="AssetPreviewSurface.ScriptListing" />), decided by
///         <see cref="FalloutMessagePreviewSource.IsCandidate" /> and <see cref="FalloutScriptPreviewSource.IsCandidate" />
///         from the name and the source's profile (a Fallout or Fallout 2 install, or a source opened without a classic
///         profile, whose surface decides after its read): two more byte-free routes beside the quest's, so another
///         game's install keeps its routes for the same extensions.
///     </para>
///     <para>
///         A compiled Papyrus script (<c>.pex</c>) is its source text (<see cref="AssetPreviewSurface.Papyrus" />, decided
///         by <see cref="AssetPapyrusPreviewSource.IsCandidate" /> from the name alone), after the Fallout routes and before
///         the kind switch, so it is never sent to the mesh and level probes.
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

        if (AssetThumbnailSource.IsPicture(node) || AssetImageDecoding.IsMorrowindXboxMap(node))
        {
            return AssetPreviewSurface.Image;
        }

        // A Daggerfall quest file is its quest page; the same extensions elsewhere keep the Text fallback below.
        if (DaggerfallQuestPreviewSource.IsCandidate(snapshot, node))
        {
            return AssetPreviewSurface.Quest;
        }

        // Fallout message tables and both games' script listings precede the fallback for text assets.
        if (FalloutMessagePreviewSource.IsCandidate(snapshot, node))
        {
            return AssetPreviewSurface.Messages;
        }

        if (FalloutScriptPreviewSource.IsCandidate(snapshot, node) ||
            (snapshot?.Source is BethesdaBrowseSource { Session.Profile.Game: BethesdaGame.OblivionMobile } &&
             node.Kind == AssetNodeKind.Text && FalloutMessagePreviewSource.HasExtension(node, ".scr")))
        {
            return AssetPreviewSurface.ScriptListing;
        }

        // A compiled Papyrus script is its source text; it is a Raw file to the tree, so it never reaches the probes.
        if (AssetPapyrusPreviewSource.IsCandidate(node))
        {
            return AssetPreviewSurface.Papyrus;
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

        // A map the Map Viewer opens (a BoS level's .DDF or .CLP, an Arena .MIF, Daggerfall's MAPS.BSA, outside an
        // installed game a file the classic 2D pane opens) shows its card; every surface above is its own preview. The
        // one exception: outside an installed game an Arena level keeps the probes, which build its 3D view.
        return mapTarget is null || KeepsArenaLevelPreview(node, mapTarget) ? surface : AssetPreviewSurface.MapCard;
    }

    /// <summary>
    ///     Whether a file the Map Viewer opens keeps its probes' preview instead of the map card: an Arena <c>.MIF</c>
    ///     level or <c>.RMD</c> wilderness block of a source opened outside an installed game (a
    ///     <see cref="AssetMapTargetKind.Classic2D" /> target), whose 3D level the Assets pane is the only place to show
    ///     there (the owner's decision of 2026-10-28). Decided by name, without a read. Inside an installed game the same
    ///     file is a world entry, which is a card. A file the probes then decline shows the card after all
    ///     (<see cref="WhenProbesDecline" />): a raw city-quarter <c>.RMD</c>, which has no 3D view, is told apart only
    ///     by its bytes.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="mapTarget">Its Map Viewer target, or null for none.</param>
    /// <returns>True for an Arena level with a <see cref="AssetMapTargetKind.Classic2D" /> target.</returns>
    /// <exception cref="ArgumentNullException">The node is null.</exception>
    internal static bool KeepsArenaLevelPreview(AssetNode node, AssetMapTarget? mapTarget)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (mapTarget is not { Kind: AssetMapTargetKind.Classic2D } ||
            node.Kind is AssetNodeKind.Folder or AssetNodeKind.Actor)
        {
            return false;
        }

        var extension = Path.GetExtension(EnginePath.FileName(node.Name));
        return extension.Equals(".MIF", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".RMD", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     What a file routed to <see cref="AssetPreviewSurface.ContentProbe" /> shows once the probes decline it: the map
    ///     card for an Arena level kept for its 3D view (<see cref="KeepsArenaLevelPreview" />) that the probes do not
    ///     build, such as a raw city-quarter <c>.RMD</c>, as every other file the Map Viewer opens does; else nothing.
    /// </summary>
    /// <param name="node">The node the probes declined.</param>
    /// <param name="mapTarget">Its Map Viewer target, or null for none.</param>
    /// <returns><see cref="AssetPreviewSurface.MapCard" /> or <see cref="AssetPreviewSurface.None" />.</returns>
    /// <exception cref="ArgumentNullException">The node is null.</exception>
    internal static AssetPreviewSurface WhenProbesDecline(AssetNode node, AssetMapTarget? mapTarget)
    {
        return KeepsArenaLevelPreview(node, mapTarget) ? AssetPreviewSurface.MapCard : AssetPreviewSurface.None;
    }

    /// <summary>
    ///     Whether the status row's compact Open in Map Viewer button stands: only for an Arena level kept for its 3D
    ///     preview (<see cref="KeepsArenaLevelPreview" />) while it has a target, and never beside the map card, whose own
    ///     button does the same.
    /// </summary>
    /// <param name="node">The previewed node.</param>
    /// <param name="mapTarget">Its Map Viewer target, or null for none.</param>
    /// <param name="mapCardShown">Whether the pane shows the map card.</param>
    /// <returns>True when the compact button shows.</returns>
    internal static bool ShowsCompactButton(AssetNode node, AssetMapTarget? mapTarget, bool mapCardShown)
    {
        return !mapCardShown && KeepsArenaLevelPreview(node, mapTarget);
    }

    /// <summary>
    ///     The surface of the previewed node once its target was resolved again (a catalog arrived, the Maps route
    ///     changed, a 2D load finished): <see cref="Select" />, except that a node whose probes already declined it is
    ///     judged as they left it (<see cref="WhenProbesDecline" />: the card while it has a target, else nothing) and never
    ///     goes to the probes again.
    /// </summary>
    /// <param name="snapshot">The current source opening, or null when no source is attached.</param>
    /// <param name="node">The previewed node.</param>
    /// <param name="nativeDocumentAvailable">Whether the pane's native document preview is attached.</param>
    /// <param name="mapTarget">The node's new Map Viewer target, or null for none.</param>
    /// <param name="probesDeclined">Whether the probes declined the node since it was selected.</param>
    /// <returns>The surface the node now has.</returns>
    /// <exception cref="ArgumentNullException">The node is null.</exception>
    internal static AssetPreviewSurface AfterReresolve(BrowserSnapshot? snapshot, AssetNode node,
        bool nativeDocumentAvailable, AssetMapTarget? mapTarget, bool probesDeclined)
    {
        var surface = Select(snapshot, node, nativeDocumentAvailable, mapTarget);
        return probesDeclined && surface == AssetPreviewSurface.ContentProbe ? WhenProbesDecline(node, mapTarget) : surface;
    }

    /// <summary>
    ///     Whether the pane must route the previewed node again after <see cref="AfterReresolve" />: when the card appears
    ///     or leaves, except for a node whose probes already declined it, which moves between the card and the no-preview
    ///     line in place, so that it is neither read nor probed a second time.
    /// </summary>
    /// <param name="surface">The node's surface from <see cref="AfterReresolve" />.</param>
    /// <param name="mapCardShown">Whether the pane shows the map card now.</param>
    /// <param name="probesDeclined">Whether the probes declined the node since it was selected.</param>
    /// <returns>True when the pane routes the node again.</returns>
    internal static bool RoutesAgain(AssetPreviewSurface surface, bool mapCardShown, bool probesDeclined)
    {
        if (probesDeclined && surface is AssetPreviewSurface.MapCard or AssetPreviewSurface.None)
        {
            return false;
        }

        return (surface == AssetPreviewSurface.MapCard) != mapCardShown;
    }
}
