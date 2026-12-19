using BethesdaMultitool.Core.AssetBrowse;
using Slfx77.Multitool.Core.Browsing;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the gallery's Include subfolders listing (ASSET-RECURSIVE) through the real tree builder, the source
///     ownership seam and the shared export-check owner. Fixture: top.dds, a\x.dds, a\w.dds, a\b\y.dds, a\b\c\z.dds,
///     a\d\v.dds and a\pack.bsa; the builder sorts each folder's children folders first, then by name.
/// </summary>
public sealed class AssetGalleryProjectionRecursionTests
{
    /// <summary>Immediate assets in a, followed by the assets under b, b\c and d.</summary>
    private static readonly string[] RecursiveListing = ["pack.bsa", "w.dds", "x.dds", "y.dds", "z.dds", "v.dds"];

    [Fact]
    public async Task FoldersAreIndependentOfRecursiveFilesAndOnlyImmediateChildrenAreNavigable()
    {
        await using var fixture = RecursionFixture.Standard();
        await fixture.PublishAsync();
        using var gallery = new AssetGalleryProjection(new AssetTreeSelection(fixture.Browser.Current!), "",
            AssetKindFilter.All, recursive: true, includeFolders: true);

        Assert.True(gallery.TryShowFolder(Folder(fixture.Source, "a")));
        var children = gallery.VisibleItems.Where(node => node.Kind == AssetNodeKind.Folder).ToArray();
        Assert.Equal(new[] { "b", "d" }, children.Select(node => node.Name));
        var foldersOnly = AssetKindFilter.All.With(AssetNodeKind.Texture, false).With(AssetNodeKind.Archive, false);
        Assert.True(gallery.TrySetKinds(foldersOnly));
        Assert.Equal(children, gallery.VisibleItems);
        Assert.True(gallery.TrySetKinds(AssetKindFilter.All));
        Assert.True(gallery.TryFocus(children[0]));
        Assert.True(gallery.TrySetIncludeFolders(false));
        Assert.Null(gallery.VisibleFocus);
        Assert.Equal(RecursiveListing, gallery.VisibleItems.Select(node => node.Name));
        Assert.False(gallery.TryFocus(children[0]));
        Assert.True(gallery.TrySetRecursive(false));
        Assert.True(gallery.TrySetIncludeFolders(true));
        Assert.True(gallery.TryShowFolder(children[0]));
        Assert.Contains(gallery.VisibleItems, node => node.Name == "c");
    }

    /// <summary>Immediate assets in a, the recursive listing's prefix.</summary>
    private static readonly string[] DirectListing = ["pack.bsa", "w.dds", "x.dds"];

    /// <summary>The near miss of a folders-first preorder walk (the builder's child order taken as it is).</summary>
    private static readonly string[] FoldersFirstListing = ["y.dds", "z.dds", "v.dds", "pack.bsa", "w.dds", "x.dds"];

    /// <summary>The near miss of a breadth-first walk.</summary>
    private static readonly string[] BreadthFirstListing = ["pack.bsa", "w.dds", "x.dds", "y.dds", "v.dds", "z.dds"];

    /// <summary>The search for b\c finds only the file under a\b\c.</summary>
    private static readonly string[] OnlyZ = ["z.dds"];

    /// <summary>
    ///     A folder lists its own files, then each subfolder's listing, depth first in tree order. Near misses: a
    ///     folders-first preorder walk (the nested files first) and a breadth-first walk (v before z).
    /// </summary>
    [Fact]
    public async Task Recursive_ListsTheFolderFilesThenEachSubfolderInTreeOrder()
    {
        await using var fixture = RecursionFixture.Standard();
        await fixture.PublishAsync();
        var browser = fixture.Browser;
        var source = fixture.Source;
        using var gallery = new AssetGalleryProjection(new AssetTreeSelection(browser.Current!), "",
            AssetKindFilter.All, recursive: true);

        Assert.True(gallery.Recursive);
        Assert.True(gallery.TryShowFolder(Folder(source, "a")));

        var names = gallery.Items.Select(node => node.Name).ToArray();
        Assert.Equal(RecursiveListing, names);
        Assert.NotEqual(FoldersFirstListing, names);
        Assert.NotEqual(BreadthFirstListing, names);
        Assert.Equal(gallery.Items, gallery.VisibleItems);
    }

