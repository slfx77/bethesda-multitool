using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>Which recovered sun-path implementation drives the scene sun direction.</summary>
public enum SunPathModel
{
    /// <summary>
    ///     Fitted 50° analytic arc — the stand-in for games whose path constants have not been
    ///     extracted from a binary yet (Morrowind, Oblivion, Unknown).
    /// </summary>
    AnalyticArc,

    /// <summary>
    ///     TES4's original triangle-wave arc, recovered from the symbolized Oblivion Remastered
    ///     Sun::Update + retail Oblivion.exe Setting defaults: day leg padded around the raw climate
    ///     sunrise-begin/sunset-end (not midpoints), folded constants 400/25 → noon apex ≈ 86°.
    /// </summary>
    Tes4TriangleWave,

    /// <summary>Skyrim's triangle-wave variant of the same Sun::Update contract.</summary>
    SkyrimTriangleWave,

    /// <summary>FO4-family Sun::Update continuous 24-hour path (DALC-era; drives the night moonlight rows).</summary>
    Fo4Continuous,

    /// <summary>
    ///     New Vegas and Fallout 3: the sun disc keeps the triangle position, while the directional light takes
    ///     <see cref="FalloutNewVegasSunLight.Direction" /> over all 24 hours, the light vector Sun::Update builds
    ///     and Lighting30 negates (FNV-DAYLIGHT C18 and C20: X360 MemDebug and PC 1.4, both Read; FO3-SUN:
    ///     Fallout3_PC.exe Sun::Update 0x6C92D0 and Lighting30 0xBDAAB0, Read).
    /// </summary>
    FalloutNewVegasLight
}

/// <summary>How the star-controller alpha is scheduled over the day.</summary>
public enum StarVisibilityModel
{
    /// <summary>Daylight-derived fade — the fallback until a game's star controller is recovered.</summary>
    DaylightFade,

    /// <summary>
    ///     FO4 <c>Stars::Update</c> / Skyrim schedule: fade against the extended sunrise/sunset
    ///     color windows (see <c>AtmosphereState.ComputeCreationStarVisibility</c>). TES4's Stars::Update
    ///     ramp (Oblivion.exe 0x5444AA..0x54457E, emulated; OB-SKYHDR C21) is the same curve over its own
    ///     widened windows.
    /// </summary>
    CreationColorWindows
}

/// <summary>
///     Per-game atmosphere behavior recovered from binaries — the sun-path model, whether the
///     sunlight band is modulated by the daylight factor, the <c>fDaytimeColorExtension</c> window
///     widening, and the star-visibility schedule. Sibling of <see cref="Atmosphere.SkySunProfile" /> /
///     <see cref="Atmosphere.SkyMoonProfile" />; selected once per resolve by
///     <see cref="AtmosphereState" />. Fields move here only with decompile evidence — a game keeps
///     the stand-in/fallback value until its binary is audited.
/// </summary>
public sealed record AtmosphereProfile
{
    /// <summary>Analytic-arc stand-in (Morrowind, Oblivion, Unknown) — daylight-scaled, no extensions.</summary>
    private static readonly AtmosphereProfile Legacy = new()
    {
        SunPath = SunPathModel.AnalyticArc,
        SunColorScaledByDaylight = true,
        ExtendsWeatherColorWindow = false,
        CloudColorUsesExtendedWindows = false,
        WeatherDayUsesExtendedWindows = false,
        StarVisibility = StarVisibilityModel.DaylightFade
    };

