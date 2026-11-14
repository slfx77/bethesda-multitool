using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.CLI.Rendering.Map;
using BethesdaMultitool.Core.Formats.Png;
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
        Assert.Contains("no generated interiors", text, StringComparison.Ordinal);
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
        SemanticTes3CommandInvoker.InvokeAsync(ClassicCommand.Create(),
            ["map", "export", input, "-o", _work, "--world-entry", entry, .. options], Token);

    /// <summary>Lists published PNG basenames deterministically.</summary>
    private string[] PngNames() => Directory.GetFiles(_work, "*.png").Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;

    /// <summary>Reads the actual PNG dimensions.</summary>
    private static (int Width, int Height) Dimensions(string path)
    {
        var image = PngImageDecoder.Decode(File.ReadAllBytes(path));
        return (image.Width, image.Height);
    }

    /// <summary>Proves that export and install detection retired any input file handle.</summary>
    private static void AssertReleased(string path)
    {
        using var probe = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.True(probe.Length > 0);
    }
}
