using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     Resolves the scene "atmosphere" — sun direction plus sky / ambient / fog colors — from a game
///     hour and an optional WTHR / climate context. The viewer feeds the result into a shared GPU
///     constant buffer the lighting / sky / water shaders read (atmosphere roadmap Phase 2+).
///     <para>
///         GROUNDED (Phase 2b) against the decompiled Xbox 360 "MemDebug" XEX
///         (<c>tools/GhidraProject/atmosphere_decompiled.txt</c>). The structure here mirrors the engine:
///         <list type="bullet">
///             <item>
///                 climate timing bytes → hours via ×1/6 (<c>Sky::GetSunriseBegin</c> reads
///                 <c>climate+0x60</c> and multiplies by <c>0.16666667</c>; <c>TESClimate::Load</c> reads the
///                 6-byte TNAM into <c>climate+0x60</c>);
///             </item>
///             <item>
///                 NAM0 time-band order is Sunrise(0) / Day(1) / Sunset(2) / Night(3)
///                 (<c>TESWeather::GetCloudColor</c> defaults);
///             </item>
///             <item>
///                 the bands cross-fade within the sunrise / sunset windows (pivoting at each window
///                 midpoint) and Night is solid outside the daylight span (<c>Sky::FillColorBlend</c>).
///                 FNV's additional HighNoon color slot peaks at the engine's fixed 12:00 member, while
///                 four-band records hold Day through midday. Skyrim's exact ±0.5h and Fallout 4's
///                 load-order <c>fDaytimeColorExtension</c> (Fallout4.esm 2.0) are applied by <see cref="Resolve" />; see
///                 <see cref="SampleBand" />;
///             </item>
///             <item>
///                 directional sun intensity is the daylight fraction, 0 below the horizon
///                 (<c>Sun::Update</c>) — see <see cref="DaylightFraction" />.
///             </item>
///         </list>
///         The directional-light direction follows each game's recovered Sun::Update path
///         (<see cref="AtmosphereProfile.SunPath" />): the FO4 continuous path with its shadow floor, the
///         Skyrim and TES4 triangle waves, Morrowind’s fixed-Y/Z directional light, and the light vector Fallout 3 and New Vegas share
///         (<see cref="FalloutNewVegasSunLight" />), which differs from their sun disc
///         (<see cref="Resolved.SunBillboardDirection" />). Games without a recovered path keep the analytic
///         east-to-west arc. Lives in Core (not GUI-gated) so it is unit-testable.
///     </para>
/// </summary>
public static class AtmosphereState
{
    public enum WeatherBandKind
    {
        Night,
        EarlySunrise,
        Sunrise,
        LateSunrise,
        Day,
        HighNoon,
        EarlySunset,
        Sunset,
        LateSunset
    }

    // Sky::Sky copies the 12.0f static at 0x8200D910 into this+0x12c (0x8246EED4), and
    // Sky::FillColorBlend reads that member as the HighNoon color pivot. It is independent of CLMT.
    private const float ClassicColorNoonHour = 12f;

    /// <summary>
    ///     Apex of the analytic sun arc at solar noon, in radians (50°). The engine's sun path is a
    ///     triangle wave with a constant lateral offset — Sun::Update: X sweeps ±cb68 linearly across the day,
    ///     Z = |cb68| − |X|, Y = cb74 constant (atmosphere_decompiled.txt:1859-1895) — so its noon elevation is
    ///     atan(cb68/|cb74|), NOT the zenith; the .data constants aren't in the decompile artifacts, so the
    ///     exact engine apex is open. 50° matches the game's real-world setting (October, ~36°N ⇒ solar noon
    ///     ~45-50°) and restores vertical-surface N·L at midday: at the old 72° apex a wall facing the sun got
    ///     N·L ≤ cos72° = 0.31 and noon walls read darker than 6 PM ones (the reported "too dark at midday");
    ///     at 50° the same wall gets up to cos50° = 0.64.
    /// </summary>
    private const float PeakSunElevation = 50f * (MathF.PI / 180f);

    // Max fraction of the dome horizon replaced by the warm NAM0 "Horizon" band when the sun is at the
    // horizon (scaled down by sun elevation, so noon is untouched). Tuned for a visible-but-not-garish glow.
    private const float HorizonGlowStrength = 0.7f;

    // How far below the horizon the sun keeps feeding the horizon glow (civil twilight ends at ~6° solar
    // depression). Converted to a time window via the arc's horizon-crossing descent rate, this gives a
    // ~half-hour afterglow for a 14-hour day instead of the glow vanishing the instant the clock passes
    // sunset-end.
    private const float CivilTwilightDepthRadians = 6f * (MathF.PI / 180f);

    // Scene-scale fog fallback (world units) when the weather carries no FNAM distances.
    private const float DefaultFogNear = 4096f;
    private const float DefaultFogFar = 98304f;

    // --- Engine triangle-wave directional-light path (Sun::Update) --------------------------------------
    // FO4 (fo4_lighting_decompiled.txt) and FNV (atmosphere_decompiled.txt:1855-1896) share the same
    // sun-path shape: position = (x·fSunXExtreme, fSunYExtreme, |fSunXExtreme| − |x·fSunXExtreme|), with
    // x sweeping +1→−1 across the padded day leg and wrapping overnight.
    // FO4 engine defaults read from the Fallout4.exe image (SettingT statics; see the audit notes):
    // fSunXExtreme=400, fSunYExtreme=25, fSunAlphaTransTime=2h, fSunShadowMinAngle=30(°),
    // fSunShadowScale=0. The FO4 unit z is floored at fSunShadowMinAngle·DEG_TO_RAD — the engine compares
    // the unit-vector component against radians verbatim (≈ sin θ for small angles), reproduced exactly.
    private const float Fo4SunShadowMinAngleDegrees = 30f;

    // Default clear-day palette — placeholder for worldspaces with no WTHR NAM0 to drive the colors.
    private static readonly Vector3 DaySun = new(1.00f, 0.96f, 0.88f);
    private static readonly Vector3 DayAmbient = new(0.40f, 0.43f, 0.50f);
    private static readonly Vector3 NightAmbient = new(0.05f, 0.06f, 0.10f);
    private static readonly Vector3 DaySkyTop = new(0.25f, 0.45f, 0.75f);
    private static readonly Vector3 DaySkyHorizon = new(0.66f, 0.74f, 0.84f);
    private static readonly Vector3 DayFog = new(0.62f, 0.70f, 0.80f);
    private static readonly Vector3 NightTint = new(0.03f, 0.04f, 0.09f);

    // Twilight (sunrise/sunset) placeholder tints — used by the no-NAM0 palette so a worldspace without
    // authored weather still warms to orange at dawn/dusk instead of fading straight blue→night. Sunrise
    // and sunset share these (the look is symmetric). Warm low-sun light: orange horizon, muted purple
    // upper sky, warm fog + ambient. (When a weather DOES carry NAM0, its authored bands win.)
    private static readonly Vector3 TwilightSun = new(1.00f, 0.60f, 0.33f);
    private static readonly Vector3 TwilightAmbient = new(0.34f, 0.27f, 0.30f);
    private static readonly Vector3 TwilightSkyTop = new(0.38f, 0.36f, 0.52f);
    private static readonly Vector3 TwilightSkyHorizon = new(0.96f, 0.52f, 0.32f);
    private static readonly Vector3 TwilightFog = new(0.74f, 0.54f, 0.50f);

    /// <summary>
    ///     Applies one resolved scene transform to every color consumed by the procedural or authored
    ///     atmosphere geometry. Keeping this projection centralized prevents the shared b3 reflection
    ///     colors and the sky renderer's private b0 colors from drifting apart. The bias is deliberately
    ///     not clamped: Skyrim's shipped BSSky programs perform the raw HNAM[7] add before imagespace.
    /// </summary>
    internal static Resolved ApplySkyColorTransform(Resolved value, float scale, float bias)
    {
        var additive = new Vector3(bias);
        return value with
        {
            SkyTopColor = value.SkyTopColor * scale + additive,
            SkyLowerColor = value.SkyLowerColor * scale + additive,
            AuthoredHorizonColor = value.AuthoredHorizonColor * scale + additive,
            SkyHorizonColor = value.SkyHorizonColor * scale + additive
        };
    }

