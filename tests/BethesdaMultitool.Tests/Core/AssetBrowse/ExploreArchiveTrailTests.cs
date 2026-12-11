using BethesdaMultitool.Core.AssetBrowse;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins <see cref="ExploreArchiveTrail" />: the reviewer's transition table of the way back (FIX-LIST.md) as
///     theory rows, the step Back takes, and the name Back shows for each route that opens a tree.
/// </summary>
public sealed class ExploreArchiveTrailTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "explore-trail");
    private static readonly string Folder = Path.Combine(Root, "F");
    private static readonly string Container = Path.Combine(Folder, "x.chd");
    private static readonly string Elsewhere = Path.Combine(Root, "Elsewhere");

    /// <summary>
    ///     One settled opening from state F (a tree with containers, trail empty) or C (a container opened from F,
    ///     trail [F]). <paramref name="after" />: "new" a different tree, "same" the tree shown before (spelled with a
    ///     trailing separator). A failure before the plan changes is <c>replaced: false</c>; a failure or a cancel
    ///     after it is <c>replaced: true</c>. Near misses: a step for a container that did not open (F, Tree, false);
    ///     a step for a declared archive that reopens the same tree (S2); a Back that leaves its step on failure; a
    ///     failed Open file that drops the way back; a Reload that clears it.
    /// </summary>
    [Theory]
    [InlineData("F", ExploreOpeningRoute.Tree, true, "new", ExploreTrailChange.Enter, 1, "F")]
    [InlineData("F", ExploreOpeningRoute.Tree, false, "same", ExploreTrailChange.Keep, 0, null)]
    [InlineData("F", ExploreOpeningRoute.Tree, true, "same", ExploreTrailChange.Keep, 0, null)]
    [InlineData("F", ExploreOpeningRoute.Other, true, "new", ExploreTrailChange.Clear, 0, null)]
    [InlineData("F", ExploreOpeningRoute.Reload, true, "same", ExploreTrailChange.Keep, 0, null)]
    [InlineData("F", ExploreOpeningRoute.Back, true, "new", ExploreTrailChange.Keep, 0, null)]
    [InlineData("C", ExploreOpeningRoute.Back, true, "new", ExploreTrailChange.Leave, 0, null)]
    [InlineData("C", ExploreOpeningRoute.Back, false, "same", ExploreTrailChange.Keep, 1, "F")]
    [InlineData("C", ExploreOpeningRoute.Other, true, "new", ExploreTrailChange.Clear, 0, null)]
    [InlineData("C", ExploreOpeningRoute.Other, false, "same", ExploreTrailChange.Keep, 1, "F")]
    [InlineData("C", ExploreOpeningRoute.Reload, true, "same", ExploreTrailChange.Keep, 1, "F")]
    internal void Settle_FollowsTheTransitionTable(string state, ExploreOpeningRoute route, bool replaced,
        string after, ExploreTrailChange expected, int expectedCount, string? expectedBack)
    {
        var trail = new ExploreArchiveTrail();
        var before = Folder;
        if (state == "C")
        {
            _ = trail.Settle(ExploreOpeningRoute.Tree, true, Folder, Folder, "x.chd", Container);
            before = Container;
        }

        var afterPath = after == "same" ? before + Path.DirectorySeparatorChar : Elsewhere;
        var selected = route == ExploreOpeningRoute.Tree ? "x.chd" : null;

        var decision = trail.Settle(route, replaced, before, before, selected, afterPath);

        Assert.Equal(expected, decision.Change);
        Assert.Equal(expectedCount, trail.Count);
        Assert.Equal(expectedBack, decision.BackName);
    }

    /// <summary>Back takes the step it entered, with the container's virtual path to reveal.</summary>
    [Fact]
    public void Back_TakesTheStepWithItsContainer()
    {
        var trail = new ExploreArchiveTrail();
        _ = trail.Settle(ExploreOpeningRoute.Tree, true, Folder, Folder, @"discs\x.chd", Container);
        Assert.True(trail.NeedsSource(Folder));

        var decision = trail.Settle(ExploreOpeningRoute.Back, true, Container, Container, null, Folder);

        Assert.Equal(new ExploreArchiveTrail.Step(Folder, Folder, @"discs\x.chd"), decision.Left);
        Assert.Null(trail.Current);
        Assert.False(trail.NeedsSource(Folder));
    }

    [Fact]
    public void Back_RestoresTheChecksOfEachParentInOrder()
    {
        var trail = new ExploreArchiveTrail();
        var inner = Path.Combine(Root, "inner.bsa");
        AssetTreeSelection.ArchiveReturnCheck[] folderChecks =
            [new("x.chd", AssetNodeKind.Archive, Folder, 21, null, false)];
        AssetTreeSelection.ArchiveReturnCheck[] containerChecks =
            [new("inner.bsa", AssetNodeKind.Archive, Container, 12, null, true)];
        trail.Settle(ExploreOpeningRoute.Tree, true, Folder, Folder, "x.chd", Container, folderChecks);
        trail.Settle(ExploreOpeningRoute.Tree, true, Container, Container, "inner.bsa", inner, containerChecks);

        Assert.Null(trail.Settle(ExploreOpeningRoute.Back, false, inner, inner, null, Container).Left);
        var backToContainer = trail.Settle(ExploreOpeningRoute.Back, true, inner, inner, null, Container);
        Assert.Equal(containerChecks, backToContainer.Left!.CheckedAssets);
        var backToFolder = trail.Settle(ExploreOpeningRoute.Back, true, Container, Container, null, Folder);
        Assert.Equal(folderChecks, backToFolder.Left!.CheckedAssets);
        Assert.Null(trail.Current);
    }

    /// <summary>
    ///     Back is named for the folder the tree SHOWED, never for the file that opened it: a program (the tree is its
    ///     Data folder), a plugin opened with Open file (its folder), a classic game's declared archive (the install
    ///     root). The near miss names Back after the source path ("Back to FalloutNV.exe").
    /// </summary>
    [Fact]
    public void BackName_IsTheFolderTheTreeShowed()
    {
        var install = Path.Combine(Root, "Fallout New Vegas");
        var mods = Path.Combine(Root, "Mods");
        var arena = Path.Combine(Root, "ARENA2");

        Assert.Equal("Data", new ExploreArchiveTrail.Step(Path.Combine(install, "FalloutNV.exe"),
            Path.Combine(install, "Data"), "a.bsa").BackName);
        Assert.Equal("Mods", new ExploreArchiveTrail.Step(Path.Combine(mods, "mod.esp"), mods, "a.bsa").BackName);
        Assert.Equal("ARENA2", new ExploreArchiveTrail.Step(Path.Combine(arena, "MAPS.BSA"), arena, "x.iso")
            .BackName);
    }

    /// <summary>
    ///     A folder's name is its last segment, with or without a trailing separator; a drive's root, which has no
    ///     name, is shown whole. The near misses are an empty name for "folder\" and for a root.
    /// </summary>
    [Fact]
    public void FolderName_IsTheLastSegment_OrTheWholeRoot()
    {
        var folder = Path.Combine(Path.GetTempPath(), "Morrowind CD");
        var root = Path.GetPathRoot(Path.GetTempPath())!;

        Assert.Equal("Morrowind CD", ExploreArchiveTrail.FolderName(folder));
        Assert.Equal("Morrowind CD", ExploreArchiveTrail.FolderName(folder + Path.DirectorySeparatorChar));
        Assert.Equal(root, ExploreArchiveTrail.FolderName(root));
    }

    /// <summary>SameFolder ignores a trailing separator and, on Windows, case; null is never the same.</summary>
    [Fact]
    public void SameFolder_IgnoresTheTrailingSeparator()
    {
        Assert.True(ExploreArchiveTrail.SameFolder(Folder, Folder + Path.DirectorySeparatorChar));
        Assert.False(ExploreArchiveTrail.SameFolder(Folder, Container));
        Assert.False(ExploreArchiveTrail.SameFolder(Folder, null));
        Assert.Equal(OperatingSystem.IsWindows(), ExploreArchiveTrail.SameFolder(Folder, Folder.ToUpperInvariant()));
    }

    /// <summary>Clear drops every step (the tab closes).</summary>
    [Fact]
    public void Clear_DropsEveryStep()
    {
        var trail = new ExploreArchiveTrail();
        _ = trail.Settle(ExploreOpeningRoute.Tree, true, Folder, Folder, "x.chd", Container);

        trail.Clear();

        Assert.Equal(0, trail.Count);
        Assert.Null(trail.Current);
    }
}
