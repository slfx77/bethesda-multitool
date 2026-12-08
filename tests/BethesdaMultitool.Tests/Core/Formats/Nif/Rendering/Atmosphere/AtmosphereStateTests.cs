using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     Locks the public contract of <see cref="AtmosphereState.Resolve" /> — the shared atmosphere
///     model the lighting / sky / water shaders read. Grounded in the engine decompile (atmosphere P2b):
///     the sun intensity is the daylight fraction (0 below the horizon, flat across the day), and the
///     WTHR NAM0 bands cross-fade within the sunrise/sunset windows; FNV's optional HighNoon slot also
///     peaks at the engine's fixed 12:00 member. These invariants (noon sun high + bright, night sun down + dark,
///     lighting-off zeroes the
///     sun, FNAM drives fog, unit sun direction, hour wraps) must hold.
/// </summary>
public sealed class AtmosphereStateTests
{
    // --- P4: WTHR NAM0 time-band color blend ----------------------------------------------------

    // Timing with clean keyframe hours: sunriseMid = 6, noon = 12, sunsetMid = 18.
    private static readonly AtmosphereState.ClimateTiming CleanTiming = new(5f, 7f, 17f, 19f);

    [Fact]
    public void ApplySkyColorTransform_AppliesScaleAndUnclampedBiasToAllFourSkyColorsOnly()
    {
        var original = AtmosphereState.Resolve(12f);
        const float scale = 0.375f;
        const float bias = 0.235f;

        var transformed = AtmosphereState.ApplySkyColorTransform(original, scale, bias);
        var additive = new Vector3(bias);

        Assert.Equal(original.SkyTopColor * scale + additive, transformed.SkyTopColor);
        Assert.Equal(original.SkyLowerColor * scale + additive, transformed.SkyLowerColor);
        Assert.Equal(original.AuthoredHorizonColor * scale + additive, transformed.AuthoredHorizonColor);
        Assert.Equal(original.SkyHorizonColor * scale + additive, transformed.SkyHorizonColor);
        Assert.Equal(original.SunColor, transformed.SunColor);
        Assert.Equal(original.AmbientColor, transformed.AmbientColor);
        Assert.Equal(original.FogColor, transformed.FogColor);
        Assert.Equal(original.DirectionalAmbient, transformed.DirectionalAmbient);
    }

    [Fact]
    public void Resolve_Noon_SunHighAndBright()
    {
        var a = AtmosphereState.Resolve(12f);

        Assert.True(a.SunIntensity > 0.9f, $"noon sun should be near peak intensity, got {a.SunIntensity}");
        // Apex is ~50° (sin 50° ≈ 0.766), NOT near-zenith: the engine's sun path (a triangle wave with a
        // constant lateral offset) never reaches overhead, and a zenith sun zeroes N·L on every vertical
        // surface — the "too dark at midday" bug. See AtmosphereState.PeakSunElevation.
        Assert.True(a.SunWorldDirection.Z is > 0.7f and < 0.85f,
            $"noon sun should sit at the ~50° apex, got {a.SunWorldDirection}");
        Assert.True(a.SunColor.X > 0.5f, "noon sun should be bright");
    }

    [Fact]
    public void Resolve_Midnight_SunDownAndDark()
    {
        var a = AtmosphereState.Resolve(0f);

        Assert.Equal(0f, a.SunIntensity);
        // The directional COLOUR is faded to 0 by the daylight fraction at night (Resolve), so no
        // below-horizon vector can light mesh undersides. The night direction itself is moot (colour 0).
        Assert.Equal(Vector3.Zero, a.SunColor);
        Assert.True(a.SunWorldDirection.Z < 0f, "midnight sun is below the horizon (its colour is faded to 0)");
        // Ambient/sky still resolve (the scene isn't pitch black) but are dimmer than the day palette.
        Assert.True(a.AmbientColor.Length() < AtmosphereState.Resolve(12f).AmbientColor.Length());
    }

    [Fact]
    public void Resolve_PrefersDalcDirectionalAmbient_OverNam0AmbientRow()
    {
        // FO4 authors the NAM0 Ambient row near-black at night (CommonwealthClear Night = (2,2,2))
        // and lights exteriors from the DALC directional-ambient cube instead (night mean ≈
        // (18,26,34)). When the weather carries a DirectionalAmbient, it must win over the row —
        // sourcing ambient from NAM0 rendered FO4 nights pitch black.
        var black = new WeatherRgba(2, 2, 2, 255);
        var nam0 = new WeatherColor(black, black, black, black);
        var dalcNight = new WeatherRgba(18, 26, 34, 255);
        var weather = new WeatherRecord
        {
            // Ambient is NAM0 category 3 — fill 0..3 so the index resolves.
            Colors = [nam0, nam0, nam0, nam0],
            DirectionalAmbient = new WeatherColor(dalcNight, dalcNight, dalcNight, dalcNight)
        };

        var midnight = AtmosphereState.Resolve(0f, weather, CleanTiming);

        Assert.Equal(18f / 255f, midnight.AmbientColor.X, 3);
        Assert.Equal(26f / 255f, midnight.AmbientColor.Y, 3);
        Assert.Equal(34f / 255f, midnight.AmbientColor.Z, 3);
    }

    [Fact]
    public void Resolve_PreservesAndEvaluatesEveryDalcDirection()
    {
        var cube = new WeatherAmbientCube
        {
            PositiveX = new WeatherRgba(255, 0, 0, 255),
            NegativeX = new WeatherRgba(0, 255, 0, 255),
            PositiveY = new WeatherRgba(0, 0, 255, 255),
            NegativeY = new WeatherRgba(255, 255, 0, 255),
            PositiveZ = new WeatherRgba(255, 0, 255, 255),
            NegativeZ = new WeatherRgba(0, 255, 255, 255)
        };
        var weather = new WeatherRecord
        {
            DirectionalAmbientCubes = new WeatherTimeBands<WeatherAmbientCube>(cube, cube, cube, cube),
            // Compatibility mean deliberately disagrees: the lossless cube must win.
            DirectionalAmbient = new WeatherColor(
                new WeatherRgba(1, 1, 1, 255), new WeatherRgba(1, 1, 1, 255),
                new WeatherRgba(1, 1, 1, 255), new WeatherRgba(1, 1, 1, 255))
        };

        var resolved = AtmosphereState.Resolve(12f, weather, CleanTiming, game: BethesdaGame.Fallout4);
        var sampled = Assert.IsType<AtmosphereState.ResolvedAmbientCube>(resolved.DirectionalAmbient);

        Assert.Equal(new Vector3(1f, 0f, 0f), sampled.Evaluate(Vector3.UnitX));
        Assert.Equal(new Vector3(0f, 1f, 1f), sampled.Evaluate(-Vector3.UnitZ));
        // normalize(1,1,0) has squared component weights (0.5,0.5,0), selecting +X/+Y.
        var diagonal = sampled.Evaluate(new Vector3(1f, 1f, 0f));
        Assert.Equal(0.5f, diagonal.X, 6);
        Assert.Equal(0f, diagonal.Y, 6);
        Assert.Equal(0.5f, diagonal.Z, 6);
        Assert.Equal(sampled.Mean, resolved.AmbientColor);
    }

    [Fact]
    public void SampleDirectionalAmbientCube_UsesModernQuarterBandsWithoutCollapsingFaces()
    {
        static WeatherAmbientCube Solid(byte value)
        {
            return new WeatherAmbientCube
            {
                PositiveX = new WeatherRgba(value, 0, 0, 255),
                NegativeX = new WeatherRgba(0, value, 0, 255),
                PositiveY = new WeatherRgba(0, 0, value, 255),
                NegativeY = new WeatherRgba(value, value, 0, 255),
                PositiveZ = new WeatherRgba(value, 0, value, 255),
                NegativeZ = new WeatherRgba(0, value, value, 255)
            };
        }

        var bands = new WeatherTimeBands<WeatherAmbientCube>(Solid(64), Solid(192), Solid(96), Solid(16))
        {
            EarlySunrise = Solid(32),
            LateSunrise = Solid(128),
            EarlySunset = Solid(160),
            LateSunset = Solid(48)
        };

        // Sunrise window 5..7: hour 5.5 is exactly its first quarter key (Early Sunrise).
        var sampled = AtmosphereState.SampleDirectionalAmbientCube(bands, 5.5f, 5f, 7f, 17f, 19f);

        Assert.Equal(32f / 255f, sampled.PositiveX.X, 6);
        Assert.Equal(32f / 255f, sampled.NegativeX.Y, 6);
        Assert.Equal(32f / 255f, sampled.PositiveY.Z, 6);
        Assert.Equal(Vector3.Zero, new Vector3(sampled.PositiveX.Y, sampled.PositiveX.Z, sampled.NegativeX.X));
    }

