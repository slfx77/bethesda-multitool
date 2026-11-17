namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>
///     What one <see cref="AssetGalleryRequest" /> produced, for the projection to commit on the UI thread.
/// </summary>
/// <param name="Request">The request, with the listing, query and type filter it was made for.</param>
/// <param name="Matches">The search's matches over the listing, in listing order, before the type filter.</param>
/// <param name="Order">The visible nodes in display order: what the gallery publishes.</param>
/// <param name="Elapsed">How long the work took on the thread that ran it.</param>
/// <param name="IndexElapsed">Of it, the time spent on the listing's order index (waiting for or building it).</param>
/// <param name="OrderElapsed">Of it, the time spent ordering this request's rows with the index.</param>
internal sealed record AssetGalleryRequestResult(
    AssetGalleryRequest Request,
    AssetNode[] Matches,
    AssetNode[] Order,
    TimeSpan Elapsed,
    TimeSpan IndexElapsed,
    TimeSpan OrderElapsed);
