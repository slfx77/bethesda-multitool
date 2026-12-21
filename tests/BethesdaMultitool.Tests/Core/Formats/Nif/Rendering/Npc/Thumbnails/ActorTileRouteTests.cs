using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Pins the tile route both galleries draw through (plan slice A9): the same key reaches one cache, a cached tile is
///     served without composing or waiting, one tile is composed once however many galleries ask for it, a composition that
///     ends without a result is composed again by the gallery still waiting, failures are not cached, and a retired route
///     composes nothing new but waits for what is in flight. Synthetic producers count their compositions; "did not happen"
///     waits are short and "did happen" waits generous, so a slow machine can only make a test slower.
/// </summary>
public sealed class ActorTileRouteTests : IDisposable
{
    private static readonly TimeSpan Brief = TimeSpan.FromMilliseconds(150);
    private static readonly TimeSpan Generous = TimeSpan.FromSeconds(10);

    private readonly string _root = Path.Combine(Path.GetTempPath(), "BMT-ActorTileRoute-" + Guid.NewGuid().ToString("N"));
    private readonly ActorThumbnailRecipe _recipe = ActorThumbnailRecipe.ActorsTabHead(96, 1.0);
    private readonly ActorThumbnailSourceIdentity _source;

    public ActorTileRouteTests()
    {
        Directory.CreateDirectory(_root);
        _source = Identity("FalloutNV.esm", [1, 2, 3]);
    }

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    /// <summary>Resolve once in the inspector. Eviction may recompose, but cannot regenerate the inventory.</summary>
    [Fact]
    public void SelectedInventorySurvivesEvictionWithoutReplacingTheAuthoredAppearance()
    {
        var token = TestContext.Current.CancellationToken;
        var producer = new PreviewProducer();
        var scheduler = new ActorTileScheduler<ActorThumbnailRequest>();
        var route = new ActorTileRoute(producer, _source, scheduler);
        var actor = Row(0x1234);
        var authored = route.CreateRequest(actor);
        var first = route.Draw(authored, scheduler.DefaultLane, token);
        var empty = new ActorInventoryGeneration(7, 12, [], true) { SourceActorFormId = actor.FormId };
        var preview = new ActorPortraitPreview(actor, 12, empty, false, false, false);
        var request = route.CreateRequest(actor, preview);
        var result = route.Draw(request, scheduler.DefaultLane, token);
        Assert.NotSame(first, result);
        Assert.Same(empty, Assert.Single(producer.Inventories));
        Assert.Same(result, route.Draw(route.CreateRequest(actor, preview), scheduler.DefaultLane, token));
        Assert.Same(first, route.Draw(authored, scheduler.DefaultLane, token));
        Assert.Equal(2, route.Compositions);

        route.TrimToBytes(0);
        Assert.NotSame(result, route.Draw(request, scheduler.DefaultLane, token));
        Assert.Equal(2, producer.Inventories.Count);
        Assert.All(producer.Inventories, seen => Assert.Same(empty, seen));
        var replaced = empty with { InventorySourceActorFormId = 0x4567 };
        var replacement = new ActorPortraitPreview(actor, 12, replaced, false, false, false);
        Assert.False(preview.Matches(actor, 12, replaced, false, false, false));
        route.Draw(route.CreateRequest(actor, replacement), scheduler.DefaultLane, token);
        Assert.Same(replaced, producer.Inventories[^1]);
        Assert.Equal(4, route.Compositions);
        preview.Retire();
        Assert.Throws<InvalidOperationException>(() => preview.CaptureInventory());
        Assert.Same(replaced, replacement.CaptureInventory());
    }

    /// <summary>Refused, mismatched and pending selections must never silently render an authored tile.</summary>
    [Fact]
    public void PreviewRequiresTheExactRowLevelAndNativeProducer()
    {
        var actor = Row(0x1234);
        var inventory = new ActorInventoryGeneration(42, 8, [], true) { SourceActorFormId = actor.FormId };
        Assert.Throws<ArgumentException>(() => new ActorPortraitPreview(actor, 7, inventory, false, false, false));
        Assert.Throws<ArgumentException>(() => new ActorPortraitPreview(Row(0x1111), 8, inventory, false, false, false));
        var selected = new ActorPortraitPreview(actor, 8, inventory, false, false, false);
        var pending = new ActorPortraitPreview(actor, 8, null, false, false, true);
        var scheduler = new ActorTileScheduler<ActorThumbnailRequest>();
        var route = new ActorTileRoute(new PreviewProducer(), _source, scheduler);
        Assert.Throws<ArgumentException>(() => route.CreateRequest(Row(actor.FormId), selected));
        Assert.Throws<ArgumentException>(() => route.CreateRequest(actor, pending));
        Assert.Throws<InvalidOperationException>(() => pending.CaptureInventory());
        var cpu = new ActorTileRoute(new Producer(_recipe), _source, scheduler);
        Assert.Throws<ArgumentException>(() => cpu.CreateRequest(actor, selected));
        Assert.True(selected.Matches(actor, 8, inventory, false, false, false));
        Assert.False(selected.Matches(actor, 8, inventory, true, false, false));
        Assert.False(selected.Matches(actor, 8, inventory, false, true, false));
        Assert.False(selected.Matches(actor, 8, inventory, false, false, true));
        Assert.False(selected.Matches(actor, 8, null, false, false, false));
    }

