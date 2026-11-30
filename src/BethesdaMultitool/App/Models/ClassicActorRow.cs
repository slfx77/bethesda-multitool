namespace BethesdaMultitool;

/// <summary>
///     One row of the classic-game actor list. A class, not the bare name: two actors can share a name (Fallout lists
///     "Townsman" twice and "Peasant" many times), and a list whose items are equal strings cannot tell such rows
///     apart, in its selection or in what it answers a UI Automation client that asks for its rows. The text property is
///     DisplayName, the name the plugin games' rows (NpcListItem) bind, so the one actor list template serves both.
/// </summary>
public sealed class ClassicActorRow
{
    /// <summary>Creates the row for one actor.</summary>
    /// <param name="actorIndex">The actor's index in its ClassicActorList.</param>
    /// <param name="displayName">The actor's name as the list shows it.</param>
    internal ClassicActorRow(int actorIndex, string displayName)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(actorIndex);
        ArgumentNullException.ThrowIfNull(displayName);
        ActorIndex = actorIndex;
        DisplayName = displayName;
    }

    /// <summary>The actor's name: the one text the row shows.</summary>
    public string DisplayName { get; }

    /// <summary>The actor's index in the list the row was built from (a search shows a subset of the rows).</summary>
    internal int ActorIndex { get; }

    /// <summary>The row's accessible name: the actor's name.</summary>
    public override string ToString() => RowAccessibleName.Columns(DisplayName);
}
