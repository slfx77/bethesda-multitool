using BethesdaMultitool.Core.AssetBrowse;
using Slfx77.Multitool.Core.Browsing;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Pins the per-kind leaf census the type-filter flyout is built from.</summary>
public sealed class AssetKindCensusTests
{
    /// <summary>Every present kind is counted once per leaf, listed in display order, and absent kinds are absent.</summary>
    [Fact]
    public void Present_CountsLeavesPerKindInDisplayOrder()
    {
        using var fs = new FakeGameFileSystem(("a.dds", 1), ("b\\c.frm", 2), ("b\\d.nif", 3), ("b\\e\\f.wav", 4),
            ("g.bik", 5), ("noext", 6));
        var root = AssetTreeBuilder.Build(fs, "root");

        var present = AssetKindCensus.Present(root);

        Assert.Equal(new[]
        {
            new AssetKindCount(AssetNodeKind.Texture, 1),
            new AssetKindCount(AssetNodeKind.Sprite, 1),
            new AssetKindCount(AssetNodeKind.Model, 1),
            new AssetKindCount(AssetNodeKind.Audio, 1),
            new AssetKindCount(AssetNodeKind.Video, 1),
            new AssetKindCount(AssetNodeKind.Raw, 1)
        }, present);
        Assert.DoesNotContain(present, count => count.Kind == AssetNodeKind.Folder);
        Assert.DoesNotContain(present, count => count.Kind == AssetNodeKind.Text);
        Assert.Equal(6, present.Sum(count => count.Count));
    }

    /// <summary>Several leaves of one kind in different folders add up to one row.</summary>
    [Fact]
    public void Present_AddsUpLeavesOfOneKindAcrossFolders()
    {
        using var fs = new FakeGameFileSystem(("x\\a.dds", 1), ("y\\b.dds", 2), ("c.dds", 3), ("y\\z\\d.png", 4));
        var root = AssetTreeBuilder.Build(fs, "root");

        var present = AssetKindCensus.Present(root);

        var texture = Assert.Single(present);
        Assert.Equal(new AssetKindCount(AssetNodeKind.Texture, 4), texture);
    }

    /// <summary>A root with no leaves has nothing to list.</summary>
    [Fact]
    public void Present_EmptyRootIsEmpty()
    {
        using var fs = new FakeGameFileSystem();

        Assert.Empty(AssetKindCensus.Present(AssetTreeBuilder.Build(fs, "root")));
    }

    /// <summary>A 2048-folder chain is walked without recursion, so the census cannot overflow the stack.</summary>
    [Fact]
    public void Present_WalksADeepChainIteratively()
    {
        var path = string.Join('\\', Enumerable.Repeat("d", 2048)) + "\\leaf.nif";
        using var fs = new FakeGameFileSystem((path, 1));
        var root = AssetTreeBuilder.Build(fs, "root");

        var present = AssetKindCensus.Present(root);

        Assert.Equal(new AssetKindCount(AssetNodeKind.Model, 1), Assert.Single(present));
    }

    /// <summary>
    ///     The owner's Arena report: the whole source holds a map, the open folder holds none. Scoped to the
    ///     folder's direct files the map row reads zero, the folder's own files are counted, and a subfolder's
    ///     contents are not.
    /// </summary>
    [Fact]
    public void Scoped_CountsOnlyTheViewsLeavesInTheListedOrderWithZeros()
    {
        using var fs = new FakeGameFileSystem(("a.dds", 1), ("b.dds", 2), ("c.wav", 3), ("sub\\d.mif", 4),
            ("sub\\e.dds", 5));
        var root = AssetTreeBuilder.Build(fs, "root");
        var listed = AssetKindCensus.Present(root).Select(entry => entry.Kind).ToArray();

        var scoped = AssetKindCensus.Scoped(listed, root.Children);

        Assert.Equal(new[] { AssetNodeKind.Texture, AssetNodeKind.Audio, AssetNodeKind.Map }, listed);
        Assert.Equal(new[]
        {
            new AssetKindCount(AssetNodeKind.Texture, 2),
            new AssetKindCount(AssetNodeKind.Audio, 1),
            new AssetKindCount(AssetNodeKind.Map, 0)
        }, scoped);
    }