    /// <summary>
    ///     Interior-cell atmosphere from CELL XCLL lighting with LGTM lighting-template fallback —
    ///     engine model: interiors are lit by their AUTHORED ambient + directional + fog, with NO
    ///     time-of-day dependence (the previous exterior-sun fallback drove interiors to black at
    ///     night). Field precedence per value: cell XCLL when present, else the referenced lighting
    ///     template's DATA, else a neutral default. <paramref name="inheritanceFlags" /> bits force
    ///     specific fields to come from the TEMPLATE even when XCLL is present (Skyrim-style LTMP
    ///     inherit bits; FO3/FNV cells usually carry a full XCLL and no flags).
    ///     Dictionary keys are the shared XCLL/LGTM schema names (SubrecordCellAndMiscSchemas):
    ///     AmbientColor / DirectionalColor / FogColor / FogColorFar (packed
    ///     R|G&lt;&lt;8|B&lt;&lt;16), FogNear / FogFar / FogPow / FogMax (floats),
    ///     DirectionalRotationXY / DirectionalRotationZ (degrees, ints), DirectionalFade (float),
    ///     and Skyrim's six DirectionalAmbient* faces.
    /// </summary>
    public static Resolved ResolveInterior(
        IReadOnlyDictionary<string, object?>? cellLighting,
        IReadOnlyDictionary<string, object?>? templateLighting,
        uint inheritanceFlags = 0,
        bool lightingEnabled = true)
    {
        // Inherit bits (xEdit LTMP 'Inherit' flags): a set bit takes the field from the TEMPLATE.
        const uint inheritAmbient = 1u << 0;
        object? Pick(string key) => InteriorLightingFieldResolver.Resolve(
            key, cellLighting, templateLighting, inheritanceFlags).Value;

        static Vector3? AsColor(object? v)
        {
            return v switch
            {
                uint packed => new Vector3(packed & 0xFF, (packed >> 8) & 0xFF, (packed >> 16) & 0xFF) / 255f,
                int packed => new Vector3((uint)packed & 0xFF, ((uint)packed >> 8) & 0xFF,
                    ((uint)packed >> 16) & 0xFF) / 255f,
                _ => null
            };
        }

        static float? AsFloat(object? v)
        {
            return v switch
            {
                float f => f,
                double d => (float)d,
                int i => i,
                uint u => u,
                _ => null
            };
        }

        static ResolvedAmbientCube? AsDirectionalAmbientCube(
            IReadOnlyDictionary<string, object?>? lighting)
        {
            if (lighting is null)
            {
                return null;
            }

            Vector3? Face(string key)
            {
                return lighting.TryGetValue(key, out var value) ? AsColor(value) : null;
            }

            var positiveX = Face("DirectionalAmbientPositiveX");
            var negativeX = Face("DirectionalAmbientNegativeX");
            var positiveY = Face("DirectionalAmbientPositiveY");
            var negativeY = Face("DirectionalAmbientNegativeY");
            var positiveZ = Face("DirectionalAmbientPositiveZ");
            var negativeZ = Face("DirectionalAmbientNegativeZ");
            return positiveX.HasValue && negativeX.HasValue &&
                   positiveY.HasValue && negativeY.HasValue &&
                   positiveZ.HasValue && negativeZ.HasValue
                ? new ResolvedAmbientCube(
                    positiveX.Value, negativeX.Value,
                    positiveY.Value, negativeY.Value,
                    positiveZ.Value, negativeZ.Value)
                : null;
        }

        // Neutral defaults for a cell with neither XCLL nor a template (rare): readable gray ambient,
        // soft white top-down directional, fog effectively off.
        var ambient = AsColor(Pick("AmbientColor")) ?? new Vector3(0.33f, 0.33f, 0.33f);
        var directional = AsColor(Pick("DirectionalColor")) ?? new Vector3(0.45f, 0.45f, 0.45f);
        var fogColor = AsColor(Pick("FogColor")) ?? new Vector3(0.05f, 0.05f, 0.05f);
        var fogFarColor = AsColor(Pick("FogColorFar")) ?? fogColor;
        var fogNear = AsFloat(Pick("FogNear")) ?? DefaultFogNear;
        var fogFar = AsFloat(Pick("FogFar")) ?? DefaultFogFar;
        var fogPower = AsFloat(Pick("FogPower")) ?? 1f;
        var fade = AsFloat(Pick("DirectionalFade")) ?? 1f;
        var rotXy = AsFloat(Pick("DirectionalRotationXY")) ?? 0f;
        var rotZ = AsFloat(Pick("DirectionalRotationZ")) ?? 0f;
        var fogMaxOpacity = AsFloat(Pick("FogMax")) ?? 1f;
        // Skyrim XCLL carries the six directional ambient faces inline. If ambient is inherited,
        // do not leak the cell's cube over a template's uniform ambient color; a null cube makes
        // the shader use that resolved uniform ambient. (Skyrim LGTM stores its cube separately in
        // DALC, which is outside this dictionary.)
        var directionalAmbient = (inheritanceFlags & inheritAmbient) != 0
            ? AsDirectionalAmbientCube(templateLighting)
            : AsDirectionalAmbientCube(cellLighting) ?? AsDirectionalAmbientCube(templateLighting);

        // Directional-light direction from the authored XY/Z rotations (degrees). Structural stand-in
        // pending an engine decompile of the interior directional setup: yaw = Z, pitch = XY below
        // horizontal, defaulting to a steep top-down light (rot 0/0 → straight down) — the engine's
        // interior directional is a downlight unless authored otherwise. Returned as a TO-LIGHT vector
        // to match the exterior sun convention.
        var pitchRad = (90f - Math.Clamp(rotXy, -89f, 89f)) * (MathF.PI / 180f);
        var yawRad = rotZ * (MathF.PI / 180f);
        var dir = new Vector3(
            MathF.Cos(pitchRad) * MathF.Cos(yawRad),
            MathF.Cos(pitchRad) * MathF.Sin(yawRad),
            MathF.Sin(pitchRad));
        dir = dir.LengthSquared() > 1e-6f ? Vector3.Normalize(dir) : Vector3.UnitZ;

        // A degenerate authored range means the cell wants NO fog — FO3/FNV interiors very commonly
        // author XCLL FogNear == FogFar == 0, which the engine reads as "fog disabled". Converting
        // it to a 1-unit ramp (the old behaviour) saturated the fog term for every fragment past one
        // world unit and painted the whole room flat fog colour: the reported interior "hard cutoff".
        var fogEnabled = fogFar > fogNear;
        if (!fogEnabled)
        {
            fogNear = DefaultFogNear;
            fogFar = DefaultFogFar;
        }

        var sunColor = lightingEnabled ? directional * Math.Clamp(fade, 0f, 4f) : Vector3.Zero;
        return new Resolved(
            dir,
            dir,
            sunColor,
            lightingEnabled ? 1f : 0f,
            ambient,
            fogColor, // interiors have no sky: the fog color doubles as the void/background tint
            fogColor,
            fogColor,
            fogFarColor,
            fogNear,
            fogFar,
            MathF.Max(fogPower, 0.01f),
            // Max fog opacity. A fully opaque interior far-fog is a hard wall: past FogFar nothing
            // is visible at all, which is what made rooms unreadable when the camera started back
            // from the geometry. Cells that authored no usable range get none of it.
            fogEnabled ? Math.Clamp(fogMaxOpacity, 0f, 1f) : 0f,
            Vector4.One,
            Vector4.Zero,
            Vector4.One,
            Vector4.One,
            0f,
            0f,
            directionalAmbient,
            fogColor,
            fogColor);
    }

