using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins only the App wiring of the actor tile disk cache (plan slice A4) that cannot run headless, because App/** is
///     not compiled into the test framework: both thumbnail loaders store through the one application owner
///     (ApplicationThumbnailStorage, whose identity and clearing rule are tested for real in
///     ApplicationThumbnailStorageTests), no App code constructs a thumbnail cache of its own, and the actor loader starts
///     its open's persistence with its session and retires it only after the worker has drained. The persistence itself
///     is tested for real in ActorTilePersistenceTests.
/// </summary>
public sealed class ActorTilePersistenceSourceContractTests
{
    /// <summary>
    ///     The asset browser's producers and its clear button go through the shared owner, and the poster producer gets
    ///     the owner's description store, without which every stored poster still opens its movie (the producer's own
    ///     behavior is tested for real in VideoPosterCacheHitTests).
    /// </summary>
    [Fact]
    public void TheAssetBrowserStoresThroughTheSharedOwner()
    {
        var loader = SourceContract.ReadAppSource("AssetThumbnailLoader.cs");

        Assert.Contains("new DdsThumbnailProducer(ApplicationThumbnailStorage.Thumbnails)", loader,
            StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace(
            "new VideoPosterProducer(ApplicationThumbnailStorage.Thumbnails, " +
            "ApplicationThumbnailStorage.VideoPosterDescriptions)", loader);
        Assert.Contains("ApplicationThumbnailStorage.Clear(cancellationToken)", loader, StringComparison.Ordinal);
    }

    /// <summary>The application owns exactly one thumbnail cache: no App file constructs another.</summary>
    [Fact]
    public void NoAppCodeConstructsAThumbnailCache()
    {
        var owners = Directory.EnumerateFiles(SourceContract.AppRoot, "*.cs", SearchOption.AllDirectories)
            .Where(static path => SourceContract.ReadSourceFile(path)
                .Contains("new ApplicationThumbnailCache(", StringComparison.Ordinal))
            .ToArray();

        Assert.Empty(owners);
    }

    /// <summary>Native tiles retain service admission and retire the shared persistence owner after drain.</summary>
    [Fact]
    public void TheActorLoaderPersistsThroughTheSharedOwnerAndRetiresAfterTheDrain()
    {
        var loader = SourceContract.ReadAppSource("ActorThumbnailLoader.cs");

        var begin = SourceContract.Extract(loader, "internal void BeginSession(", "internal void Request(");
        SourceContract.AssertOrder(begin,
            "ActorTilePersistence.Begin(",
            "service.TileDependencyRefusal",
            "ApplicationThumbnailStorage.Thumbnails",
            "ApplicationThumbnailStorage.ActorTileManifests",
            "new NativeActorTileProducer(service, recipe, _persistence)",
            "_loader.BeginContentSession(");

        var dispose = SourceContract.Extract(loader, "public async ValueTask DisposeAsync()",
            "private ThumbnailContent Decode(");
        SourceContract.AssertOrder(dispose,
            "await _loader.DisposeAsync();",
            "finally",
            "persistence.Dispose();",
            "_observation.CompleteRetirement(this);");
    }

    /// <summary>The native worker settles record identity before disk lookup and any source composition.</summary>
    [Fact]
    public void TheNativeWorkerSettlesIdentityBeforeLookupOrCapture()
    {
        var producer = SourceContract.ReadAppSource("NativeActorTileProducer.cs");
        var render = SourceContract.Extract(producer, "private ActorTileResult RenderCore(",
            "private (SpriteResult? Sprite,");

        SourceContract.AssertOrder(render,
            "NativeActorTilePersistencePolicy.HasDefaultEnvironment()",
            "persistence.WaitForContent(cancellationToken)",
            "persistence.TryLoad(actor, reader, cancellationToken)",
            "_service.ComposeNativeTileWithDependencies(");
        Assert.DoesNotContain("ActorTileRefusal.IdentityPending", render, StringComparison.Ordinal);
    }
}
