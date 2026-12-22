using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins how Explore &gt; Maps hosts the Shared world viewer for a classic source with a registered world adapter (slice
///     S5): the markup slot and the WinUI lifecycle wiring around <c>ClassicWorldMapPane</c>.
/// </summary>
/// <remarks>
///     A source contract because none of it runs headless: <c>App/**</c> is excluded from the portable target, and the host
///     is a WinUI control with a Direct3D 12 presenter. The decisions themselves are Core and tested for real:
///     which games get the viewer (<c>ClassicWorldAdaptersTests</c>), the source's open, dimension and disposal rules, and
///     the Arena presentations (<c>ArenaWorldDocumentSourceTests</c>).
/// </remarks>
public sealed class ClassicWorldMapsSourceContractTests
{
    /// <summary>WinUI waits for a real Assets demand before tree preparation, and retires that waiter before its lease.</summary>
    [Fact]
    public void DataMount_DefersTreeUntilAssetsDemand_AndDrainsThePresentationWaiter()
    {
        var workspace = SourceContract.ReadAppSource("ExploreTab.xaml.cs");
        Assert.Contains("deferDataTree: true", workspace, StringComparison.Ordinal);
        Assert.Contains("await AssetsBrowser.AttachWorkspaceSourceAsync(_browser.Current!, cancellation.Token);",
            workspace, StringComparison.Ordinal);
        var assets = SourceContract.ReadAppSource("AssetBrowserTab.Explore.cs");
        var attach = SourceContract.Extract(assets, "internal async Task AttachWorkspaceSourceAsync(", "\n    }\n");
        SourceContract.AssertContainsIgnoringWhitespace(
            "if (_assetsPresentationActive) { await EnsureAssetsPresentationAsync(cancellationToken); }", attach);
        Assert.DoesNotContain("session.Root", attach, StringComparison.Ordinal);
        var prepare = SourceContract.Extract(assets, "private async Task<bool> PrepareAssetsPresentationAsync(", "\n    }\n");
        SourceContract.AssertOrder(prepare, "await session.EnsureTreeAsync(cancellationToken);",
            "RequireAssetPresentationSource(snapshot, generation);", "_assetsPresentationActive && EnsureAssetsPresentation()");
        var tab = SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs");
        var close = SourceContract.Extract(tab, "public ValueTask CloseSourceAsync()", "\n    }\n");
        SourceContract.AssertOrder(close, "_sourceClosing = true;", "_assetsPreparationCancellation?.Cancel();",
            "CloseSourceObservedAsync(");
        var retire = SourceContract.Extract(tab, "private async Task CloseSourceCoreAsync(int generation)", "\n    }\n");
        SourceContract.AssertOrder(retire, "await preparation;", "await _assetsActivationWork;", "await lease.DisposeAsync();");
    }

    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>
    ///     The world viewer's slot is a collapsed content slot beside the classic map card, not inside it (the viewer brings
    ///     its own cards, as the asset columns do), with an automation identity for probes.
    /// </summary>
    [Fact]
    public void MapsSurface_HasAWorldViewerSlotBesideTheClassicMapCard()
    {
        var document = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));

        var slot = Assert.Single(document.Descendants(), static element => Name(element) == "WorldViewerSlot");
        var card = Assert.Single(document.Descendants(), static element => Name(element) == "WorkspaceMapPane");

        Assert.Equal("ContentControl", slot.Name.LocalName);
        Assert.Equal("Collapsed", (string?)slot.Attribute("Visibility"));
        Assert.Equal("Explore.Maps.World", (string?)slot.Attribute("AutomationProperties.AutomationId"));
        Assert.Equal("BrowserLayout", Name(slot.Parent!));
        Assert.Same(card.Parent, slot.Parent);
    }

    /// <summary>
    ///     The pane's lifecycle: a source attaches to the world viewer before its tree is shown; a map file selected in Assets
    ///     goes to the viewer before anything touches the classic 2D pane; closing a source retires the viewer's source and
    ///     re-chooses the surface; disposal awaits the viewer after the native document preview, and the window's graphics wait
    ///     for both (WindowResourcesRetired); the window lends its graphics after creating them; Explore runs the viewer only
    ///     for the Maps variant of the Assets pane; and the 3D presenter exists only for a three-dimensional game, on the
    ///     window's graphics, reused across entries, created with the source's default-off layer sets turned off (an existing
    ///     presenter is told to turn them off when the source opens).
    /// </summary>
    [Fact]
    public void WorldViewer_IsWiredIntoTheMapsLifecycle()
    {
        var explore = SourceContract.ReadAppSource("AssetBrowserTab.Explore.cs");
        SourceContract.AssertOrderIgnoringWhitespace(explore, "_session = source.Session;", "_worldMaps.Attach(_session);",
            "UpdateMapSurfaces();", "if (_assetsPresentationActive) { await EnsureAssetsPresentationAsync(cancellationToken); }");
        var presentation = SourceContract.Extract(explore, "private bool EnsureAssetsPresentation()", "\n    }\n");
        SourceContract.AssertOrder(presentation, "AttachGallerySource();", "ShowTree(selection);",
            "var folder = session.InitialGalleryFolder;", "ShowGallery(folder);");
        var surfaces = SourceContract.Extract(explore, "private void UpdateMapSurfaces()", "\n    }\n");
        SourceContract.AssertOrder(surfaces, "WorkspaceMapPane.Visibility = _mapsShown && !world",
            "WorldViewerSlot.Visibility = _mapsShown && world", "_worldMaps.SetShown(_mapsShown && world);");

        var tab = SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs");
        var showLevel = SourceContract.Extract(tab, "private void ShowLevel2D(AssetNode node)", "\n    }\n");
        SourceContract.AssertOrder(showLevel, "if (_worldMaps.IsActive)", "_worldMaps.ShowAsset(node);", "return;",
            "AssetLevel2DSource.CanOpen(node)", "Level2dMap.SetSource(");
        var close = SourceContract.Extract(tab, "private async Task CloseSourceCoreAsync(int generation)", "\n    }\n");
        SourceContract.AssertOrder(close, "await _worldMaps.CloseSourceAsync();", "UpdateMapSurfaces();");
        var dispose = SourceContract.Extract(tab, "private async Task DisposeCoreAsync()", "\n    }\n");
        SourceContract.AssertOrder(dispose, "await DisposeNativeDocumentPreviewAsync();", "await _worldMaps.DisposeAsync();");
        SourceContract.AssertContainsIgnoringWhitespace("_flic.NativeResourcesRetired && _worldMaps.NativeResourcesRetired",
            SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs"));
        var workspace = SourceContract.ReadAppSource("ExploreTab.xaml.cs");
        Assert.Contains("WindowResourcesRetired => AssetsBrowser.WindowResourcesRetired && DataBrowser.WindowResourcesRetired && _browserRetired;",
            workspace, StringComparison.Ordinal);
        SourceContract.AssertOrder(workspace, "if (AssetsBrowser.WindowResourcesRetired && DataBrowser.WindowResourcesRetired && questPreviewsRetired)",
            "await _browser.DisposeAsync();", "_browserRetired = true;");

        SourceContract.AssertOrder(SourceContract.ReadAppSource("MainWindow.xaml.cs"),
            "_nativeGraphics = new Direct3D12Graphics();", "ExploreTabContent.EnableWorldScenes(_nativeGraphics);");
        var update = SourceContract.Extract(SourceContract.ReadAppSource("ExploreTab.xaml.cs"),
            "private void UpdateNativePresentation()", "\n    }\n");
        SourceContract.AssertContainsIgnoringWhitespace(
            "AssetsBrowser.SetWorldPresentationActive(WorkspaceShell.EffectivePresentation is " +
            "{ PaneId: ExploreViewPolicy.AssetsPane, Variant: \"maps\" });", update);

        var pane = SourceContract.ReadAppSource("ClassicWorldMapPane.cs");
        SourceContract.AssertOrderIgnoringWhitespace(pane, "source.OffersScenes && _graphics is { } graphics",
            "_ => host.Scene ?? WithFog(new NativeWorldScenePresenter(graphics, " +
            "PresenterOptions(source, _paletteLights, _framed)))",
            "if (source.HiddenLayerSets.Count > 0 && host.Scene is NativeWorldScenePresenter presenter)",
            "_ = HideLayerSetsAsync(presenter, TravelsSceneFog.HiddenSets(source.HiddenLayerSets, _fogged));",
            "_ = OpenSourceAsync(host, source);");
        SourceContract.AssertContainsIgnoringWhitespace(
            "HiddenLayerSets = source.HiddenLayerSets,", pane);
        SourceContract.AssertContainsIgnoringWhitespace("await presenter.SetLayerSetVisibleAsync(setId, false);", pane);
        Assert.Equal(1, SourceContract.CountOccurrences(pane, "new NativeWorldScenePresenter("));
        Assert.Equal(1, SourceContract.CountOccurrences(pane, "new WorldViewerHost()"));
        // A selected file maps with its leaf's layer source (Oblivion PSP's GR.ARC members sit at the tree root).
        SourceContract.AssertContainsIgnoringWhitespace("source.EntryForAsset(node.VirtualPath, node.Source)", pane);
    }

    /// <summary>Arena chooses the shared split layout before loading, and another game's source resets that preference.</summary>
    [Fact]
    public void ArenaSplitDefault_IsAssignedForEachSourceBeforeOpening()
    {
        var pane = SourceContract.ReadAppSource("ClassicWorldMapPane.cs");
        var open = SourceContract.Extract(pane, "private void Open(ClassicWorldSource source)", "\n    }\n");
        SourceContract.AssertOrder(open, "host.SetScenePresenterFactory(",
            "host.PreferSplitView = source.Profile.Game == BethesdaGame.Arena;", "_ = OpenSourceAsync(host, source);");
        Assert.Equal(1, SourceContract.CountOccurrences(pane, "host.PreferSplitView ="));
    }

    /// <summary>Opening the same map from Assets activates its pane without requesting a solo layout.</summary>
    [Fact]
    public void ExplicitEntryNavigation_PreservesPreferredSplitForTheCurrentEntry()
    {
        var pane = SourceContract.ReadAppSource("ClassicWorldMapPane.cs");
        var pending = SourceContract.Extract(pane, "private void ApplyPendingEntry()", "\n    }\n");
        SourceContract.AssertContainsIgnoringWhitespace(
            "if (pending.Mode is null && string.Equals(host.CurrentEntry?.Id, pending.EntryId, StringComparison.Ordinal)) " +
            "{ return; }", pending);
        Assert.Contains("_ = SelectAsync(host, pending.EntryId, pending.Mode);", pending, StringComparison.Ordinal);
        Assert.DoesNotContain("TrySetMode", pending, StringComparison.Ordinal);
        var select = SourceContract.Extract(pane, "private async Task SelectAsync(", "\n    }\n");
        Assert.Contains("await host.SelectEntryAsync(entryId, mode, CancellationToken.None)", select, StringComparison.Ordinal);
        // Failed 3D loading still deliberately shows the available map alone.
        Assert.Contains("host.TrySetMode(WorldViewerMode.Map2D)", select, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Daggerfall, Shadowkey, Stormhold and Dawnstar open unfiltered, including after another source; changing
    ///     entries retains the user's choice.
    /// </summary>
    [Fact]
    public void DaggerfallFilteringDefault_AppliesOncePerSourceBeforeTheFirstEntry()
    {
        var pane = SourceContract.ReadAppSource("ClassicWorldMapPane.cs");
        var options = SourceContract.Extract(pane,
            "private static NativeWorldScenePresenterOptions PresenterOptions(", "\n    }\n");
        SourceContract.AssertContainsIgnoringWhitespace(
            "FilterDistantTextures = FiltersDistantTextures(source)", options);
        var filters = SourceContract.Extract(pane, "private static bool FiltersDistantTextures(", "\n    }\n");
        SourceContract.AssertContainsIgnoringWhitespace(
            "return source.Profile.Game is not (BethesdaGame.Daggerfall or BethesdaGame.Shadowkey or " +
            "BethesdaGame.Stormhold or BethesdaGame.Dawnstar);", filters);
        var open = SourceContract.Extract(pane, "private async Task OpenSourceAsync(", "\n    }\n");
        SourceContract.AssertOrderIgnoringWhitespace(open,
            "if (host.Scene is NativeWorldScenePresenter presenter)",
            "await presenter.SetFilterDistantTexturesAsync(FiltersDistantTextures(source));",
            "if (_disposed || _closingSource || !ReferenceEquals(source, _source))",
            "return;", "await host.SetSourceAsync(source, CancellationToken.None);");
        Assert.Equal(1, SourceContract.CountOccurrences(pane, "SetFilterDistantTexturesAsync("));
        var select = SourceContract.Extract(pane, "private async Task SelectAsync(", "\n    }\n");
        Assert.DoesNotContain("PresenterOptions", select, StringComparison.Ordinal);
        Assert.DoesNotContain("SetFilterDistantTexturesAsync", select, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Explore &gt; Maps' presenter declares a Shadowkey zone's effect materials for Shared's display-encoded blend and
    ///     clears every Shadowkey zone to its black, through the two factories it calls over each composed document; the App
    ///     glue selects in Core and constructs Shared's declaration for the composed document's default scene. A source
    ///     contract because the presenter needs a window; the selection and the clear are tested for real in
    ///     ShadowkeyDisplayBlendsTests. Controls that must fail: a factory left unset (the live view then mixes the effects
    ///     in linear light, or clears a zone with effects to 0.04 gray), and a declaration for another scene than the one
    ///     the presenter prepares.
    /// </summary>
    [Fact]
    public void ShadowkeyZones_DeclareTheirDisplayBlendsAndClear()
    {
        var pane = SourceContract.ReadAppSource("ClassicWorldMapPane.cs");
        var options = SourceContract.Extract(pane,
            "private static NativeWorldScenePresenterOptions PresenterOptions(", "\n    }\n");
        SourceContract.AssertContainsIgnoringWhitespace("DisplayBlendsFactory = ClassicWorldDisplayBlends.Create,", options);
        SourceContract.AssertContainsIgnoringWhitespace("BackgroundFactory = ShadowkeyDisplayBlends.FrameClear", options);
        var glue = SourceContract.ReadAppSource("ClassicWorldDisplayBlends.cs");
        SourceContract.AssertOrderIgnoringWhitespace(glue,
            "ShadowkeyDisplayBlends.Select(composed, composed.DefaultSceneIndex)",
            "new NativeSceneDisplayBlends(composed, composed.DefaultSceneIndex, selection.Materials)");
    }

    private static string? Name(XElement element)
    {
        return (string?)element.Attribute(Xaml + "Name");
    }
}
