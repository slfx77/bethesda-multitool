using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds;

/// <summary>
///     The Assets tree leaves of a real layered mount map to their world entries (assets preview rework, design 2.2): the
///     synthetic Oblivion PSP build tree, opened as Explore opens it (<see cref="AssetBrowseSession.TryOpenGameRoot" />),
///     shows GR.ARC's members at the tree root, labeled with the pack as their source, and the leaf's layer source is what
///     maps them; the catalog decides which are zones.
/// </summary>
public sealed class ClassicWorldAssetEntryTests
{
    private const string Alpha = "oblivion-psp/zone/alpha";
    private const string Delta = "oblivion-psp/zone/delta";
    private const string Gamma = "oblivion-psp/zone/gamma";

    /// <summary>
    ///     A classic 2D state that says every file opens: a source with a world adapter never asks it, so the members map
    ///     through their layer source alone.
    /// </summary>
    private static readonly Func<AssetNode, AssetLevel2DOpenState> Every2DFileOpens =
        static _ => AssetLevel2DOpenState.Opens;

    /// <summary>
    ///     Alpha is a root leaf whose source is GR.ARC and maps to its zone; the loose dictionary Delta.txd maps to Delta;
    ///     with the catalog loaded, Gamma (a zone whose CZone attaches no world) is a target without a view that keeps its
    ///     reason, and BootSequence (no CZone) none. ⛔ Control: the same paths without the GR.ARC layer source map to
    ///     nothing, so the layer source, not the name, decides; and a 2D state that says every file opens adds no target
    ///     (Alpha before the catalog, BootSequence), since a source with a world adapter never asks it.
    /// </summary>
    [Fact]
    public async Task ABuildTree_MapsItsRootPackMembersThroughTheirLayerSource()
    {
        using var install = OblivionPspDiscTestData.CreateInstall();
        using var session = AssetBrowseSession.TryOpenGameRoot(install.Root);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.OblivionPsp, session.Profile?.Game);
        await using var world = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 5);
        Assert.NotNull(world);

        var alpha = RootLeaf(session, "Alpha");
        var delta = RootLeaf(session, "Delta.txd");
        var gamma = RootLeaf(session, "Gamma");
        var boot = RootLeaf(session, "BootSequence");
        Assert.EndsWith("GR.ARC", alpha.Source, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(Alpha, world.EntryForAsset(alpha.VirtualPath, alpha.Source));
        Assert.Equal(Delta, world.EntryForAsset(delta.VirtualPath, delta.Source));
        Assert.Null(world.EntryForAsset(alpha.VirtualPath));
        Assert.Null(world.EntryForAsset(boot.VirtualPath));

        // Before the catalog: the mapping names every member, so none is a map yet.
        Assert.Null(AssetMapTarget.Resolve(alpha, true, world, null, Every2DFileOpens));

        var catalog = await world.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(new AssetMapTarget(AssetMapTargetKind.WorldEntry, Alpha, true, null, false),
            AssetMapTarget.Resolve(alpha, true, world, catalog, Every2DFileOpens));
        Assert.Equal(new AssetMapTarget(AssetMapTargetKind.WorldEntry, Delta, true, null, false),
            AssetMapTarget.Resolve(delta, true, world, catalog, Every2DFileOpens));
        Assert.Equal(new AssetMapTarget(AssetMapTargetKind.WorldEntry, Gamma, false,
                "its CZone entity attaches no rwID_WORLD resource of the entry", false),
            AssetMapTarget.Resolve(gamma, true, world, catalog, Every2DFileOpens));
        Assert.Null(AssetMapTarget.Resolve(boot, true, world, catalog, Every2DFileOpens));
        Assert.Empty(ClassicWorldAssetRecall.Check(catalog, Produced(session, world), static _ => false).Failures);
    }

    /// <summary>
    ///     The same install as an image opens as one archive, so GR.ARC is one opaque leaf and no zone has a node: the
    ///     per-entry rule the corpus measurement uses expects every zone's miss, since no leaf carries a zone's name.
    ///     ⛔ Control: without the rule every zone fails, and the tree above recalls every zone.
    /// </summary>
    [Fact]
    public async Task AnImageInstall_HasNoZoneNode()
    {
        using var install = OblivionPspDiscTestData.CreateInstall();
        using var disc = OblivionPspDiscTestData.CreateDisc(install.Root);
        using var session = AssetBrowseSession.TryOpenGameArchive(disc.Image);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.OblivionPsp, session.Profile?.Game);
        await using var world = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 6);
        Assert.NotNull(world);
        var catalog = await world.LoadCatalogAsync(TestContext.Current.CancellationToken);

        var leaves = AssetTreeWalk.Leaves(session.Root).ToArray();
        Assert.Contains(leaves, static leaf => leaf.Name.Equals("GR.ARC", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(leaves, static leaf => leaf.Name.Equals("Alpha", StringComparison.OrdinalIgnoreCase));
        var produced = Produced(session, world);
        Assert.Empty(produced);
        var recall = ClassicWorldAssetRecall.Check(catalog, produced,
            ClassicWorldAssetRecall.MissesHiddenFrom(leaves.Select(static leaf => leaf.Name)));
        Assert.True(recall.Passed);
        Assert.Equal(4, recall.ExpectedMisses.Count);
        Assert.Equal(4, ClassicWorldAssetRecall.Check(catalog, produced, static _ => false).Failures.Count);
    }

    /// <summary>A leaf at the tree root, by name.</summary>
    /// <param name="session">The session.</param>
    /// <param name="name">The leaf's name.</param>
    /// <returns>The leaf.</returns>
    private static AssetNode RootLeaf(AssetBrowseSession session, string name)
    {
        return Assert.Single(session.Root.Children,
            child => child.Kind != AssetNodeKind.Folder && child.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Every entry identity a leaf of the tree maps to, with its layer source.</summary>
    /// <param name="session">The session.</param>
    /// <param name="world">The world.</param>
    /// <returns>The identities.</returns>
    private static HashSet<string> Produced(AssetBrowseSession session, ClassicWorldSource world)
    {
        return AssetTreeWalk.Leaves(session.Root)
            .Select(leaf => world.EntryForAsset(leaf.VirtualPath, leaf.Source))
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
    }
}
