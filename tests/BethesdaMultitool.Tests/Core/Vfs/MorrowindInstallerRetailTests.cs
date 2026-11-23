using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Assets;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Vfs;

/// <summary>Ordinary Assets openings of original media; no installed tree or extracted master is created.</summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class MorrowindInstallerRetailTests
{
    [Theory]
    [InlineData("The Elder Scrolls III - Morrowind (2002-4-26, PC - Final)")]
    [InlineData("The Elder Scrolls III - Tribunal (2002-10-30, PC - Final)")]
    public async Task OriginalInstallerExposesReadableNestedMeshAndTexture(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = RealAssetPaths.SampleFile($@"Builds\{build}\data1.hdr");
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage(build));
        var plan = ExploreSourcePlanner.Create(path, TestContext.Current.CancellationToken);
        Assert.Null(plan.AnalysisPath);
        await using var source = BethesdaBrowseSource.Open(plan);
        var entries = source.Session.FileSystem.EnumerateFiles().ToArray();
        var mesh = entries.First(entry => entry.Path.EndsWith(".nif", StringComparison.OrdinalIgnoreCase) &&
                                          entry.Size <= 4 * 1024 * 1024 && entry.Source.Contains('!'));
        var texture = entries.First(entry => entry.Path.EndsWith(".dds", StringComparison.OrdinalIgnoreCase) &&
                                             entry.Size <= 4 * 1024 * 1024 && entry.Source.Contains('!'));
        using var meshStream = await source.OpenReadAsync(new AssetReference(source.Id, mesh.Path),
            TestContext.Current.CancellationToken);
        using var textureStream = await source.OpenReadAsync(new AssetReference(source.Id, texture.Path),
            TestContext.Current.CancellationToken);
        var expectedMeshHead = "NetImmerse File Format,"u8.ToArray();
        var meshHead = new byte[expectedMeshHead.Length];
        meshStream.ReadExactly(meshHead);
        Assert.Equal(expectedMeshHead, meshHead);
        var textureHead = new byte[4];
        textureStream.ReadExactly(textureHead);
        Assert.Equal("DDS "u8.ToArray(), textureHead);
        Assert.Equal(mesh.Size, meshStream.Length);
        Assert.Equal(texture.Size, textureStream.Length);
        using var raw = ArchiveReader.Open(path);
        Assert.NotNull(raw.FindEntry("Data Files/Morrowind.esm"));
        Assert.NotNull(raw.FindEntry("Data Files/Morrowind.bsa"));
        Assert.Null(raw.FindEntry(mesh.Path));
    }
}
