using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Localization;
using Slfx77.Multitool.Core.Browsing;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins how a plugin's listed actors (plan slice A9) take part in browsing, through the real source tree, its export
///     check owner and the gallery projection: the type filter lists Actors with their count, the tree shows them under the
///     plugin and hides them by kind, the gallery shows them when the plugin or one of them is selected and searches them
///     as the Actors tab does, they are never checked, a selected actor routes to the actor preview, and its copy commands
///     are a node's.
/// </summary>
public sealed class AssetActorBrowsingTests
{
    /// <summary>The census lists Actors after Plugins with the branch's count; without a branch nothing changes.</summary>
    [Fact]
    public async Task TheCensusListsActorsWithTheirCount()
    {
        await using var mounted = await MountAsync();

        var without = AssetKindCensus.Present(mounted.Root);
        var with = AssetKindCensus.Present(mounted.Root, mounted.Branch);

        Assert.DoesNotContain(without, count => count.Kind == AssetNodeKind.Actor);
        Assert.Equal(without.Count + 1, with.Count);
        Assert.Equal(new AssetKindCount(AssetNodeKind.Actor, 6), Assert.Single(with, count => count.Kind == AssetNodeKind.Actor));
        var kinds = with.Select(count => count.Kind).ToList();
        Assert.Equal(kinds.IndexOf(AssetNodeKind.Plugin) + 1, kinds.IndexOf(AssetNodeKind.Actor));
        Assert.Equal(without.Where(count => count.Kind != AssetNodeKind.Actor), with.Where(count => count.Kind != AssetNodeKind.Actor));
    }

    /// <summary>
    ///     The filter's counts follow the open scope: the plugin's actors count as Actors and nothing else, and a folder's
    ///     files count no actor.
    /// </summary>
    [Fact]
    public async Task TheFilterCountsFollowTheOpenScope()
    {
        await using var mounted = await MountAsync();
        var listed = AssetKindCensus.Present(mounted.Root, mounted.Branch).Select(count => count.Kind).ToArray();
        using var gallery = new AssetGalleryProjection(mounted.Selection, "", AssetKindFilter.All);

        Assert.True(gallery.TryShowScope(mounted.Plugin, mounted.Branch));
        var actorScope = AssetKindCensus.Scoped(listed, gallery.Items);
        Assert.Equal(6, Assert.Single(actorScope, count => count.Kind == AssetNodeKind.Actor).Count);
        Assert.All(actorScope.Where(count => count.Kind != AssetNodeKind.Actor), count => Assert.Equal(0, count.Count));

        Assert.True(gallery.TryShowScope(mounted.Root, mounted.Branch));
        var folderScope = AssetKindCensus.Scoped(listed, gallery.Items);
        Assert.Equal(0, Assert.Single(folderScope, count => count.Kind == AssetNodeKind.Actor).Count);
        Assert.Equal(1, Assert.Single(folderScope, count => count.Kind == AssetNodeKind.Plugin).Count);
    }

    /// <summary>The filter names the kind Actors through the application catalog, and its captions are authored.</summary>
    [Fact]
    public void TheFilterNamesActorsThroughTheApplicationCatalog()
    {
        var option = Assert.Single(AssetKindLabels.CreateFilterOptions([new AssetKindCount(AssetNodeKind.Actor, 4)]));

        Assert.Equal("Actor", option.Id);
        Assert.Equal("AssetTypeFilter_Actors", option.LabelKey);
        Assert.Equal(4L, option.Count);
        Assert.Equal([AssetNodeKind.Actor], AssetKindLabels.SelectedKinds(["Actor"]));
        Assert.Equal("Actors", EnglishResources.All["AssetTypeFilter_Actors"]);
        Assert.Equal("Actor", EnglishResources.All[AssetKindLabels.CaptionKey(AssetNodeKind.Actor)]);
    }

