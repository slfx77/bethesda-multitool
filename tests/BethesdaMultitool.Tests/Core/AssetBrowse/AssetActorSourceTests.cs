using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the source the Data pane lends the Assets pane (plan slice A9): the rows are a snapshot, a scene is prepared on
///     the calling thread and composed by the lender's route, and retirement refuses new compositions and waits for the
///     ones in flight, so the actor service is released only after the Assets pane has stopped using it.
/// </summary>
public sealed class AssetActorSourceTests
{
    private const string PluginPath = @"C:\Games\Fallout New Vegas\Data\FalloutNV.esm";
    private static readonly TimeSpan Brief = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(10);

    /// <summary>The rows are copied: a list the lender changes later does not change what the Assets pane lists.</summary>
    [Fact]
    public void TheRowsAreASnapshot()
    {
        var rows = AssetActorBranchTests.Rows().ToList();
        var source = new AssetActorSource(PluginPath, rows, AssetActorBranchTests.Races, null, null);

        rows.Clear();

        Assert.Equal(6, source.Actors.Count);
        Assert.Equal(PluginPath, source.PluginPath);
        Assert.Null(source.Tiles);
        Assert.Equal("Hispanic", source.RaceName(0x00004FB6));
    }

    /// <summary>Without an actor service there is nothing to compose: no preview is offered.</summary>
    [Fact]
    public void WithoutAnActorServiceNoSceneIsPrepared()
    {
        var source = new AssetActorSource(PluginPath, AssetActorBranchTests.Rows(), AssetActorBranchTests.Races, null, null);

        Assert.False(source.CanPreview);
        Assert.Null(source.PrepareScene(source.Actors[0]));
        source.RequestThumbnailScale(2);
    }

    /// <summary>
    ///     The lender prepares the actor on the calling thread (where it reads its display options) and the returned work
    ///     composes it; the work's token reaches the lender's composition.
    /// </summary>
    [Fact]
    public void AScenePreparedForAnActorIsComposedByTheLendersRoute()
    {
        NpcListItem? prepared = null;
        var composedWith = CancellationToken.None;
        var scene = new BethesdaViewerScene("fixture", BethesdaViewerScenePurpose.Unspecified);
        var source = new AssetActorSource(PluginPath, AssetActorBranchTests.Rows(), AssetActorBranchTests.Races, null,
            actor =>
            {
                prepared = actor;
                return token =>
                {
                    composedWith = token;
                    return scene;
                };
            });
        using var cancellation = new CancellationTokenSource();

        var work = source.PrepareScene(source.Actors[0]);

        Assert.NotNull(work);
        Assert.Same(source.Actors[0], prepared);
        Assert.Same(scene, work(cancellation.Token));
        Assert.Equal(cancellation.Token, composedWith);
        Assert.Equal(0, source.ScenesInFlight);
    }

    /// <summary>
    ///     Retirement waits for a composition in flight; work prepared before it but started after it is refused without
    ///     composing; nothing is prepared once retired.
    /// </summary>
    [Fact]
    public async Task RetirementWaitsForTheCompositionInFlightAndRefusesNewOnes()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var directory = CliExeRunner.CreateTempDirectory();
        var route = CreateRoute(directory);
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var compositions = 0;
        var source = new AssetActorSource(PluginPath, AssetActorBranchTests.Rows(), AssetActorBranchTests.Races, route,
            _ => token =>
            {
                Interlocked.Increment(ref compositions);
                entered.Set();
                release.Wait(Generous, token);
                return null;
            });
        var inFlight = source.PrepareScene(source.Actors[0])!;
        var late = source.PrepareScene(source.Actors[1])!;

        var running = Task.Run(() => inFlight(cancellationToken), cancellationToken);
        Assert.True(entered.Wait(Generous, cancellationToken));
        source.UpdateTiles(null);
        Assert.Null(source.Tiles);
        Assert.True(source.CanPreview);
        Assert.False(source.IsRetired);
        Assert.Equal(1, source.ScenesInFlight);
        Assert.False(route.IsRetired);
        var retirement = source.RetireAsync();
        await Task.Delay(Brief, cancellationToken);

        Assert.False(retirement.IsCompleted);
        Assert.Equal(1, source.ScenesInFlight);
        Assert.True(source.IsRetired);
        Assert.False(source.CanPreview);
        Assert.Throws<OperationCanceledException>(() => late(cancellationToken));
        Assert.Null(source.PrepareScene(source.Actors[2]));

