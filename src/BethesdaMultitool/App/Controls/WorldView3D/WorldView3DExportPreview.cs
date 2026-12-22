using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>What a 3D export includes, as the 13 Include boxes of its panel or the live view's matching settings.</summary>
internal readonly record struct Export3DIncludes(
    bool Terrain,
    bool Meshes,
    bool Water,
    bool Trees,
    bool Grass,
    bool Actors,
    bool Activators,
    bool Markers,
    bool Disabled,
    bool NavMesh,
    bool Collision,
    bool Grid,
    bool Lighting,
    bool Fog);

/// <summary>
///     The content half of the PNG render's Live preview (owner design of December 2, 2026, target 4): reads the
///     export panel's Include boxes and the live view's settings as one <see cref="Export3DIncludes" />, and applies one
///     to the live view through its settings panel's own controls, so the view's fields, renderers and the settings
///     panel stay in step exactly as when the user flips them. <c>WorldView3DControl.SetExportPreview</c> keeps the
///     view's own values and puts them back when the preview ends.
/// </summary>
internal static class WorldView3DExportPreview
{
    /// <summary>The export panel's Include boxes, in panel order.</summary>
    /// <param name="panel">The 3D export panel.</param>
    /// <returns>The 14 boxes.</returns>
    public static CheckBox[] IncludeBoxes(WorldView3DExportPanel panel) =>
    [
        panel.TerrainCheckBox, panel.MeshesCheckBox, panel.WaterCheckBox, panel.TreesCheckBox, panel.GrassCheckBox,
        panel.ActorsCheckBox, panel.ActivatorsCheckBox, panel.MarkersCheckBox, panel.DisabledCheckBox,
        panel.NavMeshCheckBox, panel.CollisionCheckBox, panel.GridCheckBox, panel.LightingCheckBox, panel.FogCheckBox
    ];

    /// <summary>What the export would include now.</summary>
    /// <param name="panel">The 3D export panel.</param>
    /// <returns>Its Include boxes.</returns>
    public static Export3DIncludes ReadExport(WorldView3DExportPanel panel) => new(
        panel.TerrainCheckBox.IsChecked == true,
        panel.MeshesCheckBox.IsChecked == true,
        panel.WaterCheckBox.IsChecked == true,
        panel.TreesCheckBox.IsChecked == true,
        panel.GrassCheckBox.IsChecked == true,
        panel.ActorsCheckBox.IsChecked == true,
        panel.ActivatorsCheckBox.IsChecked == true,
        panel.MarkersCheckBox.IsChecked == true,
        panel.DisabledCheckBox.IsChecked == true,
        panel.NavMeshCheckBox.IsChecked == true,
        panel.CollisionCheckBox.IsChecked == true,
        panel.GridCheckBox.IsChecked == true,
        panel.LightingCheckBox.IsChecked == true,
        panel.FogCheckBox.IsChecked == true);

    /// <summary>What the live view shows now, read from the settings the export panel seeds its boxes from.</summary>
    /// <param name="settings">The 3D view's settings panel.</param>
    /// <returns>The live view's matching settings.</returns>
    public static Export3DIncludes ReadLive(WorldView3DSettingsPanel settings) => new(
        settings.TerrainToggle.IsChecked == true,
        settings.RefsToggle.IsChecked == true,
        settings.WaterCheckBox.IsChecked == true,
        settings.TreesCheckBox.IsChecked == true,
        settings.GrassCheckBox.IsChecked == true,
        settings.ActorsCheckBox.IsChecked == true,
        settings.ActivatorsCheckBox.IsChecked == true,
        settings.EditorMarkersCheckBox.IsChecked == true,
        settings.DisabledCheckBox.IsChecked == true,
        settings.NavMeshCheckBox.IsChecked == true,
        settings.CollisionCheckBox.IsChecked == true,
        settings.CellsCheckBox.IsChecked == true,
        settings.Lighting.LightingEnabled,
        settings.Lighting.FogEnabled);

    /// <summary>Shows <paramref name="includes" /> in the live view through its settings' own controls.</summary>
    /// <param name="settings">The 3D view's settings panel.</param>
    /// <param name="includes">What to show.</param>
    public static void ApplyLive(WorldView3DSettingsPanel settings, Export3DIncludes includes)
    {
        settings.TerrainToggle.IsChecked = includes.Terrain;
        settings.RefsToggle.IsChecked = includes.Meshes;
        settings.WaterCheckBox.IsChecked = includes.Water;
        settings.TreesCheckBox.IsChecked = includes.Trees;
        settings.GrassCheckBox.IsChecked = includes.Grass;
        settings.ActorsCheckBox.IsChecked = includes.Actors;
        settings.ActivatorsCheckBox.IsChecked = includes.Activators;
        settings.EditorMarkersCheckBox.IsChecked = includes.Markers;
        settings.DisabledCheckBox.IsChecked = includes.Disabled;
        settings.NavMeshCheckBox.IsChecked = includes.NavMesh;
        settings.CollisionCheckBox.IsChecked = includes.Collision;
        settings.CellsCheckBox.IsChecked = includes.Grid;
        settings.Lighting.LightingEnabled = includes.Lighting;
        settings.Lighting.FogEnabled = includes.Fog;
    }
}
