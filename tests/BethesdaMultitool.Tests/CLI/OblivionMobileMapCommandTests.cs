using System.Globalization;
using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Worlds.OblivionMobile;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>classic map info</c> and <c>classic map export --world-entry oblivion-mobile/level/STEM</c> on the synthetic
///     Oblivion mobile install (<see cref="OblivionMobileWorldTestData" />), run in process as the CLI runs them, and once
///     through the shipped exe. Before the route: every such command exited 1 (the Daggerfall-only world-entry refusal,
///     the MHDR error on the JAR, "Input not found" on the folder).
/// </summary>
/// <remarks>
///     Hand derivation for alpha (3 x 2 cells): cell (i, j) has its diamond box at ((i - j) * 16 - 16, (i + j) * 8). The
///     floor is the union of the six 32 x 16 boxes, 80 x 40 at (-32, 0); the overlay is the 32 x 40 wall of tile 7 at cell
///     (2, 0) lifted by dy -24, at (16, -8) (tile 9 has no atlas entry); the passability is (3 + 2) * 16 x (3 + 2) * 8 at
///     (-2 * 16, 0); the composed picture spans both art rectangles, 80 x 48 at (-32, -8).
/// </remarks>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class OblivionMobileMapCommandTests : IDisposable
{
    private const string Alpha = "oblivion-mobile/level/alpha";
    private const string AlphaFiles = "oblivion-mobile_level_alpha";
    private const string Zeta = "oblivion-mobile/level/zeta";

    private static readonly string[] AlphaPngs =
    [
        AlphaFiles + "_composed.png", AlphaFiles + "_floor.png", AlphaFiles + "_overlay.png", AlphaFiles + "_walls.png"
    ];

    private static readonly string[] AlphaListing =
    [
        "oblivion-mobile/level/alpha: 3 x 2 cells, tile layers 2, atlas alpha.cml, placed tiles 8, tile art yes",
        "oblivion-mobile/level/beta: 1 x 1 cells, tile layers 1, atlas none, placed tiles 1, tile art no",
        "oblivion-mobile/level/delta: 2 x 2 cells, tile layers 2, atlas missing.cml, placed tiles 5, tile art no",
        "oblivion-mobile/level/gamma: opens nothing: does not read as an Oblivion mobile tile map: 'gamma.jtm': declares a 0x3 map at byte 0, which has no cells."
    ];

    /// <summary>
    ///     zeta.jtm: 2 x 1 cells of three layers, passability 0 0, background tile 50 at both cells, live tile 51 at
    ///     (0, 0); alpha.cml, which zeta.scr pairs it with, defines tiles 1, 2 and 7 only.
    /// </summary>
    private static readonly byte[] ZetaMap = [2, 1, 0, 0, 50, 50, 51, 0];

    private static readonly (int R, int G, int B, int A) FloorGreen = (20, 160, 20, 255);
    private static readonly (int R, int G, int B, int A) Stone = (128, 128, 128, 255);
    private static readonly (int R, int G, int B, int A) WallRed = (200, 30, 30, 255);
    private static readonly (int R, int G, int B, int A) Slate = (44, 46, 56, 255);
    private static readonly (int R, int G, int B, int A) Blocked = (96, 176, 120, 255);

    private readonly string _work = Directory.CreateTempSubdirectory("bmt-oblivion-mobile-map-cli-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_work, recursive: true);
    }

    /// <summary>
    ///     The export writes the floor, the overlay, the passability and the composed picture, each at the screen origin
    ///     the hand derivation gives, from the JAR and from the folder. Near misses: the overlay composed at the floor's
    ///     origin (composed 80 x 40, (48, 0) not red); the overlay composed under the floor ((64, 32) green); a layer
    ///     written under another layer's name (floor and walls are both 80 x 40 at (-32, 0), but at (32, 8) the floor is
    ///     green and the passability slate).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Export_Alpha_WritesTheFourPicturesAtTheirScreenOrigins(bool jar)
    {
        using var install = jar ? OblivionMobileWorldTestData.CreateJar() : OblivionMobileWorldTestData.CreateDirectory();

        var (exitCode, text) = await RunAsync(["export", install.Root, "-o", _work, "--world-entry", Alpha]);

        Assert.True(exitCode == 0, text);
        Assert.Equal(AlphaPngs, PngNames());
        Assert.Contains("Wrote 4 image(s)", text, StringComparison.Ordinal);
        AssertLine(text, AlphaFiles + "_floor.png",
            "80x40, oblivion-mobile/level/alpha; screen origin (-32, 0); the background tile layers (.jtm layers 1 to 1) from alpha.cml");
        AssertLine(text, AlphaFiles + "_overlay.png",
            "32x40, oblivion-mobile/level/alpha; screen origin (16, -8); the live object layer (.jtm layer 2) from alpha.cml");
        AssertLine(text, AlphaFiles + "_walls.png",
            "80x40, oblivion-mobile/level/alpha; screen origin (-32, 0); the passability (.jtm layer 0) in diagnostic colors");
        AssertLine(text, AlphaFiles + "_composed.png",
            "80x48, oblivion-mobile/level/alpha; screen origin (-32, -8); the floor and overlay pictures at their own screen origins, transparent where neither draws");

        var floor = await DecodeAsync(AlphaFiles + "_floor.png");
        var overlay = await DecodeAsync(AlphaFiles + "_overlay.png");
        var walls = await DecodeAsync(AlphaFiles + "_walls.png");
        var composed = await DecodeAsync(AlphaFiles + "_composed.png");
        Assert.Equal((80, 40), (floor.Width, floor.Height));
        Assert.Equal((32, 40), (overlay.Width, overlay.Height));
        Assert.Equal((80, 40), (walls.Width, walls.Height));
        Assert.Equal((80, 48), (composed.Width, composed.Height));

        Assert.Equal(FloorGreen, Rgba(floor, 32, 8));
        Assert.Equal(Stone, Rgba(floor, 48, 32));
        Assert.Equal(FloorGreen, Rgba(floor, 64, 24));
        Assert.Equal(0, Rgba(floor, 0, 0).A);
        Assert.Equal(WallRed, Rgba(overlay, 16, 32));
        Assert.Equal(Slate, Rgba(walls, 32, 8));
        Assert.Equal(Blocked, Rgba(walls, 48, 16));
        Assert.Equal(WallRed, Rgba(composed, 48, 0));
        Assert.Equal(WallRed, Rgba(composed, 64, 32));
        Assert.Equal(FloorGreen, Rgba(composed, 32, 16));
        Assert.Equal(Stone, Rgba(composed, 48, 40));
        Assert.Equal((0, 0, 0, 0), Rgba(composed, 0, 0));
        if (jar)
        {
            AssertReleased(install.Root);
        }
    }

    /// <summary>
    ///     A level without an atlas writes the passability alone and its line says why, exit 0. Near miss: an empty floor,
    ///     overlay or composed picture written as if it were art (more than one PNG).
    /// </summary>
    [Theory]
    [InlineData("delta", 64, 32, -32, "the install lacks missing.cml, the atlas the scripts pair it with")]
    [InlineData("beta", 32, 16, -16,
        "no script loads beta.jtm, so its atlas is unknown (a .jtm never names its atlas); scripts that do not read: broken.scr")]
    public async Task Export_LevelWithoutArt_WritesOnlyThePassability_AndSaysWhy(string stem, int width, int height,
        int originX, string reason)
    {
        using var install = OblivionMobileWorldTestData.CreateDirectory();

        var (exitCode, text) = await RunAsync(["export", install.Root, "-o", _work, "--world-entry",
            "oblivion-mobile/level/" + stem]);

        Assert.True(exitCode == 0, text);
        var walls = "oblivion-mobile_level_" + stem + "_walls.png";
        Assert.Equal(walls, Assert.Single(PngNames()));
        Assert.Contains("Wrote 1 image(s)", text, StringComparison.Ordinal);
        AssertLine(text, walls, string.Create(CultureInfo.InvariantCulture,
            $"{width}x{height}, oblivion-mobile/level/{stem}; screen origin ({originX}, 0); the passability (.jtm layer 0) in diagnostic colors; no tile art: {reason}; no floor, overlay or composed picture written"));
        var image = await DecodeAsync(walls);
        Assert.Equal((width, height), (image.Width, image.Height));
        Assert.Equal(Slate, Rgba(image, width / 2, 8));
    }

    /// <summary>
    ///     A level whose paired atlas reads but none of whose tiles resolve writes the passability alone, exit 0, and its
    ///     line names the floor, the overlay and the composed picture it does not write. Hand values: the passability of
    ///     2 x 1 cells is (2 + 1) * 16 x (2 + 1) * 8 = 48 x 24 at (-1 * 16, 0); the tile layers are 2, so the floor clause
    ///     is the unresolved one. Near misses: no reason because the atlas is present; an empty composed picture written
    ///     when neither art picture exists (two PNGs).
    /// </summary>
    [Fact]
    public async Task Export_AtlasWithoutResolvedTiles_WritesOnlyThePassability_AndSaysWhy()
    {
        var root = Directory.CreateTempSubdirectory("bmt-oblivion-mobile-map-cli-zeta-").FullName;
        try
        {
            var files = OblivionMobileWorldTestData.Files();
            files["zeta.jtm"] = ZetaMap;
            files["zeta.scr"] = OblivionMobileWorldTestData.LoadMapScript("/zeta.jtm", "/alpha.cml");
            foreach (var (relative, bytes) in files)
            {
                var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                await File.WriteAllBytesAsync(path, bytes, Token);
            }

            var (exitCode, text) = await RunAsync(["export", root, "-o", _work, "--world-entry", Zeta]);

            Assert.True(exitCode == 0, text);
            var walls = "oblivion-mobile_level_zeta_walls.png";
            Assert.Equal(walls, Assert.Single(PngNames()));
            Assert.Contains("Wrote 1 image(s)", text, StringComparison.Ordinal);
            AssertLine(text, walls,
                "48x24, oblivion-mobile/level/zeta; screen origin (-16, 0); the passability (.jtm layer 0) in diagnostic " +
                "colors; no floor picture: no background tile resolves to an atlas frame and a sheet; no overlay picture: " +
                "no live object tile resolves to an atlas frame and a sheet; no composed picture written");
            var image = await DecodeAsync(walls);
            Assert.Equal((48, 24), (image.Width, image.Height));
            Assert.Equal(Slate, Rgba(image, 16, 8));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    ///     Every option this route does not take, and every id it cannot open, is refused with exit 1 before any picture is
    ///     written. Near miss: a row falling through to the Daggerfall route ("not routed yet") or writing a picture.
    /// </summary>
    [Theory]
    [InlineData(Alpha, "--storey", "0", "--storey is not available for an Oblivion mobile level")]
    [InlineData(Alpha, "--colors", "diagnostic",
        "Oblivion mobile --colors takes textures (the default) or annotated; diagnostic is not available")]
    [InlineData(Alpha, "--colors", "stored", "Oblivion mobile --colors takes textures (the default) or annotated; stored is not available")]
    [InlineData(Alpha, "--colors", "all", "Oblivion mobile --colors takes textures (the default) or annotated; all is not available")]
    [InlineData(Alpha, "--scale", "1", "--scale is not available for an Oblivion mobile level")]
    [InlineData(Alpha, "--weather", "0", "takes no --weather")]
    [InlineData(Alpha, "-e", "alpha", "takes no --entry")]
    [InlineData("oblivion-mobile/level/Alpha", null, null, "lists no entry oblivion-mobile/level/Alpha")]
    [InlineData("oblivion-mobile/level/", null, null, "requires an exact catalog id oblivion-mobile/level/STEM")]
    [InlineData("oblivion-mobile/alpha", null, null, "requires an exact catalog id")]
    [InlineData("oblivion-mobile/level/alpha/x", null, null, "requires an exact catalog id")]
    [InlineData("oblivion-mobile/level/gamma", null, null,
        "offers no Oblivion mobile map: does not read as an Oblivion mobile tile map")]
    public async Task Export_RefusesWithoutPublishing(string entry, string? option, string? value, string reason)
    {
        using var install = OblivionMobileWorldTestData.CreateDirectory();
        string[] options;
        if (option is null)
        {
            options = ["--world-entry", entry];
        }
        else
        {
            options = ["--world-entry", entry, option, value!];
        }

        var (exitCode, text) = await RunAsync(["export", install.Root, "-o", _work, .. options]);

        Assert.True(exitCode == 1, text);
        Assert.Contains(reason, text, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(_work));
    }

    /// <summary>
    ///     A folder that is no Oblivion mobile install is refused by name. Near miss: mounting any folder and answering
    ///     "lists no entry".
    /// </summary>
    [Fact]
    public async Task Export_OnAFolderThatIsNoInstall_Refuses()
    {
        var folder = Directory.CreateTempSubdirectory("bmt-oblivion-mobile-map-cli-foreign-").FullName;
        try
        {
            await File.WriteAllTextAsync(Path.Combine(folder, "readme.txt"), "not a game", Token);

            var (exitCode, text) = await RunAsync(["export", folder, "-o", _work, "--world-entry", Alpha]);

            Assert.True(exitCode == 1, text);
            Assert.Contains("reads the game's JAR or the folder it was unpacked into", text, StringComparison.Ordinal);
            Assert.Empty(Directory.GetFiles(_work));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>
    ///     An existing output refuses the export before any picture is written: the walls file is the third the export
    ///     would write. Near miss: the floor written before the collision with the walls file is found.
    /// </summary>
    [Fact]
    public async Task Export_AnExistingOutput_RefusesBeforeWritingAny()
    {
        using var install = OblivionMobileWorldTestData.CreateDirectory();
        var walls = Path.Combine(_work, AlphaFiles + "_walls.png");
        byte[] original = [5, 4, 3, 2, 1];
        await File.WriteAllBytesAsync(walls, original, Token);

        var (exitCode, text) = await RunAsync(["export", install.Root, "-o", _work, "--world-entry", Alpha]);

        Assert.True(exitCode == 1, text);
        Assert.Contains("The output exists and is never overwritten: ", text, StringComparison.Ordinal);
        Assert.Equal(original, await File.ReadAllBytesAsync(walls, Token));
        Assert.Single(Directory.GetFiles(_work));
    }

    /// <summary>A request canceled before the call writes nothing. Near miss: a check only after publication.</summary>
    [Fact]
    public void Export_CanceledBeforeTheCall_WritesNothing()
    {
        using var install = OblivionMobileWorldTestData.CreateDirectory();
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        Assert.Throws<OperationCanceledException>(() => OblivionMobileMapCommandSupport.Export(install.Root, Alpha, null,
            "textures", null, _work, canceled.Token));

        Assert.Empty(Directory.GetFiles(_work));
    }

    /// <summary>
    ///     The JAR and the folder write the same pictures. A consistency check on top of the first test, which pins both
    ///     forms on their own: the test data writes the same files into both forms, so this fails only if the two mounts
    ///     read the same bytes differently.
    /// </summary>
    [Fact]
    public async Task Export_JarAndFolder_WriteTheSamePictures()
    {
        using var jar = OblivionMobileWorldTestData.CreateJar();
        using var folder = OblivionMobileWorldTestData.CreateDirectory();
        var fromJar = Path.Combine(_work, "jar");
        var fromFolder = Path.Combine(_work, "folder");

        var jarRun = await RunAsync(["export", jar.Root, "-o", fromJar, "--world-entry", Alpha]);
        var folderRun = await RunAsync(["export", folder.Root, "-o", fromFolder, "--world-entry", Alpha]);

        Assert.True(jarRun.ExitCode == 0, jarRun.Output);
        Assert.True(folderRun.ExitCode == 0, folderRun.Output);
        Assert.Equal(AlphaPngs, PngNamesIn(fromJar));
        Assert.Equal(AlphaPngs, PngNamesIn(fromFolder));
        foreach (var name in AlphaPngs)
        {
            var left = await DecodeAsync(Path.Combine("jar", name));
            var right = await DecodeAsync(Path.Combine("folder", name));
            Assert.Equal((left.Width, left.Height), (right.Width, right.Height));
            Assert.Equal(left.Pixels, right.Pixels);
        }
    }

    /// <summary>
    ///     The overlay is drawn over the floor with the level pictures' rule: alpha 0 skipped, 255 copied, else blended and
    ///     the alphas added. Hand values: (200 * 128 + 10 * 127) / 255 = 105, (100 * 128 + 20 * 127) / 255 = 60,
    ///     (30 * 127) / 255 = 14, alpha min(255, 255 + 128); over nothing (200 * 128) / 255 = 100, (100 * 128) / 255 = 50.
    ///     Near miss: a copy instead of the blend (pixel 1 would be 200, 100, 0, 128).
    /// </summary>
    [Fact]
    public void Compose_DrawsTheOverlayOverTheFloor_WithTheLevelPicturesRule()
    {
        byte[] floorPixels = [10, 20, 30, 255];
        byte[] overlayPixels = [200, 100, 0, 128, 200, 100, 0, 128];
        var floor = new OblivionMobilePlacedRender(new Level2DRender(1, 1, floorPixels), 5, 7);
        var overlay = new OblivionMobilePlacedRender(new Level2DRender(2, 1, overlayPixels), 5, 7);

        var composed = OblivionMobileMapCommandSupport.Compose(floor, overlay);

        Assert.Equal((5, 7, 2, 1), (composed.ScreenX, composed.ScreenY, composed.Render.Width, composed.Render.Height));
        Assert.Equal((105, 60, 14, 255), Px(composed.Render.Rgba, 0));
        Assert.Equal((100, 50, 0, 128), Px(composed.Render.Rgba, 1));
    }

    /// <summary>
    ///     Each picture lands at its own screen origin on a canvas spanning both, transparent where neither draws. Near
    ///     miss: the overlay drawn at the floor's origin.
    /// </summary>
    [Fact]
    public void Compose_PlacesEachPictureAtItsOwnOrigin()
    {
        byte[] floorPixels = [10, 20, 30, 255];
        byte[] overlayPixels = [200, 100, 0, 255];
        var floor = new OblivionMobilePlacedRender(new Level2DRender(1, 1, floorPixels), 5, 7);
        var overlay = new OblivionMobilePlacedRender(new Level2DRender(1, 1, overlayPixels), 4, 8);

        var composed = OblivionMobileMapCommandSupport.Compose(floor, overlay);

        Assert.Equal((4, 7, 2, 2), (composed.ScreenX, composed.ScreenY, composed.Render.Width, composed.Render.Height));
        Assert.Equal((0, 0, 0, 0), Px(composed.Render.Rgba, 0));
        Assert.Equal((10, 20, 30, 255), Px(composed.Render.Rgba, 1));
        Assert.Equal((200, 100, 0, 255), Px(composed.Render.Rgba, 2));
        Assert.Equal((0, 0, 0, 0), Px(composed.Render.Rgba, 3));
    }

    /// <summary>
    ///     <c>classic map info</c> on the JAR or the folder lists the levels in catalog order. Hand values: alpha places
    ///     6 + 2 = 8 tiles, delta 4 + 1 = 5; the tile layers are the layers less the passability. Near misses: the
    ///     passability counted as a tile layer (alpha 3); the atlas named after the stem (delta.cml); the old route
    ///     (<c>does not start with the MHDR tag</c> or <c>Input not found</c>, exit 1).
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Info_ListsTheCatalog(bool jar)
    {
        using var install = jar ? OblivionMobileWorldTestData.CreateJar() : OblivionMobileWorldTestData.CreateDirectory();

        var (exitCode, text) = await RunAsync(["info", install.Root]);

        Assert.True(exitCode == 0, text);
        var lines = Lines(text);
        Assert.Contains(lines, static line => line.EndsWith(": Oblivion mobile install, 4 levels, 1 with tile art",
            StringComparison.Ordinal));
        Assert.Equal(AlphaListing,
            lines.Where(static line => line.StartsWith("oblivion-mobile/level/", StringComparison.Ordinal)));
        Assert.Contains("scripts that do not read: broken.scr", lines);
    }

    /// <summary>
    ///     <c>-e</c> takes the stem in any case, with or without <c>.jtm</c>, or the exact id, and prints the detail Explore
    ///     &gt; Maps shows (pinned by OblivionMobileWorldSourceTests). Near misses: <c>-e</c> read as an archive member path
    ///     (the old route); the <c>.jtm</c> row answering "lists no level Alpha.JTM" (the extension not dropped).
    /// </summary>
    [Theory]
    [InlineData("alpha")]
    [InlineData("ALPHA")]
    [InlineData("Alpha.JTM")]
    [InlineData(Alpha)]
    public async Task Info_OneLevel_PrintsTheExploreDetail(string selector)
    {
        using var install = OblivionMobileWorldTestData.CreateDirectory();

        var (exitCode, text) = await RunAsync(["info", install.Root, "-e", selector]);

        Assert.True(exitCode == 0, text);
        var lines = Lines(text);
        Assert.Contains("oblivion-mobile/level/alpha", lines);
        Assert.Contains("alpha.jtm, 3 x 2 cells, 3 layers, atlas alpha.cml, live object tiles 2, half-cell blockers 1, " +
                        "loaded by alpha.scr, OMAP 0x4C026849", lines);
    }

    /// <summary>A level that does not read prints its detail and why it opens nothing, exit 0.</summary>
    [Fact]
    public async Task Info_GammaDetail_SaysItOpensNothing()
    {
        using var install = OblivionMobileWorldTestData.CreateDirectory();

        var (exitCode, text) = await RunAsync(["info", install.Root, "-e", "gamma"]);

        Assert.True(exitCode == 0, text);
        var lines = Lines(text);
        Assert.Contains("gamma.jtm, OMAP 0x4C7D3557", lines);
        Assert.Contains(lines, static line => line.StartsWith(
            "opens nothing: does not read as an Oblivion mobile tile map: 'gamma.jtm'", StringComparison.Ordinal));
    }

    /// <summary>An <c>-e</c> value that names no level is refused with exit 1 and the levels the catalog lists.</summary>
    [Theory]
    [InlineData("epsilon", "The Oblivion mobile catalog lists no level epsilon; it lists alpha, beta, delta, gamma.")]
    [InlineData(" ", "-e names no level")]
    [InlineData(".jtm", "-e names no level")]
    public async Task Info_RefusesAnUnknownLevel(string selector, string reason)
    {
        using var install = OblivionMobileWorldTestData.CreateDirectory();

        var (exitCode, text) = await RunAsync(["info", install.Root, "-e", selector]);

        Assert.True(exitCode == 1, text);
        Assert.Contains(reason, text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A folder that is no install keeps the old <c>map info</c> route, and an install exported without
    ///     <c>--world-entry</c> (bare, or with the survey's <c>-e alpha.jtm</c>) is told the route to take. Near misses: the
    ///     probe claiming a foreign folder; the old MHDR error for the JAR.
    /// </summary>
    [Fact]
    public async Task OtherInputs_KeepTheirRoutes()
    {
        using var jar = OblivionMobileWorldTestData.CreateJar();

        var info = await RunAsync(["info", _work]);
        var bare = await RunAsync(["export", jar.Root, "-o", _work]);
        var member = await RunAsync(["export", jar.Root, "-o", _work, "-e", "alpha.jtm"]);

        Assert.True(info.ExitCode == 1, info.Output);
        Assert.Contains("Input not found:", info.Output, StringComparison.Ordinal);
        Assert.True(bare.ExitCode == 1, bare.Output);
        Assert.Contains("An Oblivion mobile install is exported one level at a time", bare.Output, StringComparison.Ordinal);
        Assert.True(member.ExitCode == 1, member.Output);
        Assert.Contains("An Oblivion mobile install is exported one level at a time", member.Output,
            StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(_work));
    }

    /// <summary>
    ///     The shipped exe exports alpha with exit 0 and refuses gamma with exit 1, writing nothing more. Near miss: an
    ///     action that prints and still returns 0 to the process, or returns 1 after writing.
    /// </summary>
    [Fact]
    public async Task ThroughTheShippedExe_ExportsAlpha_AndRefusesGamma()
    {
        using var jar = OblivionMobileWorldTestData.CreateJar();

        var result = await CliExeRunner.RunAsync(
            ["classic", "map", "export", jar.Root, "-o", _work, "--world-entry", Alpha], Token);

        Assert.True(result.ExitCode == 0, result.Describe());
        Assert.Equal(AlphaPngs, PngNames());

        var refused = await CliExeRunner.RunAsync(
            ["classic", "map", "export", jar.Root, "-o", _work, "--world-entry", "oblivion-mobile/level/gamma"], Token);

        Assert.True(refused.ExitCode == 1, refused.Describe());
        Assert.Contains("offers no Oblivion mobile map", Flat(refused.StandardOutput), StringComparison.Ordinal);
        Assert.Equal(AlphaPngs, PngNames());
    }

    private static Task<(int ExitCode, string Output)> RunAsync(string[] arguments)
    {
        return SemanticTes3CommandInvoker.InvokeAsync(ClassicCommand.Create(), ["map", .. arguments], Token);
    }

    private string[] PngNames() => PngNamesIn(_work);

    private static string[] PngNamesIn(string directory) =>
        Directory.GetFiles(directory, "*.png").Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;

    private async Task<DecodedTexture> DecodeAsync(string name)
    {
        return PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(_work, name), Token));
    }

    private static (int R, int G, int B, int A) Rgba(DecodedTexture image, int x, int y)
    {
        var pixels = image.Pixels;
        var at = (y * image.Width + x) * 4;
        return (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]);
    }

    private static (int R, int G, int B, int A) Px(byte[] rgba, int index)
    {
        var at = index * 4;
        return (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]);
    }

    /// <summary>The output's lines, each trimmed at the end, empty lines dropped.</summary>
    private static string[] Lines(string text)
    {
        return text.Split('\n').Select(static line => line.TrimEnd()).Where(static line => line.Length > 0).ToArray();
    }

    /// <summary>Exactly one line names <paramref name="fileName" />, and it ends with <paramref name="ending" />.</summary>
    private static void AssertLine(string text, string fileName, string ending)
    {
        var matches = Lines(text).Where(line => line.Contains(fileName, StringComparison.Ordinal)).ToArray();
        Assert.True(matches.Length == 1, "Expected exactly one line naming " + fileName + " in:" + Environment.NewLine + text);
        Assert.True(matches[0].EndsWith(ending, StringComparison.Ordinal),
            "The line naming " + fileName + " does not end with '" + ending + "' in:" + Environment.NewLine + text);
    }

    /// <summary>The exe's output with its 80-column line breaks and runs of white space folded to single spaces.</summary>
    private static string Flat(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    private static void AssertReleased(string path)
    {
        using var probe = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.True(probe.Length > 0);
    }
}
