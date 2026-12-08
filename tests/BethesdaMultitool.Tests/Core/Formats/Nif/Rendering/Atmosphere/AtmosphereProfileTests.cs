using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     Pins every game's <see cref="AtmosphereProfile" /> — these fields reproduce the inline
///     per-game branches that previously lived in <c>AtmosphereState</c>, so a change here changes
///     the sun path, sunlight-band scaling, fDaytimeColorExtension widening, and star schedule for
///     that game. FO76/Starfield deliberately stay on the conservative fallbacks (no extension,
///     daylight-fade stars) until their binaries are audited — do not "fix" them to match FO4
///     without decompile evidence. New Vegas's row is FNV-DAYLIGHT's read (its own light vector, the
///     unscaled sun color, the 0.5 h NAM0 windows). Its fog, cloud RGB and stars also use the extended
///     windows. Fallout 3's row is New Vegas's, field for field (FO3-SUN, read in Fallout3_PC.exe).
///     Oblivion's row is OB-SKYHDR's read (C20, C21): every NAM0 row, the cloud rows 2 and 9 included, widens by
///     the load order's fDaytimeColorExtension, and the stars fade on those windows.
/// </summary>
public sealed class AtmosphereProfileTests
{
    [Theory]
    [InlineData(BethesdaGame.Unknown, SunPathModel.AnalyticArc, true, false, false, false,
        StarVisibilityModel.DaylightFade)]
    [InlineData(BethesdaGame.Morrowind, SunPathModel.MorrowindDirectionalLight, false, false, false, false,
        StarVisibilityModel.MorrowindIni)]
    [InlineData(BethesdaGame.Oblivion, SunPathModel.Tes4TriangleWave, false, true, true, false,
        StarVisibilityModel.CreationColorWindows)]
    [InlineData(BethesdaGame.Fallout3, SunPathModel.FalloutNewVegasLight, false, true, true, true,
        StarVisibilityModel.CreationColorWindows)]
    [InlineData(BethesdaGame.FalloutNewVegas, SunPathModel.FalloutNewVegasLight, false, true, true, true,
        StarVisibilityModel.CreationColorWindows)]
    [InlineData(BethesdaGame.Skyrim, SunPathModel.SkyrimTriangleWave, false, true, true, true,
        StarVisibilityModel.CreationColorWindows)]
    [InlineData(BethesdaGame.Fallout4, SunPathModel.Fo4Continuous, false, true, true, false,
        StarVisibilityModel.CreationColorWindows)]
    [InlineData(BethesdaGame.Fallout76, SunPathModel.Fo4Continuous, false, false, false, false,
        StarVisibilityModel.DaylightFade)]
    [InlineData(BethesdaGame.Starfield, SunPathModel.Fo4Continuous, false, false, false, false,
        StarVisibilityModel.DaylightFade)]
    public void ForGame_PinsRecoveredAtmosphereBehavior(
        BethesdaGame game,
        SunPathModel sunPath,
        bool sunColorScaledByDaylight,
        bool extendsWeatherColorWindow,
        bool cloudColorUsesExtendedWindows,
        bool weatherDayUsesExtendedWindows,
        StarVisibilityModel starVisibility)
    {
        var profile = AtmosphereProfile.ForGame(game);
        Assert.Equal(sunPath, profile.SunPath);
        Assert.Equal(sunColorScaledByDaylight, profile.SunColorScaledByDaylight);
        Assert.Equal(extendsWeatherColorWindow, profile.ExtendsWeatherColorWindow);
        Assert.Equal(cloudColorUsesExtendedWindows, profile.CloudColorUsesExtendedWindows);
        Assert.Equal(weatherDayUsesExtendedWindows, profile.WeatherDayUsesExtendedWindows);
        Assert.Equal(starVisibility, profile.StarVisibility);
    }

    [Fact]
    public void MorrowindSunNightColorSurvivesTheNighttimeDiscFade()
    {
        var (weathers, _) = MorrowindWeatherIni.SynthesizeFromIniText(
            "[Weather Clear]\nSun Night Color=059,097,176");
        var state = AtmosphereState.Resolve(2f, Assert.Single(weathers), game: BethesdaGame.Morrowind);

        Assert.Equal(0f, state.SunIntensity);
        Assert.Equal(59f / 255f, state.SunColor.X, 6);
        Assert.Equal(97f / 255f, state.SunColor.Y, 6);
        Assert.Equal(176f / 255f, state.SunColor.Z, 6);
    }

