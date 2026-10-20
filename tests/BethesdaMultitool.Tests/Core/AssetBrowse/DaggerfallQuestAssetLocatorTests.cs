using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Which quest leaf a DQST record names, and which file a movie link reveals, in a fixed Explore tree, by name
///     alone: the root first, its QBN before its QRC, one folder or none and never a guess between two, never outside
///     the quest's own folder, and the tree builder's first hit kept.
/// </summary>
public sealed class DaggerfallQuestAssetLocatorTests
{
    /// <summary>
    ///     The root's QBN wins over its QRC and over a nested copy, ignoring case; a text-only quest finds its QRC.
    ///     ⛔ Rivals: the nested copy, the QRC first, or an ordinal comparison.
    /// </summary>
    [Fact]
    public void FindQuest_PrefersTheRootProgram_ThenItsText()
    {
        var root = Tree(("S0000002.QRC", 1), ("S0000002.QBN", 2), ("P0B10L08.QRC", 3), (@"ARENA2\S0000002.QBN", 4));

        var program = DaggerfallQuestAssetLocator.FindQuest(root, "S0000002");

        Assert.False(program.Ambiguous);
        Assert.Equal("S0000002.QBN", program.Node!.VirtualPath);
        Assert.Same(program.Node, DaggerfallQuestAssetLocator.FindQuest(root, "s0000002").Node);
        Assert.Equal("P0B10L08.QRC", DaggerfallQuestAssetLocator.FindQuest(root, "P0B10L08").Node!.VirtualPath);
    }

    /// <summary>
    ///     Off the root, one folder holding the quest is found (its QBN first); two folders are ambiguous and find no
    ///     leaf, whichever half each holds. ⛔ Rival: the first match wins.
    /// </summary>
    [Fact]
    public void FindQuest_FallsBackToOneFolder_AndRefusesToGuessBetweenTwo()
    {
        var one = Tree((@"ARENA2\A0C00Y04.QRC", 1), (@"ARENA2\A0C00Y04.QBN", 2));
        var programs = Tree((@"ARENA2\X0000001.QBN", 1), (@"MODS\X0000001.QBN", 2));
        var halves = Tree((@"ARENA2\X0000001.QBN", 1), (@"MODS\X0000001.QRC", 2));
        var ambiguous = new DaggerfallQuestNodeMatch(null, true);

        Assert.Equal(@"ARENA2\A0C00Y04.QBN", DaggerfallQuestAssetLocator.FindQuest(one, "A0C00Y04").Node!.VirtualPath);
        Assert.Equal(ambiguous, DaggerfallQuestAssetLocator.FindQuest(programs, "X0000001"));
        Assert.Equal(ambiguous, DaggerfallQuestAssetLocator.FindQuest(halves, "X0000001"));
        Assert.Equal(DaggerfallQuestNodeMatch.None, DaggerfallQuestAssetLocator.FindQuest(one, "S0000002"));
    }

    /// <summary>
    ///     A folder named like a quest is no quest leaf, and a name that is not one plain stem (an extension, a
    ///     separator, nothing) finds nothing.
    /// </summary>
    [Fact]
    public void FindQuest_IgnoresFoldersNamedLikeAQuest_AndNamesThatAreNotOneStem()
    {
        var folder = Tree((@"S0000002.QBN\inner.txt", 1));
        var root = Tree(("S0000002.QBN", 1), (@"ARENA2\S0000003.QBN", 2));

        Assert.Equal(DaggerfallQuestNodeMatch.None, DaggerfallQuestAssetLocator.FindQuest(folder, "S0000002"));
        Assert.Null(DaggerfallQuestAssetLocator.FindLeaf(folder, "S0000002.QBN"));
        Assert.Null(DaggerfallQuestAssetLocator.FindQuest(root, "S0000002.QBN").Node);
        Assert.Null(DaggerfallQuestAssetLocator.FindQuest(root, @"ARENA2\S0000003").Node);
        Assert.Null(DaggerfallQuestAssetLocator.FindQuest(root, string.Empty).Node);
        Assert.Equal(@"ARENA2\S0000003.QBN", DaggerfallQuestAssetLocator.FindQuest(root, "S0000003").Node!.VirtualPath);
    }

