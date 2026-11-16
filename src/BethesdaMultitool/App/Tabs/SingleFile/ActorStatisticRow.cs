namespace BethesdaMultitool;

/// <summary>
///     One row of the actor statistics list: a localized label over its value. It replaced a
///     <c>KeyValuePair&lt;string, string&gt;</c>, whose "[Key, Value]" text was the row's accessible name; the property
///     names stay Key and Value, which the list's template binds.
/// </summary>
/// <param name="Key">The label the row shows first.</param>
/// <param name="Value">The value shown beneath it.</param>
internal sealed record ActorStatisticRow(string Key, string Value)
{
    /// <summary>The row's accessible name: the label, then the value.</summary>
    public override string ToString() => RowAccessibleName.Columns(Key, Value);
}
