using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds;

/// <summary>
///     The classic world adapter registry and the source Explore &gt; Maps hands the world viewer host (slice S5): which
///     games get the viewer, that a source reads nothing until its first load and reports a failed open from that load,
///     that a two-dimensional game's catalog may not offer a 3D view, and that disposal releases the adapter once.
/// </summary>
public sealed class ClassicWorldAdaptersTests
{
    /// <summary>
    ///     Arena and Redguard are the registered games, each finding its own adapter, and every registered game is a classic
    ///     one (no plugin stream).
    /// </summary>
    [Fact]
    public void Registry_HoldsArenaAndRedguard()
    {
        Assert.Equal(new[] { BethesdaGame.Arena, BethesdaGame.Redguard }, ClassicWorldAdapters.Games.Order());
        Assert.All(ClassicWorldAdapters.Games,
            static game => Assert.False(GameProfiles.For(game).HasPluginRecordStream));
        Assert.Equal(BethesdaGame.Arena, ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.Arena))?.Game);
        Assert.Equal(BethesdaGame.Redguard, ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.Redguard))?.Game);
        Assert.Null(ClassicWorldAdapters.Find(null));
    }

    /// <summary>
    ///     Every other game keeps the classic 2D map pane (or, for a plugin-era game, the World tab): no adapter, no source,
    ///     whatever the install root.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Daggerfall)]
    [InlineData(BethesdaGame.Battlespire)]
    [InlineData(BethesdaGame.Shadowkey)]
    [InlineData(BethesdaGame.Fallout2)]
    [InlineData(BethesdaGame.FalloutTactics)]
    [InlineData(BethesdaGame.OblivionMobile)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Unknown)]
    public void UnregisteredGames_GetNoWorldSource(BethesdaGame game)
    {
        var profile = GameProfiles.For(game);

        Assert.Null(ClassicWorldAdapters.Find(profile));
        Assert.Null(ClassicWorldAdapters.TryOpen(profile, Path.GetTempPath(), 1));
    }

    /// <summary>
    ///     Opening Arena's source reads nothing: a directory that does not exist yields a source (generation, profile and 3D
    ///     capability as given) whose catalog load reports the missing directory, which the host shows in its status line.
    ///     No profile or a blank root yields none; a negative generation is refused.
    /// </summary>
    [Fact]
    public async Task TryOpen_ReadsNothing_AndReportsAFailedOpenFromTheFirstLoad()
    {
        var arena = GameProfiles.For(BethesdaGame.Arena);
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-arena-" + Guid.NewGuid().ToString("N"));

        await using var source = ClassicWorldAdapters.TryOpen(arena, missing, 4);

        Assert.NotNull(source);
        Assert.Same(arena, source.Profile);
        Assert.Equal(missing, source.InstallRoot);
        Assert.Equal(4, source.CurrentGeneration);
        Assert.True(source.OffersScenes);
        await Assert.ThrowsAsync<DirectoryNotFoundException>(async () =>
            await source.LoadCatalogAsync(TestContext.Current.CancellationToken));
        Assert.Null(ClassicWorldAdapters.TryOpen(null, missing, 0));
        Assert.Null(ClassicWorldAdapters.TryOpen(arena, " ", 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ClassicWorldAdapters.TryOpen(arena, missing, -1));
    }

    /// <summary>
    ///     Redguard's source reads nothing when opened either: a missing directory yields a source (with 3D views, Redguard
    ///     being a three-dimensional game) whose catalog load reports it; a browsed map file opens its map entry by name,
    ///     whatever its case, and a terrain or an archive opens nothing.
    /// </summary>
    [Fact]
    public async Task Redguard_OpensLazily_AndMapsItsBrowsedFiles()
    {
        var redguard = GameProfiles.For(BethesdaGame.Redguard);
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-redguard-" + Guid.NewGuid().ToString("N"));

        await using var source = ClassicWorldAdapters.TryOpen(redguard, missing, 2);

        Assert.NotNull(source);
        Assert.Same(redguard, source.Profile);
        Assert.True(source.OffersScenes);
        await Assert.ThrowsAsync<DirectoryNotFoundException>(async () =>
            await source.LoadCatalogAsync(TestContext.Current.CancellationToken));
        Assert.Equal("redguard/map/ISLAND", source.EntryForAsset(@"maps\island.rgm"));
        Assert.Null(source.EntryForAsset(@"maps\ISLAND.WLD"));
        Assert.Null(source.EntryForAsset(@"3dart\ISLAND.ROB"));
    }

    /// <summary>
    ///     The adapter opens on the first load only, with the source's root and generation; a failed open is tried again by
    ///     the next load and then kept.
    /// </summary>
    [Fact]
    public async Task Source_OpensItsAdapterOnce_RetryingAFailedOpen()
    {
        var token = TestContext.Current.CancellationToken;
        var opens = new List<(string Root, long Generation)>();
        var inner = new FakeSource(9, WorldCapabilities.Map2D | WorldCapabilities.Scene3D);
        var fail = true;
        var adapter = new ClassicWorldAdapter(BethesdaGame.Arena, (root, generation) =>
        {
            opens.Add((root, generation));
            if (!fail)
            {
                return inner;
            }

            fail = false;
            throw new DirectoryNotFoundException("not yet");
        }, static _ => null);
        await using var source = new ClassicWorldSource(GameProfiles.For(BethesdaGame.Arena), adapter, "root", 9);

        Assert.Empty(opens);
        await Assert.ThrowsAsync<DirectoryNotFoundException>(async () => await source.LoadCatalogAsync(token));
        var catalog = await source.LoadCatalogAsync(token);
        await source.LoadCatalogAsync(token);

        Assert.Equal([("root", 9L), ("root", 9L)], opens);
        Assert.Equal(2, inner.CatalogLoads);
        Assert.Equal(9, catalog.SourceGeneration);
    }

    /// <summary>
    ///     A two-dimensional game's catalog offering a 3D view is refused, naming the entry; the control: the same game's
    ///     2D-only catalog passes, and so does the 3D catalog for a three-dimensional game.
    /// </summary>
    [Fact]
    public async Task TwoDimensionalGame_RefusesACatalogOfferingA3DView()
    {
        var token = TestContext.Current.CancellationToken;
        var fallout2 = GameProfiles.For(BethesdaGame.Fallout2);
        var both = WorldCapabilities.Map2D | WorldCapabilities.Scene3D;

        await using var refused = Source(fallout2, new FakeSource(1, both));
        await using var flat = Source(fallout2, new FakeSource(1, WorldCapabilities.Map2D));
        await using var arena = Source(GameProfiles.For(BethesdaGame.Arena), new FakeSource(1, both));

        Assert.False(refused.OffersScenes);
        var failure = await Assert.ThrowsAsync<InvalidDataException>(async () => await refused.LoadCatalogAsync(token));
        Assert.Contains("'fake/entry'", failure.Message, StringComparison.Ordinal);
        Assert.Contains("Fallout2", failure.Message, StringComparison.Ordinal);
        Assert.Single((await flat.LoadCatalogAsync(token)).Entries);
        Assert.True(arena.OffersScenes);
        Assert.True(Assert.Single((await arena.LoadCatalogAsync(token)).Entries).HasScene3D);
    }

    /// <summary>
    ///     Disposal disposes the opened adapter once, however often it is called, and later loads are refused without
    ///     opening the adapter again; a source never loaded disposes nothing. An adapter of another game is refused.
    /// </summary>
    [Fact]
    public async Task Dispose_ReleasesTheAdapterOnce_AndRefusesLaterLoads()
    {
        var token = TestContext.Current.CancellationToken;
        var inner = new FakeSource(2, WorldCapabilities.Map2D);
        var opens = 0;
        var adapter = new ClassicWorldAdapter(BethesdaGame.Arena, (_, _) =>
        {
            opens++;
            return inner;
        }, static _ => null);
        await using var source = new ClassicWorldSource(GameProfiles.For(BethesdaGame.Arena), adapter, "root", 2);
        var entry = (await source.LoadCatalogAsync(token)).Entries[0];

        await source.DisposeAsync();
        await source.DisposeAsync();

        Assert.Equal(1, inner.Disposals);
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await source.LoadCatalogAsync(token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await source.LoadMapAsync(entry, token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await source.LoadSceneAsync(entry, token));
        Assert.Equal(1, opens);

        await using var unopened = new ClassicWorldSource(GameProfiles.For(BethesdaGame.Arena), adapter, "root", 3);
        await unopened.DisposeAsync();
        Assert.Equal(1, opens);
        Assert.Equal(1, inner.Disposals);
        Assert.Throws<ArgumentException>(() =>
            new ClassicWorldSource(GameProfiles.For(BethesdaGame.Daggerfall), adapter, "root", 0));
    }

    private static ClassicWorldSource Source(GameProfile profile, FakeSource inner)
    {
        return new ClassicWorldSource(profile, new ClassicWorldAdapter(profile.Game, (_, _) => inner, static _ => null),
            "root", inner.CurrentGeneration);
    }

    /// <summary>A one-entry adapter source that counts its catalog loads and disposals.</summary>
    private sealed class FakeSource(long generation, WorldCapabilities capabilities) : IClassicWorldDocumentSource
    {
        public int CatalogLoads { get; private set; }

        public int Disposals { get; private set; }

        public long CurrentGeneration => generation;

        public ValueTask<WorldCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
        {
            CatalogLoads++;
            return ValueTask.FromResult(new WorldCatalog(generation, [new WorldCatalogGroup("fake", "Fake")],
                [new WorldEntry("fake/entry", "Entry", WorldEntryKind.Level, "fake", capabilities, generation)]));
        }

        public ValueTask<WorldMapPresentation?> LoadMapAsync(WorldEntry entry,
            CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult<WorldMapPresentation?>(null);
        }

        public ValueTask<WorldScenePresentation?> LoadSceneAsync(WorldEntry entry,
            CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult<WorldScenePresentation?>(null);
        }

        public ValueTask DisposeAsync()
        {
            Disposals++;
            return ValueTask.CompletedTask;
        }
    }
}