    /// <summary>
    ///     Resolves the atmosphere for <paramref name="gameHour" /> (0..24, wrapped). When
    ///     <paramref name="lightingEnabled" /> is false the sun contribution is zeroed so a shader can
    ///     fall back to flat shading. When <paramref name="weather" /> carries WTHR NAM0 colors they
    ///     drive the sky/ambient/sun/fog colors via the engine's time-band blend; otherwise a placeholder
    ///     day↔night palette is used. <paramref name="weather" /> also supplies fog distances (FNAM).
    /// </summary>
    public static Resolved Resolve(
        float gameHour,
        WeatherRecord? weather = null,
        ClimateTiming? climate = null,
        bool lightingEnabled = true,
        BethesdaGame game = BethesdaGame.Unknown,
        float? sunXExtreme = null,
        float? sunYExtreme = null,
        float? sunAlphaTransitionHours = null,
        float? sunZExtreme = null)
    {
        var hour = WrapHour(gameHour);
        var (srB, srE, ssB, ssE) = NormalizeWindows(climate ?? ClimateTiming.Default);
        var normalizedClimate = new ClimateTiming(srB, srE, ssB, ssE,
            (climate ?? ClimateTiming.Default).MoonPhaseDays)
        {
            // Carried through normalization so the star schedule widens by the same authored extension.
            DaytimeColorExtensionHours = (climate ?? ClimateTiming.Default).DaytimeColorExtensionHours
        };
        var sunProfile = SkySunProfile.ForGame(game);
        var atmosphere = AtmosphereProfile.ForGame(game);
        // TES3 reads floats from the weather INI. Its path uses the raw clock even for a
        // noon-or-later sunrise that another engine's CLMT normalization would move.
        var sunClock = atmosphere.SunPath == SunPathModel.MorrowindDirectionalLight
            ? climate ?? (ClimateTiming.MorrowindDefault with { MorrowindDaylight = weather?.MorrowindSunDisc?.Daylight })
            : normalizedClimate;

        // Skyrim (0.5 h) and Fallout 4 (the load order's GMST: Fallout4.esm 2.0, exe default 0.5; FO4-NIGHT K1,
        // Inferred) widen weather-color interpolation by fDaytimeColorExtension. This is
        // independent of the sun's real horizon/daylight window: colors begin fading in before sunrise
        // and finish after sunset, while directional intensity continues to use the unextended span.
        // FO4 retail proof: Sky::GetBeginSunriseColors subtracts the setting and clamps at 0, while
        // Sky::GetEndSunsetColors adds it and clamps at 23.99 (Fallout4.exe 0x140658080/0x140658200);
        // the setting object's default at 0x143718C00 is float32 0.5 (a GameSetting: the load order's GMST applies).
        // Oblivion widens every NAM0 row the same way
        // (0x53FC10/0x53FC90) by the load order's fDaytimeColorExtension (OB-SKYHDR C20).
        var (weatherSrB, weatherSsE) = ExtendWeatherColorWindow(game, climate, srB, ssE);

        var sunDir = SunDirection(hour, srB, ssE);
        var sunBillboardDir = sunDir;
        // Recovered Sun::Update alpha is centered on the climate sunrise/sunset midpoints and uses
        // fSunAlphaTransTime as its full transition width. That is distinct from the authored color
        // windows. Families without a recovered Sun path retain the previous windowed approximation.
        var day = sunProfile.HasRecoveredTriangleProjection
            ? sunProfile.ResolveVisibility(hour, sunClock, sunAlphaTransitionHours)
            : DaylightFraction(hour, srB, srE, ssB, ssE);
        var rawBillboardPosition = Vector3.Zero;
        if (sunProfile.HasRecoveredTriangleProjection)
        {
            rawBillboardPosition = sunProfile.ResolveTrianglePosition(
                hour, sunClock, sunXExtreme, sunYExtreme, sunAlphaTransitionHours);
            if (rawBillboardPosition.LengthSquared() > 1e-6f)
            {
                sunBillboardDir = Vector3.Normalize(rawBillboardPosition);
            }
        }

        // Colors: when the weather carries NAM0 time-band colors, blend those by the hour via the
        // engine's windowed scheme (Sky::FillColorBlend); otherwise fall back to the placeholder day↔night
        // palette. CONFIRMED category indices (Sky::UpdateColors special-cases Ambient=3 / Sunlight=4 for
        // the lighting scale; SkyUpper=0 / Fog=1 / SkyLower=7 per xEdit, corroborated by the 10-category
        // upload loop). Per channel: a missing/short NAM0 index falls back to the placeholder for that
        // channel only.
        Vector3 sunColorBase, ambient, skyTop, skyLower, authoredHorizon, skyHorizon, fogColor, fogFarColor;
        if (weather is { RenderColors.Count: > 0 } wc)
        {
            sunColorBase = BandOr(wc, WeatherColorType.Sunlight, hour, weatherSrB, srE, ssB, weatherSsE, DaySun);
            ambient = BandOr(wc, WeatherColorType.Ambient, hour, weatherSrB, srE, ssB, weatherSsE,
                Vector3.Lerp(NightAmbient, DayAmbient, day));
            skyTop = BandOr(wc, WeatherColorType.SkyUpper, hour, weatherSrB, srE, ssB, weatherSsE,
                Vector3.Lerp(NightTint, DaySkyTop, day));
            skyLower = BandOr(wc, WeatherColorType.SkyLower, hour, weatherSrB, srE, ssB, weatherSsE,
                Vector3.Lerp(NightTint, DaySkyHorizon, day));
            authoredHorizon = BandOr(wc, WeatherColorType.Horizon, hour, weatherSrB, srE, ssB, weatherSsE, skyLower);
            // Normal above-water Oblivion and Fallout domes consume this row at every hour.
            skyHorizon = game is BethesdaGame.Morrowind or BethesdaGame.Oblivion or BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas
                ? authoredHorizon
                : Vector3.Lerp(skyLower, authoredHorizon, HorizonGlow(hour, srB, ssE, sunDir.Z) * HorizonGlowStrength);
            fogColor = BandOr(wc, WeatherColorType.Fog, hour, weatherSrB, srE, ssB, weatherSsE,
                Vector3.Lerp(NightTint, DayFog, day));
            // Skyrim's NiFogProperty receives two distinct authored colors. Category 12 is far fog;
            // category 2 is unrelated (and all-zero in SkyrimClear). Older ten-category weather falls
            // back to near=far, preserving its single-color fog path.
            fogFarColor = BandOr(wc, WeatherColorType.FogFar, hour, weatherSrB, srE, ssB, weatherSsE, fogColor);
        }
        else
        {
            // Placeholder palette with explicit sunrise/sunset phases (same windowed scheme as the NAM0
            // path) so a worldspace with NO authored NAM0 weather still shows a warm dawn/dusk instead of
            // fading straight blue→night. Sunrise and sunset share the twilight tints. The sun BASE warms
            // through the windows; the daylight-fraction fade (sunColor = base * day, below) still dims it
            // to near-zero at the horizon, so the directional reads as a low, warm sunrise/sunset light.
            sunColorBase = SampleBandV(DaySun, TwilightSun, DaySun, TwilightSun, hour, srB, srE, ssB, ssE);
            ambient = SampleBandV(NightAmbient, TwilightAmbient, DayAmbient, TwilightAmbient, hour, srB, srE, ssB, ssE);
            skyTop = SampleBandV(NightTint, TwilightSkyTop, DaySkyTop, TwilightSkyTop, hour, srB, srE, ssB, ssE);
            skyHorizon = SampleBandV(NightTint, TwilightSkyHorizon, DaySkyHorizon, TwilightSkyHorizon, hour, srB, srE,
                ssB, ssE);
            skyLower = skyHorizon;
            authoredHorizon = skyHorizon;
            fogColor = SampleBandV(NightTint, TwilightFog, DayFog, TwilightFog, hour, srB, srE, ssB, ssE);
            fogFarColor = fogColor;
        }

        // Skyrim+/FO4 light exteriors from the weather's full DALC directional-ambient cube, not
        // the NAM0 "Ambient" row — FO4 authors that row near-black (CommonwealthClear Night = (2,2,2)
        // vs its DALC night mean ≈ (18,26,34)), which rendered FO4 nights pitch black. Retain all six
        // signed directions for GPU normal-dependent shading; AmbientColor carries only the mean as
        // a compatibility fallback for legacy/CPU consumers. FO3/FNV carry no DALC and stay unchanged.
        // Fallout 76 does not consume it (below).
        ResolvedAmbientCube? directionalAmbient = null;
        if (weather?.DirectionalAmbientCubes is { } authoredCubes)
        {
            directionalAmbient = SampleDirectionalAmbientCube(
                authoredCubes, hour, weatherSrB, srE, ssB, weatherSsE);
            ambient = directionalAmbient.Value.Mean;
        }
        else if (weather?.DirectionalAmbient is { } ambientCube)
        {
            ambient = SampleBand(ambientCube, hour, weatherSrB, srE, ssB, weatherSsE);
        }

        // Fallout 76's lighting programs do not evaluate the DALC cube; its exteriors are lit by the sky term
        // (Fallout76ExteriorAmbient). Without the image spaces here the flat value takes the engine's default slot;
        // the world view, which holds them, applies the hour's scales.
        if (Fallout76ExteriorAmbient.AppliesTo(game, weather))
        {
            ambient = Fallout76ExteriorAmbient.StoredFlat(Fallout76ExteriorAmbient.CreateTerm(
                authoredHorizon, skyLower, skyTop, Fallout76ExteriorAmbient.DefaultScales.Level));
        }

        // Directional light color + direction, per engine family:
        //
        // FO4-family (weather carries DALC — the modern-weather marker): DECOMPILE-GROUNDED in FO4
        // Sun::Update (tools/GhidraProject/fo4_lighting_decompiled.txt) — the scene's directional light
        // follows ONE CONTINUOUS 24-hour path; there is NO sun→moon handover and no dusk snap:
        //   * horizontal x runs +1→−1 across the "day leg" (sunriseMid−1h .. sunsetMid+1h, the
        //     fSunAlphaTransTime=2h padding) and wraps −1→+1 across the night leg — continuous at
        //     both edges (the night light re-crosses the zenith ~1am, which reads as moonlight);
        //   * position = (x·fSunXExtreme, fSunYExtreme, |fSunXExtreme|−|x·fSunXExtreme|) — a
        //     triangle-wave arc, near-overhead at noon (defaults 400/25 → apex ≈ 86°);
        //   * the normalized z is FLOORED at fSunShadowMinAngle(30°)·DEG_TO_RAD — the light (and its
        //     shadows) never drops below ~31° elevation. The engine compares the unit-vector z against
        //     radians verbatim; reproduced exactly.
        //   * the color is the UNSCALED NAM0 Sunlight band — the night rows carry the authored
        //     moonlight blue (CommonwealthClear (53,70,87)); the engine never multiplies it by a
        //     daylight factor (day/night look = band authoring). The previous hard flip to the moon
        //     billboard's direction at day==0 was the round-11 stand-in — it caused the user-visible
        //     "lighting snaps to the moon" and is refuted by the decompile.
        //
        // New Vegas (FNV-DAYLIGHT, X360 MemDebug 2010-8-22 and PC 1.4, both Read): Sun::Update copies
        // SkyColor[3], SkyColor[4] and SunSpecularColor into the sun light's m_kAmb, m_kDiff and m_kSpec
        // UNSCALED (X360 0x82475748..0x824757C0); nothing multiplies the light's colors by the disc alpha. The
        // light shades from FalloutNewVegasSunLight.Direction at every hour, not from the disc. The night light
        // is Inferred from the code path (no dump runs at night; O-7). Without an authored NAM0 Sunlight row the
        // placeholder palette keeps the daylight fade (its night slot is the day sun): stated approximation
        // A-12 (design review DR-03). SunIntensity stays the disc visibility for its other consumers (A-1).
        // Fallout 3 runs the same Sun::Update, FillColorBlend and Lighting30 code (Fallout3_PC.exe 0x6C92D0,
        // 0x6C2DD0, 0xBDA820; FO3-SUN), so it takes the same path through AtmosphereProfile.Fallout3.
        Vector3 sunColor;
        var sunIntensity = lightingEnabled ? day : 0f;
        var sunColorAuthored = weather is { RenderColors.Count: > (int)WeatherColorType.Sunlight };
        if (game == BethesdaGame.Oblivion && weather is not null && !sunColorAuthored)
        {
            // A constructed TESWeather's NAM0 array starts at zero (0x4EE81F–0x4EE847).
            sunColorBase = Vector3.Zero;
        }
        if (lightingEnabled && atmosphere.SunPath == SunPathModel.Fo4Continuous)
        {
            sunDir = Fo4SunPathDirection(
                hour, srB, srE, ssB, ssE, sunXExtreme, sunYExtreme, sunAlphaTransitionHours);
            sunColor = atmosphere.SunColorScaledByDaylight ? sunColorBase * day : sunColorBase;
        }
        else
        {
            // FO3/FNV: Sun::Update's own light vector with the Fallout GMST constants, normalize(x, 100, 100)
            // under the masters' 800 / -100 / -100, at every hour; the disc keeps the triangle position
            // (sunBillboardDir). Other non-DALC games keep the analytic arc until their constants are extracted
            // (SunPathModel.AnalyticArc).
            if (atmosphere.SunPath == SunPathModel.SkyrimTriangleWave)
            {
                sunDir = SkyrimSunPathDirection(
                    hour, srB, srE, ssB, ssE, sunXExtreme, sunYExtreme, sunAlphaTransitionHours);
            }
            else if (atmosphere.SunPath == SunPathModel.MorrowindDirectionalLight)
            {
                // The D3D8 light receives matrix column zero at 0x6BACC8. BMT uses the
                // surface-to-light direction. Only the billboard has a varying Z.
                sunDir = Vector3.Normalize(rawBillboardPosition with { Z = -sunProfile.DefaultSunZExtreme });
            }
            else if (atmosphere.SunPath == SunPathModel.FalloutNewVegasLight)
            {
                sunDir = sunProfile.ResolveNewVegasLightDirection(
                    hour, normalizedClimate, sunXExtreme, sunYExtreme, sunZExtreme, sunAlphaTransitionHours);
            }
            else if (atmosphere.SunPath == SunPathModel.Tes4TriangleWave)
            {
                sunDir = Tes4SunPathDirection(
                    hour, srB, srE, ssB, ssE, sunXExtreme, sunYExtreme, sunAlphaTransitionHours);
            }

            if (!lightingEnabled)
            {
                sunColor = Vector3.Zero;
            }
            else if (atmosphere.SunColorScaledByDaylight || !sunColorAuthored)
            {
                sunColor = sunColorBase * day;
            }
            else
            {
                sunColor = sunColorBase;
            }
        }

        // Distance fog (grounded in Sky::UpdateFog): resolve WTHR FNAM day/night pairs for near, far,
        // power, and (when present) maximum opacity. Skyrim uses the same fDaytimeColorExtension=.5h
        // window as its colors; older families retain the existing daylight factor. A 2-float FNAM is
        // used verbatim; with none, scene-scale defaults stand in.
        var fogNear = DefaultFogNear;
        var fogFar = DefaultFogFar;
        var fogPower = 1f;
        var fogMaxOpacity = 1f;
        var weatherDay = atmosphere.WeatherDayUsesExtendedWindows
            ? DaylightFraction(hour, weatherSrB, srE, ssB, weatherSsE)
            : day;
        if (weather?.MorrowindFogDepthWindow is { } depthWindow)
        {
            weatherDay = DaylightFraction(hour, depthWindow.SunriseBegin, depthWindow.SunriseEnd,
                depthWindow.SunsetBegin, depthWindow.SunsetEnd);
        }

        if (weather is { FogDistances.Count: >= 4 } wf)
        {
            fogNear = Lerp1(wf.FogDistances[2], wf.FogDistances[0], weatherDay); // night → day
            fogFar = Lerp1(wf.FogDistances[3], wf.FogDistances[1], weatherDay);
            if (wf.FogDistances.Count >= 6)
            {
                fogPower = Lerp1(wf.FogDistances[5], wf.FogDistances[4], weatherDay);
            }

            if (wf.FogDistances.Count >= 8)
            {
                fogMaxOpacity = Lerp1(wf.FogDistances[7], wf.FogDistances[6], weatherDay);
            }
        }
        else if (weather is { FogDistances.Count: >= 2 } w && w.FogDistances[1] > w.FogDistances[0])
        {
            fogNear = w.FogDistances[0];
            fogFar = w.FogDistances[1];
        }

        // Retain source admission before generic range/power repair. No new route may turn
        // an authored zero/invalid range into supported fog merely because a fallback repaired it.
        var hasUnmodifiedFnvAdtFogSource = FnvActiveAdtFog.HasUnmodifiedWeatherSource(
            game, weather?.FogDistances);

        if (fogFar <= fogNear)
        {
            fogFar = fogNear + 1f; // keep the near→far ramp non-degenerate
        }

        fogPower = MathF.Max(fogPower, 0.01f);
        fogMaxOpacity = Math.Clamp(fogMaxOpacity, 0f, 1f);

        var sunDisc = BandOr4(weather, WeatherColorType.Sun, hour, weatherSrB, srE, ssB, weatherSsE,
            new Vector4(sunColorBase, 1f));
        // TESWeather initializes all 160 NAM0 bytes to zero (TES4 0x4EE81F). An existing
        // weather without the stars row therefore contributes black RGB and zero padding.
        var missingStarColor = game == BethesdaGame.Oblivion && weather is not null
            ? Vector4.Zero
            : new Vector4(0.45f, 0.50f, 0.62f, 1f);
        var stars = BandOr4(weather, WeatherColorType.Stars, hour, weatherSrB, srE, ssB, weatherSsE,
            missingStarColor);
        // TES5 stores NAM2 at native row 16 and NAM3 at row 15. Their position relative to NAM0 matters.
        var sunGlareBand = weather?.LoadedSkyrimColors is { } skyrimSun ? skyrimSun[(int)WeatherColorType.SunGlare] : weather?.SunGlareColor;
        var moonGlareBand = weather?.LoadedSkyrimColors is { } skyrimMoon ? skyrimMoon[(int)WeatherColorType.MoonGlare] : weather?.MoonGlareColor;
        var sunGlare = sunGlareBand is { } authoredSunGlare
            ? SampleBand4(authoredSunGlare, hour, weatherSrB, srE, ssB, weatherSsE)
            : BandOr4(weather, WeatherColorType.SunGlare, hour, weatherSrB, srE, ssB, weatherSsE,
                sunDisc);
        var moonGlare = moonGlareBand is { } authoredMoonGlare
            ? SampleBand4(authoredMoonGlare, hour, weatherSrB, srE, ssB, weatherSsE)
            : BandOr4(weather, WeatherColorType.MoonGlare, hour, weatherSrB, srE, ssB, weatherSsE,
                Vector4.One);
        var sunGlareIntensity = (weather?.Data?.SunGlare ?? 255) / 255f;
        var starVisibility = ResolveStarVisibility(hour, normalizedClimate, game, weather?.MorrowindStars);

        var resolved = new Resolved(sunDir, sunBillboardDir, sunColor, sunIntensity, ambient, skyTop, skyHorizon,
            fogColor, fogFarColor, fogNear, fogFar, fogPower, fogMaxOpacity,
            sunDisc, stars, sunGlare, moonGlare, sunGlareIntensity, starVisibility, directionalAmbient,
            skyLower, authoredHorizon)
        {
            HasUnmodifiedFnvAdtFogSource = hasUnmodifiedFnvAdtFogSource
        };
        return game == BethesdaGame.Morrowind && weather?.MorrowindSunDisc is { } disc
            ? WithMorrowindSunDisc(resolved, hour, disc, disc, 1f, 1f)
            : resolved;
    }