    private sealed class PreviewProducer : IActorTileProducer
    {
        internal List<ActorInventoryGeneration?> Inventories { get; } = [];

        public ActorThumbnailRecipe Recipe { get; } = ActorThumbnailRecipe.ActorsTabFullNative(96, 1.0);

        public ActorTileResult Render(NpcListItem actor, CancellationToken cancellationToken) => Drawn();

        public ActorTileResult RenderPreview(ActorPortraitPreview preview, CancellationToken cancellationToken)
        {
            Inventories.Add(preview.CaptureInventory());
            return Drawn();
        }
    }

    /// <summary>The route's request for an actor is the Actors tab's: the same source, FormID and recipe.</summary>
    [Fact]
    public void ARoutesRequestIsTheActorsTabsRequest()
    {
        var route = new ActorTileRoute(new Producer(_recipe), _source, new ActorTileScheduler<ActorThumbnailRequest>());
        var boone = Row(0x00092BD2);

        var request = route.CreateRequest(boone);

        Assert.Equal(new ActorThumbnailRequest(new ActorThumbnailKey(_source, 0x00092BD2, _recipe), boone), request);
        Assert.Same(boone, request.Actor);
        Assert.Equal(_recipe, route.Recipe);
    }

    /// <summary>A tile composed for one gallery is served to the other, in another lane, without composing again.</summary>
    [Fact]
    public void ACachedTileIsServedToTheOtherGalleryWithoutComposing()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var producer = new Producer(_recipe);
        var scheduler = new ActorTileScheduler<ActorThumbnailRequest>();
        var route = new ActorTileRoute(producer, _source, scheduler);
        var boone = Row(0x00092BD2);

        var first = route.Draw(route.CreateRequest(boone), scheduler.DefaultLane, cancellationToken);
        var second = route.Draw(new ActorThumbnailRequest(new ActorThumbnailKey(_source, 0x00092BD2, _recipe), boone),
            route.CreateLane(), cancellationToken);

