namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>One state of a monster script (<see cref="DaggerfallMonsterScript" />) and every way it plays.</summary>
/// <param name="Number">
///     The state as FALL.EXE asks for it: 0 move, 8 melee attack, 16 hurt, 24 ranged attack, 32 spell, 40 the pose
///     after an attack (reached only from an attack's end), 48 idle; the Daedra Seducer's 56, 57 and 59 attack,
///     transform and move once she has transformed.
/// </param>
/// <param name="Paths">Each way the program plays, depth first, a random branch's jump before its fall-through.</param>
internal sealed record DaggerfallMonsterState(int Number, IReadOnlyList<DaggerfallMonsterPath> Paths);