    /// <summary>
    ///     Resolves both sides of the runtime <c>Sky</c> weather transition and blends the sampled
    ///     per-frame atmosphere with <paramref name="currentWeatherWeight" />. This keeps all WTHR
    ///     consumers—sky/fog colors, celestial rows, <c>DATA.SunGlare</c>, and DALC—on the same
    ///     authoritative current/outgoing weight instead of transitioning image-space in isolation.
    /// </summary>
    public static Resolved ResolveWeatherTransition(
        float gameHour,
        WeatherRecord? currentWeather,
        WeatherRecord? outgoingWeather,
        float currentWeatherWeight,
        ClimateTiming? climate = null,
        bool lightingEnabled = true,
        BethesdaGame game = BethesdaGame.Unknown,
        float? sunXExtreme = null,
        float? sunYExtreme = null,
        float? sunAlphaTransitionTime = null,
        float? sunZExtreme = null)
    {
        var current = Resolve(gameHour, currentWeather, climate, lightingEnabled, game,
            sunXExtreme, sunYExtreme, sunAlphaTransitionTime, sunZExtreme);
        if (outgoingWeather is null)
        {
            return current;
        }

        var outgoing = Resolve(gameHour, outgoingWeather, climate, lightingEnabled, game,
            sunXExtreme, sunYExtreme, sunAlphaTransitionTime, sunZExtreme);
        var t = Math.Clamp(currentWeatherWeight, 0f, 1f);

        static ResolvedAmbientCube Uniform(Vector3 value)
        {
            return new ResolvedAmbientCube(
                value, value, value, value, value, value);
        }

        static ResolvedAmbientCube BlendCube(
            ResolvedAmbientCube outgoing,
            ResolvedAmbientCube current,
            float weight)
        {
            return new ResolvedAmbientCube(
                Vector3.Lerp(outgoing.PositiveX, current.PositiveX, weight),
                Vector3.Lerp(outgoing.NegativeX, current.NegativeX, weight),
                Vector3.Lerp(outgoing.PositiveY, current.PositiveY, weight),
                Vector3.Lerp(outgoing.NegativeY, current.NegativeY, weight),
                Vector3.Lerp(outgoing.PositiveZ, current.PositiveZ, weight),
                Vector3.Lerp(outgoing.NegativeZ, current.NegativeZ, weight));
        }

        ResolvedAmbientCube? ambientCube = (outgoing.DirectionalAmbient, current.DirectionalAmbient) switch
        {
            (null, null) => null,
            ({ } from, { } to) => BlendCube(from, to, t),
            ({ } from, null) => BlendCube(from, Uniform(current.AmbientColor), t),
            (null, { } to) => BlendCube(Uniform(outgoing.AmbientColor), to, t)
        };

        var resolved = new Resolved(
            Vector3.Lerp(outgoing.SunWorldDirection, current.SunWorldDirection, t),
            Vector3.Lerp(outgoing.SunBillboardDirection, current.SunBillboardDirection, t),
            Vector3.Lerp(outgoing.SunColor, current.SunColor, t),
            Lerp1(outgoing.SunIntensity, current.SunIntensity, t),
            Vector3.Lerp(outgoing.AmbientColor, current.AmbientColor, t),
            Vector3.Lerp(outgoing.SkyTopColor, current.SkyTopColor, t),
            Vector3.Lerp(outgoing.SkyHorizonColor, current.SkyHorizonColor, t),
            Vector3.Lerp(outgoing.FogColor, current.FogColor, t),
            Vector3.Lerp(outgoing.FogFarColor, current.FogFarColor, t),
            Lerp1(outgoing.FogNear, current.FogNear, t),
            Lerp1(outgoing.FogFar, current.FogFar, t),
            Lerp1(outgoing.FogPower, current.FogPower, t),
            Lerp1(outgoing.FogMaxOpacity, current.FogMaxOpacity, t),
            Vector4.Lerp(outgoing.SunDiscColor, current.SunDiscColor, t),
            Vector4.Lerp(outgoing.StarsColor, current.StarsColor, t),
            Vector4.Lerp(outgoing.SunGlareColor, current.SunGlareColor, t),
            Vector4.Lerp(outgoing.MoonGlareColor, current.MoonGlareColor, t),
            Lerp1(outgoing.SunGlareIntensity, current.SunGlareIntensity, t),
            Lerp1(outgoing.StarVisibility, current.StarVisibility, t),
            ambientCube,
            Vector3.Lerp(outgoing.SkyLowerColor, current.SkyLowerColor, t),
            Vector3.Lerp(outgoing.AuthoredHorizonColor, current.AuthoredHorizonColor, t))
        {
            // Conservatively require both supplied weather sources, even at a transition endpoint.
            HasUnmodifiedFnvAdtFogSource = float.IsFinite(currentWeatherWeight) &&
                                           outgoing.HasUnmodifiedFnvAdtFogSource && current.HasUnmodifiedFnvAdtFogSource
        };
        if (game == BethesdaGame.Morrowind && currentWeather?.MorrowindSunDisc is { } incoming &&
            outgoingWeather.MorrowindSunDisc is { } prior)
        {
            return WithMorrowindSunDisc(resolved, WrapHour(gameHour), incoming, prior, t,
                currentWeather.MorrowindCloudMaximumPercent ?? 1f);
        }

        return resolved;
    }

    private static Resolved WithMorrowindSunDisc(Resolved state, float hour, MorrowindSunDiscSettings incoming,
        MorrowindSunDiscSettings prior, float progress, float cloudMaximum)
    {
        var clock = incoming.Daylight;
        var sunsetColor = Vector3.Lerp(ToVec(prior.SunsetColor), ToVec(incoming.SunsetColor), progress);
        // 0x43FBEB..0x43FD4C. A zero-width tint window switches colours at sunset.
        var tint = hour >= clock.SunsetBegin ? 1f : hour <= incoming.TintStart ? 0f
            : (hour - incoming.TintStart) / (clock.SunsetBegin - incoming.TintStart);
        var rgb = MorrowindSkyAtmosphere.VertexColor(Vector3.Lerp(Vector3.One, sunsetColor, tint));
        var day = DaylightFraction(hour, clock.SunriseBegin, clock.SunriseEnd, clock.SunsetBegin, clock.SunsetEnd);
        // The sunset triplet uses ordinary progress; Glare View reaches its endpoint at the
        // incoming weather's Clouds Maximum Percent (0x43FE69). The native pass then packs RGBA.
        var glareWeight = progress <= 0f ? 0f : progress < cloudMaximum ? progress / cloudMaximum : 1f;
        var glare = Lerp1(prior.GlareView, incoming.GlareView, glareWeight);
        var opacity = MathF.Round(Math.Clamp(MathF.Min(day, glare), 0f, 1f) * 255f) / 255f;
        var color = new Vector4(rgb, 1f);
        return state with { SunDiscColor = color, SunGlareColor = color, MorrowindSunBillboardAlpha = opacity };
    }

    /// <summary>Samples every authored DALC face with the same game-time schedule as weather colors.</summary>
    internal static ResolvedAmbientCube SampleDirectionalAmbientCube(
        WeatherTimeBands<WeatherAmbientCube> bands,
        float hour,
        float srB,
        float srE,
        float ssB,
        float ssE)
    {
        static ResolvedAmbientCube Convert(WeatherAmbientCube cube)
        {
            return new ResolvedAmbientCube(
                ToVec(cube.PositiveX), ToVec(cube.NegativeX),
                ToVec(cube.PositiveY), ToVec(cube.NegativeY),
                ToVec(cube.PositiveZ), ToVec(cube.NegativeZ));
        }

        var night = Convert(bands.Night);
        var sunrise = Convert(bands.Sunrise);
        var day = Convert(bands.Day);
        var sunset = Convert(bands.Sunset);

        if (bands.HasModernTransitions)
        {
            return SampleModernAmbientCube(
                night,
                Convert(bands.EarlySunrise ?? bands.Sunrise),
                sunrise,
                Convert(bands.LateSunrise ?? bands.Sunrise),
                day,
                Convert(bands.EarlySunset ?? bands.Sunset),
                sunset,
                Convert(bands.LateSunset ?? bands.Sunset),
                hour, srB, srE, ssB, ssE);
        }

        ResolvedAmbientCube? highNoon = bands.HighNoon is { } high ? Convert(high) : null;
        return SampleAmbientCube(night, sunrise, day, sunset, hour, srB, srE, ssB, ssE, highNoon);
    }

    private static ResolvedAmbientCube SampleAmbientCube(
        ResolvedAmbientCube night,
        ResolvedAmbientCube sunrise,
        ResolvedAmbientCube day,
        ResolvedAmbientCube sunset,
        float hour,
        float srB,
        float srE,
        float ssB,
        float ssE,
        ResolvedAmbientCube? highNoon)
    {
        Vector3 Face(Func<ResolvedAmbientCube, Vector3> select)
        {
            return SampleBandV(select(night), select(sunrise), select(day), select(sunset),
                hour, srB, srE, ssB, ssE, highNoon is { } high ? select(high) : null);
        }

        return new ResolvedAmbientCube(
            Face(static c => c.PositiveX), Face(static c => c.NegativeX),
            Face(static c => c.PositiveY), Face(static c => c.NegativeY),
            Face(static c => c.PositiveZ), Face(static c => c.NegativeZ));
    }