    [Fact]
    public void Resolve_ModernWeatherAtNight_KeepsTheEngineDirectionalPath()
    {
        // FO4-family (DALC weather): the directional light follows FO4 Sun::Update's CONTINUOUS
        // 24h path — no sun→moon handover exists in the engine (the round-11 hard flip to the moon
        // billboard was refuted by the decompile). At night the light keeps the NAM0 Sunlight NIGHT
        // band color (CommonwealthClear (53,70,87)) UNSCALED, and its elevation is floored at
        // fSunShadowMinAngle (unit z ≥ 30·π/180 ≈ 0.5236) so it never grazes the horizon.
        var moonBlue = new WeatherRgba(53, 70, 87, 255);
        var sunlight = new WeatherColor(moonBlue, new WeatherRgba(225, 225, 225, 255), moonBlue, moonBlue);
        var gray = new WeatherRgba(64, 64, 64, 255);
        var filler = new WeatherColor(gray, gray, gray, gray);
        var dalc = new WeatherRgba(18, 26, 34, 255);
        var weather = new WeatherRecord
        {
            Colors = [filler, filler, filler, filler, sunlight],
            DirectionalAmbient = new WeatherColor(dalc, dalc, dalc, dalc)
        };

        var midnight = AtmosphereState.Resolve(0f, weather, CleanTiming,
            game: BethesdaGame.Fallout4);

        Assert.Equal(53f / 255f, midnight.SunColor.X, 3);
        Assert.Equal(87f / 255f, midnight.SunColor.Z, 3);
        Assert.True(midnight.SunWorldDirection.Z >= 0.52f,
            $"night directional must stay above the shadow floor, got {midnight.SunWorldDirection}");
        Assert.Equal(1f, midnight.SunWorldDirection.Length(), 3);
        // Sun-keyed consumers (specular scale, moon-billboard fade) must still read "night".
        Assert.Equal(0f, midnight.SunIntensity);
    }

    [Fact]
    public void Resolve_SkyrimDalc_DoesNotSelectFo4DirectionalFamily()
    {
        var moonBlue = new WeatherRgba(53, 70, 87, 255);
        var filler = new WeatherColor(moonBlue, moonBlue, moonBlue, moonBlue);
        var weather = new WeatherRecord
        {
            Colors = [filler, filler, filler, filler, filler],
            DirectionalAmbient = filler
        };

        var midnight = AtmosphereState.Resolve(0f, weather, CleanTiming, game: BethesdaGame.Skyrim);

        AssertColor(moonBlue.R, moonBlue.G, moonBlue.B, midnight.SunColor);
        Assert.Equal(0f, midnight.SunIntensity);
        Assert.True(midnight.SunWorldDirection.Z < 0f,
            $"Skyrim DALC must not route through FO4's above-horizon night light: {midnight.SunWorldDirection}");
    }

    [Fact]
    public void Resolve_PrefersExplicitSunAndMoonGlareRows()
    {
        var red = new WeatherRgba(255, 0, 0, 255);
        var green = new WeatherRgba(0, 255, 0, 255);
        var weather = new WeatherRecord
        {
            SunGlareColor = new WeatherColor(red, red, red, red),
            MoonGlareColor = new WeatherColor(green, green, green, green)
        };

        var resolved = AtmosphereState.Resolve(12f, weather, CleanTiming, game: BethesdaGame.Skyrim);

        Assert.Equal(new Vector4(1f, 0f, 0f, 1f), resolved.SunGlareColor);
        Assert.Equal(new Vector4(0f, 1f, 0f, 1f), resolved.MoonGlareColor);
    }

    [Fact]
    public void OblivionWeatherWithoutNam0KeepsTheConstructorStarsRowBlack()
    {
        var empty = new WeatherRecord();
        var missing = AtmosphereState.Resolve(0f, empty, CleanTiming, game: BethesdaGame.Oblivion);
        Assert.Equal(Vector4.Zero, missing.StarsColor);
        Assert.Equal(1f, missing.StarsDrawAlpha);

        var green = new WeatherRgba(0, 255, 0, 0);
        var bands = new WeatherColor(green, green, green, green);
        var authored = empty with { Colors = Enumerable.Repeat(bands, 10).ToArray() };
        Assert.Equal(new Vector4(0f, 1f, 0f, 0f),
            AtmosphereState.Resolve(0f, authored, CleanTiming, game: BethesdaGame.Oblivion).StarsColor);
        Assert.Equal(new Vector4(0.45f, 0.50f, 0.62f, 1f),
            AtmosphereState.Resolve(0f, empty, CleanTiming, game: BethesdaGame.Skyrim).StarsColor);
    }

    [Fact]
    public void Resolve_Fo4ConsumesAuthoredSunStarsAndWidenedGlareRows()
    {
        var zero = new WeatherRgba(0, 0, 0, 0);
        var empty = new WeatherColor(zero, zero, zero, zero);
        var colors = Enumerable.Repeat(empty, 17).ToArray();
        var red = new WeatherRgba(255, 0, 0, 255);
        var green = new WeatherRgba(0, 255, 0, 128);
        var blue = new WeatherRgba(0, 0, 255, 64);
        var yellow = new WeatherRgba(255, 255, 0, 192);
        colors[(int)WeatherColorType.Sun] = new WeatherColor(red, red, red, red);
        colors[(int)WeatherColorType.Stars] = new WeatherColor(green, green, green, green);
        colors[(int)WeatherColorType.SunGlare] = new WeatherColor(blue, blue, blue, blue);
        colors[(int)WeatherColorType.MoonGlare] = new WeatherColor(yellow, yellow, yellow, yellow);
        var weather = new WeatherRecord
        {
            Colors = colors,
            Data = new WeatherData { SunGlare = 128 }
        };

        var resolved = AtmosphereState.Resolve(12f, weather, CleanTiming, game: BethesdaGame.Fallout4);

        Assert.Equal(new Vector4(1f, 0f, 0f, 1f), resolved.SunDiscColor);
        Assert.Equal(new Vector4(0f, 1f, 0f, 128f / 255f), resolved.StarsColor);
        Assert.Equal(new Vector4(0f, 0f, 1f, 64f / 255f), resolved.SunGlareColor);
        Assert.Equal(new Vector4(1f, 1f, 0f, 192f / 255f), resolved.MoonGlareColor);
        Assert.Equal(128f / 255f, resolved.SunGlareIntensity, 6);
    }

    [Fact]
    public void Resolve_CelestialRgbxPaddingSurvivesButNeverGatesVisibility()
    {
        var zero = new WeatherRgba(0, 0, 0, 0);
        var empty = new WeatherColor(zero, zero, zero, zero);
        var colors = Enumerable.Repeat(empty, 17).ToArray();
        var sunRgbx = new WeatherRgba(255, 192, 128, 0);
        var starsRgbx = new WeatherRgba(96, 128, 160, 0);
        var sunGlareRgbx = new WeatherRgba(240, 220, 180, 0);
        var moonGlareRgbx = new WeatherRgba(160, 180, 255, 0);
        colors[(int)WeatherColorType.Sun] = new WeatherColor(sunRgbx, sunRgbx, sunRgbx, sunRgbx);
        colors[(int)WeatherColorType.Stars] = new WeatherColor(starsRgbx, starsRgbx, starsRgbx, starsRgbx);
        var weather = new WeatherRecord
        {
            Colors = colors,
            // Skyrim NAM2/NAM3 are explicit RGBX rows whose fourth byte is padding.
            SunGlareColor = new WeatherColor(sunGlareRgbx, sunGlareRgbx, sunGlareRgbx, sunGlareRgbx),
            MoonGlareColor = new WeatherColor(moonGlareRgbx, moonGlareRgbx, moonGlareRgbx, moonGlareRgbx),
            Data = new WeatherData { SunGlare = 128 }
        };

        var noon = AtmosphereState.Resolve(12f, weather, CleanTiming, game: BethesdaGame.Skyrim);
        var midnight = AtmosphereState.Resolve(0f, weather, CleanTiming, game: BethesdaGame.Skyrim);

        // Lossless state retains all four raw X bytes.
        Assert.Equal(0f, noon.SunDiscColor.W);
        Assert.Equal(0f, noon.StarsColor.W);
        Assert.Equal(0f, noon.SunGlareColor.W);
        Assert.Equal(0f, noon.MoonGlareColor.W);

        // Independent visibility/controller state remains authoritative despite zero padding.
        Assert.Equal(1f, noon.SunDiscDrawAlpha);
        Assert.Equal(128f / 255f, noon.SunGlareDrawAlpha, 6);
        Assert.Equal(0f, noon.StarsDrawAlpha);
        Assert.Equal(1f, midnight.StarsDrawAlpha);
        Assert.Equal(0.75f, noon.MoonDiscDrawAlpha(0.75f));
    }

    [Theory]
    [InlineData(4.0f, 1f)]
    [InlineData(4.5f, 1f)]
    [InlineData(5.125f, 0.5f)]
    [InlineData(5.75f, 0f)]
    [InlineData(12f, 0f)]
    [InlineData(18.25f, 0f)]
    [InlineData(18.875f, 0.5f)]
    [InlineData(19.5f, 1f)]
    [InlineData(22f, 1f)]
    public void ComputeCreationStarVisibility_MatchesRecoveredFo4Controller(float hour, float expected)
    {
        // Independent FO4 Stars::Update vector for CleanTiming after fDaytimeColorExtension=.5:
        // BeginSunriseColors=4.5, sunrise fade midpoint=(4.5+7)/2=5.75;
        // sunset fade midpoint=(17+19.5)/2=18.25, EndSunsetColors=19.5.
        var actual = AtmosphereState.ComputeCreationStarVisibility(
            hour, 4.5f, 7f, 17f, 19.5f);

        Assert.Equal(expected, actual, 6);
    }

    [Fact]
    public void Resolve_Fo4StarsUseColorWindowMidpointsInsteadOfSunIntensityMultiplier()
    {
        // At 05:30 the recovered star fade is 20%: 1-(5.5-4.5)/(5.75-4.5). The previous
        // clamp(1-SunIntensity*1.5) approximation produced 62.5% for the same fixed state.
        var resolved = AtmosphereState.Resolve(
            5.5f, climate: CleanTiming, game: BethesdaGame.Fallout4);

        Assert.Equal(0.2f, resolved.StarVisibility, 6);
        Assert.Equal(0.2f, resolved.StarsDrawAlpha, 6);
    }

