using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins <see cref="ExploreLevels" />, which decides Explore > Assets' Up one level: the level shown (the folder the
///     gallery shows; the tree selection's only before the gallery shows one) and where Up one level goes from it (the
///     parent folder, the folder a container was opened from, or nowhere at the top of what was opened). Each fact
///     names its near miss.
/// </summary>
public sealed class ExploreLevelsTests
{
    private static readonly string Install = Path.Combine(Path.GetTempPath(), "explore-levels", "Fallout New Vegas");

    /// <summary>
    ///     A tree like a game's Data folder: Data / meshes / armor / vault.nif, Data / textures, Data / a.bsa and
    ///     Data / FalloutNV.esm, a plugin that lists one actor.
    /// </summary>
    private sealed class Tree
    {
        internal Tree()
        {
            Root = new AssetNode("Data", "", AssetNodeKind.Folder, 0);
            Meshes = new AssetNode("meshes", "meshes", AssetNodeKind.Folder, 0);
            Armor = new AssetNode("armor", @"meshes\armor", AssetNodeKind.Folder, 0);
            Nif = new AssetNode("vault.nif", @"meshes\armor\vault.nif", AssetNodeKind.Model, 1);
            Archive = new AssetNode("a.bsa", "a.bsa", AssetNodeKind.Archive, 1);
            Plugin = new AssetNode("FalloutNV.esm", "FalloutNV.esm", AssetNodeKind.Plugin, 1);
            Root.AddChild(Meshes);
            Meshes.AddChild(Armor);
            Armor.AddChild(Nif);
            Root.AddChild(new AssetNode("textures", "textures", AssetNodeKind.Folder, 0));
            Root.AddChild(Archive);
            Root.AddChild(Plugin);
            Actor = AssetNode.CreateActor(Plugin, "Benny", @"FalloutNV.esm\Benny");
        }

        internal AssetNode Root { get; }
        internal AssetNode Meshes { get; }
        internal AssetNode Armor { get; }
        internal AssetNode Nif { get; }
        internal AssetNode Archive { get; }
        internal AssetNode Plugin { get; }
        internal AssetNode Actor { get; }
    }

    /// <summary>The way back out of a container opened from the Data folder's tree.</summary>
    /// <returns>The step.</returns>
    private static ExploreArchiveTrail.Step Holding() =>
        new(Path.Combine(Install, "FalloutNV.exe"), Path.Combine(Install, "Data"), "a.bsa");

    /// <summary>
    ///     At the top of what was opened (the gallery at the root, or no level given), with no container, there is no
    ///     level above: Up one level shows, does nothing and names nowhere. The near miss walks above the opened
    ///     folder.
    /// </summary>
    [Fact]
    public void AtTheTop_NothingIsAbove()
    {
        var tree = new Tree();

        AssertNothingAbove(ExploreLevels.Offer(tree.Root, null, null));
        AssertNothingAbove(ExploreLevels.Offer(tree.Root, tree.Root, null));
    }

    /// <summary>Up one level shows, does nothing and names nowhere.</summary>
    /// <param name="offer">The offer.</param>
    private static void AssertNothingAbove(ExploreLevelOffer? offer)
    {
        Assert.NotNull(offer);
        Assert.Equal(ExploreUpAction.None, offer.Up);
        Assert.False(offer.UpEnabled);
        Assert.Null(offer.UpNode);
        Assert.Null(offer.UpName);
    }

    /// <summary>
    ///     The gallery at a folder: Up one level selects its parent, from armor meshes. The near miss goes to the
    ///     tree's root (two levels) or stays on armor.
    /// </summary>
    [Fact]
    public void FolderShown_GoesToItsParent()
    {
        var tree = new Tree();

        var offer = ExploreLevels.Offer(tree.Root, tree.Armor, null);

        Assert.NotNull(offer);
        Assert.Equal(ExploreUpAction.SelectParent, offer.Up);
        Assert.Same(tree.Meshes, offer.UpNode);
        Assert.Equal("meshes", offer.UpName);
    }

