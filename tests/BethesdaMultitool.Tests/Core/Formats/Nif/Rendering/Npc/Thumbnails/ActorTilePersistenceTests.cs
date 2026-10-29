using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc.Thumbnails;

/// <summary>
///     Pins the actor tile disk cache end to end through the CPU producer (plan slice A4), with a counting stand-in for
///     the actor service and real storage in temporary directories: a second open serves the stored tile without
///     composing anything; a tile drawn before the records' identity is ready stays session-only; a changed input or
///     changed records compose again; and each refusal draws the tile but stores nothing.
/// </summary>
public sealed class ActorTilePersistenceTests : IDisposable
{
    private const uint Boone = 0x00092BD2;
    private static readonly DateTime Stamp = new(2024, 1, 2, 3, 4, 5, DateTimeKind.Utc);
    private static readonly ActorThumbnailRecipe Recipe = ActorThumbnailRecipe.ActorsTabHead(96, 1.0);
    private static readonly NpcListItem BooneRow = new(Boone, "CraigBoone", "Boone", false, 0x19);
    private static readonly byte[] RewrittenMaster = [9, 9, 9, 9];

    private readonly string _master;
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "BMT-ActorTilePersistence-" + Guid.NewGuid().ToString("N"));

    public ActorTilePersistenceTests()
    {
        Directory.CreateDirectory(_root);
        _master = Path.Combine(_root, "FalloutNV.esm");
        File.WriteAllBytes(_master, [1, 2, 3, 4]);
        File.SetLastWriteTimeUtc(_master, Stamp);
    }

    private string ThumbnailDirectory => Path.Combine(_root, "thumbnails");

    private string ManifestDirectory => Path.Combine(_root, "manifests");

    public void Dispose()
    {
        Directory.Delete(_root, recursive: true);
    }

    /// <summary>The first open composes and stores; a second open serves the same pixels and composes nothing.</summary>
    [Fact]
    public async Task ASecondOpenServesTheStoredTileWithoutComposing()
    {
        var first = new CountingComposer();
        using (var open = await OpenAsync())
        {
            var drawn = Render(first, open, BooneRow);
            Assert.Equal(1, first.StatedCompositions);
            Assert.Equal(1, open.Stores);
            Assert.Equal(Pixels(Boone), drawn.Image!.Pixels.ToArray());
        }

        var second = new CountingComposer();
        using var reopened = await OpenAsync();
        var served = Render(second, reopened, BooneRow);

        Assert.Equal(0, second.Compositions);
        Assert.Equal(1, reopened.Hits);
        Assert.Equal(Pixels(Boone), served.Image!.Pixels.ToArray());
    }

    /// <summary>The native recipe reuses the existing content-verified store, remains distinct from CPU tiles, and rechecks texture hashes.</summary>
    [Fact]
    public async Task NativeRecipeReopensOnlyWithUnchangedDependencies()
    {
        var nativeRecipe = ActorThumbnailRecipe.ActorsTabFullNative(96, 1.0);
        var composer = new CountingComposer();
        var token = TestContext.Current.CancellationToken;
        var composition = composer.RenderNpcWithDependencies(Boone, nativeRecipe, token);
        using (var first = await OpenAsync(nativeRecipe))
        {
            Assert.True(first.TryStore(BooneRow, composition, new DecodedImage(2, 2, Pixels(Boone)), token));
        }

        using (var reopened = await OpenAsync(nativeRecipe))
        {
            var image = reopened.TryLoad(BooneRow, composer, token);
            Assert.NotNull(image);
            Assert.Equal(Pixels(Boone), image.Pixels.ToArray());
            Assert.Equal(1, reopened.Hits);
        }
        using (var cpu = await OpenAsync())
        {
            Assert.Null(cpu.TryLoad(BooneRow, composer, token));
        }
        using var changed = await OpenAsync(nativeRecipe);
        var changedTexture = new CountingComposer(dependency => dependency.Kind == ActorTileDependencyKind.TextureRead
            ? dependency with { PayloadSha256 = Sha256(99) } : dependency);
        Assert.Null(changed.TryLoad(BooneRow, changedTexture, token));
        Assert.Equal(1, changed.VerificationMisses);
        Assert.Equal(0, changed.Hits);
    }

    /// <summary>
    ///     The first native request on a fresh open waits for record identity before looking up real stored pixels,
    ///     so its capture callback never runs. Canceling that wait releases the fixed worker without canceling the
    ///     shared hasher; a later request still hits. This checks storage and worker ordering, not native pixel rendering.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeFirstLookupWaitsForIdentityWithoutCapturing(bool cancelFirst)
    {
        var recipe = ActorThumbnailRecipe.ActorsTabFullNative(96, 1.0);
        var composer = new CountingComposer();
        var token = TestContext.Current.CancellationToken;
        using (var first = await OpenAsync(recipe))
        {
            var composition = composer.RenderNpcWithDependencies(Boone, recipe, token);
            Assert.True(first.TryStore(BooneRow, composition, new DecodedImage(2, 2, Pixels(Boone)), token));
        }

        using var release = new ManualResetEventSlim();
        var hashing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var hashes = 0;
        using var reopened = new ActorTilePersistence(Records(), ActorTileRefusal.None, recipe, Thumbnails(), Manifests(),
            ActorTilePersistentKeys.CodeIdentity, (records, cancellationToken) =>
            {
                Interlocked.Increment(ref hashes);
                hashing.SetResult();
                release.Wait(cancellationToken);
                var content = ActorSourceContent.TryCompute(records, cancellationToken, out var refusal);
                return (content, refusal);
            });
        var captures = 0;
        await using var worker = new NativeCaptureWorker<NpcListItem, DecodedImage>((actor, cancellationToken) =>
        {
            if (reopened.WaitForContent(cancellationToken) == ActorTileRefusal.None &&
                reopened.TryLoad(actor, composer, cancellationToken) is { } stored)
            {
                return stored;
            }

            Interlocked.Increment(ref captures);
            return new DecodedImage(2, 2, Pixels(actor.FormId));
        }, static () => { });
        using var requestCancellation = CancellationTokenSource.CreateLinkedTokenSource(token);
        var request = Task.Run(() => worker.Render(BooneRow, requestCancellation.Token), token);
        try
        {
            await hashing.Task.WaitAsync(token);
            Assert.False(request.IsCompleted);
            Assert.Equal(0, captures);
            Assert.Equal(0, reopened.Hits);
            Assert.Equal(0, reopened.Misses);
            if (cancelFirst)
            {
                requestCancellation.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await request);
                Assert.False(reopened.ContentSettled.IsCompleted);
                Assert.Equal(0, captures);
            }

            release.Set();
            var served = cancelFirst
                ? await Task.Run(() => worker.Render(BooneRow, token), token)
                : await request;
            Assert.Equal(Pixels(Boone), served.Pixels.ToArray());
            Assert.Equal(0, captures);
            Assert.Equal(1, hashes);
            Assert.Equal(1, reopened.Hits);
            Assert.Equal(0, reopened.Misses);
            Assert.Equal(0, reopened.VerificationMisses);
            Assert.Equal(0, reopened.Stores);
        }
        finally
        {
            release.Set();
        }
    }

    /// <summary>A refused open settles immediately without starting record hashing or touching storage.</summary>
    [Fact]
    public void ARefusedNativeLookupNeverStartsHashing()
    {
        var hashes = 0;
        using var open = new ActorTilePersistence(Records(), ActorTileRefusal.UnreviewedGame,
            ActorThumbnailRecipe.ActorsTabFullNative(96, 1.0), Thumbnails(), Manifests(), Guid.Empty,
            (_, _) =>
            {
                Interlocked.Increment(ref hashes);
                return (null, ActorTileRefusal.SourceUnreadable);
            });

        Assert.Equal(ActorTileRefusal.UnreviewedGame, open.WaitForContent(TestContext.Current.CancellationToken));
        Assert.Equal(0, hashes);
        Assert.Equal(0, open.Hits);
        Assert.Equal(0, open.Stores);
        Assert.Equal(0, StoredTileCount());
    }

    /// <summary>
    ///     A creature tile (plan slice A7) persists the same way under its own record kind: a second open serves it
    ///     without composing, and an NPC row that happened to carry the same FormID would not be served its pixels.
    /// </summary>
    [Fact]
    public async Task ASecondOpenServesAStoredCreatureTileUnderItsOwnKind()
    {
        var deathclaw = new NpcListItem(Boone, "CrDeathClaw", "Deathclaw", @"creatures\deathclaw\deathclaw.nif",
            "Monster");
        using (var open = await OpenAsync())
        {
            Render(new CountingComposer(), open, deathclaw);
            Assert.Equal(1, open.Stores);
        }

        var composer = new CountingComposer();
        using var reopened = await OpenAsync();
        var served = Render(composer, reopened, deathclaw);
        Assert.Equal(0, composer.Compositions);
        Assert.Equal(Pixels(Boone), served.Image!.Pixels.ToArray());

        Render(composer, reopened, BooneRow);
        Assert.Equal(1, composer.StatedCompositions);
        Assert.Equal(1, reopened.Hits);
    }

    /// <summary>
    ///     Until the records' content identity is ready, a tile composes the plain way and is not stored; once it is ready
    ///     the next tile composes with its inputs stated and is stored.
    /// </summary>
    [Fact]
    public async Task ATileDrawnBeforeTheIdentityIsReadyStaysSessionOnly()
    {
        using var release = new ManualResetEventSlim();
        var composer = new CountingComposer();
        using var open = new ActorTilePersistence(Records(), ActorTileRefusal.None, Recipe, Thumbnails(), Manifests(),
            Guid.Empty, (records, token) =>
            {
                release.Wait(token);
                var content = ActorSourceContent.TryCompute(records, token, out var refusal);
                return (content, refusal);
            });

        Assert.Equal(ActorTileRefusal.IdentityPending, open.CurrentRefusal);
        Render(composer, open, BooneRow);
        Assert.Equal(1, composer.PlainCompositions);
        Assert.Equal(0, composer.StatedCompositions);
        Assert.Equal(1, open.Refused(ActorTileRefusal.IdentityPending));
        Assert.Equal(0, StoredTileCount());

        release.Set();
        await open.ContentSettled.WaitAsync(TestContext.Current.CancellationToken);
        Render(composer, open, BooneRow);

        Assert.Equal(1, composer.StatedCompositions);
        Assert.Equal(1, open.Stores);
        Assert.Equal(1, StoredTileCount());
    }

    /// <summary>A stored input that changed since is caught by verification: the tile composes again and is restored.</summary>
    [Fact]
    public async Task AChangedInputComposesAgain()
    {
        using (var open = await OpenAsync())
        {
            Render(new CountingComposer(), open, BooneRow);
        }

        var composer = new CountingComposer(dependency => dependency.Kind == ActorTileDependencyKind.TextureRead
            ? dependency with { PayloadSha256 = Sha256(99) }
            : dependency);
        using var reopened = await OpenAsync();
        Render(composer, reopened, BooneRow);

        Assert.Equal(1, reopened.VerificationMisses);
        Assert.Equal(0, reopened.Hits);
        Assert.Equal(1, composer.StatedCompositions);
        Assert.Equal(1, reopened.Stores);
    }

    /// <summary>Records rewritten at the same length and write time give a new manifest key: nothing old is served.</summary>
    [Fact]
    public async Task ChangedRecordsMiss()
    {
        using (var open = await OpenAsync())
        {
            Render(new CountingComposer(), open, BooneRow);
        }

        await File.WriteAllBytesAsync(_master, RewrittenMaster, TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(_master, Stamp);
        var composer = new CountingComposer();
        using var reopened = await OpenAsync();
        Render(composer, reopened, BooneRow);

        Assert.Equal(1, reopened.Misses);
        Assert.Equal(0, reopened.Hits);
        Assert.Equal(1, composer.StatedCompositions);
    }

    /// <summary>Each open-wide refusal draws the tile the plain way and stores nothing.</summary>
    [Theory]
    [InlineData(ActorTileRefusal.MemoryDump)]
    [InlineData(ActorTileRefusal.SourceUnstated)]
    [InlineData(ActorTileRefusal.NoDependencyReceipts)]
    [InlineData(ActorTileRefusal.UnreviewedGame)]
    [InlineData(ActorTileRefusal.StorageUnavailable)]
    internal async Task AnOpenThatCannotPersistStoresNothing(ActorTileRefusal expected)
    {
        var hashes = 0;
        var records = expected switch
        {
            ActorTileRefusal.MemoryDump => ActorRecordSources.Capture(ActorThumbnailSourceKind.MemoryDump,
                [_master, _master]),
            ActorTileRefusal.SourceUnstated => ActorRecordSources.Capture(ActorThumbnailSourceKind.Plugin,
                [Path.Combine(_root, "Missing.esm")]),
            _ => Records()
        };
        var composer = new CountingComposer();
        var dependencyRefusal = expected is ActorTileRefusal.NoDependencyReceipts or ActorTileRefusal.UnreviewedGame
            ? expected
            : ActorTileRefusal.None;
        using var open = new ActorTilePersistence(records, dependencyRefusal, Recipe,
            expected == ActorTileRefusal.StorageUnavailable ? null : Thumbnails(), Manifests(), Guid.Empty,
            (sources, token) =>
            {
                Interlocked.Increment(ref hashes);
                var content = ActorSourceContent.TryCompute(sources, token, out var refusal);
                return (content, refusal);
            });
        await open.ContentSettled.WaitAsync(TestContext.Current.CancellationToken);

        var drawn = Render(composer, open, BooneRow);

        Assert.Equal(expected, open.CurrentRefusal);
        Assert.Equal(0, hashes);
        Assert.NotNull(drawn.Image);
        Assert.Equal(1, composer.PlainCompositions);
        Assert.Equal(0, composer.StatedCompositions);
        Assert.Equal(1, open.Refused(expected));
        Assert.Equal(0, StoredTileCount());
    }

    /// <summary>A records hasher that refuses (changed or unreadable files) turns the whole open off.</summary>
    [Theory]
    [InlineData(ActorTileRefusal.SourceChanged)]
    [InlineData(ActorTileRefusal.SourceUnreadable)]
    internal async Task ARefusedRecordsIdentityTurnsTheOpenOff(ActorTileRefusal refusal)
    {
        var composer = new CountingComposer();
        using var open = new ActorTilePersistence(Records(), ActorTileRefusal.None, Recipe, Thumbnails(), Manifests(),
            Guid.Empty, (_, _) => (null, refusal));
        await open.ContentSettled.WaitAsync(TestContext.Current.CancellationToken);

        Render(composer, open, BooneRow);

        Assert.Equal(refusal, open.CurrentRefusal);
        Assert.Equal(1, composer.PlainCompositions);
        Assert.Equal(0, StoredTileCount());
    }

    /// <summary>A composition whose inputs cannot be stated, or that ran under changed rasterizer switches, is drawn, not stored.</summary>
    [Theory]
    [InlineData(ActorTileRefusal.IncompleteDependencies)]
    [InlineData(ActorTileRefusal.RasterizerSwitches)]
    [InlineData(ActorTileRefusal.NativeRenderingProfile)]
    internal async Task AnUnstatedCompositionIsDrawnButNotStored(ActorTileRefusal refusal)
    {
        var composer = new CountingComposer { Unstated = refusal };
        using var open = await OpenAsync();

        var drawn = Render(composer, open, BooneRow);

        Assert.Equal(Pixels(Boone), drawn.Image!.Pixels.ToArray());
        Assert.Equal(1, composer.StatedCompositions);
        Assert.Equal(0, open.Stores);
        Assert.Equal(1, open.Refused(refusal));
        Assert.Equal(0, StoredTileCount());
    }

    /// <summary>A pixel store that cannot be opened refuses the store; the tile is still drawn.</summary>
    [Fact]
    public async Task AnUnavailablePixelStoreRefusesTheStore()
    {
        await File.WriteAllTextAsync(ThumbnailDirectory, "not a directory", TestContext.Current.CancellationToken);
        var composer = new CountingComposer();
        using var open = await OpenAsync();

        var drawn = Render(composer, open, BooneRow);

        Assert.NotNull(drawn.Image);
        Assert.Equal(0, open.Stores);
        Assert.Equal(1, open.Refused(ActorTileRefusal.StorageUnavailable));
    }

    /// <summary>
    ///     A cache turned off in Settings serves nothing and saves nothing: a tile stored before is composed again, the
    ///     refusal is counted as Off (not as a storage failure) and no tile file is left. Near misses: a cache that still
    ///     serves the old tile (one hit), or Off counted as StorageUnavailable.
    /// </summary>
    [Fact]
    public async Task AnOffCacheDrawsTilesWithoutReadingOrSaving()
    {
        var token = TestContext.Current.CancellationToken;
        using (var open = await OpenAsync())
        {
            Render(new CountingComposer(), open, BooneRow);
            Assert.Equal(1, open.Stores);
        }

        Assert.True(Thumbnails().ApplyLimit(ThumbnailCacheLimit.Off, null, token).Succeeded);
        var composer = new CountingComposer();
        using var reopened = await OpenAsync();

        var drawn = Render(composer, reopened, BooneRow);

        Assert.Equal(Pixels(Boone), drawn.Image!.Pixels.ToArray());
        Assert.Equal(0, reopened.Hits);
        Assert.Equal(1, composer.StatedCompositions);
        Assert.Equal(0, reopened.Stores);
        Assert.Equal(1, reopened.Refused(ActorTileRefusal.StorageOff));
        Assert.Equal(0, reopened.Refused(ActorTileRefusal.StorageUnavailable));
        Assert.Equal(0, StoredTileCount());
    }

    /// <summary>
    ///     A cache at its limit keeps what it has and saves nothing new: the tile is drawn, counted as Full, and every
    ///     saved thumbnail stays. Near misses: the former eviction (the first saved key gone, the tile stored) and a full
    ///     cache counted as StorageUnavailable.
    /// </summary>
    [Fact]
    public async Task AFullCacheDrawsTilesWithoutEvicting()
    {
        var token = TestContext.Current.CancellationToken;
        var limit = ThumbnailCacheLimit.FromSteps(1);
        var owner = Thumbnails();
        Assert.True(owner.ApplyLimit(limit, null, token).Succeeded);
        var storage = owner.TryOpen(token);
        Assert.NotNull(storage);
        var first = new ThumbnailCacheKey(Encoding.UTF8.GetBytes("fill-0"));
        var stored = 0;
        for (var index = 0; stored < limit.EntryBound && index < 64 * limit.EntryBound; index++)
        {
            var key = index == 0 ? first : new ThumbnailCacheKey(Encoding.UTF8.GetBytes("fill-" + index));
            var outcome = storage.Store(key, new DecodedImage(1, 1, new byte[] { 1, 2, 3, 4 }), token);
            Assert.True(outcome is ThumbnailStoreOutcome.Stored or ThumbnailStoreOutcome.Full, outcome.ToString());
            if (outcome == ThumbnailStoreOutcome.Stored)
            {
                stored++;
            }
        }

        Assert.Equal(limit.EntryBound, stored);
        using var open = await OpenAsync();

        var drawn = Render(new CountingComposer(), open, BooneRow);

        Assert.Equal(Pixels(Boone), drawn.Image!.Pixels.ToArray());
        Assert.Equal(0, open.Stores);
        Assert.Equal(1, open.Refused(ActorTileRefusal.StorageFull));
        Assert.Equal(0, open.Refused(ActorTileRefusal.StorageUnavailable));
        Assert.Equal(limit.EntryBound, StoredTileCount());
        Assert.NotNull(storage.TryRead(first, token));
    }

    /// <summary>
    ///     How a store outcome is counted. A null open is Off only when the owner reports no error (the owner opens
    ///     nothing while Off, and keeps the reason of a failed open); a tile too large for the current limit counts as
    ///     Full because a higher limit would take it.
    /// </summary>
    [Theory]
    [InlineData(ThumbnailStoreOutcome.Stored, null, ActorTileRefusal.None)]
    [InlineData(ThumbnailStoreOutcome.AlreadyStored, null, ActorTileRefusal.None)]
    [InlineData(ThumbnailStoreOutcome.Full, null, ActorTileRefusal.StorageFull)]
    [InlineData(ThumbnailStoreOutcome.TooLarge, null, ActorTileRefusal.StorageFull)]
    [InlineData(ThumbnailStoreOutcome.Off, null, ActorTileRefusal.StorageOff)]
    [InlineData(ThumbnailStoreOutcome.Unavailable, null, ActorTileRefusal.StorageUnavailable)]
    [InlineData(null, null, ActorTileRefusal.StorageOff)]
    [InlineData(null, "The folder is locked.", ActorTileRefusal.StorageUnavailable)]
    internal void AStoreOutcomeMapsToItsRefusal(ThumbnailStoreOutcome? outcome, string? ownerError,
        ActorTileRefusal expected)
    {
        Assert.Equal(expected, ActorTilePersistence.StoreRefusal(outcome, ownerError));
    }

    /// <summary>A store interrupted by cancellation keeps the drawn tile and stores nothing.</summary>
    [Fact]
    public async Task ACancelledStoreStoresNothing()
    {
        using var open = await OpenAsync();
        var composer = new CountingComposer();
        var composition = composer.RenderNpcWithDependencies(Boone, Recipe, TestContext.Current.CancellationToken);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        var stored = open.TryStore(BooneRow, composition,
            new DecodedImage(2, 2, Pixels(Boone)), cancelled.Token);

        Assert.False(stored);
        Assert.Equal(0, open.Stores);
        Assert.Equal(0, StoredTileCount());
    }

    /// <summary>
    ///     The open-wide rule: a generation, a dump, unstated records, then the service's own refusal (receipt-less
    ///     archives or an unreviewed game), in that order.
    /// </summary>
    [Fact]
    public void TheOpenWideRuleRefusesInOrder()
    {
        const ActorTileRefusal none = ActorTileRefusal.None;
        Assert.Equal(ActorTileRefusal.InventoryGeneration,
            ActorTilePersistence.Evaluate(ActorThumbnailSourceKind.Plugin, true, none, hasGeneration: true));
        Assert.Equal(ActorTileRefusal.InventoryGeneration, ActorTilePersistence.Evaluate(
            ActorThumbnailSourceKind.MemoryDump, false, ActorTileRefusal.NoDependencyReceipts, hasGeneration: true));
        Assert.Equal(ActorTileRefusal.MemoryDump,
            ActorTilePersistence.Evaluate(ActorThumbnailSourceKind.MemoryDump, true, none, hasGeneration: false));
        Assert.Equal(ActorTileRefusal.SourceUnstated,
            ActorTilePersistence.Evaluate(ActorThumbnailSourceKind.LoadOrder, false, none, hasGeneration: false));
        Assert.Equal(ActorTileRefusal.NoDependencyReceipts, ActorTilePersistence.Evaluate(
            ActorThumbnailSourceKind.Plugin, true, ActorTileRefusal.NoDependencyReceipts, hasGeneration: false));
        Assert.Equal(ActorTileRefusal.UnreviewedGame, ActorTilePersistence.Evaluate(
            ActorThumbnailSourceKind.Plugin, true, ActorTileRefusal.UnreviewedGame, hasGeneration: false));
        Assert.Equal(none,
            ActorTilePersistence.Evaluate(ActorThumbnailSourceKind.LoadOrder, true, none, hasGeneration: false));
    }

    private static ActorTileResult Render(IActorSpriteComposer composer, ActorTilePersistence persistence,
        NpcListItem actor)
    {
        return new NpcSpriteActorTileProducer(composer, Recipe, persistence)
            .Render(actor, TestContext.Current.CancellationToken);
    }

    private static byte[] Pixels(uint formId)
    {
        var pixels = new byte[2 * 2 * 4];
        for (var index = 0; index < pixels.Length; index++)
        {
            pixels[index] = (byte)(formId + (uint)index * 17);
        }

        return pixels;
    }

    private static string Sha256(byte value)
    {
        return Convert.ToHexStringLower(SHA256.HashData([value]));
    }

    private async Task<ActorTilePersistence> OpenAsync(ActorThumbnailRecipe? recipe = null)
    {
        var open = ActorTilePersistence.Begin(Records(), ActorTileRefusal.None, recipe ?? Recipe, Thumbnails(), Manifests());
        await open.ContentSettled.WaitAsync(TestContext.Current.CancellationToken);
        Assert.Equal(ActorTileRefusal.None, open.CurrentRefusal);
        return open;
    }

    private ActorRecordSources Records()
    {
        return ActorRecordSources.Capture(ActorThumbnailSourceKind.Plugin, [_master]);
    }

    private ApplicationThumbnailCache Thumbnails()
    {
        return new ApplicationThumbnailCache("BmtActorTileTests", ThumbnailDirectory);
    }

    private ActorTileManifestStore Manifests()
    {
        return new ActorTileManifestStore(ManifestDirectory);
    }

    private int StoredTileCount()
    {
        return Directory.Exists(ThumbnailDirectory) && !File.Exists(ThumbnailDirectory)
            ? Directory.EnumerateFiles(ThumbnailDirectory, "*.thumb", SearchOption.AllDirectories).Count()
            : 0;
    }

    /// <summary>
    ///     The actor service as the producer sees it: 2 x 2 pixels derived from the FormID, a fixed statement of two
    ///     inputs, and a reader that reports each input as the world now has it (unchanged unless told otherwise).
    /// </summary>
    private sealed class CountingComposer(Func<ActorTileDependency, ActorTileDependency>? world = null)
        : IActorSpriteComposer, IActorTileDependencyReader
    {
        private readonly Func<ActorTileDependency, ActorTileDependency> _world = world ?? (static dependency => dependency);
        private int _plain;
        private int _stated;

        internal ActorTileRefusal Unstated { get; init; }

        internal int PlainCompositions => _plain;

        internal int StatedCompositions => _stated;

        internal int Compositions => _plain + _stated;

        public IActorTileDependencyReader DependencyReader => this;

        public SpriteResult RenderNpc(uint formId, ActorThumbnailRecipe recipe, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _plain);
            return Sprite(formId);
        }

        public ActorSpriteComposition RenderNpcWithDependencies(uint formId, ActorThumbnailRecipe recipe,
            CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _stated);
            if (Unstated != ActorTileRefusal.None)
            {
                return ActorSpriteComposition.FromUnstated(Sprite(formId), Unstated);
            }

            var dependencies = ActorTileDependencySet.FromItems(
            [
                new ActorTileDependency(ActorTileDependencyKind.MeshRead, @"meshes\characters\head\headhuman.nif", 0,
                    ActorTileDependencyOutcome.Read, Sha256(1)),
                new ActorTileDependency(ActorTileDependencyKind.TextureRead, @"textures\characters\face.dds", 0,
                    ActorTileDependencyOutcome.Read, Sha256(2))
            ]);
            return ActorSpriteComposition.Stated(Sprite(formId), dependencies!);
        }

        public SpriteResult RenderCreature(uint formId, ActorThumbnailRecipe recipe,
            CancellationToken cancellationToken)
        {
            return RenderNpc(formId, recipe, cancellationToken);
        }

        public ActorSpriteComposition RenderCreatureWithDependencies(uint formId, ActorThumbnailRecipe recipe,
            CancellationToken cancellationToken)
        {
            return RenderNpcWithDependencies(formId, recipe, cancellationToken);
        }

        public ActorTileDependency Observe(ActorTileDependency dependency, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return _world(dependency);
        }

        private static SpriteResult Sprite(uint formId)
        {
            return new SpriteResult
            {
                Pixels = Pixels(formId),
                Width = 2,
                Height = 2,
                BoundsWidth = 1,
                BoundsHeight = 1,
                HasTexture = true
            };
        }
    }
}