    [Fact]
    public void Resolve_Fo4DirectionalPath_IsContinuousAcrossDusk_AndNearOverheadAtNoon()
    {
        // Sun::Update: the day leg spans sunriseMid−1h .. sunsetMid+1h (fSunAlphaTransTime=2h) and the
        // night leg wraps continuously — there is NO discontinuity at the dusk edge (the user-visible
        // "snap to the moon" came from the old hard handover). Apex check: at noon the path
        // (0, fSunYExtreme=25, fSunXExtreme=400) normalizes to z ≈ 0.998 (≈86°) — NOT the FNV 50°.
        var before = AtmosphereState.Fo4SunPathDirection(18.999f, 5f, 7f, 17f, 19f); // dusk edge = 19
        var after = AtmosphereState.Fo4SunPathDirection(19.001f, 5f, 7f, 17f, 19f);
        Assert.True(Vector3.Distance(before, after) < 0.01f,
            $"directional must be continuous across dusk: {before} vs {after}");

        var noon = AtmosphereState.Fo4SunPathDirection(12f, 5f, 7f, 17f, 19f);
        Assert.True(noon.Z > 0.99f, $"FO4 noon sun is near-overhead, got {noon}");

        // Deep night: the wrapped leg re-crosses the zenith at solar midnight-ish, and the
        // fSunShadowMinAngle floor keeps the light WELL above the horizon at every hour. The engine
        // renormalizes AFTER flooring z, so at the path extremes (x=±fSunXExtreme) the unit z lands at
        // 0.5236/√(1²+0.0625²+0.5236²) ≈ 0.463 — the effective minimum elevation (~27.6°).
        for (var h = 0f; h < 24f; h += 0.5f)
        {
            var d = AtmosphereState.Fo4SunPathDirection(h, 5f, 7f, 17f, 19f);
            Assert.True(d.Z >= 0.45f, $"hour {h}: z {d.Z} fell below the shadow floor");
        }
    }

    [Fact]
    public void Resolve_FnvNightStaysAmbientOnly_WithoutDalc()
    {
        // A weather without DALC under a profile that scales the sun by daylight (Unknown, the Legacy profile)
        // keeps the ambient-only night: the directional color fades to zero with the daylight fraction. Fallout 3
        // and New Vegas no longer take this path (their Sun::Update copies the night band unscaled).
        var gray = new WeatherRgba(64, 64, 64, 255);
        var filler = new WeatherColor(gray, gray, gray, gray);
        var fnvLike = new WeatherRecord { Colors = [filler, filler, filler, filler, filler] };

        var noDalc = AtmosphereState.Resolve(0f, fnvLike, CleanTiming);
        Assert.Equal(Vector3.Zero, noDalc.SunColor);
    }

    [Fact]
    public void Resolve_LightingDisabled_ZeroesSunButKeepsSky()
    {
        var a = AtmosphereState.Resolve(12f, lightingEnabled: false);

        Assert.Equal(0f, a.SunIntensity);
        Assert.Equal(Vector3.Zero, a.SunColor);
        // Sky/fog are unaffected by the lighting toggle (they come from the sky/weather, not the sun).
        Assert.True(a.SkyTopColor.Length() > 0f);
    }

    [Theory]
    [InlineData(7f)]
    [InlineData(10f)]
    [InlineData(12f)]
    [InlineData(15f)]
    [InlineData(17f)]
    public void Resolve_DaytimeSunDirectionIsUnitLength(float hour)
    {
        var a = AtmosphereState.Resolve(hour);
        Assert.Equal(1f, a.SunWorldDirection.Length(), 3);
    }

    [Fact]
    public void Resolve_UsesWeatherFogDistances_WhenPresent()
    {
        var weather = new WeatherRecord { FogDistances = new[] { 1000f, 5000f } };
        var a = AtmosphereState.Resolve(12f, weather);

        Assert.Equal(1000f, a.FogNear, 3);
        Assert.Equal(5000f, a.FogFar, 3);
    }

    [Fact]
    public void Resolve_FallsBackToDefaultFog_WhenWeatherHasNone()
    {
        var withNone = AtmosphereState.Resolve(12f, new WeatherRecord());
        var withNull = AtmosphereState.Resolve(12f);

        Assert.True(withNone.FogFar > withNone.FogNear);
        Assert.Equal(withNull.FogNear, withNone.FogNear, 3);
        Assert.Equal(withNull.FogFar, withNone.FogFar, 3);
    }

    [Fact]
    public void Resolve_FogDistances_BlendDayNightByDaylightFraction()
    {
        // Six-float FNAM: [0]=DayNear [1]=DayFar [2]=NightNear [3]=NightFar [4]=DayPower [5]=NightPower.
        // The engine (Sky::UpdateFog) blends day↔night by the daylight fraction — full day at noon,
        // full night at midnight (CleanTiming sunrise 5..7, sunset 17..19).
        var w = new WeatherRecord { FogDistances = new[] { 1000f, 5000f, 200f, 2000f, 1f, 3f } };

        var noon = AtmosphereState.Resolve(12f, w, CleanTiming);
        Assert.Equal(1000f, noon.FogNear, 1);
        Assert.Equal(5000f, noon.FogFar, 1);
        Assert.Equal(1f, noon.FogPower, 2);

        var midnight = AtmosphereState.Resolve(0f, w, CleanTiming);
        Assert.Equal(200f, midnight.FogNear, 1);
        Assert.Equal(2000f, midnight.FogFar, 1);
        Assert.Equal(3f, midnight.FogPower, 2);
    }

    [Fact]
    public void Resolve_SkyrimClear_UsesEightFieldFnamAndDistinctNearFarColors()
    {
        var neutral = new WeatherRgba(1, 1, 1, 255);
        var filler = new WeatherColor(neutral, neutral, neutral, neutral);
        var colors = Enumerable.Repeat(filler, 13).ToArray();
        colors[(int)WeatherColorType.Fog] = new WeatherColor(
            new WeatherRgba(0x2F, 0x4E, 0x5B, 255), new WeatherRgba(0x28, 0x6F, 0x8C, 255),
            new WeatherRgba(0x26, 0x44, 0x43, 255), new WeatherRgba(0x18, 0x2D, 0x3D, 255));
        colors[(int)WeatherColorType.FogFar] = new WeatherColor(
            new WeatherRgba(0x88, 0x8A, 0x99, 255), new WeatherRgba(0x8E, 0xC9, 0xE6, 255),
            new WeatherRgba(0x4E, 0x56, 0x5C, 255), new WeatherRgba(0x08, 0x1C, 0x21, 255));
        var skyrimClear = new WeatherRecord
        {
            Colors = colors,
            FogDistances = [1200f, 80000f, 1200f, 40000f, 0.4f, 0.4f, 0.85f, 0.85f]
        };

        var noon = AtmosphereState.Resolve(12f, skyrimClear, CleanTiming, game: BethesdaGame.Skyrim);
        Assert.Equal(1200f, noon.FogNear);
        Assert.Equal(80000f, noon.FogFar);
        Assert.Equal(0.4f, noon.FogPower, 3);
        Assert.Equal(0.85f, noon.FogMaxOpacity, 3);
        AssertColor(0x28, 0x6F, 0x8C, noon.FogColor);
        AssertColor(0x8E, 0xC9, 0xE6, noon.FogFarColor);

        var midnight = AtmosphereState.Resolve(0f, skyrimClear, CleanTiming, game: BethesdaGame.Skyrim);
        Assert.Equal(40000f, midnight.FogFar);
        AssertColor(0x18, 0x2D, 0x3D, midnight.FogColor);
        AssertColor(0x08, 0x1C, 0x21, midnight.FogFarColor);
    }

    [Fact]
    public void Resolve_SkyrimFogDayWeight_StartsAtHalfHourExtension()
    {
        // CleanTiming begins sunrise at 5.0 and reaches day at 7.0. Skyrim's exact extension starts
        // fog interpolation at A=4.5, so hour 5.0 has day weight (5-4.5)/(7-4.5)=0.2.
        var weather = new WeatherRecord
        {
            FogDistances = [1000f, 5000f, 0f, 1000f, 1f, 3f, 0.8f, 0.2f]
        };

        var skyrim = AtmosphereState.Resolve(5f, weather, CleanTiming, game: BethesdaGame.Skyrim);
        Assert.Equal(200f, skyrim.FogNear, 2);
        Assert.Equal(1800f, skyrim.FogFar, 2);
        Assert.Equal(2.6f, skyrim.FogPower, 2);
        Assert.Equal(0.32f, skyrim.FogMaxOpacity, 2);

        // Other engine families retain their previously grounded, unextended daylight window.
        var legacy = AtmosphereState.Resolve(5f, weather, CleanTiming);
        Assert.Equal(0f, legacy.FogNear);
        Assert.Equal(1000f, legacy.FogFar);
        Assert.Equal(0.2f, legacy.FogMaxOpacity, 2);
    }

    [Fact]
    public void Resolve_LegacyFogFallsBackToSingleColorAndFullOpacity()
    {
        var fog = new WeatherRgba(20, 30, 40, 255);
        var filler = new WeatherColor(fog, fog, fog, fog);
        var weather = new WeatherRecord
        {
            Colors = [filler, filler],
            FogDistances = [100f, 200f, 100f, 200f, 1f, 1f]
        };

        var resolved = AtmosphereState.Resolve(12f, weather, CleanTiming);
        Assert.Equal(resolved.FogColor, resolved.FogFarColor);
        Assert.Equal(1f, resolved.FogMaxOpacity);
    }

    [Fact]
    public void Resolve_HourWrapsModulo24()
    {
        var noon = AtmosphereState.Resolve(12f);
        var wrapped = AtmosphereState.Resolve(36f); // 36 % 24 == 12

        Assert.Equal(noon.SunIntensity, wrapped.SunIntensity, 5);
        Assert.Equal(noon.SunWorldDirection.Z, wrapped.SunWorldDirection.Z, 5);
    }

