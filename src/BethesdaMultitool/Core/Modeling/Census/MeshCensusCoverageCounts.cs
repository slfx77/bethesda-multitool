namespace BethesdaMultitool.Core.Modeling.Census;

/// <summary>
///     A read's independent source census as counts (plan section 4.2, <c>files[].coverage</c>): the declared element
///     total and how many the reader typed, kept native or dropped.
/// </summary>
/// <param name="Total">The independently declared element count.</param>
/// <param name="Typed">Elements represented by typed model state.</param>
/// <param name="NativeOnly">Elements retained only as native state.</param>
/// <param name="Dropped">Elements deliberately omitted.</param>
internal readonly record struct MeshCensusCoverageCounts(int Total, int Typed, int NativeOnly, int Dropped);
