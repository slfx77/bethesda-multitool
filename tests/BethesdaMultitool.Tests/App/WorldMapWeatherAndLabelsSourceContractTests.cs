using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The 2D map's Weather list, the export's own Lighting rows and the Marker labels switch (owner request of December
///     18, the Maps page BMP1), pinned as source because the App controls are outside the net10.0 test target. The
///     light itself is tested in MapGroundLightTests; the overlay's weather route in
///     TopDownOverlayWaterSourceContractTests.
/// </summary>
public sealed class WorldMapWeatherAndLabelsSourceContractTests
{
    [Fact]
    public void TheMapsLightingRowsShowTheWeatherListAndNoWind()
    {
        // Near miss: Weather hidden (the 3D view's weather lit the overlay while the ground used the climate default).
        var settings = SourceContract.ReadAppSource("WorldMapSettingsPanel.xaml");
        Assert.Contains("ShowFog=\"False\" ShowWeather=\"True\" ShowWind=\"False\"", settings, StringComparison.Ordinal);

        var wiring = SourceContract.Extract(SourceContract.ReadAppSource("WorldMapControl.ViewControls.cs"),
            "private void WireSettingsPanel()", "static void Wire(");
        Assert.Contains("p.Lighting.WeatherChanged += LightingPanel_WeatherChanged;", wiring, StringComparison.Ordinal);

        // Every new file starts on the climate default, with the list hidden where it would do nothing.
        var load = SourceContract.Extract(SourceContract.ReadAppSource("WorldMapControl.xaml.cs"),
            "internal void LoadData(WorldViewData data", "SetBakedMapSource(browseSource);");
        SourceContract.AssertOrder(load, "_gameWeather = null;",
            "data.Game == BethesdaGame.Starfield ? [] : data.AllWeathers;",
            "foreach (var lighting in new[] { LightingPanel, ExportPanel.Lighting })",
            "lighting.SetWeathers(weathers);", "lighting.ShowWeather = weathers.Count > 0;");

        var panel = SourceContract.ReadAppSource("LightingControlsPanel.xaml.cs");
        Assert.Contains("public void SelectWeather(", panel, StringComparison.Ordinal);
        Assert.Contains("public bool ShowWind", panel, StringComparison.Ordinal);

        // One localized climate-default label for the 2D map, its export and the 3D view (Starfield's preview keeps its
        // own). Near miss: an English literal at a caller.
        Assert.Contains("defaultLabel ?? Strings.Get(\"LightingControlsPanel_ClimateDefault\")", panel,
            StringComparison.Ordinal);
        Assert.Contains("LightingPanel.SetWeathers(_data.AllWeathers, preview ? WeatherPreviewSelection.Label : null);",
            SourceContract.ReadAppSource("WorldView3DControl.Atmosphere.cs"), StringComparison.Ordinal);
        Assert.Contains(
            "<data name=\"LightingControlsPanel_ClimateDefault\" xml:space=\"preserve\"><value>(Climate default)</value>",
            SourceContract.ReadSource("src", "BethesdaMultitool", "Strings", "en-US", "Resources.resw"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void TheExportHasItsOwnLightSeededFromTheMapAndPreviewedLive()
    {
        var xaml = SourceContract.ReadAppSource("WorldMapExportPanel.xaml");
        SourceContract.AssertOrder(xaml, "x:Name=\"IncludeExpander\"", "x:Name=\"LightingExpander\"",
            "<local:LightingControlsPanel x:Name=\"Lighting\" x:FieldModifier=\"internal\"",
            "ShowFog=\"False\" ShowWeather=\"True\" ShowWind=\"False\"", "x:Name=\"OutputExpander\"");

        var exportPanel = SourceContract.ReadAppSource("WorldMapControl.ExportPanel.cs");
        var seed = SourceContract.Extract(exportPanel, "ExportPanel.MarkersCheckBox.IsChecked =",
            "ExportPanel.Lighting.SelectWeather(_gameWeather);");
        Assert.Contains("ExportPanel.Lighting.LightingEnabled = _gameLightingEnabled;", seed, StringComparison.Ordinal);
        Assert.Contains("ExportPanel.Lighting.GameHour = _gameHour;", seed, StringComparison.Ordinal);
        Assert.Contains("LightingWeather: ExportPanel.Lighting.CurrentWeatherSelection.Weather);", exportPanel,
            StringComparison.Ordinal);
        foreach (var handler in new[] { "LightingToggled", "TimeChanged", "WeatherChanged" })
        {
            Assert.Contains($"p.Lighting.{handler} += (_, _) => RefreshExportPreview();", exportPanel,
                StringComparison.Ordinal);
        }

        // Live preview shows the export's light on the live map through the map's own rows, and puts the map's back.
        var preview = SourceContract.ReadAppSource("WorldMapExportPreview.cs");
        var apply = SourceContract.Extract(preview, "public static void ApplyLiveToggles(", "\n    }");
        SourceContract.AssertOrder(apply, "settings.Lighting.LightingEnabled = layers.Lighting;",
            "settings.Lighting.GameHour = layers.Hour;", "settings.Lighting.SelectWeather(layers.Weather);");
        Assert.Contains("settings.Lighting.CurrentWeatherSelection.Weather);", preview, StringComparison.Ordinal);
        Assert.Contains("panel.Lighting.CurrentWeatherSelection.Weather);", preview, StringComparison.Ordinal);
    }

    [Fact]
    public void MarkerLabelsSwitchOffInTheViewAndInTheExport()
    {
        var settings = SourceContract.ReadAppSource("WorldMapSettingsPanel.xaml");
        SourceContract.AssertOrder(settings, "x:Name=\"MapMarkersCheckBox\"", "x:Name=\"MarkerLabelsCheckBox\"");
        Assert.Contains("Wire(p.MarkerLabelsCheckBox, MarkerLabelsCheckBox_Changed);",
            SourceContract.ReadAppSource("WorldMapControl.ViewControls.cs"), StringComparison.Ordinal);
        Assert.Contains("private bool _showMarkerLabels = true;",
            SourceContract.ReadAppSource("WorldMapControl.xaml.cs"), StringComparison.Ordinal);
        Assert.Contains("showMarkerLabels: _showMarkerLabels);",
            SourceContract.ReadAppSource("WorldMapControl.Drawing.cs"), StringComparison.Ordinal);

        // Both marker kinds: the plugin games' labels and Morrowind's location names.
        var overview = SourceContract.ReadAppSource("WorldMapOverviewRenderer.cs");
        Assert.Contains("if (showLabels && zoom > 0.05f && labelsDrawn < maxLabelsPerDraw", overview,
            StringComparison.Ordinal);
        var locations = SourceContract.Extract(overview, "private static void DrawMorrowindLocations(",
            "var focus = places.Find(");
        Assert.Contains("if (!showLabels)", locations, StringComparison.Ordinal);

        // The export skips the leader lines and the labels, never the markers.
        Assert.Contains("x:Name=\"MarkerLabelsCheckBox\"", SourceContract.ReadAppSource("WorldMapExportPanel.xaml"),
            StringComparison.Ordinal);
        Assert.Contains("drawMarkerLabels: req.IncludeMarkerLabels);",
            SourceContract.ReadAppSource("WorldMapControl.Export.cs"), StringComparison.Ordinal);
        var exporter = SourceContract.ReadAppSource("WorldMapExporter.cs");
        var draw = SourceContract.Extract(exporter, "private static void DrawExportMapMarkers(",
            "private static void DrawExportMarkerIcon(");
        SourceContract.AssertOrder(draw, "DrawExportMarkerIcon(ds, marker,", "if (!drawLabels)",
            "foreach (var lp in layout.Labels)");
    }

    [Fact]
    public void TheExportsOverlayIsCalledRenderedModelsAsInTheView()
    {
        var strings = SourceContract.ReadSource("src", "BethesdaMultitool", "Strings", "en-US", "Resources.resw");
        Assert.Contains(
            "<data name=\"WorldMapExportPanel_RenderedMeshesCheckBox.Content\" xml:space=\"preserve\"><value>Rendered models</value>",
            strings, StringComparison.Ordinal);
        Assert.DoesNotContain("<value>Rendered meshes", strings, StringComparison.Ordinal);
    }
}