    private static ResolvedAmbientCube SampleModernAmbientCube(
        ResolvedAmbientCube night,
        ResolvedAmbientCube earlySunrise,
        ResolvedAmbientCube sunrise,
        ResolvedAmbientCube lateSunrise,
        ResolvedAmbientCube day,
        ResolvedAmbientCube earlySunset,
        ResolvedAmbientCube sunset,
        ResolvedAmbientCube lateSunset,
        float hour,
        float srB,
        float srE,
        float ssB,
        float ssE)
    {
        Vector3 Face(Func<ResolvedAmbientCube, Vector3> select)
        {
            return SampleModernBandV(
                select(night), select(earlySunrise), select(sunrise), select(lateSunrise), select(day),
                select(earlySunset), select(sunset), select(lateSunset), hour, srB, srE, ssB, ssE);
        }

        return new ResolvedAmbientCube(
            Face(static c => c.PositiveX), Face(static c => c.NegativeX),
            Face(static c => c.PositiveY), Face(static c => c.NegativeY),
            Face(static c => c.PositiveZ), Face(static c => c.NegativeZ));
    }

    // Clamps a climate's sunrise/sunset bounds to a strictly-ordered day (srB < srE < ssB < ssE, all in
    // [0,24]) so odd or partial climate data can never invert or collapse a window — every downstream
    // denominator (window widths and half-widths) is then provably positive.
    private static (float srB, float srE, float ssB, float ssE) NormalizeWindows(ClimateTiming t)
    {
        var srB = Math.Clamp(t.SunriseBeginHour, 0f, 11f);
        var srE = Math.Clamp(t.SunriseEndHour, srB + 0.1f, 11.5f);
        var ssE = Math.Clamp(t.SunsetEndHour, srE + 0.2f, 24f);
        var ssB = Math.Clamp(t.SunsetBeginHour, srE + 0.1f, ssE - 0.1f);
        return (srB, srE, ssB, ssE);
    }

    /// <summary>
    ///     The recovered fDaytimeColorExtension default in hours: Skyrim and FO4 (Fallout4.exe 0x143718C00), New Vegas
    ///     (FNV-DAYLIGHT C3) and Oblivion's exe default (ctor 0x9E5FC0; OB-SKYHDR C20) are all float32 0.5.
    /// </summary>
    internal const float DefaultDaytimeColorExtensionHours = 0.5f;

    /// <summary>
    ///     GetBeginSunriseColors / GetEndSunsetColors: <c>max(srB - e, 0)</c> and <c>min(ssE + e, 23.99)</c> for a game
    ///     whose profile widens its color windows, e the load order's extension where the profile reads it, else the
    ///     recovered 0.5 h. The IMGS band schedule shares it for Fallout 4 (WeatherImageSpaceEvaluator, FO4-NIGHT).
    /// </summary>
    internal static (float sunriseBegin, float sunsetEnd) ExtendWeatherColorWindow(
        BethesdaGame game, ClimateTiming? timing, float sunriseBegin, float sunsetEnd)
    {
        // FO76/Starfield retain the modern eight-band record layout, but this timing offset has only
        // been recovered from Skyrim, FO4, New Vegas, Fallout 3 and Oblivion binaries. Keep unproven families on
        // authored CLMT bounds (AtmosphereProfile.ExtendsWeatherColorWindow).
        var profile = AtmosphereProfile.ForGame(game);
        if (!profile.ExtendsWeatherColorWindow)
        {
            return (sunriseBegin, sunsetEnd);
        }

        // Oblivion reads the extension from its Setting (0xB36668; exe default 0.5, Oblivion.esm authors 1.0;
        // OB-SKYHDR C20), Fallout 4 from its GameSetting (Fallout4.esm 2.0; FO4-NIGHT K1). The other extending
        // games keep the recovered 0.5 h constant.
        var daytimeColorExtension = profile.UsesAuthoredDaytimeColorExtension
                                    && timing?.DaytimeColorExtensionHours is { } authored
                                    && float.IsFinite(authored)
            ? authored
            : DefaultDaytimeColorExtensionHours;
        return (
            MathF.Max(0f, sunriseBegin - daytimeColorExtension),
            MathF.Min(23.99f, sunsetEnd + daytimeColorExtension));
    }

    // Cloud RGB follows the weather weights registered by Sky::UpdateColors for the game.
    private static (float sunriseBegin, float sunsetEnd) ExtendCloudColorWindow(
        BethesdaGame game, ClimateTiming? timing, float sunriseBegin, float sunsetEnd)
    {
        return AtmosphereProfile.ForGame(game).CloudColorUsesExtendedWindows
            ? ExtendWeatherColorWindow(game, timing, sunriseBegin, sunsetEnd)
            : (sunriseBegin, sunsetEnd);
    }

    /// <summary>
    ///     Resolves the authored star-controller alpha. FO4 <c>Stars::Update</c> fades from fully
    ///     visible at <c>GetBeginSunriseColors</c> to zero at its midpoint with sunrise end, then fades
    ///     back from zero at the sunset-begin/end-colors midpoint to one at
    ///     <c>GetEndSunsetColors</c>. Fallout 3, New Vegas and Skyrim use this midpoint schedule. Other
    ///     recovered paths include the Morrowind weather manager’s independent INI clock and Glare View.
    /// </summary>
    public static float ResolveStarVisibility(
        float gameHour,
        ClimateTiming? timing,
        BethesdaGame game,
        MorrowindStarSettings? morrowind = null)
    {
        var hour = WrapHour(gameHour);
        var model = AtmosphereProfile.ForGame(game).StarVisibility;
        if (model == StarVisibilityModel.MorrowindIni)
        {
            var stars = morrowind ?? MorrowindStarSettings.ClearDefaults;
            float alpha;
            // 0x44094E and 0x440990 both use open intervals. Exactly DawnStart falls through to zero.
            if (hour > stars.DawnStart && hour < stars.DawnStart + stars.FadeDuration)
            {
                alpha = 1f - (hour - stars.DawnStart) / stars.FadeDuration;
            }
            else if (hour > stars.DuskStart && hour < stars.DuskStart + stars.FadeDuration)
            {
                alpha = (hour - stars.DuskStart) / stars.FadeDuration;
            }
            else
            {
                alpha = hour < stars.DawnStart || hour >= stars.DuskStart + stars.FadeDuration ? 1f : 0f;
            }

            // The native cull and [0,1] vertex clamp follow the blend between current and incoming Glare View.
            return alpha * stars.GlareView;
        }

        var (srB, srE, ssB, ssE) = NormalizeWindows(timing ?? ClimateTiming.Default);
        if (model == StarVisibilityModel.CreationColorWindows)
        {
            var (beginSunriseColors, endSunsetColors) = ExtendWeatherColorWindow(game, timing, srB, ssE);
            return ComputeCreationStarVisibility(
                hour, beginSunriseColors, srE, ssB, endSunsetColors);
        }

        return Math.Clamp(1f - DaylightFraction(hour, srB, srE, ssB, ssE) * 1.5f, 0f, 1f);
    }

    /// <summary>Pure FO4 <c>Stars::Update</c> alpha curve for independent reference vectors.</summary>
    public static float ComputeCreationStarVisibility(
        float gameHour,
        float beginSunriseColors,
        float sunriseEnd,
        float sunsetBegin,
        float endSunsetColors)
    {
        var hour = WrapHour(gameHour);
        var sunriseFadeEnd = (beginSunriseColors + sunriseEnd) * 0.5f;
        var sunsetFadeBegin = (sunsetBegin + endSunsetColors) * 0.5f;

        if (!float.IsFinite(sunriseFadeEnd) || !float.IsFinite(sunsetFadeBegin) ||
            sunriseFadeEnd <= beginSunriseColors || endSunsetColors <= sunsetFadeBegin)
        {
            return 0f;
        }

        if (hour <= beginSunriseColors || hour >= endSunsetColors)
        {
            return 1f;
        }

        if (hour < sunriseFadeEnd)
        {
            return Math.Clamp(
                1f - (hour - beginSunriseColors) / (sunriseFadeEnd - beginSunriseColors),
                0f, 1f);
        }

        if (hour <= sunsetFadeBegin)
        {
            return 0f;
        }

        return Math.Clamp(
            (hour - sunsetFadeBegin) / (endSunsetColors - sunsetFadeBegin),
            0f, 1f);
    }

    // Engine daylight fraction (Sun::Update): 0 outside the [sunriseBegin, sunsetEnd] daylight span,
    // ramps linearly up across the sunrise window, holds at 1 through the day, ramps down across the
    // sunset window. This is the directional sun's intensity — flat across the day, NOT a noon bell
    // (the day/sunrise/sunset look comes from the NAM0 color bands, not from dimming the sun).
    internal static float DaylightFraction(float hour, float srB, float srE, float ssB, float ssE)
    {
        if (hour <= srB || hour >= ssE)
        {
            return 0f;
        }

        if (hour < srE)
        {
            return (hour - srB) / (srE - srB); // ramp up across the sunrise window
        }

        if (hour <= ssB)
        {
            return 1f; // full day
        }

        return (ssE - hour) / (ssE - ssB); // ramp down across the sunset window
    }

    // Analytic placeholder sun: a great-arc above the horizon for the whole daylight span — rises in +X
    // ("east") at sunriseBegin, arcs overhead at solar noon (Z up), sets in -X at sunsetEnd. Returns the
    // unit TO-sun direction. The engine builds the real direction from climate azimuth/elevation via
    // NiMatrix3 rotations (Sun::Update); this matches its structure (Z up, peak at solar noon), which is
    // what the lighting needs.
    //
    // Analytic placeholder sun: a great-arc above the horizon for the whole daylight span — rises in +X
    // ("east") at sunriseBegin, arcs overhead at solar noon (Z up), sets in -X at sunsetEnd. Returns the
    // unit TO-sun direction. Night (outside the span) returns a below-horizon vector — which is now FINE:
    // the directional COLOUR is faded to 0 at night by the daylight fraction (see Resolve), so the night
    // direction is never actually applied to the scene. (An earlier attempt aimed it at the zenith to stop
    // "lit from below"; that caused a sudden dark↔bright step at the night boundaries — the colour fade is
    // the grounded fix, so the direction is back to the natural below-horizon arc.) The engine builds the
    // real direction from climate azimuth/elevation via NiMatrix3 rotations (Sun::Update); this matches its
    // structure (Z up, peak at solar noon). NOTE: still NOT decompile-confirmed end-to-end — the night
    // directional path (Sun::Update → scene light → Lighting30Shader::SetLight, and pinning sky+0x100) is
    // owed; the colour fade matches the Sky::UpdateColors cat-4 modulation, which is as far as it's traced.
    /// <summary>
    ///     Horizon-glow gate: how strongly the warm NAM0 "Horizon" band folds into the dome's horizon.
    ///     Inside the daylight span this is the sun's proximity to the horizon (1 − |sin el|·1.5,
    ///     unchanged). Outside it, the old gate snapped to zero the instant the clock crossed
    ///     sunriseBegin/sunsetEnd — SunDirection returns (0,0,−1) there, so a capture at exactly
    ///     sunset-end showed no warm band at all while real twilight lingers. The glow now fades
    ///     linearly over the sun's first ~6° of descent below the horizon (civil twilight), converted
    ///     to hours via the arc's horizon-crossing rate (≈ half an hour for a 14-hour day), then stays
    ///     zero all night — which the Midnight junk-teal gating (see the call site) relies on.
    ///     Continuous at both window edges: |sin el| → 0 approaching the edge from daylight ⇒ glow → 1,
    ///     and hoursBelow → 0 approaching from night ⇒ glow → 1.
    /// </summary>
    internal static float HorizonGlow(float hour, float srB, float ssE, float sunDirZ)
    {
        if (hour > srB && hour < ssE)
        {
            return Math.Clamp(1f - MathF.Abs(sunDirZ) * 1.5f, 0f, 1f);
        }

        // Hours past the nearest daylight edge, wrap-aware (past sunset going forward, before
        // sunrise going backward — deep night is far from both).
        var pastSunset = hour >= ssE ? hour - ssE : hour + 24f - ssE;
        var beforeSunrise = hour <= srB ? srB - hour : srB + 24f - hour;
        var hoursBelowHorizon = MathF.Min(pastSunset, beforeSunrise);

        // Solar descent rate at the horizon crossing: d/dt [sin(t01·π)·Peak] at t01 ∈ {0,1} is
        // π·Peak per unit t01, over a daylight span of (ssE − srB) hours.
        var descentRadiansPerHour = MathF.PI * PeakSunElevation / MathF.Max(ssE - srB, 0.1f);
        var twilightHours = CivilTwilightDepthRadians / descentRadiansPerHour;
        return Math.Clamp(1f - hoursBelowHorizon / twilightHours, 0f, 1f);
    }

