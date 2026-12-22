using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

public sealed class WorldViewSettingsOrganizationSourceContractTests
{
    [Fact]
    public void OverlaysContainOnlyDebugOverlays()
    {
        var xaml = SourceContract.ReadAppSource("WorldView3DSettingsPanel.xaml");
        var overlays = SourceContract.Extract(xaml, "<Expander x:Name=\"OverlaysExpander\"",
            "<!-- ============================== Visibility");

        Assert.Contains("x:Name=\"CellsCheckBox\"", overlays, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"NavMeshCheckBox\"", overlays, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"CollisionCheckBox\"", overlays, StringComparison.Ordinal);
        Assert.DoesNotContain("TerrainTexturesToggle", overlays, StringComparison.Ordinal);
        Assert.DoesNotContain("VertexColorsToggle", overlays, StringComparison.Ordinal);
    }

    [Fact]
    public void VisibilityGroupsExistingControlsByPurpose()
    {
        var xaml = SourceContract.ReadAppSource("WorldView3DSettingsPanel.xaml");
        var visibility = SourceContract.Extract(xaml, "<Expander x:Name=\"VisibilityExpander\"",
            "<!-- ============================== Camera");

        SourceContract.AssertOrder(
            visibility,
            "live:RuntimeLocalization.Uid=\"WorldView3DSettingsPanel_Terrain\"",
            "x:Name=\"TerrainToggle\"",
            "x:Name=\"TerrainTexturesToggle\"",
            "x:Name=\"VertexColorsToggle\"",
            "x:Name=\"WaterCheckBox\"",
            "x:Name=\"RefsToggle\"",
            "live:RuntimeLocalization.Uid=\"WorldView3DSettingsPanel_Plants\"",
            "x:Name=\"GrassCheckBox\"",
            "x:Name=\"TreesCheckBox\"",
            "live:RuntimeLocalization.Uid=\"WorldView3DSettingsPanel_Effects\"",
            "x:Name=\"EffectsCheckBox\"",
            "x:Name=\"SkyMeshesCheckBox\"",
            "x:Name=\"AnimationsCheckBox\"",
            "live:RuntimeLocalization.Uid=\"WorldView3DSettingsPanel_Others\"",
            "x:Name=\"ActorsCheckBox\"",
            "x:Name=\"EditorMarkersCheckBox\"",
            "x:Name=\"ActivatorsCheckBox\"",
            "x:Name=\"DisabledCheckBox\"");
    }

