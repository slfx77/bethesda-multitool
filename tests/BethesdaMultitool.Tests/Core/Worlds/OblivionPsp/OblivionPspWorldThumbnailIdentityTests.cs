using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Worlds;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>Real reader paths over authored packs: dependency changes, occurrence identity and catalog snapshot safety.</summary>
public sealed class OblivionPspWorldThumbnailIdentityTests
{
    private static readonly Guid WorldId = new("15151515-0000-0000-0000-000000000001");
    private static readonly Guid ZoneId = new("15151515-0000-0000-0000-000000000002");
    private static readonly Guid DictionaryId = new("15151515-0000-0000-0000-000000000003");
    private static readonly string[] Startup = ["BootA", "BootB"];
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ReopenAndRelabel_PreserveIdentity_WhileClassicSourceForwardsIt()
    {
        using var install = new Install();
        var first = await Key(install, generation: 1);
        Assert.Equal(first, await Key(install, generation: 9));

        var profile = GameProfiles.For(BethesdaGame.OblivionPsp);
        var adapter = Assert.IsType<ClassicWorldAdapter>(ClassicWorldAdapters.Find(profile));
        await using var source = new ClassicWorldSource(profile, adapter, install.Root, 17);
        var catalog = await source.LoadCatalogAsync(Token);
        var entry = Entry(catalog);
        var localized = new WorldEntry(entry.Id, "Localized display title", entry.Kind, entry.GroupId,
            entry.Capabilities, entry.SourceGeneration) { Detail = "Translated details" };
        var identity = Assert.IsAssignableFrom<IClassicWorldThumbnailIdentitySource>(source);
        Assert.NotNull(await identity.GetThumbnailKeyAsync(entry, Token));
        Assert.Equal(await identity.GetThumbnailKeyAsync(entry, Token),
            await identity.GetThumbnailKeyAsync(localized, Token));
        await using var direct = OblivionPspWorldDocumentSource.Open(install.Root, 19);
        var directCatalog = await direct.LoadCatalogAsync(Token);
        Assert.Equal(await direct.GetThumbnailKeyAsync(Entry(directCatalog), Token),
            await identity.GetThumbnailKeyAsync(entry, Token));
    }

    [Theory]
    [InlineData("zone")]
    [InlineData("startup")]
    [InlineData("loose")]
    public async Task SameSizedDependencyMutation_ChangesIdentityWithoutChangingDirectory(string dependency)
    {
        using var install = new Install();
        var first = await Key(install);
        var directory = install.Table().Lists[0].DirectorySha256;
        install.Write(zoneColor: dependency == "zone" ? (byte)2 : (byte)1,
            bootColor: dependency == "startup" ? 0xFF404040u : 0xFF202020u,
            looseColor: dependency == "loose" ? 0xFF606060u : 0xFF303030u);
        Assert.Equal(directory, install.Table().Lists[0].DirectorySha256);
        Assert.NotEqual(first, await Key(install));
    }

    /// <summary>
    ///     The recipe names the drawing rule: v2 since the additive switch (psp-zone-export), v3 since the split scene
    ///     (psp-map-and-picking: one instance per drawn placement), so the tiles stored under v1 and v2 are never served
    ///     again. Near misses: the v1 and v2 recipes, under which a saved tile keeps its key though its composition changed.
    /// </summary>
    [Fact]
    public void Recipe_IsVersionThreeSinceTheSplitScene()
    {
        Assert.Equal("bmt/oblivion-psp/map-start/dependencies/v3", OblivionPspWorldThumbnailIdentity.Recipe);
        Assert.NotEqual("bmt/oblivion-psp/map-start/dependencies/v2", OblivionPspWorldThumbnailIdentity.Recipe);
        Assert.NotEqual("bmt/oblivion-psp/map-start/dependencies/v1", OblivionPspWorldThumbnailIdentity.Recipe);
    }

    [Fact]
    public async Task UnusedPackPayload_DoesNotInvalidateIdentity()
    {
        using var install = new Install();
        var first = await Key(install);
        install.Write(unrelated: 99);
        Assert.Equal(first, await Key(install));
    }

    [Fact]
    public async Task StartupOrder_IsPartOfIdentity()
    {
        using var install = new Install();
        Assert.NotEqual(await Key(install), await Key(install, order: ["BootB", "BootA"]));
    }