    private static Vector3 SunDirection(float hour, float srB, float ssE)
    {
        if (hour <= srB || hour >= ssE)
        {
            return new Vector3(0f, 0f, -1f); // night: below the horizon (moot — the directional colour is faded to 0)
        }

        var t01 = (hour - srB) / (ssE - srB); // 0 at sunriseBegin → 1 at sunsetEnd
        // Peak the arc BELOW the zenith. A sun that reaches an exact 90° at noon (sunDir.Z = 1) leaves every
        // VERTICAL surface — tree trunks, walls, side-facing leaf cards — at N·L ≈ 0 under the shader's
        // saturate(N·L) term, so they collapse to dim ambient and read as too dark, while every up-facing
        // surface is lit identically (flat, no midday shading). Real climates never put the sun directly
        // overhead at this worldspace's latitude — the engine derives the apex from climate azimuth/elevation —
        // so cap the arc's apex so a directional component survives at noon: trunks stay lit and the canopy
        // keeps directional shading. (Future refinement: read the true per-climate sun-path elevation.)
        var elevation = MathF.Sin(t01 * MathF.PI) * PeakSunElevation; // 0 → peak (solar noon) → 0
        var azimuth = MathF.PI * t01; // 0 (east) → π (west)
        var cosEl = MathF.Cos(elevation);
        var dir = new Vector3(
            MathF.Cos(azimuth) * cosEl,
            MathF.Sin(azimuth) * cosEl,
            MathF.Sin(elevation));
        return Vector3.Normalize(dir);
    }

    // FO4-only z floor below: Fallout 3 and New Vegas have no shadow-min-angle clamp (their light vector and its
    // GMSTs are documented at FalloutNewVegasSunLight and SkySunProfile's Fallout profile).
    internal static Vector3 Fo4SunPathDirection(
        float hour, float srB, float srE, float ssB, float ssE,
        float? sunXExtreme = null, float? sunYExtreme = null, float? sunAlphaTransitionHours = null)
    {
        var p = SkySunProfile.ForGame(BethesdaGame.Fallout4).ResolveTrianglePosition(
            hour, new ClimateTiming(srB, srE, ssB, ssE),
            sunXExtreme, sunYExtreme, sunAlphaTransitionHours);
        p = p.LengthSquared() > 1e-6f ? Vector3.Normalize(p) : Vector3.UnitZ;
        // Engine: z += fSunShadowScale·DEG_TO_RAD (default 0), then floor at fSunShadowMinAngle·DEG_TO_RAD.
        p.Z = MathF.Max(p.Z, Fo4SunShadowMinAngleDegrees * (MathF.PI / 180f));
        return Vector3.Normalize(p);
    }

    /// <summary>
    ///     FO4-family <c>Moon::Update</c> uses the same recovered triangle-wave position as the sun
    ///     object, but does not apply the directional-light shadow-minimum Z floor.
    /// </summary>
    internal static Vector3 Fo4MoonPathDirection(float hour, float srB, float srE, float ssB, float ssE)
    {
        var p = SkySunProfile.ForGame(BethesdaGame.Fallout4).ResolveTrianglePosition(
            hour, new ClimateTiming(srB, srE, ssB, ssE));
        return p.LengthSquared() > 1e-6f ? Vector3.Normalize(p) : Vector3.UnitZ;
    }

    /// <summary>
    ///     Skyrim's recovered <c>Sun::Update</c> uses the same direct triangle-path translation as FO4,
    ///     but its legacy directional light does not apply FO4's shadow-minimum Z floor.
    /// </summary>
    internal static Vector3 SkyrimSunPathDirection(
        float hour, float srB, float srE, float ssB, float ssE,
        float? sunXExtreme = null, float? sunYExtreme = null, float? sunAlphaTransitionHours = null)
    {
        if (hour <= srB || hour >= ssE)
        {
            return new Vector3(0f, 0f, -1f);
        }

        var p = SkySunProfile.ForGame(BethesdaGame.Skyrim).ResolveTrianglePosition(
            hour, new ClimateTiming(srB, srE, ssB, ssE),
            sunXExtreme, sunYExtreme, sunAlphaTransitionHours);
        return p.LengthSquared() > 1e-6f ? Vector3.Normalize(p) : Vector3.UnitZ;
    }

    /// <summary>
    ///     TES4 (Oblivion) daytime sun direction: the recovered original triangle wave (symbolized
    ///     Remaster Sun::Update + retail Setting defaults 400/25/2h; day leg padded around the raw
    ///     climate sunrise-begin/sunset-end). Noon apex ≈ 86° — near-zenith. Only the day leg is
    ///     served; night keeps the analytic (0,0,−1) convention like the Skyrim path.
    /// </summary>
    internal static Vector3 Tes4SunPathDirection(
        float hour, float srB, float srE, float ssB, float ssE,
        float? sunXExtreme = null, float? sunYExtreme = null, float? sunAlphaTransitionHours = null)
    {
        if (hour <= srB || hour >= ssE)
        {
            return new Vector3(0f, 0f, -1f);
        }

        var p = SkySunProfile.ForGame(BethesdaGame.Oblivion).ResolveTrianglePosition(
            hour, new ClimateTiming(srB, srE, ssB, ssE),
            sunXExtreme, sunYExtreme, sunAlphaTransitionHours);
        return p.LengthSquared() > 1e-6f ? Vector3.Normalize(p) : Vector3.UnitZ;
    }

    /// <summary>
    ///     Returns the exact semantic color-band segment selected by the same schedules used below.
    ///     This is capture/profiler telemetry: it makes a wrong authored band distinguishable from a
    ///     wrong interpolation weight without re-running production color math to invent an expected RGB.
    /// </summary>
    public static WeatherBandBlend SelectWeatherBandBlend(
        float gameHour,
        ClimateTiming? timing,
        BethesdaGame game,
        bool hasModernTransitions,
        bool hasAuthoredHighNoon)
    {
        var (srB, srE, ssB, ssE) = NormalizeWindows(timing ?? ClimateTiming.Default);
        (srB, ssE) = ExtendWeatherColorWindow(game, timing, srB, ssE);
        var hour = WrapHour(gameHour);

        static WeatherBandBlend Solid(WeatherBandKind band)
        {
            return new WeatherBandBlend(band, band, 0f);
        }

        static WeatherBandBlend Segment(WeatherBandKind from, WeatherBandKind to, float weight)
        {
            return new WeatherBandBlend(from, to, Math.Clamp(weight, 0f, 1f));
        }

        if (hasModernTransitions)
        {
            if (hour < srB || hour >= ssE) return Solid(WeatherBandKind.Night);
            if (hour < srE)
            {
                return SelectFive(
                    WeatherBandKind.Night,
                    WeatherBandKind.EarlySunrise,
                    WeatherBandKind.Sunrise,
                    WeatherBandKind.LateSunrise,
                    WeatherBandKind.Day,
                    (hour - srB) / (srE - srB));
            }

            if (hour < ssB) return Solid(WeatherBandKind.Day);
            return SelectFive(
                WeatherBandKind.Day,
                WeatherBandKind.EarlySunset,
                WeatherBandKind.Sunset,
                WeatherBandKind.LateSunset,
                WeatherBandKind.Night,
                (hour - ssB) / (ssE - ssB));
        }

        var srMid = (srB + srE) * 0.5f;
        var ssMid = (ssB + ssE) * 0.5f;
        if (hour < srB || hour >= ssE) return Solid(WeatherBandKind.Night);
        if (hour < srMid)
        {
            return Segment(WeatherBandKind.Night, WeatherBandKind.Sunrise,
                (hour - srB) / (srMid - srB));
        }

        if (hour < srE)
        {
            return Segment(WeatherBandKind.Sunrise, WeatherBandKind.Day,
                (hour - srMid) / (srE - srMid));
        }

        if (hour < ssB)
        {
            if (!hasAuthoredHighNoon || ssB - srE < 0.2f) return Solid(WeatherBandKind.Day);
            var noon = Math.Clamp(ClassicColorNoonHour, srE + 0.05f, ssB - 0.05f);
            return hour <= noon
                ? Segment(WeatherBandKind.Day, WeatherBandKind.HighNoon,
                    (hour - srE) / (noon - srE))
                : Segment(WeatherBandKind.HighNoon, WeatherBandKind.Day,
                    (hour - noon) / (ssB - noon));
        }

        if (hour < ssMid)
        {
            return Segment(WeatherBandKind.Day, WeatherBandKind.Sunset,
                (hour - ssB) / (ssMid - ssB));
        }

        return Segment(WeatherBandKind.Sunset, WeatherBandKind.Night,
            (hour - ssMid) / (ssE - ssMid));

        WeatherBandBlend SelectFive(
            WeatherBandKind a,
            WeatherBandKind b,
            WeatherBandKind c,
            WeatherBandKind d,
            WeatherBandKind e,
            float t)
        {
            var x = Math.Clamp(t, 0f, 1f) * 4f;
            if (x < 1f) return Segment(a, b, x);
            if (x < 2f) return Segment(b, c, x - 1f);
            if (x < 3f) return Segment(c, d, x - 2f);
            return Segment(d, e, x - 3f);
        }
    }

