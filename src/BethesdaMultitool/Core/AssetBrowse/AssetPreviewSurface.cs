namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>The preview-pane surface a selected browser node is routed to by <see cref="AssetPreviewRouting" />.</summary>
internal enum AssetPreviewSurface
{
    /// <summary>Nothing to show: the placeholder and a "no preview" status.</summary>
    None,

    /// <summary>A texture or sprite, decoded at full size for the image preview control.</summary>
    Image,

    /// <summary>A Daggerfall sky set, shown as its backdrop frame.</summary>
    Sky,

    /// <summary>Shadowkey's models.huge, its slots shown through the native document preview.</summary>
    ShadowkeyPack,

    /// <summary>
    ///     A file that opens in the Map Viewer (any <see cref="AssetMapTarget" />: a world catalog entry, or outside an
    ///     installed game a file the classic 2D map pane opens) and has no picture, sound or movie of its own: a card naming
    ///     it with the Open in Map Viewer command, instead of any render. Nothing is read for it. The one exception: outside
    ///     an installed game an Arena level keeps its 3D preview (<see cref="AssetPreviewRouting.KeepsArenaLevelPreview" />).
    /// </summary>
    MapCard,

    /// <summary>A movie leaf of a source opening (FLC/CEL, VID, Smacker, Bink or Interplay MVE), played through the native
    /// media preview; a strict decline states its reason there.</summary>
    NativeVideo,

    /// <summary>A playable sound, handed to the native audio panel.</summary>
    Audio,

    /// <summary>Not settled by name: ask the mesh and level probes, which read the file head.</summary>
    ContentProbe,

    /// <summary>
    ///     A plugin's actor (plan slice A9), composed through the Actors tab's viewer route into the 3D viewer, with the
    ///     tab's display options.
    /// </summary>
    Actor,

    /// <summary>
    ///     A Daggerfall quest's .QBN or .QRC in a Daggerfall-profiled source opening
    ///     (<see cref="DaggerfallQuestPreviewSource.IsCandidate" />): the quest page, prepared from both halves through
    ///     the source's own file system. A same-extension file of any other source keeps the Text fallback.
    /// </summary>
    Quest,

    /// <summary>
    ///     A Fallout <c>.MSG</c> message file of a Fallout install or of a source opened without a classic profile
    ///     (<see cref="FalloutMessagePreviewSource.IsCandidate" />): a table of its entries with a filter.
    /// </summary>
    Messages,

    /// <summary>
    ///     A Fallout compiled script (<c>.INT</c>) of a Fallout install or of a source opened without a classic profile
    ///     (<see cref="FalloutScriptPreviewSource.IsCandidate" />): its statement listing, written with the game of the
    ///     install the source is or lies in; a Fallout script with no install around it says that the file does not
    ///     say its game.
    /// </summary>
    ScriptListing,

    /// <summary>
    ///     A compiled Papyrus script (<c>.pex</c>) of any source (<see cref="AssetPapyrusPreviewSource.IsCandidate" />): its
    ///     source text, read through the Papyrus view the Data tab uses, with the full view one button away.
    /// </summary>
    Papyrus
}