        Assert.Same(first, second);
        Assert.NotNull(first.Image);
        Assert.Equal(1, producer.Compositions);
        Assert.Equal(1, route.Compositions);
        Assert.Equal(1, route.CacheStatistics.Count);
    }

    /// <summary>A cached tile is served at once while a foreground hold keeps every composition back.</summary>
    [Fact]
    public async Task ACachedTileIsServedWhileAForegroundHoldKeepsCompositionsBack()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var producer = new Producer(_recipe);
        var scheduler = new ActorTileScheduler<ActorThumbnailRequest>();
        var route = new ActorTileRoute(producer, _source, scheduler);
        var request = route.CreateRequest(Row(0x00092BD2));
        var drawn = route.Draw(request, scheduler.DefaultLane, cancellationToken);

        using (scheduler.HoldForForeground())
        {
            var served = await Task.Run(() => route.Draw(request, route.CreateLane(), cancellationToken),
                cancellationToken).WaitAsync(Generous, cancellationToken);
            Assert.Same(drawn, served);
        }

        Assert.Equal(1, producer.Compositions);
    }

    /// <summary>Two galleries asking for one tile at once compose it once, and both receive it.</summary>
    [Fact]
    public async Task TwoGalleriesAskingAtOnceComposeTheTileOnce()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var producer = new Producer(_recipe, (_, token) =>
        {
            entered.Set();
            release.Wait(Generous, token);
            return Drawn();
        });
        var scheduler = new ActorTileScheduler<ActorThumbnailRequest>();
        var route = new ActorTileRoute(producer, _source, scheduler);
        var boone = Row(0x00092BD2);

        var actorsTab = Task.Run(() => route.Draw(route.CreateRequest(boone), scheduler.DefaultLane, cancellationToken),
            cancellationToken);
        Assert.True(entered.Wait(Generous, cancellationToken));
        var assets = Task.Run(() => route.Draw(route.CreateRequest(boone), route.CreateLane(), cancellationToken),
            cancellationToken);
        await Task.Delay(Brief, cancellationToken);
        Assert.False(assets.IsCompleted);
        Assert.Equal(1, producer.Compositions);

        release.Set();
        var results = await Task.WhenAll(actorsTab, assets).WaitAsync(Generous, cancellationToken);
        Assert.Same(results[0], results[1]);
        Assert.Equal(1, producer.Compositions);
    }

    /// <summary>
    ///     When the gallery composing a tile stops without a result (its owner abandoned it), the gallery waiting for the
    ///     same tile composes it itself rather than waiting forever or failing.
    /// </summary>
    [Fact]
    public async Task WhenTheComposingGalleryStopsTheWaitingGalleryComposesTheTile()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var firstEntered = new ManualResetEventSlim();
        var producer = new Producer(_recipe, (_, token) =>
        {
            if (!firstEntered.IsSet)
            {
                firstEntered.Set();
                token.WaitHandle.WaitOne(Generous);
                token.ThrowIfCancellationRequested();
            }

            return Drawn();
        });
        var scheduler = new ActorTileScheduler<ActorThumbnailRequest>();
        var route = new ActorTileRoute(producer, _source, scheduler);
        var boone = Row(0x00092BD2);
        var assetsLane = route.CreateLane();

        var actorsTab = Task.Run(() => route.Draw(route.CreateRequest(boone), scheduler.DefaultLane, cancellationToken),
            cancellationToken);
        Assert.True(firstEntered.Wait(Generous, cancellationToken));
        var assets = Task.Run(() => route.Draw(route.CreateRequest(boone), assetsLane, cancellationToken),
            cancellationToken);
        await Task.Delay(Brief, cancellationToken);
        Assert.False(assets.IsCompleted);

        Assert.Single(scheduler.AbandonWhere(static _ => true));
        await Assert.ThrowsAsync<OperationCanceledException>(() => actorsTab.WaitAsync(Generous, cancellationToken));
        var drawn = await assets.WaitAsync(Generous, cancellationToken);

        Assert.NotNull(drawn.Image);
        Assert.Equal(2, producer.Compositions);
        Assert.Same(drawn, route.Draw(route.CreateRequest(boone), scheduler.DefaultLane, cancellationToken));
    }

    /// <summary>A declined tile is cached like a drawn one, so neither gallery composes it again.</summary>
    [Fact]
    public void ADeclinedTileIsCachedLikeADrawnOne()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var producer = new Producer(_recipe, (_, _) => ActorTileResult.Declined(NpcSpriteActorTileProducer.NoGeometryReason));
        var scheduler = new ActorTileScheduler<ActorThumbnailRequest>();
        var route = new ActorTileRoute(producer, _source, scheduler);
        var request = route.CreateRequest(Row(0x00092BD2));

        var first = route.Draw(request, scheduler.DefaultLane, cancellationToken);
        var second = route.Draw(request, route.CreateLane(), cancellationToken);

        Assert.Null(first.Image);
        Assert.Equal(NpcSpriteActorTileProducer.NoGeometryReason, first.ReasonKey);
        Assert.Same(first, second);
        Assert.Equal(1, producer.Compositions);
    }

    /// <summary>A composition that throws is not cached: the failure reaches the caller and the next draw composes again.</summary>
    [Fact]
    public void AFailedCompositionIsNotCached()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var producer = new Producer(_recipe, (_, _) => throw new InvalidDataException("A malformed head mesh."));
        var scheduler = new ActorTileScheduler<ActorThumbnailRequest>();
        var route = new ActorTileRoute(producer, _source, scheduler);
        var request = route.CreateRequest(Row(0x00092BD2));

        Assert.Throws<InvalidDataException>(() => route.Draw(request, scheduler.DefaultLane, cancellationToken));
        Assert.Throws<InvalidDataException>(() => route.Draw(request, scheduler.DefaultLane, cancellationToken));

        Assert.Equal(2, producer.Compositions);
        Assert.Equal(0, route.CacheStatistics.Count);
    }

    /// <summary>
    ///     A retired route waits for the composition in flight, refuses to compose anything new, and still serves what it
    ///     has cached.
    /// </summary>
    [Fact]
    public async Task ARetiredRouteWaitsForTheCompositionInFlightAndComposesNothingNew()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var entered = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var producer = new Producer(_recipe, (actor, token) =>
        {
            if (actor.FormId == 0x00000002)
            {
                entered.Set();
                release.Wait(Generous, token);
            }

            return Drawn();
        });
        var scheduler = new ActorTileScheduler<ActorThumbnailRequest>();
        var route = new ActorTileRoute(producer, _source, scheduler);
        var cached = route.Draw(route.CreateRequest(Row(0x00000001)), scheduler.DefaultLane, cancellationToken);
        var inFlight = Task.Run(() => route.Draw(route.CreateRequest(Row(0x00000002)), route.CreateLane(),
            cancellationToken), cancellationToken);
        Assert.True(entered.Wait(Generous, cancellationToken));

        var retirement = route.RetireAsync();
        await Task.Delay(Brief, cancellationToken);
        Assert.False(retirement.IsCompleted);
        Assert.True(route.IsRetired);
        Assert.Throws<OperationCanceledException>(() =>
            route.Draw(route.CreateRequest(Row(0x00000003)), scheduler.DefaultLane, cancellationToken));
        Assert.Same(cached, route.Draw(route.CreateRequest(Row(0x00000001)), scheduler.DefaultLane, cancellationToken));

        release.Set();
        Assert.NotNull((await inFlight.WaitAsync(Generous, cancellationToken)).Image);
        await retirement.WaitAsync(Generous, cancellationToken);
        Assert.Equal(2, producer.Compositions);
        Assert.Same(retirement, route.RetireAsync());
    }

    /// <summary>A request of another source or recipe never reaches this route's cache or producer.</summary>
    [Fact]
    public void ARequestOfAnotherSourceOrRecipeIsRefused()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var producer = new Producer(_recipe);
        var scheduler = new ActorTileScheduler<ActorThumbnailRequest>();
        var route = new ActorTileRoute(producer, _source, scheduler);
        var boone = Row(0x00092BD2);
        var otherSource = Identity("Mod.esp", [4, 5]);
        var otherRecipe = ActorThumbnailRecipe.ActorsTabHead(64, 1.0);

        Assert.Throws<ArgumentException>(() => route.Draw(
            new ActorThumbnailRequest(new ActorThumbnailKey(otherSource, boone.FormId, _recipe), boone),
            scheduler.DefaultLane, cancellationToken));
        Assert.Throws<ArgumentException>(() => route.Draw(
            new ActorThumbnailRequest(new ActorThumbnailKey(_source, boone.FormId, otherRecipe), boone),
            scheduler.DefaultLane, cancellationToken));
        Assert.Equal(0, producer.Compositions);
    }

    /// <summary>Memory pressure and retirement drop cached tiles; a dropped tile composes again when asked for.</summary>
    [Fact]
    public void TrimmingAndClearingDropCachedTiles()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var producer = new Producer(_recipe);
        var scheduler = new ActorTileScheduler<ActorThumbnailRequest>();
        var route = new ActorTileRoute(producer, _source, scheduler);
        var request = route.CreateRequest(Row(0x00092BD2));
        route.Draw(request, scheduler.DefaultLane, cancellationToken);
        Assert.Equal(96 * 96 * 4, route.CacheStatistics.Bytes);

        Assert.Equal(96 * 96 * 4, route.TrimToBytes(0));
        route.Draw(request, scheduler.DefaultLane, cancellationToken);
        route.ClearCache();

        Assert.Equal(0, route.CacheStatistics.Count);
        Assert.Equal(2, producer.Compositions);
    }

    private static NpcListItem Row(uint formId)
    {
        return new NpcListItem(formId, "Editor" + formId, "Name", false, 0x19);
    }

    private static ActorTileResult Drawn()
    {
        return ActorTileResult.Drawn(new DecodedImage(96, 96, new byte[96 * 96 * 4]));
    }

    private ActorThumbnailSourceIdentity Identity(string name, byte[] bytes)
    {
        var plugin = Path.Combine(_root, name);
        File.WriteAllBytes(plugin, bytes);
        var meshes = Path.Combine(_root, name + " - Meshes.bsa");
        File.WriteAllBytes(meshes, [9]);
        var identity = ActorThumbnailSourceIdentity.TryCreate(ActorThumbnailSourceKind.Plugin, [plugin],
            new AssetSourcePlan([new AssetMount(meshes, AssetMountKind.Archive, "fixture")]), null);
        Assert.NotNull(identity);
        return identity;
    }

    /// <summary>A producer that counts its compositions and composes as the test says, a blank 96 px tile by default.</summary>
    /// <param name="recipe">The recipe every key of the route carries.</param>
    /// <param name="compose">What one composition does.</param>
    private sealed class Producer(
        ActorThumbnailRecipe recipe,
        Func<NpcListItem, CancellationToken, ActorTileResult>? compose = null) : IActorTileProducer
    {
        private int _compositions;

        /// <summary>The compositions started.</summary>
        internal int Compositions => Volatile.Read(ref _compositions);

        /// <inheritdoc />
        public ActorThumbnailRecipe Recipe { get; } = recipe;

        /// <inheritdoc />
        public ActorTileResult Render(NpcListItem actor, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _compositions);
            return compose is null ? Drawn() : compose(actor, cancellationToken);
        }
    }
}
