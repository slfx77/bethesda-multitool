using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Arena;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Core.Worlds.Arena;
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
///     whose middle voxel (column 1) is a door over the floor.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class ClassicMapExportCommandTests : IDisposable
{
    /// <summary>The map's file name; its stem names every PNG.</summary>
    private const string MapFileName = "DOOR.MIF";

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
