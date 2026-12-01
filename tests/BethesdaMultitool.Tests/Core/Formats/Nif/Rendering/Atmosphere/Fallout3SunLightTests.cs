using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

/// <summary>
///     Fallout 3 daylight (FO3-SUN, read in Fallout3_PC.exe 1.7.0.4): the game runs New Vegas's Sun::Update (0x6C92D0),
///     Sky::FillColorBlend (0x6C2DD0 over GetBeginSunriseColors 0x6C3130 and GetEndSunsetColors 0x6C31A0, four bands,
///     no high noon) and Lighting30 light negation (0xBDAAB0), so BMT resolves it with New Vegas's rules. Every
///     expected value comes from an independent float32 model of that code (FO3-SUN measure/m02_fo3_model.py), not
///     from the production helpers. Climate 5 / 9 / 16 / 20 h (Fallout3.esm's WastelandClimate), GMSTs 800 / -100 /
///     -100 (Fallout3.esm), fSunAlphaTransTime 2 and fDaytimeColorExtension 0.5 (the executable's Settings; no master
///     authors them). Every NAM0 type carries the same four bands: sunrise (200, 100, 0), day (255, 255, 255), sunset
///     (180, 60, 20), night (20, 30, 60).
/// </summary>
public sealed class Fallout3SunLightTests
{
    private const float DirectionTolerance = 1e-5f;
    private const float ColorTolerance = 2e-6f;
    private static readonly AtmosphereState.ClimateTiming Climate = new(5f, 9f, 16f, 20f);

    private static readonly WeatherRgba Sunrise = new(200, 100, 0, 255);
    private static readonly WeatherRgba Day = new(255, 255, 255, 255);
    private static readonly WeatherRgba Sunset = new(180, 60, 20, 255);
    private static readonly WeatherRgba Night = new(20, 30, 60, 255);

    /// <summary>
    ///     The light is L = normalize(x, -fSunYExtreme, -fSunZExtreme) at every hour, the night legs included (their x
    ///     is read at 0x6C99E0..0x6C9A42; that the light stays in a draw's slot 0 at night is Inferred, O-7), and the
    ///     disc keeps the triangle position (x, fSunYExtreme, |X| - |x|). Near miss: BMT's former Fallout 3 light, the
    ///     resolved disc direction inside the authored day span and (0, 0, -1) outside it, more than 0.25 from the
    ///     resolved light in its largest component at every row (the model puts it 0.288 to 1.385 away).
    /// </summary>
    [Theory]
    [InlineData(9f, 0.950108f, 0.220561f, 0.220561f, 0.747731f, -0.173580f, 0.640912f, false)]
    [InlineData(12f, 0.399004f, 0.648381f, 0.648381f, 0.082299f, -0.133737f, 0.987594f, false)]
    [InlineData(12.5f, 0f, 0.707107f, 0.707107f, 0f, -0.124035f, 0.992278f, false)]
    [InlineData(13f, -0.399004f, 0.648381f, 0.648381f, -0.082300f, -0.133737f, 0.987594f, false)]
    [InlineData(18f, -0.978866f, 0.144605f, 0.144605f, -0.973640f, -0.143833f, 0.177025f, false)]
    [InlineData(20.25f, -0.974817f, 0.157691f, 0.157691f, -0.948017f, -0.153356f, 0.278829f, true)]
    [InlineData(2f, 0.839140f, 0.384606f, 0.384606f, 0.346663f, -0.158887f, 0.924435f, true)]
    public void Resolve_LightsFromTheSunUpdateVector(float hour, float lightX, float lightY, float lightZ,
        float discX, float discY, float discZ, bool outsideAuthoredDay)
    {
        var resolved = Resolve(hour, BethesdaGame.Fallout3);
        var light = new Vector3(lightX, lightY, lightZ);
        var disc = new Vector3(discX, discY, discZ);

        VectorAssert.Equal(light, resolved.SunWorldDirection, DirectionTolerance);
        VectorAssert.Equal(disc, resolved.SunBillboardDirection, DirectionTolerance);
        var formerLight = outsideAuthoredDay ? -Vector3.UnitZ : resolved.SunBillboardDirection;
        var miss = Vector3.Abs(resolved.SunWorldDirection - formerLight);
        Assert.True(MathF.Max(miss.X, MathF.Max(miss.Y, miss.Z)) > 0.25f,
            $"hour {hour}: the light {resolved.SunWorldDirection} is the former light {formerLight}");
    }

