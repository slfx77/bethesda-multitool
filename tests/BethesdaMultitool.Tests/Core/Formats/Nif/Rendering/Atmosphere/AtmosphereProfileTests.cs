using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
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
///     unscaled sun color, the 0.5 h NAM0 windows); its clouds stay on the authored windows (no read
///     covers them), and Fallout 3 keeps the rules New Vegas had before (Fallout3.exe unread). Oblivion's row is
///     OB-SKYHDR's read (C20, C21): every NAM0 row, the cloud rows 2 and 9 included, widens by the load order's
///     fDaytimeColorExtension, and the stars fade on those windows.
/// </summary>
public sealed class AtmosphereProfileTests
{
    [Theory]
    [InlineData(BethesdaGame.Unknown, SunPathModel.AnalyticArc, true, false, false, false,
        StarVisibilityModel.DaylightFade)]
    [InlineData(BethesdaGame.Morrowind, SunPathModel.AnalyticArc, true, false, false, false,
        StarVisibilityModel.DaylightFade)]
    [InlineData(BethesdaGame.Oblivion, SunPathModel.Tes4TriangleWave, true, true, true, false,
        StarVisibilityModel.CreationColorWindows)]
    [InlineData(BethesdaGame.Fallout3, SunPathModel.FnvTriangleWave, true, false, false, false,
        StarVisibilityModel.DaylightFade)]
    [InlineData(BethesdaGame.FalloutNewVegas, SunPathModel.FalloutNewVegasLight, false, true, false, false,
        StarVisibilityModel.DaylightFade)]
    [InlineData(BethesdaGame.Skyrim, SunPathModel.SkyrimTriangleWave, true, true, true, true,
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
    ///     Only Oblivion reads fDaytimeColorExtension from the load order (Setting 0xB36668; OB-SKYHDR C20). Skyrim,
    ///     FO4 and New Vegas keep the recovered 0.5 h constant. Near miss: Skyrim reading an authored 1.0.
    /// </summary>
    [Fact]
    public void AuthoredDaytimeColorExtension_IsOblivionOnly()
    {
        var authored = Enum.GetValues<BethesdaGame>()
            .Where(g => AtmosphereProfile.ForGame(g).UsesAuthoredDaytimeColorExtension)
            .ToArray();
        Assert.Equal([BethesdaGame.Oblivion], authored);
        Assert.False(AtmosphereProfile.ForGame(BethesdaGame.Skyrim).UsesAuthoredDaytimeColorExtension);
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
    ///     The extended-window fog day fraction is a Skyrim-only recovery (Sky::UpdateFog); FO4's
    ///     fog keeps the plain daylight factor even though its color windows are extended.
    /// </summary>
    [Fact]
    public void WeatherDayExtension_IsSkyrimOnly()
    {
        var withExtendedFog = Enum.GetValues<BethesdaGame>()
            .Where(g => AtmosphereProfile.ForGame(g).WeatherDayUsesExtendedWindows)
            .ToArray();
        Assert.Equal([BethesdaGame.Skyrim], withExtendedFog);
    }
}