    /// <summary>
    ///     The tree shows the actors as the plugin's children; excluding Actors hides them and keeps the plugin, excluding
    ///     Plugins keeps the plugin as their container, excluding both hides it; actors never count as files.
    /// </summary>
    [Fact]
    public async Task TheTreeShowsActorsUnderThePluginAndHidesThemByKind()
    {
        await using var mounted = await MountAsync();
        var all = AssetTreeVisibility.Compute(mounted.Root, AssetKindFilter.All, mounted.Branch);

        Assert.Equal(mounted.Branch.Actors, all.VisibleChildren(mounted.Plugin));
        Assert.All(mounted.Branch.Actors, actor => Assert.True(all.IsVisible(actor)));
        Assert.Equal(AssetTreeVisibility.Compute(mounted.Root, AssetKindFilter.All).TotalFileCount, all.TotalFileCount);

        var noActors = AssetTreeVisibility.Compute(mounted.Root, AssetKindFilter.All.With(AssetNodeKind.Actor, false),
            mounted.Branch);
        Assert.Empty(noActors.VisibleChildren(mounted.Plugin));
        Assert.True(noActors.IsVisible(mounted.Plugin));
        Assert.Equal(noActors.TotalFileCount, noActors.VisibleFileCount);

        var noPlugins = AssetTreeVisibility.Compute(mounted.Root, AssetKindFilter.All.With(AssetNodeKind.Plugin, false),
            mounted.Branch);
        Assert.True(noPlugins.IsVisible(mounted.Plugin));
        Assert.Equal(mounted.Branch.Actors, noPlugins.VisibleChildren(mounted.Plugin));

        var neither = AssetTreeVisibility.Compute(mounted.Root,
            AssetKindFilter.All.With(AssetNodeKind.Plugin, false).With(AssetNodeKind.Actor, false), mounted.Branch);
        Assert.False(neither.IsVisible(mounted.Plugin));
        Assert.DoesNotContain(mounted.Plugin, neither.VisibleChildren(mounted.Root));
    }

    /// <summary>
    ///     Selecting the plugin or one of its actors shows the actors in the Actors tab's order; another leaf shows its
    ///     folder again; without a branch the plugin shows the folder it is in.
    /// </summary>
    [Fact]
    public async Task TheGalleryShowsThePluginsActorsAsAScope()
    {
        await using var mounted = await MountAsync();
        using var gallery = new AssetGalleryProjection(mounted.Selection, "", AssetKindFilter.All);

        Assert.True(gallery.TryShowScope(mounted.Plugin, mounted.Branch));
        Assert.Same(mounted.Branch, gallery.Actors);
        Assert.Same(mounted.Plugin, gallery.Folder);
        Assert.Equal(mounted.Branch.Actors, gallery.Items);
        Assert.Equal(gallery.Items, gallery.VisibleItems);
        Assert.False(gallery.TryShowScope(mounted.Branch.Actors[2], mounted.Branch));
        Assert.True(gallery.TryFocus(mounted.Branch.Actors[2]));

        var text = Assert.Single(mounted.Root.Children, node => node.Kind == AssetNodeKind.Text);
        Assert.True(gallery.TryShowScope(text, mounted.Branch));
        Assert.Null(gallery.Actors);
        Assert.Same(mounted.Root, gallery.Folder);
        Assert.Contains(mounted.Plugin, gallery.Items);
        Assert.DoesNotContain(gallery.Items, node => node.Kind == AssetNodeKind.Actor);

        Assert.True(gallery.TryShowScope(mounted.Plugin, mounted.Branch));
        Assert.True(gallery.TryShowScope(mounted.Plugin, null));
        Assert.Same(mounted.Root, gallery.Folder);
    }