    /// <summary>
    ///     People and creatures are off until asked for, in the view and the export (owner request of December 21). Near
    ///     misses: a box that starts unchecked over people who are drawn, and an export that brings them back.
    /// </summary>
    [Fact]
    public void PeopleAndCreaturesStartHidden_InTheViewAndTheExport()
    {
        foreach (var file in new[] { "WorldView3DSettingsPanel.xaml", "WorldView3DExportPanel.xaml" })
        {
            Assert.Contains("x:Name=\"ActorsCheckBox\" x:FieldModifier=\"internal\" IsChecked=\"False\"",
                SourceContract.ReadAppSource(file), StringComparison.Ordinal);
        }

        Assert.Contains(": [PlacedObjectCategory.Sky, PlacedObjectCategory.Npc, PlacedObjectCategory.Creature];",
            SourceContract.ReadAppSource("WorldView3DControl.xaml.cs"), StringComparison.Ordinal);
        Assert.Contains("if (ExportPanel.ActorsCheckBox.IsChecked == true) hidden.Remove(category);",
            SourceContract.ReadAppSource("WorldView3DControl.ExportPanel.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void DependentContainersCoverOnlyTheirRequestedChildren()
    {
        var xaml = SourceContract.ReadAppSource("WorldView3DSettingsPanel.xaml");
        var terrain = SourceContract.Extract(
            xaml, "<StackPanel x:Name=\"TerrainDependentControls\"", "</StackPanel>");
        Assert.Contains("x:Name=\"TerrainTexturesToggle\"", terrain, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"VertexColorsToggle\"", terrain, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"TerrainToggle\"", terrain, StringComparison.Ordinal);
        Assert.DoesNotContain("x:Name=\"WaterCheckBox\"", terrain, StringComparison.Ordinal);

        var meshes = SourceContract.Extract(
            xaml, "<StackPanel x:Name=\"MeshDependentControls\"", "</StackPanel>");
        SourceContract.AssertOrder(
            meshes,
            "live:RuntimeLocalization.Uid=\"WorldView3DSettingsPanel_Plants\"",
            "x:Name=\"GrassCheckBox\"",
            "x:Name=\"TreesCheckBox\"",
            "live:RuntimeLocalization.Uid=\"WorldView3DSettingsPanel_Effects\"",
            "x:Name=\"EffectsCheckBox\"",
            "x:Name=\"SkyMeshesCheckBox\"",
            "x:Name=\"AnimationsCheckBox\"",
            "live:RuntimeLocalization.Uid=\"WorldView3DSettingsPanel_Others\"",
            "x:Name=\"ActorsCheckBox\"",
            "x:Name=\"EditorMarkersCheckBox\"",
            "x:Name=\"ActivatorsCheckBox\"",
            "x:Name=\"DisabledCheckBox\"");
        Assert.DoesNotContain("x:Name=\"RefsToggle\"", meshes, StringComparison.Ordinal);
    }

    [Fact]
    public void DependencyStateChangesOnlyAvailabilityAndEveryParentRefreshesIt()
    {
        var panel = SourceContract.ReadAppSource("WorldView3DSettingsPanel.xaml.cs");
        // Use member signatures as boundaries; documentation wording is not part of the contract.
        var apply = SourceContract.Extract(
            panel, "internal void ApplyDependencyState", "internal void ApplyVideoProfile");
        SourceContract.AssertContainsIgnoringWhitespace("Lighting.ShadowsControlEnabled = lighting;", apply);
        SourceContract.AssertContainsIgnoringWhitespace("TerrainTexturesToggle.IsEnabled = terrain;", apply);
        SourceContract.AssertContainsIgnoringWhitespace("VertexColorsToggle.IsEnabled = terrain;", apply);
        foreach (var child in new[]
                 {
                     "GrassCheckBox", "TreesCheckBox", "EffectsCheckBox", "SkyMeshesCheckBox",
                     "AnimationsCheckBox", "ActorsCheckBox", "EditorMarkersCheckBox", "ActivatorsCheckBox", "DisabledCheckBox"
                 })
        {
            SourceContract.AssertContainsIgnoringWhitespace($"{child}.IsEnabled = meshes;", apply);
        }

        // Panels are FrameworkElements rather than Controls in WinUI and cannot be disabled.
        Assert.DoesNotContain("DependentControls.IsEnabled", apply, StringComparison.Ordinal);
        const string assignment = @"\s*(?:\?\?=|[&|^]=|=(?!=))";
        Assert.DoesNotMatch(@"\.(?:IsChecked|IsOn)" + assignment, apply);

        var lighting = SourceContract.ReadAppSource("LightingControlsPanel.xaml.cs");
        var shadowsAvailability = SourceContract.Extract(
            lighting, "internal bool ShadowsControlEnabled", "public bool SkyboxEnabled");
        Assert.Contains("ShadowsToggle.IsEnabled", shadowsAvailability, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"ShadowsToggle\.IsOn" + assignment, shadowsAvailability);

        var toolbar = SourceContract.ReadAppSource("WorldView3DControl.Toolbar.cs");
        var performance = SourceContract.Extract(toolbar, "internal void AttachPerformanceControls(", "private void TonemapRadio_Checked(");
        foreach (var control in new[] { "PlacedLightsToggle", "PlacedLightDistance", "PlacedLightLimit" })
            Assert.Contains($"p.{control}.IsEnabled = enabled", performance);
        Assert.Contains("LightingToggled += (_, enabled) => EnablePlacedLights(enabled);", performance);
        SourceContract.AssertContainsIgnoringWhitespace(
            "p.ApplyDependencyState(_showLighting, _showTerrain, _showReferences);",
            SourceContract.Extract(
                toolbar, "private void WireSettingsPanel()", "internal void AttachPerformanceControls"));
        SourceContract.AssertContainsIgnoringWhitespace(
            "SettingsPanel.ApplyDependencyState(_showLighting, _showTerrain, _showReferences);",
            SourceContract.Extract(
                toolbar, "private void TerrainToggle_Changed", "private void WaterCheckBox_Changed"));
        SourceContract.AssertContainsIgnoringWhitespace(
            "SettingsPanel.ApplyDependencyState(_showLighting, _showTerrain, _showReferences);",
            SourceContract.Extract(
                toolbar, "private void RefsToggle_Changed", "private void LightingPanel_LightingToggled"));
        SourceContract.AssertContainsIgnoringWhitespace(
            "SettingsPanel.ApplyDependencyState(_showLighting, _showTerrain, _showReferences);",
            SourceContract.Extract(
                toolbar, "private void LightingPanel_LightingToggled", "private void LightingPanel_SkyboxToggled"));
    }

    [Fact]
    public void DisabledChildShortcutsPreserveTheirLatentPreferences()
    {
        var input = SourceContract.ReadAppSource("WorldView3DControl.Input.cs");
        Assert.Contains(
            "e.Key == VirtualKey.Number4 && _showTerrain",
            input,
            StringComparison.Ordinal);
        Assert.Contains(
            "e.Key == VirtualKey.Number7 && _showReferences",
            input,
            StringComparison.Ordinal);
    }

    [Fact]
    public void MeshesParentGatesLivePickingAndSelectionOutlineButNotExportFraming()
    {
        var input = SourceContract.ReadAppSource("WorldView3DControl.Input.cs");
        var pick = SourceContract.Extract(
            input, "private void TryPickObject", "private void PushSelection");
        Assert.Contains(
            "if (!_showReferences)",
            pick,
            StringComparison.Ordinal);

        var frame = SourceContract.ReadAppSource("WorldView3DControl.Frame.cs");
        var overlays = SourceContract.Extract(
            frame, "var wantsSelectionOverlay", "_gpuTimestampProfiler12?.Write(cmd, GpuTimestampRegion.ResolveEnd)");
        Assert.Contains(
            "var wantsSelectionOverlay = _selectionHighlight is not null && IsSelectedReferenceVisible();",
            overlays,
            StringComparison.Ordinal);
        var selectionEligibility = SourceContract.Extract(
            input, "private bool IsSelectedReferenceVisible()", "private void ClearSelection3D()");
        Assert.Contains("if (!_showReferences", selectionEligibility, StringComparison.Ordinal);
        // R1 C1: the framing toggle reaches the body through LiveFrameInputs (read by OnRendering).
        Assert.Contains(
            "var exportFramingOverlay = inputs.ExportFramingVisible ? _exportFraming : null;",
            overlays,
            StringComparison.Ordinal);
        Assert.Contains(
            "if (exportFramingOverlay is not null && inputs.ExportFramingLines is { Length: >= 2 } framing)",
            overlays,
            StringComparison.Ordinal);
        Assert.Contains("exportFramingOverlay.Render", overlays, StringComparison.Ordinal);
        Assert.Contains("if (wantsSelectionOverlay)", overlays, StringComparison.Ordinal);
        Assert.Contains("_selectionHighlight!.Render", overlays, StringComparison.Ordinal);
    }

    [Fact]
    public void ProjectionControlsLiveInsideTheCameraExpander()
    {
        var xaml = SourceContract.ReadAppSource("WorldView3DSettingsPanel.xaml");
        Assert.DoesNotContain("x:Name=\"ProjectionExpander\"", xaml, StringComparison.Ordinal);
        SourceContract.AssertOrder(
            xaml,
            "<Expander x:Name=\"CameraExpander\"",
            "live:RuntimeLocalization.Uid=\"WorldView3DSettingsPanel_Projection\"",
            "x:Name=\"ProjectionModeRadios\"",
            "x:Name=\"FovSlider\"",
            "x:Name=\"FlyModeToggle\"",
            "x:Name=\"FullDetailValueLabel\"");
    }
}