    // --- WTHR NAM0 time-band sampling (Sky::FillColorBlend) -------------------------------------------
    // Samples a single NAM0 color category (by index) for the given hour, or returns the placeholder
    // fallback when the weather's Colors array is too short to hold that index.
    private static Vector3 BandOr(WeatherRecord w, WeatherColorType type, float hour,
        float srB, float srE, float ssB, float ssE, Vector3 fallback)
    {
        var i = (int)type;
        if (i < 0 || i >= w.RenderColors.Count) return fallback;
        var color = w.RenderColors[i];
        if (color.MorrowindWindow is { } window)
        {
            // Night -> sunrise -> day and day -> sunset -> night, each pivoting halfway through its own window.
            (srB, srE, ssB, ssE) = window;
        }

        return SampleBand(color, hour, srB, srE, ssB, ssE);
    }

    private static Vector4 BandOr4(WeatherRecord? w, WeatherColorType type, float hour,
        float srB, float srE, float ssB, float ssE, Vector4 fallback)
    {
        if (w is null)
        {
            return fallback;
        }

        var i = (int)type;
        return i >= 0 && i < w.RenderColors.Count ? SampleBand4(w.RenderColors[i], hour, srB, srE, ssB, ssE) : fallback;
    }

    // Blends the NAM0 time bands across the 24h clock, grounded in Sky::FillColorBlend: the colors
    // cross-fade only WITHIN the sunrise / sunset windows, pivoting at each window's midpoint. A band reads:
    //   solid Night outside the daylight span (FNV's stored Midnight field is not a color band);
    //   night→sunrise  over sunriseBegin..sunriseMid, sunrise→day over sunriseMid..sunriseEnd;
    //   day→highNoon→day  over sunriseEnd..sunsetBegin, pivoting at the fixed 12:00 member —
    //     this is the engine's "extra daytime slot pivoting at a stored noon time";
    //   day→sunset over sunsetBegin..sunsetMid, sunset→night over sunsetMid..sunsetEnd.
    // FNV authors the HighNoon slot per fopdoc. Presence, not color value, selects it — VERIFIED
    // against the decompile 2026-07-22 (Sky::FillColorBlend @ 0x8246E0xx, atmosphere_decompiled.txt):
    // between sunrise-end and the stored noon member the engine sets bands (Day=1 → HighNoon=4) with
    // the HighNoon weight reaching exactly 1.0 at noon, and Sky::FillColorBlendColors loads the RGBA
    // words unconditionally (its only zero branch handles a missing second WEATHER, not zero colors).
    // Consequence: FNV's FO3 carry-over weathers (e.g. MegatonCloudy01, NAM0 240 bytes with ALL-ZERO
    // HighNoon/Midnight columns — byte-verified in FalloutNV.esm @ 0x00D15953) genuinely render a
    // black sky at noon in the retail engine too. That is broken shipped DATA, not a parse or blend
    // bug; do not add a zero-color guard here without an explicit product decision.
    // Modern eight-band records insert authored early/late colors at the quarter points of each climate
    // transition window, retaining every stored band instead of skipping them.
    // Every segment denominator is a window half-width, provably > 0 after NormalizeWindows (the peak
    // pivots are clamped into their spans; degenerate spans fall back to the solid segment).
    private static Vector3 SampleBand(WeatherColor c, float hour, float srB, float srE, float ssB, float ssE)
    {
        var day = ToVec(c.Day);
        var night = ToVec(c.Night);
        if (c.Bands.HasModernTransitions)
        {
            return SampleModernBandV(
                night,
                ToVec(c.EarlySunrise ?? c.Sunrise),
                ToVec(c.Sunrise),
                ToVec(c.LateSunrise ?? c.Sunrise),
                day,
                ToVec(c.EarlySunset ?? c.Sunset),
                ToVec(c.Sunset),
                ToVec(c.LateSunset ?? c.Sunset),
                hour, srB, srE, ssB, ssE);
        }

        Vector3? highNoon = c.Bands.HighNoon is { } hn ? ToVec(hn) : null;
        return SampleBandV(night, ToVec(c.Sunrise), day, ToVec(c.Sunset),
            hour, srB, srE, ssB, ssE, highNoon);
    }

    // Vector3 form of the time-band blend, shared by the NAM0 path (above) and the placeholder palette.
    // highNoon is the optional FNV daytime peak slot; null keeps the day segment solid.
    private static Vector3 SampleBandV(Vector3 night, Vector3 sunrise, Vector3 day, Vector3 sunset,
        float hour, float srB, float srE, float ssB, float ssE,
        Vector3? highNoon = null)
    {
        var srMid = (srB + srE) * 0.5f;
        var ssMid = (ssB + ssE) * 0.5f;

        if (hour < srB || hour >= ssE)
        {
            return night;
        }

        if (hour < srMid)
        {
            return Vector3.Lerp(night, sunrise, (hour - srB) / (srMid - srB));
        }

        if (hour < srE)
        {
            return Vector3.Lerp(sunrise, day, (hour - srMid) / (srE - srMid));
        }

        if (hour < ssB)
        {
            // Day span, pivoting at the engine's fixed noon member: Day → HighNoon → Day.
            if (highNoon is not { } hn || ssB - srE < 0.2f)
            {
                return day; // no authored High Noon (or degenerate span): solid day
            }

            var noon = Math.Clamp(ClassicColorNoonHour, srE + 0.05f, ssB - 0.05f);
            return hour <= noon
                ? Vector3.Lerp(day, hn, (hour - srE) / (noon - srE))
                : Vector3.Lerp(hn, day, (hour - noon) / (ssB - noon));
        }

        if (hour < ssMid)
        {
            return Vector3.Lerp(day, sunset, (hour - ssB) / (ssMid - ssB));
        }

        return Vector3.Lerp(sunset, night, (hour - ssMid) / (ssE - ssMid));
    }

    private static Vector3 SampleModernBandV(
        Vector3 night, Vector3 earlySunrise, Vector3 sunrise, Vector3 lateSunrise, Vector3 day,
        Vector3 earlySunset, Vector3 sunset, Vector3 lateSunset,
        float hour, float srB, float srE, float ssB, float ssE)
    {
        if (hour < srB || hour >= ssE) return night;
        if (hour < srE)
        {
            var t = (hour - srB) / (srE - srB);
            return SampleFive(night, earlySunrise, sunrise, lateSunrise, day, t);
        }

        if (hour < ssB) return day;
        var sunsetT = (hour - ssB) / (ssE - ssB);
        return SampleFive(day, earlySunset, sunset, lateSunset, night, sunsetT);
    }

    private static Vector3 ToVec(WeatherRgba c)
    {
        return new Vector3(c.R / 255f, c.G / 255f, c.B / 255f);
    }

    /// <summary>
    ///     Samples one WTHR NAM0 RGB row at the requested game hour using the same climate-window blend
    ///     as <c>Sky::FillColorBlend</c>. External-emittance REGN sources use this for category 9
    ///     (<see cref="WeatherColorType.EffectLighting" />), while atmosphere callers use the same private
    ///     interpolation path through <c>BandOr</c>. For New Vegas the widened windows apply to every NAM0
    ///     row, category 9 by inference from Sky::UpdateColors filling SkyColor[0..9] (FNV-DAYLIGHT C1), and for
    ///     Fallout 3, whose Sky::UpdateColors runs one FillColorBlend for all ten types (Fallout3_PC.exe
    ///     0x6C5F27..0x6C5FE4; FO3-SUN); the external-emittance resolver never samples either game's row 9.
    /// </summary>
    public static Vector3 SampleWeatherColor(
        WeatherColor color,
        float gameHour,
        ClimateTiming? timing,
        BethesdaGame game = BethesdaGame.Unknown)
    {
        var (srB, srE, ssB, ssE) = NormalizeWindows(timing ?? ClimateTiming.Default);
        var (weatherSrB, weatherSsE) = ExtendWeatherColorWindow(game, timing, srB, ssE);
        return SampleBand(color, WrapHour(gameHour), weatherSrB, srE, ssB, weatherSsE);
    }

    /// <summary>
    ///     Samples a cloud-layer's PNAM Time-of-Day color — RGB tint + <b>A = layer opacity</b> — for the
    ///     given game hour, using the SAME windowed band blend as the sky colors (Sky::FillColorBlend).
    ///     Public so the sky-geometry renderer can resolve each cloud layer's engine per-draw color uniform
    ///     (SkyShader::SetupGeometryConstants) per frame, instead of a guessed daylight tint.
    /// </summary>
    public static Vector4 SampleCloudColor(
        WeatherColor c, float gameHour, ClimateTiming? timing, BethesdaGame game = BethesdaGame.Unknown)
    {
        var (srB, srE, ssB, ssE) = NormalizeWindows(timing ?? ClimateTiming.Default);
        var (weatherSrB, weatherSsE) = ExtendCloudColorWindow(game, timing, srB, ssE);
        return SampleBand4(c, WrapHour(gameHour), weatherSrB, srE, ssB, weatherSsE);
    }

    // RGBA twin of SampleBand — identical windowed blend, retaining the modern transition bands and the
    // FNV HighNoon color while treating FNV Midnight as stored metadata rather than a color band.
    private static Vector4 SampleBand4(WeatherColor c, float hour, float srB, float srE, float ssB, float ssE)
    {
        var srMid = (srB + srE) * 0.5f;
        var ssMid = (ssB + ssE) * 0.5f;
        var night = ToVec4(c.Night);
        var sunrise = ToVec4(c.Sunrise);
        var day = ToVec4(c.Day);
        var sunset = ToVec4(c.Sunset);

        if (c.Bands.HasModernTransitions)
        {
            if (hour < srB || hour >= ssE) return night;
            if (hour < srE)
            {
                return SampleFive(
                    night,
                    ToVec4(c.EarlySunrise ?? c.Sunrise),
                    sunrise,
                    ToVec4(c.LateSunrise ?? c.Sunrise),
                    day,
                    (hour - srB) / (srE - srB));
            }

            if (hour < ssB) return day;
            return SampleFive(
                day,
                ToVec4(c.EarlySunset ?? c.Sunset),
                sunset,
                ToVec4(c.LateSunset ?? c.Sunset),
                night,
                (hour - ssB) / (ssE - ssB));
        }

        if (hour < srB || hour >= ssE)
        {
            return night;
        }

        if (hour < srMid) return Vector4.Lerp(night, sunrise, (hour - srB) / (srMid - srB));
        if (hour < srE) return Vector4.Lerp(sunrise, day, (hour - srMid) / (srE - srMid));
        if (hour < ssB)
        {
            if (c.Bands.HighNoon is not { } hn || ssB - srE < 0.2f) return day;
            var hn4 = ToVec4(hn);
            var noon = Math.Clamp(ClassicColorNoonHour, srE + 0.05f, ssB - 0.05f);
            return hour <= noon
                ? Vector4.Lerp(day, hn4, (hour - srE) / (noon - srE))
                : Vector4.Lerp(hn4, day, (hour - noon) / (ssB - noon));
        }

        if (hour < ssMid) return Vector4.Lerp(day, sunset, (hour - ssB) / (ssMid - ssB));
        return Vector4.Lerp(sunset, night, (hour - ssMid) / (ssE - ssMid));
    }

    private static Vector3 SampleFive(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 e, float t)
    {
        var x = Math.Clamp(t, 0f, 1f) * 4f;
        if (x < 1f) return Vector3.Lerp(a, b, x);
        if (x < 2f) return Vector3.Lerp(b, c, x - 1f);
        if (x < 3f) return Vector3.Lerp(c, d, x - 2f);
        return Vector3.Lerp(d, e, x - 3f);
    }