    /// <summary>The gallery search finds an actor by name, by its Editor ID and by its FormID, as the Actors tab's does.</summary>
    [Fact]
    public async Task TheGallerySearchMatchesNameEditorIdAndFormId()
    {
        await using var mounted = await MountAsync();
        using var gallery = new AssetGalleryProjection(mounted.Selection, "", AssetKindFilter.All);
        Assert.True(gallery.TryShowScope(mounted.Plugin, mounted.Branch));
        var boone = Assert.Single(gallery.Items, node => node.Name == "Boone");

        Assert.True(gallery.TrySetQuery("boone"));
        Assert.Same(boone, Assert.Single(gallery.VisibleItems));
        Assert.True(gallery.TrySetQuery("CraigBoone"));
        Assert.Same(boone, Assert.Single(gallery.VisibleItems));
        Assert.True(gallery.TrySetQuery("92bd2"));
        Assert.Same(boone, Assert.Single(gallery.VisibleItems));
        Assert.True(gallery.TrySetQuery(@"CREA\"));
        Assert.Equal(2, gallery.VisibleItems.Count);
        Assert.True(gallery.TrySetQuery(""));
        Assert.Equal(6, gallery.VisibleItems.Count);
    }

    /// <summary>An actor has no export check: a gallery check is refused and the export selection is unchanged.</summary>
    [Fact]
    public async Task AnActorIsNeverChecked()
    {
        await using var mounted = await MountAsync();
        using var gallery = new AssetGalleryProjection(mounted.Selection, "", AssetKindFilter.All);
        Assert.True(gallery.TryShowScope(mounted.Plugin, mounted.Branch));
        var actor = gallery.Items[0];

        Assert.False(gallery.TrySetChecked(actor, true));
        Assert.Equal(0, mounted.Selection.Checks.SelectedCount);
        Assert.False(mounted.Selection.Checks.ContainsNode(actor));
        Assert.False(mounted.Selection.ContainsCurrentNode(mounted.Snapshot, actor));
        mounted.Selection.SetChecked(mounted.Snapshot, mounted.Plugin, true);
        Assert.True(mounted.Plugin.IsChecked);
        Assert.False(actor.IsChecked);
        Assert.Equal([mounted.Plugin], mounted.Selection.CaptureSelected(mounted.Snapshot));
    }

    /// <summary>A selected actor routes to the actor preview whatever its name looks like; the plugin keeps no preview.</summary>
    [Fact]
    public async Task ASelectedActorRoutesToTheActorPreview()
    {
        await using var mounted = await MountAsync();

        Assert.All(mounted.Branch.Actors, actor =>
        {
            Assert.Equal(AssetPreviewSurface.Actor, AssetPreviewRouting.Select(mounted.Snapshot, actor, nativeDocumentAvailable: true));
            Assert.Equal(AssetPreviewSurface.Actor, AssetPreviewRouting.Select(null, actor, nativeDocumentAvailable: false));
        });
        Assert.Equal(AssetPreviewSurface.None, AssetPreviewRouting.Select(mounted.Snapshot, mounted.Plugin, false));
    }

    /// <summary>Copying works on an actor as on any node: its name, and its path naming the record.</summary>
    [Fact]
    public async Task CopyCommandsCopyAnActorsNameAndRecordPath()
    {
        await using var mounted = await MountAsync();
        var boone = Assert.Single(mounted.Branch.Actors, node => node.Name == "Boone");

        Assert.Equal(
            [new AssetCopyCommand(AssetCopyCommands.CopyNameKey, "Boone"),
                new AssetCopyCommand(AssetCopyCommands.CopyPathKey, @"FalloutNV.esm\NPC_\00092BD2")],
            AssetCopyCommands.For(boone));
    }

    /// <summary>Every caption the actor nodes add is authored in English, with no em or en dash.</summary>
    [Theory]
    [InlineData("AssetKind_Actor")]
    [InlineData("AssetTypeFilter_Actors")]
    [InlineData("AssetTypeFilter_Scope.Text")]
    [InlineData("AssetActors_Listing")]
    [InlineData("AssetGallery_ActorCounts")]
    [InlineData("AssetPreview_ActorComposing")]
    [InlineData("AssetPreview_ActorParts")]
    [InlineData("AssetPreview_ActorNoGeometry")]
    [InlineData("AssetPreview_ViewerUnavailable")]
    public void ActorCaptionsAreAuthored(string key)
    {
        Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
        Assert.False(string.IsNullOrWhiteSpace(text), key);
        Assert.DoesNotContain((char)0x2014, text);
        Assert.DoesNotContain((char)0x2013, text);
    }

    /// <summary>Mounts a Data-like source with a plugin, an archive and a text file, and lists six actors under the plugin.</summary>
    private static async Task<MountedActors> MountAsync()
    {
        var browser = new BrowserSession();
        var filesystem = new FakeGameFileSystem(("FalloutNV.esm", 245_650_747), ("Fallout - Main.bsa", 9), ("notes.txt", 3));
        var source = new BethesdaBrowseSource(new AssetBrowseSession(filesystem, "Data", "Data",
            AssetTreeBuilder.Build(filesystem, "Data")));
        await browser.ReplaceAsync(source, TestContext.Current.CancellationToken);
        var snapshot = browser.Current!;
        var root = source.Session.Root;
        var plugin = Assert.Single(root.Children, node => node.Kind == AssetNodeKind.Plugin);
        return new MountedActors(browser, snapshot, new AssetTreeSelection(snapshot), root, plugin,
            AssetActorBranch.Create(plugin, AssetActorBranchTests.Rows(), AssetActorBranchTests.Races));
    }

    /// <summary>One mounted source with its export check owner and the actors its plugin lists.</summary>
    private sealed record MountedActors(
        BrowserSession Browser,
        BrowserSnapshot Snapshot,
        AssetTreeSelection Selection,
        AssetNode Root,
        AssetNode Plugin,
        AssetActorBranch Branch) : IAsyncDisposable
    {
        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            return Browser.DisposeAsync();
        }
    }
}
