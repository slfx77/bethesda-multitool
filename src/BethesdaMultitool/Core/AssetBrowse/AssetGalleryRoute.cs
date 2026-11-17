namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Where the gallery serves a search or sort (<see cref="AssetGalleryRequest.Route" />).</summary>
internal enum AssetGalleryRoute
{
    /// <summary>On the UI thread, as before ordering left it: a small listing, or nothing to search or order.</summary>
    Here,

    /// <summary>Off the UI thread, through a request.</summary>
    Request,

    /// <summary>Nothing to do: the published order answers the same state; a running request is dropped.</summary>
    Unchanged
}