    /// <summary>
    ///     Without subfolders the same folder lists its own files, which are the first rows of the recursive listing.
    ///     Catches an order that differs between the modes (the design's prefix rule).
    /// </summary>
    [Fact]
    public async Task NotRecursive_IsThePrefixOfRecursive()
    {
        await using var fixture = RecursionFixture.Standard();
        await fixture.PublishAsync();
        var browser = fixture.Browser;
        var source = fixture.Source;
        var selection = new AssetTreeSelection(browser.Current!);
        using var direct = new AssetGalleryProjection(selection, "", AssetKindFilter.All);
        using var recursive = new AssetGalleryProjection(selection, "", AssetKindFilter.All, recursive: true);

        Assert.False(direct.Recursive);
        Assert.True(direct.TryShowFolder(Folder(source, "a")));
        Assert.True(recursive.TryShowFolder(Folder(source, "a")));

        Assert.Equal(DirectListing, direct.Items.Select(node => node.Name));
        Assert.Equal(direct.Items, recursive.Items.Take(direct.Items.Count));
    }

    /// <summary>
    ///     Every asset is listed once, with folders held by the navigation tree.
    /// </summary>
    [Fact]
    public async Task Recursive_CountsEveryLeafOnce()
    {
        await using var fixture = RecursionFixture.Standard();
        await fixture.PublishAsync();
        var browser = fixture.Browser;
        var source = fixture.Source;
        var selection = new AssetTreeSelection(browser.Current!);
        using var gallery = new AssetGalleryProjection(selection, "", AssetKindFilter.All, recursive: true);

        Assert.True(gallery.TryShowFolder(Folder(source, "a")));
        Assert.Equal(6, gallery.Items.Count);
        Assert.Equal(6, gallery.Items.Distinct(ReferenceEqualityComparer.Instance).Count());
        Assert.DoesNotContain(gallery.Items, node => node.Kind == AssetNodeKind.Folder);

        Assert.True(gallery.TryShowFolder(source.Session.Root));
        Assert.Equal(7, gallery.Items.Count);
        Assert.Equal(selection.FileCount, gallery.Items.Count);
        Assert.Equal("top.dds", gallery.Items[0].Name);
    }

    /// <summary>
    ///     A container is one item: the listing never visits a leaf's own children, and such a child is not a member,
    ///     so it can be neither focused nor checked through the gallery, while the container itself can. Near misses: a
    ///     walk that descends every node with children or every expandable node, and a membership test that walks
    ///     every parent up to the folder (it would admit the archive's child).
    /// </summary>
    [Fact]
    public async Task Recursive_NeverListsAContainersChildren()
    {
        var root = new AssetNode("hand", string.Empty, AssetNodeKind.Folder, 0);
        var folder = new AssetNode("a", "a", AssetNodeKind.Folder, 0);
        var pack = new AssetNode("pack.bsa", @"a\pack.bsa", AssetNodeKind.Archive, 10);
        var inner = new AssetNode("inner.dds", @"a\pack.bsa\inner.dds", AssetNodeKind.Texture, 4);
        var loose = new AssetNode("w.dds", @"a\w.dds", AssetNodeKind.Texture, 4);
        root.AddChild(folder);
        folder.AddChild(pack);
        folder.AddChild(loose);
        pack.AddChild(inner);
        await using var fixture = new RecursionFixture(root);
        await fixture.PublishAsync();
        var browser = fixture.Browser;
        var selection = new AssetTreeSelection(browser.Current!);
        Assert.True(selection.ContainsCurrentNode(browser.Current!, inner));
        using var gallery = new AssetGalleryProjection(selection, "", AssetKindFilter.All, recursive: true);

        Assert.True(gallery.TryShowFolder(root));

        Assert.Equal(new[] { pack, loose }, gallery.Items);
        Assert.False(gallery.TryFocus(inner));
        Assert.False(gallery.TrySetChecked(inner, true));
        Assert.False(inner.IsChecked);
        Assert.True(gallery.TryFocus(pack));
        Assert.True(gallery.TrySetChecked(pack, true));
        Assert.True(pack.IsChecked);
    }

