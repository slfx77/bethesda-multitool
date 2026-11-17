using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     The GMST lookup of <see cref="MorrowindGameSettings" /> (MW-ACTORS-RULES design D4): a stored value of the
///     right kind is used; a missing setting, one of another kind or an iBaseArmorSkill of 0 takes its default and
///     says so. The defaults of fUnarmoredBase1 and fUnarmoredBase2 are the program's (0.05 and 0.1, read A R3.17),
///     not Morrowind.esm's (0.1 and 0.065).
/// </summary>
public sealed class MorrowindGameSettingsTests
{
    /// <summary>
    ///     iBaseArmorSkill INTV 25 and fLightMaxMod FLTV 0.5 are read as stored; fUnarmoredBase1, not stored, is the
    ///     program's 0.05; iHelmWeight stored as FLTV 3.0 is the default 5. Near misses: Morrowind.esm's 0.1 as the
    ///     default; the FLTV bits read as an int.
    /// </summary>
    [Fact]
    public void StoredValuesAndDefaults()
    {
        var fixtures = new MorrowindActorFixtures();
        fixtures.GameSetting("iBaseArmorSkill", 25);
        fixtures.GameSetting("fLightMaxMod", 0.5f);
        fixtures.GameSetting("iHelmWeight", 3.0f);
        var settings = MorrowindGameSettings.For(fixtures.Build());

        var baseSkill = settings.Int("iBaseArmorSkill", out var baseSkillDefaulted);
        var lightMax = settings.Float("fLightMaxMod", out var lightMaxDefaulted);
        var unarmored = settings.Float("fUnarmoredBase1", out var unarmoredDefaulted);
        var helm = settings.Int("iHelmWeight", out var helmDefaulted);

        Assert.Equal(25, baseSkill);
        Assert.False(baseSkillDefaulted);
        Assert.Equal(0.5f, lightMax);
        Assert.False(lightMaxDefaulted);
        Assert.Equal(0.05f, unarmored);
        Assert.True(unarmoredDefaulted);
        Assert.Equal(5, helm);
        Assert.True(helmDefaulted);
    }

    /// <summary>An iBaseArmorSkill stored as 0 takes the default 30 (a divisor). Near miss: 0 used as stored.</summary>
    [Fact]
    public void ZeroBaseArmorSkillTakesTheDefault()
    {
        var fixtures = new MorrowindActorFixtures();
        fixtures.GameSetting("iBaseArmorSkill", 0);
        var settings = MorrowindGameSettings.For(fixtures.Build());

        var baseSkill = settings.Int("iBaseArmorSkill", out var defaulted);

        Assert.Equal(30, baseSkill);
        Assert.True(defaulted);
    }
}
