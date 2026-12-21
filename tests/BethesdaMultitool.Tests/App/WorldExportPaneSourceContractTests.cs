using System.Xml.Linq;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The Explore &gt; Maps pane's Export section (owner design of December 2, 2026, targets 2 to 4). A source contract
///     because App/** is compiled by no test; the section's rule (which types are listed, the panel open until back, the
///     preview only while Export is on screen with a panel open) is tested for real in WorldExportPaneStateTests, the
///     2D plan in WorldMapExportPlannerTests, the 3D framing in ExportFramingGeometryTests and the GLB export in
///     CellTerrainGlbExportTests. Near miss: HEAD's Export tab, the active viewer's whole panel with its own Export
///     button and the 3D panel's separate "Show framing in view" switch.
/// </summary>
public sealed class WorldExportPaneSourceContractTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly XNamespace Live = "using:BethesdaMultitool.Localization";

    private static readonly (WorldExportKind Kind, string Button, string Uid, string Panel)[] Types =
    [
        (WorldExportKind.MapImagePng, "MapImagePngButton", "WorldExport_MapImagePng", "WorldMapExportPanel.xaml"),
        (WorldExportKind.RenderPng, "RenderPngButton", "WorldExport_RenderPng", "WorldView3DExportPanel.xaml"),
        (WorldExportKind.CellTerrainGlb, "CellTerrainGlbButton", "WorldExport_CellTerrainGlb",
            "CellTerrainGlbExportPanel.xaml")
    ];

    /// <summary>
    ///     Level 1 is one plain "Export as …" button per export type, in the catalog's order, and the controller shows a
    ///     button exactly while the active view supports its type.
    /// </summary>
    [Fact]
    public void Level_one_is_one_export_as_button_per_supported_type()
    {
        Assert.Equal(Enum.GetValues<WorldExportKind>(), Types.Select(type => type.Kind));
        var navigator = Navigator();
        var list = Named(navigator, "TypeListHost");
        var buttons = list.Descendants(Presentation + "Button").ToList();
        Assert.Equal(Types.Select(type => type.Button), buttons.Select(button => (string?)button.Attribute(Xaml + "Name")));
        Assert.Empty(list.Descendants().Where(element => element.Name.LocalName is "ListView" or "ItemsRepeater"));
        var resources = ReadResources();
        foreach (var (kind, buttonName, uid, _) in Types)
        {
            var button = buttons.Single(element => (string?)element.Attribute(Xaml + "Name") == buttonName);
            Assert.Equal(uid, (string?)button.Attribute(Live + "RuntimeLocalization.Uid"));
            Assert.StartsWith("Export as ", resources[$"{uid}.Content"], StringComparison.Ordinal);
            Assert.False(string.IsNullOrWhiteSpace(
                resources[$"{uid}.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"]));
            Assert.Equal(resources[$"{uid}.Content"], resources[$"WorldExport_Title{kind}"]);
        }

        var pane = Pane();
        foreach (var (kind, buttonName, _, _) in Types)
        {
            Assert.Contains($"(WorldExportKind.{kind}, navigator.{buttonName})", pane, StringComparison.Ordinal);
            Assert.Contains($"\"WorldExport_Title{kind}\"", pane, StringComparison.Ordinal);
        }

        SourceContract.AssertContainsIgnoringWhitespace(
            "button.Visibility = _state.Supported.Contains(kind) ? Visibility.Visible : Visibility.Collapsed;",
            SourceContract.Extract(pane, "private void Present(", "private void SyncPreviewBox("));
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void Refresh(", "private void Present("),
            "CellTerrainGlbExport.TryGetTerrain(_selectedCell(), out _);",
            "_state.SetSupported(WorldExportCatalog.Supported(_show3D, cellTerrain));");
    }

    /// <summary>
    ///     Choosing a type slides its page in from the left over the list (a content transition replayed by re-seating
    ///     the page), headed by a back arrow before its "Export as …" heading; the back arrow returns to the list.
    /// </summary>
    [Fact]
    public void Level_two_slides_in_from_the_left_with_a_back_arrow()
    {
        var navigator = Navigator();
        var transition = Assert.Single(Named(navigator, "TypePageHost").Descendants(Presentation + "ContentThemeTransition"));
        Assert.True(double.Parse((string)transition.Attribute("HorizontalOffset")!,
            System.Globalization.CultureInfo.InvariantCulture) < 0, "The page enters from the left.");

        var page = Named(navigator, "TypePage");
        var back = Named(page, "BackButton");
        Assert.Equal("WorldExport_Back", (string?)back.Attribute(Live + "RuntimeLocalization.Uid"));
        Assert.Equal("", (string?)back.Element(Presentation + "FontIcon")?.Attribute("Glyph"));
        var title = Named(page, "TypeTitle");
        Assert.Equal("Level2", (string?)title.Attribute("AutomationProperties.HeadingLevel"));
        Assert.True(back.IsBefore(title) && title.IsBefore(Named(page, "TypePanelPresenter")));
        var resources = ReadResources();
        Assert.Equal("Back to export types",
            resources["WorldExport_Back.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"]);
        Assert.False(string.IsNullOrWhiteSpace(
            resources["WorldExport_Back.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"]));

        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(SourceContract.ReadAppSource("WorldExportNavigator.xaml.cs"),
                "internal void ShowPage(", "\n    }\n"),
            "TypePageHost.Visibility = Visibility.Visible;",
            "if (slide)",
            "TypePageHost.Content = null;",
            "TypePageHost.Content = TypePage;");
        var pane = Pane();
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void OnTypeClick(", "private void OnBackClick("),
            "_state.Choose(kind);", "Present(slide: true);", "FocusAfterLayout(_navigator.BackButton);");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void OnBackClick(", "private void OnPreviewChanged("),
            "_state.Back();", "Present(slide: false);");
        SourceContract.AssertContainsIgnoringWhitespace("navigator.BackButton.Click += OnBackClick;", pane);
    }

    /// <summary>
    ///     Every type panel ends with the Live preview check box (seated in its slot while it is open) and then its
    ///     Export button; the 3D panel's "Show framing in view" switch is gone into it. The box belongs to the host's
    ///     navigator. The viewer-owned panels also have an explicit localization owner in each standalone profiler.
    /// </summary>
    [Fact]
    public void Every_type_panel_ends_with_live_preview_then_export()
    {
        foreach (var (_, _, _, panelFile) in Types)
        {
            var panel = XDocument.Parse(SourceContract.ReadAppSource(panelFile));
            var slot = Named(panel.Root!, "LivePreviewSlot");
            Assert.Equal("ContentPresenter", slot.Name.LocalName);
            var footer = slot.Parent!;
            Assert.Equal("1", (string?)footer.Attribute("Grid.Row"));
            var run = footer.Elements().Last();
            Assert.Equal("ExportRunButton", (string?)run.Attribute(Xaml + "Name"));
            Assert.True(slot.IsBefore(run), $"{panelFile}: Live preview sits above Export.");
            Assert.DoesNotContain("ShowFramingToggle", panel.ToString(), StringComparison.Ordinal);
        }

        foreach (var app in new[] { "BethesdaMap2DProfiler", "BethesdaRendererProfiler" })
        {
            var source = SourceContract.ReadSource("src", app, "MainWindow.cs");
            SourceContract.AssertOrder(source, "RuntimeLocalization.CreateProfilerOwner()",
                "RuntimeLocalization.CreateProfilerControl(_localization,");
        }

        // A viewer also reads strings in code (the Weather list's default entry); in a profiler no MainWindow exists,
        // and reading its language ended every run that loaded weathers (December 21).
        Assert.Contains("MainWindow.Instance?.DisplayLanguage ??\n        RuntimeLocalization.ProfilerLanguage ??",
            SourceContract.ReadAppSource("Strings.cs"), StringComparison.Ordinal);

        var box = Named(Navigator(), "LivePreviewCheckBox");
        Assert.Equal("WorldExport_LivePreview", (string?)box.Attribute(Live + "RuntimeLocalization.Uid"));
        Assert.Equal("Live preview", ReadResources()["WorldExport_LivePreview.Content"]);

        var pane = Pane();
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void Present(", "private void SyncPreviewBox("),
            "_navigator.SeatLivePreview(SlotFor(open));",
            "_navigator.ShowPage(TitleKey(open), PanelFor(open), slide);");
        var slots = SourceContract.Extract(pane, "private ContentPresenter SlotFor(", "private static string TitleKey(");
        Assert.Contains("_map.ExportPanel.LivePreviewSlot", slots, StringComparison.Ordinal);
        Assert.Contains("_view3D.ExportPanel.LivePreviewSlot", slots, StringComparison.Ordinal);
        Assert.Contains("_cellTerrain.Panel.LivePreviewSlot", slots, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Leaving the Export section or collapsing the pane turns the preview off: the rail's change reaches the pane,
    ///     whose rule unchecks the box, and every viewer is told the preview's new state, which puts its own view back.
    /// </summary>
    [Fact]
    public void Leaving_export_or_collapsing_turns_the_preview_off()
    {
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(SourceContract.ReadAppSource("SingleFileTab.WorldMap.cs"),
                "private void WorldPanelRail_Changed(", "\n    }"),
            "var export = _worldPanelRail?.IsShowing(WorldPanelSection.Export) == true;",
            "_worldExportPane?.SetSectionShowing(export);");

        var pane = Pane();
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "public void SetSectionShowing(", "public void Dispose("),
            "_state.SetSectionShowing(showing);", "Refresh();");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void Present(", "private void SyncPreviewBox("),
            "SyncPreviewBox();", "ApplyPreview();");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private void ApplyPreview(", "private void RefreshActiveExportBounds("),
            "var open = _state.PreviewActive ? _state.Open : null;",
            "_map.SetExportPreview(open == WorldExportKind.MapImagePng && !_show3D);",
            "_view3D.SetExportPreview(open == WorldExportKind.RenderPng && _show3D);",
            "_map.SetExportCellPreview(",
            "_view3D.SetExportCellPreview(");
        SourceContract.AssertContainsIgnoringWhitespace("box.IsChecked = _state.PreviewChecked;",
            SourceContract.Extract(pane, "private void SyncPreviewBox(", "private void ApplyPreview("));

        // Off puts each viewer's own view back: the 2D map's layer and toggles, the 3D view's includes and camera.
        var map = SourceContract.Extract(SourceContract.ReadAppSource("WorldMapControl.ExportPanel.cs"),
            "internal void SetExportPreview(", "internal void SetExportCellPreview(");
        SourceContract.AssertOrderIgnoringWhitespace(map,
            "_exportPreviewRestore = WorldMapExportPreview.ReadLive(SettingsPanel, _currentLayer);",
            "var restore = _exportPreviewRestore!.Value;", "_exportPreviewRestore = null;", "ApplyLiveLayers(restore);");
        var view = SourceContract.Extract(SourceContract.ReadAppSource("WorldView3DControl.ExportPanel.cs"),
            "internal void SetExportPreview(", "internal void SetExportCellPreview(");
        SourceContract.AssertOrderIgnoringWhitespace(view,
            "_exportPreviewRestore = (WorldView3DExportPreview.ReadLive(SettingsPanel), CaptureProjectionView());",
            "_exportPreviewRestore = null;",
            "WorldView3DExportPreview.ApplyLive(SettingsPanel, includes);",
            "RestoreProjectionView(projection);");
        Assert.DoesNotContain("SetExportFramingActive", SourceContract.ReadAppSource("SingleFileTab.WorldMap.cs"),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     The 2D preview frames the plan the run writes; the GLB type writes through the save picker's replace
    ///     confirmation and the export the command line uses.
    /// </summary>
    [Fact]
    public void The_previews_and_the_glb_use_the_runs_own_routes()
    {
        var drawing = SourceContract.ReadAppSource("WorldMapControl.Drawing.cs");
        SourceContract.AssertOrder(drawing, "WorldMapDanglingRefOverlayRenderer.DrawOverlay(", "DrawExportPreview(ds);",
            "// HUD (screen-space)");
        SourceContract.AssertContainsIgnoringWhitespace(
            "WorldMapExportPreviewRenderer.DrawPlan(ds, plan, _zoom, _panOffset);",
            SourceContract.Extract(drawing, "private void DrawExportPreview(", "\n    }\n"));

        var driver = SourceContract.ReadAppSource("CellTerrainGlbExportDriver.cs");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(driver, "private async void OnExportClick(", "private void UpdateExportEnabled("),
            "CellTerrainGlbExport.TryGetTerrain(cell, out var terrain)",
            "new FileSavePicker",
            "await picker.PickSaveFileAsync();",
            "CellTerrainGlbExport.WriteAsync(terrain, path, token)");
        SourceContract.AssertContainsIgnoringWhitespace(
            "await CellTerrainGlbExport.WriteAsync(",
            SourceContract.ReadSource("src", "BethesdaMultitool", "CLI", "Commands", "Analysis", "WorldCommand.cs"));
    }

    private static string Pane() => SourceContract.ReadAppSource("WorldExportPaneController.cs");

    private static XElement Navigator() =>
        XDocument.Parse(SourceContract.ReadAppSource("WorldExportNavigator.xaml")).Root!;

    private static XElement Named(XElement root, string name) =>
        root.DescendantsAndSelf().Single(element => (string?)element.Attribute(Xaml + "Name") == name);

    /// <summary>Reads the invariant resources as name to value.</summary>
    private static Dictionary<string, string> ReadResources()
    {
        var resw = XDocument.Parse(
            SourceContract.ReadSource("src", "BethesdaMultitool", "Strings", "en-US", "Resources.resw"));
        return resw.Root!.Elements("data").ToDictionary(
            data => (string)data.Attribute("name")!,
            data => (string?)data.Element("value") ?? "",
            StringComparer.Ordinal);
    }
}