    /// <summary>Only a DQST record with an editor id names a quest.</summary>
    [Fact]
    public void QuestNameOf_ReadsOnlyQuestRecords()
    {
        Assert.Equal("S0000002", DaggerfallQuestAssetLocator.QuestNameOf(Record(DaggerfallRecordSource.QuestRecordType,
            "S0000002")));
        Assert.Null(DaggerfallQuestAssetLocator.QuestNameOf(
            Record(DaggerfallRecordSource.LocationRecordType, "S0000002")));
        Assert.Null(DaggerfallQuestAssetLocator.QuestNameOf(Record(DaggerfallRecordSource.QuestRecordType, null)));
        Assert.Null(DaggerfallQuestAssetLocator.QuestNameOf(
            Record(DaggerfallRecordSource.QuestRecordType, string.Empty)));
        Assert.Null(DaggerfallQuestAssetLocator.QuestNameOf("S0000002"));
        Assert.Null(DaggerfallQuestAssetLocator.QuestNameOf(null));
    }

    /// <summary>
    ///     A movie beside the quest is found (ignoring case), one in another folder or a parent never is, and a name
    ///     with a separator, a parent segment or nothing finds nothing. A root quest's siblings are the root's files. ⛔
    ///     Rivals: a whole-tree name search, or a path that walks out of the quest's folder.
    /// </summary>
    [Fact]
    public void FindSibling_StaysInTheQuestsFolder()
    {
        var root = Tree((@"ARENA2\S0000002.QBN", 1), (@"ARENA2\ANIM0007.VID", 2), (@"MOVIES\ANIM0008.VID", 3),
            ("ANIM0009.VID", 4));
        const string quest = @"ARENA2\S0000002.QBN";

        var movie = DaggerfallQuestAssetLocator.FindSibling(root, quest, "ANIM0007.VID");

        Assert.Equal(@"ARENA2\ANIM0007.VID", movie!.VirtualPath);
        Assert.Same(movie, DaggerfallQuestAssetLocator.FindSibling(root, quest, "anim0007.vid"));
        Assert.Same(movie, DaggerfallQuestAssetLocator.FindSibling(root, "ARENA2/S0000002.QBN", "ANIM0007.VID"));
        Assert.Null(DaggerfallQuestAssetLocator.FindSibling(root, quest, "ANIM0008.VID"));
        Assert.Null(DaggerfallQuestAssetLocator.FindSibling(root, quest, "ANIM0009.VID"));
        Assert.Null(DaggerfallQuestAssetLocator.FindSibling(root, quest, @"..\ANIM0009.VID"));
        Assert.Null(DaggerfallQuestAssetLocator.FindSibling(root, quest, @"MOVIES\ANIM0008.VID"));
        Assert.Null(DaggerfallQuestAssetLocator.FindSibling(root, quest, ".."));
        Assert.Null(DaggerfallQuestAssetLocator.FindSibling(root, quest, string.Empty));
        Assert.Equal("ANIM0009.VID",
            DaggerfallQuestAssetLocator.FindSibling(root, "S0000003.QRC", "ANIM0009.VID")!.VirtualPath);
    }

    /// <summary>
    ///     A path the tree lists twice in different case is one node, the first entry's: the tree builder drops the
    ///     later duplicate, so the locator keeps the builder's first hit and has nothing to choose between. It finds
    ///     that node ignoring case, and a path with an empty segment finds nothing. ⛔ Rivals: an ordinal comparison
    ///     (<c>anim0007.VID</c> would find nothing), or accepting an empty segment (the trailing separator).
    /// </summary>
    [Fact]
    public void FindLeaf_KeepsTheTreesFirstHit()
    {
        var root = Tree(("ANIM0007.VID", 10), ("anim0007.vid", 20));

        var leaf = DaggerfallQuestAssetLocator.FindLeaf(root, "anim0007.VID");

        Assert.Equal(10, leaf!.Size);
        Assert.Single(root.Children);
        Assert.Null(DaggerfallQuestAssetLocator.FindLeaf(root, string.Empty));
        Assert.Null(DaggerfallQuestAssetLocator.FindLeaf(root, @"ANIM0007.VID\"));
    }

    /// <summary>The fixed tree the builder makes over a listing.</summary>
    /// <param name="files">Each listed path and its size.</param>
    /// <returns>The root.</returns>
    private static AssetNode Tree(params (string Path, long Size)[] files)
    {
        return AssetTreeBuilder.Build(new FakeGameFileSystem(files), "locator");
    }

    private static GenericEsmRecord Record(string type, string? editorId)
    {
        return new GenericEsmRecord { RecordType = type, EditorId = editorId, FormId = 0x0F000001 };
    }
}
