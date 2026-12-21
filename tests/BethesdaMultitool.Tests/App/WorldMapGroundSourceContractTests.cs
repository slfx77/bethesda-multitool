using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The 2D map's Terrain textures ground, pinned as source because the App renderers are outside the net10.0 test
///     target (the per-sample rules themselves are tested in DrawnGroundSamplingTests and MapGroundLightTests): the
///     ground is sampled on the game's own triangles at its native grid with the weight table built there, lit by the
///     game's light at the map's hour by default, with no beige stand-in, no regions under the layer's name, and opaque
///     in the single-cell view.
/// </summary>
public sealed class WorldMapGroundSourceContractTests
{
    [Fact]
    public void TheTexturedGroundSamplesTheDrawnTrianglesAtTheNativeGrid()
    {
        var blitter = SourceContract.ReadAppSource("WorldMapTextureBlitter.cs");

        // The game from the render cache (MW-legacy-vtex-without-game), the surface at its native grid (W6, W7, W8).
        Assert.Contains("var game = cache?.Game ?? BethesdaGame.Unknown;", blitter, StringComparison.Ordinal);
        Assert.Contains("DrawnTerrainSurface.Create(cell, cache)", blitter, StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace("VtexCellWeightTableBuilder.Build(surface.Edge,", blitter);
        Assert.Contains("var pooled = WeightTableFor(surface.Edge);", blitter, StringComparison.Ordinal);
        Assert.Contains("DrawnGroundSampling.Fill(", blitter, StringComparison.Ordinal);
        Assert.Contains("DrawnGroundSampling.AccumulateLayerWeights(", blitter, StringComparison.Ordinal);
        // Near misses: the decimated 33-vertex colours, the four-vertex bilinear blend, the fixed 512-unit tile, the
        // render cache's topology shortcut that fell back to the fixed diagonal.
        Assert.DoesNotContain("NormalizeVertexColorsTo33", blitter, StringComparison.Ordinal);
        Assert.DoesNotContain("BilinearVc", blitter, StringComparison.Ordinal);
        Assert.DoesNotContain("WorldUnitsPerTile", blitter, StringComparison.Ordinal);
        Assert.DoesNotContain("ForRenderCache", blitter, StringComparison.Ordinal);

        var squares = SourceContract.ReadAppSource("WorldMapMorrowindSquareBlitter.cs");
        Assert.Contains("TerrainSurfaceTopology.ForGame(cache?.Game ?? BethesdaGame.Unknown)", squares,
            StringComparison.Ordinal);
        Assert.Contains("DrawnGroundSampling.Fill(", squares, StringComparison.Ordinal);
        Assert.DoesNotContain("ForRenderCache", squares, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnresolvedTextureIsLeftMissingNotBeige()
    {
        // T3: no (145, 122, 90) stand-in in either blitter; the miss is reported.
        foreach (var file in new[] { "WorldMapTextureBlitter.cs", "WorldMapMorrowindSquareBlitter.cs" })
        {
            var source = SourceContract.ReadAppSource(file);
            Assert.DoesNotContain("FallbackTerrainColor", source, StringComparison.Ordinal);
            Assert.DoesNotContain("145", source, StringComparison.Ordinal);
        }

        var blitter = SourceContract.ReadAppSource("WorldMapTextureBlitter.cs");
        Assert.Contains("unresolvedFormId = entry.FormId;", blitter, StringComparison.Ordinal);
        Assert.Contains("left transparent (missing)", blitter, StringComparison.Ordinal);
    }

    [Fact]
    public void TheMapIsLitLikeTheGameAtNoonByDefault()
    {
        // Owner decision of December 2: on by default at noon, each game's own weather (no weather: null, PAL-01); the
        // flat shade only as the labelled diagnostic; Shaded relief is the same light, never a second one.
        Assert.Equal(12f, MapDaylightResolver.DefaultHour);
        var lighting = SourceContract.ReadAppSource("WorldMapControl.Lighting.cs");
        Assert.Contains("private float _gameHour = MapDaylightResolver.DefaultHour;", lighting, StringComparison.Ordinal);
        Assert.Contains("private bool _gameLightingEnabled = true;", lighting, StringComparison.Ordinal);
        // The map's own light is the shared builder at the map's switch, hour and Weather choice (owner request of
        // December 18); the export builds its own from its Lighting rows.
        Assert.Contains(
            "private MapGroundLight? CurrentGroundLight() => GroundLightFor(_gameLightingEnabled, _gameHour, _gameWeather);",
            lighting, StringComparison.Ordinal);
        Assert.Contains("MapDaylightResolver.Resolve(_data, _state.SelectedWorldspace, hour, chosenWeather,",
            lighting, StringComparison.Ordinal);
        Assert.Contains("return MapGroundLight.FlatDiagnostic;", lighting, StringComparison.Ordinal);
        Assert.DoesNotContain("weather: null", lighting, StringComparison.Ordinal);

        var construct = SourceContract.ReadAppSource("WorldMapControl.xaml.cs");
        Assert.Contains("LightingPanel.LightingEnabled = _gameLightingEnabled;", construct, StringComparison.Ordinal);
        Assert.Contains("TerrainShadingFor(CurrentGroundLight(), _shadedRelief);",
            SourceContract.ReadAppSource("WorldMapControl.ViewControls.cs"), StringComparison.Ordinal);
        Assert.Contains("enableLighting: _gameLightingEnabled, gameHour: _gameHour,",
            SourceContract.ReadAppSource("WorldMapControl.TopDown.cs"), StringComparison.Ordinal);
        Assert.Contains("var light = shading.Light;",
            SourceContract.ReadAppSource("WorldMapTextureBlitter.cs"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     The textured PNG export draws each cell at one of the layer's fixed sizes and must read it back at that size: at
    ///     the export's own size (31 pixels a cell for New Vegas at the default 4,096 pixel edge) every cell was sheared.
    /// </summary>
    [Fact]
    public void TheTexturedExportReadsEachCellAtTheSizeItWasDrawn()
    {
        var export = SourceContract.ReadAppSource("WorldMapControl.Export.cs");
        SourceContract.AssertOrder(export,
            "var texturePpc = WorldMapLayerRenderer.NormalizeTexturePixelsPerCell(ppc);",
            "marginCells, pal, waterHeight, includeWater, cache, texturePpc, wpal,",
            "tileBitmaps[(gx, gy, texturePpc)] = CanvasBitmap.CreateFromBytes(",
            "MapCanvas, bytes, texturePpc, texturePpc,");
        Assert.DoesNotContain("bytes, ppc, ppc", export, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Owner request of December 21: shaded relief over the textured map in the view and in the PNG export, following
    ///     the lighting controls. Both take their own light (the map's, the export panel's) through one method, which
    ///     steepens that light's slopes; the export and its Live preview have a box of their own.
    /// </summary>
    [Fact]
    public void ShadedReliefIsTheMapsOwnLightInTheViewAndInTheExport()
    {
        var view = SourceContract.ReadAppSource("WorldMapControl.ViewControls.cs");
        Assert.Contains("relief ? (light ?? MapGroundLight.FlatDiagnostic).WithRelief() : light);", view,
            StringComparison.Ordinal);
        Assert.Contains("Wire(p.ShadedReliefCheckBox, ShadedReliefCheckBox_Changed);", view, StringComparison.Ordinal);
        Assert.Contains("private bool _shadedRelief;", SourceContract.ReadAppSource("WorldMapControl.xaml.cs"),
            StringComparison.Ordinal);
        Assert.Contains("var shading = TerrainShadingFor(exportGroundLight, req.ShadedRelief);",
            SourceContract.ReadAppSource("WorldMapControl.Export.cs"), StringComparison.Ordinal);

        var panel = SourceContract.ReadAppSource("WorldMapControl.ExportPanel.cs");
        Assert.Contains("ShadedRelief: ExportPanel.ShadedReliefCheckBox.IsChecked == true,", panel,
            StringComparison.Ordinal);
        Assert.Contains("ExportPanel.ShadedReliefCheckBox.IsChecked = _shadedRelief;", panel, StringComparison.Ordinal);
        var preview = SourceContract.ReadAppSource("WorldMapExportPreview.cs");
        Assert.Contains("panel.RenderedMeshesCheckBox, panel.ShadedReliefCheckBox", preview, StringComparison.Ordinal);
        Assert.Contains("settings.ShadedReliefCheckBox.IsChecked = layers.ShadedRelief;", preview,
            StringComparison.Ordinal);

        // Every lighting control re-bakes the ground, so the relief follows it live.
        var lighting = SourceContract.ReadAppSource("WorldMapControl.Lighting.cs");
        foreach (var handler in new[] { "LightingToggled", "TimeChanged", "WeatherChanged" })
        {
            var body = SourceContract.Extract(lighting, "private void LightingPanel_" + handler + "(", "\n    }");
            Assert.Contains("RebuildForLightingChange();", body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheGroundLightMirrorsTheThreeDTerrainShader()
    {
        // MapGroundLight ports these lines; a change here must be carried there.
        var shader = SourceContract.ReadShaderSource("terrain_textured.frag.hlsl");
        SourceContract.AssertOrder(shader,
            "return (0.4 + 0.6 * legacyLambert).xxx;",
            "float kAmbientScale = uAmbientColor.w > 0.0001 ? uAmbientColor.w : 1.0;",
            "dot(uSkyrimDirectionalAmbientRow0, ambientNormal)",
            "float ndotl = saturate(dot(N, uSunDirIntensity.xyz));",
            "float3 shade = ambient * kAmbientScale +",
            "uSunColorLighting.rgb * (ndotl * sunShadow) +",
            "return max(shade, 0.0);");
    }

    [Fact]
    public void TheTwoDTextureRepeatIsTheThreeDViewsPerCellRepeat()
    {
        var map = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "WorldData", "DrawnTerrainSurface.cs");
        var samples = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "WorldData", "DrawnGroundSampling.cs");
        Assert.Contains("UnitsPerTextureRepeat = cellWorldSize / TerrainTextureTiling.RepeatsPerCell(game);",
            map, StringComparison.Ordinal);
        Assert.Contains("var unitsPerRepeat = surface.UnitsPerTextureRepeat;", samples, StringComparison.Ordinal);

        string Renderer(string name) => SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "Formats",
            "Nif", "Rendering", "D3D12", name);
        Assert.Contains("DiffuseUvScale => TerrainTextureTiling.RepeatsPerCell(_game) / CellWorldSize;",
            Renderer("TerrainTextureResolver12.cs"), StringComparison.Ordinal);
        Assert.Contains("DiffuseUvScale => _textureResolver.DiffuseUvScale;", Renderer("TerrainRenderer12.cs"),
            StringComparison.Ordinal);
        Assert.Contains("DiffuseUvScale => _textureResolver.DiffuseUvScale;", Renderer("TerrainClipmapRenderer12.cs"),
            StringComparison.Ordinal);
    }

    [Fact]
    public void WithoutTexturesTheLayerIsRefusedNotDrawnAsRegions()
    {
        // T4: the regions view no longer stands in under the Terrain textures name.
        var service = SourceContract.ReadAppSource("WorldLayerBuildService.cs");
        Assert.Contains("WorldMapTextureBlitter.NoPaletteReason", service, StringComparison.Ordinal);
        var layers = SourceContract.ReadAppSource("WorldMapLayerRenderer.cs");
        Assert.DoesNotContain("RenderTerrainTexturesRegionsFallback", service + layers, StringComparison.Ordinal);
        var forCell = SourceContract.Extract(layers, "internal static byte[]? RenderTerrainTexturesForCell(",
            "palette.Preload([cell]);");
        Assert.DoesNotContain("RenderTerrainRegionsForCell", forCell, StringComparison.Ordinal);
        Assert.Contains("WorldMapLayer.TerrainTextures => null,",
            SourceContract.ReadAppSource("WorldMapHeightmapBuilder.cs"), StringComparison.Ordinal);
        Assert.Equal(2, SourceContract.CountOccurrences(
            SourceContract.ReadAppSource("WorldMapControl.TerrainStreaming.cs"),
            "ShowLayerBuildStatus(WorldMapTextureBlitter.NoPaletteReason, busy: false);"));
    }

    [Fact]
    public void TheCellDetailDrawsTheTexturedGroundOpaque()
    {
        // T8: the 200 alpha stays for the analysis layers only; the cell border is drawn after the bitmap.
        var detail = SourceContract.ReadAppSource("WorldMapCellDetailRenderer.cs");
        SourceContract.AssertOrder(detail, "if (layer != WorldMapLayer.TerrainTextures)", "layerPixels[i] = 200;");
        SourceContract.AssertOrder(detail, "ds.DrawImage(cellHeightmapBitmap,", "// 2. Cell boundary",
            "ds.DrawRectangle(");
    }
}
