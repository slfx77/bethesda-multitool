using BethesdaMultitool.Core.Formats.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;

/// <summary>
///     Pins <see cref="MorrowindWaterIni" /> to Morrowind.exe's [Water] reads (0x51bb30, 0x41da30): integer reads with
///     GetPrivateProfileInt's leading-digit rule and the engine's defaults, 0 read as 1 for the tile count and divisor,
///     and the shipped alphas where the keys are absent (the engine's alpha defaults are not read).
/// </summary>
public sealed class MorrowindWaterIniTests
{
    private const string ShippedWater = """
                                        [Water]
                                        Map Alpha=0.4
                                        World Alpha=0.75
                                        SurfaceTextureSize=128
                                        SurfaceTileCount=10
                                        SurfaceFPS=12
                                        SurfaceTexture=water
                                        SurfaceFrameCount=32
                                        TileTextureDivisor=4.75
                                        """;

    [Fact]
    public void ShippedSection_ReadsTheDivisorAsAnInteger()
    {
        var settings = MorrowindWaterIni.ReadFromIniText(ShippedWater);
        Assert.Equal(10, settings.SurfaceTileCount);
        Assert.Equal(4, settings.TileTextureDivisor);
        Assert.Equal(12, settings.SurfaceFps);
        Assert.Equal("water", settings.SurfaceTexture);
        Assert.Equal(32, settings.SurfaceFrameCount);
        Assert.Equal(0.75f, settings.WorldAlpha);
        Assert.Equal(0.4f, settings.MapAlpha);
    }

    [Fact]
    public void AbsentKeys_TakeTheEngineDefaults()
    {
        foreach (var text in new[] { "", "[Water]\n", "[General]\nSurfaceTileCount=3\n" })
        {
            var settings = MorrowindWaterIni.ReadFromIniText(text);
            Assert.Equal(8, settings.SurfaceTileCount);
            Assert.Equal(2, settings.TileTextureDivisor);
            Assert.Equal(15, settings.SurfaceFps);
            Assert.Null(settings.SurfaceTexture);
            Assert.Null(settings.SurfaceFrameCount);
            Assert.Equal(MorrowindWaterIni.ShippedWorldAlpha, settings.WorldAlpha);
            Assert.Equal(MorrowindWaterIni.ShippedMapAlpha, settings.MapAlpha);
        }
    }

    [Fact]
    public void ZeroTileCountAndDivisor_AreStoredAsOne()
    {
        var settings = MorrowindWaterIni.ReadFromIniText("[Water]\nSurfaceTileCount=0\nTileTextureDivisor=0.5\n");
        Assert.Equal(1, settings.SurfaceTileCount);
        Assert.Equal(1, settings.TileTextureDivisor);
    }

    [Theory]
    [InlineData("4.75", 4)]
    [InlineData(" 12", 12)]
    [InlineData("7 tiles", 7)]
    [InlineData("-3", -3)]
    [InlineData("abc", 0)]
    [InlineData("", 9)]
    [InlineData(null, 9)]
    public void ProfileInt_ReadsTheLeadingInteger(string? value, int expected)
    {
        Assert.Equal(expected, MorrowindWaterIni.ReadProfileInt(value, 9));
    }

    [Fact]
    public void KeysMatchWithoutRegardToCase()
    {
        var settings = MorrowindWaterIni.ReadFromIniText("[water]\nsurfacetilecount=6\nWORLD ALPHA=0.5\n");
        Assert.Equal(6, settings.SurfaceTileCount);
        Assert.Equal(0.5f, settings.WorldAlpha);
    }

    [Fact]
    public void MissingInstallIni_FallsBackToTheShippedSection()
    {
        Assert.Equal(MorrowindWaterIni.ReadFromIniText(ShippedWater), MorrowindWaterIni.ReadFromInstall(null));
    }
}
