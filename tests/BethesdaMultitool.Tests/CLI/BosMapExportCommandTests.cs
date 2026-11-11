using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Rendering.TopDown;
using BethesdaMultitool.Tests.Core.Worlds.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>classic map export</c> on a Brotherhood of Steel level (bos-map-layers, design 3.A.9), parsed and run as the CLI
///     runs it (<see cref="ClassicCommand.Create" />) over the synthetic tree (<see cref="BosLevelWorldTestData" />: the TST
///     level, long name TEST_1a, a 40 x 30 texel automap, so a ladder of 1,334 x 1,001 pixels at level 0 and 3 levels:
///     30 / 0.12f is 250.0000056 units).
///     Each case carries the near miss it rules out.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class BosMapExportCommandTests : IDisposable
{
    private readonly string _work = Directory.CreateTempSubdirectory("bmt-bos-map-export-").FullName;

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
    ///     ⚑ <c>--colors all -e TEST_1a</c> writes the four pictures; the top view is the map's tile level at the automatic
    ///     scale (64 per 16 units, level 0) exactly as <see cref="TopDownRasterizer.Render" /> paints it, unpremultiplied;
    ///     the automap is the game's own, north up. A second run refuses (the outputs exist) and writes nothing. ⛔ Near
    ///     misses: an overwrite (the second run exits 0); the lighting picture equal to the top view (it is another set).
    /// </summary>
    [Fact]
    public async Task All_WritesTheFourPictures_AsTheTilesPaintThem()
    {
        using var install = BosLevelWorldTestData.CreateTree();
        var output = Path.Combine(_work, "all");
        var token = TestContext.Current.CancellationToken;

        var (exitCode, text) = await ExportAsync(install.Root, output, "-e", "TEST_1a", "--colors", "all");

        Assert.True(exitCode == 0, text);
        Assert.Equal(["TST_automap.png", "TST_height.png", "TST_lighting.png", "TST_top.png"], PngNames(output));
        await using var source = BosLevelWorldSource.Open(install.Root);
        await source.LoadCatalogAsync(token);
        var summary = source.CatalogResult!.Levels[BosLevelWorldTestData.LevelId];
        var export = await source.PrepareExportAsync(summary, token);
        var level = BosLevelWorldTopView.LevelOfScale(export.Ladder, BosLevelWorldTopView.AutomaticScale(export.Ladder));
        Assert.Equal(0, level);
        var set = await source.LoadSurfacesAsync(summary, BosLevelWorldTopViewPaint.Textured, export.Ladder, token);
        var width = set.Ladder.PixelWidth(0);
        var height = set.Ladder.PixelHeight(0);
        var expected = TopDownRasterizer.Render(set, 0, 0, 0, width, height, token);
        TopDownRasterizer.Unpremultiply(expected);
        var top = PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(output, "TST_top.png"), token));
        Assert.Equal((1334, 1001), (top.Width, top.Height));
        Assert.Equal(expected, top.Pixels);
        var lighting = PngImageDecoder.Decode(
            await File.ReadAllBytesAsync(Path.Combine(output, "TST_lighting.png"), token));
        Assert.NotEqual(top.Pixels, lighting.Pixels);
        var automap = PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(output, "TST_automap.png"), token));
        Assert.Equal((BosLevelWorldTestData.AutomapWidth, BosLevelWorldTestData.AutomapHeight),
            (automap.Width, automap.Height));
        Assert.Equal(BosLevelWorldMapBuilder.NorthUp(export.Automap), automap.Pixels);
        Assert.Contains("ramp z ", text, StringComparison.Ordinal);

        var written = File.GetLastWriteTimeUtc(Path.Combine(output, "TST_top.png"));
        var (again, againText) = await ExportAsync(install.Root, output, "-e", "TEST_1a", "--colors", "all");
        Assert.Equal(1, again);
        Assert.Contains("never overwritten", againText, StringComparison.Ordinal);
        Assert.Equal(written, File.GetLastWriteTimeUtc(Path.Combine(output, "TST_top.png")));
    }

    /// <summary>
    ///     ⚑ <c>-e</c> takes the directory code ignoring case, and a level file names its own level; a name no level holds
    ///     refuses. ⛔ Near miss: a case-sensitive match would refuse <c>tst</c>.
    /// </summary>
    [Fact]
    public async Task Level_ResolvesByCodeOrFile()
    {
        using var install = BosLevelWorldTestData.CreateTree();

        var (byCode, codeText) = await ExportAsync(install.Root, Path.Combine(_work, "code"), "-e", "tst");
        var (byFile, fileText) = await ExportAsync(Path.Combine(install.Root, "DATA", "C1", "TST", "TST.DDF"),
            Path.Combine(_work, "file"), "--scale", "16");
        var (unknown, unknownText) = await ExportAsync(install.Root, Path.Combine(_work, "none"), "-e", "nothing");

        Assert.True(byCode == 0, codeText);
        Assert.Equal(["TST_top.png"], PngNames(Path.Combine(_work, "code")));
        Assert.True(byFile == 0, fileText);
        Assert.Equal(["TST_top.png"], PngNames(Path.Combine(_work, "file")));
        Assert.Equal(1, unknown);
        Assert.Contains("No Brotherhood of Steel level is named nothing", unknownText, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ The scale must be one the level's ladder holds (review D-8): the synthetic ladder has 3 levels, so 16 to 64
    ///     pixels per 16 units; 8 is refused with that range and writes nothing. ⛔ Near miss: 16, its coarsest, is written
    ///     at 334 x 251 (the automap's 30 rows are 30 / 0.12f = 250.0000056 units, one pixel a unit at level 2).
    /// </summary>
    [Fact]
    public async Task Scale_PastTheLadder_IsRefused()
    {
        using var install = BosLevelWorldTestData.CreateTree();
        var token = TestContext.Current.CancellationToken;

        var (refused, refusedText) = await ExportAsync(install.Root, Path.Combine(_work, "s8"), "-e", "TEST_1a",
            "--scale", "8");
        var (coarsest, coarsestText) = await ExportAsync(install.Root, Path.Combine(_work, "s16"), "-e", "TEST_1a",
            "--scale", "16");

        Assert.Equal(1, refused);
        Assert.Contains("from 16 to 64 pixels per 16 world units", refusedText, StringComparison.Ordinal);
        Assert.Empty(PngNames(Path.Combine(_work, "s8")));
        Assert.True(coarsest == 0, coarsestText);
        var image = PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(_work, "s16", "TST_top.png"), token));
        Assert.Equal((334, 251), (image.Width, image.Height));
    }

    /// <summary>
    ///     ⚑ The Arena options a Brotherhood of Steel level refuses by name (review D-18): <c>--colors diagnostic</c>,
    ///     <c>--thin-walls off</c>, <c>--location</c>; and Arena refuses the Brotherhood of Steel pictures (an input that is
    ///     no Brotherhood of Steel install, here a stray file). ⛔ Near miss: silently ignoring an option (exit 0).
    /// </summary>
    [Fact]
    public async Task ArenaOptions_AndBosPictures_AreRefusedAcross()
    {
        using var install = BosLevelWorldTestData.CreateTree();
        var stray = Path.Combine(_work, "STRAY.MIF");
        await File.WriteAllBytesAsync(stray, new byte[64], TestContext.Current.CancellationToken);

        var (diagnostic, diagnosticText) = await ExportAsync(install.Root, Path.Combine(_work, "d"), "-e", "TEST_1a",
            "--colors", "diagnostic");
        var (thin, thinText) = await ExportAsync(install.Root, Path.Combine(_work, "t"), "-e", "TEST_1a",
            "--thin-walls", "off");
        var (location, locationText) = await ExportAsync(install.Root, Path.Combine(_work, "l"), "-e", "TEST_1a",
            "--location", "1:2");
        var (arena, arenaText) = await ExportAsync(stray, Path.Combine(_work, "a"), "--colors", "lighting");

        Assert.Equal(1, diagnostic);
        Assert.Contains("Arena's plane hues", diagnosticText, StringComparison.Ordinal);
        Assert.Equal(1, thin);
        Assert.Contains("--thin-walls is Arena's", thinText, StringComparison.Ordinal);
        Assert.Equal(1, location);
        Assert.Contains("--location generates an Arena city", locationText, StringComparison.Ordinal);
        Assert.Equal(1, arena);
        Assert.Contains("Arena has no lighting or height top view", arenaText, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ <c>--height-colors</c> (owner note of 2026-10-28): <c>--colors height --height-colors amber</c> writes
    ///     <c>TST_height-amber.png</c>, exactly the height render at the automatic scale (level 0) through the ramp with the
    ///     Amber look, unpremultiplied, and names the look; plain <c>--colors height</c> keeps <c>TST_height.png</c>, gray
    ///     (every opaque pixel R = G = B) and named gray; <c>--colors all --height-colors blue</c> writes
    ///     <c>TST_height-blue.png</c> beside the other three. ⛔ Near misses: the gray picture under the amber name (the
    ///     amber picture holds a pixel whose channels differ); amber written as <c>TST_height.png</c> (a gray and an amber
    ///     export would collide); a default other than gray.
    /// </summary>
    [Fact]
    public async Task HeightColors_WritesThePresetPicture()
    {
        using var install = BosLevelWorldTestData.CreateTree();
        var token = TestContext.Current.CancellationToken;
        var amberOutput = Path.Combine(_work, "amber");
        var grayOutput = Path.Combine(_work, "gray");
        var allOutput = Path.Combine(_work, "all-blue");

        var (amberExit, amberText) = await ExportAsync(install.Root, amberOutput, "-e", "TEST_1a", "--colors", "height",
            "--height-colors", "amber");
        var (grayExit, grayText) = await ExportAsync(install.Root, grayOutput, "-e", "TEST_1a", "--colors", "height");
        var (allExit, allText) = await ExportAsync(install.Root, allOutput, "-e", "TEST_1a", "--colors", "all",
            "--height-colors", "blue");

        Assert.True(amberExit == 0, amberText);
        Assert.Equal(["TST_height-amber.png"], PngNames(amberOutput));
        Assert.Contains("colors amber", amberText, StringComparison.Ordinal);
        await using var source = BosLevelWorldSource.Open(install.Root);
        await source.LoadCatalogAsync(token);
        var summary = source.CatalogResult!.Levels[BosLevelWorldTestData.LevelId];
        var export = await source.PrepareExportAsync(summary, token);
        var set = await source.LoadSurfacesAsync(summary, BosLevelWorldTopViewPaint.Height, export.Ladder, token);
        var width = set.Ladder.PixelWidth(0);
        var height = set.Ladder.PixelHeight(0);
        var expected = TopDownRasterizer.RenderHeights(set, 0, 0, 0, width, height,
            BosLevelWorldTopView.HeightRamp(set) with { Look = TopDownHeightLook.Amber }, token);
        TopDownRasterizer.Unpremultiply(expected);
        var amber = PngImageDecoder.Decode(
            await File.ReadAllBytesAsync(Path.Combine(amberOutput, "TST_height-amber.png"), token));
        Assert.Equal((width, height), (amber.Width, amber.Height));
        Assert.Equal(expected, amber.Pixels);
        Assert.True(OpaqueCount(amber.Pixels) > 0);
        Assert.Contains(Opaque(amber.Pixels), static pixel => pixel.R != pixel.G || pixel.G != pixel.B);

        Assert.True(grayExit == 0, grayText);
        Assert.Equal(["TST_height.png"], PngNames(grayOutput));
        Assert.Contains("colors gray", grayText, StringComparison.Ordinal);
        var gray = PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(grayOutput, "TST_height.png"), token));
        Assert.True(OpaqueCount(gray.Pixels) > 0);
        Assert.All(Opaque(gray.Pixels), static pixel => Assert.True(pixel.R == pixel.G && pixel.G == pixel.B));
        Assert.NotEqual(gray.Pixels, amber.Pixels);

        Assert.True(allExit == 0, allText);
        Assert.Equal(["TST_automap.png", "TST_height-blue.png", "TST_lighting.png", "TST_top.png"], PngNames(allOutput));
        Assert.Contains("colors blue", allText, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ <c>--height-colors</c> is refused, by name and with nothing written, where it does not apply: without the height
    ///     picture (<c>--colors textures</c>), for an input that is no Brotherhood of Steel install (a stray file), and with
    ///     <c>--world-entry</c>; and the picture writer refuses a look for the textured picture. ⛔ Near miss: the option
    ///     silently ignored (exit 0).
    /// </summary>
    [Fact]
    public async Task HeightColors_IsRefusedWhereItDoesNotApply()
    {
        using var install = BosLevelWorldTestData.CreateTree();
        var stray = Path.Combine(_work, "STRAY.MIF");
        await File.WriteAllBytesAsync(stray, new byte[64], TestContext.Current.CancellationToken);

        var (textures, texturesText) = await ExportAsync(install.Root, Path.Combine(_work, "hx"), "-e", "TEST_1a",
            "--colors", "textures", "--height-colors", "red");
        var (arena, arenaText) = await ExportAsync(stray, Path.Combine(_work, "ha"), "--height-colors", "red");
        var (world, worldText) = await ExportAsync(install.Root, Path.Combine(_work, "hw"), "--world-entry",
            "daggerfall/location/0/0/exterior", "--height-colors", "amber");

        Assert.Equal(1, textures);
        Assert.Contains("--height-colors applies to --colors height or all", texturesText, StringComparison.Ordinal);
        Assert.Empty(PngNames(Path.Combine(_work, "hx")));
        Assert.Equal(1, arena);
        Assert.Contains("--height-colors colors a Brotherhood of Steel level's height picture", arenaText,
            StringComparison.Ordinal);
        Assert.Empty(PngNames(Path.Combine(_work, "ha")));
        Assert.Equal(1, world);
        Assert.Contains("takes no --height-colors", worldText, StringComparison.Ordinal);
        Assert.Empty(PngNames(Path.Combine(_work, "hw")));

        var set = new TopDownTestScene().Set(TopDownTestScene.Options(1, 1, 8));
        Assert.Throws<ArgumentException>(() => BosMapCommandSupport.WriteTopView(Path.Combine(_work, "textured.png"),
            BosLevelWorldTopViewPaint.Textured, set, 0, 64, false, TopDownHeightLook.Amber,
            TestContext.Current.CancellationToken));
        Assert.False(File.Exists(Path.Combine(_work, "textured.png")));
    }

    /// <summary>
    ///     Cancellation at picture generation creates neither a partial final PNG nor a leftover stage. The old direct
    ///     writer left a partial top-view PNG and ignored cancellation for the automap.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Picture_CanceledBeforeGeneration_LeavesNoDestinationOrStage(bool automap)
    {
        var directory = Directory.CreateDirectory(Path.Combine(_work, "canceled")).FullName;
        var path = Path.Combine(directory, "picture.png");
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => WritePictureAsync(automap, path, canceled.Token));

        Assert.Empty(Directory.GetFileSystemEntries(directory));
    }

    /// <summary>A publication collision preserves the existing bytes and removes only the newly generated stage.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Picture_ExistingDestination_PreservesBytesAndRemovesStage(bool automap)
    {
        var directory = Directory.CreateDirectory(Path.Combine(_work, "collision")).FullName;
        var path = Path.Combine(directory, "picture.png");
        byte[] prior = [1, 2, 3, 4, 5];
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllBytesAsync(path, prior, token);

        await Assert.ThrowsAnyAsync<IOException>(() => WritePictureAsync(automap, path, token));

        Assert.Equal(prior, await File.ReadAllBytesAsync(path, token));
        Assert.Equal([path], Directory.GetFileSystemEntries(directory));
    }

    /// <summary>Calls the production picture writer after fixture preparation, so cancellation tests the write boundary.</summary>
    private static async Task WritePictureAsync(bool automap, string path, CancellationToken cancellationToken)
    {
        if (!automap)
        {
            var set = new TopDownTestScene().Set(TopDownTestScene.Options(1, 1, 8));
            BosMapCommandSupport.WriteTopView(path, BosLevelWorldTopViewPaint.Textured, set, 0, 64, false, null,
                cancellationToken);
            return;
        }

        using var install = BosLevelWorldTestData.CreateTree();
        await using var source = BosLevelWorldSource.Open(install.Root);
        var fixtureToken = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(fixtureToken);
        var summary = source.CatalogResult!.Levels[BosLevelWorldTestData.LevelId];
        var export = await source.PrepareExportAsync(summary, fixtureToken);
        BosMapCommandSupport.WriteAutomap(path, export, cancellationToken);
    }

    private static Task<(int ExitCode, string Output)> ExportAsync(string input, string output, params string[] options)
    {
        return SemanticTes3CommandInvoker.InvokeAsync(ClassicCommand.Create(),
            ["map", "export", input, "-o", output, .. options], TestContext.Current.CancellationToken);
    }

    /// <summary>The opaque pixels of an RGBA8 image.</summary>
    private static List<(byte R, byte G, byte B)> Opaque(byte[] rgba)
    {
        var pixels = new List<(byte R, byte G, byte B)>();
        for (var offset = 0; offset + 3 < rgba.Length; offset += 4)
        {
            if (rgba[offset + 3] == byte.MaxValue)
            {
                pixels.Add((rgba[offset], rgba[offset + 1], rgba[offset + 2]));
            }
        }

        return pixels;
    }

    private static int OpaqueCount(byte[] rgba)
    {
        return Opaque(rgba).Count;
    }

    private static IEnumerable<string> PngNames(string directory)
    {
        return Directory.Exists(directory)
            ? new DirectoryInfo(directory).GetFiles("*.png").Select(static file => file.Name)
                .Order(StringComparer.Ordinal)
            : [];
    }
}
