using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     What the classic 2D Maps pane says about a file of a source with no world adapter (a source opened outside an
///     installed game), which decides its Assets card (the owner's rule of 2026-10-27): a file the pane draws by its name
///     is Unknown until a load of it finishes, then what the last finished load found; anything else is not a map,
///     whatever was recorded for it. The store reads nothing: it keeps the pane's outcomes.
/// </summary>
public sealed class AssetLevel2DOpenStatesTests
{
    /// <summary>
    ///     A map leaf is Unknown, then Opens or Refused as each finished load says (the last one wins), and Unknown again
    ///     once the source closes. ⛔ Control: every step is the same node in the same store.
    /// </summary>
    [Fact]
    public void AMapFile_IsUnknownUntilItsLoadFinishes_ThenTheLastLoadWins()
    {
        var states = new AssetLevel2DOpenStates();
        var node = Leaf(@"ARENA\IMPERIAL.MIF");

        Assert.Equal(AssetLevel2DOpenState.Unknown, states.StateOf(node));
        states.Record(node, true);
        Assert.Equal(AssetLevel2DOpenState.Opens, states.StateOf(node));
        states.Record(node, false);
        Assert.Equal(AssetLevel2DOpenState.Refused, states.StateOf(node));
        states.Record(node, true);
        Assert.Equal(AssetLevel2DOpenState.Opens, states.StateOf(node));
        states.Clear();
        Assert.Equal(AssetLevel2DOpenState.Unknown, states.StateOf(node));
    }

    /// <summary>
    ///     An outcome belongs to the node, not to its path: the same file in another opening's tree is still undecided.
    ///     ⛔ Control: the recorded node itself reads its outcome.
    /// </summary>
    [Fact]
    public void AnOutcome_FollowsTheNodeNotItsPath()
    {
        var states = new AssetLevel2DOpenStates();
        var first = Leaf(@"ARENA\IMPERIAL.MIF");
        var second = Leaf(@"ARENA\IMPERIAL.MIF");

        states.Record(first, false);

        Assert.Equal(AssetLevel2DOpenState.Refused, states.StateOf(first));
        Assert.Equal(AssetLevel2DOpenState.Unknown, states.StateOf(second));
    }

    /// <summary>
    ///     Daggerfall's world maps are maps by their names and every other 2D format by its extension; a Redguard .WLD, an
    ///     unrelated .PAK, a Redguard .RGM and a Daggerfall block are not, whatever is recorded for them. ⛔ Control: the
    ///     shared .WLD and .PAK extensions are the near miss.
    /// </summary>
    /// <param name="path">The leaf's virtual path.</param>
    /// <param name="isMap">Whether the pane draws it by its name.</param>
    [Theory]
    [InlineData(@"ARENA2\WOODS.WLD", true)]
    [InlineData(@"ARENA2\CLIMATE.PAK", true)]
    [InlineData(@"ARENA2\POLITIC.PAK", true)]
    [InlineData(@"MAPS\ARTEMPLE.MAP", true)]
    [InlineData(@"campaigns\missions\core\mission01.mis", true)]
    [InlineData("AZRA.ZMP", true)]
    [InlineData("L01_1.JTM", true)]
    [InlineData(@"maps\00001.EMAP", true)]
    [InlineData("WILD010.RMD", true)]
    [InlineData(@"maps\ISLAND.WLD", false)]
    [InlineData(@"data\OTHER.PAK", false)]
    [InlineData(@"maps\ISLAND.RGM", false)]
    [InlineData(@"ARENA2\BLOCKS.BSA\B0000002.RDB", false)]
    public void OnlyAFileThePaneDrawsByName_HasAnOutcome(string path, bool isMap)
    {
        var states = new AssetLevel2DOpenStates();
        var node = Leaf(path);

        var before = states.StateOf(node);
        states.Record(node, true);
        var after = states.StateOf(node);

        Assert.Equal(isMap ? AssetLevel2DOpenState.Unknown : AssetLevel2DOpenState.NotAMap, before);
        Assert.Equal(isMap ? AssetLevel2DOpenState.Opens : AssetLevel2DOpenState.NotAMap, after);
    }

    /// <summary>
    ///     A folder and an actor are never maps, even named like one and recorded as opened. ⛔ Control: a leaf of the same
    ///     name is a map.
    /// </summary>
    [Fact]
    public void AFolderAndAnActor_AreNeverMaps()
    {
        var states = new AssetLevel2DOpenStates();
        var folder = new AssetNode("WOODS.WLD", @"ARENA2\WOODS.WLD", AssetNodeKind.Folder, 0);
        var actor = AssetNode.CreateActor(Leaf("Morrowind.esm", AssetNodeKind.Plugin), "WOODS.WLD",
            "Morrowind.esm/NPC_/00000001");
        states.Record(folder, true);
        states.Record(actor, true);

        Assert.Equal(AssetLevel2DOpenState.NotAMap, states.StateOf(folder));
        Assert.Equal(AssetLevel2DOpenState.NotAMap, states.StateOf(actor));
        Assert.Equal(AssetLevel2DOpenState.Unknown, states.StateOf(Leaf(@"ARENA2\WOODS.WLD")));
        Assert.Throws<ArgumentNullException>(() => states.StateOf(null!));
        Assert.Throws<ArgumentNullException>(() => states.Record(null!, true));
    }

    /// <summary>A leaf as the tree builder makes it.</summary>
    /// <param name="path">The virtual path.</param>
    /// <param name="kind">The kind.</param>
    /// <returns>The node.</returns>
    private static AssetNode Leaf(string path, AssetNodeKind kind = AssetNodeKind.Map)
    {
        return new AssetNode(path[(path.LastIndexOf('\\') + 1)..], path, kind, 16, @"C:\fixture");
    }
}
