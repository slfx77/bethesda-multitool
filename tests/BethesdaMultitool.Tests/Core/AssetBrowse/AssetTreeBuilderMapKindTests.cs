using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Rendering.Level2D;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the map classification the owner's GUI review of 4964e49b asked for: a level the Assets pane previews as a map
///     counts and tiles as a <see cref="AssetNodeKind.Map" />, not Other. Redguard's <c>maps</c> folder read "Maps 4, Other
///     32" in the type filter (the 27 <c>.RGM</c> maps were Other beside the 4 <c>.WLD</c> terrains), and the same gap held
///     for every level whose extension the classifier did not list: Daggerfall's <c>.RMB</c> and <c>.RDB</c> blocks (the 3D
///     level pane), Fallout 1/2 <c>.MAP</c>, Tactics <c>.MIS</c> and Van Buren <c>.EMAP</c> (the 2D level view).
/// </summary>
public sealed class AssetTreeBuilderMapKindTests
{
    [Theory]
    // Redguard maps, the review's case, in either letter case.
    [InlineData("ISLAND.RGM")]
    [InlineData("start.rgm")]
    // Daggerfall city and dungeon blocks, as BLOCKS.BSA names its entries.
    [InlineData("BARRAA00.RMB")]
    [InlineData("N0000002.RDB")]
    // The 2D level view's own formats.
    [InlineData("ARTEMPLE.MAP")]
    [InlineData("bunker01.mis")]
    [InlineData("00012.EMAP")]
    public void Build_ClassifiesEveryPreviewedLevelAsAMap(string fileName)
    {
        using var fs = new FakeGameFileSystem((fileName, 1));

        var leaf = Assert.Single(AssetTreeBuilder.Build(fs, "root").Children);

        Assert.Equal(AssetNodeKind.Map, leaf.Kind);
    }

    /// <summary>
    ///     The control: every name the 2D level view opens (<see cref="Level2DViewPolicy.Supports" />, asserted here so the
    ///     row really is one) is a Map, so the classifier and the view cannot drift apart again.
    /// </summary>
    [Theory]
    [InlineData("WOODS.WLD")]
    [InlineData("CLIMATE.PAK")]
    [InlineData("POLITIC.PAK")]
    [InlineData("START.MIF")]
    [InlineData("WILD001.RMD")]
    [InlineData("l01_1.jtm")]
    [InlineData("azra.zmp")]
    [InlineData("00012.EMAP")]
    [InlineData("bunker01.mis")]
    [InlineData("ARTEMPLE.MAP")]
    public void EveryFileThe2DLevelViewOpens_IsAMap(string fileName)
    {
        Assert.True(Level2DViewPolicy.Supports(fileName), fileName);
        using var fs = new FakeGameFileSystem((fileName, 1));

        var leaf = Assert.Single(AssetTreeBuilder.Build(fs, "root").Children);

        Assert.Equal(AssetNodeKind.Map, leaf.Kind);
    }

    /// <summary>The files beside the maps keep their kinds: the rule is the level formats, not a folder or a prefix.</summary>
    [Theory]
    // Redguard's precomputed visibility files sit in maps\ beside the RGMs.
    [InlineData("CATACOMB.PVO", AssetNodeKind.Raw)]
    // BLOCKS.BSA's third block family is no level the panes draw.
    [InlineData("N0000002.RDI", AssetNodeKind.Raw)]
    // MAPS.BSA's region tables are read as one world catalog, never previewed one by one.
    [InlineData("MAPNAMES.000", AssetNodeKind.Raw)]
    [InlineData("MAPS.BSA", AssetNodeKind.Archive)]
    [InlineData("BLOCKS.BSA", AssetNodeKind.Archive)]
    // Battlespire: the mesh archive keeps its name rule, the level archive is an archive.
    [InlineData("3D.BS6", AssetNodeKind.Archive)]
    [InlineData("BS6.BSA", AssetNodeKind.Archive)]
    [InlineData("MAPS.TXT", AssetNodeKind.Text)]
    public void Build_LeavesTheNeighborsOfTheMapsAlone(string fileName, AssetNodeKind expected)
    {
        using var fs = new FakeGameFileSystem((fileName, 1));

        var leaf = Assert.Single(AssetTreeBuilder.Build(fs, "root").Children);

        Assert.Equal(expected, leaf.Kind);
    }

    /// <summary>
    ///     The review's folder as the type filter counts it: Redguard's retail <c>maps</c> holds 27 <c>.RGM</c>, 4 <c>.WLD</c>
    ///     and 5 <c>.PVO</c> files, so the census is Maps 31 and Other 5 (it was Maps 4 and Other 32).
    /// </summary>
    [Fact]
    public void RedguardMapsFolder_CountsItsMapsAsMaps()
    {
        string[] maps =
        [
            "BELLTOWR", "BRENNANS", "CARTOGR", "CATACOMB", "CAVERNS", "DRINT", "EXTPALAC", "GERRICKS", "HARBTOWR",
            "HIDEINT", "HIDEOUT", "ISLAND", "JAILINT", "JFFERS", "MGUILD", "NECRISLE", "NECRTOWR", "OBSERVE", "PALACE",
            "ROLLOS", "SILVER1", "SILVER2", "SMDEN", "START", "TAVERN", "TEMPLE", "VILE"
        ];
        string[] terrains = ["EXTPALAC", "HIDEOUT", "ISLAND", "NECRISLE"];
        string[] visibility = ["CATACOMB", "CAVERNS", "DRINT", "ISLAND", "PALACE"];
        var files = maps.Select(static stem => (@"maps\" + stem + ".RGM", 1L))
            .Concat(terrains.Select(static stem => (@"maps\" + stem + ".WLD", 1L)))
            .Concat(visibility.Select(static stem => (@"maps\" + stem + ".PVO", 1L)))
            .ToArray();
        Assert.Equal(36, files.Length);
        using var fs = new FakeGameFileSystem(files);

        var census = AssetKindCensus.Present(AssetTreeBuilder.Build(fs, "Redguard"));

        Assert.Equal([new AssetKindCount(AssetNodeKind.Map, 31), new AssetKindCount(AssetNodeKind.Raw, 5)], census);
    }
}
