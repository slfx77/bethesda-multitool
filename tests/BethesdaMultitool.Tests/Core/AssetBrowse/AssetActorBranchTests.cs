using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins how a plugin node lists its record source's actors (plan slice A9): the Actors tab's order and names, a path
///     that names the record, an overlay that leaves the fixed tree alone, the plugin node matched by its loose file, and
///     the capabilities an actor node has (preview) and has not (extraction, export check, expansion).
/// </summary>
public sealed class AssetActorBranchTests
{
    private const string DataRoot = @"C:\Games\Fallout New Vegas\Data";
    private const uint HispanicRace = 0x00004FB6;

    /// <summary>NPCs come first, then creatures, each in the order the Actors tab's list sorts them.</summary>
    [Fact]
    public void ActorsFollowTheActorsTabsOrder_NpcsThenCreatures()
    {
        var (_, plugin) = PluginTree();
        var rows = Rows();

        var branch = AssetActorBranch.Create(plugin, rows, Races);

        // Ordinal ignoring case: "0x00000011" < "Arcade Gannon" < "Boone" < "Settler"; "Bloatfly" < "Deathclaw".
        uint[] expected = [0x00000011, 0x000E6B6A, 0x00092BD2, 0x00000010, 0x0001AAAA, 0x0001CF9A];
        Assert.Equal(expected, branch.Actors.Select(node => Row(branch, node).FormId));

        // The same order the Actors tab's own list policy gives its NPCs tab, then its Creatures tab.
        var npcs = NpcActorListPolicy.Filter(rows, NpcActorKind.Npc, namedOnly: false, searchText: null);
        var creatures = NpcActorListPolicy.Filter(rows, NpcActorKind.Creature, namedOnly: false, searchText: null);
        Assert.Equal(npcs.Concat(creatures).Select(row => row.FormId), expected);
        Assert.Equal(npcs.Count, branch.NpcCount);
        Assert.Equal(creatures.Count, branch.CreatureCount);
        Assert.Equal(rows.Length, branch.Actors.Count);
    }

    /// <summary>
    ///     A node is named as the Actors tab names its row with Show Editor ID off, its path is the plugin's, the record
    ///     type and the FormID, and it hangs under the plugin without joining the plugin's children.
    /// </summary>
    [Fact]
    public void NodesAreNamedAsTheListNamesThemAndPathedByRecord()
    {
        var (root, plugin) = PluginTree();
        var branch = AssetActorBranch.Create(plugin, Rows(), Races);

        var boone = Single(branch, 0x00092BD2);
        Assert.Equal("Boone", boone.Name);
        Assert.Equal(@"FalloutNV.esm\NPC_\00092BD2", boone.VirtualPath);
        Assert.Equal(AssetNodeKind.Actor, boone.Kind);
        Assert.Equal(0, boone.Size);
        Assert.Equal(plugin.Source, boone.Source);
        Assert.Null(boone.LastWriteTimeUtc);
        Assert.Same(plugin, boone.Parent);
        Assert.Equal("Settler", Single(branch, 0x00000010).Name);
        Assert.Equal("0x00000011", Single(branch, 0x00000011).Name);
        var deathclaw = Single(branch, 0x0001CF9A);
        Assert.Equal("Deathclaw [Monster]", deathclaw.Name);
        Assert.Equal(@"FalloutNV.esm\CREA\0001CF9A", deathclaw.VirtualPath);

        Assert.Empty(plugin.Children);
        Assert.DoesNotContain(boone, EveryTreeNode(root));
    }

    /// <summary>
    ///     The list name is the name the Actors tab's list shows with Show Editor ID off: the full name, else the Editor ID,
    ///     else the FormID, a creature's followed by its type; a blank string falls through like a missing one.
    /// </summary>
    [Fact]
    public void TheListNameIsTheActorsTabsNameWithShowEditorIdOff()
    {
        string[] expected = ["Boone", "Deathclaw [Monster]", "0x00000011", "Settler", "Arcade Gannon", "Bloatfly [Animal]"];

        Assert.Equal(expected, Rows().Select(AssetActorBranch.ListName));
        Assert.Equal("0x00000099", AssetActorBranch.ListName(new NpcListItem(0x00000099, "", "", false, null)));
        Assert.Equal(AssetActorBranch.NpcRecordType, AssetActorBranch.RecordTypeOf(Rows()[0]));
        Assert.Equal(AssetActorBranch.CreatureRecordType, AssetActorBranch.RecordTypeOf(Rows()[1]));
    }

    /// <summary>Only this branch's nodes are its actors: another branch over the same rows shares no node with it.</summary>
    [Fact]
    public void ABranchKnowsOnlyItsOwnNodes()
    {
        var (_, plugin) = PluginTree();
        var rows = Rows();
        var branch = AssetActorBranch.Create(plugin, rows, Races);
        var replacement = AssetActorBranch.Create(plugin, rows, Races);
        var node = branch.Actors[0];

        Assert.True(branch.Contains(node));
        Assert.True(branch.TryGetActor(node, out var row));
        Assert.Contains(row, rows);
        Assert.False(replacement.Contains(node));
        Assert.False(replacement.TryGetActor(node, out _));
        Assert.False(branch.Contains(plugin));
        Assert.Null(branch.EditorIdOf(plugin));
        Assert.Equal(row.EditorId, branch.EditorIdOf(node));
        Assert.Equal("Hispanic", branch.RaceName(HispanicRace));
    }