    /// <summary>
    ///     Fallout 3, read in Fallout3_PC.exe 1.7.0.4 (FO3-SUN, 2026-12-01): New Vegas's rules, field for field.
    ///     Sun::Update 0x6C92D0 builds the light from normalize(-x, fSunYExtreme, fSunZExtreme) (0x6C9A4B..0x6C9B00)
    ///     and copies the NAM0 Ambient and Sunlight bands into the light unscaled (0x6C9B03..0x6C9B60);
    ///     Sky::FillColorBlend 0x6C2DD0 samples over GetBeginSunriseColors 0x6C3130 and GetEndSunsetColors 0x6C31A0,
    ///     widened by fDaytimeColorExtension 0.5 (four bands, no high noon); Lighting30 negates the direction
    ///     (0xBDAAB0..0xBDAB8D). The values are spelled out rather than taken from <see cref="FalloutNewVegas" />,
    ///     which is declared below this field (static fields initialize in text order). The read also reports that
    ///     Stars::Update 0x6C7DB0, the cloud loop 0x6C5FEA..0x6C6201, the fog day weight 0x6C649C..0x6C65A5 and the
    ///     image-space bands 0x6C6820 use the widened windows (not re-verified, not adopted: a follow-up for both
    ///     games), so StarVisibility, CloudColorUsesExtendedWindows and WeatherDayUsesExtendedWindows keep New Vegas's
    ///     stand-ins.
    /// </summary>
    private static readonly AtmosphereProfile Fallout3 = Legacy with
    {
        SunPath = SunPathModel.FalloutNewVegasLight,
        SunColorScaledByDaylight = false,
        ExtendsWeatherColorWindow = true,
        CloudColorUsesExtendedWindows = false,
        WeatherDayUsesExtendedWindows = false,
        StarVisibility = StarVisibilityModel.DaylightFade
    };

    /// <summary>
    ///     New Vegas, read in the X360 MemDebug 2010-8-22 build and the PC 1.4 image (FNV-DAYLIGHT): the light
    ///     takes Sun::Update's own vector (C18, C20), Sun::Update copies the NAM0 Sunlight band into the light
    ///     UNSCALED (C6), and the NAM0 colors are sampled over windows widened by fDaytimeColorExtension 0.5 h
    ///     (C2, C3). The cloud layers stay on the authored windows (no read covers Clouds::Update), and the fog
    ///     distance day fraction keeps the plain factor (FNV-DAYLIGHT did not read Sky::UpdateFog; FO3-SUN reports
    ///     the widened windows there, not adopted). Fallout 3 runs the same code and spells out the same values
    ///     (<see cref="Fallout3" />).
    /// </summary>
    private static readonly AtmosphereProfile FalloutNewVegas = Legacy with
    {
        SunPath = SunPathModel.FalloutNewVegasLight,
        SunColorScaledByDaylight = false,
        ExtendsWeatherColorWindow = true,
        CloudColorUsesExtendedWindows = false,
        WeatherDayUsesExtendedWindows = false,
        StarVisibility = StarVisibilityModel.DaylightFade
    };

    /// <summary>
    ///     TES4 (Oblivion): recovered triangle-wave sun path (see <see cref="SunPathModel.Tes4TriangleWave" />);
    ///     classic daylight-scaled sunlight band (Sky::UpdateColors lineage). Oblivion.exe 1.2.0416
    ///     (OB-SKYHDR C20, Read and emulated): Sky::UpdateColors samples every NAM0 type, the two cloud rows 2 and 9
    ///     included, over <c>[max(0, srB - e), min(23.99, ssE + e)]</c> (0x53FC10, 0x53FC90), e = the
    ///     fDaytimeColorExtension Setting (0xB36668, default 0.5; Oblivion.esm authors 1.0), and Stars::Update fades on
    ///     those windows (0x5444AA..0x54457E; C21). The fog day fraction is unread and keeps the plain factor.
    /// </summary>
    private static readonly AtmosphereProfile Tes4 = Legacy with
    {
        SunPath = SunPathModel.Tes4TriangleWave,
        ExtendsWeatherColorWindow = true,
        CloudColorUsesExtendedWindows = true,
        UsesAuthoredDaytimeColorExtension = true,
        StarVisibility = StarVisibilityModel.CreationColorWindows
    };

