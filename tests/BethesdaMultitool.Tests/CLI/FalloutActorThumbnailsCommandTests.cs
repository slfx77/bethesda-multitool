using System.Buffers.Binary;
using System.CommandLine;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Games;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Exercises the portable thumbnail command against installed Fallout prototype and sprite layouts.</summary>
public sealed class FalloutActorThumbnailsCommandTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bmt-fallout-thumbnail-command-");
    private string Install => Path.Combine(_root.FullName, "game");
    private string Output => Path.Combine(_root.FullName, "portraits");

    [Theory]
    [InlineData(BethesdaGame.Fallout1)]
    [InlineData(BethesdaGame.Fallout2)]
    public async Task InstallMarkersSelectTheGameAndPublishTheFilteredCenteredSprite(BethesdaGame game)
    {
        CreateInstall(game);
        var report = await InvokeForReportAsync(0, "--filter", "rAt", "--limit", "1");

        Assert.Equal(3, report.Length);
        var header = report[0];
        Assert.Equal("batch", header.GetProperty("type").GetString());
        Assert.Equal(game.ToString(), header.GetProperty("game").GetString());
        Assert.Equal(Install, header.GetProperty("installRoot").GetString());
        Assert.Equal(Install, Assert.Single(header.GetProperty("sources").EnumerateArray()).GetString());
        Assert.Equal("fallout-critter/frm", header.GetProperty("renderer").GetString());
        Assert.Equal(2, header.GetProperty("recipeRevision").GetInt32());
        Assert.Equal(1, header.GetProperty("selected").GetInt32());

        var item = report[1];
        Assert.Equal("0x51000003", item.GetProperty("formId").GetString());
        Assert.Equal("Rat", item.GetProperty("name").GetString());
        Assert.Equal("creature", item.GetProperty("kind").GetString());
        Assert.Equal("written", item.GetProperty("status").GetString());
        Assert.Equal("rendered", item.GetProperty("pixelOrigin").GetString());
        var path = Assert.Single(Directory.GetFiles(Output, "*.png"));
        Assert.Equal(Path.GetFileName(path), item.GetProperty("file").GetString());
        Assert.Equal(1, report[^1].GetProperty("written").GetInt32());
        Assert.Equal(0, report[^1].GetProperty("exitCode").GetInt32());
        AssertPortrait(path, new Rgba32(255, 0, 0, 255));
    }

    [Fact]
    public async Task ExistingPortraitIsSkippedUntilForceReadsTheChangedGamePalette()
    {
        var data = CreateInstall(BethesdaGame.Fallout2);
        string[] selection = ["--filter", "Rat", "--limit", "1"];
        await InvokeForReportAsync(0, selection);
        var path = Assert.Single(Directory.GetFiles(Output, "*.png"));
        WritePalette(data, blue: true);

        var skipped = await InvokeForReportAsync(0, selection);
        Assert.Equal("skipped-existing", skipped[1].GetProperty("status").GetString());
        Assert.Equal(1, skipped[^1].GetProperty("skipped").GetInt32());
        AssertPortrait(path, new Rgba32(255, 0, 0, 255));

        var replaced = await InvokeForReportAsync(0, [.. selection, "--force"]);
        Assert.Equal("written", replaced[1].GetProperty("status").GetString());
        Assert.Equal(Path.GetFileName(path), replaced[1].GetProperty("file").GetString());
        Assert.Equal(1, replaced[^1].GetProperty("written").GetInt32());
        AssertPortrait(path, new Rgba32(0, 0, 255, 255));
    }

    [Fact]
    public async Task MissingSpriteIsReportedAlongsideTheSuccessfullyDrawnActor()
    {
        CreateInstall(BethesdaGame.Fallout1);
        var report = await InvokeForReportAsync(2, "--filter", "rat");
        Assert.Equal(4, report.Length);
        Assert.Equal("written", report[1].GetProperty("status").GetString());
        var missing = report[2];
        Assert.Equal("Tunnel Rat", missing.GetProperty("name").GetString());
        Assert.Equal("unsupported", missing.GetProperty("status").GetString());
        Assert.False(string.IsNullOrWhiteSpace(missing.GetProperty("reason").GetString()));
        Assert.Equal(JsonValueKind.Null, missing.GetProperty("pixelOrigin").ValueKind);
        Assert.False(File.Exists(Path.Combine(Output, missing.GetProperty("file").GetString()!)));
        Assert.Single(Directory.GetFiles(Output, "*.png"));
        Assert.Equal(2, report[^1].GetProperty("processed").GetInt32());
        Assert.Equal(1, report[^1].GetProperty("written").GetInt32());
        Assert.Equal(1, report[^1].GetProperty("unsupported").GetInt32());
        Assert.Equal(2, report[^1].GetProperty("exitCode").GetInt32());
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout1)]
    [InlineData(BethesdaGame.Fallout2)]
    public async Task PluginLoadOrderIsRejectedBeforeTheOutputDirectoryIsCreated(BethesdaGame game)
    {
        CreateInstall(game);
        Assert.Equal(2, await InvokeAsync("--load-order", "Optional.esp"));
        Assert.False(Directory.Exists(Output));
    }

    private async Task<JsonElement[]> InvokeForReportAsync(int expectedExit, params string[] arguments)
    {
        string[] previous = Directory.Exists(Output) ? Directory.GetFiles(Output, "*.jsonl") : [];
        Assert.Equal(expectedExit, await InvokeAsync(arguments));
        var path = Assert.Single(Directory.GetFiles(Output, "*.jsonl").Except(previous));
        var lines = await File.ReadAllLinesAsync(path, TestContext.Current.CancellationToken);
        return lines.Select(line =>
        {
            using var document = JsonDocument.Parse(line);
            return document.RootElement.Clone();
        }).ToArray();
    }

    private Task<int> InvokeAsync(params string[] arguments)
    {
        var parsed = GenerateActorThumbnailsCommand.Create().Parse([Install, "--output", Output, "--size", "8", .. arguments]);
        Assert.Empty(parsed.Errors);
        return parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken);
    }

    private DirectoryInfo CreateInstall(BethesdaGame game)
    {
        var install = Directory.CreateDirectory(Install);
        var original = game == BethesdaGame.Fallout1;
        // These three names identify the install. All prototype, art and message content is in the loose tree.
        string[] markers = original ? ["MASTER.DAT", "CRITTER.DAT", "FALLOUTW.EXE"] : ["master.dat", "critter.dat", "fallout2.cfg"];
        foreach (var marker in markers) File.WriteAllBytes(Path.Combine(Install, marker), []);
        var data = install.CreateSubdirectory(GameProfiles.For(game).ClassicLooseRoot);
        var pro = data.CreateSubdirectory("PROTO/CRITTERS");
        File.WriteAllText(Path.Combine(pro.FullName, "CRITTERS.LST"), "00000007.pro\n00000008.pro\n00000009.pro\n");
        WritePrototype("00000007.pro", 1, 100, 1);
        WritePrototype("00000008.pro", 2, 200, 1);
        WritePrototype("00000009.pro", 3, 300, 2);
        var messages = data.CreateSubdirectory("TEXT/ENGLISH/GAME");
        File.WriteAllText(Path.Combine(messages.FullName, "PRO_CRIT.MSG"), "{100}{}{Ant}\n{200}{}{Tunnel Rat}\n{300}{}{Rat}\n");
        var art = data.CreateSubdirectory("ART/CRITTERS");
        File.WriteAllText(Path.Combine(art.FullName, "CRITTERS.LST"), original ? "reserv\nmissing\nrat\n" : "reserv\nmissing\nrat,21,1\n");
        File.WriteAllBytes(Path.Combine(art.FullName, original ? "rataa.frm" : "rataa.fr0"), Portrait());
        WritePalette(data, blue: false);
        return data;

        void WritePrototype(string name, uint listIndex, uint textId, uint artIndex)
        {
            var prototype = new byte[original ? 412 : 416];
            BinaryPrimitives.WriteUInt32BigEndian(prototype, 0x01000000u | listIndex);
            BinaryPrimitives.WriteUInt32BigEndian(prototype.AsSpan(4), textId);
            BinaryPrimitives.WriteUInt32BigEndian(prototype.AsSpan(8), 0x01000000u | artIndex);
            File.WriteAllBytes(Path.Combine(pro.FullName, name), prototype);
        }
    }

    private static void WritePalette(DirectoryInfo data, bool blue)
    {
        var palette = new byte[768];
        palette[blue ? 5 : 3] = 63;
        palette[7] = 63;
        File.WriteAllBytes(Path.Combine(data.FullName, "COLOR.PAL"), palette);
    }

    private static byte[] Portrait()
    {
        byte[] pixels = [1, 0, 2, 0, 2, 1];
        var frameLength = FalloutFrmFile.FrameHeaderLength + pixels.Length;
        var bytes = new byte[FalloutFrmFile.HeaderLength + frameLength];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, FalloutFrmFile.RetailVersion);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(8), 1);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(FalloutFrmFile.FrameAreaSizePosition), (uint)frameLength);
        var frame = bytes.AsSpan(FalloutFrmFile.HeaderLength);
        BinaryPrimitives.WriteUInt16BigEndian(frame, 3);
        BinaryPrimitives.WriteUInt16BigEndian(frame[2..], 2);
        BinaryPrimitives.WriteUInt32BigEndian(frame[4..], (uint)pixels.Length);
        pixels.CopyTo(frame[FalloutFrmFile.FrameHeaderLength..]);
        return bytes;
    }

    private static void AssertPortrait(string path, Rgba32 firstColor)
    {
        // The 8 px cell admits a whole 2x enlargement, leaving one column and two rows on each side.
        string[] expected = ["........", "........", ".AA..GG.", ".AA..GG.", "...GGAA.", "...GGAA.", "........", "........"];
        using var image = Image.Load<Rgba32>(path);
        Assert.Equal((8, 8), (image.Width, image.Height));
        for (var y = 0; y < image.Height; y++)
        for (var x = 0; x < image.Width; x++)
        {
            var color = expected[y][x] switch { 'A' => firstColor, 'G' => new Rgba32(0, 255, 0, 255), _ => default };
            Assert.Equal(color, image[x, y]);
        }
    }

    public void Dispose() => _root.Delete(recursive: true);
}