    /// <summary>Scoped to the subfolder instead, the same list reads the subfolder's files and nothing above it.</summary>
    [Fact]
    public void Scoped_FollowsTheViewWhenTheFolderChanges()
    {
        using var fs = new FakeGameFileSystem(("a.dds", 1), ("c.wav", 3), ("sub\\d.mif", 4), ("sub\\e.dds", 5),
            ("sub\\f.mif", 6));
        var root = AssetTreeBuilder.Build(fs, "root");
        var listed = AssetKindCensus.Present(root).Select(entry => entry.Kind).ToArray();
        var sub = Assert.Single(root.Children, node => node.Kind == AssetNodeKind.Folder);

        var scoped = AssetKindCensus.Scoped(listed, sub.Children);

        Assert.Equal(new[]
        {
            new AssetKindCount(AssetNodeKind.Texture, 1),
            new AssetKindCount(AssetNodeKind.Audio, 0),
            new AssetKindCount(AssetNodeKind.Map, 2)
        }, scoped);
    }

    /// <summary>A scope leaf of a kind the filter does not list is not counted, and the order is the list's, not the census's.</summary>
    [Fact]
    public void Scoped_IgnoresUnlistedKindsAndKeepsTheListedOrder()
    {
        using var fs = new FakeGameFileSystem(("a.dds", 1), ("b.wav", 2), ("c.wav", 3), ("d.nif", 4));
        var root = AssetTreeBuilder.Build(fs, "root");

        var scoped = AssetKindCensus.Scoped([AssetNodeKind.Audio, AssetNodeKind.Texture], root.Children);

        Assert.Equal(new[] { new AssetKindCount(AssetNodeKind.Audio, 2), new AssetKindCount(AssetNodeKind.Texture, 1) },
            scoped);
    }

    /// <summary>An empty view still lists every kind, each at zero, so the options and their decisions survive.</summary>
    [Fact]
    public void Scoped_AnEmptyViewListsEveryKindAtZero()
    {
        var scoped = AssetKindCensus.Scoped([AssetNodeKind.Sprite, AssetNodeKind.Video], Array.Empty<AssetNode>());

        Assert.Equal(new[] { new AssetKindCount(AssetNodeKind.Sprite, 0), new AssetKindCount(AssetNodeKind.Video, 0) },
            scoped);
    }

    /// <summary>A folder, an undefined kind or a repeated kind is not a valid option list.</summary>
    [Fact]
    public void Scoped_RejectsFoldersUndefinedAndRepeatedKinds()
    {
        var none = Array.Empty<AssetNode>();

        Assert.Throws<ArgumentOutOfRangeException>(() => AssetKindCensus.Scoped([AssetNodeKind.Folder], none));
        Assert.Throws<ArgumentOutOfRangeException>(() => AssetKindCensus.Scoped([(AssetNodeKind)999], none));
        Assert.Throws<ArgumentException>(() => AssetKindCensus.Scoped([AssetNodeKind.Map, AssetNodeKind.Map], none));
        Assert.Throws<ArgumentNullException>(() => AssetKindCensus.Scoped(null!, none));
        Assert.Throws<ArgumentNullException>(() => AssetKindCensus.Scoped([AssetNodeKind.Map], null!));
    }

    /// <summary>
    ///     Through the real Shared selection: replacing the options with folder-scoped counts keeps a hidden kind
    ///     hidden even where the folder has none of it, which is why the list stays the source's.
    /// </summary>
    [Fact]
    public void Scoped_CountsKeepTheSharedSelectionsDecisions()
    {
        using var fs = new FakeGameFileSystem(("a.dds", 1), ("sub\\d.mif", 4));
        var root = AssetTreeBuilder.Build(fs, "root");
        var listed = AssetKindCensus.Present(root).Select(entry => entry.Kind).ToArray();
        var selection = new BrowserTypeFilterSelection();
        selection.ReplaceOptions(AssetKindLabels.CreateFilterOptions(AssetKindCensus.Present(root)));
        selection.SetSelected(AssetKindLabels.FilterId(AssetNodeKind.Map), false);

        selection.ReplaceOptions(AssetKindLabels.CreateFilterOptions(AssetKindCensus.Scoped(listed, root.Children)));

        Assert.Equal(new[] { 1L, 0L }, selection.Options.Select(option => option.Count));
        Assert.Equal(new[] { AssetNodeKind.Texture }, AssetKindLabels.SelectedKinds(selection.SelectedIds));
    }
}
