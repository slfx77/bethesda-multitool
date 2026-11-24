using System.CommandLine;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Tests.Core.AssetBrowse;
using BethesdaMultitool.Tests.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Helpers;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

[Collection(SequentialIntegrationGroup.Name)]
public sealed class RedguardActorThumbnailsCommandTests
{
    // CORE-SPLIT: the command compiles into BethesdaMultitool.Core.dll, which never holds NpcNativeCapture12; the
    // native capture exists exactly when the Windows executable has registered its backend.
    private static bool HasNativeCapture => WindowsNativeCapture.Backend is not null;

    [Fact]
    public async Task MissingAuthoredPoseIsAnUnsupportedActorAndPortableRefusesBeforeOutput()
    {
        using var install = new RedguardWorldTestData.Install();
        install.Write("Redguard/WORLD.INI", []);
        install.Write("Redguard/ENGLISH.RTX", []);
        install.Write("Redguard/maps/TEST.RGM", RedguardActorPreviewTests.MapFixture());
        var output = Path.Combine(install.Root, "portraits");
        Assert.Equal(2, await Run(install.Root, output, "RAT (TEST)"));
        if (!HasNativeCapture)
        {
            Assert.False(Directory.Exists(output));
            return;
        }

        Assert.Empty(Directory.GetFiles(output, "*.png"));
        var lines = await File.ReadAllLinesAsync(Assert.Single(Directory.GetFiles(output, "*.jsonl")),
            TestContext.Current.CancellationToken);
        using var batch = JsonDocument.Parse(lines[0]);
        Assert.Equal("Redguard", batch.RootElement.GetProperty("game").GetString());
        Assert.Equal("redguard-actor/rest-mesh-native", batch.RootElement.GetProperty("renderer").GetString());
        Assert.Equal(Path.Combine(install.Root, "Redguard"), batch.RootElement.GetProperty("installRoot").GetString());
        using var item = JsonDocument.Parse(lines[1]);
        Assert.Equal("actor", item.RootElement.GetProperty("kind").GetString());
        Assert.Equal("unsupported", item.RootElement.GetProperty("status").GetString());
        Assert.Contains("no RAGR group 0", item.RootElement.GetProperty("reason").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Category", TestCategories.BucketB)]
    public async Task IslandAvikWritesOneVisibleRestPortraitAndSkipsItByTheSameIdentity()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(HasNativeCapture, "The Redguard portrait requires the Windows D3D12 build.");
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard"));
        using var scratch = new RedguardWorldTestData.Install();
        var output = Path.Combine(scratch.Root, "portraits");
        Assert.Equal(0, await Run(root, output, "AVIK (ISLAND)"));
        var file = Assert.Single(Directory.GetFiles(output, "*.png"));
        using (var image = Image.Load<Rgba32>(file))
        {
            Assert.Equal((96, 96), (image.Width, image.Height));
            var first = image[0, 0];
            Assert.True(Enumerable.Range(0, image.Height).Any(y =>
                Enumerable.Range(0, image.Width).Any(x => image[x, y].A > 0 && image[x, y] != first)));
        }

        var firstReport = Assert.Single(Directory.GetFiles(output, "*.jsonl"));
        Assert.Equal(0, await Run(root, output, "AVIK (ISLAND)"));
        var secondReport = Assert.Single(Directory.GetFiles(output, "*.jsonl").Except([firstReport]));
        var lines = await File.ReadAllLinesAsync(secondReport, TestContext.Current.CancellationToken);
        using var item = JsonDocument.Parse(lines[1]);
        Assert.Equal(Path.GetFileName(file), item.RootElement.GetProperty("file").GetString());
        Assert.Equal("skipped-existing", item.RootElement.GetProperty("status").GetString());
    }

    private static async Task<int> Run(string install, string output, string filter)
    {
        var parsed = GenerateActorThumbnailsCommand.Create().Parse(
            [install, "--output", output, "--size", "96", "--filter", filter, "--limit", "1"]);
        Assert.Empty(parsed.Errors);
        return await parsed.InvokeAsync(cancellationToken: TestContext.Current.CancellationToken);
    }
}