    /// <summary>
    ///     Turning subfolders off or on lists the same folder again and keeps the focus while it is still listed; the
    ///     same value changes nothing, and the folder is still the scope. Near misses: relisting through TryShowFolder
    ///     (refused for the same folder) and dropping the focus always.
    /// </summary>
    [Fact]
    public async Task TrySetRecursive_RelistsAndKeepsAListedFocus()
    {
        await using var fixture = RecursionFixture.Standard();
        await fixture.PublishAsync();
        var browser = fixture.Browser;
        var source = fixture.Source;
        using var gallery = new AssetGalleryProjection(new AssetTreeSelection(browser.Current!), "",
            AssetKindFilter.All, recursive: true);
        var folder = Folder(source, "a");
        Assert.True(gallery.TryShowFolder(folder));
        var w = Assert.Single(gallery.Items, node => node.Name == "w.dds");
        var y = Assert.Single(gallery.Items, node => node.Name == "y.dds");

        Assert.True(gallery.TryFocus(w));
        Assert.True(gallery.TrySetRecursive(false));
        Assert.Same(w, gallery.Focus);
        Assert.Equal(DirectListing, gallery.Items.Select(node => node.Name));

        Assert.False(gallery.TrySetRecursive(false));
        Assert.True(gallery.TrySetRecursive(true));
        Assert.Same(w, gallery.Focus);
        Assert.True(gallery.TryFocus(y));
        Assert.True(gallery.TrySetRecursive(false));
        Assert.Null(gallery.Focus);
        Assert.False(gallery.TryShowFolder(folder));
        Assert.Same(folder, gallery.Folder);
    }

    /// <summary>
    ///     Membership follows the mode: with subfolders a nested file can be focused and checked; without them it is
    ///     refused and its check stays. A plugin's actor is not a member of a folder scope (checked, not a near miss:
    ///     its parent is the plugin, so the folder-only walk refuses it before the actor exclusion matters). Near
    ///     misses: a membership that tests only the parent, and the old per-item set left stale.
    /// </summary>
    [Fact]
    public async Task Recursive_MembershipFollowsTheMode()
    {
        await using var fixture = RecursionFixture.Standard();
        await fixture.PublishAsync();
        var browser = fixture.Browser;
        var source = fixture.Source;
        using var gallery = new AssetGalleryProjection(new AssetTreeSelection(browser.Current!), "",
            AssetKindFilter.All, recursive: true);
        Assert.True(gallery.TryShowFolder(Folder(source, "a")));
        var y = Assert.Single(gallery.Items, node => node.Name == "y.dds");

        Assert.True(gallery.TryFocus(y));
        Assert.True(gallery.TrySetChecked(y, true));
        Assert.True(gallery.TrySetRecursive(false));
        Assert.False(gallery.TryFocus(y));
        Assert.False(gallery.TrySetChecked(y, false));
        Assert.True(y.IsChecked);
        var b = Folder(source, @"a\b");
        Assert.False(gallery.TryFocus(b));
        Assert.False(gallery.TrySetChecked(b, false));
        Assert.True(y.IsChecked);
        Assert.True(gallery.TryShowFolder(b));
        Assert.Same(y, Assert.Single(gallery.Items));

        var (pluginRoot, plugin) = AssetActorBranchTests.PluginTree();
        var branch = AssetActorBranch.Create(plugin, AssetActorBranchTests.Rows(), AssetActorBranchTests.Races);
        await using var actorFixture = new RecursionFixture(pluginRoot);
        await actorFixture.PublishAsync();
        using var folderScope = new AssetGalleryProjection(new AssetTreeSelection(actorFixture.Browser.Current!), "",
            AssetKindFilter.All, recursive: true);
        Assert.True(folderScope.TryShowFolder(pluginRoot));
        Assert.Contains(plugin, folderScope.Items);
        Assert.False(folderScope.TryFocus(branch.Actors[0]));
        Assert.True(folderScope.TryFocus(plugin));
    }

