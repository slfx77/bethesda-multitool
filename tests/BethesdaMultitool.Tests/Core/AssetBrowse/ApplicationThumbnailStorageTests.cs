using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the application's one thumbnail storage owner, moved out of the asset browser's loader (plan slice A4). It
///     keeps the application identity that loader used, so the per-user directory and every stored DDS thumbnail and
///     poster are unchanged (their digests are pinned by PersistentThumbnailKeyTests), and clearing it empties the
///     pixels, the actor tile manifests and the movie posters' descriptions. The clearing rule runs on a test's own
///     directories; the shared owner itself is never opened here.
/// </summary>
public sealed class ApplicationThumbnailStorageTests : IDisposable
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "BMT-ThumbnailStorage-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    /// <summary>The owner is one instance with the identity the asset browser's static owner had.</summary>
    [Fact]
    public void TheOwnerKeepsTheAssetBrowsersApplicationIdentity()
    {
        Assert.Equal("BethesdaMultitool", ApplicationThumbnailStorage.ApplicationId);
        Assert.Equal("BethesdaMultitool", ApplicationThumbnailStorage.Thumbnails.ApplicationId);
        Assert.Same(ApplicationThumbnailStorage.Thumbnails, ApplicationThumbnailStorage.Thumbnails);
    }

    /// <summary>Clearing removes stored pixels, stored actor tile manifests and stored poster descriptions.</summary>
    [Fact]
    public void ClearingEmptiesPixelsActorManifestsAndPosterDescriptions()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var thumbnails = new ApplicationThumbnailCache("BmtThumbnailStorageTests", Path.Combine(_root, "pixels"));
        var manifests = new ActorTileManifestStore(Path.Combine(_root, "manifests"));
        var descriptions = new VideoPosterDescriptionStore(Path.Combine(_root, "descriptions"));
        var pixelKey = new ThumbnailCacheKey("bmt-test-tile"u8);
        var storage = thumbnails.TryOpen(cancellationToken);
        Assert.NotNull(storage);
        Assert.True(storage.TryStore(pixelKey, new DecodedImage(1, 1, new byte[] { 1, 2, 3, 4 }), cancellationToken));
        manifests.Store(ManifestKey, Manifest());
        Assert.NotNull(manifests.TryLoad(ManifestKey));
        descriptions.Store(pixelKey, new VideoPosterDescription(320, 200, 90, TimeSpan.FromSeconds(3), 1));
        Assert.NotNull(descriptions.TryLoad(pixelKey));

        Assert.True(ApplicationThumbnailStorage.Clear(thumbnails, manifests, descriptions, cancellationToken));

        Assert.Null(storage.TryRead(pixelKey, cancellationToken));
        Assert.Null(manifests.TryLoad(ManifestKey));
        Assert.Null(descriptions.TryLoad(pixelKey));
    }

    /// <summary>
    ///     A pixel store that cannot be opened reports a failed clear; a missing manifest or description store does not.
    /// </summary>
    [Fact]
    public void AFailedPixelClearIsReported()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        Directory.CreateDirectory(_root);
        var blocked = Path.Combine(_root, "pixels");
        File.WriteAllText(blocked, "not a directory");

        Assert.False(ApplicationThumbnailStorage.Clear(
            new ApplicationThumbnailCache("BmtThumbnailStorageTests", blocked), null, null, cancellationToken));
        Assert.True(ApplicationThumbnailStorage.Clear(
            new ApplicationThumbnailCache("BmtThumbnailStorageTests", Path.Combine(_root, "open")), null, null,
            cancellationToken));
    }

    private static string ManifestKey => ActorTilePersistentKeys.ManifestRule + ";storage-test";

    private static ActorTileDependencySet Manifest()
    {
        var set = ActorTileDependencySet.FromItems(
        [
            new ActorTileDependency(ActorTileDependencyKind.MeshRead, @"meshes\a.nif", 0,
                ActorTileDependencyOutcome.Read, Convert.ToHexStringLower(SHA256.HashData([1])))
        ]);
        Assert.NotNull(set);
        return set;
    }
}