    [Theory]
    [InlineData("Absent", "missing")]
    [InlineData("Broken", "malformed")]
    public async Task StartupReceipts_RetainMissingAndMalformedOutcomes(string name, string outcome)
    {
        using var install = new Install();
        await using var source = OblivionPspWorldSource.Open(install.Root, 0, install.Table([name]));
        var catalog = await source.LoadCatalogResultAsync(Token);
        var receipt = Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<OblivionPspWorldContentReceipt>>(
            catalog.Persistent.ContentReceipts));
        Assert.Equal(name, receipt.Name);
        Assert.Equal(outcome, receipt.Outcome);
        Assert.Equal(outcome == "missing" ? string.Empty : Convert.ToHexStringLower(SHA256.HashData(new byte[] { 1, 2, 3 })),
            receipt.Sha256);
        Assert.NotNull(await source.GetThumbnailKeyAsync(Entry(catalog.Catalog), Token));
    }

    [Theory]
    [InlineData(false, false, "missing")]
    [InlineData(true, true, "malformed")]
    [InlineData(true, false, "read")]
    public async Task LooseReceipt_DistinguishesAbsentMalformedAndDecoded(bool include, bool malformed, string outcome)
    {
        using var install = new Install();
        install.Write(includeLoose: include, malformedLoose: malformed);
        await using var source = OblivionPspWorldSource.Open(install.Root, 0, install.Table());
        var catalog = await source.LoadCatalogResultAsync(Token);
        Assert.Equal(outcome, catalog.Zones["zone"].LooseDictionaryReceipt.Outcome);
        Assert.NotNull(await source.GetThumbnailKeyAsync(Entry(catalog.Catalog), Token));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GeometryReread_RefusesChangedZoneOrLooseBytes(bool changeLoose)
    {
        using var install = new Install();
        await using var source = OblivionPspWorldSource.Open(install.Root, 0, install.Table());
        var catalog = await source.LoadCatalogResultAsync(Token);
        var entry = Entry(catalog.Catalog);
        var before = await source.GetThumbnailKeyAsync(entry, Token);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Zone(1))), catalog.Zones["zone"].ContentReceipt.Sha256);
        install.Write(zoneColor: changeLoose ? (byte)1 : (byte)2,
            looseColor: changeLoose ? 0xFF606060u : 0xFF303030u);

        var error = await Assert.ThrowsAsync<InvalidDataException>(async () =>
            await source.LoadGeometryAsync(entry, Token));
        Assert.Contains(changeLoose ? "Zone.txd" : "Zone", error.Message, StringComparison.Ordinal);
        Assert.Contains("reload", error.Message, StringComparison.Ordinal);
        Assert.Equal(before, await source.GetThumbnailKeyAsync(entry, Token));
        Assert.NotEqual(before, await Key(install));
    }

    [Fact]
    public async Task EqualZoneBytesInDifferentOccurrences_HaveDifferentIdentities()
    {
        using var install = new Install();
        await using var source = OblivionPspWorldSource.Open(install.Root, 0, install.Table());
        var catalog = await source.LoadCatalogAsync(Token);
        Assert.NotEqual(await source.GetThumbnailKeyAsync(Entry(catalog), Token),
            await source.GetThumbnailKeyAsync(Entry(catalog, "twin"), Token));
    }

    [Fact]
    public async Task StartupMutationAfterCatalog_UsesRetainedSnapshot_AndNextSourceGetsNewIdentity()
    {
        using var install = new Install();
        await using var source = OblivionPspWorldSource.Open(install.Root, 0, install.Table());
        var catalog = await source.LoadCatalogResultAsync(Token);
        var entry = Entry(catalog.Catalog);
        var before = await source.GetThumbnailKeyAsync(entry, Token);
        var originalDictionaries = catalog.Persistent.LoadOrder.Select(static live => live.Dictionary).ToArray();
        install.Write(bootColor: 0xFF808080);
        Assert.NotNull(await source.LoadGeometryAsync(entry, Token));
        Assert.Equal(before, await source.GetThumbnailKeyAsync(entry, Token));
        Assert.Equal(originalDictionaries, catalog.Persistent.LoadOrder.Select(static live => live.Dictionary));
        Assert.NotEqual(before, await Key(install));
    }

    [Fact]
    public async Task DictionariesWithoutOriginalByteReceipts_CannotIssuePersistentIdentity()
    {
        using var install = new Install();
        await using var source = OblivionPspWorldSource.Open(install.Root, 0, install.Table());
        var catalog = await source.LoadCatalogResultAsync(Token);
        var assembled = OblivionPspPersistentDictionaries.From(install.Table().Lists[0],
            catalog.Persistent.LoadOrder, []);
        Assert.Null(OblivionPspWorldThumbnailIdentity.Create(install.Root, catalog.Zones["zone"], assembled));
    }

    [Fact]
    public async Task Requests_RespectUnavailableStaleCancelledAndDisposedSources()
    {
        using var install = new Install();
        await using var source = OblivionPspWorldSource.Open(install.Root, 4, install.Table());
        var catalog = await source.LoadCatalogAsync(Token);
        var entry = Entry(catalog);
        Assert.Null(await source.GetThumbnailKeyAsync(Entry(catalog, "unavailable"), Token));
        var stale = new WorldEntry(entry.Id, entry.Label, entry.Kind, entry.GroupId, entry.Capabilities, 3);
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.GetThumbnailKeyAsync(stale, Token));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await source.GetThumbnailKeyAsync(entry, cancellation.Token));
        await source.DisposeAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await source.GetThumbnailKeyAsync(entry, Token));
    }

    private static async Task<ThumbnailCacheKey> Key(Install install, long generation = 0, string[]? order = null)
    {
        await using var source = OblivionPspWorldSource.Open(install.Root, generation, install.Table(order));
        var catalog = await source.LoadCatalogAsync(Token);
        return Assert.IsType<ThumbnailCacheKey>(await source.GetThumbnailKeyAsync(Entry(catalog), Token));
    }

    private static WorldEntry Entry(WorldCatalog catalog, string name = "zone")
    {
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/" + name, out var entry));
        return entry;
    }

    private static byte[] Zone(byte color) => Concat(Registry(("CZone", 1)),
        Resource(string.Empty, WorldId, "rwID_WORLD", "zones/Test/Zone/w.bsp", TexturedWorld()),
        Entity("CZone", ZoneId, 0, Attach(WorldId), Section("CZone", (6u, new byte[] { color, 0, 0, 255 })),
            Place(Placement(Vector3.Zero))));

    private static byte[] Boot(uint color) => Concat(Registry(("CHud", 0)),
        Resource(string.Empty, DictionaryId, "rwID_TEXDICTIONARY", "boot/x.txd", Dictionary(color, "rock", "moss")));

    private sealed class Install : IDisposable
    {
        public Install()
        {
            Root = Path.Combine(Directory.GetCurrentDirectory(), "TestOutput", "psp-thumbnail-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(Root, "PSP_GAME", "USRDIR"));
            Write();
        }

        public string Root { get; }

        public void Write(byte zoneColor = 1, uint bootColor = 0xFF202020, uint looseColor = 0xFF303030,
            byte unrelated = 5, bool includeLoose = true, bool malformedLoose = false)
        {
            var entries = new List<(string Name, byte[] Data)>
            {
                ("BootA", Boot(bootColor)), ("BootB", Boot(0xFF101010)), ("Zone", Zone(zoneColor)),
                ("Twin", Zone(zoneColor)), ("Broken", [1, 2, 3]), ("Unused", [unrelated, 0, 0]),
                ("Unavailable", Concat(Registry(("CZone", 1)), Entity("CZone", ZoneId, 0)))
            };
            if (includeLoose)
                entries.Add(("Zone.txd", malformedLoose ? [1, 2, 3] : Dictionary(looseColor, "rock", "moss")));
            File.WriteAllBytes(Path.Combine(Root, "PSP_GAME", "USRDIR", "GR.ARC"), Pack(entries.ToArray()));
        }

        public OblivionPspPersistentStreamTable Table(string[]? order = null)
        {
            using var install = OblivionPspWorldInstall.Open(Root);
            return new OblivionPspPersistentStreamTable([
                new OblivionPspPersistentStreamList("authored test", install.Archive.DirectorySha256,
                    order ?? Startup, "authored", "authored", "authored test")]);
        }

        public void Dispose() => Directory.Delete(Root, recursive: true);
    }
}