    /// <summary>
    ///     With subfolders, search reaches the whole subtree by path and name. Catches a search left on the folder's
    ///     own files.
    /// </summary>
    [Fact]
    public async Task Recursive_SearchesTheSubtreeByPath()
    {
        await using var fixture = RecursionFixture.Standard();
        await fixture.PublishAsync();
        var browser = fixture.Browser;
        var source = fixture.Source;
        using var gallery = new AssetGalleryProjection(new AssetTreeSelection(browser.Current!), "",
            AssetKindFilter.All, recursive: true);
        Assert.True(gallery.TryShowFolder(Folder(source, "a")));

        Assert.True(gallery.TrySetQuery(@"b\c"));
        Assert.Equal(OnlyZ, gallery.VisibleItems.Select(node => node.Name));
        Assert.True(gallery.TrySetQuery("x.dds"));
        Assert.Equal("x.dds", Assert.Single(gallery.VisibleItems).Name);
    }

    /// <summary>
    ///     The type filter's "other" count and the per-kind counts follow the listing in both modes: five textures
    ///     and one archive with subfolders, two and one without. Near miss: counts taken over the direct files only.
    /// </summary>
    [Fact]
    public async Task TypeFilterCounts_FollowTheListingInBothModes()
    {
        await using var fixture = RecursionFixture.Standard();
        await fixture.PublishAsync();
        var browser = fixture.Browser;
        var source = fixture.Source;
        var noTextures = AssetKindFilter.All.With(AssetNodeKind.Texture, false);
        using var gallery = new AssetGalleryProjection(new AssetTreeSelection(browser.Current!), "", noTextures,
            recursive: true);
        AssetNodeKind[] listed = [AssetNodeKind.Texture, AssetNodeKind.Archive];
        Assert.True(gallery.TryShowFolder(Folder(source, "a")));

        Assert.Equal(5, gallery.OtherCount);
        Assert.DoesNotContain(gallery.VisibleItems, node => node.Kind == AssetNodeKind.Folder);
        var request = gallery.CreateRequest("", AssetGallerySort.None, null, null).Run(TestContext.Current.CancellationToken);
        Assert.Equal(gallery.VisibleItems, request.Order);
        Assert.Equal(
            new[] { new AssetKindCount(AssetNodeKind.Texture, 5), new AssetKindCount(AssetNodeKind.Archive, 1) },
            AssetKindCensus.Scoped(listed, gallery.Items));

        Assert.True(gallery.TrySetRecursive(false));
        Assert.Equal(2, gallery.OtherCount);
        Assert.Equal(
            new[] { new AssetKindCount(AssetNodeKind.Texture, 2), new AssetKindCount(AssetNodeKind.Archive, 1) },
            AssetKindCensus.Scoped(listed, gallery.Items));
    }