    /// <summary>
    ///     A cloud window can only widen where the NAM0 colors do: the cloud datum never extends a game whose
    ///     color windows stay authored.
    /// </summary>
    [Fact]
    public void CloudWindowExtension_ImpliesColorWindowExtension()
    {
        foreach (var game in Enum.GetValues<BethesdaGame>())
        {
            var profile = AtmosphereProfile.ForGame(game);
            Assert.True(!profile.CloudColorUsesExtendedWindows || profile.ExtendsWeatherColorWindow,
                $"{game} extends its cloud windows without its color windows");
        }
    }

    /// <summary>
    ///     Oblivion (Setting 0xB36668; OB-SKYHDR C20) and Fallout 4 (GameSetting, Fallout4.esm 2.0; FO4-NIGHT K1, owner
    ///     call 7.1 (a)) read fDaytimeColorExtension from the load order. Skyrim and New Vegas keep the recovered
    ///     0.5 h constant, and so does BMT for Fallout 3 (a stated approximation: its Setting is a GameSetting a plugin
    ///     could override, though no Fallout 3 master does; fnv-daylight-20261028.md section 4), and Fallout 76 does
    ///     not widen at all. Near miss: Skyrim reading an authored 1.0.
    /// </summary>
    [Fact]
    public void AuthoredDaytimeColorExtension_IsOblivionAndFallout4()
    {
        var authored = Enum.GetValues<BethesdaGame>()
            .Where(g => AtmosphereProfile.ForGame(g).UsesAuthoredDaytimeColorExtension)
            .ToArray();
        Assert.Equal([BethesdaGame.Oblivion, BethesdaGame.Fallout4], authored);
        Assert.False(AtmosphereProfile.ForGame(BethesdaGame.Skyrim).UsesAuthoredDaytimeColorExtension);
        Assert.False(AtmosphereProfile.ForGame(BethesdaGame.Fallout76).UsesAuthoredDaytimeColorExtension);
    }

    /// <summary>
    ///     FO4-NIGHT C9, C11 (design review DR-13: two data for two read rules): only Fallout 4's IMGS band schedule
    ///     takes the extended color windows, and only Fallout 4 falls back to DefaultImageSpace 0x167 for a missing
    ///     band. Near miss: Fallout 76, which shares Fallout 4's record layout, has neither.
    /// </summary>
    [Fact]
    public void ImageSpaceBandRules_AreFallout4Only()
    {
        var windows = Enum.GetValues<BethesdaGame>()
            .Where(g => AtmosphereProfile.ForGame(g).ImageSpaceBandsUseColorWindows)
            .ToArray();
        Assert.Equal([BethesdaGame.Fallout4], windows);
        var fallbacks = Enum.GetValues<BethesdaGame>()
            .Where(g => AtmosphereProfile.ForGame(g).ImageSpaceBandFallbackFormId is not null)
            .ToArray();
        Assert.Equal([BethesdaGame.Fallout4], fallbacks);
        Assert.Equal(0x00000167u, AtmosphereProfile.ForGame(BethesdaGame.Fallout4).ImageSpaceBandFallbackFormId);
        Assert.Null(AtmosphereProfile.ForGame(BethesdaGame.Fallout76).ImageSpaceBandFallbackFormId);
    }

    /// <summary>
    ///     FO3-SUN: Fallout3_PC.exe runs New Vegas's Sun::Update, FillColorBlend and Lighting30 code, so the two
    ///     profiles are equal as values (the Fallout 3 field spells them out, since it is declared above New
    ///     Vegas's). Near miss: the analytic-arc stand-in Fallout 3 was derived from (Unknown's profile), which
    ///     differs.
    /// </summary>
    [Fact]
    public void Fallout3_TakesNewVegasProfile()
    {
        var fallout3 = AtmosphereProfile.ForGame(BethesdaGame.Fallout3);

        Assert.Equal(AtmosphereProfile.ForGame(BethesdaGame.FalloutNewVegas), fallout3);
        Assert.NotEqual(AtmosphereProfile.ForGame(BethesdaGame.Unknown), fallout3);
    }

    [Fact]
    public void ForGame_CoversEveryEnumValue()
    {
        foreach (var game in Enum.GetValues<BethesdaGame>())
        {
            Assert.NotNull(AtmosphereProfile.ForGame(game));
        }
    }

    /// <summary>
    ///     The three recovered fog controllers use the extended day window. Fallout 4 keeps its plain day factor.
    /// </summary>
    [Fact]
    public void WeatherDayExtension_MatchesTheRecoveredFogControllers()
    {
        var withExtendedFog = Enum.GetValues<BethesdaGame>()
            .Where(g => AtmosphereProfile.ForGame(g).WeatherDayUsesExtendedWindows)
            .ToArray();
        Assert.Equal([BethesdaGame.Fallout3, BethesdaGame.FalloutNewVegas, BethesdaGame.Skyrim], withExtendedFog);
    }
}