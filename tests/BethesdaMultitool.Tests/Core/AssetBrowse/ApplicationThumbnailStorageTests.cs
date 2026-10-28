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
///     poster are unchanged (their digests are pinned by PersistentThumbnailKeyTests). The actor tile manifests and the
///     movie posters' descriptions are the owner's companions: clearing it (the Assets filter menu and the Settings
///     section run the same owner action) empties the pixels and both record stores, and turning the cache off in
///     Settings empties them too. The rule runs on a test's own directories; the shared owner itself is never opened
///     here.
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

    /// <summary>
    ///     Clearing removes stored pixels, stored actor tile manifests and stored poster descriptions. Near miss: an owner
    ///     without its companions clears only the pixels.
    /// </summary>
    [Fact]
    public void ClearingEmptiesPixelsActorManifestsAndPosterDescriptions()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var (thumbnails, manifests, descriptions) = Stores();
        var pixelKey = new ThumbnailCacheKey("bmt-test-tile"u8);
        var storage = thumbnails.TryOpen(cancellationToken);
        Assert.NotNull(storage);
        Assert.True(storage.TryStore(pixelKey, new DecodedImage(1, 1, new byte[] { 1, 2, 3, 4 }), cancellationToken));
        manifests.Store(ManifestKey, Manifest());
        Assert.NotNull(manifests.TryLoad(ManifestKey));
        descriptions.Store(pixelKey, new VideoPosterDescription(320, 200, 90, TimeSpan.FromSeconds(3), 1));
        Assert.NotNull(descriptions.TryLoad(pixelKey));

        Assert.True(ApplicationThumbnailStorage.Clear(thumbnails, cancellationToken));

        Assert.Null(storage.TryRead(pixelKey, cancellationToken));
        Assert.Null(manifests.TryLoad(ManifestKey));
        Assert.Null(descriptions.TryLoad(pixelKey));
        Assert.NotNull(thumbnails.TryOpen(cancellationToken));
    }

    /// <summary>
    ///     Turning the cache off in Settings removes the pixels and both record stores and opens nothing afterwards; the
    ///     Assets filter menu's Clear still succeeds while it is off. Near misses: Off that leaves the manifests (a
    ///     manifest could outlive its pixels' removal by every later limit), or a Clear that fails while off.
    /// </summary>
    [Fact]
    public void TurningTheCacheOffEmptiesItsCompanionsAndOpensNothing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var (thumbnails, manifests, descriptions) = Stores();
        var pixelKey = new ThumbnailCacheKey("bmt-test-tile"u8);
        var storage = thumbnails.TryOpen(cancellationToken);
        Assert.NotNull(storage);
        Assert.True(storage.TryStore(pixelKey, new DecodedImage(1, 1, new byte[] { 1, 2, 3, 4 }), cancellationToken));
        manifests.Store(ManifestKey, Manifest());
        descriptions.Store(pixelKey, new VideoPosterDescription(320, 200, 90, TimeSpan.FromSeconds(3), 1));

        var result = thumbnails.ApplyLimit(ThumbnailCacheLimit.Off, null, cancellationToken);

        Assert.True(result.Succeeded, result.Error);
        Assert.Null(result.CompanionError);
        Assert.Null(thumbnails.TryOpen(cancellationToken));
        Assert.Null(storage.TryRead(pixelKey, cancellationToken));
        Assert.Null(manifests.TryLoad(ManifestKey));
        Assert.Null(descriptions.TryLoad(pixelKey));
        Assert.True(ApplicationThumbnailStorage.Clear(thumbnails, cancellationToken));
        Assert.Equal(ThumbnailCacheState.Off, thumbnails.MeasureUsage(cancellationToken).State);
    }

    /// <summary>
    ///     A pixel store that cannot be opened reports a failed clear; an owner whose record stores are missing does not.
    /// </summary>
    [Fact]
    public void AFailedPixelClearIsReported()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        Directory.CreateDirectory(_root);
        var blocked = Path.Combine(_root, "pixels");
        File.WriteAllText(blocked, "not a directory");

        Assert.False(ApplicationThumbnailStorage.Clear(ApplicationThumbnailStorage.CreateOwner(
            "BmtThumbnailStorageTests", blocked, static () => null, static () => null), cancellationToken));
        Assert.True(ApplicationThumbnailStorage.Clear(ApplicationThumbnailStorage.CreateOwner(
            "BmtThumbnailStorageTests", Path.Combine(_root, "open"), static () => null, static () => null),
            cancellationToken));
    }

    private static string ManifestKey => ActorTilePersistentKeys.ManifestRule + ";storage-test";

    private (ApplicationThumbnailCache Thumbnails, ActorTileManifestStore Manifests,
        VideoPosterDescriptionStore Descriptions) Stores()
    {
        var manifests = new ActorTileManifestStore(Path.Combine(_root, "manifests"));
        var descriptions = new VideoPosterDescriptionStore(Path.Combine(_root, "descriptions"));
        var thumbnails = ApplicationThumbnailStorage.CreateOwner("BmtThumbnailStorageTests",
            Path.Combine(_root, "pixels"), () => manifests, () => descriptions);
        return (thumbnails, manifests, descriptions);
    }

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
