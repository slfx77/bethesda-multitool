using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Core.Worlds.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     The chasm surfaces as the 3D pane and <c>classic level export</c> resolve them through
///     <see cref="ArenaLevelLibrary" />, whose samplers only repeat: the kept rows of WATERANI.RCI (rows 36 to 72 of frame
///     0) tiled two by two with their mirror images, so plain repeat over the 640 x 74 texture equals the scene readers'
///     mirrored repeat over the 320 x 37 rows; the dry fill one texel of PAL.COL entry 0x70; the water lines read from the
///     wall textures' stored bytes, as the scene readers read them. The fixture palette maps index i to (i, 255 - i, i / 2).
/// </summary>
public sealed class ArenaLevelLibraryChasmTests
{
    /// <summary>
    ///     Texel (x, y) of the tiled water is row 36 + y' of frame 0 at column x', where x' = x below 320 and 639 - x above
    ///     (mirrored), likewise y' for 37; the rows alone are the 320 x 37 crop the 2D map averages. A tile that merely
    ///     repeated the crop would put column 0 at x 320, not column 319.
    /// </summary>
    [Fact]
    public void ResolveChasmSurface_TilesTheKeptRowsWithTheirMirrorImages()
    {
        using var install = Install();
        using var library = ArenaLevelLibrary.Open(install.Root);
        var rci = Rci();

        var tiled = Assert.IsType<DecodedTexture>(
            library.ResolveChasmSurface(ArenaChasmSurfaces.WaterRecord));
        Assert.Equal(640, tiled.Width);
        Assert.Equal(74, tiled.Height);
        foreach (var (x, y) in new[] { (0, 0), (319, 0), (320, 0), (639, 0), (5, 36), (5, 37), (5, 73), (400, 50) })
        {
            var sourceX = x < 320 ? x : 639 - x;
            var sourceY = y < 37 ? y : 73 - y;
            var index = rci[(36 + sourceY) * 320 + sourceX];
            Assert.Equal(new[] { index, (byte)(255 - index), (byte)(index / 2), (byte)255 },
                tiled.Pixels.AsSpan((y * 640 + x) * 4, 4).ToArray());
        }

        var rows = Assert.IsType<DecodedTexture>(
            library.ResolveChasmSurfaceRows(ArenaChasmSurfaces.WaterFileName));
        Assert.Equal((320, 37), (rows.Width, rows.Height));
        Assert.Equal(rci[36 * 320 + 7], rows.Pixels[7 * 4]);

        var dry = Assert.IsType<DecodedTexture>(
            library.ResolveChasmSurface(ArenaChasmSurfaces.DryBottomRecord));
        Assert.Equal(new byte[] { 0x70, 0x8F, 0x38, 255 }, dry.Pixels);
        Assert.Null(library.ResolveChasmSurface(ArenaChasmSurfaces.LavaRecord));
        Assert.Null(library.ResolveChasmSurface(3));
    }

    /// <summary>
    ///     The water lines come from the .INF's *WETCHASM and *LAVACHASM textures as stored: WET.IMG's first index 0 in row
    ///     19 gives 27.6875; the lava texture is not installed, so lava keeps the full 98.
    /// </summary>
    [Fact]
    public void WaterLinesFor_ReadsTheWallTexturesAsStored()
    {
        using var install = Install();
        using var library = ArenaLevelLibrary.Open(install.Root);
        var textures = ArenaInfVoxelTextures.FromInf(ArenaInfFile.ParseText(
            "@WALLS\r\nWALL.IMG\r\n*WETCHASM\r\nWET.IMG\r\n*LAVACHASM\r\nLAVA.IMG\r\n", "CHASM.INF"));

        Assert.Equal(new ArenaChasmWaterLines(27.6875f, 98f), library.WaterLinesFor(textures));
    }

    private static ArenaWorldTestData.Install Install()
    {
        var install = new ArenaWorldTestData.Install();
        install.Write("PAL.COL", ArenaSceneTestData.PalCol());
        install.Write("WET.IMG", ArenaChasmSurfacesTests.Band(19));
        install.Write(ArenaChasmSurfaces.WaterFileName, Rci());
        return install;
    }

    /// <summary>Five 320 x 100 frames; byte i is 1 + i mod 251.</summary>
    private static byte[] Rci()
    {
        var bytes = new byte[5 * 320 * 100];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(1 + i % 251);
        }

        return bytes;
    }
}
