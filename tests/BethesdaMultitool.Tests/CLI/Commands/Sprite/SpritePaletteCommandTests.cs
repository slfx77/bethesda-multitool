using BethesdaMultitool.CLI.Commands.Sprite;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Tests.Core.Formats.Arena;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Sprite;

/// <summary>The existing --palette route accepts embedded IMG/MNU sources and keeps embedded-art precedence.</summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class SpritePaletteCommandTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-cli-palette-").FullName;
    public void Dispose() => Directory.Delete(_root, recursive: true);
    private string Write(string name, byte[] bytes)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExplicitMnuSource_ColoursLooseAndArchiveSprites(bool archived)
    {
        var image = ArenaPaletteFixture.Image();
        var input = archived ? Write("GLOBAL.BSA", ArenaPaletteFixture.Archive(("NOAK1.IMG", image))) : Write("NOAK1.IMG", image);
        var palette = Write("TAMRIEL.MNU", ArenaPaletteFixture.Image(green6: 63, embedded: true));
        var output = Path.Combine(_root, "out");
        string[] args = ["render", input, "--game", "arena", "--palette", palette, "-o", output,
            .. archived ? new[] { "--entry", "NOAK1.IMG" } : Array.Empty<string>()];
        var (exit, text) = await SemanticTes3CommandInvoker.InvokeAsync(SpriteCommand.Create(), args, TestContext.Current.CancellationToken);
        Assert.Equal(0, exit);
        var png = PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(output, "NOAK1.png"), TestContext.Current.CancellationToken));
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, png.Pixels.AsSpan(4, 4).ToArray());
        Assert.Contains("TAMRIEL.MNU", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExplicitPalette_OverridesEveryStaffFrame()
    {
        var input = Write("STAFDUNG.CIF", ArenaPaletteFixture.Cif(8));
        var palette = Write("LOGBOOK.IMG", ArenaPaletteFixture.Image(blue6: 63, embedded: true));
        var output = Path.Combine(_root, "out");
        var (exit, _) = await SemanticTes3CommandInvoker.InvokeAsync(SpriteCommand.Create(),
            ["render", input, "--game", "arena", "--palette", palette, "-o", output], TestContext.Current.CancellationToken);
        Assert.Equal(0, exit);
        Assert.Equal(8, Directory.GetFiles(output, "*.png").Length);
        for (var i = 0; i < 8; i++)
        {
            var png = PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(output, $"STAFDUNG_f{i:D2}.png"), TestContext.Current.CancellationToken));
            Assert.Equal(new byte[] { 0, 0, 255, 255 }, png.Pixels.AsSpan(4, 4).ToArray());
        }
    }

    [Fact]
    public async Task AutomaticStaffRoute_WritesEightDifferentlyColouredPngsAndNamesTheirSources()
    {
        string[] provinces = ["HIGHROCK.IMG", "HAMERFEL.IMG", "SKYRIM.IMG", "MOROWIND.IMG", "SUMERSET.IMG", "VALNWOOD.IMG", "ELSWEYR.IMG", "BLAKMRSH.IMG"];
        var input = Write("STAFDUNG.CIF", ArenaPaletteFixture.Cif(8));
        for (var i = 0; i < provinces.Length; i++) Write(provinces[i], ArenaPaletteFixture.Image((byte)(i + 1), embedded: true));
        var output = Path.Combine(_root, "out");
        var (exit, text) = await SemanticTes3CommandInvoker.InvokeAsync(SpriteCommand.Create(),
            ["render", input, "--game", "arena", "-o", output], TestContext.Current.CancellationToken);
        Assert.Equal(0, exit);
        Assert.Equal(8, Directory.GetFiles(output, "*.png").Length);
        for (var i = 0; i < 8; i++)
        {
            var png = PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(output, $"STAFDUNG_f{i:D2}.png"), TestContext.Current.CancellationToken));
            Assert.Equal(new byte[] { (byte)((i + 1) * 4), 0, 0, 255 }, png.Pixels.AsSpan(4, 4).ToArray());
            Assert.Contains(provinces[i], text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task PaletteSourceWithoutEmbeddedPalette_ReturnsFailureAndWritesNothing()
    {
        var input = Write("NOAK1.IMG", ArenaPaletteFixture.Image());
        var palette = Write("TAMRIEL.MNU", ArenaPaletteFixture.Image());
        Write("PAL.COL", ArenaPaletteFixture.Col(255));
        var output = Path.Combine(_root, "out");
        var (exit, text) = await SemanticTes3CommandInvoker.InvokeAsync(SpriteCommand.Create(),
            ["render", input, "--game", "arena", "--palette", palette, "-o", output], TestContext.Current.CancellationToken);
        Assert.Equal(1, exit);
        Assert.Contains("without an embedded palette", text, StringComparison.Ordinal);
        Assert.False(Directory.Exists(output));
    }

    [Fact]
    public async Task EmbeddedArt_StillWinsOverExplicitPalette()
    {
        var input = Write("ART.IMG", ArenaPaletteFixture.Image(blue6: 63, embedded: true));
        var palette = Write("OTHER.COL", ArenaPaletteFixture.Col(255));
        var output = Path.Combine(_root, "out");
        var (exit, text) = await SemanticTes3CommandInvoker.InvokeAsync(SpriteCommand.Create(),
            ["render", input, "--game", "arena", "--palette", palette, "-o", output], TestContext.Current.CancellationToken);
        Assert.Equal(0, exit);
        var png = PngImageDecoder.Decode(await File.ReadAllBytesAsync(Path.Combine(output, "ART.png"), TestContext.Current.CancellationToken));
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, png.Pixels.AsSpan(4, 4).ToArray());
        Assert.Contains("palette: embedded", text, StringComparison.Ordinal);
    }
}
