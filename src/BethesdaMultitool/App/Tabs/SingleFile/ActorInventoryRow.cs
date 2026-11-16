namespace BethesdaMultitool;

/// <summary>A localized inventory row retaining its navigable record reference.</summary>
internal sealed record ActorInventoryRow(uint FormId, string Title, string Count, string Plugin)
{
    /// <summary>The row's accessible name: the item, count and plugin columns, in place of the record text.</summary>
    public override string ToString() => RowAccessibleName.Columns(Title, Count, Plugin);
}
