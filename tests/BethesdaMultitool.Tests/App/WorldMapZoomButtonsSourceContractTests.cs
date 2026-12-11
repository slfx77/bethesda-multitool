using System.Xml.Linq;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The 2D map's toolbar Zoom in and Zoom out buttons (WorldMapControl.xaml) and their wiring, which cannot run
///     headless (App/** is compiled by no test). The map zoomed by the mouse wheel only, so a keyboard, screen-reader
///     or UI Automation user could not zoom: look 97 (fo3x-maps, build 54) found no way to zoom the Fallout 3 Xbox 360
///     Wasteland. The step itself is tested for real in <c>WorldMapZoomStepTests</c>; these pins keep the
///     AutomationIds the looks find and the one step path the wheel and the buttons share. The ids are WorldMap.*,
///     never Shared's Map.ZoomIn, which looks read as the sign of the classic games' 2D view.
/// </summary>
public sealed class WorldMapZoomButtonsSourceContractTests
{
    private static readonly XNamespace XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";
    private static readonly XNamespace LocalizationNs = "using:BethesdaMultitool.Localization";

    /// <summary>x:Name, AutomationId, accessible name and tooltip, Click handler.</summary>
    public static TheoryData<string, string, string, string> Buttons => new()
    {
        { "ZoomOutButton", "WorldMap.ZoomOut", "Zoom out", "ZoomOut_Click" },
        { "ZoomInButton", "WorldMap.ZoomIn", "Zoom in", "ZoomIn_Click" }
    };

    /// <summary>
    ///     Each button sits in the toolbar panel beside Zoom to fit, named for screen readers, with the same text as
    ///     its tooltip. Near miss: an x:Name alone (its AutomationId would follow a rename of the field).
    /// </summary>
    [Theory]
    [MemberData(nameof(Buttons))]
    public void TheButtonIsNamedForUiAutomationBesideZoomToFit(string name, string automationId, string label,
        string click)
    {
        var document = XDocument.Parse(SourceContract.ReadAppSource("WorldMapControl.xaml"));
        var button = document.Descendants().Single(element => element.Name.LocalName == "Button" &&
            (string?)element.Attribute(XamlNs + "Name") == name);
        var fit = document.Descendants().Single(element => element.Name.LocalName == "Button" &&
            (string?)element.Attribute("Click") == "ZoomFit_Click");

        Assert.Equal(automationId, (string?)button.Attribute("AutomationProperties.AutomationId"));
        var uid = (string?)button.Attribute(LocalizationNs + "RuntimeLocalization.Uid");
        Assert.Equal("WorldMapControl_" + name, uid);
        Assert.Equal(label, EnglishResources.All[uid + ".AutomationProperties.Name"]);
        Assert.Equal(label, EnglishResources.All[uid + ".ToolTipService.ToolTip"]);
        Assert.Equal(click, (string?)button.Attribute("Click"));
        Assert.Same(fit.Parent, button.Parent);
    }

    /// <summary>
    ///     The wheel and both buttons take ONE step (<c>StepZoomAbout</c>, through WorldMapViewportMath): the wheel
    ///     about the pointer, the buttons about the canvas center. A step at its limit returns before anything
    ///     changes; otherwise the step, the pan, the zoom-settle arming moved from the wheel handler, and the redraw,
    ///     in that order. Near miss: a button with its own factor or clamp, free to drift from the wheel (the
    ///     wheel's literal 1.15f and 0.001f/50f clamp are what this replaced), or a step that drops the settle.
    /// </summary>
    [Fact]
    public void TheWheelAndBothButtonsTakeTheOneZoomStep()
    {
        var input = SourceContract.ReadAppSource("WorldMapControl.Input.cs");
        var wheel = SourceContract.Extract(input,
            "private void MapCanvas_PointerWheelChanged(", "private void ZoomIn_Click(");

        SourceContract.AssertContainsIgnoringWhitespace("StepZoomAbout(screenPos, delta > 0);", wheel);
        SourceContract.AssertContainsIgnoringWhitespace(
            "private void ZoomIn_Click(object sender, RoutedEventArgs e) => " +
            "StepZoomAbout(GetNavigationCanvasSize() * 0.5f, true);", input);
        SourceContract.AssertContainsIgnoringWhitespace(
            "private void ZoomOut_Click(object sender, RoutedEventArgs e) => " +
            "StepZoomAbout(GetNavigationCanvasSize() * 0.5f, false);", input);
        var step = SourceContract.Extract(input,
            "private void StepZoomAbout(Vector2 anchorScreen, bool zoomIn)", "private void UpdateZoomButtons()");
        SourceContract.AssertOrderIgnoringWhitespace(step,
            "if (zoomIn ? !WorldMapViewportMath.CanZoomIn(_zoom) : !WorldMapViewportMath.CanZoomOut(_zoom)) return;",
            "WorldMapViewportMath.StepZoom(_zoom, zoomIn)",
            "WorldMapViewportMath.PanForZoomAbout(anchorScreen, _panOffset, _zoom, newZoom)",
            "_zoomSettleTicks = ZoomSettleTicks;",
            "EnsureViewportTimerRunning();",
            "MapCanvas.Invalidate();");
        Assert.DoesNotContain("1.15f", input, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The buttons follow the map: every draw refreshes the zoom text and their enabled state together, the cell
    ///     list (which replaces the canvas) and Reset (no world) disable them, and a zoom limit never does. Near miss:
    ///     a button that disables itself at its limit drops the keyboard focus a keyboard or screen-reader user put on
    ///     it; the press at a limit is a no-op instead (<c>StepZoomAbout</c>).
    /// </summary>
    [Fact]
    public void TheButtonsFollowTheMapAndStayEnabledAtAZoomLimit()
    {
        SourceContract.AssertOrder(SourceContract.ReadAppSource("WorldMapControl.Drawing.cs"),
            "ZoomLevelText.Text = $\"{_zoom:P0}\";",
            "UpdateZoomButtons();");
        var browser = SourceContract.ReadAppSource("WorldMapControl.CellBrowser.cs");
        var enter = SourceContract.Extract(browser, "private void ShowCellBrowser(", "private void WorldspacesButton_Click");
        SourceContract.AssertOrder(enter, "CellBrowserPanel.Visibility = Visibility.Visible;", "UpdateZoomButtons();");
        var reset = SourceContract.Extract(SourceContract.ReadAppSource("WorldMapControl.xaml.cs"),
            "public void Reset()", "public void Dispose()");
        SourceContract.AssertOrder(reset, "_data = null;", "UpdateZoomButtons();");
        var input = SourceContract.ReadAppSource("WorldMapControl.Input.cs");
        var at = input.IndexOf("private void UpdateZoomButtons()", StringComparison.Ordinal);
        Assert.True(at >= 0, "Missing UpdateZoomButtons in WorldMapControl.Input.cs.");
        var update = input[at..];
        SourceContract.AssertOrder(update,
            "var onCanvas = _data is not null && !PickerVisible;",
            "ZoomInButton.IsEnabled = onCanvas;",
            "ZoomOutButton.IsEnabled = onCanvas;");
        Assert.DoesNotContain("CanZoom", update, StringComparison.Ordinal);
    }
}