    private static readonly AtmosphereProfile Skyrim = new()
    {
        SunPath = SunPathModel.SkyrimTriangleWave,
        SunColorScaledByDaylight = true,
        ExtendsWeatherColorWindow = true,
        CloudColorUsesExtendedWindows = true,
        WeatherDayUsesExtendedWindows = true,
        StarVisibility = StarVisibilityModel.CreationColorWindows
    };

    /// <summary>
    ///     Fallout 4: the continuous Sun::Update path, the unscaled Sunlight band, and color windows widened by the load
    ///     order's fDaytimeColorExtension (Fallout4.esm GMST 0x00176863 = 2.0, exe default 0.5; FO4-NIGHT K1, owner
    ///     call 7.1 (a); that the GMST replaces the exe value is Inferred, SA-14). Its IMGS band schedule takes the
    ///     same window ends and a missing band falls back to DefaultImageSpace 0x167 (C9, C11).
    /// </summary>
    private static readonly AtmosphereProfile Fallout4 = new()
    {
        SunPath = SunPathModel.Fo4Continuous,
        SunColorScaledByDaylight = false,
        ExtendsWeatherColorWindow = true,
        CloudColorUsesExtendedWindows = true,
        WeatherDayUsesExtendedWindows = false,
        UsesAuthoredDaytimeColorExtension = true,
        ImageSpaceBandsUseColorWindows = true,
        ImageSpaceBandFallbackFormId = 0x00000167,
        StarVisibility = StarVisibilityModel.CreationColorWindows
    };

    /// <summary>
    ///     FO76 (and provisionally Starfield): FO4's record layout and continuous sun path, but the
    ///     color-window extension and star controller have not been recovered from their binaries —
    ///     both stay on the conservative fallbacks until audited.
    /// </summary>
    private static readonly AtmosphereProfile Fallout76 = Fallout4 with
    {
        ExtendsWeatherColorWindow = false,
        CloudColorUsesExtendedWindows = false,
        UsesAuthoredDaytimeColorExtension = false,
        ImageSpaceBandsUseColorWindows = false,
        ImageSpaceBandFallbackFormId = null,
        StarVisibility = StarVisibilityModel.DaylightFade
    };

    /// <summary>The recovered sun-path implementation for the scene sun direction.</summary>
    public required SunPathModel SunPath { get; init; }

    /// <summary>
    ///     True when the directional light's color is the NAM0 Sunlight band times the daylight factor
    ///     (the directional fades out at night and an ambient-only night stands). False for the FO4 family,
    ///     whose engine never scales the band (the night look, moonlight blue, is authored into the rows), and
    ///     for New Vegas, whose Sun::Update copies SkyColor[4] into the light's m_kDiff unscaled
    ///     (X360 0x82475748..0x824757C0; FNV-DAYLIGHT C6), and Fallout 3, whose Sun::Update makes the same copy
    ///     (Fallout3_PC.exe 0x6C9B03..0x6C9B60; FO3-SUN).
    /// </summary>
    public required bool SunColorScaledByDaylight { get; init; }

    /// <summary>
    ///     True when weather color windows are widened by <c>fDaytimeColorExtension</c> (0.5 h).
    ///     Recovered from Skyrim, FO4 and New Vegas (X360 .data 0x8323CA34, PC 0x011CCBDC; no GMST in any
    ///     retail New Vegas master; FNV-DAYLIGHT C3), Oblivion (0x53FC10/0x53FC90; OB-SKYHDR C20) and Fallout 4
    ///     (Fallout4.esm authors 2.0; FO4-NIGHT K1), whose width is the load order's GMST (see
    ///     <see cref="UsesAuthoredDaytimeColorExtension" />). Fallout 3 widens like New Vegas (Fallout3_PC.exe
    ///     0x6C3130 and 0x6C31A0, Setting value 0x01104EC4 = 0.5; FO3-SUN); its Setting is a GameSetting, so a plugin
    ///     GMST would change the game's width, while BMT keeps 0.5 h (a stated approximation; no Fallout 3 master
    ///     authors the GMST).
    ///     FO76/Starfield share the modern record layout but stay on authored CLMT bounds until their binaries are
    ///     audited.
    /// </summary>
    public required bool ExtendsWeatherColorWindow { get; init; }

