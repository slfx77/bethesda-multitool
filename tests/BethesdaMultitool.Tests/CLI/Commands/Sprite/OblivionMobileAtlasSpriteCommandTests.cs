using BethesdaMultitool.CLI.Commands.Sprite;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Core.Media.Sprite;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Sprite;

/// <summary>
///     <c>sprite render</c> and <c>sprite info</c> on an Oblivion mobile <c>.cml</c> atlas, loose and inside a JAR. Every
///     expected value is derived by hand from <see cref="OblivionMobileAtlasFixture" /> (design section 5.1); the console
///     lines follow <c>SpriteCommand.cs</c> (two spaces before the size, offsets as (x,y)).
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class OblivionMobileAtlasSpriteCommandTests : IDisposable
{
    private static readonly byte[] NotAnAtlas = [0, 1];

    private static readonly string[] RenderedNames =
    [
        "fixture_e00_s000_id005_f00.png",
        "fixture_e00_s000_id005_f01.png",
        "fixture_e00_s001_id006_f00.png",
        "fixture_e01_s000_id007_f00.png",
        "fixture_e02.png"
    ];

    private static readonly string[] Details =
    [
        "entry 0, sprite id 5, frame 1 of 2, loop flag set; /s.png with 1 palette pair(s) applied",
        "entry 0, sprite id 5, frame 2 of 2, loop flag set, mirrored; /s.png with 1 palette pair(s) applied",
        "entry 0, sprite id 6, frame 1 of 1, reaches past the sheet's edge; /s.png with 1 palette pair(s) applied",
        "entry 1, sprite id 7, frame 1 of 1; /s.png as stored",
        "entry 2, whole image, id 9; /w.png as stored"
    ];

    /// <summary>The mirrored frame: box column 0 is sheet column 2 (B), column 1 sheet column 1 (A, recolored red).</summary>
    private static readonly byte[] MirroredFramePixels = [40, 50, 60, 255, 255, 0, 0, 255];

    /// <summary>The first frame's rectangle through entry 1, which has no pairs: A and B as stored.</summary>
    private static readonly byte[] PlainFramePixels = [10, 20, 30, 255, 40, 50, 60, 255];

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-cli-oblivion-atlas-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>
    ///     C1. A loose atlas renders its five frames from the sheets beside it, each file named by its label, the mirrored
    ///     frame flipped with its stored dx kept. Near miss: today's exit 1 with the Arena error.
    /// </summary>
    [Fact]
    public async Task LooseAtlas_RendersItsFramesFromTheSheetsBesideIt()
    {
        OblivionMobileAtlasFixture.WriteFolder(_root, OblivionMobileAtlasFixture.Files());
        var output = Path.Combine(_root, "out");

        var (exit, text) = await SemanticTes3CommandInvoker.InvokeAsync(SpriteCommand.Create(),
            ["render", Path.Combine(_root, OblivionMobileAtlasFixture.AtlasName), "-o", output],
            TestContext.Current.CancellationToken);

        Assert.Equal(0, exit);
        Assert.Equal(RenderedNames,
            new DirectoryInfo(output).GetFiles("*.png").Select(static file => file.Name).Order(StringComparer.Ordinal));
        var mirrored = PngImageDecoder.Decode(await File.ReadAllBytesAsync(
            Path.Combine(output, "fixture_e00_s000_id005_f01.png"), TestContext.Current.CancellationToken));
        Assert.Equal(MirroredFramePixels, mirrored.Pixels);
        Assert.Contains(
            "Wrote 5 frame(s) (OblivionMobile; palette: embedded (PNG sheets; palette pairs applied to 1 of 3 entries))",
            text, StringComparison.Ordinal);
        Assert.Contains("fixture_e00_s000_id005_f01.png  2x1 @ (2,0)", text, StringComparison.Ordinal);
        Assert.Contains("fixture_e02.png  1x1 @ (3,-4)", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     C2. A JAR entry reads its sheets from the same JAR. Near miss: sheets looked up beside the JAR (the folder holds
    ///     only the JAR) fail with "Error: 'fixture.cml' entry 0 names the sheet '/s.png', which is not in this source."
    /// </summary>
    [Fact]
    public async Task JarEntry_ReadsTheSheetsFromTheSameJar()
    {
        var jar = Path.Combine(_root, "game.jar");
        OblivionMobileAtlasFixture.WriteJar(jar, OblivionMobileAtlasFixture.Files());
        var output = Path.Combine(_root, "out");

        var (exit, _) = await SemanticTes3CommandInvoker.InvokeAsync(SpriteCommand.Create(),
            ["render", jar, "-e", OblivionMobileAtlasFixture.AtlasName, "-o", output],
            TestContext.Current.CancellationToken);

        Assert.Equal(0, exit);
        Assert.Equal(RenderedNames.Length, Directory.GetFiles(output, "*.png").Length);
        var plain = PngImageDecoder.Decode(await File.ReadAllBytesAsync(
            Path.Combine(output, "fixture_e01_s000_id007_f00.png"), TestContext.Current.CancellationToken));
        Assert.Equal(PlainFramePixels, plain.Pixels);
    }

    /// <summary>
    ///     C3. <c>sprite info</c> lists every frame with its entry, sprite and flags, and the atlas summary. Near miss:
    ///     today's Arena error.
    /// </summary>
    [Fact]
    public async Task Info_ListsEveryFrameWithItsEntrySpriteAndFlags()
    {
        OblivionMobileAtlasFixture.WriteFolder(_root, OblivionMobileAtlasFixture.Files());

        var (exit, text) = await SemanticTes3CommandInvoker.InvokeAsync(SpriteCommand.Create(),
            ["info", Path.Combine(_root, OblivionMobileAtlasFixture.AtlasName)], TestContext.Current.CancellationToken);

        Assert.Equal(0, exit);
        Assert.Contains("5 frame(s) (OblivionMobile)", text, StringComparison.Ordinal);
        Assert.Contains("Oblivion mobile atlas: 3 image entr(ies), 3 sprite(s), 5 frame(s) cut", text,
            StringComparison.Ordinal);
        Assert.All(Details, detail => Assert.Contains(detail, text, StringComparison.Ordinal));
        Assert.Contains("e02", text, StringComparison.Ordinal);
        Assert.Contains("(3,-4)", text, StringComparison.Ordinal);
    }

    /// <summary>
    ///     C4. Bytes that are no atlas fail with the atlas reader's message and write nothing. Near miss: the Arena
    ///     message ("'.cml' is not a supported Arena sprite format ...").
    /// </summary>
    [Fact]
    public async Task NotAnAtlas_FailsWithTheReadersMessage()
    {
        var path = Path.Combine(_root, "bad.cml");
        await File.WriteAllBytesAsync(path, NotAnAtlas, TestContext.Current.CancellationToken);
        var output = Path.Combine(_root, "out");

        var (exit, text) = await SemanticTes3CommandInvoker.InvokeAsync(SpriteCommand.Create(),
            ["render", path, "-o", output], TestContext.Current.CancellationToken);

        Assert.Equal(1, exit);
        Assert.Contains("'bad.cml': an image entry's name length would be read at byte 2, past the 2-byte file.", text,
            StringComparison.Ordinal);
        Assert.False(Directory.Exists(output));
    }

    /// <summary>
    ///     C5. A missing sheet fails the whole render and names the entry and the sheet; nothing is written (the decode
    ///     fails before <c>RenderAsync</c> creates the folder). Near miss: four frames written and the fifth dropped.
    /// </summary>
    [Fact]
    public async Task MissingSheet_FailsAndNamesIt()
    {
        var files = OblivionMobileAtlasFixture.Files();
        Assert.True(files.Remove("w.png"));
        OblivionMobileAtlasFixture.WriteFolder(_root, files);
        var output = Path.Combine(_root, "out");

        var (exit, text) = await SemanticTes3CommandInvoker.InvokeAsync(SpriteCommand.Create(),
            ["render", Path.Combine(_root, OblivionMobileAtlasFixture.AtlasName), "-o", output],
            TestContext.Current.CancellationToken);

        Assert.Equal(1, exit);
        Assert.Contains("'fixture.cml' entry 2 names the sheet '/w.png', which is not in this source.", text,
            StringComparison.Ordinal);
        Assert.False(Directory.Exists(output));
    }
}
