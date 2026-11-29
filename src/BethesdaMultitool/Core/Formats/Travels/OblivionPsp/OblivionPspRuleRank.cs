namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The five ranks of a ranked Oblivion PSP rule name (<see cref="OblivionPspRuleName" />), in the order of the
///     program's rank table (read by both program readers for 2007-1-31: rank 0 to 4 by the truncated skill value, 1 to
///     4, 5 to 9, 10 to 14, 15 to 19, 20; for 2007-4-27 the same values, read by both for the strike and the bow hit and
///     by one for the block; the 2006-11-21 program, read by both for the strike, divides the skill by 25 instead; not
///     read for the other builds).
/// </summary>
internal enum OblivionPspRuleRank
{
    /// <summary><c>NOVICE</c>: skill 1 to 4 (2007-1-31, 2007-4-27).</summary>
    Novice,

    /// <summary><c>APPRNT</c>: skill 5 to 9 (2007-1-31, 2007-4-27).</summary>
    Apprentice,

    /// <summary><c>JRNYMN</c>: skill 10 to 14 (2007-1-31, 2007-4-27).</summary>
    Journeyman,

    /// <summary><c>EXPERT</c>: skill 15 to 19 (2007-1-31, 2007-4-27).</summary>
    Expert,

    /// <summary><c>MASTER</c>: skill 20 (2007-1-31, 2007-4-27).</summary>
    Master
}
