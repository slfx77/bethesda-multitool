using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Checks selection export's preservation and error behavior using synthetic loose assets.</summary>
public sealed class AssetExportServiceTests
{
    /// <summary>Identity-sensitive exports reject a readable payload from a different source layer.</summary>
    [Fact]
    public async Task DoesNotRelabelPayloadFromDifferentProvenance()
    {
        var root = Path.Combine(Path.GetTempPath(), "asset-export-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            await File.WriteAllTextAsync(Path.Combine(root, "voice.ogg"), "payload", TestContext.Current.CancellationToken);
            using var source = new LooseFileSystem(root);
            var output = Path.Combine(root, "output");
            var results = await AssetExportService.ExportAsync(source, ["voice.ogg"], output, AssetExportMode.Original,
                expectedProvenance: new Dictionary<string, string> { ["voice.ogg"] = "another-archive.bsa" },
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.False(Assert.Single(results).Success);
            Assert.False(File.Exists(Path.Combine(output, "voice.ogg")));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>Duplicate selections are collapsed, relative paths survive, and missing items do not discard success.</summary>
    [Fact]
    public async Task PreservesPathsDeduplicatesAndContinuesAfterItemFailure()
    {
        var root = Path.Combine(Path.GetTempPath(), "asset-export-" + Guid.NewGuid().ToString("N"));
        try
        {
            var input = Path.Combine(root, "input");
            Directory.CreateDirectory(Path.Combine(input, "textures"));
            await File.WriteAllTextAsync(Path.Combine(input, "textures", "one.bin"), "payload", TestContext.Current.CancellationToken);
            using var source = new LooseFileSystem(input);
            var output = Path.Combine(root, "output");
            string[] selection = ["textures/one.bin", "textures\\one.bin", "missing.bin"];
            var results = await AssetExportService.ExportAsync(source, selection, output, AssetExportMode.Original,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(2, results.Count);
            Assert.True(results[0].Success);
            Assert.False(results[1].Success);
            Assert.Equal("payload", await File.ReadAllTextAsync(Path.Combine(output, "textures", "one.bin"), TestContext.Current.CancellationToken));
            Assert.Single(Directory.GetFiles(output, "*", SearchOption.AllDirectories));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>Input files and existing outputs remain intact unless a distinct output replacement is requested.</summary>
    [Fact]
    public async Task RefusesTraversalInputReplacementAndUnrequestedOverwrite()
    {
        var root = Path.Combine(Path.GetTempPath(), "asset-export-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            await File.WriteAllTextAsync(Path.Combine(root, "one.bin"), "source", TestContext.Current.CancellationToken);
            using var source = new LooseFileSystem(root);
            string[] selected = ["one.bin", "../escape.bin"];
            var results = await AssetExportService.ExportAsync(source, selected, root, AssetExportMode.Original,
                overwrite: true, cancellationToken: TestContext.Current.CancellationToken);
            Assert.All(results, result => Assert.False(result.Success));
            Assert.Equal("source", await File.ReadAllTextAsync(Path.Combine(root, "one.bin"), TestContext.Current.CancellationToken));
            var output = Path.Combine(root, "output");
            Directory.CreateDirectory(output);
            await File.WriteAllTextAsync(Path.Combine(output, "one.bin"), "existing", TestContext.Current.CancellationToken);
            var refused = await AssetExportService.ExportAsync(source, ["one.bin"], output, AssetExportMode.Original,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.False(Assert.Single(refused).Success);
            Assert.Equal("existing", await File.ReadAllTextAsync(Path.Combine(output, "one.bin"), TestContext.Current.CancellationToken));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>A corrupt DDX produces a per-item failure without publishing a broken DDS.</summary>
    [Fact]
    public async Task CorruptTextureDoesNotPublishOutput()
    {
        var root = Path.Combine(Path.GetTempPath(), "asset-export-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            await File.WriteAllTextAsync(Path.Combine(root, "bad.ddx"), "invalid", TestContext.Current.CancellationToken);
            using var source = new LooseFileSystem(root);
            var output = Path.Combine(root, "output");
            var results = await AssetExportService.ExportAsync(source, ["bad.ddx"], output, AssetExportMode.DdxToDds,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.False(Assert.Single(results).Success);
            Assert.False(File.Exists(Path.Combine(output, "bad.dds")));
        }
        finally { Directory.Delete(root, recursive: true); }
    }
}
