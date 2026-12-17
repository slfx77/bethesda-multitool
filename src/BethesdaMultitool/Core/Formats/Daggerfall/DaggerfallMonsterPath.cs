namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>One way a monster script's state plays: its steps and how it ends.</summary>
/// <param name="Steps">One per tick of the drawn record's frame period; empty when a branch jumps away at once.</param>
/// <param name="End">How the path ends.</param>
/// <param name="Target">
///     For <see cref="DaggerfallMonsterPathEnd.Loop" /> the step the program returns to; for
///     <see cref="DaggerfallMonsterPathEnd.NextState" /> the state whose program it enters; 0 for
///     <see cref="DaggerfallMonsterPathEnd.Hold" />.
/// </param>
internal sealed record DaggerfallMonsterPath(
    IReadOnlyList<DaggerfallMonsterStep> Steps,
    DaggerfallMonsterPathEnd End,
    int Target);
