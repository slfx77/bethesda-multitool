using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Worlds.MapExport;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Worlds.Shadowkey;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Real mobile map command routing over synthetic installs, with catalog framing and retained overlays.</summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class MobileWorldMapCommandTests : IDisposable
{
    private const string Alpha = "shadowkey/zone/alpha";
    private static readonly string[] _expectedDiagnosticPngNames =
        ["shadowkey_zone_alpha_ceiling.png", "shadowkey_zone_alpha_floor.png", "shadowkey_zone_alpha_solid.png"];
    private static readonly string[] _expectedFallbackPngNames = ["shadowkey_zone_alpha_floor.png"];
    private static readonly string[] _expectedTravelsPngNames = ["travels_dungeon_2_layout.png"];
    private static readonly string[] _expectedHubAutomapPngNames = ["travels_dungeon_1_automap.png"];
    private static readonly string[] _expectedLayoutAutomapPngNames = ["travels_dungeons_automap.png"];

    // The in-game map's colors (TRAVELS-3D javap/stormhold/e.txt 2713-2781, javap/dawnstar/e.txt 3018-3053).
    private static readonly byte[] _gameRock = [0, 0, 0, 255];
    private static readonly byte[] _gameOpen = [255, 255, 255, 255];
    private static readonly byte[] _gameObject = [0, 0, 255, 255];

    /// <summary>
    ///     Stormhold's camp at 5 px a cell, hub cell (x, y) read at its middle pixel (5x + 38, 5y + 38): (6, 3) rock,
    ///     (10, 14) open, (12, 3) Arantamo (people-table row 0), (9, 9) open with no Warden (TravelsHubPattern's camp,
    ///     TRAVELS-3D spec/S4-town.md 2.3 and 2.4).
    /// </summary>
    private static readonly (int X, int Y, byte[] Rgba)[] _stormholdHubPins =
        [(68, 53, _gameRock), (88, 108, _gameOpen), (98, 53, _gameObject), (83, 83, _gameOpen)];

    /// <summary>
    ///     Dawnstar's town at 5 px a cell: (11, 5) rock, (7, 5) open, (12, 6) Eustacia (row 4), (9, 9) open
    ///     (S4-town.md 1.3).
    /// </summary>
    private static readonly (int X, int Y, byte[] Rgba)[] _dawnstarHubPins =
        [(93, 63, _gameRock), (73, 63, _gameOpen), (98, 68, _gameObject), (83, 83, _gameOpen)];

    private readonly string _work = Directory.CreateTempSubdirectory("bmt-mobile-map-cli-").FullName;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose() => Directory.Delete(_work, recursive: true);

    /// <summary>The default Shadowkey command uses its open-cell frame and includes visible overlays over the floor plan.</summary>
    [Fact]
    public async Task Shadowkey_DefaultUsesCatalogFrameAndOverlays()
    {
        using var install = ShadowkeyInstall();
        var (exitCode, text) = await Export(install.Root, Alpha);
        Assert.Equal(0, exitCode);
        Assert.Contains(ShadowkeyWorldMapBuilder.FloorPlanLabel, text, StringComparison.Ordinal);
        var path = Path.Combine(_work, "shadowkey_zone_alpha_floorplan.png");
        var png = PngImageDecoder.Decode(await File.ReadAllBytesAsync(path, Token));
        // The fixture's catalog frame is 6 by 5 tiles; eight pixels per tile plus 32 pixels of margin.
        Assert.Equal((80, 72), (png.Width, png.Height));
        AssertReleased(Path.Combine(install.Root, "alpha.zmp"));

        await using var source = ShadowkeyWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(Token);
        Assert.True(catalog.TryGetEntry(Alpha, out var entry));
        var map = await source.LoadMapAsync(entry, Token);
        Assert.NotNull(map);
        Assert.Equal(new MapRectangle(-256, -1024, 1536, 1280), entry.DefaultFrame);
        var visible = MobileWorldMapCommandSupport.DefaultLayers(map.Document);
        Assert.Equal(new[]
        {
            ShadowkeyWorldMapBuilder.FloorPlanLayerId, ShadowkeyWorldMapBuilder.TriggersLayerId,
            ShadowkeyWorldMapBuilder.PathsLayerId, ShadowkeyWorldMapBuilder.PlacementsLayerId,
            ShadowkeyWorldMapBuilder.ArrivalsLayerId
        }.Order(StringComparer.Ordinal), visible.Order(StringComparer.Ordinal));
        var viewport = new MapViewportState(new MapPoint(512, -384), 8d / 256, 80, 72);
        var withoutOverlays = MobileMapPngExport.Render(map.Document, viewport,
            new HashSet<string>(StringComparer.Ordinal) { ShadowkeyWorldMapBuilder.FloorPlanLayerId }, Token);
        Assert.False(png.Pixels.AsSpan().SequenceEqual(withoutOverlays.Pixels.Span),
            "The command must retain visible markers and paths, not publish the bare terrain raster.");
    }

    /// <summary>All three existing diagnostic terrain choices are exported separately with the same overlays.</summary>
    [Fact]
    public async Task Shadowkey_DiagnosticsWriteThreeDistinctTerrainViews()
    {
        using var install = ShadowkeyInstall();
        var (exitCode, text) = await Export(install.Root, Alpha, "--colors", "diagnostic");
        Assert.Equal(0, exitCode);
        Assert.Equal(_expectedDiagnosticPngNames, PngNames());
        foreach (var label in new[] { ShadowkeyWorldMapBuilder.FloorLabel, ShadowkeyWorldMapBuilder.SolidLabel, ShadowkeyWorldMapBuilder.CeilingLabel })
        {
            Assert.Contains(label, text, StringComparison.Ordinal);
        }

        var images = PngNames().Select(name => PngImageDecoder.Decode(File.ReadAllBytes(Path.Combine(_work, name)))).ToArray();
        Assert.All(images, image => Assert.Equal((80, 72), (image.Width, image.Height)));
        Assert.False(images[0].Pixels.AsSpan().SequenceEqual(images[1].Pixels));
        Assert.False(images[1].Pixels.AsSpan().SequenceEqual(images[2].Pixels));
        AssertReleased(Path.Combine(install.Root, "alpha.zmp"));
    }

    /// <summary>The GUI's named floor-height fallback remains explicit when floor-plan art is missing.</summary>
    [Fact]
    public async Task Shadowkey_MissingFloorArtPublishesNamedDiagnosticFallback()
    {
        using var install = ShadowkeyInstall();
        File.Delete(Path.Combine(install.Root, "alpha.ztx"));
        var (exitCode, text) = await Export(install.Root, Alpha);
        Assert.Equal(0, exitCode);
        Assert.Contains("no floor plan:", text, StringComparison.Ordinal);
        Assert.Contains("alpha.ztx", text, StringComparison.Ordinal);
        Assert.Equal(_expectedFallbackPngNames, PngNames());
        Assert.Equal((80, 72), Dimensions(Path.Combine(_work, PngNames()[0])));
    }

    /// <summary>Both Travels games resolve from their ordinary tree or JAR markers and preserve a selected map's framing.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task Travels_TreeOrJarExportsExactMapFrame(bool dawnstar, bool jar)
    {
        using var install = TravelsInstall(dawnstar, jar);
        var (exitCode, text) = await Export(install.Root, "travels/dungeon/2");
        Assert.Equal(0, exitCode);
        Assert.Contains("generated floor plans", text, StringComparison.Ordinal);
        Assert.Equal(_expectedTravelsPngNames, PngNames());
        // Map 2 has a 35-cell footprint plus the GUI's four-cell padding on each side.
        Assert.Equal((204, 204), Dimensions(Path.Combine(_work, PngNames()[0])));
        AssertReleased(jar ? install.Root : Path.Combine(install.Root, dawnstar ? "datfiles.lmp" : "geomin.dat"));
    }

    /// <summary>The full-layout identity frames the complete two-arm graph rather than one dungeon.</summary>
    [Fact]
    public async Task Travels_LayoutUsesWholeDocumentBounds()
    {
        using var install = TravelsWorldTestData.StormholdJar();
        var (exitCode, _) = await Export(install.Root, "travels/dungeons");
        Assert.Equal(0, exitCode);
        Assert.Equal((312, 2692), Dimensions(Path.Combine(_work, "travels_dungeons_layout.png")));
        AssertReleased(install.Root);
    }

    /// <summary>
    ///     <c>--colors automap</c> on the hub writes the in-game map layer alone, <c>travels_dungeon_1_automap.png</c>,
    ///     at the large in-game map's 5 px a cell: the hub's frame (4, 4, 27, 27) at 5 px plus 32 px of margin is
    ///     167 x 167, and the report names the layer and the automatic scale. Hub cell (x, y) is layout cell 8 + x;
    ///     the frame's center 17.5 lies at pixel 83.5, so the cell covers pixels 5x + 36 to 5x + 40 on each axis and
    ///     each pin reads its middle pixel. An explicit <c>--scale 4</c> overrides the scale, as Arena's automap does:
    ///     the same name at 140 x 140. Controls: (98, 53) and (98, 68) are the centers of the 3-DIP object dots at
    ///     layout (20.5, 11.5) and (20.5, 14.5), and (83, 83) the center of the hub's 8-DIP map-name dot, so an export
    ///     that keeps the default overlays fails there; one that leaves the floor plans visible instead of the in-game
    ///     map gives (22, 26, 33, 255) and (150, 158, 170, 255) at the rock and open pins; a default of 4 px gives
    ///     140 x 140.
    /// </summary>
    /// <param name="dawnstar">Dawnstar, else Stormhold.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Travels_AutomapWritesTheInGameMapAlone(bool dawnstar)
    {
        using var install = dawnstar ? TravelsWorldTestData.DawnstarJar() : TravelsWorldTestData.StormholdJar();
        var (exitCode, text) = await Export(install.Root, "travels/dungeon/1", "--colors", "automap");
        Assert.Equal(0, exitCode);
        Assert.Contains("In-game map (game colors)", text, StringComparison.Ordinal);
        Assert.Contains("5 px per cell (automatic)", text, StringComparison.Ordinal);
        Assert.Equal(_expectedHubAutomapPngNames, PngNames());
        var png = PngImageDecoder.Decode(
            await File.ReadAllBytesAsync(Path.Combine(_work, "travels_dungeon_1_automap.png"), Token));
        Assert.Equal((167, 167), (png.Width, png.Height));
        foreach (var (x, y, rgba) in dawnstar ? _dawnstarHubPins : _stormholdHubPins)
        {
            Assert.Equal(rgba, Rgba(png.Pixels, png.Width, x, y));
        }

        var scaled = Path.Combine(_work, "scale-4");
        Directory.CreateDirectory(scaled);
        var (scaledExitCode, scaledText) =
            await ExportInto(scaled, install.Root, "travels/dungeon/1", "--colors", "automap", "--scale", "4");
        Assert.Equal(0, scaledExitCode);
        Assert.Contains("4 px per cell;", scaledText, StringComparison.Ordinal);
        Assert.Equal(_expectedHubAutomapPngNames, PngNames(scaled));
        Assert.Equal((140, 140), Dimensions(Path.Combine(scaled, "travels_dungeon_1_automap.png")));
        AssertReleased(install.Root);
    }

    /// <summary>
    ///     <c>--colors automap</c> on the whole layout writes <c>travels_dungeons_automap.png</c>: the bounds
    ///     (0, -630, 70, 665) at 5 px plus 32 are 382 x 3357 (the textures export draws the same bounds at 4 px,
    ///     312 x 2692). The 25 pixels x 16 to 20, y 2991 to 2995 are map 2's cell (0, 0) (its footprint (0, -35, 35, 35)),
    ///     rock (rooms start at cell 3 and passages at cell 17 of an edge, TravelsWallGenerator), all (0, 0, 0, 255).
    ///     The slot grid's lines x = 0 and y = -35 fall on the pixel edges 16 and 2991. Control: a drawn grid (white at
    ///     40/255) tints column 16 and row 2991.
    /// </summary>
    [Fact]
    public async Task Travels_AutomapLayoutNamesItsFileAndDrawsNoGrid()
    {
        using var install = TravelsWorldTestData.StormholdJar();
        var (exitCode, text) = await Export(install.Root, "travels/dungeons", "--colors", "automap");
        Assert.Equal(0, exitCode);
        Assert.Contains("the in-game map alone (no overlays, no grid)", text, StringComparison.Ordinal);
        Assert.Equal(_expectedLayoutAutomapPngNames, PngNames());
        var png = PngImageDecoder.Decode(
            await File.ReadAllBytesAsync(Path.Combine(_work, "travels_dungeons_automap.png"), Token));
        Assert.Equal((382, 3357), (png.Width, png.Height));
        for (var y = 2991; y <= 2995; y++)
        {
            for (var x = 16; x <= 20; x++)
            {
                Assert.Equal(_gameRock, Rgba(png.Pixels, png.Width, x, y));
            }
        }

        AssertReleased(install.Root);
    }

    /// <summary>The command forwards an explicit density in tiles or cells without treating Shadowkey units as pixels.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExplicitScaleUsesTheSelectedGamesUnits(bool shadowkey)
    {
        using var zone = shadowkey ? ShadowkeyInstall() : null;
        using var dungeon = shadowkey ? null : TravelsWorldTestData.StormholdJar();
        var (exitCode, text) = await Export(zone?.Root ?? dungeon!.Root,
            shadowkey ? Alpha : "travels/dungeon/2", "--scale", "2");
        Assert.Equal(0, exitCode);
        Assert.Contains(shadowkey ? "2 px per tile" : "2 px per cell", text, StringComparison.Ordinal);
        Assert.Equal(shadowkey ? (44, 42) : (118, 118), Dimensions(Path.Combine(_work, Assert.Single(PngNames()))));
    }

    /// <summary>Wrong-case or unavailable identities and unsupported options cannot replace an existing output.</summary>
    [Theory]
    [InlineData("shadowkey/zone/Alpha", null, null)]
    [InlineData("shadowkey/zone/missing", null, null)]
    [InlineData("shadowkey/zone/gamma", null, null)]
    [InlineData(Alpha, "--colors", "automap")]
    [InlineData(Alpha, "--storey", "0")]
    [InlineData(Alpha, "--scale", "0")]
    [InlineData(Alpha, "--scale", "33")]
    public async Task Shadowkey_InvalidSelectionPreservesDestination(string entry, string? option, string? value)
    {
        using var install = ShadowkeyInstall();
        var destination = Path.Combine(_work, "shadowkey_zone_alpha_floorplan.png");
        byte[] old = [5, 4, 3, 2, 1];
        await File.WriteAllBytesAsync(destination, old, Token);
        var (exitCode, _) = await Export(install.Root, entry, option is null ? [] : [option, value!]);
        Assert.Equal(1, exitCode);
        Assert.Equal(old, await File.ReadAllBytesAsync(destination, Token));
        Assert.Single(Directory.GetFiles(_work));
        AssertReleased(Path.Combine(install.Root, "alpha.zmp"));
    }

    /// <summary>Travels refuses alternate colors, noncanonical map numbers and oversized explicit density.</summary>
    [Theory]
    [InlineData("travels/dungeon/02", null, null)]
    [InlineData("travels/dungeon/99", null, null)]
    [InlineData("travels/dungeons", "--colors", "diagnostic")]
    [InlineData("travels/dungeons", "--storey", "1")]
    [InlineData("travels/dungeons", "--scale", "32")]
    public async Task Travels_InvalidSelectionWritesNothing(string entry, string? option, string? value)
    {
        using var install = TravelsWorldTestData.DawnstarJar();
        var (exitCode, _) = await Export(install.Root, entry, option is null ? [] : [option, value!]);
        Assert.Equal(1, exitCode);
        Assert.Empty(Directory.GetFiles(_work));
        AssertReleased(install.Root);
    }

    /// <summary>A valid identity cannot make an install of the other game family take the wrong adapter.</summary>
    [Fact]
    public async Task GameMismatchRefusesWithoutPublishing()
    {
        using var shadowkey = ShadowkeyInstall();
        using var travels = TravelsWorldTestData.StormholdJar();
        Assert.Equal(1, (await Export(shadowkey.Root, "travels/dungeons")).ExitCode);
        Assert.Equal(1, (await Export(travels.Root, Alpha)).ExitCode);
        Assert.Empty(Directory.GetFiles(_work));
        AssertReleased(travels.Root);
    }

    /// <summary>Explicit density stays exact; automatic density alone may shrink to the shared 4096-pixel bound.</summary>
    [Fact]
    public void ViewportUsesTileUnitsAndOnlyReducesAutomaticScale()
    {
        var frame = new MapRectangle(-256, -1024, 1536, 1280);
        var exact = MobileWorldMapCommandSupport.CreateViewport(frame, 2, true);
        Assert.Equal(new MapPoint(512, -384), exact.Center);
        Assert.Equal(2d / 256, exact.Scale);
        Assert.Equal((44d, 42d), (exact.ViewportWidth, exact.ViewportHeight));
        var large = new MapRectangle(0, -10000, 20000, 10000);
        var automatic = MobileWorldMapCommandSupport.CreateViewport(large, null, false);
        Assert.InRange(automatic.Scale, MapViewportState.MinScale, 1d);
        Assert.InRange(automatic.ViewportWidth, 1, 4096);
        Assert.InRange(automatic.ViewportHeight, 1, 4096);
        Assert.Throws<InvalidOperationException>(() => MobileWorldMapCommandSupport.CreateViewport(large, 1, false));
    }

    /// <summary>Pre-cancellation leaves an old PNG intact; a subsequent command can load and publish normally.</summary>
    [Fact]
    public async Task CancellationPreservesDestinationAndRetrySucceeds()
    {
        using var install = TravelsWorldTestData.DawnstarJar();
        var destination = Path.Combine(_work, "travels_dungeon_2_layout.png");
        byte[] old = [8, 7, 6];
        await File.WriteAllBytesAsync(destination, old, Token);
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        Assert.Throws<OperationCanceledException>(() => MobileWorldMapCommandSupport.Export(install.Root,
            "travels/dungeon/2", null, "textures", null, _work, canceled.Token));
        Assert.Equal(old, await File.ReadAllBytesAsync(destination, Token));
        Assert.Single(Directory.GetFiles(_work));
        AssertReleased(install.Root);
        Assert.Equal(0, (await Export(install.Root, "travels/dungeon/2")).ExitCode);
        Assert.Equal((204, 204), Dimensions(destination));
    }

    /// <summary>Adds the real install marker to the existing synthetic zone fixture.</summary>
    private static ShadowkeyWorldTestData.Install ShadowkeyInstall()
    {
        var install = ShadowkeyWorldTestData.CreateInstall();
        install.Write("azra.zon", ShadowkeyWorldTestData.Triggers([]));
        return install;
    }

    /// <summary>Uses the established fixtures for each supported game and install container.</summary>
    private static TravelsWorldTestData.Install TravelsInstall(bool dawnstar, bool jar)
    {
        if (dawnstar)
        {
            return jar ? TravelsWorldTestData.DawnstarJar() : TravelsWorldTestData.DawnstarDirectory();
        }

        return jar ? TravelsWorldTestData.StormholdJar() : TravelsWorldTestData.StormholdDirectory();
    }

    /// <summary>Invokes the actual classic command action with the selected exact entry.</summary>
    private Task<(int ExitCode, string Output)> Export(string input, string entry, params string[] options) =>
        ExportInto(_work, input, entry, options);

    /// <summary>Invokes the actual classic command action, writing into a given directory.</summary>
    private static Task<(int ExitCode, string Output)> ExportInto(string output, string input, string entry,
        params string[] options) =>
        SemanticTes3CommandInvoker.InvokeAsync(ClassicCommand.Create(),
            ["map", "export", input, "-o", output, "--world-entry", entry, .. options], Token);

    /// <summary>Lists published PNG basenames deterministically.</summary>
    private string[] PngNames() => PngNames(_work);

    /// <summary>Lists a directory's PNG basenames deterministically.</summary>
    private static string[] PngNames(string directory) =>
        Directory.GetFiles(directory, "*.png").Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;

    /// <summary>Reads the actual PNG dimensions.</summary>
    private static (int Width, int Height) Dimensions(string path)
    {
        var image = PngImageDecoder.Decode(File.ReadAllBytes(path));
        return (image.Width, image.Height);
    }

    /// <summary>The RGBA of pixel (x, y) of decoded straight RGBA pixels.</summary>
    private static byte[] Rgba(byte[] pixels, int width, int x, int y) =>
        pixels.AsSpan((y * width + x) * 4, 4).ToArray();

    /// <summary>Proves that export and install detection retired any input file handle.</summary>
    private static void AssertReleased(string path)
    {
        using var probe = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.True(probe.Length > 0);
    }
}
