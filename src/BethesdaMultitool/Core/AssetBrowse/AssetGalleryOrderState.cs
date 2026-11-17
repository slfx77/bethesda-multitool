namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     What a gallery order answers: the listing (by reference: a scope change or a toggle makes a new one), the type
///     filter, the search text and the sort. The gallery remembers the state of the order it published, so a request
///     for the same state (a tree selection of another file in the same folder) starts no work
///     (<see cref="AssetGalleryRequest.Route" />).
/// </summary>
/// <param name="Listing">The projection's listed nodes.</param>
/// <param name="Kinds">The type filter.</param>
/// <param name="Query">The search text.</param>
/// <param name="Sort">The sort.</param>
internal sealed record AssetGalleryOrderState(
    IReadOnlyList<AssetNode> Listing,
    AssetKindFilter Kinds,
    string Query,
    AssetGallerySort Sort);
