namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     A ranked Oblivion PSP rule name, <c>RM_UR_&lt;rank&gt;_&lt;action&gt;</c>, split into its rank and its action.
/// </summary>
/// <remarks>
///     Measured (the item layout study of 2026-11-17): 165 of the 179 rule names of every build have this form, with the
///     data's five rank spellings NOVICE, APPRNT, JRNYMN, EXPERT and MASTER and 33 actions (CONJOURATION_CAST as stored).
///     Read by both program readers for 2007-1-31 (the program reading; docs/formats/reference/oblivion-psp.md,
///     "Oblivion PSP: items, rules and icons"): the program builds these names from a fixed table of 33 actions by 5
///     ranks and picks the rank from the skill value: 1 to 4, 5 to 9, 10 to 14, 15 to 19, 20; any other value gives
///     RM_UR_NULL. The 2007-4-27 program ranks the strike and the bow hit the same way (read by both program readers;
///     the block by one), and the 2006-11-21 program, for the strike, divides the skill by 25 instead (read by both), so
///     <see cref="SkillRangeText" /> is the 2007-1-31 range, and the 2007-4-27 range of the strike, the bow hit and the
///     block. The rank functions of the other actions in 2007-4-27 and 2006-11-21, and of the other builds, were not read.
/// </remarks>
/// <param name="Rank">The rank.</param>
/// <param name="Action">The action, the non-empty rest after the rank and its underscore, as stored.</param>
internal readonly record struct OblivionPspRuleName(OblivionPspRuleRank Rank, string Action)
{
    private const string Prefix = "RM_UR_";

    private static readonly (string Spelling, OblivionPspRuleRank Rank)[] Ranks =
    [
        ("NOVICE", OblivionPspRuleRank.Novice),
        ("APPRNT", OblivionPspRuleRank.Apprentice),
        ("JRNYMN", OblivionPspRuleRank.Journeyman),
        ("EXPERT", OblivionPspRuleRank.Expert),
        ("MASTER", OblivionPspRuleRank.Master)
    ];

    /// <summary>The skill values of the rank, as the 2007-1-31 program reads them: "1 to 4", "5 to 9", "10 to 14", "15 to 19", "20".</summary>
    public string SkillRangeText => Rank switch
    {
        OblivionPspRuleRank.Novice => "1 to 4",
        OblivionPspRuleRank.Apprentice => "5 to 9",
        OblivionPspRuleRank.Journeyman => "10 to 14",
        OblivionPspRuleRank.Expert => "15 to 19",
        OblivionPspRuleRank.Master => "20",
        _ => throw new InvalidOperationException("Unknown rule rank " + Rank + ".")
    };

    /// <summary>
    ///     Splits a name: <c>RM_UR_</c>, one of the five rank spellings (ordinal, case kept), <c>_</c>, a non-empty rest.
    ///     False for any other name (RM_UR_NULL, RM_UR_CALC_MAXHEALTH, RM_KILL_PLAYER, a lower-case name).
    /// </summary>
    /// <param name="name">The stored rule name.</param>
    /// <param name="value">The rank and the action, or the default.</param>
    /// <returns>Whether the name is ranked.</returns>
    public static bool TryParse(string name, out OblivionPspRuleName value)
    {
        ArgumentNullException.ThrowIfNull(name);
        value = default;
        if (!name.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var rest = name.AsSpan(Prefix.Length);
        foreach (var (spelling, rank) in Ranks)
        {
            if (rest.Length > spelling.Length + 1 && rest.StartsWith(spelling, StringComparison.Ordinal)
                && rest[spelling.Length] == '_')
            {
                value = new OblivionPspRuleName(rank, rest[(spelling.Length + 1)..].ToString());
                return true;
            }
        }

        return false;
    }
}
