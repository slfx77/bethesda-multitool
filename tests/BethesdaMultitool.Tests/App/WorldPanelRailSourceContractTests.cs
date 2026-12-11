using BethesdaMultitool.Core.Localization;
using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The Explore &gt; Maps right pane's icon rail (owner design of December 2, 2026, target 1). A source contract
///     because App/** is compiled by no test; the rail's rule (the open section's icon again collapses, another icon
///     switches, a collapsed pane selects none) is tested for real in WorldPanelRailStateTests, and each pin here names
///     the narrowest extract that applies it. Near miss: HEAD's SelectorBar strip (WorldPanelSelector) and the collapsed
///     strip with its expand button (WorldRightCollapsedStrip, ExpandWorldPanelButton) that the rail replaces.
/// </summary>
public sealed class WorldPanelRailSourceContractTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly XNamespace Live = "using:BethesdaMultitool.Localization";

    /// <summary>
    ///     Three toggles top to bottom, Settings (palette), Inspection (pointer), Export (export arrow), each named,
    ///     tooltipped and described through its Uid, reachable by the controller, and drawn with none of the settings
    ///     expanders' header glyphs (one icon, one meaning).
    /// </summary>
    [Fact]
    public void The_rail_holds_four_named_icon_toggles_top_to_bottom()
    {
        var rail = XDocument.Parse(SourceContract.ReadAppSource("WorldPanelRail.xaml"));
        var toggles = rail.Descendants(Presentation + "ToggleButton").ToList();
        Assert.Equal(new[] { "SettingsToggle", "PerformanceToggle", "InspectionToggle", "ExportToggle" },
            toggles.Select(toggle => (string?)toggle.Attribute(Xaml + "Name")));
        Assert.All(toggles, toggle => Assert.Equal("internal", (string?)toggle.Attribute(Xaml + "FieldModifier")));
        Assert.Equal(new[] { "Maps.SettingsToggle", "Maps.PerformanceToggle", "Maps.InspectionToggle", "Maps.ExportToggle" },
            toggles.Select(toggle => (string?)toggle.Attribute("AutomationProperties.AutomationId")));
        var glyphs = toggles.Select(toggle => (string?)toggle.Element(Presentation + "FontIcon")?.Attribute("Glyph"))
            .ToList();
        Assert.Equal(new[] { "", "\uE945", "", "" }, glyphs);
        foreach (var expanderGlyph in new[] { "", "", "", "", "" })
        {
            Assert.DoesNotContain(expanderGlyph, glyphs);
        }

        var uids = toggles.Select(toggle => (string?)toggle.Attribute(Live + "RuntimeLocalization.Uid")).ToList();
        Assert.Equal(new[] { "WorldPanel_SettingsToggle", "WorldPanel_PerformanceToggle", "WorldPanel_InspectionToggle", "WorldPanel_ExportToggle" },
            uids);
        var resources = ReadResources();
        foreach (var (uid, name) in uids.Zip(new[] { "Settings", "Performance", "Inspection", "Export" }))
        {
            Assert.Equal(name, resources[$"{uid}.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"]);
            Assert.Equal(name, resources[$"{uid}.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"]);
            Assert.EndsWith("Selecting it again collapses the panel.", resources[$"{uid}.AutomationProperties.HelpText"],
                StringComparison.Ordinal);
        }

        Assert.Equal("World panel sections",
            resources["WorldPanel_Rail.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"]);
    }

    /// <summary>
    ///     The rail replaces both strips: it sits in its own column on the outer edge, before the pane in tab order,
    ///     and the pane's header names the open section as its heading. No SelectorBar is left in the Maps pane and no
    ///     code still selects through one.
    /// </summary>
    [Fact]
    public void The_rail_replaces_the_section_strip_and_the_collapsed_strip()
    {
        var tab = SourceContract.ReadAppSource("SingleFileTab.xaml");
        var maps = SourceContract.Extract(tab, "<Grid x:Name=\"WorldMapContent\"",
            "<!--  Tab 5: NPC / Creature Browser  -->");
        Assert.DoesNotContain("SelectorBar", maps, StringComparison.Ordinal);
        foreach (var gone in new[] { "WorldPanelSelector", "WorldRightCollapsedStrip", "ExpandWorldPanelButton" })
        {
            Assert.DoesNotContain(gone, tab, StringComparison.Ordinal);
            Assert.DoesNotContain(gone, SourceContract.ReadAppSource("SingleFileTab.xaml.cs"), StringComparison.Ordinal);
            Assert.DoesNotContain(gone, SourceContract.ReadAppSource("SingleFileTab.WorldMap.cs"),
                StringComparison.Ordinal);
        }

        SourceContract.AssertOrder(maps,
            "<ColumnDefinition x:Name=\"WorldRightPanelColumn\"",
            "<ColumnDefinition Width=\"Auto\" />",
            "<local:WorldPanelRail x:Name=\"WorldPanelRail\" Grid.Column=\"3\" />",
            "<Border x:Name=\"WorldRightPanelContent\" Grid.Column=\"2\"");
        SourceContract.AssertOrder(maps,
            "<TextBlock x:Name=\"WorldPanelTitle\"",
            "AutomationProperties.HeadingLevel=\"Level1\"",
            "<Button x:Name=\"CollapseWorldPanelButton\"");

        var controller = SourceContract.ReadAppSource("WorldPanelRailController.cs");
        var resources = ReadResources();
        foreach (var (key, title) in new[]
                 {
                     ("WorldPanel_TitleSettings", "Settings"), ("WorldPanel_TitleInspection", "Inspection"),
                     ("WorldPanel_TitleExport", "Export")
                 })
        {
            Assert.Contains($"\"{key}\"", controller, StringComparison.Ordinal);
            Assert.Equal(title, resources[key]);
        }

        SourceContract.AssertContainsIgnoringWhitespace("RuntimeLocalization.SetText(_title, TitleKey(section));",
            controller);
    }

    /// <summary>
    ///     A rail icon's flip goes through the tested rule (the open section's icon again collapses); the pane header's
    ///     collapse arrow collapses too. Collapsing closes the content column and hides the splitter and the pane,
    ///     leaving the rail, and hands focus from the vanishing pane to the rail; reopening restores the dragged width.
    ///     Only the toggle of the section on screen is checked.
    /// </summary>
    [Fact]
    public void The_selected_icon_again_and_the_collapse_arrow_collapse_to_the_rail()
    {
        var controller = SourceContract.ReadAppSource("WorldPanelRailController.cs");
        // The flip itself, not Click, so pointer, keyboard and the UI Automation Toggle pattern all reach the rule;
        // a value that already matches the state is the controller's own sync.
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(controller, "private void OnToggleChanged(", "private void OnCollapseClick("),
            "if (flipped.IsChecked == (_state.Selected == section))",
            "return;",
            "var wasCollapsed = _state.IsCollapsed;",
            "_state.Activate(section);",
            "Present(wasCollapsed);");
        SourceContract.AssertOrderIgnoringWhitespace(controller,
            "toggle.Checked += OnToggleChanged;",
            "toggle.Unchecked += OnToggleChanged;",
            "collapseButton.Click += OnCollapseClick;");
        Assert.DoesNotContain("toggle.Click +=", controller, StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace("if (!_disposed && _state.Collapse())",
            SourceContract.Extract(controller, "private void OnCollapseClick(", "private void Present("));
        SourceContract.AssertOrder(
            SourceContract.Extract(controller, "private void ApplyCollapsed(", "private void ShowSection("),
            "var focusInPane = IsWithin(FocusedElement(), _content);",
            "_expandedWidth = _column.Width;",
            "_column.Width = new GridLength(0);",
            "_splitter.Visibility = Visibility.Collapsed;",
            "_content.Visibility = Visibility.Collapsed;",
            "ToggleFor(_state.Section).Focus(FocusState.Programmatic);",
            "_column.Width = _expandedWidth;",
            "_splitter.Visibility = _expandedSplitterVisibility;",
            "_content.Visibility = Visibility.Visible;");
        SourceContract.AssertContainsIgnoringWhitespace("toggle.IsChecked = _state.Selected == toggleSection;",
            SourceContract.Extract(controller, "private void ShowSection(", "private static string TitleKey("));

        // The tab keeps the collapse arrow (tools/scripts/test-world-startup.ps1 invokes it by this name), builds the
        // controller over it and the rail, and retires the controller with the document.
        var arrow = SourceContract.Extract(SourceContract.ReadAppSource("SingleFileTab.xaml"),
            "<Button x:Name=\"CollapseWorldPanelButton\"", "</Button>");
        Assert.Equal("Collapse world settings panel", EnglishResources.All["SingleFileTab_CollapseWorldPanelButton.AutomationProperties.Name"]);
        Assert.Contains("live:RuntimeLocalization.Uid=\"SingleFileTab_CollapseWorldPanelButton\"", arrow, StringComparison.Ordinal);
        Assert.Equal("Collapse the world settings panel",
            EnglishResources.All["SingleFileTab_CollapseWorldPanelButton.ToolTipService.ToolTip"]);
        var code = SourceContract.ReadAppSource("SingleFileTab.xaml.cs");
        SourceContract.AssertOrderIgnoringWhitespace(code,
            "_worldPanelRail = new WorldPanelRailController(WorldPanelRail, WorldRightPanelColumn, WorldRightSplitter,",
            "WorldRightPanelContent, CollapseWorldPanelButton, WorldPanelTitle,",
            "WorldSettingsHost, WorldInspectionHost, WorldExportHost, WorldPerformanceHost,",
            "WorldMapBody, WorldMapViewportColumn, DocumentLayout);",
            "_worldPanelRail.Changed += WorldPanelRail_Changed;");
        SourceContract.AssertContainsIgnoringWhitespace("RetireSynchronous(() => _worldPanelRail?.Dispose())", code);
    }

    /// <summary>
    ///     An inspected click shows Inspection and a reset shows Settings without opening or closing the pane: a
    ///     collapsed pane stays collapsed, as it did under the SelectorBar. While an export's Live preview runs, the
    ///     click leaves the pane on Export (WorldPanelRailState.RevealInspection) and the export list re-reads the new
    ///     selection.
    /// </summary>
    [Fact]
    public void Inspecting_and_resetting_move_the_section_without_opening_the_pane()
    {
        var map = SourceContract.ReadAppSource("SingleFileTab.WorldMap.cs");
        const string revealInspection = "_worldPanelRail?.RevealInspection(_worldExportPane?.PreviewActive == true);";
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(map, "private void WorldMap_InspectCell(", "ViewBaseInBrowserButton.Visibility"),
            revealInspection, "_selectedWorldCell = cell;", "_selectedWorldObject = null;",
            "_worldExportPane?.SelectionChanged();");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(map, "private void WorldMap_InspectObject(", "ViewBaseInBrowserButton.Visibility"),
            revealInspection, "_selectedWorldObject = obj;", "_selectedWorldCell =",
            "_worldExportPane?.SelectionChanged();");
        Assert.Contains("_worldPanelRail?.Reveal(WorldPanelSection.Performance);",
            SourceContract.Extract(map, "private void ResetWorldMap(", "WorldMapControl?.Reset();"),
            StringComparison.Ordinal);

        var reveal = SourceContract.Extract(SourceContract.ReadAppSource("WorldPanelRailController.cs"),
            "public void Reveal(", "public void Dispose(");
        SourceContract.AssertOrderIgnoringWhitespace(reveal,
            "if (!_disposed && _state.Reveal(section))",
            "Present(_state.IsCollapsed);",
            "if (!_disposed && _state.RevealInspection(exportPreviewRunning))",
            "Present(_state.IsCollapsed);");
    }

    /// <summary>Reads the invariant resources as name to value.</summary>
    /// <returns>Every data entry of Resources.resw.</returns>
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
