using System.CommandLine;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands;
using BethesdaMultitool.Tests.Core.Formats.Classic;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

public sealed class DaggerfallActorThumbnailsCommandTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("bmt-daggerfall-thumbnail-command-");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RatUsesItsPaletteAndAllThreeInstallPathsAddressTheSamePortrait(bool demo)
    {
        var steam = _temp.CreateSubdirectory("SteamDaggerfall");
        var install = steam.CreateSubdirectory(Path.Combine("DF", "DAGGER")).FullName;
        var data = demo ? DaggerfallCreatureFixture.WriteDemoRat(install) : DaggerfallCreatureFixture.WriteRat(install);
        var color = demo ? new Rgba32(20, 69, 255, 255) : new Rgba32(42, 161, 220, 255);
        var output = Path.Combine(_temp.FullName, "portraits");

        var file = await Run(steam.FullName, "written");
        using (var image = Image.Load<Rgba32>(Path.Combine(output, file)))
        {
            Assert.Equal((2, 2), (image.Width, image.Height));
            Assert.Equal(default(Rgba32), image[0, 0]);
            Assert.Equal(color, image[1, 0]);
            Assert.Equal(default(Rgba32), image[1, 1]);
        }
        Assert.Equal(file, await Run(install, "skipped-existing"));
        Assert.Equal(file, await Run(data, "skipped-existing"));
        Assert.Single(Directory.GetFiles(output, "*.png"));

        async Task<string> Run(string source, string expectedStatus)
        {
            string[] previous = Directory.Exists(output) ? Directory.GetFiles(output, "*.jsonl") : [];
            var parsed = GenerateActorThumbnailsCommand.Create().Parse(
                [source, "--output", output, "--filter", "Rat", "--limit", "1", "--size", "2"]);
            Assert.Empty(parsed.Errors);
            Assert.Equal(0, await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken));
            var report = Assert.Single(Directory.GetFiles(output, "*.jsonl").Except(previous));
            var lines = await File.ReadAllLinesAsync(report, TestContext.Current.CancellationToken);
            Assert.Equal(3, lines.Length);
            using var batch = JsonDocument.Parse(lines[0]);
            Assert.Equal("Daggerfall", batch.RootElement.GetProperty("game").GetString());
            Assert.Equal(install, batch.RootElement.GetProperty("installRoot").GetString());
            Assert.Equal(install, Assert.Single(batch.RootElement.GetProperty("sources").EnumerateArray()).GetString());
            Assert.Equal("daggerfall-creature/texture", batch.RootElement.GetProperty("renderer").GetString());
            Assert.Equal(2, batch.RootElement.GetProperty("recipeRevision").GetInt32());
            using var item = JsonDocument.Parse(lines[1]);
            Assert.Equal("0x1A000000", item.RootElement.GetProperty("formId").GetString());
            Assert.Equal("Rat", item.RootElement.GetProperty("name").GetString());
            Assert.Equal("creature", item.RootElement.GetProperty("kind").GetString());
            Assert.Equal(expectedStatus, item.RootElement.GetProperty("status").GetString());
            return item.RootElement.GetProperty("file").GetString()!;
        }
    }

    public void Dispose() => _temp.Delete(recursive: true);
}