    [Fact]
    public void Resolve_DawnIsDimmerThanNoon()
    {
        // 06:00 is the midpoint of the default sunrise window, where the engine daylight fraction is
        // half. The engine ramps directional intensity across that window, so dawn is dimmer than day.
        var dawn = AtmosphereState.Resolve(6f);
        var noon = AtmosphereState.Resolve(12f);

        Assert.True(dawn.SunIntensity < noon.SunIntensity, "dawn sun should be lower/dimmer than noon");
    }

    [Fact]
    public void Resolve_DaylightFraction_ZeroAtNight_FullMidday()
    {
        // Engine daylight fraction (Sun::Update): 0 below the horizon, 1 through the day.
        Assert.Equal(0f, AtmosphereState.Resolve(2f).SunIntensity);
        Assert.Equal(1f, AtmosphereState.Resolve(12f).SunIntensity, 3);
    }

    [Fact]
    public void Resolve_Noon_PicksWeatherDayBand()
    {
        var w = WeatherWithAmbient(new WeatherRgba(10, 12, 14, 255), new WeatherRgba(200, 210, 220, 255),
            new WeatherRgba(50, 40, 30, 255), new WeatherRgba(5, 5, 8, 255));
        var a = AtmosphereState.Resolve(12f, w, CleanTiming);
        AssertColor(200, 210, 220, a.AmbientColor);
    }

    [Fact]
    public void Resolve_Midnight_PicksWeatherNightBand()
    {
        var w = WeatherWithAmbient(new WeatherRgba(10, 12, 14, 255), new WeatherRgba(200, 210, 220, 255),
            new WeatherRgba(50, 40, 30, 255), new WeatherRgba(5, 5, 8, 255));
        var a = AtmosphereState.Resolve(0f, w, CleanTiming);
        AssertColor(5, 5, 8, a.AmbientColor);
    }

    [Fact]
    public void Resolve_SunriseMidpoint_PicksWeatherSunriseBand()
    {
        var w = WeatherWithAmbient(new WeatherRgba(10, 12, 14, 255), new WeatherRgba(200, 210, 220, 255),
            new WeatherRgba(50, 40, 30, 255), new WeatherRgba(5, 5, 8, 255));
        var a = AtmosphereState.Resolve(6f, w, CleanTiming); // sunriseMid for CleanTiming
        AssertColor(10, 12, 14, a.AmbientColor);
    }

    [Fact]
    public void Resolve_WeatherWithoutNam0_KeepsPlaceholderColors()
    {
        // Empty Colors must behave exactly like no weather (the NAM0 branch is additive).
        var withEmpty = AtmosphereState.Resolve(12f, new WeatherRecord());
        var withNull = AtmosphereState.Resolve(12f);

        Assert.Equal(withNull.AmbientColor, withEmpty.AmbientColor);
        Assert.Equal(withNull.SkyTopColor, withEmpty.SkyTopColor);
        Assert.Equal(withNull.SkyHorizonColor, withEmpty.SkyHorizonColor);
        Assert.Equal(withNull.FogColor, withEmpty.FogColor);
    }

    [Fact]
    public void Resolve_Nam0BandBlend_IsContinuousAcrossMidnight()
    {
        var w = WeatherWithAmbient(new WeatherRgba(10, 12, 14, 255), new WeatherRgba(200, 210, 220, 255),
            new WeatherRgba(50, 40, 30, 255), new WeatherRgba(5, 5, 8, 255));
        var justBefore = AtmosphereState.Resolve(23.99f, w, CleanTiming).AmbientColor;
        var justAfter = AtmosphereState.Resolve(0.01f, w, CleanTiming).AmbientColor;
        Assert.True((justBefore - justAfter).Length() < 0.02f, "Night↔Night wrap must be continuous at midnight");
    }

    [Fact]
    public void ClimateTiming_FromClimateData_ConvertsBytesToHours()
    {
        var data = new ClimateTimingData(36, 42, 108, 114, 0, 0); // ÷6 → 6, 7, 18, 19
        var t = AtmosphereState.ClimateTiming.FromClimateData(data);

        Assert.Equal(6f, t.SunriseBeginHour, 3);
        Assert.Equal(7f, t.SunriseEndHour, 3);
        Assert.Equal(18f, t.SunsetBeginHour, 3);
        Assert.Equal(19f, t.SunsetEndHour, 3);
        Assert.Equal(AtmosphereState.ClimateTiming.Default, AtmosphereState.ClimateTiming.FromClimateData(null));
    }

    // --- P2b: windowed band blend (grounded in Sky::FillColorBlend) -------------------------------
    // The model cross-fades only within the sunrise/sunset windows; between them Day/Night hold solid
    // UNLESS the FNV High Noon / Midnight peak slots are authored (see the peak-slot tests above — these
    // 4-band records leave the peaks zero, so the solid segments are pinned here). The earlier
    // continuous-lerp model would instead return a partial sunrise→day blend at 10:00.

    [Fact]
    public void Resolve_MidMorning_HoldsSolidDayBand()
    {
        // 10:00 is past sunriseEnd (7) and before sunsetBegin (17) → solid Day, not a sunrise→day blend.
        var w = WeatherWithAmbient(new WeatherRgba(10, 12, 14, 255), new WeatherRgba(200, 210, 220, 255),
            new WeatherRgba(50, 40, 30, 255), new WeatherRgba(5, 5, 8, 255));
        var a = AtmosphereState.Resolve(10f, w, CleanTiming);
        AssertColor(200, 210, 220, a.AmbientColor);
    }

    [Fact]
    public void Resolve_LateEvening_HoldsSolidNightBand()
    {
        // 22:00 is past sunsetEnd (19) → solid Night.
        var w = WeatherWithAmbient(new WeatherRgba(10, 12, 14, 255), new WeatherRgba(200, 210, 220, 255),
            new WeatherRgba(50, 40, 30, 255), new WeatherRgba(5, 5, 8, 255));
        var a = AtmosphereState.Resolve(22f, w, CleanTiming);
        AssertColor(5, 5, 8, a.AmbientColor);
    }

    [Fact]
    public void Resolve_SunsetMidpoint_PicksWeatherSunsetBand()
    {
        // 18:00 is the sunset-window midpoint for CleanTiming → exactly the Sunset band.
        var w = WeatherWithAmbient(new WeatherRgba(10, 12, 14, 255), new WeatherRgba(200, 210, 220, 255),
            new WeatherRgba(50, 40, 30, 255), new WeatherRgba(5, 5, 8, 255));
        var a = AtmosphereState.Resolve(18f, w, CleanTiming);
        AssertColor(50, 40, 30, a.AmbientColor);
    }

    [Fact]
    public void SampleCloudColor_BlendsBandsByHour_KeepsAlphaAsOpacity()
    {
        // A cloud layer's PNAM color: RGB tint + A opacity, sampled by the SAME band blend as the sky.
        var c = new WeatherColor(
            new WeatherRgba(50, 50, 50, 50), // sunrise
            new WeatherRgba(10, 20, 30, 200), // day
            new WeatherRgba(60, 60, 60, 60), // sunset
            new WeatherRgba(1, 2, 3, 40)); // night

        var noon = AtmosphereState.SampleCloudColor(c, 12f, CleanTiming);
        Assert.Equal(10f / 255f, noon.X, 3);
        Assert.Equal(20f / 255f, noon.Y, 3);
        Assert.Equal(30f / 255f, noon.Z, 3);
        Assert.Equal(200f / 255f, noon.W, 3); // alpha = layer opacity, NOT dropped

        var midnight = AtmosphereState.SampleCloudColor(c, 0f, CleanTiming);
        Assert.Equal(1f / 255f, midnight.X, 3);
        Assert.Equal(40f / 255f, midnight.W, 3);
    }

    // --- FNV optional fields --------------------------------------------------------------------------
    // High Noon is an authored daytime color. Midnight is retained by the parser but is not a color band;
    // the runtime holds the Night color outside the daylight span.

    [Fact]
    public void Resolve_SolarNoon_PicksAuthoredHighNoonPeak()
    {
        // Sky::Sky stores the fixed 12:00 color pivot independently of the climate windows.
        var w = WeatherWithAmbient6(
            new WeatherRgba(10, 12, 14, 255), new WeatherRgba(200, 210, 220, 255),
            new WeatherRgba(50, 40, 30, 255), new WeatherRgba(5, 5, 8, 255),
            new WeatherRgba(90, 120, 150, 255), new WeatherRgba(2, 3, 4, 255));
        var a = AtmosphereState.Resolve(12f, w, CleanTiming);
        AssertColor(90, 120, 150, a.AmbientColor);
    }

    [Fact]
    public void Resolve_ClassicHighNoonPeak_UsesFixedTwelve_NotDaylightMidpoint()
    {
        // Mojave-style 6/8/18/20 has a daylight midpoint of 13:00. Retail FillColorBlend still
        // reaches the authored HighNoon color at the fixed Sky member 12:00.
        var asymmetricTiming = new AtmosphereState.ClimateTiming(6f, 8f, 18f, 20f);
        var w = WeatherWithAmbient6(
            new WeatherRgba(10, 12, 14, 255), new WeatherRgba(200, 210, 220, 255),
            new WeatherRgba(50, 40, 30, 255), new WeatherRgba(5, 5, 8, 255),
            new WeatherRgba(90, 120, 150, 255), new WeatherRgba(2, 3, 4, 255));

        var atTwelve = AtmosphereState.Resolve(
            12f, w, asymmetricTiming, game: BethesdaGame.FalloutNewVegas);
        var atThirteen = AtmosphereState.Resolve(
            13f, w, asymmetricTiming, game: BethesdaGame.FalloutNewVegas);

        AssertColor(90, 120, 150, atTwelve.AmbientColor);
        Assert.NotEqual(atTwelve.AmbientColor, atThirteen.AmbientColor);
    }