    /// <summary>
    ///     Sun::Update copies the NAM0 Sunlight band into the light unscaled (0x6C9B03..0x6C9B60): at 18:30 the color
    ///     is the band alone, 0.888889 x sunset + 0.111111 x night over the widened window (20.5 h end, 18.25 h
    ///     midpoint), while the disc alpha (0x6C97CC..0x6C9825) is 0.25; at 02:00 the night band lights the scene.
    ///     Near miss: BMT's former Fallout 3 color, the band over the authored windows times the disc alpha,
    ///     (0.137255, 0.051471, 0.029412) at 18:30 and black at 02:00.
    /// </summary>
    [Theory]
    [InlineData(18.5f, 0.636166f, 0.222222f, 0.095861f, 0.25f, 0.137255f, 0.051471f, 0.029412f)]
    [InlineData(2f, 0.078431f, 0.117647f, 0.235294f, 0f, 0f, 0f, 0f)]
    public void Resolve_SunColorIsTheUnscaledSunlightBand(float hour, float red, float green, float blue,
        float discAlpha, float formerRed, float formerGreen, float formerBlue)
    {
        var resolved = Resolve(hour, BethesdaGame.Fallout3);
        var former = new Vector3(formerRed, formerGreen, formerBlue);

        VectorAssert.Equal(new Vector3(red, green, blue), resolved.SunColor, ColorTolerance);
        Assert.Equal(discAlpha, resolved.SunIntensity, 5);
        Assert.True(Vector3.Distance(resolved.SunColor, former) > 2f / 255f,
            $"hour {hour}: the sun color {resolved.SunColor} is the former faded color");
    }

    /// <summary>
    ///     The NAM0 colors sample over [max(0, srB - 0.5), min(23.99, ssE + 0.5)] (0x6C3170..0x6C3183,
    ///     0x6C31E0..0x6C31F8), here 4.5 to 20.5 h. Near miss, pinned too: the authored windows 5 to 20 h, which BMT
    ///     gave Fallout 3 before FO3-SUN and still gives the Legacy profile (Unknown).
    /// </summary>
    [Theory]
    [InlineData(4.75f, 0.156863f, 0.148148f, 0.209150f, 0.078431f, 0.117647f, 0.235294f)]
    [InlineData(6f, 0.549020f, 0.300654f, 0.078431f, 0.431373f, 0.254902f, 0.117647f)]
    [InlineData(18.5f, 0.636166f, 0.222222f, 0.095861f, 0.549020f, 0.205882f, 0.117647f)]
    [InlineData(20.25f, 0.148148f, 0.130719f, 0.217865f, 0.078431f, 0.117647f, 0.235294f)]
    public void Resolve_ColorWindowsWidenByHalfAnHour(float hour, float red, float green, float blue,
        float authoredRed, float authoredGreen, float authoredBlue)
    {
        var fallout3 = Resolve(hour, BethesdaGame.Fallout3);
        var authored = Resolve(hour, BethesdaGame.Unknown);

        VectorAssert.Equal(new Vector3(red, green, blue), fallout3.AmbientColor, ColorTolerance);
        VectorAssert.Equal(new Vector3(authoredRed, authoredGreen, authoredBlue), authored.AmbientColor,
            ColorTolerance);
        Assert.True(Vector3.Distance(fallout3.AmbientColor, authored.AmbientColor) > 2f / 255f,
            $"hour {hour}: the extension does not move the color");
    }

    /// <summary>
    ///     On a four-band weather Fallout 3 and New Vegas resolve the same light, disc, sun color and ambient at every
    ///     half hour: the same code in both executables, and no high-noon band for New Vegas to pivot on.
    /// </summary>
    [Fact]
    public void Resolve_EqualsNewVegasOnAFourBandWeather()
    {
        for (var hour = 0f; hour < 24f; hour += 0.5f)
        {
            var fallout3 = Resolve(hour, BethesdaGame.Fallout3);
            var newVegas = Resolve(hour, BethesdaGame.FalloutNewVegas);

            Assert.Equal(newVegas.SunWorldDirection, fallout3.SunWorldDirection);
            Assert.Equal(newVegas.SunBillboardDirection, fallout3.SunBillboardDirection);
            Assert.Equal(newVegas.SunColor, fallout3.SunColor);
            Assert.Equal(newVegas.AmbientColor, fallout3.AmbientColor);
        }
    }

    private static AtmosphereState.Resolved Resolve(float hour, BethesdaGame game)
    {
        return AtmosphereState.Resolve(hour, Weather(), Climate, game: game,
            sunXExtreme: 800f, sunYExtreme: -100f, sunAlphaTransitionHours: 2f, sunZExtreme: -100f);
    }

    private static WeatherRecord Weather()
    {
        var color = new WeatherColor(Sunrise, Day, Sunset, Night);
        return new WeatherRecord { Colors = Enumerable.Repeat(color, 10).ToArray() };
    }
}
