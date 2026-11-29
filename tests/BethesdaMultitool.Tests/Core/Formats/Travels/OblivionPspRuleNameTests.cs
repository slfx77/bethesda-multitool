using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The ranked rule name split (<see cref="OblivionPspRuleName" />): the five rank spellings of the data
///     (<c>TestOutput/mobile-20261111/PSP-ITEMS/layout/LAYOUT.md</c> line 370: NOVICE, APPRNT, JRNYMN, EXPERT, MASTER),
///     the action as stored (CONJOURATION_CAST), the skill ranges of the 2007-1-31 rank table, and the names that are not
///     ranked (the 14 others of LAYOUT.md lines 374 to 377, a name with an empty action, a lower-case name).
/// </summary>
public sealed class OblivionPspRuleNameTests
{
    /// <summary>Each rank once, with its action and skill range. Catches a rank table out of order and a spelling taken from the English word.</summary>
    [Theory]
    [InlineData("RM_UR_NOVICE_BLADE_HIT", OblivionPspRuleRank.Novice, "BLADE_HIT", "1 to 4")]
    [InlineData("RM_UR_APPRNT_CONJOURATION_CAST", OblivionPspRuleRank.Apprentice, "CONJOURATION_CAST", "5 to 9")]
    [InlineData("RM_UR_JRNYMN_STLTH_RUN", OblivionPspRuleRank.Journeyman, "STLTH_RUN", "10 to 14")]
    [InlineData("RM_UR_EXPERT_BARTER", OblivionPspRuleRank.Expert, "BARTER", "15 to 19")]
    [InlineData("RM_UR_MASTER_HEAVY_ARMOUR", OblivionPspRuleRank.Master, "HEAVY_ARMOUR", "20")]
    internal void TryParse_RankedName_GivesRankActionAndRange(string name, OblivionPspRuleRank rank, string action,
        string range)
    {
        Assert.True(OblivionPspRuleName.TryParse(name, out var value));

        Assert.Equal(rank, value.Rank);
        Assert.Equal(action, value.Action);
        Assert.Equal(range, value.SkillRangeText);
    }

    /// <summary>
    ///     Names that are not ranked: RM_UR_NULL, RM_UR_CALC_MAXHEALTH, RM_KILL_PLAYER, RM_UR_LIGHT_ARMOUR_TAKE_DMG (data
    ///     names), RM_UR_NOVICE_ (no action), RM_UR_NOVICEBLADE_HIT (no underscore after the rank), a lower-case name.
    /// </summary>
    [Theory]
    [InlineData("RM_UR_NULL")]
    [InlineData("RM_UR_CALC_MAXHEALTH")]
    [InlineData("RM_KILL_PLAYER")]
    [InlineData("RM_UR_LIGHT_ARMOUR_TAKE_DMG")]
    [InlineData("RM_UR_NOVICE_")]
    [InlineData("RM_UR_NOVICEBLADE_HIT")]
    [InlineData("rm_ur_novice_blade_hit")]
    public void TryParse_OtherName_GivesNone(string name)
    {
        Assert.False(OblivionPspRuleName.TryParse(name, out _));
    }
}
