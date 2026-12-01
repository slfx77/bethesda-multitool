using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     New Vegas daylight (FNV-DAYLIGHT, read in the X360 MemDebug 2010-8-22 build and the PC 1.4 image, verified
///     against both April X360 dumps). The expected vectors are an independent float64 restatement of Sun::Update's
///     light vector (C18) and Lighting30's negation (C20): L = normalize(x, -fSunYExtreme, -fSunZExtreme), x the
///     triangle wave's horizontal position (design/expected_values.py), not the production helpers. Climate
///     6 / 8 / 18 / 20 with GMSTs 800 / -100 / -100 and fSunAlphaTransTime 2 unless stated.
/// </summary>
public sealed class FalloutNewVegasSunLightTests
{
    private const float Tolerance = 1e-5f;
    private static readonly AtmosphereState.ClimateTiming Climate = new(6f, 8f, 18f, 20f);

    private static readonly WeatherRgba Sunrise = new(200, 100, 0, 255);
    private static readonly WeatherRgba Day = new(255, 255, 255, 255);
    private static readonly WeatherRgba Sunset = new(180, 60, 20, 255);
    private static readonly WeatherRgba Night = new(20, 30, 60, 255);
    private static readonly WeatherRgba HighNoon = new(255, 240, 220, 255);

    /// <summary>The day leg reproduces Sun::Update's light vector, not the sun disc's direction.</summary>
    [Theory]
    [InlineData(6f, 0.984732f, 0.123091f, 0.123091f)]
    [InlineData(9f, 0.955330f, 0.208979f, 0.208979f)]
    [InlineData(12f, 0.628539f, 0.549972f, 0.549972f)]
    [InlineData(13f, 0f, 0.707107f, 0.707107f)]
    [InlineData(18f, -0.970714f, 0.169875f, 0.169875f)]
    public void Direction_DayLeg_MatchesSunUpdate(float hour, float x, float y, float z)
    {
        var actual = FalloutNewVegasSunLight.Direction(hour, Climate, 800f, -100f, -100f, 2f);

        VectorAssert.Equal(new Vector3(x, y, z), actual, Tolerance);
    }

    /// <summary>
    ///     Near miss (C19's margin): the disc's normalized triangle position, BMT's former light, sits more than
    ///     0.37 from L in its largest component at 12:00, (0.162724, -0.142384, 0.976344) against L.
    /// </summary>
    [Fact]
    public void Direction_IsNotTheSunDiscDirection()
    {
        var light = FalloutNewVegasSunLight.Direction(12f, Climate, 800f, -100f, -100f, 2f);
        var disc = Vector3.Normalize(SkySunProfile.ComputeTrianglePosition(12f, 6f, 8f, 18f, 20f, 800f, -100f));

        VectorAssert.Equal(new Vector3(0.162724f, -0.142384f, 0.976344f), disc, Tolerance);
        var difference = Vector3.Abs(light - disc);
        Assert.True(MathF.Max(difference.X, MathF.Max(difference.Y, difference.Z)) > 0.37f,
            $"the light {light} is the disc {disc}");
    }

    /// <summary>
    ///     The night legs run the same code (Read), so the light keeps shining with the night band. These pins are
    ///     BMT's linear night parameter, which is Inferred (approximation A-7); no dump runs at night (O-7), so a
    ///     later read of the night x may move them without being a regression.
    /// </summary>
    [Theory]
    [InlineData(2f, 0.749269f, 0.468293f, 0.468293f)]
    [InlineData(20.25f, -0.983124f, 0.129358f, 0.129358f)]
    [InlineData(23f, -0.914659f, 0.285831f, 0.285831f)]
    public void Direction_NightLeg_KeepsShining(float hour, float x, float y, float z)
    {
        var actual = FalloutNewVegasSunLight.Direction(hour, Climate, 800f, -100f, -100f, 2f);

        VectorAssert.Equal(new Vector3(x, y, z), actual, Tolerance);
        Assert.True(actual.Z > 0f, "the night light still comes from above the horizon");
    }

    /// <summary>All three GMSTs reach the vector; near misses: ignoring fSunZExtreme, and the compiled defaults.</summary>
    [Fact]
    public void Direction_ReadsAllThreeGmsts()
    {
        var actual = FalloutNewVegasSunLight.Direction(12f, Climate, 600f, 300f, 50f, 2f);
        VectorAssert.Equal(new Vector3(0.271260f, -0.949410f, -0.158235f), actual, Tolerance);

        // A rule that ignores fSunZExtreme and mirrors Y into Z: normalize(x, -Y, Y) = (0.198030, -0.693103, 0.693103).
        var zIgnored = FalloutNewVegasSunLight.Direction(12f, Climate, 600f, 300f, -300f, 2f);
        VectorAssert.Equal(new Vector3(0.198030f, -0.693103f, 0.693103f), zIgnored, Tolerance);
        Assert.True(Vector3.Distance(actual, zIgnored) > 0.5f);

        // The executables' compiled defaults -400 / 25 / -100 miss the retail-GMST light at 12:00.
        var compiled = FalloutNewVegasSunLight.Direction(12f, Climate, -400f, 25f, -100f, 2f);
        VectorAssert.Equal(new Vector3(-0.484848f, -0.212121f, 0.848485f), compiled, Tolerance);
        var retail = FalloutNewVegasSunLight.Direction(12f, Climate, 800f, -100f, -100f, 2f);
        Assert.True(Vector3.Distance(retail, compiled) > 1f);
    }

    /// <summary>The profile's GMST fallbacks are FalloutNV.esm's 800 / -100 / -100; a non-finite override falls back.</summary>
    [Fact]
    public void ResolveNewVegasLightDirection_UsesTheMastersFallbacks()
    {
        var profile = SkySunProfile.ForGame(BethesdaGame.FalloutNewVegas);
        var expected = FalloutNewVegasSunLight.Direction(12f, Climate, 800f, -100f, -100f, 2f);

        VectorAssert.Equal(expected, profile.ResolveNewVegasLightDirection(12f, Climate), Tolerance);
        VectorAssert.Equal(expected,
            profile.ResolveNewVegasLightDirection(12f, Climate, float.NaN, null, float.PositiveInfinity), Tolerance);
        // Near miss: a finite override is honored.
        var overridden = profile.ResolveNewVegasLightDirection(12f, Climate, sunZExtreme: 100f);
        Assert.True(overridden.Z < 0f);
    }

    /// <summary>
    ///     Sun::Update copies the Sunlight band into the light unscaled (C6): at 19:30 the color is the band alone,
    ///     0.8 x sunset + 0.2 x night over the widened window (20.5 h end, 19.25 h midpoint), while the disc
    ///     visibility is 0.25. At 02:00 the night band lights the scene, in Fallout 3 too (FO3-SUN: the same copy,
    ///     Fallout3_PC.exe 0x6C9B03..0x6C9B60). Near misses: the former color x visibility, and the Legacy profile
    ///     (Unknown, the stand-in Fallout 3 used before FO3-SUN), whose faded color is zero at 02:00.
    /// </summary>
    [Fact]
    public void Resolve_NewVegasSunColorIsNotFaded()
    {
        var weather = Weather();
        var dusk = AtmosphereState.Resolve(19.5f, weather, Climate, game: BethesdaGame.FalloutNewVegas);
        var night = AtmosphereState.Resolve(2f, weather, Climate, game: BethesdaGame.FalloutNewVegas);
        var fallout3Night = AtmosphereState.Resolve(2f, weather, Climate, game: BethesdaGame.Fallout3);
        var legacyNight = AtmosphereState.Resolve(2f, weather, Climate, game: BethesdaGame.Unknown);

        VectorAssert.Equal(Mix(Sunset, 0.8f, Night), dusk.SunColor, Tolerance);
        Assert.Equal(0.25f, dusk.SunIntensity, 5);
        Assert.True(Vector3.Distance(dusk.SunColor, dusk.SunColor * dusk.SunIntensity) > 2f / 255f);
        VectorAssert.Equal(Mix(Night, 1f, Night), night.SunColor, Tolerance);
        Assert.Equal(0f, night.SunIntensity);
        Assert.Equal(night.SunColor, fallout3Night.SunColor);
        Assert.Equal(Vector3.Zero, legacyNight.SunColor);
    }

    /// <summary>
    ///     Without an authored NAM0 Sunlight row the placeholder palette (whose night slot is the day sun) keeps the
    ///     daylight fade (stated approximation A-12, design review DR-03): no full daytime sun at night. Near miss:
    ///     an authored row lights the night.
    /// </summary>
    [Fact]
    public void Resolve_NewVegasWithoutAuthoredSunlight_KeepsTheVisibilityFade()
    {
        var noWeather = AtmosphereState.Resolve(2f, climate: Climate, game: BethesdaGame.FalloutNewVegas);
        var shortRow = AtmosphereState.Resolve(2f, Weather() with { Colors = Weather().Colors.Take(4).ToArray() },
            Climate, game: BethesdaGame.FalloutNewVegas);
        var authored = AtmosphereState.Resolve(2f, Weather(), Climate, game: BethesdaGame.FalloutNewVegas);

        Assert.Equal(Vector3.Zero, noWeather.SunColor);
        Assert.Equal(Vector3.Zero, shortRow.SunColor);
        Assert.True(authored.SunColor.LengthSquared() > 0f);
    }

    /// <summary>
    ///     The NAM0 colors sample over [srB - 0.5, ssE + 0.5] (fDaytimeColorExtension, C2 and C3), and Fallout 3's
    ///     equal them (FO3-SUN). Near miss: the same hours under the authored windows (Unknown, the Legacy profile
    ///     Fallout 3 used before FO3-SUN), each different and pinned too.
    /// </summary>
    [Theory]
    [InlineData(5.75f, 'r', 0.2f, 'n', 'n', 1f, 'n')]
    [InlineData(6.0f, 'r', 0.4f, 'n', 'n', 1f, 'n')]
    [InlineData(18.5f, 's', 0.4f, 'd', 's', 0.5f, 'd')]
    [InlineData(19.5f, 's', 0.8f, 'n', 's', 0.5f, 'n')]
    [InlineData(20.25f, 's', 0.2f, 'n', 'n', 1f, 'n')]
    public void Resolve_NewVegasColorWindowsExtendHalfHour(float hour, char newVegasFirst, float newVegasWeight,
        char newVegasSecond, char authoredFirst, float authoredWeight, char authoredSecond)
    {
        var newVegas = AtmosphereState.Resolve(hour, Weather(), Climate, game: BethesdaGame.FalloutNewVegas);
        var fallout3 = AtmosphereState.Resolve(hour, Weather(), Climate, game: BethesdaGame.Fallout3);
        var authored = AtmosphereState.Resolve(hour, Weather(), Climate, game: BethesdaGame.Unknown);
        var expectedNewVegas = Mix(Band(newVegasFirst), newVegasWeight, Band(newVegasSecond));
        var expectedAuthored = Mix(Band(authoredFirst), authoredWeight, Band(authoredSecond));

        VectorAssert.Equal(expectedNewVegas, newVegas.AmbientColor, 2e-6f);
        Assert.Equal(newVegas.AmbientColor, fallout3.AmbientColor);
        VectorAssert.Equal(expectedAuthored, authored.AmbientColor, 2e-6f);
        Assert.True(Vector3.Distance(newVegas.AmbientColor, authored.AmbientColor) > 2f / 255f,
            $"hour {hour}: the extension does not move the color");
    }

    /// <summary>
    ///     The cloud layers stay on the authored windows: no read covers New Vegas's cloud colors (design review
    ///     DR-02), and Fallout 3 shares that profile (FO3-SUN did not adopt its cloud loop). At 18:30 and 19:30 New
    ///     Vegas's cloud color and opacity equal the authored-window reference (Unknown) and Fallout 3's; near miss:
    ///     Fallout 4's extended cloud windows differ, as New Vegas's own NAM0 colors do.
    /// </summary>
    [Theory]
    [InlineData(18.5f)]
    [InlineData(19.5f)]
    public void CloudBands_NewVegasStayOnTheAuthoredWindows(float hour)
    {
        var color = new WeatherColor(Sunrise, Day, Sunset, Night);
        var alpha = new WeatherCloudAlpha(0.4f, 0.8f, 0.6f, 0.1f);

        var newVegasColor = AtmosphereState.SampleCloudColor(color, hour, Climate, BethesdaGame.FalloutNewVegas);
        var fallout3Color = AtmosphereState.SampleCloudColor(color, hour, Climate, BethesdaGame.Fallout3);
        var authoredColor = AtmosphereState.SampleCloudColor(color, hour, Climate, BethesdaGame.Unknown);
        var fallout4Color = AtmosphereState.SampleCloudColor(color, hour, Climate, BethesdaGame.Fallout4);
        var newVegasAlpha = AtmosphereState.SampleCloudAlpha(alpha, hour, Climate, BethesdaGame.FalloutNewVegas);
        var fallout3Alpha = AtmosphereState.SampleCloudAlpha(alpha, hour, Climate, BethesdaGame.Fallout3);
        var authoredAlpha = AtmosphereState.SampleCloudAlpha(alpha, hour, Climate, BethesdaGame.Unknown);
        var fallout4Alpha = AtmosphereState.SampleCloudAlpha(alpha, hour, Climate, BethesdaGame.Fallout4);

        Assert.Equal(authoredColor, newVegasColor);
        Assert.Equal(authoredAlpha, newVegasAlpha);
        Assert.Equal(newVegasColor, fallout3Color);
        Assert.Equal(newVegasAlpha, fallout3Alpha);
        Assert.True(Vector4.Distance(newVegasColor, fallout4Color) > 2f / 255f);
        Assert.True(MathF.Abs(newVegasAlpha - fallout4Alpha) > 0.01f);
        // 0.5 x day + 0.5 x sunset at 18:30 and 0.5 x sunset + 0.5 x night at 19:30 (midpoint 19 h).
        var expected = hour < 19f ? Mix(Day, 0.5f, Sunset) : Mix(Sunset, 0.5f, Night);
        VectorAssert.Equal(expected, new Vector3(newVegasColor.X, newVegasColor.Y, newVegasColor.Z), 2e-6f);
    }

    /// <summary>The disc keeps the triangle position; the light is the separate Sun::Update vector (13:00, x = 0).</summary>
    [Fact]
    public void Resolve_NewVegasKeepsBillboardSeparate()
    {
        var resolved = AtmosphereState.Resolve(13f, Weather(), Climate, game: BethesdaGame.FalloutNewVegas);

        VectorAssert.Equal(new Vector3(0f, -0.124035f, 0.992278f), resolved.SunBillboardDirection, Tolerance);
        VectorAssert.Equal(new Vector3(0f, 0.707107f, 0.707107f), resolved.SunWorldDirection, Tolerance);
    }

    /// <summary>
    ///     ResolveWeatherTransition hands fSunZExtreme to BOTH inner resolves: with an outgoing weather at weight 0.5
    ///     a Z of +100 flips the light's z below the horizon. Near miss: the same call with Z omitted stays above it
    ///     and equals the atomic resolve's direction (the light does not depend on the weather).
    /// </summary>
    [Fact]
    public void ResolveWeatherTransition_PassesZExtremeToBothSides()
    {
        var current = Weather();
        var outgoing = Weather() with { Colors = Enumerable.Repeat(new WeatherColor(Night, Night, Night, Night), 10).ToArray() };

        var flipped = AtmosphereState.ResolveWeatherTransition(12f, current, outgoing, 0.5f, Climate,
            game: BethesdaGame.FalloutNewVegas, sunZExtreme: 100f);
        var retail = AtmosphereState.ResolveWeatherTransition(12f, current, outgoing, 0.5f, Climate,
            game: BethesdaGame.FalloutNewVegas);
        var atomic = AtmosphereState.Resolve(12f, current, Climate, game: BethesdaGame.FalloutNewVegas);

        VectorAssert.Equal(new Vector3(0.628539f, 0.549972f, -0.549972f), flipped.SunWorldDirection, Tolerance);
        VectorAssert.Equal(new Vector3(0.628539f, 0.549972f, 0.549972f), retail.SunWorldDirection, Tolerance);
        VectorAssert.Equal(atomic.SunWorldDirection, retail.SunWorldDirection, Tolerance);
    }

    private static WeatherRecord Weather()
    {
        var color = new WeatherColor(Sunrise, Day, Sunset, Night, HighNoon, Night);
        return new WeatherRecord { Colors = Enumerable.Repeat(color, 10).ToArray() };
    }

    private static WeatherRgba Band(char band)
    {
        return band switch
        {
            'r' => Sunrise,
            'd' => Day,
            's' => Sunset,
            'n' => Night,
            _ => throw new ArgumentOutOfRangeException(nameof(band))
        };
    }

    private static Vector3 Mix(WeatherRgba first, float firstWeight, WeatherRgba second)
    {
        return (new Vector3(first.R, first.G, first.B) * firstWeight +
                new Vector3(second.R, second.G, second.B) * (1f - firstWeight)) / 255f;
    }
}
