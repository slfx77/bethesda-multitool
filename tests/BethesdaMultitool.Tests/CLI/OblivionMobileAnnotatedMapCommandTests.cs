using System.IO.Compression;
using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Worlds.OblivionMobile;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionMobileScriptBytes;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Real annotated-map commands over literal script placements, preserving default visibility and new-file publication.</summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class OblivionMobileAnnotatedMapCommandTests : IDisposable
{
    private const string Alpha = "oblivion-mobile/level/alpha";
    private const string ImageName = "oblivion-mobile_level_alpha_annotated.png";

    /// <summary>LOADMAP, SETRESPAWN (64, 64), RET: the screen point is (0, 8).</summary>
    private static readonly byte[] _firstScript = Build(
        [Chunk(1, [.. LoadMap("/alpha.jtm", "/alpha.cml"), 0x47, 0x00, 0x40, 0x00, 0x40, 0x02])]);

    /// <summary>LOADMAP, SETRESPAWN (192, 192), RET: the screen point is (0, 24).</summary>
    private static readonly byte[] _secondScript = Build(
        [Chunk(1, [.. LoadMap("/alpha.jtm", "/alpha.cml"), 0x47, 0x00, 0xC0, 0x00, 0xC0, 0x02])]);

    private readonly string _work = Directory.CreateTempSubdirectory("bmt-oblivion-annotated-[map]-").FullName;
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_work, recursive: true);
    }

    /// <summary>
    ///     The sole placing script is drawn by default and an uppercase filename selects the same pixels. The original
    ///     alpha art spans (-32, -8) through (48, 40); the 16-pixel margin puts screen point (0, 8) at pixel (48, 32).
    /// </summary>
    /// <returns>The command exports and PNG assertions.</returns>
    [Fact]
    public async Task SingleScript_DefaultDrawsMarkerAndMatchesExplicitFilename()
    {
        using var install = OblivionMobileWorldTestData.CreateDirectory();
        var control = await ExportImageAsync(install.Root, "control");
        await File.WriteAllBytesAsync(Path.Combine(install.Root, "alpha_start.scr"), _firstScript, Token);

        var visible = await ExportImageAsync(install.Root, "default");
        var selected = await ExportImageAsync(install.Root, "selected", "ALPHA_START.SCR");

        Assert.Equal((112, 80), (visible.Width, visible.Height));
        Assert.Equal((112, 80), (control.Width, control.Height));
        Assert.Equal((20, 160, 20, 255), Pixel(control, 48, 32));
        Assert.NotEqual(Pixel(control, 48, 32), Pixel(visible, 48, 32));
        Assert.Equal(visible.Pixels, selected.Pixels);
        Assert.Equal(Pixel(control, 48, 48), Pixel(visible, 48, 48));
        AssertReleased(Path.Combine(install.Root, "alpha_start.scr"));
    }

    /// <summary>
    ///     Two placing scripts are both hidden by default; selecting a stem draws only that script's respawn point.
    ///     The two centers at screen (0, 8) and (0, 24) are separated by 16 pixels and lie inside the unchanged art bounds.
    /// </summary>
    /// <returns>The command exports and independent center-pixel comparisons.</returns>
    [Fact]
    public async Task AmbiguousScripts_DefaultHidesBothAndSelectionDrawsOnlyOne()
    {
        using var install = OblivionMobileWorldTestData.CreateDirectory();
        var control = await ExportImageAsync(install.Root, "control");
        await File.WriteAllBytesAsync(Path.Combine(install.Root, "alpha_a.scr"), _firstScript, Token);
        await File.WriteAllBytesAsync(Path.Combine(install.Root, "alpha_b.scr"), _secondScript, Token);

        var hidden = await ExportImageAsync(install.Root, "default");
        var first = await ExportImageAsync(install.Root, "first", "alpha_a");
        var second = await ExportImageAsync(install.Root, "second", "alpha_b.scr");

        Assert.Equal(control.Pixels, hidden.Pixels);
        Assert.NotEqual(Pixel(control, 48, 32), Pixel(first, 48, 32));
        Assert.Equal(Pixel(control, 48, 48), Pixel(first, 48, 48));
        Assert.Equal(Pixel(control, 48, 32), Pixel(second, 48, 32));
        Assert.NotEqual(Pixel(control, 48, 48), Pixel(second, 48, 48));
    }

    /// <summary>Annotated colors and script selection cannot silently fall through another game's existing map route.</summary>
    /// <param name="entry">The requested world entry, or null for the ordinary map route.</param>
    /// <param name="colors">The requested colors mode.</param>
    /// <param name="script">An optional script selector.</param>
    /// <returns>The command invocation and no-publication assertions.</returns>
    [Theory]
    [InlineData(null, "annotated", null)]
    [InlineData("travels/dungeon/1", "annotated", null)]
    [InlineData("shadowkey/zone/alpha", "annotated", null)]
    [InlineData("oblivion-psp/zone/alpha", "annotated", null)]
    [InlineData("daggerfall/location/0/1/exterior", "annotated", null)]
    [InlineData(Alpha, "textures", "alpha_start")]
    [InlineData(null, "textures", "alpha_start")]
    public async Task UnavailableRoutes_RefuseBeforeWriting(string? entry, string colors, string? script)
    {
        using var install = OblivionMobileWorldTestData.CreateDirectory();
        var (exitCode, output) = await RunAsync(install.Root, _work, entry, colors, script);

        Assert.True(exitCode == 1, output);
        Assert.Contains(colors == "annotated" ? "annotated" : "--script", output, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(_work));
    }

    /// <summary>A script must name a real placing layer of this level, not merely an existing or path-shaped file.</summary>
    /// <param name="script">An unknown name, the LOADMAP-only script, or a path-shaped selector.</param>
    /// <returns>The command refusal and no-publication assertions.</returns>
    [Theory]
    [InlineData("missing")]
    [InlineData("alpha.scr")]
    [InlineData("../alpha_start.scr")]
    public async Task UnknownOrNonplacingScript_RefusesBeforeWriting(string script)
    {
        using var install = OblivionMobileWorldTestData.CreateDirectory();
        await File.WriteAllBytesAsync(Path.Combine(install.Root, "alpha_start.scr"), _firstScript, Token);

        var (exitCode, output) = await RunAsync(install.Root, _work, Alpha, "annotated", script);

        Assert.True(exitCode == 1, output);
        Assert.Contains("script", output, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(Directory.GetFiles(_work));
    }

    /// <summary>Annotated export preserves the existing absence of scale and storey controls for this game.</summary>
    /// <param name="option">An unsupported map control.</param>
    /// <param name="value">Its argument.</param>
    /// <returns>The command refusal and no-publication assertions.</returns>
    [Theory]
    [InlineData("--scale", "1")]
    [InlineData("--storey", "0")]
    public async Task UnsupportedMapControls_RefuseBeforeWriting(string option, string value)
    {
        using var install = OblivionMobileWorldTestData.CreateDirectory();
        var (exitCode, output) = await RunAsync(install.Root, _work, Alpha, "annotated", null, option, value);

        Assert.True(exitCode == 1, output);
        Assert.Contains(option, output, StringComparison.Ordinal);
        Assert.Empty(Directory.GetFiles(_work));
    }

    /// <summary>An existing annotated destination survives intact and no raw output or staging file is published.</summary>
    /// <returns>The command invocation and destination-preservation assertions.</returns>
    [Fact]
    public async Task ExistingDestination_IsPreservedWithoutOtherFiles()
    {
        using var install = OblivionMobileWorldTestData.CreateDirectory();
        var path = Path.Combine(_work, ImageName);
        byte[] original = [5, 4, 3, 2, 1];
        await File.WriteAllBytesAsync(path, original, Token);

        var (exitCode, output) = await RunAsync(install.Root, _work, Alpha, "annotated", null);

        Assert.True(exitCode == 1, output);
        Assert.Contains("never overwritten", output, StringComparison.Ordinal);
        Assert.Equal(original, await File.ReadAllBytesAsync(path, Token));
        Assert.Equal(path, Assert.Single(Directory.GetFiles(_work)));
    }

    /// <summary>A canceled annotated export cannot create a destination or enter native PNG drawing.</summary>
    [Fact]
    public void CanceledExport_WritesNothing()
    {
        using var install = OblivionMobileWorldTestData.CreateDirectory();
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        Assert.Throws<OperationCanceledException>(() => OblivionMobileMapCommandSupport.Export(install.Root, Alpha,
            null, "annotated", null, _work, null, canceled.Token));

        Assert.Empty(Directory.GetFiles(_work));
    }

    /// <summary>Directory and JAR inputs produce the same annotated pixels and release the mounted JAR after export.</summary>
    /// <returns>The two exports and source-lease checks.</returns>
    [Fact]
    public async Task JarAndDirectory_HaveIdenticalAnnotatedPixelsAndReleaseSource()
    {
        using var install = OblivionMobileWorldTestData.CreateDirectory();
        await File.WriteAllBytesAsync(Path.Combine(install.Root, "alpha_start.scr"), _firstScript, Token);
        var jar = Path.Combine(_work, "install.jar");
        await ZipFile.CreateFromDirectoryAsync(install.Root, jar, CompressionLevel.Optimal,
            includeBaseDirectory: false, cancellationToken: Token);

        var directoryImage = await ExportImageAsync(install.Root, "directory");
        var jarImage = await ExportImageAsync(jar, "jar");

        Assert.Equal(directoryImage.Pixels, jarImage.Pixels);
        AssertReleased(jar);
    }

    /// <summary>Runs one real command, verifies its only output, and decodes the PNG.</summary>
    /// <param name="input">The synthetic directory or JAR.</param>
    /// <param name="directoryName">A distinct output subdirectory.</param>
    /// <param name="script">The optional script name.</param>
    /// <returns>The decoded annotated pixels.</returns>
    private async Task<DecodedTexture> ExportImageAsync(string input, string directoryName, string? script = null)
    {
        var destination = Path.Combine(_work, directoryName);
        var (exitCode, output) = await RunAsync(input, destination, Alpha, "annotated", script);
        Assert.True(exitCode == 0, output);
        var path = Assert.Single(Directory.GetFiles(destination));
        Assert.Equal(ImageName, Path.GetFileName(path));
        return PngImageDecoder.Decode(await File.ReadAllBytesAsync(path, Token));
    }

    /// <summary>Invokes the real map command with optional entry, script and control arguments.</summary>
    /// <param name="input">The synthetic install.</param>
    /// <param name="destination">The output directory.</param>
    /// <param name="entry">An optional exact world entry.</param>
    /// <param name="colors">The colors mode.</param>
    /// <param name="script">An optional script selector.</param>
    /// <param name="extra">Additional option tokens.</param>
    /// <returns>The command exit code and captured output.</returns>
    private static Task<(int ExitCode, string Output)> RunAsync(string input, string destination, string? entry,
        string colors, string? script, params string[] extra)
    {
        var arguments = new List<string> { "map", "export", input, "-o", destination, "--colors", colors };
        if (entry is not null)
        {
            arguments.AddRange(["--world-entry", entry]);
        }

        if (script is not null)
        {
            arguments.AddRange(["--script", script]);
        }

        arguments.AddRange(extra);
        return SemanticTes3CommandInvoker.InvokeAsync(ClassicCommand.Create(), arguments.ToArray(), Token);
    }

    /// <summary>Reads a literal output pixel without consulting the production coordinate or marker helpers.</summary>
    /// <param name="image">The decoded PNG.</param>
    /// <param name="x">The pixel column.</param>
    /// <param name="y">The pixel row.</param>
    /// <returns>The straight RGBA components.</returns>
    private static (int R, int G, int B, int A) Pixel(DecodedTexture image, int x, int y)
    {
        var offset = (y * image.Width + x) * 4;
        return (image.Pixels[offset], image.Pixels[offset + 1], image.Pixels[offset + 2], image.Pixels[offset + 3]);
    }

    /// <summary>Checks that the command left no source handle preventing exclusive access.</summary>
    /// <param name="path">The script or mounted JAR.</param>
    private static void AssertReleased(string path)
    {
        using var probe = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.True(probe.Length > 0);
    }
}