    [Fact]
    public void Resolve_MidMorning_BlendsDayTowardHighNoon()
    {
        // 9.5h is halfway between sunriseEnd (7) and solar noon (12) → Day/HighNoon midpoint, not solid Day.
        var w = WeatherWithAmbient6(
            new WeatherRgba(10, 12, 14, 255), new WeatherRgba(200, 210, 220, 255),
            new WeatherRgba(50, 40, 30, 255), new WeatherRgba(5, 5, 8, 255),
            new WeatherRgba(100, 110, 120, 255), new WeatherRgba(0, 0, 0, 0));
        var a = AtmosphereState.Resolve(9.5f, w, CleanTiming);
        AssertColor(150, 160, 170, a.AmbientColor); // lerp(Day, HighNoon, 0.5)
    }

    [Fact]
    public void Resolve_MidnightField_IsNotUsedAsAColorBand()
    {
        var w = WeatherWithAmbient6(
            new WeatherRgba(10, 12, 14, 255), new WeatherRgba(200, 210, 220, 255),
            new WeatherRgba(50, 40, 30, 255), new WeatherRgba(80, 80, 100, 255),
            new WeatherRgba(0, 0, 0, 0), new WeatherRgba(2, 2, 4, 255));

        var justBefore = AtmosphereState.Resolve(23.99f, w, CleanTiming).AmbientColor;
        var justAfter = AtmosphereState.Resolve(0.01f, w, CleanTiming).AmbientColor;
        AssertColor(80, 80, 100, justBefore);
        AssertColor(80, 80, 100, justAfter);
        var evening = AtmosphereState.Resolve(21.5f, w, CleanTiming).AmbientColor;
        AssertColor(80, 80, 100, evening);
    }

    [Fact]
    public void Resolve_ModernWeatherSamplesEverySunriseTransitionBand()
    {
        var zero = new WeatherRgba(0, 0, 0, 0);
        var colors = Enumerable.Repeat(new WeatherColor(zero, zero, zero, zero), 15).ToArray();
        colors[(int)WeatherColorType.Ambient] = new WeatherColor(new WeatherTimeBands<WeatherRgba>(
            new WeatherRgba(80, 0, 0, 255),
            new WeatherRgba(160, 0, 0, 255),
            new WeatherRgba(96, 0, 0, 255),
            zero)
        {
            EarlySunrise = new WeatherRgba(20, 0, 0, 255),
            LateSunrise = new WeatherRgba(120, 0, 0, 255),
            EarlySunset = new WeatherRgba(144, 0, 0, 255),
            LateSunset = new WeatherRgba(40, 0, 0, 255)
        });
        var weather = new WeatherRecord { Colors = colors };

        // FO4 retail GetBeginSunriseColors/GetEndSunsetColors extend the climate windows by 0.5h.
        // CleanTiming therefore samples the five sunrise keys over 4.5..7.0 and the five sunset keys
        // over 17.0..19.5. GetTimes subdivides each interval into four exactly equal segments.
        AssertColor(20, 0, 0,
            AtmosphereState.Resolve(5.125f, weather, CleanTiming, game: BethesdaGame.Fallout4).AmbientColor);
        AssertColor(80, 0, 0,
            AtmosphereState.Resolve(5.75f, weather, CleanTiming, game: BethesdaGame.Fallout4).AmbientColor);
        AssertColor(120, 0, 0,
            AtmosphereState.Resolve(6.375f, weather, CleanTiming, game: BethesdaGame.Fallout4).AmbientColor);
        AssertColor(144, 0, 0,
            AtmosphereState.Resolve(17.625f, weather, CleanTiming, game: BethesdaGame.Fallout4).AmbientColor);
        AssertColor(96, 0, 0,
            AtmosphereState.Resolve(18.25f, weather, CleanTiming, game: BethesdaGame.Fallout4).AmbientColor);
        AssertColor(40, 0, 0,
            AtmosphereState.Resolve(18.875f, weather, CleanTiming, game: BethesdaGame.Fallout4).AmbientColor);
    }

    [Fact]
    public void ModernCloudBands_UseTheSameExtendedFo4ColorWindow()
    {
        var zero = new WeatherRgba(0, 0, 0, 0);
        var color = new WeatherColor(new WeatherTimeBands<WeatherRgba>(
            new WeatherRgba(80, 0, 0, 255), new WeatherRgba(160, 0, 0, 255), zero, zero)
        {
            EarlySunrise = new WeatherRgba(20, 0, 0, 255),
            LateSunrise = new WeatherRgba(120, 0, 0, 255),
            EarlySunset = zero,
            LateSunset = zero
        });
        var alpha = new WeatherCloudAlpha(new WeatherTimeBands<float>(0.4f, 0.8f, 0f, 0f)
        {
            EarlySunrise = 0.1f,
            LateSunrise = 0.6f,
            EarlySunset = 0f,
            LateSunset = 0f
        });

        var tint = AtmosphereState.SampleCloudColor(
            color, 5.125f, CleanTiming, BethesdaGame.Fallout4);
        var opacity = AtmosphereState.SampleCloudAlpha(
            alpha, 5.125f, CleanTiming, BethesdaGame.Fallout4);

        Assert.Equal(20f / 255f, tint.X, 5);
        Assert.Equal(0.1f, opacity, 5);
    }

    [Fact]
    public void Resolve_ZeroHighNoon_IsStillAuthored_WhileMidnightIsNotAColorEndpoint()
    {
        // Retail FillColorBlend reads a present HighNoon slot even when every byte is zero. Midnight
        // remains stored metadata and never replaces the Night color outside the daylight span.
        var four = WeatherWithAmbient(new WeatherRgba(10, 12, 14, 255), new WeatherRgba(200, 210, 220, 255),
            new WeatherRgba(50, 40, 30, 255), new WeatherRgba(5, 5, 8, 255));
        var six = WeatherWithAmbient6(new WeatherRgba(10, 12, 14, 255), new WeatherRgba(200, 210, 220, 255),
            new WeatherRgba(50, 40, 30, 255), new WeatherRgba(5, 5, 8, 255),
            new WeatherRgba(0, 0, 0, 0), new WeatherRgba(0, 0, 0, 0));

        AssertColor(200, 210, 220, AtmosphereState.Resolve(12f, four, CleanTiming).AmbientColor);
        AssertColor(0, 0, 0, AtmosphereState.Resolve(12f, six, CleanTiming).AmbientColor);
        Assert.Equal(
            AtmosphereState.Resolve(0f, four, CleanTiming).AmbientColor,
            AtmosphereState.Resolve(0f, six, CleanTiming).AmbientColor);
    }

    private static WeatherRecord WeatherWithAmbient6(WeatherRgba sunrise, WeatherRgba day, WeatherRgba sunset,
        WeatherRgba night, WeatherRgba highNoon, WeatherRgba midnight)
    {
        var zero = new WeatherRgba(0, 0, 0, 0);
        var colors = new WeatherColor[15];
        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = new WeatherColor(zero, zero, zero, zero);
        }

