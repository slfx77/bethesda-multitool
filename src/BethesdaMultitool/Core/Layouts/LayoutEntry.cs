using BethesdaMultitool.Core.Ui;

namespace BethesdaMultitool.Core.Layouts;

/// <summary>
///     One thing the Layouts tab can show as its game shows it: a Daggerfall book today. A row of the tab's list, the
///     target of a record's "View in Layouts" button and of a navigation history entry.
/// </summary>
/// <param name="Kind">The provider that lists and opens the entry (<see cref="ILayoutProvider.Kind" />).</param>
/// <param name="FormId">The FormID of the record the entry belongs to.</param>
/// <param name="Title">The first text of the row: the record's name, or its editor ID when it has no name.</param>
/// <param name="Detail">The second text of the row, or null when the row shows none.</param>
internal sealed record LayoutEntry(string Kind, uint FormId, string Title, string? Detail)
{
    /// <summary>The row's accessible name: the texts the row shows, in the order it shows them.</summary>
    public override string ToString() => RowAccessibleName.Columns(Title, Detail);
}
