using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     The armor class, rating and floor of <see cref="MorrowindArmorRating" /> (read, A R3.17, A rule 1; the
///     rounding inferred, MW-ACTORS-RULES design 4.1.6). The settings are stored as GMST records: iCuirassWeight 30,
///     fLightMaxMod 0.6, fMedMaxMod 0.9. Worked in double: the light bound is 30 x 0.6f + 0.0005f = 18.0005007, the
///     medium bound 30 x 0.9f + 0.0005f = 27.0004993.
/// </summary>
public sealed class MorrowindArmorRatingTests
{
    private const uint CuirassType = 1;

    /// <summary>A weightless armor rates at its AR whatever the skills. Near miss: AR x skill / 30 (0 here).</summary>
    [Fact]
    public void WeightlessArmorRatesAtItsArmorRating()
    {
        var settings = Settings();
        var armor = new Tes3ArmorData { DataLength = 24, Type = CuirassType, Weight = 0f, ArmorRating = 7 };
        var defaulted = new SortedSet<string>(StringComparer.Ordinal);
        var noSkills = new int[27];
        var highSkills = Enumerable.Repeat(100, 27).ToArray();

        Assert.Equal(7.0, MorrowindArmorRating.Rating(armor, noSkills, settings, defaulted));
        Assert.Equal(7.0, MorrowindArmorRating.Rating(armor, highSkills, settings, defaulted));
    }

    /// <summary>
    ///     At the boundaries: 18.0005f (18.0004997) is light, the bound inclusive; 18.001f medium; 27.0004f
    ///     (27.0004005) medium; 27.0005f (27.0004997) heavy, because fMedMaxMod is the float 0.9f (the rounding rule
    ///     is inferred); 27.001f heavy. No setting takes its default. Near misses: `&lt;` (18.0005f medium); 0.9 in
    ///     double (bound 27.0005, so 27.0005f medium).
    /// </summary>
    [Fact]
    public void ClassBoundsAreInclusiveAndUseTheFloatFactors()
    {
        var settings = Settings();
        var defaulted = new SortedSet<string>(StringComparer.Ordinal);

        Assert.Equal(MorrowindArmorClass.Light, MorrowindArmorRating.Class(18.0005f, CuirassType, settings, defaulted));
        Assert.Equal(MorrowindArmorClass.Medium, MorrowindArmorRating.Class(18.001f, CuirassType, settings, defaulted));
        Assert.Equal(MorrowindArmorClass.Medium,
            MorrowindArmorRating.Class(27.0004f, CuirassType, settings, defaulted));
        Assert.Equal(MorrowindArmorClass.Heavy, MorrowindArmorRating.Class(27.0005f, CuirassType, settings, defaulted));
        Assert.Equal(MorrowindArmorClass.Heavy, MorrowindArmorRating.Class(27.001f, CuirassType, settings, defaulted));
        Assert.Empty(defaulted);
    }

    /// <summary>A skill of 0 makes no floor. Near miss: a floor with a constant term.</summary>
    [Fact]
    public void NoUnarmoredSkillMakesNoFloor()
    {
        var defaulted = new SortedSet<string>(StringComparer.Ordinal);

        Assert.Equal(0f, MorrowindArmorRating.UnarmoredFloor(0, Settings(), defaulted));
    }

    private static MorrowindGameSettings Settings()
    {
        var fixtures = new MorrowindActorFixtures();
        fixtures.GameSetting("iCuirassWeight", 30);
        fixtures.GameSetting("fLightMaxMod", 0.6f);
        fixtures.GameSetting("fMedMaxMod", 0.9f);
        return MorrowindGameSettings.For(fixtures.Build());
    }
}