    /// <summary>
    ///     Include subfolders on, the gallery at meshes, and a tile from meshes\armor clicked (the tree's selection is
    ///     then vault.nif): the level is still meshes, so Up one level goes to Data. The near misses are the
    ///     selection's level: "Up to meshes" from armor, which leaves the level shown in place, or "armor", a level
    ///     BELOW it.
    /// </summary>
    [Fact]
    public void RecursiveScope_KeepsTheGallerysFolder_NotTheSelectedTile()
    {
        var tree = new Tree();
        Assert.Same(tree.Armor, ExploreLevels.Level(tree.Root, tree.Nif));

        var offer = ExploreLevels.Offer(tree.Root, tree.Meshes, null);

        Assert.NotNull(offer);
        Assert.Same(tree.Root, offer.UpNode);
        Assert.Equal("Data", offer.UpName);
    }

    /// <summary>
    ///     A plugin that lists its actors is the gallery's level (it shows the actors): Up one level goes to the
    ///     plugin's folder. The near miss takes the plugin as a file of its folder and goes one level higher (nowhere
    ///     here).
    /// </summary>
    [Fact]
    public void PluginListingItsActors_GoesToThePluginsFolder()
    {
        var tree = new Tree();

        var offer = ExploreLevels.Offer(tree.Root, tree.Plugin, null);

        Assert.NotNull(offer);
        Assert.Equal(ExploreUpAction.SelectParent, offer.Up);
        Assert.Same(tree.Root, offer.UpNode);
    }

    /// <summary>
    ///     Before the gallery shows a folder, the selection decides, by the gallery's own rule: a folder is its own
    ///     level, a file's (an archive's, an actor's) is its parent, nothing selected is the root. The near miss counts
    ///     a node with children (a plugin listing actors) as a folder.
    /// </summary>
    [Fact]
    public void Level_FollowsTheGallerysRuleForASelection()
    {
        var tree = new Tree();

        Assert.Same(tree.Root, ExploreLevels.Level(tree.Root, null));
        Assert.Same(tree.Armor, ExploreLevels.Level(tree.Root, tree.Armor));
        Assert.Same(tree.Root, ExploreLevels.Level(tree.Root, tree.Archive));
        Assert.Same(tree.Root, ExploreLevels.Level(tree.Root, tree.Plugin));
        Assert.Same(tree.Plugin, ExploreLevels.Level(tree.Root, tree.Actor));
    }

    /// <summary>
    ///     At the root of a container opened from a folder's tree, one level up is the folder that holds it (Data),
    ///     named as that folder is: never the folder's parent (the install folder), never the program's file name.
    /// </summary>
    [Fact]
    public void ContainerRoot_LeavesForTheHoldingFolder()
    {
        var container = new AssetNode("a.bsa", "", AssetNodeKind.Folder, 0);

        var offer = ExploreLevels.Offer(container, container, Holding());

        Assert.NotNull(offer);
        Assert.Equal(ExploreUpAction.LeaveContainer, offer.Up);
        Assert.True(offer.UpEnabled);
        Assert.Null(offer.UpNode);
        Assert.Equal("Data", offer.UpName);
    }

    /// <summary>
    ///     Inside a container, below its root, Up one level stays inside it: the parent folder, not the holding folder.
    ///     The near miss leaves the whole container from a folder deep inside it.
    /// </summary>
    [Fact]
    public void InsideAContainer_StaysInsideItUntilItsRoot()
    {
        var tree = new Tree();

        var offer = ExploreLevels.Offer(tree.Root, tree.Armor, Holding());

        Assert.NotNull(offer);
        Assert.Equal(ExploreUpAction.SelectParent, offer.Up);
        Assert.Same(tree.Meshes, offer.UpNode);
    }

    /// <summary>
    ///     No tree shown (the container's Assets presentation not ready, or failed) and a holder present: Up one level
    ///     still shows and leaves for the holding folder; with no holder it hides. The near miss hides it whenever the
    ///     tree is missing, which left no way back in the pane.
    /// </summary>
    [Fact]
    public void NoTree_KeepsTheWayBackOnly()
    {
        var offer = ExploreLevels.Offer(null, null, Holding());

        Assert.NotNull(offer);
        Assert.Equal(ExploreUpAction.LeaveContainer, offer.Up);
        Assert.True(offer.UpEnabled);
        Assert.Equal("Data", offer.UpName);
        Assert.Null(ExploreLevels.Offer(null, null, null));
    }
}
