using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

public sealed class MorrowindSkyAtmosphereTests
{
    [Fact]
    public void TwoOpaqueVertexRowsPutSkyOnTheCapAndFogOnTheRim()
    {
        var colors = MorrowindSkyAtmosphere.BlendWeights();
        Assert.Equal(128, colors.Length);
        for (var pair = 0; pair < 16; pair++)
        {
            Assert.Equal(new byte[] { 0, 0, 255, 255, 255, 0, 0, 255 }, colors[(pair * 8)..(pair * 8 + 8)]);
        }
    }

    [Fact]
    public void MiddayHorizonUsesFogAtFullStrength()
    {
        var weather = Assert.Single(MorrowindWeatherIni.SynthesizeFromIniText(
            "[Weather Clear]\nSky Day Color=95,135,203\nFog Day Color=206,227,255").Weathers);
        var state = AtmosphereState.Resolve(12f, weather, game: BethesdaGame.Morrowind);
        Assert.Equal(95f / 255f, state.SkyTopColor.X, 6);
        Assert.Equal(206f / 255f, state.SkyHorizonColor.X, 6);
    }

    [Fact]
    public void VertexAndBackgroundHaveDifferentNativePacking()
    {
        var rgb = new Vector3(8.75f, 50.4f, 99.8f) / 255f;
        Assert.Equal(new Vector3(9f, 50f, 100f) / 255f, MorrowindSkyAtmosphere.VertexColor(rgb));
        Assert.Equal(new Vector3(8f, 50f, 99f) / 255f, MorrowindSkyAtmosphere.ClearColor(rgb));
    }
}
