using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>
///     The map data layer, the seven include toggles and the light (the switch, the hour and the Weather choice, null the
///     climate default), as the export panel or the live map sets them.
/// </summary>
internal readonly record struct WorldMapExportLayers(
    WorldMapLayer Layer,
    bool Markers,
    bool NavMesh,
    bool Water,
    bool Grid,
    bool RenderedMeshes,
    bool MarkerLabels,
    bool ShadedRelief,
    bool Lighting,
    double Hour,
    WeatherRecord? Weather);

/// <summary>
///     The layer half of the PNG map image's Live preview (owner design of December 2, 2026, target 4): reads the export
///     panel's includes and the live map's toggles as one <see cref="WorldMapExportLayers" />, and applies the toggles to
///     the live map through its settings panel's own check boxes, so their handlers keep the fields, bitmaps, legend and
///     overlays in step exactly as when the user flips them. The layer itself is the map toolbar's, which
///     <c>WorldMapControl.ApplyLiveLayers</c> sets; <c>WorldMapControl.SetExportPreview</c> keeps the map's own values and
///     puts them back when the preview ends.
/// </summary>
internal static class WorldMapExportPreview
{
    /// <summary>The export panel's Include boxes, in panel order.</summary>
    /// <param name="panel">The 2D export panel.</param>
    /// <returns>The seven boxes.</returns>
    public static CheckBox[] IncludeBoxes(WorldMapExportPanel panel) =>
    [
        panel.MarkersCheckBox, panel.MarkerLabelsCheckBox, panel.NavMeshCheckBox, panel.WaterCheckBox,
        panel.GridCheckBox, panel.RenderedMeshesCheckBox, panel.ShadedReliefCheckBox
    ];

    /// <summary>What the export would draw now.</summary>
    /// <param name="panel">The 2D export panel.</param>
    /// <param name="layer">The panel's selected layer.</param>
    /// <returns>The panel's layer, Include boxes and Lighting rows.</returns>
    public static WorldMapExportLayers ReadExport(WorldMapExportPanel panel, WorldMapLayer layer) => new(
        layer,
        panel.MarkersCheckBox.IsChecked == true,
        panel.NavMeshCheckBox.IsChecked == true,
        panel.WaterCheckBox.IsChecked == true,
        panel.GridCheckBox.IsChecked == true,
        panel.RenderedMeshesCheckBox.IsChecked == true,
        panel.MarkerLabelsCheckBox.IsChecked == true,
        panel.ShadedReliefCheckBox.IsChecked == true,
        panel.Lighting.LightingEnabled,
        panel.Lighting.GameHour,
        panel.Lighting.CurrentWeatherSelection.Weather);

    /// <summary>What the live map shows now.</summary>
    /// <param name="settings">The 2D map's settings panel.</param>
    /// <param name="layer">The map's current layer.</param>
    /// <returns>The live map's layer, matching toggles and light.</returns>
    public static WorldMapExportLayers ReadLive(WorldMapSettingsPanel settings, WorldMapLayer layer) => new(
        layer,
        settings.MapMarkersCheckBox.IsChecked == true,
        settings.NavMeshCheckBox.IsChecked == true,
        settings.WaterCheckBox.IsChecked == true,
        settings.CellGridCheckBox.IsChecked == true,
        settings.RenderedObjectsCheckBox.IsChecked == true,
        settings.MarkerLabelsCheckBox.IsChecked == true,
        settings.ShadedReliefCheckBox.IsChecked == true,
        settings.Lighting.LightingEnabled,
        settings.Lighting.GameHour,
        settings.Lighting.CurrentWeatherSelection.Weather);

    /// <summary>Shows the toggles of <paramref name="layers" /> on the live map (not the layer: the toolbar's).</summary>
    /// <param name="settings">The 2D map's settings panel.</param>
    /// <param name="layers">What to show.</param>
    public static void ApplyLiveToggles(WorldMapSettingsPanel settings, WorldMapExportLayers layers)
    {
        settings.MapMarkersCheckBox.IsChecked = layers.Markers;
        settings.NavMeshCheckBox.IsChecked = layers.NavMesh;
        settings.WaterCheckBox.IsChecked = layers.Water;
        settings.CellGridCheckBox.IsChecked = layers.Grid;
        // The rendered-models overlay needs the 3D provider; its box is disabled (and unchecked) until it is up.
        settings.RenderedObjectsCheckBox.IsChecked = layers.RenderedMeshes && settings.RenderedObjectsCheckBox.IsEnabled;
        settings.MarkerLabelsCheckBox.IsChecked = layers.MarkerLabels;
        settings.ShadedReliefCheckBox.IsChecked = layers.ShadedRelief;
        // The light through the map's own Lighting rows: only a value that differs raises its handler.
        settings.Lighting.LightingEnabled = layers.Lighting;
        settings.Lighting.GameHour = layers.Hour;
        settings.Lighting.SelectWeather(layers.Weather);
    }
}