        colors[(int)WeatherColorType.Ambient] = new WeatherColor(sunrise, day, sunset, night, highNoon, midnight);
        return new WeatherRecord { Colors = colors };
    }

    private static WeatherRecord WeatherWithAmbient(WeatherRgba sunrise, WeatherRgba day, WeatherRgba sunset,
        WeatherRgba night)
    {
        var zero = new WeatherRgba(0, 0, 0, 0);
        var colors = new WeatherColor[15];
        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = new WeatherColor(zero, zero, zero, zero);
        }

        colors[(int)WeatherColorType.Ambient] = new WeatherColor(sunrise, day, sunset, night);
        return new WeatherRecord { Colors = colors };
    }

    private static void AssertColor(byte r, byte g, byte b, Vector3 actual)
    {
        Assert.Equal(r / 255f, actual.X, 3);
        Assert.Equal(g / 255f, actual.Y, 3);
        Assert.Equal(b / 255f, actual.Z, 3);
    }

    // --- HorizonGlow: the warm-band gate must be continuous across the daylight edges -------------
    // The old gate read |sunDir.Z| from SunDirection, which returns (0,0,-1) the instant the hour
    // leaves [sunriseBegin, sunsetEnd] — so a capture at exactly sunset-end (hour 19 with the default
    // timing) showed NO warm band while 18:59 showed a full one. The glow must instead decay over a
    // civil-twilight window (~6° of solar descent) past the edge, and stay zero in deep night (the
    // Midnight junk-teal fold protection).

    [Fact]
    public void HorizonGlow_ContinuousAcrossSunsetEnd()
    {
        // Just inside daylight the sun is at the horizon (sunDirZ ~ 0) => glow ~ 1.
        var inside = AtmosphereState.HorizonGlow(18.99f, 5f, 19f, 0.01f);
        // Just past sunset-end the twilight decay has barely started => glow ~ 1, NOT 0.
        var outside = AtmosphereState.HorizonGlow(19.01f, 5f, 19f, -1f);

        Assert.True(inside > 0.9f, $"glow just before sunset-end should be near 1, got {inside}");
        Assert.True(outside > 0.9f, $"glow just after sunset-end should be near 1, got {outside}");
        Assert.True(MathF.Abs(inside - outside) < 0.1f,
            $"glow must not step across sunset-end (inside {inside} vs outside {outside})");
    }

    [Fact]
    public void HorizonGlow_FadesOverCivilTwilight_ThenStaysZeroAllNight()
    {
        // Timing (5, 19): 14h daylight => descent rate π·50°/14h => ~0.53h twilight window.
        var fifteenMinutesAfter = AtmosphereState.HorizonGlow(19.25f, 5f, 19f, -1f);
        var oneHourAfter = AtmosphereState.HorizonGlow(20f, 5f, 19f, -1f);
        var deepNight = AtmosphereState.HorizonGlow(1f, 5f, 19f, -1f);

        Assert.True(fifteenMinutesAfter is > 0.2f and < 0.8f,
            $"afterglow should be mid-decay 15 min past sunset-end, got {fifteenMinutesAfter}");
        Assert.Equal(0f, oneHourAfter);
        Assert.Equal(0f, deepNight);
    }

    [Fact]
    public void HorizonGlow_PreSunriseMirrorsPostSunset_AndWrapsMidnight()
    {
        // 15 min before sunrise-begin: same decay as 15 min past sunset-end (dawn glow).
        var beforeSunrise = AtmosphereState.HorizonGlow(4.75f, 5f, 19f, -1f);
        var afterSunset = AtmosphereState.HorizonGlow(19.25f, 5f, 19f, -1f);
        Assert.Equal(afterSunset, beforeSunrise, 3);

        // Midnight wrap: hour 0 is 5 hours past sunset AND 5 hours before sunrise — zero either way.
        Assert.Equal(0f, AtmosphereState.HorizonGlow(0f, 5f, 19f, -1f));
    }

    [Fact]
    public void HorizonGlow_NoonUnchanged()
    {
        // Inside daylight the gate is the sun's horizon proximity — high sun => no glow (the daytime
        // sky must be untouched). sin(50°) ≈ 0.766 is the apex sunDir.Z.
        Assert.Equal(0f, AtmosphereState.HorizonGlow(12f, 5f, 19f, 0.766f));
    }

    // --- The Fallout 3 / New Vegas light vector (both retail GMST sets: 800 / -100 / -100) ----------------------
    // Both games light from FalloutNewVegasSunLight (FalloutNewVegasSunLightTests, Fallout3SunLightTests); the
    // sun DISC keeps the triangle position (SunBillboardDirection).

    [Fact]
    public void Resolve_FalloutNewVegas_LightsFromSunUpdateVectorAtNoon()
    {
        var fnv = AtmosphereState.Resolve(13f, climate: FnvTiming(), game: BethesdaGame.FalloutNewVegas);
        var fo3 = AtmosphereState.Resolve(13f, climate: FnvTiming(), game: BethesdaGame.Fallout3);
        var generic = AtmosphereState.Resolve(13f, climate: FnvTiming());

        // New Vegas: the light is normalize(x, 100, 100) = (0, 0.707107, 0.707107) at x = 0 (FNV-DAYLIGHT C18,
        // C20), while the disc keeps the triangle position's near-zenith apex.
        Assert.Equal(0f, fnv.SunWorldDirection.X, 5);
        Assert.Equal(0.707107f, fnv.SunWorldDirection.Y, 5);
        Assert.Equal(0.707107f, fnv.SunWorldDirection.Z, 5);
        Assert.True(fnv.SunBillboardDirection.Z > 0.98f, "FNV disc apex about 83 degrees (engine GMSTs)");
        // Fallout 3 runs the same Sun::Update and Lighting30 code (FO3-SUN): the same light, bit for bit, through
        // the same path. Near miss: its former light, the disc, which it keeps as its billboard only.
        Assert.Equal(fnv.SunWorldDirection, fo3.SunWorldDirection);
        Assert.True(fo3.SunBillboardDirection.Z > 0.98f, "Fallout 3 disc apex about 83 degrees (engine GMSTs)");
        Assert.True(fo3.SunWorldDirection.Z < 0.71f, "Fallout 3 lights from its disc");
        Assert.True(generic.SunWorldDirection.Z < 0.85f, "games without a recovered path keep the analytic 50 degree arc");
    }

    private static AtmosphereState.ClimateTiming FnvTiming()
    {
        return AtmosphereState.ClimateTiming.FromClimateData(
            new ClimateTimingData(36, 48, 108, 120, 0, 0x83));
    }

    // --- Interior XCLL/LGTM lighting (time-of-day independent) ---------------------------------

    // GSProspectorSaloonInterior's real XCLL (FalloutNV.esm 0x00106185): packed colors are
    // R | G<<8 | B<<16.
    private static Dictionary<string, object?> SaloonXcll()
    {
        return new Dictionary<string, object?>
        {
            ["AmbientColor"] = (uint)(30 | (41 << 8) | (77 << 16)),
            ["DirectionalColor"] = (uint)(26 | (32 << 8) | (49 << 16)),
            ["FogColor"] = (uint)(55 | (55 << 8) | (94 << 16)),
            ["FogNear"] = 64f,
            ["FogFar"] = 3750f,
            ["DirectionalRotationXY"] = 0,
            ["DirectionalRotationZ"] = 250,
            ["DirectionalFade"] = 1.0f,
            ["FogClipDistance"] = 6600f,
            ["FogPow"] = 1.25f
        };
    }

    [Fact]
    public void ResolveInterior_UsesAuthoredXcll_TimeIndependent()
    {
        var r = AtmosphereState.ResolveInterior(SaloonXcll(), null);

        Assert.Equal(30 / 255f, r.AmbientColor.X, 3);
        Assert.Equal(41 / 255f, r.AmbientColor.Y, 3);
        Assert.Equal(77 / 255f, r.AmbientColor.Z, 3);
        Assert.Equal(26 / 255f, r.SunColor.X, 3); // directional = the interior "sun"
        Assert.Equal(64f, r.FogNear);
        Assert.Equal(3750f, r.FogFar);
        Assert.Equal(1.25f, r.FogPower, 3);
        Assert.Equal(1f, r.SunIntensity); // never fades with game hour
        Assert.Equal(r.FogColor, r.SkyTopColor); // no sky: fog doubles as backdrop
    }

    [Fact]
    public void ResolveInterior_FallsBackToTemplate_AndHonorsInheritBits()
    {
        var template = new Dictionary<string, object?>
        {
            ["AmbientColor"] = (uint)(60 | (60 << 8) | (60 << 16)),
            ["FogPower"] = 1.5f // LGTM DATA spelling (vs XCLL "FogPow") — the dual-key trap
        };

        // No XCLL at all → template values drive.
        var fromTemplate = AtmosphereState.ResolveInterior(null, template);
        Assert.Equal(60 / 255f, fromTemplate.AmbientColor.X, 3);
        Assert.Equal(1.5f, fromTemplate.FogPower, 3);

        // XCLL present but ambient inherit bit (0x01) set → template ambient wins, XCLL fog stays.
        var inherited = AtmosphereState.ResolveInterior(SaloonXcll(), template, 0x01);
        Assert.Equal(60 / 255f, inherited.AmbientColor.X, 3);
        Assert.Equal(64f, inherited.FogNear);

        // Inherit bits authored on a template-LESS cell (Saloon ships LNAM=0x9F, LTMP=NULL) must
        // still resolve from the XCLL, not to defaults.
        var noTemplate = AtmosphereState.ResolveInterior(SaloonXcll(), null, 0x9F);
        Assert.Equal(30 / 255f, noTemplate.AmbientColor.X, 3);
    }

    [Theory]
    [InlineData(5.0f, AtmosphereState.WeatherBandKind.Night,
        AtmosphereState.WeatherBandKind.EarlySunrise, 0f)]
    [InlineData(5.5f, AtmosphereState.WeatherBandKind.EarlySunrise,
        AtmosphereState.WeatherBandKind.Sunrise, 0f)]
    [InlineData(6.0f, AtmosphereState.WeatherBandKind.Sunrise,
        AtmosphereState.WeatherBandKind.LateSunrise, 0f)]
    [InlineData(6.5f, AtmosphereState.WeatherBandKind.LateSunrise,
        AtmosphereState.WeatherBandKind.Day, 0f)]
    [InlineData(18.5f, AtmosphereState.WeatherBandKind.LateSunset,
        AtmosphereState.WeatherBandKind.Night, 0f)]
    public void SelectWeatherBandBlend_ReportsModernAuthoredSegments(
        float hour,
        AtmosphereState.WeatherBandKind expectedFrom,
        AtmosphereState.WeatherBandKind expectedTo,
        float expectedWeight)
    {
        // FO76 intentionally uses the authored 5/7/17/19 windows without FO4's recovered ±0.5h
        // extension. Quarter-window vectors therefore land exactly on each five-band segment edge.
        var blend = AtmosphereState.SelectWeatherBandBlend(
            hour, CleanTiming, BethesdaGame.Fallout76,
            true, false);

        Assert.Equal(expectedFrom, blend.From);
        Assert.Equal(expectedTo, blend.To);
        Assert.Equal(expectedWeight, blend.ToWeight, 6);
    }

    [Theory]
    [InlineData(9.5f, AtmosphereState.WeatherBandKind.Day,
        AtmosphereState.WeatherBandKind.HighNoon, 0.5f)]
    [InlineData(14.5f, AtmosphereState.WeatherBandKind.HighNoon,
        AtmosphereState.WeatherBandKind.Day, 0.5f)]
    [InlineData(2f, AtmosphereState.WeatherBandKind.Night,
        AtmosphereState.WeatherBandKind.Night, 0f)]
    public void SelectWeatherBandBlend_ReportsClassicHighNoonWithoutUsingMidnight(
        float hour,
        AtmosphereState.WeatherBandKind expectedFrom,
        AtmosphereState.WeatherBandKind expectedTo,
        float expectedWeight)
    {
        var blend = AtmosphereState.SelectWeatherBandBlend(
            hour, CleanTiming, BethesdaGame.FalloutNewVegas,
            false, true);

        Assert.Equal(expectedFrom, blend.From);
        Assert.Equal(expectedTo, blend.To);
        Assert.Equal(expectedWeight, blend.ToWeight, 6);
    }

    [Fact]
    public void SelectWeatherBandBlend_ClassicHighNoonPeaksAtFixedTwelve()
    {
        var asymmetricTiming = new AtmosphereState.ClimateTiming(6f, 8f, 18f, 20f);

        var blend = AtmosphereState.SelectWeatherBandBlend(
            12f, asymmetricTiming, BethesdaGame.FalloutNewVegas,
            false, true);

        Assert.Equal(AtmosphereState.WeatherBandKind.Day, blend.From);
        Assert.Equal(AtmosphereState.WeatherBandKind.HighNoon, blend.To);
        Assert.Equal(1f, blend.ToWeight, 6);
    }

    // --- OB-SKYHDR: Oblivion's NAM0 windows widen by the load order's fDaytimeColorExtension (C20, C21) -------------

    // DefaultClimate (0x15F) TNAM 24 3c 60 78: 6, 10, 16 and 20 h; Oblivion.esm authors fDaytimeColorExtension 1.0.
    private static readonly AtmosphereState.ClimateTiming Tes4DefaultClimate = new(6f, 10f, 16f, 20f)
    {
        DaytimeColorExtensionHours = 1f
    };

    // Clear (0x38EEE) NAM0 type 9, the retail bytes: sunrise, day, sunset, night.
    private static readonly WeatherColor ClearUpperClouds = new(
        new WeatherRgba(255, 225, 196, 0),
        new WeatherRgba(255, 255, 255, 0),
        new WeatherRgba(255, 164, 119, 0),
        new WeatherRgba(6, 15, 26, 0));

    /// <summary>
    ///     Sky::UpdateColors samples NAM0 over [max(0, srB - e), min(23.99, ssE + e)] (0x53FC10, 0x53FC90). With e = 1 h,
    ///     Clear's upper clouds (type 9) at 06:00 and 19:30 are the verifier's emulated values. Near misses: the exe
    ///     default 0.5 (no GMST) and the unwidened windows (BethesdaGame.Unknown) both differ at 06:00 and 19:30.
    /// </summary>
    [Fact]
    public void SampleCloudColor_Tes4WidensByAuthoredExtension()
    {
        AssertRgbClose(new Vector3(0.4141176f, 0.3882353f, 0.3686275f),
            AtmosphereState.SampleCloudColor(ClearUpperClouds, 6f, Tes4DefaultClimate, BethesdaGame.Oblivion));
        AssertRgbClose(new Vector3(0.6094118f, 0.4094118f, 0.3207843f),
            AtmosphereState.SampleCloudColor(ClearUpperClouds, 19.5f, Tes4DefaultClimate, BethesdaGame.Oblivion));
        AssertRgbClose(new Vector3(6f, 15f, 26f) / 255f,
            AtmosphereState.SampleCloudColor(ClearUpperClouds, 2f, Tes4DefaultClimate, BethesdaGame.Oblivion));
        AssertRgbClose(Vector3.One,
            AtmosphereState.SampleCloudColor(ClearUpperClouds, 12f, Tes4DefaultClimate, BethesdaGame.Oblivion));

        var exeDefault = Tes4DefaultClimate with { DaytimeColorExtensionHours = null };
        foreach (var hour in new[] { 6f, 19.5f })
        {
            var widened = AtmosphereState.SampleCloudColor(ClearUpperClouds, hour, Tes4DefaultClimate, BethesdaGame.Oblivion);
            var halfHour = AtmosphereState.SampleCloudColor(ClearUpperClouds, hour, exeDefault, BethesdaGame.Oblivion);
            var unwidened = AtmosphereState.SampleCloudColor(ClearUpperClouds, hour, Tes4DefaultClimate, BethesdaGame.Unknown);
            Assert.True(MathF.Abs(widened.X - halfHour.X) > 0.05f, $"e = 0.5 matched e = 1 at {hour}");
            Assert.True(MathF.Abs(widened.X - unwidened.X) > 0.05f, $"no widening matched e = 1 at {hour}");
        }
    }

    /// <summary>
    ///     Stars::Update (0x5444AA..0x54457E, emulated; C21) on DefaultClimate with e = 1: 1 up to 5 h, 0.6 at 6, 0.2 at 7,
    ///     0 from 8 to 18, 0.2 at 19, 0.6 at 20, 1 from 21. Near misses: the former daylight fade (0.25 at 08:00 and
    ///     18:00) and e = 0.5 (0.7778 at 06:00).
    /// </summary>
    [Theory]
    [InlineData(5f, 1f)]
    [InlineData(6f, 0.6f)]
    [InlineData(7f, 0.2f)]
    [InlineData(8f, 0f)]
    [InlineData(12f, 0f)]
    [InlineData(18f, 0f)]
    [InlineData(19f, 0.2f)]
    [InlineData(20f, 0.6f)]
    [InlineData(21f, 1f)]
    [InlineData(2f, 1f)]
    public void ResolveStarVisibility_Tes4FollowsExtendedWindows(float hour, float expected)
    {
        Assert.Equal(expected, AtmosphereState.ResolveStarVisibility(hour, Tes4DefaultClimate, BethesdaGame.Oblivion), 4);

        // Near miss: the exe default 0.5 h, which no Oblivion.esm load order uses.
        var halfHour = AtmosphereState.ResolveStarVisibility(
            6f, Tes4DefaultClimate with { DaytimeColorExtensionHours = 0.5f }, BethesdaGame.Oblivion);
        Assert.Equal(0.7778f, halfHour, 4);
        // Near miss: the daylight fade every unread game keeps draws stars at 08:00.
        Assert.Equal(0.25f, AtmosphereState.ResolveStarVisibility(8f, Tes4DefaultClimate, BethesdaGame.Unknown), 4);
    }

    /// <summary>
    ///     Resolve normalizes the climate windows before the star schedule; the authored extension must survive it:
    ///     07:00 gives 0.2. Near miss: a normalized timing that drops the field gives e = 0.5, 0.3333.
    /// </summary>
    [Fact]
    public void Resolve_KeepsExtensionThroughNormalization()
    {
        var resolved = AtmosphereState.Resolve(7f, climate: Tes4DefaultClimate, game: BethesdaGame.Oblivion);
        var dropped = AtmosphereState.Resolve(
            7f, climate: Tes4DefaultClimate with { DaytimeColorExtensionHours = null }, game: BethesdaGame.Oblivion);

        Assert.Equal(0.2f, resolved.StarVisibility, 4);
        Assert.Equal(0.3333f, dropped.StarVisibility, 4);
    }

    /// <summary>
    ///     A game that widens by the recovered constant ignores an authored extension (review D11): Skyrim with
    ///     DaytimeColorExtensionHours = 1 still widens by 0.5 h. Near miss: Oblivion's reading of the same timing.
    /// </summary>
    [Fact]
    public void SampleWeatherColor_SkyrimIgnoresAuthoredExtension()
    {
        var skyrimAuthored = AtmosphereState.SampleWeatherColor(ClearUpperClouds, 6f, Tes4DefaultClimate, BethesdaGame.Skyrim);
        var skyrimDefault = AtmosphereState.SampleWeatherColor(
            ClearUpperClouds, 6f, Tes4DefaultClimate with { DaytimeColorExtensionHours = null }, BethesdaGame.Skyrim);
        var oblivion = AtmosphereState.SampleWeatherColor(ClearUpperClouds, 6f, Tes4DefaultClimate, BethesdaGame.Oblivion);

        Assert.Equal(skyrimDefault, skyrimAuthored);
        Assert.True(MathF.Abs(skyrimAuthored.X - oblivion.X) > 0.05f);
    }

    /// <summary>
    ///     FO4-NIGHT K1 (owner call 7.1 (a)): Fallout 4's color windows widen by the load order's fDaytimeColorExtension.
    ///     With Fallout4.esm's 2.0 on CommonwealthClear's climate (5/9/17/21 h) 21:30 is solid LateSunset and 04:30 solid
    ///     EarlySunrise; with no GMST (the exe's 0.5) 21:30 is Night and 04:30 is still Night. The existing Fallout 4
    ///     star vectors above keep their values: their timing carries no extension, so 0.5 applies.
    /// </summary>
    [Fact]
    public void SelectWeatherBandBlend_Fallout4WidensByTheGmst()
    {
        var gmst = new AtmosphereState.ClimateTiming(5f, 9f, 17f, 21f) { DaytimeColorExtensionHours = 2f };
        var exeDefault = gmst with { DaytimeColorExtensionHours = null };

        var dusk = AtmosphereState.SelectWeatherBandBlend(21.5f, gmst, BethesdaGame.Fallout4, true, false);
        Assert.Equal(AtmosphereState.WeatherBandKind.LateSunset, dusk.From);
        Assert.Equal(0f, dusk.ToWeight, 6);
        var dawn = AtmosphereState.SelectWeatherBandBlend(4.5f, gmst, BethesdaGame.Fallout4, true, false);
        Assert.Equal(AtmosphereState.WeatherBandKind.EarlySunrise, dawn.From);
        Assert.Equal(0f, dawn.ToWeight, 6);

        var duskDefault = AtmosphereState.SelectWeatherBandBlend(
            21.5f, exeDefault, BethesdaGame.Fallout4, true, false);
        Assert.Equal(AtmosphereState.WeatherBandKind.Night, duskDefault.From);
        Assert.Equal(AtmosphereState.WeatherBandKind.Night, duskDefault.To);
        var dawnDefault = AtmosphereState.SelectWeatherBandBlend(4.5f, exeDefault, BethesdaGame.Fallout4, true, false);
        Assert.Equal(AtmosphereState.WeatherBandKind.Night, dawnDefault.From);
    }

    // --- Fallout 76 exteriors: the sky term replaces the DALC cube's mean (FO76-AMBIENT-FIX) ----------------------
    // Fixture: NAM0 rows equal in all bands; Sky-Upper (86, 123, 191), Ambient (93, 93, 93), Sunlight (220, 220, 220),
    // Sky-Lower and Horizon both (143, 169, 215); NewWeatherClear_i's green Day DALC cube in every band. Values are
    // e1_design_numbers.txt's PREDICTIONS of BMT's term, not parity with the game.

    private static readonly WeatherAmbientCube GreenDayCube = new()
    {
        PositiveX = new WeatherRgba(97, 113, 130, 255),
        NegativeX = new WeatherRgba(75, 93, 111, 255),
        PositiveY = new WeatherRgba(5, 188, 65, 255),
        NegativeY = new WeatherRgba(93, 113, 132, 255),
        PositiveZ = new WeatherRgba(42, 52, 62, 255),
        NegativeZ = new WeatherRgba(101, 133, 169, 255)
    };

    /// <summary>
    ///     Resolve alone has no image spaces, so the flat value is the sky term at the engine slot's K 0.30 with the
    ///     factor 0.6 x 1.2 / 0.85 (e1 line 29: "(0.271473, 0.329986, 0.437737)"). Catches: the cube mean left
    ///     (0.269935, 0.452288, 0.437255); the composite dropped, f 0.6 (0.232088, 0.282112, 0.374231); round two's
    ///     upper-only term (0.148364, 0.188348, 0.263643); round one's average (0.504902, 0.617647, 0.819608); the
    ///     NAM0 Ambient row (0.364706); the gate placed before the DALC block (the mean overwrites it).
    /// </summary>
    [Fact]
    public void Resolve_Fallout76Exterior_FlatAmbientIsTheSkyTermAtTheEngineDefaults()
    {
        var resolved = AtmosphereState.Resolve(12f, Fallout76SkyFixture(Cubes(GreenDayCube), null), CleanTiming,
            game: BethesdaGame.Fallout76);

        AssertVectorClose(new Vector3(0.271473f, 0.329986f, 0.437737f), resolved.AmbientColor, 1e-5f);
    }

    /// <summary>
    ///     The flat value depends on the sky colors only: (a) the cube's Y+ changed from (5, 188, 65) to (93, 113, 132),
    ///     (b) no cube and no mean bands, (c) no cube and mean bands near the green cube's mean all give test 9's value
    ///     bit for bit, while the record's cube is still sampled into DirectionalAmbient (the override uploads it).
    ///     Catches any DALC face or mean feeding the Fallout 76 flat value, and a gate that drops the record's cube.
    /// </summary>
    [Fact]
    public void Resolve_Fallout76Exterior_AmbientDoesNotDependOnTheDalcData()
    {
        var baseline = AtmosphereState.Resolve(12f, Fallout76SkyFixture(Cubes(GreenDayCube), null), CleanTiming,
            game: BethesdaGame.Fallout76);
        var neutralY = AtmosphereState.Resolve(12f,
            Fallout76SkyFixture(Cubes(GreenDayCube with { PositiveY = new WeatherRgba(93, 113, 132, 255) }), null),
            CleanTiming, game: BethesdaGame.Fallout76);
        var noCube = AtmosphereState.Resolve(12f, Fallout76SkyFixture(null, null), CleanTiming,
            game: BethesdaGame.Fallout76);
        var meanOnly = AtmosphereState.Resolve(12f, Fallout76SkyFixture(null, SolidColor(69, 115, 112)), CleanTiming,
            game: BethesdaGame.Fallout76);

        Assert.Equal(baseline.AmbientColor, neutralY.AmbientColor);
        Assert.Equal(baseline.AmbientColor, noCube.AmbientColor);
        Assert.Equal(baseline.AmbientColor, meanOnly.AmbientColor);
        Assert.NotNull(baseline.DirectionalAmbient);
        Assert.Equal(188f / 255f, baseline.DirectionalAmbient.GetValueOrDefault().PositiveY.Y, 6);
    }

    /// <summary>
    ///     Fallout 4 and Skyrim keep the cube mean (413, 692, 669) / 6 / 255 = (0.269935, 0.452288, 0.437255) (e1 line
    ///     30). Catches the Fallout 76 gate leaking to another game.
    /// </summary>
    [Fact]
    public void Resolve_Fallout4AndSkyrim_KeepTheCubeMean()
    {
        foreach (var game in new[] { BethesdaGame.Fallout4, BethesdaGame.Skyrim })
        {
            var resolved = AtmosphereState.Resolve(12f, Fallout76SkyFixture(Cubes(GreenDayCube), null), CleanTiming,
                game: game);
            AssertVectorClose(new Vector3(0.269935f, 0.452288f, 0.437255f), resolved.AmbientColor, 1e-5f);
        }
    }

    /// <summary>
    ///     A weather transition lerps the two flat values: outgoing Sky-Upper (16, 18, 25), Sky-Lower = Horizon (24, 30,
    ///     40), no cube; current the fixture; weight 0.25: (0.102520, 0.125199, 0.166666) (e1 line 31). The transition
    ///     result carries no Fallout76SkyAmbient (only Fallout76ExteriorAmbient.Apply sets it). Catches a transition
    ///     that keeps either side's cube mean, the weight reversed (0.75 current), and a term set outside Apply.
    /// </summary>
    [Fact]
    public void ResolveWeatherTransition_Fallout76_LerpsTheFlatValues()
    {
        var current = Fallout76SkyFixture(Cubes(GreenDayCube), null);
        var outgoing = Fallout76SkyFixture(null, null, SolidColor(16, 18, 25), SolidColor(24, 30, 40));

        var resolved = AtmosphereState.ResolveWeatherTransition(12f, current, outgoing, 0.25f, CleanTiming,
            game: BethesdaGame.Fallout76);

        AssertVectorClose(new Vector3(0.102520f, 0.125199f, 0.166666f), resolved.AmbientColor, 1e-5f);
        Assert.Null(resolved.Fallout76SkyAmbient);
    }

    private static WeatherTimeBands<WeatherAmbientCube> Cubes(WeatherAmbientCube cube)
    {
        return new WeatherTimeBands<WeatherAmbientCube>(cube, cube, cube, cube);
    }

    private static WeatherColor SolidColor(byte r, byte g, byte b)
    {
        var color = new WeatherRgba(r, g, b, 255);
        return new WeatherColor(color, color, color, color);
    }

    private static WeatherRecord Fallout76SkyFixture(
        WeatherTimeBands<WeatherAmbientCube>? cubes,
        WeatherColor? meanBands,
        WeatherColor? skyUpper = null,
        WeatherColor? skyLowerAndHorizon = null)
    {
        var colors = new WeatherColor[9];
        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = SolidColor(64, 64, 64);
        }

        colors[(int)WeatherColorType.SkyUpper] = skyUpper ?? SolidColor(86, 123, 191);
        colors[(int)WeatherColorType.Ambient] = SolidColor(93, 93, 93);
        colors[(int)WeatherColorType.Sunlight] = SolidColor(220, 220, 220);
        colors[(int)WeatherColorType.SkyLower] = skyLowerAndHorizon ?? SolidColor(143, 169, 215);
        colors[(int)WeatherColorType.Horizon] = skyLowerAndHorizon ?? SolidColor(143, 169, 215);
        return new WeatherRecord { Colors = colors, DirectionalAmbientCubes = cubes, DirectionalAmbient = meanBands };
    }

    [Theory]
    [InlineData(BethesdaGame.Oblivion, 0f)]
    [InlineData(BethesdaGame.Oblivion, 12f)]
    [InlineData(BethesdaGame.Fallout3, 0f)]
    [InlineData(BethesdaGame.Fallout3, 12f)]
    [InlineData(BethesdaGame.FalloutNewVegas, 0f)]
    [InlineData(BethesdaGame.FalloutNewVegas, 12f)]
    public void AboveWaterHorizonKeepsItsOwnWeatherRow(BethesdaGame game, float hour)
    {
        var colors = Enumerable.Repeat(SolidColor(16, 32, 64), 10).ToArray();
        colors[(int)WeatherColorType.Horizon] = SolidColor(128, 192, 255);
        colors[(int)WeatherColorType.Fog] = SolidColor(24, 48, 72);
        var atmosphere = AtmosphereState.Resolve(hour, new WeatherRecord { Colors = colors }, CleanTiming, game: game);
        AssertVectorClose(new Vector3(128, 192, 255) / 255f, atmosphere.SkyHorizonColor, 1e-5f);
        AssertVectorClose(new Vector3(16, 32, 64) / 255f, atmosphere.SkyLowerColor, 1e-5f);
        AssertVectorClose(new Vector3(24, 48, 72) / 255f, atmosphere.FogColor, 1e-5f);
    }

    private static void AssertVectorClose(Vector3 expected, Vector3 actual, float tolerance)
    {
        var difference = Vector3.Abs(expected - actual);
        Assert.True(MathF.Max(difference.X, MathF.Max(difference.Y, difference.Z)) <= tolerance,
            $"Expected {expected}, got {actual}.");
    }

    private static void AssertRgbClose(Vector3 expected, Vector4 actual)
    {
        var difference = Vector3.Abs(expected - new Vector3(actual.X, actual.Y, actual.Z));
        Assert.True(MathF.Max(difference.X, MathF.Max(difference.Y, difference.Z)) <= 1e-5f,
            $"Expected {expected}, got {actual}.");
    }
}