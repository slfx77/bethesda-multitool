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
    ///     A Fallout: Brotherhood of Steel level file or level clump by name (<see cref="BosLevelPreviewSource.IsCandidate" />),
    ///     read by the level scene reader and shown through the native document preview, or declined there with its reason.
    /// </summary>
    BosLevel,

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
    Actor
}
