using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.CLI.Rendering.Map;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>classic map export</c>'s Arena renderer (<see cref="ArenaMapRenderer" />, design section 10) over synthetic
///     installs on disk: the textured top view <c>&lt;stem&gt;_top.png</c> with coded texels, the report's note on the
///     box-averaged water, the thin-wall strokes and <c>--thin-walls off</c>, a stroke across a 512-row strip boundary,
///     <c>--colors diagnostic</c> and a map without an install (the hue planes, unchanged), and the scale rules. The
///     parsed command itself (its options and fallbacks) is <see cref="ClassicMapExportCommandTests" />.
/// </summary>
public sealed class ArenaMapRendererTests : IDisposable
{
    /// <summary>An .INF of two floors: COLS.IMG (slot 0, <see cref="ArenaSceneTestData.ColumnCoded" />) and ROWS.IMG.</summary>
    private const string CodedInf = "@FLOORS\r\nCOLS.IMG\r\nROWS.IMG\r\n\r\n@WALLS\r\nWALL.IMG\r\n";

    private readonly string _output = Directory.CreateTempSubdirectory("bmt-arena-map-export-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_output, true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is harmless; the test result stands.
        }
    }

    /// <summary>
    ///     A 2 x 1 interior whose east voxel (column 0) floors COLS.IMG and west voxel ROWS.IMG writes CODED_top.png at
    ///     64 pixels a voxel, 128 x 64: the east block's pixel (px, py) shows column py (red py + 1) and the west block's row
    ///     63 - px (red 64 - px), the floor rule (col, row) = (py, 63 - px) read back through the PNG.
    /// </summary>
    [Fact]
    public void TopView_WritesTheTexturedLevel()
    {
        using var install = Install(CodedInf);
        install.Write("COLS.IMG", ArenaSceneTestData.ColumnCoded());
        install.Write("ROWS.IMG", ArenaSceneTestData.RowCoded());
        var map = new ArenaSceneTestData.Map(2, 1);
        map.AddLevel().SetFloorVoxel(0, 0, 0x0000).SetFloorVoxel(1, 0, 0x0100);

        var layer = Assert.Single(ArenaMapRenderer.RenderMifTopView(map.Build(), "CODED.MIF", install.Root, _output, 64,
            true, TestContext.Current.CancellationToken));
        var image = PngImageDecoder.Decode(File.ReadAllBytes(layer.Path));

        Assert.Equal(Path.Combine(_output, "CODED_top.png"), layer.Path);
        Assert.Equal((128, 64), (layer.Width, layer.Height));
        Assert.Equal((128, 64), (image.Width, image.Height));
        for (var py = 0; py < 64; py++)
        {
            for (var px = 0; px < 64; px++)
            {
                Assert.Equal(py + 1, Red(image.Pixels, 128, 64 + px, py));
                Assert.Equal(64 - px, Red(image.Pixels, 128, px, py));
            }
        }

        Assert.NotNull(layer.Report);
        Assert.StartsWith("64 px a voxel; 0 background", layer.Report, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The world-space water and lava are texel-exact only at 128 pixels a voxel (one texel a native unit), so the report
    ///     line says how many of their texels each pixel box-averages below it: a 2 x 1 interior with a 0x0D chasm under air
    ///     reports 2 x 2 at the automatic 64, 4 x 4 at 32 and nothing at 128, and the water of a passage (the chasm under a
    ///     non-fog interior wall) reports it too (near miss: a clause counting open water only). Near miss: a dry pit under
    ///     such a wall (a dry passage, one PAL.COL color at every scale) reports nothing, where a clause keyed on every
    ///     passage would report it.
    /// </summary>
    [Fact]
    public void Report_SaysWhenWaterIsBoxAveraged()
    {
        using var install = Install(ArenaSceneTestData.InfText);
        install.Write("FLOOR.IMG", ArenaSceneTestData.Solid(5));
        install.Write("WALL.IMG", ArenaSceneTestData.Wall(70));
        install.Write(ArenaChasmSurfaces.WaterFileName, ArenaTopViewTestData.Rci());
        var water = new ArenaSceneTestData.Map(2, 1);
        water.AddLevel().SetFloorVoxel(0, 0, 0x0D00);
        var waterBytes = water.Build();
        var wet = new ArenaSceneTestData.Map(2, 1);
        wet.AddLevel().SetFloorVoxel(0, 0, 0x0D00).SetMap1Voxel(0, 0, 0x0202);
        var dry = new ArenaSceneTestData.Map(2, 1);
        dry.AddLevel().SetFloorVoxel(0, 0, 0x0C00).SetMap1Voxel(0, 0, 0x0202);
        var token = TestContext.Current.CancellationToken;

        var automatic = Assert.Single(ArenaMapRenderer.RenderMifTopView(waterBytes, "WATER.MIF", install.Root,
            Path.Combine(_output, "automatic"), null, false, token));
        var quarter = Assert.Single(ArenaMapRenderer.RenderMifTopView(waterBytes, "WATER.MIF", install.Root,
            Path.Combine(_output, "32"), 32, false, token));
        var finest = Assert.Single(ArenaMapRenderer.RenderMifTopView(waterBytes, "WATER.MIF", install.Root,
            Path.Combine(_output, "128"), 128, false, token));
        var wetPassage = Assert.Single(ArenaMapRenderer.RenderMifTopView(wet.Build(), "WET.MIF", install.Root,
            Path.Combine(_output, "wet"), 64, false, token));
        var dryPassage = Assert.Single(ArenaMapRenderer.RenderMifTopView(dry.Build(), "DRY.MIF", install.Root,
            Path.Combine(_output, "dry"), 64, false, token));

        Assert.StartsWith("64 px a voxel (automatic); water/lava 2 x 2 texels a pixel, box-averaged (--scale 128 for " +
                          "texel-exact); 0 background, 0 passage voxel(s)", automatic.Report, StringComparison.Ordinal);
        Assert.StartsWith("32 px a voxel; water/lava 4 x 4 texels a pixel, box-averaged (--scale 128 for texel-exact); " +
                          "0 background", quarter.Report, StringComparison.Ordinal);
        Assert.StartsWith("128 px a voxel; 0 background, 0 passage voxel(s)", finest.Report, StringComparison.Ordinal);
        Assert.StartsWith("64 px a voxel; water/lava 2 x 2 texels a pixel, box-averaged (--scale 128 for texel-exact); " +
                          "0 background, 1 passage voxel(s)", wetPassage.Report, StringComparison.Ordinal);
        Assert.StartsWith("64 px a voxel; 0 background, 1 passage voxel(s)", dryPassage.Report, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A door's west face, at pixel x 64 of a 3 x 1 interior at 64 pixels a voxel, is stroked amber (1, 0.75, 0.3) two
    ///     pixels wide over columns 63 and 64; with <c>--thin-walls off</c> the floor's texel shows there.
    /// </summary>
    [Fact]
    public void TopView_StrokesADoor_UnlessThinWallsAreOff()
    {
        using var install = Install(ArenaSceneTestData.InfText);
        install.Write("FLOOR.IMG", ArenaSceneTestData.Solid(5));
        install.Write("WALL.IMG", ArenaSceneTestData.Wall(70));
        var map = new ArenaSceneTestData.Map(3, 1);
        map.AddLevel().SetFloorVoxel(0, 0, 0).SetMap1Voxel(1, 0, 0xB002);
        var bytes = map.Build();
        var token = TestContext.Current.CancellationToken;

        var on = Assert.Single(ArenaMapRenderer.RenderMifTopView(bytes, "DOOR.MIF", install.Root,
            Path.Combine(_output, "on"), 64, true, token));
        var off = Assert.Single(ArenaMapRenderer.RenderMifTopView(bytes, "DOOR.MIF", install.Root,
            Path.Combine(_output, "off"), 64, false, token));
        var stroked = PngImageDecoder.Decode(File.ReadAllBytes(on.Path)).Pixels;
        var plain = PngImageDecoder.Decode(File.ReadAllBytes(off.Path)).Pixels;

        for (var x = 63; x <= 64; x++)
        {
            Assert.Equal(((byte)255, (byte)191, (byte)77, (byte)255), Pixel(stroked, 192, x, 32));
            Assert.Equal(((byte)5, (byte)250, (byte)2, (byte)255), Pixel(plain, 192, x, 32));
        }

        Assert.Equal(Pixel(plain, 192, 96, 32), Pixel(stroked, 192, 96, 32));
        Assert.Contains("thin walls off", off.Report, StringComparison.Ordinal);
    }

    /// <summary>
    ///     DR9: a run of ten see-through walls down column 1 of a 3 x 10 interior, at 64 pixels a voxel, puts the face between
    ///     rows 7 and 8 on pixel row 512, the first strip boundary; the PNG decodes to exactly the pixels of the same level
    ///     rendered and stroked in one strip. Near miss: stroking each segment only in the strip that holds its start drops
    ///     the boundary face's row 511 and differs.
    /// </summary>
    [Fact]
    public async Task Strokes_CrossTheStripBoundary_AsInOneStrip()
    {
        using var install = Install(ArenaSceneTestData.InfText);
        install.Write("FLOOR.IMG", ArenaSceneTestData.Solid(5));
        install.Write("WALL.IMG", ArenaSceneTestData.Wall(70));
        var map = new ArenaSceneTestData.Map(3, 10);
        var built = map.AddLevel().SetFloorVoxel(0, 0, 0);
        for (var row = 0; row < 10; row++)
        {
            built.SetMap1Voxel(1, row, 0x9002);
        }

        var bytes = map.Build();
        var token = TestContext.Current.CancellationToken;
        var layer = Assert.Single(ArenaMapRenderer.RenderMifTopView(bytes, "STRIP.MIF", install.Root, _output, 64, true,
            token));
        var decoded = PngImageDecoder.Decode(await File.ReadAllBytesAsync(layer.Path, token)).Pixels;
        var (set, walls) = await TopViewAsync(install.Root, "STRIP.MIF", bytes);
        var level = ArenaTopView.LevelOf(64);
        var plain = TopDownRasterizer.Render(set, level, 0, 0, 192, 640, token);
        TopDownRasterizer.Unpremultiply(plain);

        var oneStrip = plain.AsSpan().ToArray();
        ArenaMapRenderer.StrokeWalls(oneStrip, 192, 0, 640, walls, 64);
        var clipped = plain.AsSpan().ToArray();
        for (var first = 0; first < 640; first += ArenaMapRenderer.StripRows)
        {
            var rows = Math.Min(ArenaMapRenderer.StripRows, 640 - first);
            var startsHere = walls.Segments.Where(segment => segment.Start.Y / 2 >= first && segment.Start.Y / 2 < first + rows)
                .Select(static segment => new TopDownStrokeSegment(segment.Start.X / 2, segment.Start.Y / 2,
                    segment.End.X / 2, segment.End.Y / 2)).ToList();
            TopDownStrokeRasterizer.Composite(clipped.AsSpan(first * 192 * 4, rows * 192 * 4), 192, first, rows, startsHere,
                2, (115, 204, 255, 255));
        }

        Assert.Equal((192, 640), (layer.Width, layer.Height));
        Assert.Equal(oneStrip, decoded);
        Assert.NotEqual(clipped, decoded);
        Assert.Equal(Pixel(oneStrip, 192, 96, 511), Pixel(decoded, 192, 96, 511));
        Assert.Equal(((byte)115, (byte)204, (byte)255, (byte)255), Pixel(decoded, 192, 96, 511));
        Assert.NotEqual(Pixel(decoded, 192, 96, 511), Pixel(clipped, 192, 96, 511));
    }

    /// <summary>
    ///     <c>--colors diagnostic</c> asks for no top view and writes the FLOR and MAP1 planes in their stable hues, the wall
    ///     at column 0 row 0 at the right end of the top row (START.MIF of the world fixture, 4 x 3); with the install found
    ///     and the textures asked for, the top view's data root is the install.
    /// </summary>
    [Fact]
    public void Diagnostic_WritesTheHuePlanes()
    {
        using var install = ArenaWorldTestData.CreateInstall();
        var path = Path.Combine(install.Root, "START.MIF");
        var map = ArenaMifFile.Parse(File.ReadAllBytes(path), "START.MIF");

        var layers = ArenaMapRenderer.RenderMif(map, _output, 1);

        Assert.Null(ClassicCommand.ArenaTopViewRoot(path, new ArenaMapExportStyle(true, true)));
        Assert.Equal(Path.GetFullPath(install.Root), ClassicCommand.ArenaTopViewRoot(path, new ArenaMapExportStyle(false, true)));
        var map1 = Assert.Single(layers, static layer => layer.Layer == "MAP1");
        Assert.Null(map1.Report);
        Assert.Equal(VoxelLayerRasterizer.ColorFor(0x0202), Rgb(map1.Path, 3, 0));
        Assert.Equal(((byte)0, (byte)0, (byte)0), Rgb(map1.Path, 0, 0));
    }

    /// <summary>A map with no install at or above it (no GLOBAL.BSA, no PAL.COL) has no top view: the hue planes are written instead.</summary>
    [Fact]
    public void WithoutAnInstall_ThereIsNoTopView()
    {
        var path = Path.Combine(_output, "LONE.MIF");
        File.WriteAllBytes(path, ArenaWorldTestData.StartMif());

        Assert.Null(ClassicCommand.ArenaTopViewRoot(path, new ArenaMapExportStyle(false, true)));
    }

    /// <summary>
    ///     The scale: automatically 64 up to 64 voxels and 32 from 65 to 128 (near miss: v1's 64 at 128 x 128 would be
    ///     8,192 pixels, past the 4,096 limit), a given power of two from 1 to 128 kept, 3, 256, 0 and -4 refused.
    /// </summary>
    [Fact]
    public void Scale_IsAutomatic_OrAGivenPowerOfTwo()
    {
        Assert.Equal(64, ArenaMapRenderer.TopViewScale(null, 64, 64));
        Assert.Equal(64, ArenaMapRenderer.TopViewScale(null, 1, 50));
        Assert.Equal(32, ArenaMapRenderer.TopViewScale(null, 65, 1));
        Assert.Equal(32, ArenaMapRenderer.TopViewScale(null, 128, 128));
        var v1Side = TopDownLevelLadder.LargestCellPixels(128, 64, int.MaxValue) * 128;
        Assert.Equal(8192, v1Side);
        Assert.True(v1Side > TopDownLevelLadder.CliMaximumSidePixels);
        Assert.Equal(1, ArenaMapRenderer.TopViewScale(1, 128, 128));
        Assert.Equal(128, ArenaMapRenderer.TopViewScale(128, 2, 2));
        int[] refused = [3, 256, 0, -4];
        foreach (var scale in refused)
        {
            Assert.Throws<InvalidOperationException>(() => ArenaMapRenderer.TopViewScale(scale, 4, 4));
        }
    }

    /// <summary><c>--scale 64</c> on a 128 x 128 level writes one 8,192 x 8,192 PNG.</summary>
    [Fact]
    public void Scale64_OnA128VoxelLevel_WritesOne8192PixelPng()
    {
        using var install = Install(ArenaSceneTestData.InfText);
        install.Write("FLOOR.IMG", ArenaSceneTestData.Solid(5));
        install.Write("WALL.IMG", ArenaSceneTestData.Wall(70));
        var map = new ArenaSceneTestData.Map(128, 128);
        map.AddLevel().SetFloorVoxel(0, 0, 0);

        var layer = Assert.Single(ArenaMapRenderer.RenderMifTopView(map.Build(), "BIG.MIF", install.Root, _output, 64,
            true, TestContext.Current.CancellationToken));
        var info = Assert.NotNull(PngImageDecoder.ReadInfo(File.ReadAllBytes(layer.Path)));

        Assert.Equal((8192, 8192), (layer.Width, layer.Height));
        Assert.Equal((8192, 8192), (info.Width, info.Height));
        Assert.Single(Directory.GetFiles(_output, "*.png"));
    }

    /// <summary>An install directory holding PAL.COL and a plain TEST.INF of the given text.</summary>
    private static ArenaWorldTestData.Install Install(string infText)
    {
        var install = new ArenaWorldTestData.Install();
        install.Write(ArenaLevelLibrary.PaletteName, ArenaSceneTestData.PalCol());
        install.Write(ArenaSceneTestData.InfName, ArenaSceneTestData.Inf(infText));
        return install;
    }

    /// <summary>The top view and thin walls of level 0 of a map, read as the export reads it.</summary>
    private static async Task<(TopDownSurfaceSet Set, ArenaThinWallSet Walls)> TopViewAsync(string root, string name,
        byte[] bytes)
    {
        var token = TestContext.Current.CancellationToken;
        await using var companions = ClassicModelCompanions.OpenDataRoots([root]);
        var asset = new ArenaWorldAssetSource(name, bytes);
        var read = await ArenaSceneDocuments.ReadMifLevelAsync(companions, new ModelSourceItem(asset, asset.Entry), name,
            bytes, 0, token);
        var result = read.Levels[0];
        var planes = result.Level.Planes;
        var set = await ArenaTopView.BuildAsync(read.Document, ArenaWorldIds.MifLevel(name, 0), planes.Width,
            planes.Depth, token);
        return (set, ArenaThinWalls.Build(planes, result.Level.Kind, result.Inf.Textures.Ceiling.FogInterior));
    }

    private static int Red(byte[] pixels, int width, int x, int y)
    {
        return pixels[(y * width + x) * 4];
    }

    private static (byte R, byte G, byte B, byte A) Pixel(byte[] pixels, int width, int x, int y)
    {
        var offset = (y * width + x) * 4;
        return (pixels[offset], pixels[offset + 1], pixels[offset + 2], pixels[offset + 3]);
    }

    private static (byte R, byte G, byte B) Rgb(string png, int x, int y)
    {
        var image = PngImageDecoder.Decode(File.ReadAllBytes(png));
        var offset = (y * image.Width + x) * 4;
        return (image.Pixels[offset], image.Pixels[offset + 1], image.Pixels[offset + 2]);
    }
}