    /// <summary>
    ///     A scope change leaves nothing of the previous listing, and disposal empties it. There is no asynchronous
    ///     step to cancel (the listing is synchronous); this pins that no old row outlives its scope.
    /// </summary>
    [Fact]
    public async Task NoListOutlivesItsScope()
    {
        await using var fixture = RecursionFixture.Standard();
        await fixture.PublishAsync();
        var browser = fixture.Browser;
        var source = fixture.Source;
        using var gallery = new AssetGalleryProjection(new AssetTreeSelection(browser.Current!), "",
            AssetKindFilter.All, recursive: true);
        Assert.True(gallery.TryShowFolder(Folder(source, "a")));
        var previous = gallery.Items.ToArray();

        Assert.True(gallery.TryShowFolder(Folder(source, @"a\d")));

        Assert.Equal("v.dds", Assert.Single(gallery.Items).Name);
        Assert.DoesNotContain(previous, node => node.Name != "v.dds" && gallery.Items.Contains(node));
        gallery.Dispose();
        Assert.Empty(gallery.Items);
        Assert.False(gallery.TrySetRecursive(false));
    }

    /// <summary>The folder at a source-relative path.</summary>
    /// <param name="source">The source.</param>
    /// <param name="path">The folder's virtual path.</param>
    /// <returns>The folder node.</returns>
    private static AssetNode Folder(BethesdaBrowseSource source, string path)
    {
        var node = source.Session.Root;
        foreach (var segment in path.Split('\\'))
        {
            node = Assert.Single(node.Children,
                child => child.Kind == AssetNodeKind.Folder && child.Name == segment);
        }

        return node;
    }
}

/// <summary>
///     One mounted source for the Include subfolders tests: its file system, session, source and browser, created in
///     the constructor and owned here, so a test holds the whole set with one <c>await using</c>. The browser owns the
///     source once it is published; disposing everything again is harmless (the session's release is idempotent).
/// </summary>
internal sealed class RecursionFixture : IAsyncDisposable
{
    /// <summary>top.dds, a\x.dds, a\w.dds, a\b\y.dds, a\b\c\z.dds, a\d\v.dds and a\pack.bsa.</summary>
    private static readonly (string Path, long Size)[] StandardEntries =
    [
        ("top.dds", 1),
        ("a/x.dds", 2),
        ("a/w.dds", 3),
        ("a/b/y.dds", 4),
        ("a/b/c/z.dds", 5),
        ("a/d/v.dds", 6),
        ("a/pack.bsa", 7)
    ];

    private readonly FakeGameFileSystem _files;

    /// <summary>A tree the real builder makes from the given entries.</summary>
    /// <param name="entries">Bounded synthetic paths and lengths.</param>
    internal RecursionFixture((string Path, long Size)[] entries)
    {
        _files = new FakeGameFileSystem(entries);
        Session = new AssetBrowseSession(_files, "gallery", "gallery", AssetTreeBuilder.Build(_files, "gallery"));
        Source = new BethesdaBrowseSource(Session);
        Browser = new BrowserSession();
    }

    /// <summary>A hand-built tree behind an empty file system, for shapes the builder does not make.</summary>
    /// <param name="root">The tree's root folder.</param>
    internal RecursionFixture(AssetNode root)
    {
        _files = new FakeGameFileSystem();
        Session = new AssetBrowseSession(_files, "hand", "hand", root);
        Source = new BethesdaBrowseSource(Session);
        Browser = new BrowserSession();
    }

    /// <summary>The browser the source is published to.</summary>
    internal BrowserSession Browser { get; }

    /// <summary>The source.</summary>
    internal BethesdaBrowseSource Source { get; }

    /// <summary>The source's session.</summary>
    internal AssetBrowseSession Session { get; }

    /// <summary>The seven-file fixture.</summary>
    /// <returns>A new fixture the caller disposes.</returns>
    internal static RecursionFixture Standard() => new(StandardEntries);

    /// <summary>Publishes the source to the browser.</summary>
    /// <returns>Completion of the publication.</returns>
    internal ValueTask PublishAsync() => Browser.ReplaceAsync(Source, TestContext.Current.CancellationToken);

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await Browser.DisposeAsync();
        await Source.DisposeAsync();
        Session.Dispose();
        _files.Dispose();
    }
}
