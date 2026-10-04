namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>The census totals (plan section 2, <c>totals</c>).</summary>
/// <param name="Files">Every census row (item).</param>
/// <param name="Supported">Rows read.</param>
/// <param name="Declined">Rows a reader declined.</param>
/// <param name="NotModels">Rows no reader recognized.</param>
/// <param name="Failed">Rows whose read failed, was not attempted or was canceled.</param>
/// <param name="Ambiguous">Rows two or more readers recognized.</param>
/// <param name="Keys">Keys with at least one row.</param>
/// <param name="CoverFiles">Cover files and declined controls over every key.</param>
/// <param name="CoverBytes">Their bytes.</param>
/// <param name="Stopped">Whether an item stopped the census early (its later items are NotAttempted rows).</param>
/// <param name="ElapsedSeconds">The census's wall time.</param>
internal sealed record MeshCensusTotals(
    int Files,
    int Supported,
    int Declined,
    int NotModels,
    int Failed,
    int Ambiguous,
    int Keys,
    int CoverFiles,
    long CoverBytes,
    bool Stopped,
    double ElapsedSeconds);