    /// <summary>The plugin node is the one whose winning copy is the loose file at the opened plugin's path.</summary>
    [Fact]
    public void FindPluginMatchesTheLooseFileTheDataPaneOpened()
    {
        var (root, plugin) = PluginTree();

        Assert.Same(plugin, AssetActorBranch.FindPlugin(root, DataRoot + @"\FalloutNV.esm"));
        if (OperatingSystem.IsWindows())
        {
            Assert.Same(plugin, AssetActorBranch.FindPlugin(root, DataRoot.ToUpperInvariant() + @"\falloutnv.ESM"));
        }

        Assert.Null(AssetActorBranch.FindPlugin(root, DataRoot + @"\Other.esm"));
        Assert.Null(AssetActorBranch.FindPlugin(root, @"FalloutNV.esm"));
        Assert.Null(AssetActorBranch.FindPlugin(root, DataRoot + @"\notes.txt"));

        // A plugin an archive supplies is not the loose file of the same name the Data pane opened.
        Assert.Null(AssetActorBranch.FindPlugin(root, DataRoot + @"\Packed.esp"));
    }

    /// <summary>Actors are listed only under a plugin node, and a null row is refused.</summary>
    [Fact]
    public void CreateRefusesANonPluginNodeAndANullRow()
    {
        var (root, plugin) = PluginTree();
        var text = Assert.Single(root.Children, node => node.Kind == AssetNodeKind.Text);

        Assert.Throws<ArgumentException>(() => AssetActorBranch.Create(text, Rows(), Races));
        Assert.Throws<ArgumentException>(() => AssetActorBranch.Create(plugin, [Rows()[0], null!], Races));
        Assert.Throws<ArgumentException>(() => AssetNode.CreateActor(text, "x", @"notes.txt\NPC_\00000001"));
    }

    /// <summary>An actor previews, but has no payload to extract, no export check and nothing to expand; a plugin expands.</summary>
    [Fact]
    public void AnActorPreviewsButIsNeitherExtractableNorCheckable()
    {
        var (_, plugin) = PluginTree();
        var actor = AssetActorBranch.Create(plugin, Rows(), Races).Actors[0];

        Assert.True(actor.IsPreviewable);
        Assert.False(actor.IsExtractable);
        Assert.False(actor.IsCheckable);
        Assert.False(actor.IsExpandable);
        Assert.True(plugin.IsExpandable);
        Assert.True(plugin.IsCheckable);
        Assert.True(plugin.IsExtractable);
    }

    /// <summary>A tree with one loose plugin, an archive-supplied plugin and a text file, all under a Data root.</summary>
    internal static (AssetNode Root, AssetNode Plugin) PluginTree()
    {
        var root = new AssetNode("Data", string.Empty, AssetNodeKind.Folder, 0);
        var plugin = new AssetNode("FalloutNV.esm", "FalloutNV.esm", AssetNodeKind.Plugin, 245_650_747, DataRoot);
        var packed = new AssetNode("Packed.esp", "Packed.esp", AssetNodeKind.Plugin, 10,
            DataRoot + @"\Fallout - Main.bsa");
        var notes = new AssetNode("notes.txt", "notes.txt", AssetNodeKind.Text, 3, DataRoot);
        root.AddChild(plugin);
        root.AddChild(packed);
        root.AddChild(notes);
        root.SortChildren();
        return (root, plugin);
    }

    /// <summary>Two named NPCs, one with only an Editor ID, one with nothing, and two creatures, in no particular order.</summary>
    internal static NpcListItem[] Rows()
    {
        return
        [
            new NpcListItem(0x00092BD2, "CraigBoone", "Boone", false, HispanicRace),
            new NpcListItem(0x0001CF9A, "CrDeathClaw", "Deathclaw", @"creatures\deathclaw\deathclaw.nif", "Monster"),
            new NpcListItem(0x00000011, null, null, false, null),
            new NpcListItem(0x00000010, "Settler", null, false, 0x00000019),
            new NpcListItem(0x000E6B6A, "ArcadeGannon", "Arcade Gannon", false, HispanicRace),
            new NpcListItem(0x0001AAAA, "CrBloatfly", "Bloatfly", @"creatures\bloatfly\bloatfly.nif", "Animal")
        ];
    }

    /// <summary>The caption race lookup the Actors tab would supply.</summary>
    internal static string? Races(uint raceFormId)
    {
        return raceFormId == HispanicRace ? "Hispanic" : null;
    }

    private static NpcListItem Row(AssetActorBranch branch, AssetNode node)
    {
        Assert.True(branch.TryGetActor(node, out var row));
        return row;
    }

    private static AssetNode Single(AssetActorBranch branch, uint formId)
    {
        return Assert.Single(branch.Actors, node => Row(branch, node).FormId == formId);
    }

    private static List<AssetNode> EveryTreeNode(AssetNode root)
    {
        var nodes = new List<AssetNode>();
        var pending = new Stack<AssetNode>([root]);
        while (pending.TryPop(out var node))
        {
            nodes.Add(node);
            foreach (var child in node.Children)
            {
                pending.Push(child);
            }
        }

        return nodes;
    }
}
