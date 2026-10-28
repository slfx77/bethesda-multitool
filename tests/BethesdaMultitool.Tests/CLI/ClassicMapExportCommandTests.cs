using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.CLI.Rendering.Map;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Arena;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Core.Rendering.TopDown;
using BethesdaMultitool.Tests.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Worlds.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>classic map export</c> on an Arena map, parsed and run as the CLI runs it (<see cref="ClassicCommand.Create" />)
///     against a recording console, so what is tested is the wiring <see cref="ArenaMapRendererTests" /> cannot reach:
///     the option strings, their mapping onto <see cref="ArenaMapExportStyle" />, the routing between the top view and the
///     hue planes, and the scale fallback every format shares. The defaults paint the textured top view at the automatic
///     scale with the thin walls stroked in; <c>--thin-walls off</c> leaves the floor where the stroke was;
///     <c>--colors diagnostic</c> writes the FLOR and MAP1 hue planes at the 4 pixels a voxel every other map keeps; a map
///     with no install around it writes the same hue planes and says why; <c>--colors automap</c> writes the game's own
///     automap at its 3 pixels a voxel, and refuses without AUTOMAP.IMG. The map is DOOR.MIF, a synthetic 3 x 1 interior
///     whose middle voxel (column 1) is a door over the floor. With <c>--world-entry</c> it writes a Daggerfall world
///     entry's textured top view from the very sets its 2D map's tile sources build
///     (<see cref="DaggerfallTopViewCommandSupport" />), on the synthetic install of <see cref="DaggerfallWorldTestData" />.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class ClassicMapExportCommandTests : IDisposable
{
    /// <summary>The map's file name; its stem names every PNG.</summary>
    private const string MapFileName = "DOOR.MIF";

    /// <summary>Test City's exterior in the synthetic Daggerfall install's world catalog.</summary>
    private const string DaggerfallCity = "daggerfall/location/17/1/exterior";

    /// <summary>Test Hold's dungeon in the synthetic Daggerfall install's world catalog.</summary>
    private const string DaggerfallHold = "daggerfall/location/17/0/dungeon";

    /// <summary>The door stroke's straight color, amber (1, 0.75, 0.3) in bytes rounded half up.</summary>
    private static readonly (byte R, byte G, byte B, byte A) DoorStroke = (255, 191, 77, 255);

    /// <summary>FLOOR.IMG's one texel, 5, through the fixture palette (index i to (i, 255 - i, i / 2)).</summary>
    private static readonly (byte R, byte G, byte B, byte A) FloorTexel = (5, 250, 2, 255);

    private readonly string _work = Directory.CreateTempSubdirectory("bmt-classic-map-export-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_work, true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is harmless; the test result stands.
        }
    }

    /// <summary>
    ///     With no option but the output, the top view is written at the automatic scale (64 pixels a voxel, so 192 x 64),
    ///     the door's west face stroked amber over pixel columns 63 and 64, and the report names the automatic scale and the
    ///     one thin-wall shape (the door's four faces, one closed ring).
    /// </summary>
    [Fact]
    public async Task Defaults_PaintTheTopView_WithTheThinWallsStroked()
    {
        using var install = DoorInstall();
        var output = Path.Combine(_work, "defaults");

        var (exitCode, text) = await ExportAsync(Path.Combine(install.Root, MapFileName), output);

        Assert.Equal(0, exitCode);
        Assert.Equal(["DOOR_top.png"], PngNames(output));
        var image = PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(output, "DOOR_top.png"),
            TestContext.Current.CancellationToken));
        Assert.Equal((192, 64), (image.Width, image.Height));
        for (var x = 63; x <= 64; x++)
        {
            Assert.Equal(DoorStroke, Pixel(image.Pixels, image.Width, x, 32));
        }

        Assert.Contains("Wrote 1 image(s)", text, StringComparison.Ordinal);
        Assert.Contains("64 px a voxel (automatic); 0 background, 0 passage voxel(s), 0 stand-in cap(s)", text,
            StringComparison.Ordinal);
        Assert.Contains("; 1 thin-wall shape(s), 0 passage outline(s)", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     <c>--thin-walls off</c> writes the same file without the strokes: FLOOR.IMG's texel shows where the door's west
    ///     face was stroked, and the report says the thin walls are off. Pinned on the pixels and the report, because the
    ///     stroked export writes a file of the same name.
    /// </summary>
    [Fact]
    public async Task ThinWallsOff_LeavesTheFloorUnstroked()
    {
        using var install = DoorInstall();
        var output = Path.Combine(_work, "off");

        var (exitCode, text) = await ExportAsync(Path.Combine(install.Root, MapFileName), output, "--thin-walls", "off");

        Assert.Equal(0, exitCode);
        Assert.Equal(["DOOR_top.png"], PngNames(output));
        var image = PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(output, "DOOR_top.png"),
            TestContext.Current.CancellationToken));
        for (var x = 63; x <= 64; x++)
        {
            Assert.Equal(FloorTexel, Pixel(image.Pixels, image.Width, x, 32));
        }

        Assert.Contains("; thin walls off", text, StringComparison.Ordinal);
        Assert.DoesNotContain("thin-wall shape(s)", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     <c>--colors diagnostic</c> with no <c>--scale</c> writes no top view but the FLOR and MAP1 hue planes at the 4
    ///     pixels a voxel every other map format falls back to, 12 x 4 (near misses: the top view's automatic 64 would write
    ///     192 x 64, and a fallback of 1 would write 3 x 1). Asked for, the planes need no install, so no note is printed.
    /// </summary>
    [Fact]
    public async Task DiagnosticColors_WriteTheHuePlanes_AtFourPixelsAVoxel()
    {
        using var install = DoorInstall();
        var output = Path.Combine(_work, "diagnostic");

        var (exitCode, text) = await ExportAsync(Path.Combine(install.Root, MapFileName), output, "--colors",
            "diagnostic");

        Assert.Equal(0, exitCode);
        await AssertHuePlanesAsync(output);
        Assert.Contains("Wrote 2 image(s)", text, StringComparison.Ordinal);
        Assert.DoesNotContain("No Arena install found", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A map with no install at or above it (no GLOBAL.BSA and no PAL.COL within four directories) writes the same hue
    ///     planes as <c>--colors diagnostic</c> and prints the note that the textured top view needs the install.
    /// </summary>
    [Fact]
    public async Task WithoutAnInstall_WritesTheHuePlanes_AndSaysWhy()
    {
        var lone = Directory.CreateDirectory(Path.Combine(_work, "lone")).FullName;
        var input = Path.Combine(lone, MapFileName);
        await File.WriteAllBytesAsync(input, DoorMap(), TestContext.Current.CancellationToken);
        var output = Path.Combine(_work, "lone-output");
        Assert.Null(ArenaLevelLibrary.FindDataRoot(input));

        var (exitCode, text) = await ExportAsync(input, output);

        Assert.Equal(0, exitCode);
        await AssertHuePlanesAsync(output);
        Assert.Contains("No Arena install found around the file", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     <c>--colors automap</c> writes DOOR_automap.png at the game's 3 pixels a voxel, 9 x 3: the door (column 1, the
    ///     middle block, pixels 3 to 5) in AUTOMAP.IMG's entry 0x4A, the floors of columns 0 and 2 transparent (near misses:
    ///     the hue planes at 4 pixels a voxel, 12 x 4, and the top view's 192 x 64), and the report names the scale and
    ///     the cells of each color.
    /// </summary>
    [Fact]
    public async Task AutomapColors_WriteTheGamesAutomap_AtThreePixelsAVoxel()
    {
        using var install = DoorInstall();
        install.Write(ArenaAutomapPalette.FileName, ArenaAutomapTestData.Image());
        var output = Path.Combine(_work, "automap");

        var (exitCode, text) = await ExportAsync(Path.Combine(install.Root, MapFileName), output, "--colors", "automap");

        Assert.Equal(0, exitCode);
        Assert.Equal(["DOOR_automap.png"], PngNames(output));
        var image = PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(output, "DOOR_automap.png"),
            TestContext.Current.CancellationToken));
        Assert.Equal((9, 3), (image.Width, image.Height));
        var (red, green, blue) = ArenaAutomapTestData.Rgb(ArenaAutomapColors.DoorColor);
        for (var y = 0; y < 3; y++)
        {
            for (var x = 0; x < 9; x++)
            {
                var pixel = Pixel(image.Pixels, image.Width, x, y);
                if (x is >= 3 and <= 5)
                {
                    Assert.Equal((red, green, blue, (byte)255), pixel);
                }
                else
                {
                    Assert.Equal(0, pixel.A);
                }
            }
        }

        Assert.Contains("3 px a voxel (the game's automap cell)", text, StringComparison.Ordinal);
        Assert.Contains("0x4A 1; 2 not drawn (transparent)", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Without AUTOMAP.IMG in the install (loose or in GLOBAL.BSA) the game's colors cannot be drawn: the export fails
    ///     with the reason and writes no image.
    /// </summary>
    [Fact]
    public async Task AutomapColors_WithoutAutomapImg_FailAndSayWhy()
    {
        using var install = DoorInstall();
        var output = Path.Combine(_work, "no-automap");

        var (exitCode, text) = await ExportAsync(Path.Combine(install.Root, MapFileName), output, "--colors", "automap");

        Assert.Equal(1, exitCode);
        Assert.Contains(ArenaAutomapPalette.FileName, text, StringComparison.Ordinal);
        Assert.False(Directory.Exists(output) && Directory.EnumerateFiles(output, "*.png").Any());
    }

    /// <summary>
    ///     <c>--world-entry</c> on Test City's exterior at <c>--scale 1</c> (one pixel a ground tile, level 6 of the
    ///     ladder) writes one PNG, 34 x 34 (the grid's 32 tiles padded by one on every side), whose pixels are, byte for byte,
    ///     the top view's own render of the set the world source builds for the map's tile source, made straight. ⚠ Near
    ///     miss: the automatic scale (64 pixels a tile) writes 2,176 x 2,176.
    /// </summary>
    [Fact]
    public async Task WorldEntry_DaggerfallExterior_WritesTheTopViewPixels()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = DaggerfallWorldTestData.CreateInstall(wilderness: true);
        var output = Path.Combine(_work, "daggerfall-exterior");
        Directory.CreateDirectory(output);
        var destination = Path.Combine(output, "daggerfall_location_17_1_exterior_top.png");
        await File.WriteAllTextAsync(destination, "previous complete export", token);

        var (exitCode, text) = await ExportAsync(install.Root, output, "--world-entry", DaggerfallCity, "--scale", "1");

        Assert.Equal(0, exitCode);
        Assert.Equal(["daggerfall_location_17_1_exterior_top.png"], PngNames(output));
        var image = PngImageDecoder.Decode(await File.ReadAllBytesAsync(
            Path.Combine(output, "daggerfall_location_17_1_exterior_top.png"), token));
        Assert.Equal((34, 34), (image.Width, image.Height));
        await using var source = DaggerfallWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry(DaggerfallCity, out var entry));
        var set = Assert.Single(await source.BuildTopViewsAsync(entry, token)).CreateSet(token);
        var expected = TopDownRasterizer.Render(set, 6, 0, 0, 34, 34, token);
        TopDownRasterizer.Unpremultiply(expected);
        Assert.Equal(expected, image.Pixels);
        Assert.Contains("1 px a ground tile; level 6; 3 instance(s)", text, StringComparison.Ordinal);
        Assert.Contains("0 outside the ladder", text, StringComparison.Ordinal);
        Assert.Equal([destination], Directory.GetFiles(output));
    }

    /// <summary>
    ///     A dungeon writes "All" and every offered storey by default (Test Hold: storeys -1 and 0, the negative one named
    ///     with an <c>m</c>), and <c>--storey start</c> the start marker's storey alone; at <c>--scale 1</c> each is the
    ///     ladder's 20 x 28 cells. ⚠ Near miss: "All" alone (one file).
    /// </summary>
    [Fact]
    public async Task WorldEntry_DaggerfallDungeon_WritesAllAndEveryStorey()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = DaggerfallWorldTestData.CreateInstall();
        var every = Path.Combine(_work, "daggerfall-dungeon");
        var start = Path.Combine(_work, "daggerfall-dungeon-start");

        var (exitCode, text) = await ExportAsync(install.Root, every, "--world-entry", DaggerfallHold, "--scale", "1");
        var (startCode, _) = await ExportAsync(install.Root, start, "--world-entry", DaggerfallHold, "--scale", "1",
            "--storey", "start");

        Assert.Equal(0, exitCode);
        Assert.Equal(
        [
            "daggerfall_location_17_0_dungeon_storey0_top.png", "daggerfall_location_17_0_dungeon_storeym1_top.png",
            "daggerfall_location_17_0_dungeon_top.png"
        ], PngNames(every));
        var all = PngImageDecoder.Decode(await File.ReadAllBytesAsync(
            Path.Combine(every, "daggerfall_location_17_0_dungeon_top.png"), token));
        Assert.Equal((20, 28), (all.Width, all.Height));
        Assert.Contains("Wrote 3 image(s)", text, StringComparison.Ordinal);
        Assert.Contains("the map's default layer", text, StringComparison.Ordinal);
        Assert.Equal(0, startCode);
        Assert.Equal(["daggerfall_location_17_0_dungeon_storey0_top.png"], PngNames(start));
    }

    /// <summary>
    ///     <c>--colors automap</c> on an exterior writes FALL.EXE's town automap colors through the install's PAL.RAW at their
    ///     own size (64 pixels a block: 128 x 128 for Test City), the same raster the map's game layer holds.
    /// </summary>
    [Fact]
    public async Task WorldEntry_DaggerfallAutomap_WritesTheGameColors()
    {
        var token = TestContext.Current.CancellationToken;
        using var install = DaggerfallWorldTestData.CreateInstall(palRaw: DaggerfallWorldTestData.PalRaw());
        var output = Path.Combine(_work, "daggerfall-automap");
        Directory.CreateDirectory(output);
        var destination = Path.Combine(output, "daggerfall_location_17_1_exterior_automap.png");
        await File.WriteAllTextAsync(destination, "previous complete automap", token);

        var (exitCode, _) = await ExportAsync(install.Root, output, "--world-entry", DaggerfallCity, "--colors",
            "automap");

        Assert.Equal(0, exitCode);
        Assert.Equal(["daggerfall_location_17_1_exterior_automap.png"], PngNames(output));
        var image = PngImageDecoder.Decode(await File.ReadAllBytesAsync(
            Path.Combine(output, "daggerfall_location_17_1_exterior_automap.png"), token));
        Assert.Equal((128, 128), (image.Width, image.Height));
        Assert.Equal([destination], Directory.GetFiles(output));
    }

    /// <summary>A canceled top-view export preserves an existing destination and creates no partial new image or stage.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TopView_CanceledBeforeRendering_PreservesDestination(bool existing)
    {
        var output = Directory.CreateDirectory(Path.Combine(_work, "canceled-top-view")).FullName;
        var path = Path.Combine(output, "top.png");
        byte[] prior = [1, 2, 3, 4, 5];
        if (existing)
        {
            await File.WriteAllBytesAsync(path, prior, TestContext.Current.CancellationToken);
        }
        var set = new TopDownTestScene().Set(TopDownTestScene.Options(1, 1, 8));
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        Assert.ThrowsAny<OperationCanceledException>(() => TopDownPngExport.Write(set, 0, path, canceled.Token));

        Assert.Equal(existing, File.Exists(path));
        Assert.Equal(existing ? new[] { path } : Array.Empty<string>(), Directory.GetFiles(output));
        if (existing)
        {
            Assert.Equal(prior, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        }
    }

    /// <summary>A completed PNG that cannot replace a directory leaves the directory intact and removes its owned stage.</summary>
    [Fact]
    public async Task TopView_PublicationFailure_RemovesStageAndPreservesDestinationDirectory()
    {
        var output = Directory.CreateDirectory(Path.Combine(_work, "failed-top-view")).FullName;
        var path = Directory.CreateDirectory(Path.Combine(output, "top.png")).FullName;
        var sentinel = Path.Combine(path, "keep.txt");
        await File.WriteAllTextAsync(sentinel, "preserve", TestContext.Current.CancellationToken);
        var set = new TopDownTestScene().Set(TopDownTestScene.Options(1, 1, 8));

        var failure = Record.Exception(() =>
            TopDownPngExport.Write(set, 0, path, TestContext.Current.CancellationToken));
        Assert.True(failure is IOException or UnauthorizedAccessException,
            "Publishing a file over a directory must fail with an I/O or access error.");

        Assert.Equal([path], Directory.GetDirectories(output));
        Assert.Empty(Directory.GetFiles(output));
        Assert.Equal("preserve", await File.ReadAllTextAsync(sentinel, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     Usage errors and pictures an entry does not have exit 1 with the reason and write nothing: a scale that is not a
    ///     power of two, an unknown id, <c>--storey</c> on an exterior, an Arena option with <c>--world-entry</c> (given
    ///     explicitly, even at its default value: review DR-N3), the game automap without PAL.RAW, a dungeon's game automap
    ///     (FALL.EXE's dungeon automap is not read), a Brotherhood of Steel <c>--colors</c> value with
    ///     <c>--world-entry</c> (else the hues would be written as <c>&lt;stem&gt;_lighting.png</c> with exit 0), and
    ///     <c>--storey</c> without <c>--world-entry</c>.
    /// </summary>
    [Fact]
    public async Task WorldEntry_Refusals_SayWhy()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        (string[] Options, string Reason)[] cases =
        [
            (["--world-entry", DaggerfallCity, "--scale", "3"], "power of two"),
            (["--world-entry", "daggerfall/location/17/9/exterior"], "lists no entry"),
            (["--world-entry", DaggerfallCity, "--storey", "0"], "dungeon entry only"),
            (["--world-entry", DaggerfallCity, "--location", "Imperial City"], "takes no --location"),
            (["--world-entry", DaggerfallCity, "--thin-walls", "on"], "takes no --thin-walls"),
            (["--world-entry", DaggerfallCity, "--colors", "automap"], "PAL.RAW"),
            (["--world-entry", DaggerfallHold, "--colors", "automap"], "dungeon automap is not read"),
            (["--world-entry", DaggerfallCity, "--colors", "lighting"], "is Brotherhood of Steel's"),
            (["--storey", "0"], "needs --world-entry")
        ];
        for (var index = 0; index < cases.Length; index++)
        {
            var (options, reason) = cases[index];
            var output = Path.Combine(_work, "refused-" + index);

            var (exitCode, text) = await ExportAsync(install.Root, output, options);

            Assert.Equal((index, 1), (index, exitCode));
            Assert.Contains(reason, text, StringComparison.Ordinal);
            Assert.False(Directory.Exists(output) && Directory.EnumerateFiles(output, "*.png").Any());
        }
    }

    /// <summary>Runs <c>classic map export &lt;input&gt; -o &lt;output&gt;</c> with the given further arguments.</summary>
    private static Task<(int ExitCode, string Output)> ExportAsync(string input, string output, params string[] options)
    {
        return SemanticTes3CommandInvoker.InvokeAsync(ClassicCommand.Create(),
            ["map", "export", input, "-o", output, .. options], TestContext.Current.CancellationToken);
    }

    /// <summary>
    ///     DOOR.MIF's diagnostic planes: DOOR_FLOR.png and DOOR_MAP1.png only (the map has no MAP2), 12 x 4 each; in MAP1 the
    ///     door voxel (column 1, the middle block, pixels 4 to 7) in <see cref="VoxelLayerRasterizer.ColorFor" />'s hue for
    ///     0xB002 and the air of column 0 (the east block, pixels 8 to 11) black.
    /// </summary>
    private static async Task AssertHuePlanesAsync(string output)
    {
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(["DOOR_FLOR.png", "DOOR_MAP1.png"], PngNames(output));
        var floor = PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(output, "DOOR_FLOR.png"), token));
        var map1 = PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(output, "DOOR_MAP1.png"), token));
        Assert.Equal((12, 4), (floor.Width, floor.Height));
        Assert.Equal((12, 4), (map1.Width, map1.Height));
        Assert.Equal(VoxelLayerRasterizer.ColorFor(0xB002), Rgb(map1.Pixels, map1.Width, 5, 1));
        Assert.Equal(((byte)0, (byte)0, (byte)0), Rgb(map1.Pixels, map1.Width, 9, 1));
    }

    /// <summary>
    ///     An install holding PAL.COL, TEST.INF, FLOOR.IMG (every texel 5) and WALL.IMG, with DOOR.MIF
    ///     (<see cref="DoorMap" />) beside them.
    /// </summary>
    private static ArenaWorldTestData.Install DoorInstall()
    {
        var install = new ArenaWorldTestData.Install();
        install.Write(ArenaLevelLibrary.PaletteName, ArenaSceneTestData.PalCol());
        install.Write(ArenaSceneTestData.InfName, ArenaSceneTestData.Inf());
        install.Write("FLOOR.IMG", ArenaSceneTestData.Solid(5));
        install.Write("WALL.IMG", ArenaSceneTestData.Wall(70));
        install.Write(MapFileName, DoorMap());
        return install;
    }

    /// <summary>A 3 x 1 interior naming TEST.INF: floor 0 everywhere, a door (MAP1 0xB002) in column 1.</summary>
    private static byte[] DoorMap()
    {
        var map = new ArenaSceneTestData.Map(3, 1);
        map.AddLevel().SetFloorVoxel(0, 0, 0).SetMap1Voxel(1, 0, 0xB002);
        return map.Build();
    }

    /// <summary>The PNG files a run wrote, by name, in ordinal order.</summary>
    private static IEnumerable<string> PngNames(string directory)
    {
        return new DirectoryInfo(directory).GetFiles("*.png").Select(static file => file.Name)
            .Order(StringComparer.Ordinal);
    }

    private static (byte R, byte G, byte B, byte A) Pixel(byte[] pixels, int width, int x, int y)
    {
        var offset = (y * width + x) * 4;
        return (pixels[offset], pixels[offset + 1], pixels[offset + 2], pixels[offset + 3]);
    }

    private static (byte R, byte G, byte B) Rgb(byte[] pixels, int width, int x, int y)
    {
        var offset = (y * width + x) * 4;
        return (pixels[offset], pixels[offset + 1], pixels[offset + 2]);
    }
}
