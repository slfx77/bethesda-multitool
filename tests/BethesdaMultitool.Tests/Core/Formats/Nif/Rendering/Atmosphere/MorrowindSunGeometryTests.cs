using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

public sealed class MorrowindSunGeometryTests
{
    private static readonly AtmosphereState.ClimateTiming Stock = new(6f, 8f, 18f, 20f);

    [Theory]
    [InlineData(6f, 400f, 0f)]
    [InlineData(9.5f, 200f, 200f)]
    [InlineData(13f, 0f, 400f)]
    [InlineData(16.5f, -200f, 200f)]
    [InlineData(20f, -400f, 0f)]
    [InlineData(22.5f, -200f, 200f)]
    [InlineData(1f, 0f, 400f)]
    [InlineData(0f, -80f, 320f)]
    public void StockClockMovesBothNodesAndTheDirectionalLight(float hour, float x, float billboardZ)
    {
        // Morrowind.exe 0x43FF80: the rays use fixed +75/-100; the disc receives -75 and its arch.
        var profile = SkySunProfile.ForGame(BethesdaGame.Morrowind);
        Close(new Vector3(x, -75f, billboardZ), profile.ResolveTrianglePosition(hour, Stock), 0.0001f);
        var state = AtmosphereState.Resolve(hour, game: BethesdaGame.Morrowind);
        Close(Vector3.Normalize(new Vector3(x, -75f, billboardZ)), state.SunBillboardDirection);
        Close(Vector3.Normalize(new Vector3(x, -75f, 100f)), state.SunWorldDirection);
    }

    [Theory]
    [InlineData(6f, 406.970515f, 172.002633f, 491.436093f)]
    [InlineData(9.5f, 292.617498f, 239.220144f, 683.486126f)]
    [InlineData(13f, 406.970515f, 172.002633f, 491.436093f)]
    public void FixedSeventyAndTwoHundredUnitQuadsScaleWithTheirActualDistance(float hour,
        float distance, float disc, float glare)
    {
        // The TES3 executable never loads later titles' GMST/INI overrides for these quantities.
        var profile = SkySunProfile.ForGame(BethesdaGame.Morrowind);
        Assert.True(profile.HasRecoveredTriangleProjection);
        var projection = profile.ResolveBillboardProjection(1000f, hour, Stock,
            sunXExtreme: 900f, sunYExtreme: 42f, discHalfExtent: 1f, glareHalfExtent: 1f,
            alphaTransitionHours: 12f);
        Assert.InRange(MathF.Abs(projection.RawPathLength - distance), 0f, 0.0001f);
        Assert.InRange(MathF.Abs(projection.HalfSizes.Disc - disc), 0f, 0.0001f);
        Assert.InRange(MathF.Abs(projection.HalfSizes.Glare - glare), 0f, 0.0001f);
        var state = AtmosphereState.Resolve(hour, climate: Stock, game: BethesdaGame.Morrowind,
            sunXExtreme: 900f, sunYExtreme: 42f, sunAlphaTransitionHours: 12f, sunZExtreme: 47f);
        Close(projection.Direction, state.SunBillboardDirection);
    }

    [Fact]
    public void IniSunHoursRetainFractionsAndUseSunsetDurationOnlyOnTheDayLeg()
    {
        const string ini = """
            [Weather]
            Sunrise Time=12.125
            Sunrise Duration=0.3125
            Sunset Time=18.75
            Sunset Duration=1.375
            [Weather Clear]
            Glare View=1
            """;
        // End is 20.125. The path's midpoint is exactly 16.125, even for a sunrise after noon.
        var (weathers, climate) = MorrowindWeatherIni.SynthesizeFromIniText(ini);
        var clock = AtmosphereState.ClimateTiming.FromClimateData(climate.Timing);
        var profile = SkySunProfile.ForGame(BethesdaGame.Morrowind);
        Close(new Vector3(400f, -75f, 0f), profile.ResolveTrianglePosition(12.125f, clock));
        Close(new Vector3(-400f, -75f, 0f), profile.ResolveTrianglePosition(20.125f, clock));
        var state = AtmosphereState.Resolve(16.125f, Assert.Single(weathers), clock, game: BethesdaGame.Morrowind);
        Close(new Vector3(0f, -0.6f, 0.8f), state.SunWorldDirection);
        Close(new Vector3(0f, -0.18428854f, 0.98287219f), state.SunBillboardDirection);
        Assert.Equal(0.5f, profile.ResolveVisibility(12.28125f, clock));
    }

    private static void Close(Vector3 expected, Vector3 actual, float tolerance = 0.000001f) =>
        Assert.InRange(Vector3.Distance(expected, actual), 0f, tolerance);
}