        release.Set();
        Assert.Null(await running.WaitAsync(Generous, cancellationToken));
        await retirement.WaitAsync(Generous, cancellationToken);
        Assert.Equal(1, Volatile.Read(ref compositions));
        Assert.Equal(0, source.ScenesInFlight);
    }

    /// <summary>Changing scale replaces only artwork; rows, prepared work and new scene requests retain their authority.</summary>
    [Fact]
    public async Task TilesOnlyReplacementPreservesActorAndSceneAuthority()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var first = CreateRoute(directory);
        var replacement = CreateRoute(directory, 1.25);
        var scene = new BethesdaViewerScene("fixture", BethesdaViewerScenePurpose.Unspecified);
        var source = new AssetActorSource(PluginPath, AssetActorBranchTests.Rows(), AssetActorBranchTests.Races, first,
            _ => _ => scene);
        var rows = source.Actors;
        var prepared = source.PrepareScene(rows[0]);
        Assert.NotNull(prepared);
        var publications = new List<ActorTileRoute?>();
        source.TilesChanged += (sender, _) =>
        {
            Assert.Same(source, sender);
            publications.Add(source.Tiles);
        };

        source.UpdateTiles(null);
        Assert.False(first.IsRetired);
        await first.RetireAsync();
        source.UpdateTiles(replacement);

        Assert.Equal(new ActorTileRoute?[] { null, replacement }, publications);
        Assert.Same(rows, source.Actors);
        Assert.Equal(PluginPath, source.PluginPath);
        Assert.Equal("Hispanic", source.RaceName(0x00004FB6));
        Assert.True(source.CanPreview);
        Assert.False(source.IsRetired);
        Assert.Same(scene, prepared(TestContext.Current.CancellationToken));
        var next = source.PrepareScene(rows[0]);
        Assert.NotNull(next);
        Assert.Same(scene, next(TestContext.Current.CancellationToken));
        Assert.Equal(first.Source, replacement.Source);
        Assert.Equal(120, replacement.Recipe.CellPixels);
        Assert.Equal(1.25, replacement.Recipe.DeviceScale);
        Assert.NotEqual(first.CreateRequest(rows[0]).Key, replacement.CreateRequest(rows[0]).Key);
    }

    /// <summary>Reobserving the current route, including an already withdrawn route, cannot restart either consumer.</summary>
    [Fact]
    public void RepeatedRoutePublicationDoesNotNotify()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var route = CreateRoute(directory);
        var source = new AssetActorSource(PluginPath, AssetActorBranchTests.Rows(), AssetActorBranchTests.Races, route, null);
        var notifications = 0;
        source.TilesChanged += (_, _) => notifications++;

        source.UpdateTiles(route);
        Assert.Equal(0, notifications);
        source.UpdateTiles(null);
        source.UpdateTiles(null);
        Assert.Equal(1, notifications);
        Assert.Null(source.Tiles);
    }

    /// <summary>Refused publication leaves the current route untouched and produces no misleading notification.</summary>
    [Fact]
    public async Task RetiredRoutesAndSourcesRefusePublication()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var route = CreateRoute(directory);
        var retired = CreateRoute(directory, 2);
        var source = new AssetActorSource(PluginPath, AssetActorBranchTests.Rows(), AssetActorBranchTests.Races, route, null);
        var notifications = 0;
        source.TilesChanged += (_, _) => notifications++;
        await retired.RetireAsync();

        Assert.Throws<InvalidOperationException>(() => source.UpdateTiles(retired));
        Assert.Same(route, source.Tiles);
        await source.RetireAsync();
        Assert.Throws<InvalidOperationException>(() => source.UpdateTiles(null));
        Assert.Throws<InvalidOperationException>(() => source.UpdateTiles(route));
        Assert.Same(route, source.Tiles);
        Assert.False(route.IsRetired);
        Assert.Equal(0, notifications);
    }

    /// <summary>A throwing observer does not roll back the already published authority or emit again on a repeated call.</summary>
    [Fact]
    public void ObserverFailureDoesNotUndoRoutePublication()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var route = CreateRoute(directory);
        var source = new AssetActorSource(PluginPath, AssetActorBranchTests.Rows(), AssetActorBranchTests.Races, null, null);
        var failure = new InvalidOperationException("observer failure");
        source.TilesChanged += (_, _) => throw failure;

        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() => source.UpdateTiles(route)));
        Assert.Same(route, source.Tiles);
        source.UpdateTiles(route);
        Assert.False(source.IsRetired);
    }

    /// <summary>An observer's nested withdrawal wins; the outer publisher never restores an obsolete route.</summary>
    [Fact]
    public void ReentrantWithdrawalRemainsPublished()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var route = CreateRoute(directory);
        var source = new AssetActorSource(PluginPath, AssetActorBranchTests.Rows(), AssetActorBranchTests.Races, null, null);
        var publications = new List<ActorTileRoute?>();
        source.TilesChanged += (_, _) =>
        {
            publications.Add(source.Tiles);
            if (source.Tiles is not null)
            {
                source.UpdateTiles(null);
            }
        };

        source.UpdateTiles(route);

        Assert.Equal(new ActorTileRoute?[] { route, null }, publications);
        Assert.Null(source.Tiles);
        Assert.False(route.IsRetired);
    }

    /// <summary>A subscriber may retire the source during publication; later scale and route admission obey that state.</summary>
    [Fact]
    public async Task ObserverRetirementStopsFurtherScaleAndRoutePublication()
    {
        using var directory = CliExeRunner.CreateTempDirectory();
        var route = CreateRoute(directory);
        var requests = 0;
        var source = new AssetActorSource(PluginPath, AssetActorBranchTests.Rows(), AssetActorBranchTests.Races, null, null,
            _ => requests++);
        Task? retirement = null;
        source.TilesChanged += (_, _) => retirement = source.RetireAsync();

        source.UpdateTiles(route);

        Assert.NotNull(retirement);
        await retirement;
        Assert.True(source.IsRetired);
        Assert.Same(route, source.Tiles);
        source.RequestThumbnailScale(2);
        Assert.Equal(0, requests);
        Assert.Throws<InvalidOperationException>(() => source.UpdateTiles(null));
    }

    /// <summary>A borrowed gallery can request its exact scale while the lender has no tile route, but not after retirement.</summary>
    [Fact]
    public async Task ScaleRequestsKeepExactValuesAndStopAtRetirement()
    {
        var requests = new List<double>();
        var source = new AssetActorSource(PluginPath, AssetActorBranchTests.Rows(), AssetActorBranchTests.Races, null, null,
            requests.Add);

        source.RequestThumbnailScale(2);
        source.RequestThumbnailScale(1.25);
        await source.RetireAsync();
        source.RequestThumbnailScale(1);

        Assert.Collection(requests,
            static scale => Assert.Equal(2.0, scale),
            static scale => Assert.Equal(1.25, scale));
        Assert.Null(source.Tiles);
    }

    /// <summary>Invalid scale values are never forwarded, even when the source is already retired.</summary>
    /// <param name="scale">A nonpositive or nonfinite scale.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public async Task InvalidScalesNeverReachTheLender(double scale)
    {
        var requests = 0;
        var source = new AssetActorSource(PluginPath, AssetActorBranchTests.Rows(), AssetActorBranchTests.Races, null, null,
            _ => requests++);

        Assert.Throws<ArgumentOutOfRangeException>(() => source.RequestThumbnailScale(scale));
        await source.RetireAsync();
        Assert.Throws<ArgumentOutOfRangeException>(() => source.RequestThumbnailScale(scale));
        Assert.Equal(0, requests);
    }

    /// <summary>Creates real route identities from a tiny temporary source without opening an actor service or renderer.</summary>
    /// <param name="directory">Owns the synthetic record file and loose asset mount.</param>
    /// <param name="scale">The display scale of this route's recipe.</param>
    /// <returns>The independently owned tile route.</returns>
    private static ActorTileRoute CreateRoute(CliExeRunner.TempDirectory directory, double scale = 1)
    {
        var plugin = Path.Combine(directory.Path, "fixture.esm");
        if (!File.Exists(plugin))
        {
            File.WriteAllBytes(plugin, [1, 2, 3]);
        }

        var identity = ActorThumbnailSourceIdentity.TryCreate(ActorThumbnailSourceKind.Plugin, [plugin],
            new AssetSourcePlan([new AssetMount(directory.Path, AssetMountKind.LooseDirectory, "fixture")]), null);
        Assert.NotNull(identity);
        var recipe = ActorThumbnailRecipe.ActorsTabFullNative(checked((int)Math.Ceiling(96 * scale)), scale);
        return new ActorTileRoute(new UnusedProducer(recipe), identity, new ActorTileScheduler<ActorThumbnailRequest>());
    }

    /// <summary>Supplies the route's recipe; these authority tests never request native rendering.</summary>
    /// <param name="recipe">The recipe carried by route requests.</param>
    private sealed class UnusedProducer(ActorThumbnailRecipe recipe) : IActorTileProducer
    {
        /// <inheritdoc />
        public ActorThumbnailRecipe Recipe { get; } = recipe;

        /// <inheritdoc />
        public ActorTileResult Render(NpcListItem actor, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("An authority test must not render an actor.");
        }
    }
}