    /// <summary>
    ///     True when the game reads fDaytimeColorExtension from the load order (TES4: the Setting at 0xB36668, exe
    ///     default 0.5, which Oblivion.esm authors as 1.0; OB-SKYHDR C20. Fallout 4: a GameSetting registered by
    ///     initializer 0x1429DA640, exe default 0.5 at 0x143718C00, which Fallout4.esm authors as 2.0; FO4-NIGHT K1,
    ///     the GMST load itself untraced, Inferred). Otherwise the recovered 0.5 h constant applies. Meaningful only
    ///     with <see cref="ExtendsWeatherColorWindow" />.
    /// </summary>
    public bool UsesAuthoredDaytimeColorExtension { get; init; }

    /// <summary>
    ///     True when the weather's IMGS band schedule takes its outer window ends from the extended color windows:
    ///     Sky::UpdateHDRValues (Fallout4.exe 1.10.155 0x140651CF0) calls GetBeginSunriseColors and GetEndSunsetColors
    ///     before GetTimes (FO4-NIGHT C9, C11). Fallout 4 only; the other modern games keep the authored climate bounds.
    /// </summary>
    public bool ImageSpaceBandsUseColorWindows { get; init; }

    /// <summary>
    ///     The IMGS a weather band falls back to when its IMSP entry is 0 or names no held record:
    ///     TESWeather::GetImageSpace (Fallout4.exe 0x140658330) returns form 0x167 (DefaultImageSpace; FO4-NIGHT C9).
    ///     Null where the fallback is unread (a missing band then keeps the base settings). A separate datum from
    ///     <see cref="ImageSpaceBandsUseColorWindows" /> (design review DR-13): the two are distinct read rules.
    /// </summary>
    public uint? ImageSpaceBandFallbackFormId { get; init; }

    /// <summary>
    ///     True when the cloud layers' PNAM colors and JNAM opacities are sampled over the same widened windows
    ///     as the NAM0 colors. A profile datum, not a switch: Skyrim and FO4 keep their existing behavior. New
    ///     Vegas's NAM0 windows were read (Sky::UpdateColors, FillColorBlend), but no read covers its cloud
    ///     colors (Clouds::Update and the sky shader's cloud color are Open), so its clouds stay on the authored
    ///     windows (FNV-DAYLIGHT design review DR-02); Fallout 3 shares that profile (FO3-SUN reports that its
    ///     Sky::UpdateColors cloud loop reuses FillColorBlend's widened weights, a follow-up for both games not
    ///     adopted here). TES4's cloud colors are NAM0 rows 9 and 2, which Sky::UpdateColors widens with every
    ///     other row (OB-SKYHDR C4-C7, C20).
    /// </summary>
    public required bool CloudColorUsesExtendedWindows { get; init; }

    /// <summary>
    ///     True when the fog day fraction samples the extended weather windows instead of the plain
    ///     climate daylight factor. Skyrim-only today (Sky::UpdateFog uses the same
    ///     fDaytimeColorExtension window as its colors); FO4's fog keeps the plain factor.
    /// </summary>
    public required bool WeatherDayUsesExtendedWindows { get; init; }

    /// <summary>The star-controller schedule for this game.</summary>
    public required StarVisibilityModel StarVisibility { get; init; }

    public static AtmosphereProfile ForGame(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Skyrim => Skyrim,
            BethesdaGame.Fallout4 => Fallout4,
            BethesdaGame.Fallout76 or BethesdaGame.Starfield => Fallout76,
            BethesdaGame.FalloutNewVegas => FalloutNewVegas,
            BethesdaGame.Fallout3 => Fallout3,
            BethesdaGame.Oblivion => Tes4,
            _ => Legacy
        };
    }
}
