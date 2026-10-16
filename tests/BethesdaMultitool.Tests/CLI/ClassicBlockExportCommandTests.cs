using BethesdaMultitool.CLI.Commands.Classic;
using BethesdaMultitool.CLI.Rendering.Map;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>classic block export</c> on a Daggerfall RMB block, parsed and run as the CLI runs it
///     (<see cref="ClassicCommand.Create" />) against a recording console: the automap PNG in FALL.EXE's own town automap
///     colors through the PAL.RAW beside BLOCKS.BSA by default, the diagnostic hues with <c>--colors diagnostic</c>, and
///     the hues, with the reason printed, when PAL.RAW is missing or unreadable. The block is TESTAA00.RMB, whose automap
///     holds a tavern (code 16) at (2, 1), a house (code 2) at (5, 1), the scenery code 251 at (7, 3) and code 117 at
///     (9, 3), code 0 everywhere else. The install holds BLOCKS.BSA and the test PAL.RAW
///     (<see cref="DaggerfallWorldTestData.PalRaw" />) in ARENA2 and no ARCH3D.BSA, so no GLB is written. Every run uses
///     <c>--scale 2</c>: automap pixel (x, y) covers image pixels 2x to 2x + 1 and 2y to 2y + 1.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class ClassicBlockExportCommandTests
{
    /// <summary>The block's name; its stem names every PNG.</summary>
    private const string BlockName = "TESTAA00.RMB";

    /// <summary>The automap PNG the export writes.</summary>
    private const string AutomapFileName = "TESTAA00_automap.png";

    /// <summary>Code 0's diagnostic dark gray.</summary>
    private static readonly (byte R, byte G, byte B, byte A) EmptyHue = (16, 16, 16, 255);

    /// <summary>
    ///     By default the automap is drawn in the game's colors: the tavern in PAL.RAW entry 0xC7, the house in 0x4D, code
    ///     117 in the sky entry 3, the scenery code 251 and code 0 transparent (near misses: the tavern's hue per code, and
    ///     code 0's opaque dark gray), and the run says what it drew through.
    /// </summary>
    [Fact]
    public async Task Defaults_DrawTheGamesColorsThroughPalRaw()
    {
        using var install = BlockInstall(DaggerfallWorldTestData.PalRaw());

        var (exitCode, text) = await ExportAsync(install);

        Assert.Equal(0, exitCode);
        var image = await AutomapAsync(install);
        Assert.Equal((128, 128), (image.Width, image.Height));
        Assert.Equal(Opaque(DaggerfallWorldTestData.PalRawColor(0xC7)), Pixel(image, 5, 3));
        Assert.Equal(Opaque(DaggerfallWorldTestData.PalRawColor(0x4D)), Pixel(image, 10, 2));
        Assert.Equal(Opaque(DaggerfallWorldTestData.PalRawColor(3)), Pixel(image, 18, 6));
        Assert.Equal(0, Pixel(image, 14, 6).A);
        Assert.Equal(0, Pixel(image, 0, 0).A);
        Assert.NotEqual(Opaque(DaggerfallBlockRenderer.DiagnosticColor(16)), Pixel(image, 5, 3));
        Assert.Contains("Automap: FALL.EXE's town automap colors through PAL.RAW", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     <c>--colors diagnostic</c> draws the hues per code: the tavern and the scenery code 251 in their hues, code 0
    ///     dark gray and opaque.
    /// </summary>
    [Fact]
    public async Task DiagnosticColors_DrawTheHuesPerCode()
    {
        using var install = BlockInstall(DaggerfallWorldTestData.PalRaw());

        var (exitCode, text) = await ExportAsync(install, "--colors", "diagnostic");

        Assert.Equal(0, exitCode);
        var image = await AutomapAsync(install);
        Assert.Equal(Opaque(DaggerfallBlockRenderer.DiagnosticColor(16)), Pixel(image, 5, 3));
        Assert.Equal(Opaque(DaggerfallBlockRenderer.DiagnosticColor(251)), Pixel(image, 14, 6));
        Assert.Equal(EmptyHue, Pixel(image, 0, 0));
        Assert.Contains("Automap: diagnostic hues per code (--colors diagnostic)", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Without a readable PAL.RAW (absent, or 767 bytes, not a 6-bit palette) the default draws the hues and prints
    ///     why; the export still succeeds.
    /// </summary>
    [Theory]
    [InlineData(false, "no PAL.RAW beside BLOCKS.BSA in ")]
    [InlineData(true, "PAL.RAW does not read: ")]
    public async Task UnreadablePalRaw_FallsBackToTheHues_AndSaysWhy(bool present, string reason)
    {
        using var install = BlockInstall(present ? new byte[767] : null);

        var (exitCode, text) = await ExportAsync(install);

        Assert.Equal(0, exitCode);
        var image = await AutomapAsync(install);
        Assert.Equal(Opaque(DaggerfallBlockRenderer.DiagnosticColor(16)), Pixel(image, 5, 3));
        Assert.Equal(EmptyHue, Pixel(image, 0, 0));
        Assert.Contains("Automap in diagnostic hues per code: " + reason, text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Runs <c>classic block export &lt;ARENA2&gt; -e TESTAA00.RMB -o &lt;output&gt; --scale 2</c> with the given
    ///     further arguments.
    /// </summary>
    private static Task<(int ExitCode, string Output)> ExportAsync(DaggerfallWorldTestData.Install install,
        params string[] options)
    {
        return SemanticTes3CommandInvoker.InvokeAsync(ClassicCommand.Create(),
            ["block", "export", install.Arena2, "-e", BlockName, "-o", Output(install), "--scale", "2", .. options],
            TestContext.Current.CancellationToken);
    }

    /// <summary>An install holding ARENA2\BLOCKS.BSA (TESTAA00.RMB alone) and, unless null, ARENA2\PAL.RAW.</summary>
    private static DaggerfallWorldTestData.Install BlockInstall(byte[]? palRaw)
    {
        var install = new DaggerfallWorldTestData.Install();
        using var fixture = new ClassicContainerFixture();
        install.Write("ARENA2/" + DaggerfallBlocksFile.FileName,
            File.ReadAllBytes(fixture.WriteNamedBsa((BlockName, Block(), false))));
        if (palRaw is not null)
        {
            install.Write("ARENA2/" + DaggerfallPalRaw.FileName, palRaw);
        }

        return install;
    }

    /// <summary>TESTAA00.RMB (see the type remarks).</summary>
    private static byte[] Block()
    {
        var block = new DaggerfallTestRmbBuilder { Name = BlockName };
        block.SetAutomap(2, 1, 16).SetAutomap(5, 1, 2).SetAutomap(7, 3, 251).SetAutomap(9, 3, 117);
        return block.Build();
    }

    /// <summary>The output directory, inside the install's temporary root.</summary>
    private static string Output(DaggerfallWorldTestData.Install install)
    {
        return Path.Combine(install.Root, "output");
    }

    /// <summary>The automap PNG a run wrote, decoded.</summary>
    private static async Task<DecodedTexture> AutomapAsync(DaggerfallWorldTestData.Install install)
    {
        return PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(Output(install), AutomapFileName),
            TestContext.Current.CancellationToken));
    }

    private static (byte R, byte G, byte B, byte A) Opaque((byte R, byte G, byte B) color)
    {
        return (color.R, color.G, color.B, 255);
    }

    private static (byte R, byte G, byte B, byte A) Pixel(DecodedTexture image, int x, int y)
    {
        var offset = (y * image.Width + x) * 4;
        var pixels = image.Pixels;
        return (pixels[offset], pixels[offset + 1], pixels[offset + 2], pixels[offset + 3]);
    }
}
