using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Portable PSP map command routing, actual map-layer pixels, exact identities and source retirement.</summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class OblivionPspMapExportCommandTests : IDisposable
{
    private const string Shelf = "oblivion-psp/zone/shelf";
    private readonly string _work = Directory.CreateTempSubdirectory("bmt-psp-map-cli-").FullName;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_work, recursive: true);
    }

    /// <summary>
    ///     The default command on a tree or an isolated ISO writes the GUI tile's unpadded map extent, pixel for pixel, including
    ///     the placed shelf and flipped crate. Reading the same source after export also proves the mounted input retired.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Default_WritesTheDefaultMapLayer_FromTreeOrDisc(bool discInput)
    {
        using var install = OblivionPspWorldInstancesTestData.CreateInstall();
        install.Write(OblivionPspDiscTestData.BootPath, [0x7F, (byte)'E', (byte)'L', (byte)'F']);
        using var disc = discInput ? OblivionPspDiscTestData.CreateDisc(install.Root) : null;
        var input = disc?.Image ?? install.Root;

        var (exitCode, text) = await Export(input, "--world-entry", Shelf);

        Assert.Equal(0, exitCode);
        Assert.Contains("the map's default layer", text, StringComparison.Ordinal);
        Assert.Equal(["oblivion-psp_zone_shelf_top.png"], PngNames());
        var png = PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(_work, PngNames()[0]), Token));
        Assert.Equal((512, 256), (png.Width, png.Height));
        AssertReleased(disc?.Image ?? Path.Combine(install.Root, "PSP_GAME", "USRDIR", "GR.ARC"));

        await using var source = OblivionPspWorldSource.Open(input);
        var catalog = await source.LoadCatalogAsync(Token);
        Assert.True(catalog.TryGetEntry(Shelf, out var entry));
        var map = await source.LoadMapAsync(entry, Token);
        Assert.NotNull(map);
        Assert.NotNull(map.TopView);
        var tile = await map.TopView.LoadTileAsync(new MapTileKey(0, 0, 0), Token);
        Assert.NotNull(tile);
        Assert.Equal((512, 512), (tile.Image.Width, tile.Image.Height));
        // RegionalMapRasterTileSource returns complete square tiles, including transparent edge padding.
        // Shelf's actual map is opaque: straight and premultiplied RGBA must match over every valid row.
        var pixels = tile.Image.Pixels.ToArray();
        for (var row = 0; row < png.Height; row++)
        {
            Assert.True(png.Pixels.AsSpan(row * png.Width * 4, png.Width * 4)
                .SequenceEqual(pixels.AsSpan(row * tile.Image.Width * 4, png.Width * 4)),
                "The exported map row differs from the GUI tile: " + row);
            for (var column = 0; column < png.Width; column++)
            {
                Assert.Equal(255, pixels[(row * tile.Image.Width + column) * 4 + 3]);
            }
        }

        for (var row = png.Height; row < tile.Image.Height; row++)
        {
            for (var column = 0; column < tile.Image.Width; column++)
            {
                Assert.Equal(0, pixels[(row * tile.Image.Width + column) * 4 + 3]);
            }
        }
    }

    /// <summary>The explicit stored picture is the GUI's world raster, not the default layer or placed-object picture.</summary>
    [Fact]
    public async Task Stored_WritesTheExistingAlternativeWorldPicture()
    {
        using var install = OblivionPspWorldInstancesTestData.CreateInstall();
        var (exitCode, text) = await Export(install.Root, "--world-entry", Shelf, "--colors", "stored");
        Assert.Equal(0, exitCode);
        Assert.Contains("no placed objects or markers", text, StringComparison.Ordinal);
        Assert.Equal(["oblivion-psp_zone_shelf_stored.png"], PngNames());
        var png = PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(_work, PngNames()[0]), Token));
        AssertReleased(Path.Combine(install.Root, "PSP_GAME", "USRDIR", "GR.ARC"));

        await using var source = OblivionPspWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(Token);
        Assert.True(catalog.TryGetEntry(Shelf, out var entry));
        var map = await source.LoadMapAsync(entry, Token);
        Assert.NotNull(map);
        Assert.Equal((map.Picture.Image.Width, map.Picture.Image.Height), (png.Width, png.Height));
        Assert.Equal(map.Picture.Image.Pixels.ToArray(), png.Pixels);
    }

    /// <summary>No unsupported option, wrong-case identity or part identity falls back to another rendering.</summary>
    [Theory]
    [InlineData(Shelf, "--storey", "0", "--storey is not available")]
    [InlineData(Shelf, "--colors", "automap", "not available")]
    [InlineData(Shelf, "--colors", "diagnostic", "not available")]
    [InlineData(Shelf, "--scale", "3", "available map density")]
    [InlineData(Shelf, "--scale", "32", "available map density")]
    [InlineData(Shelf, "--weather", "0", "takes no --weather")]
    [InlineData(Shelf, "--thin-walls", "on", "takes no --thin-walls")]
    [InlineData("oblivion-psp/zone/Shelf", null, null, "lists no entry")]
    [InlineData("oblivion-psp/zone/shelf/world", null, null, "exact catalog id")]
    [InlineData("daggerfall/location/17/1/exterior", "--colors", "stored", "Oblivion PSP world entry only")]
    [InlineData(null, "--colors", "stored", "needs --world-entry")]
    public async Task InvalidSelection_RefusesWithoutPublishing(string? entry, string? option, string? value, string reason)
    {
        using var install = OblivionPspWorldInstancesTestData.CreateInstall();
        string[] options = [.. (entry is null ? Array.Empty<string>() : new[] { "--world-entry", entry }),
            .. (option is null ? Array.Empty<string>() : new[] { option, value! })];

        var (exitCode, text) = await Export(install.Root, options);

        Assert.Equal(1, exitCode);
        Assert.Contains(reason, text, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(_work));
        AssertReleased(Path.Combine(install.Root, "PSP_GAME", "USRDIR", "GR.ARC"));
    }

    /// <summary>The stored raster has its own dimensions, and a catalog zone without a world never creates a blank PNG.</summary>
    [Fact]
    public async Task StoredScaleAndUnavailableWorld_AreExplicitRefusals()
    {
        using var install = OblivionPspWorldTestData.CreateInstall();
        var scale = await Export(install.Root, "--world-entry", "oblivion-psp/zone/alpha", "--colors", "stored", "--scale", "64");
        Assert.Equal(1, scale.ExitCode);
        Assert.Contains("keeps its own size", scale.Output, StringComparison.Ordinal);
        var unavailable = await Export(install.Root, "--world-entry", "oblivion-psp/zone/gamma");
        Assert.Equal(1, unavailable.ExitCode);
        Assert.Contains("offers no Oblivion PSP map", unavailable.Output, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(_work));
        AssertReleased(Path.Combine(install.Root, "PSP_GAME", "USRDIR", "GR.ARC"));
    }

    /// <summary>Automatic selection stays within 4,096 pixels; an explicit density must be an existing source level.</summary>
    [Fact]
    public void Scale_UsesAnExistingMapLevel()
    {
        var ladder = new TopDownLevelLadder(new MapPoint(0, 0), 64, 5, 86.8, 106.6);
        Assert.Equal(1, OblivionPspTopViewCommandSupport.SelectLevel(ladder, null));
        Assert.Equal(0, OblivionPspTopViewCommandSupport.SelectLevel(ladder, 64));
        Assert.Equal(2, OblivionPspTopViewCommandSupport.SelectLevel(ladder, 16));
        Assert.Throws<InvalidOperationException>(() => OblivionPspTopViewCommandSupport.SelectLevel(ladder, 3));
        Assert.Throws<InvalidOperationException>(() => OblivionPspTopViewCommandSupport.SelectLevel(ladder, 128));
    }

    /// <summary>A canceled request preserves the old destination, creates no partial output, and can be retried.</summary>
    [Theory]
    [InlineData("textures", "top")]
    [InlineData("stored", "stored")]
    public async Task Cancellation_PreservesDestination_AndRetryPublishes(string colors, string suffix)
    {
        using var install = OblivionPspWorldInstancesTestData.CreateInstall();
        var path = Path.Combine(_work, "oblivion-psp_zone_shelf_" + suffix + ".png");
        byte[] original = [5, 4, 3, 2, 1];
        await File.WriteAllBytesAsync(path, original, Token);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        Assert.Throws<OperationCanceledException>(() => OblivionPspTopViewCommandSupport.Export(install.Root,
            Shelf, null, colors, null, _work, canceled.Token));

        Assert.Equal(original, await File.ReadAllBytesAsync(path, Token));
        Assert.Single(Directory.GetFiles(_work));
        var (exitCode, _) = await Export(install.Root, "--world-entry", Shelf, "--colors", colors);
        Assert.Equal(0, exitCode);
        Assert.Equal((512, 256), Dimensions(path));
        Assert.Single(Directory.GetFiles(_work));
    }

    /// <summary>The CLI's source accessor observes cancellation without poisoning the cached build, and refuses retirement.</summary>
    [Fact]
    public async Task SurfaceAccessor_CancelThenRetry_AndDisposedSource()
    {
        using var install = OblivionPspWorldInstancesTestData.CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var catalog = await source.LoadCatalogAsync(Token);
        Assert.True(catalog.TryGetEntry(Shelf, out var entry));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await source.BuildTopViewAsync(entry, canceled.Token));
        Assert.Equal(0, source.SurfaceBuildCount);
        var set = await source.BuildTopViewAsync(entry, Token);
        Assert.Empty(set.Census.FailedInstances);
        Assert.Equal(8, set.TriangleCount);
        Assert.Equal(1, source.SurfaceBuildCount);
        await source.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await source.BuildTopViewAsync(entry, Token));
    }

    private Task<(int ExitCode, string Output)> Export(string input, params string[] options)
    {
        return SemanticTes3CommandInvoker.InvokeAsync(ClassicCommand.Create(),
            ["map", "export", input, "-o", _work, .. options], Token);
    }

    private string[] PngNames() => Directory.GetFiles(_work, "*.png").Select(Path.GetFileName).Order(StringComparer.Ordinal).ToArray()!;

    private static (int Width, int Height) Dimensions(string path)
    {
        var image = PngImageDecoder.Decode(File.ReadAllBytes(path));
        return (image.Width, image.Height);
    }

    private static void AssertReleased(string path)
    {
        using var probe = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.True(probe.Length > 0);
    }
}