    private static Vector4 SampleFive(Vector4 a, Vector4 b, Vector4 c, Vector4 d, Vector4 e, float t)
    {
        var x = Math.Clamp(t, 0f, 1f) * 4f;
        if (x < 1f) return Vector4.Lerp(a, b, x);
        if (x < 2f) return Vector4.Lerp(b, c, x - 1f);
        if (x < 3f) return Vector4.Lerp(c, d, x - 2f);
        return Vector4.Lerp(d, e, x - 3f);
    }

    private static float SampleFive(float a, float b, float c, float d, float e, float t)
    {
        var x = Math.Clamp(t, 0f, 1f) * 4f;
        if (x < 1f) return Lerp1(a, b, x);
        if (x < 2f) return Lerp1(b, c, x - 1f);
        if (x < 3f) return Lerp1(c, d, x - 2f);
        return Lerp1(d, e, x - 3f);
    }

    private static Vector4 ToVec4(WeatherRgba c)
    {
        return new Vector4(c.R / 255f, c.G / 255f, c.B / 255f, c.A / 255f);
    }

    /// <summary>
    ///     Samples a cloud layer's JNAM per-layer OPACITY for the given game hour, using the SAME windowed
    ///     band blend as the sky/cloud colors (Sky::FillColorBlend). Returns the layer's authored opacity in
    ///     [0, 1] — the engine's per-draw cloud-layer alpha (so a weather hides a layer with 0 and thins
    ///     others with fractions). Public so the sky-geometry renderer can apply each cloud layer's real
    ///     opacity instead of a flat constant.
    /// </summary>
    public static float SampleCloudAlpha(
        WeatherCloudAlpha a, float gameHour, ClimateTiming? timing, BethesdaGame game = BethesdaGame.Unknown)
    {
        var (srB, srE, ssB, ssE) = NormalizeWindows(timing ?? ClimateTiming.Default);
        // These two games store cloud RGB bands. Their packed cloud colors do not establish a JNAM alpha schedule.
        if (game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas))
            (srB, ssE) = ExtendCloudColorWindow(game, timing, srB, ssE);
        var hour = WrapHour(gameHour);
        var srMid = (srB + srE) * 0.5f;
        var ssMid = (ssB + ssE) * 0.5f;
        if (a.Bands.HasModernTransitions)
        {
            if (hour < srB || hour >= ssE) return a.Night;
            if (hour < srE)
            {
                return SampleFive(
                    a.Night,
                    a.EarlySunrise ?? a.Sunrise,
                    a.Sunrise,
                    a.LateSunrise ?? a.Sunrise,
                    a.Day,
                    (hour - srB) / (srE - srB));
            }

            if (hour < ssB) return a.Day;
            return SampleFive(
                a.Day,
                a.EarlySunset ?? a.Sunset,
                a.Sunset,
                a.LateSunset ?? a.Sunset,
                a.Night,
                (hour - ssB) / (ssE - ssB));
        }

        if (hour < srB || hour >= ssE) return a.Night;
        if (hour < srMid) return Lerp1(a.Night, a.Sunrise, (hour - srB) / (srMid - srB));
        if (hour < srE) return Lerp1(a.Sunrise, a.Day, (hour - srMid) / (srE - srMid));
        if (hour < ssB) return a.Day;
        if (hour < ssMid) return Lerp1(a.Day, a.Sunset, (hour - ssB) / (ssMid - ssB));
        return Lerp1(a.Sunset, a.Night, (hour - ssMid) / (ssE - ssMid));
    }

    private static float Lerp1(float a, float b, float t)
    {
        return a + (b - a) * t;
    }

    private static float WrapHour(float hour)
    {
        hour %= 24f;
        if (hour < 0f)
        {
            hour += 24f;
        }

        return hour;
    }

    /// <summary>
    ///     Climate sunrise / sunset window in game hours (0..24), adapted from a CLMT TNAM block.
    ///     Callers without a climate pass <see cref="Default" />.
    /// </summary>
    public readonly record struct ClimateTiming(
        float SunriseBeginHour,
        float SunriseEndHour,
        float SunsetBeginHour,
        float SunsetEndHour,
        int MoonPhaseDays = 0)
    {
        /// <summary>Fallout's default day: sunrise ~06:00, sunset ~18:00 (no climate moon phase length).</summary>
        public static ClimateTiming Default => new(5.5f, 6.5f, 18.0f, 19.0f);

        internal static ClimateTiming MorrowindDefault => new(6f, 8f, 18f, 20f);

        internal MorrowindWeatherWindow? MorrowindDaylight { get; init; }

        internal ClimateTiming MorrowindSunClock => MorrowindDaylight is { } clock
            ? new(clock.SunriseBegin, clock.SunriseEnd, clock.SunsetBegin, clock.SunsetEnd)
            : this;

        /// <summary>
        ///     The load order's fDaytimeColorExtension in hours, or null when no plugin authors it. Only a profile
        ///     with <see cref="AtmosphereProfile.UsesAuthoredDaytimeColorExtension" /> reads it (TES4: Oblivion.esm
        ///     authors 1.0, the exe default is 0.5; OB-SKYHDR C20). <see cref="FromClimateData" /> leaves it null; the
        ///     host sets it from the GMST.
        /// </summary>
        public float? DaytimeColorExtensionHours { get; init; }

        /// <summary>
        ///     Build timing from a CLMT TNAM block. Byte→hours = value × 1/6 (10-minute units) —
        ///     CONFIRMED by the decompile: <c>Sky::GetSunriseBegin</c> reads <c>climate+0x60</c> and scales by
        ///     <c>0.16666667</c>. The phase-length byte masks its low 6 bits (TESClimate::GetMoonPhaseDays —
        ///     the top 2 bits are the Masser/Secunda enable flags); 0 = climate carries no phase length and
        ///     the moon profile's fallback applies. Returns <see cref="Default" /> for a null block.
        /// </summary>
        public static ClimateTiming FromClimateData(ClimateTimingData? d)
        {
            return d is null
                ? Default
                : new ClimateTiming(d.SunriseBegin / 6f, d.SunriseEnd / 6f, d.SunsetBegin / 6f, d.SunsetEnd / 6f,
                    d.MoonPhaseLength & 0x3F) { MorrowindDaylight = d.MorrowindDaylight };
        }
    }

    /// <summary>The resolved per-frame atmosphere the GPU constant buffer mirrors.</summary>
    public readonly record struct Resolved(
        Vector3 SunWorldDirection, // unit vector FROM the surface TOWARD the directional light (+Z up), not the disc
        Vector3 SunBillboardDirection, // recovered raw SunPos direction; FO4's light-only floor is excluded
        Vector3 SunColor, // 0..1 RGB; zero when lighting is disabled or the sun is down
        float SunIntensity, // 0 at/below the horizon → 1 across the day (engine daylight fraction)
        Vector3 AmbientColor,
        Vector3 SkyTopColor,
        Vector3 SkyHorizonColor,
        Vector3 FogColor, // near-fog color (legacy name retained for callers)
        Vector3 FogFarColor,
        float FogNear,
        float FogFar,
        float FogPower, // distance-fog exponent (1 = linear), from WTHR FNAM day/night power
        float FogMaxOpacity, // max powered fog amount; Skyrim FNAM day/night max, else 1
        Vector4 SunDiscColor, // authored WTHR Sun row (RGBA)
        Vector4 StarsColor, // authored WTHR Stars row (RGBA)
        Vector4 SunGlareColor, // modern WTHR Sun Glare row (RGBA)
        Vector4 MoonGlareColor, // modern WTHR Moon Glare row (RGBA)
        float SunGlareIntensity, // DATA.SunGlare normalized 0..1
        float StarVisibility, // Stars::Update controller alpha; independent of RGBX padding
        ResolvedAmbientCube? DirectionalAmbient, // lossless DALC cube, null for legacy/single ambient
        Vector3 SkyLowerColor, // authored NAM0 SkyLower, retained for Atmosphere.nif vertex weights
        Vector3 AuthoredHorizonColor) // authored NAM0 Horizon, before fallback-dome low-sun shaping
    {
        /// <summary>Exact six-float FNV weather with finite unrepaired day/night fog; false for interiors and defaults.</summary>
        public bool HasUnmodifiedFnvAdtFogSource { get; init; }

        /// <summary>Fallout 76's sky term (linear, factor 1); set only by Fallout76ExteriorAmbient.Apply.</summary>
        internal Fallout76SkyAmbientTerm? Fallout76SkyAmbient { get; init; }

        // WTHR celestial rows are RGBX. Their fourth byte is retained losslessly in the Vector4 values
        // above, but it is padding rather than authored opacity. Visibility comes from Sun::Update and
        // DATA.SunGlare; rendering must never let an RGBX padding byte gate a billboard.
        internal float? MorrowindSunBillboardAlpha { get; init; }

        public float SunDiscDrawAlpha => MorrowindSunBillboardAlpha ?? Math.Clamp(SunIntensity, 0f, 1f);

        public float SunGlareDrawAlpha =>
            MorrowindSunBillboardAlpha ?? Math.Clamp(SunIntensity, 0f, 1f) * Math.Clamp(SunGlareIntensity, 0f, 1f);

        public float StarsDrawAlpha => Math.Clamp(StarVisibility, 0f, 1f);
#pragma warning disable CA1822, S2325 // instance member by design — completes the Resolved DrawAlpha family; callers use instance syntax
        public float MoonDiscDrawAlpha(float pathVisibility)
        {
            return Math.Clamp(pathVisibility, 0f, 1f);
        }
#pragma warning restore CA1822, S2325
    }

    /// <summary>
    ///     Runtime directional-ambient cube sampled from WTHR DALC or interior CELL lighting.
    ///     Projection remains game-scoped: Skyrim packs these faces into its retail affine
    ///     <c>float3x4</c>, while Fallout 76 exteriors do not consume it (their programs light from
    ///     the sky: Fallout76ExteriorAmbient); the six-face path remains only behind the authored-sky
    ///     override.
    /// </summary>
    public readonly record struct ResolvedAmbientCube(
        Vector3 PositiveX,
        Vector3 NegativeX,
        Vector3 PositiveY,
        Vector3 NegativeY,
        Vector3 PositiveZ,
        Vector3 NegativeZ)
    {
        public Vector3 Mean =>
            (PositiveX + NegativeX + PositiveY + NegativeY + PositiveZ + NegativeZ) / 6f;

        public Vector3 Evaluate(Vector3 normal)
        {
            if (!float.IsFinite(normal.X) || !float.IsFinite(normal.Y) || !float.IsFinite(normal.Z) ||
                normal.LengthSquared() < 1e-12f)
            {
                return Mean;
            }

            var n = Vector3.Normalize(normal);
            var squared = n * n;
            return (n.X >= 0f ? PositiveX : NegativeX) * squared.X +
                   (n.Y >= 0f ? PositiveY : NegativeY) * squared.Y +
                   (n.Z >= 0f ? PositiveZ : NegativeZ) * squared.Z;
        }
    }

    /// <summary>Semantic endpoints and destination weight selected by the weather color clock.</summary>
    public readonly record struct WeatherBandBlend(
        WeatherBandKind From,
        WeatherBandKind To,
        float ToWeight);
}
