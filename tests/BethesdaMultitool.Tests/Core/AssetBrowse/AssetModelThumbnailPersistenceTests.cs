// SPDX-License-Identifier: 0BSD
using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Exercises cross-open reuse and content invalidation through real optional stores and source selection.</summary>
public sealed class AssetModelThumbnailPersistenceTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-model-tiles-").FullName;
    private static readonly string PrimaryHash = Convert.ToHexStringLower(SHA256.HashData("model"u8));
    private static readonly DecodedImage Image = new(1, 1, new byte[] { 30, 60, 90, 200 });
    private static readonly Guid Code = new("a90db036-e4a0-43eb-baa0-f1ca8698da59");
    private CancellationToken Token => TestContext.Current.CancellationToken;
    private string Low => Directory.CreateDirectory(Path.Combine(_root, "low")).FullName;
    private string High => Directory.CreateDirectory(Path.Combine(_root, "high")).FullName;
    private AssetSourcePlan Plan => AssetSourcePlan.FromPaths([High, Low]);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void ReopenReturnsTheSamePixelsIncludingUntexturedModels()
    {
        var identity = Identity();
        Assert.True(Store().TryStore(identity, PrimaryHash, [], true, Image, Token));
        Assert.Equal(Image.Pixels.ToArray(), Store().TryLoad(identity, PrimaryHash, Plan, 1, Token)!.Pixels.ToArray());
    }

    [Theory]
    [InlineData("rewrite")]
    [InlineData("override")]
    [InlineData("delete")]
    [InlineData("missing-appears")]
    public void ChangedTextureOrLookupInvalidatesDespiteUnchangedMetadata(string change)
    {
        var path = Path.Combine(Low, "texture.dds");
        if (change != "missing-appears") File.WriteAllBytes(path, [1, 2, 3, 4]);
        var identity = Identity();
        using (var source = new AssetSelectionSession(Plan))
            Assert.True(Store().TryStore(identity, PrimaryHash, [source.Read("texture.dds").Receipt], true, Image, Token));
        Assert.NotNull(Store().TryLoad(identity, PrimaryHash, Plan, 1, Token));
        switch (change)
        {
            case "rewrite":
                var stamp = File.GetLastWriteTimeUtc(path);
                File.WriteAllBytes(path, [4, 3, 2, 1]);
                File.SetLastWriteTimeUtc(path, stamp);
                break;
            case "override": File.WriteAllBytes(Path.Combine(High, "texture.dds"), [4, 3, 2, 1]); break;
            case "delete": File.Delete(path); break;
            case "missing-appears": File.WriteAllBytes(path, [1, 2, 3, 4]); break;
        }
        Assert.Null(Store().TryLoad(identity, PrimaryHash, Plan, 1, Token));
    }

    [Fact]
    public void TimestampOnlyChangePreservesContentIdentity()
    {
        var path = Path.Combine(Low, "texture.dds");
        File.WriteAllBytes(path, [1, 2, 3, 4]);
        using (var source = new AssetSelectionSession(Plan))
            Assert.True(Store().TryStore(Identity(), PrimaryHash, [source.Read("texture.dds").Receipt], true, Image, Token));
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-20));
        Assert.NotNull(Store().TryLoad(Identity(), PrimaryHash, Plan, 1, Token));
    }

    [Fact]
    public void RecipeCodeOccurrenceAndPrimaryContentCannotAlias()
    {
        var prepared = Prepared();
        byte[] Key(string source = "archive.bsa", string path = "model.nif", string? hash = null,
            int extent = 1, double scale = 1, Guid? code = null) => AssetModelThumbnailPersistence.Identity(
                prepared, source, path, hash ?? PrimaryHash, extent, scale, code ?? Code)!;
        var identity = Key();
        Assert.True(Store().TryStore(identity, PrimaryHash, [], true, Image, Token));
        byte[][] changed = [Key(source: "other.bsa"), Key(path: "duplicate/model.nif"),
            Key(hash: new string('a', 64)), Key(extent: 2), Key(scale: 1.5), Key(code: Guid.Empty)];
        foreach (var key in changed)
        {
            Assert.False(identity.SequenceEqual(key));
            Assert.Null(Store().TryLoad(key, PrimaryHash, Plan, 1, Token));
        }
        Assert.Null(Store().TryLoad(identity, new string('b', 64), Plan, 1, Token));
        Assert.Null(Store().TryLoad(identity, PrimaryHash, Plan, 2, Token));
    }

    [Fact]
    public void ChangedCompanionPreparationCannotServeOldPixels()
    {
        var original = Identity();
        Assert.True(Store().TryStore(original, PrimaryHash, [], true, Image, Token));
        var prepared = Prepared() with { PreparationSha256 = new string('a', 64) };
        var changed = AssetModelThumbnailPersistence.Identity(prepared, "archive.bsa", "model.nif",
            PrimaryHash, 1, 1, Code)!;
        Assert.NotNull(Store().TryLoad(original, PrimaryHash, Plan, 1, Token));
        Assert.Null(Store().TryLoad(changed, PrimaryHash, Plan, 1, Token));
    }

    [Fact]
    public void UnstatedDependenciesAndFallbackProfilesNeverPublish()
    {
        Assert.False(Store().TryStore(Identity(), PrimaryHash, null, true, Image, Token));
        Assert.False(Store().TryStore(Identity(), PrimaryHash, [], false, Image, Token));
        Assert.Null(Store().TryLoad(Identity(), PrimaryHash, Plan, 1, Token));
        Assert.Null(AssetModelThumbnailPersistence.Identity(Prepared() with { PreparationSha256 = null },
            "archive.bsa", "model.nif", PrimaryHash, 1, 1, Code));
    }

    [Fact]
    public void CancellationDoesNotPublishOrServeArtwork()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => Store().TryStore(Identity(), PrimaryHash, [], true, Image, cancellation.Token));
        Assert.Throws<OperationCanceledException>(() => Store().TryLoad(Identity(), PrimaryHash, Plan, 1, cancellation.Token));
    }

    [Fact]
    public void CorruptManifestIsAMissAndDoesNotDeletePixels()
    {
        Assert.True(Store().TryStore(Identity(), PrimaryHash, [], true, Image, Token));
        var manifest = Assert.Single(Directory.EnumerateFiles(Path.Combine(_root, "manifests"), "*.btm", SearchOption.AllDirectories));
        File.WriteAllBytes(manifest, [1, 2, 3]);
        Assert.Null(Store().TryLoad(Identity(), PrimaryHash, Plan, 1, Token));
        Assert.NotEmpty(Directory.EnumerateFiles(Path.Combine(_root, "pixels"), "*", SearchOption.AllDirectories));
    }

    private AssetModelThumbnailPersistence Store() => new(new ApplicationThumbnailCache("ModelTests", Path.Combine(_root, "pixels")),
        new ActorTileManifestStore(Path.Combine(_root, "manifests")));

    private byte[] Identity() => AssetModelThumbnailPersistence.Identity(Prepared(), "archive.bsa", "model.nif",
        PrimaryHash, 1, 1, Code)!;

    private NifBrowserViewerSceneBuildResult Prepared() => new(new BethesdaViewerScene("model.nif",
        BethesdaViewerScenePurpose.RawNif, textureSourcePaths: [High, Low]), new([], []))
        { PreparationSha256 = PrimaryHash };
}
