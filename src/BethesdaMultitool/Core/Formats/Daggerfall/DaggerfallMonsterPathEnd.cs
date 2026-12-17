namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>How a path of a monster script ends.</summary>
internal enum DaggerfallMonsterPathEnd
{
    /// <summary>It returns to an op it ran: the steps from <see cref="DaggerfallMonsterPath.Target" /> on repeat.
    /// </summary>
    Loop,

    /// <summary>Its last frame holds until the game asks for another state.</summary>
    Hold,

    /// <summary>It goes on into the program of state <see cref="DaggerfallMonsterPath.Target" />.</summary>
    NextState
}
