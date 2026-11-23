namespace BethesdaMultitool;

/// <summary>
///     One row of the classic-game actor list. A class, not the bare name: two actors can share a name (Fallout lists
///     "Townsman" twice and "Peasant" many times), and a list whose items are equal strings cannot tell such rows
///     apart, in its selection or in what it answers a UI Automation client that asks for its rows.
/// </summary>
public sealed class ClassicActorRow
{
    /// <summary>Creates the row for one actor.</summary>
    /// <param name="name">The actor's name as the list shows it.</param>
    public ClassicActorRow(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        Name = name;
    }

    /// <summary>The actor's name: the one text the row shows.</summary>
    public string Name { get; }

    /// <summary>The row's accessible name: the actor's name.</summary>
    public override string ToString() => RowAccessibleName.Columns(Name);
}
