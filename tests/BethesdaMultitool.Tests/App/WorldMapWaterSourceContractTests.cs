using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The 2D map's water, pinned as source because the App renderers are outside the net10.0 test target (the pixel
///     rules are tested in MapWaterLookTests and MorrowindSeaSurfaceTests): every game-look water path (the per-cell
///     tiles at every tier, the world water layer, the cell detail and exports) goes through MapWaterLook, with no
///     band, fixed coverage, blur, navy or extra opacity; Morrowind's sea fills grids without a CELL; the water follows
///     the map's light; where the water is not drawn the map says why. The analysis tint stays, labelled.
/// </summary>
public sealed class WorldMapWaterSourceContractTests
{
    [Fact]
    public void TheGameLookWaterIsTheZenithLookWithNoInventedTint()
    {
        var water = SourceContract.ReadAppSource("WorldMapWaterRenderer.cs");
        Assert.Contains("water.BuildCellTile(cell, cache, defaultWaterHeight, pixelsPerCell)", water,
            StringComparison.Ordinal);
        Assert.Contains("MapWaterLook.CompositeOver(tile, rgba);", water, StringComparison.Ordinal);

        // W1 to W5: no band mask, neighbour blur, mask-as-depth lerp, fixed coverage or navy fallback.
        foreach (var gone in new[]
                 {
                     "GetHiResWaterMask", "BuildLowResWaterMaskWithNeighbors", "ComputeCellWaterMask",
                     "WriteWaterTilePixels", "OverlayWaterColored", "MaskInteriorMax", "30, 55, 120", "BlurWaterMask",
                     "WaterColorPalette"
                 })
        {
            Assert.DoesNotContain(gone, water, StringComparison.Ordinal);
        }

        var gameLook = SourceContract.Extract(water, "internal static byte[]? BuildCellTile(",
            "Bakes the analysis water tint");
        Assert.DoesNotContain("255f", gameLook, StringComparison.Ordinal);
        Assert.DoesNotContain("180", gameLook, StringComparison.Ordinal);
        Assert.DoesNotContain("HeightmapRenderer.Water", gameLook, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryTierAndTheWorldLayerBuildTheSameTiles_WithNoGapSpill()
    {
        var layers = SourceContract.ReadAppSource("WorldMapLayerRenderer.cs");
        var cellTile = SourceContract.Extract(layers, "internal static byte[]? BuildCellWaterTile(",
            "internal static LayerBitmap? RenderWorldWaterAggregate(");
        Assert.Contains("WorldMapWaterRenderer.BuildCellTile(cell, defaultWaterHeight, pixelsPerCell, cache, water)",
            cellTile, StringComparison.Ordinal);

        // The world layer: each cell's own tile at 33 px, the Morrowind sea over every grid of the rectangle, and no
        // whole-image mask written into grids without a CELL (the old gap spill).
        var aggregate = SourceContract.Extract(layers, "internal static LayerBitmap? RenderWorldWaterAggregate(",
            "internal static int NormalizeTexturePixelsPerCell(");
        Assert.Contains("water.BuildCellTile(cell, cache, defaultWaterHeight, HmGridSize, cloudStrength)", aggregate,
            StringComparison.Ordinal);
        Assert.Contains("water.BuildOpenSeaTile(job.Gx, job.Gy, HmGridSize)", aggregate, StringComparison.Ordinal);
        Assert.DoesNotContain("ComputeHeightmapData", aggregate, StringComparison.Ordinal);
        Assert.DoesNotContain("GetWaterPalette", layers, StringComparison.Ordinal);

        // The streamed tiles: the sea under a CELL without LAND and under grids with no CELL.
        Assert.Contains("water.BuildOpenSeaTile(grid.Gx, grid.Gy, pixelsPerCell)", layers, StringComparison.Ordinal);
        Assert.Contains("else if (waterTile is not null)", layers, StringComparison.Ordinal);
        Assert.Contains("WorldMapWaterRenderer.OpenSeaGrids(water,",
            SourceContract.ReadAppSource("WorldMapControl.TerrainStreaming.cs"), StringComparison.Ordinal);
        Assert.Contains("(tgx0, tgx1, tgy0, tgy1));", SourceContract.ReadAppSource("WorldMapControl.Export.cs"),
            StringComparison.Ordinal);

        // The analysis layers keep the labelled analysis tint.
        Assert.Contains("WorldMapWaterRenderer.ApplyAnalysisWaterTint(rgba, cell, defaultWaterHeight, showWater, cache);",
            layers, StringComparison.Ordinal);
        Assert.Contains("WorldMapWaterRenderer.OverlayAnalysisWaterTint(rgba, waterMask, width, height);", layers,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TheCellDetailDrawsTheWaterTileAsItIs()
    {
        // T8: no extra 200/255 over the water's own opacity.
        var detail = SourceContract.ReadAppSource("WorldMapCellDetailRenderer.cs");
        Assert.DoesNotContain("200f / 255f", detail, StringComparison.Ordinal);
        Assert.Contains("WorldMapLayerRenderer.BuildCellWaterTile(cell, currentDefaultWaterHeight, ppc, cache, water)",
            detail, StringComparison.Ordinal);
    }

    [Fact]
    public void TheWaterFollowsTheMapsLight_AndSaysWhyWhereItIsNotDrawn()
    {
        var lighting = SourceContract.ReadAppSource("WorldMapControl.Lighting.cs");
        Assert.Contains(
            "WaterLookFor(_gameLightingEnabled, _gameHour, _gameWeather, _currentLayer);",
            lighting, StringComparison.Ordinal);
        Assert.Contains("MapWaterLook.ForWorld(data, _state.SelectedWorldspace, gameHour, weather, lightingEnabled,",
            lighting, StringComparison.Ordinal);
        // The cache keys on the Weather choice too, and only the live map's light is kept: an export at another light
        // must not evict it. Near miss: a cache hit across two weathers draws the first weather's water.
        var waterLookFor = SourceContract.Extract(lighting, "private MapWaterLook? WaterLookFor(", "return look;");
        Assert.Contains("ReferenceEquals(cached.Weather, weather)", waterLookFor, StringComparison.Ordinal);
        Assert.Contains("cached.Opaque == opaque", waterLookFor, StringComparison.Ordinal);
        SourceContract.AssertOrder(waterLookFor,
            "if (lightingEnabled == _gameLightingEnabled && gameHour.Equals(_gameHour) &&",
            "_waterLook = (data, world, hour, lightingEnabled, weather, opaque, look);");
        var rebuild = SourceContract.Extract(lighting, "private void RebuildForLightingChange()",
            "MapCanvas?.Invalidate();");
        SourceContract.AssertOrder(rebuild, "DropWorldWaterBuild();", "RebuildForShadingChange();",
            "RebuildCellDetailBitmaps(cell);");
        SourceContract.AssertOrder(lighting, "private void DropWorldWaterBuild()", "_worldWaterWorldspaceFormId = null;",
            "_worldWaterVersion++;");

        Assert.Contains("WorldMapWaterRenderer.DrawNotDrawnNote(ds, waterNote, canvasW, canvasH);",
            SourceContract.ReadAppSource("WorldMapControl.Drawing.cs"), StringComparison.Ordinal);
        Assert.Contains("var water = CurrentWaterLook(); // toggle-independent",
            SourceContract.ReadAppSource("WorldMapControl.Bitmaps.cs"), StringComparison.Ordinal);

        foreach (var file in new[]
                 {
                     "WorldMapControl.xaml.cs", "WorldMapControl.ViewControls.cs", "WorldMapControl.Bitmaps.cs",
                     "WorldMapControl.TerrainStreaming.cs", "WorldMapControl.Export.cs", "WorldLayerBuildService.cs",
                     "WorldMapHeightmapBuilder.cs", "WorldMapTextureBlitter.cs"
                 })
        {
            Assert.DoesNotContain("WaterColorPalette", SourceContract.ReadAppSource(file), StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     The Heightmap's water is opaque everywhere it is drawn: the map, the opened cell and an export, also under
    ///     rendered models. Near miss: only the live map, so an export brings the heights back.
    /// </summary>
    [Fact]
    public void TheHeightmapAloneDrawsItsWaterOpaque()
    {
        Assert.Contains("private static bool DrawsOpaqueWater(WorldMapLayer layer) => layer == WorldMapLayer.Heightmap;",
            SourceContract.ReadAppSource("WorldMapControl.Lighting.cs"), StringComparison.Ordinal);
        SourceContract.AssertOrder(SourceContract.ReadAppSource("WorldMapControl.ViewControls.cs"),
            "var waterChanges = DrawsOpaqueWater(_currentLayer) != DrawsOpaqueWater(values[idx]);",
            "_currentLayer = values[idx];", "DropWorldWaterBuild();");
        var drawing = SourceContract.ReadAppSource("WorldMapControl.Drawing.cs");
        Assert.Contains("opaqueWater: DrawsOpaqueWater(_currentLayer),", drawing, StringComparison.Ordinal);
        Assert.Contains("_showWater, ActiveBakedMap, DrawsOpaqueWater(_currentLayer));", drawing, StringComparison.Ordinal);
        var export = SourceContract.ReadAppSource("WorldMapControl.Export.cs");
        Assert.Contains("req.IncludeWater && (!overlayMeshes || DrawsOpaqueWater(req.Layer));", export,
            StringComparison.Ordinal);
        Assert.Equal(3, export.Split("WaterLookFor(req.LightingEnabled, req.LightingHour, req.LightingWeather, req.Layer)")
            .Length);
    }

    /// <summary>
    ///     Zoomed out, the world water fades from its mirrored clouds to their average color (owner decision of December
    ///     22). Near miss: drawing the one bitmap over the other, which darkens every see-through shore.
    /// </summary>
    [Fact]
    public void TheWorldWaterFadesToItsFlatColorAsTheMapZoomsOut()
    {
        var bitmaps = SourceContract.ReadAppSource("WorldMapControl.Bitmaps.cs");
        Assert.Contains("water is { Clouds: not null, Opaque: false }", bitmaps, StringComparison.Ordinal);
        Assert.Contains("RenderWorldWaterAggregate(cells, defaultWaterHeight, cache, water, 0f)", bitmaps,
            StringComparison.Ordinal);
        var overview = SourceContract.ReadAppSource("WorldMapOverviewRenderer.cs");
        Assert.Contains("MapWaterClouds.StrengthAt(cellWorldSize * zoom)", overview, StringComparison.Ordinal);
        Assert.Contains("Source1 = worldWaterBitmap, Source1Amount = clouds,", overview, StringComparison.Ordinal);
        Assert.Contains("Source2 = worldFlatWaterBitmap, Source2Amount = 1f - clouds, MultiplyAmount = 0f", overview,
            StringComparison.Ordinal);
    }

    [Fact]
    public void TheAnalysisMaskIsLabelledAnAnalysisTint()
    {
        var heightmap = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "WorldData",
            "HeightmapRenderer.cs");
        Assert.Contains("an analysis tint, not the game's water", heightmap, StringComparison.Ordinal);
        var cache = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "WorldData", "WorldRenderCache.cs");
        Assert.Contains("analysis tint, not the game's water", cache, StringComparison.Ordinal);
        Assert.DoesNotContain("GetHiResWaterMask", cache, StringComparison.Ordinal);
        Assert.DoesNotContain("BuildLowResWaterMaskWithNeighbors", cache, StringComparison.Ordinal);
    }

    [Fact]
    public void TheOverviewKeepsThe2DWaterWhenTheOverlayDrawsNone_AndMorrowindsSeaPassesTheLastCells()
    {
        // The overlay replaces the 2D water only when it draws the water itself: for Fallout 4, Fallout 76 and
        // Starfield (not read) and below its pixel-per-cell floor it draws none, and the map must still show the 2D
        // water or its stated reason. Near miss: the old "showWater && !overlayActive", which left those maps empty.
        var overview = SourceContract.ReadAppSource("WorldMapOverviewRenderer.cs");
        Assert.Contains("if (!baked && showWater && (!overlayActive || !overlayDrawsWater || opaqueWater))", overview,
            StringComparison.Ordinal);
        Assert.DoesNotContain("if (showWater && !overlayActive)", overview, StringComparison.Ordinal);

        // Morrowind's sea reads no CELL or LAND (0x51ba20), so past the world's cells the overview fills the visible
        // world with one wrap-addressed sea period from its lattice origin, outside the cells' rectangle only (never
        // over land). Near miss: the sea ending at the last cell, or filled over the cells.
        var fill = SourceContract.Extract(overview, "private static void FillOpenSea(", "internal static void DrawRenderedObjectsOverlay(");
        Assert.Contains("CanvasGeometryCombine.Exclude", fill, StringComparison.Ordinal);
        Assert.Contains("ExtendX = CanvasEdgeBehavior.Wrap", fill, StringComparison.Ordinal);
        Assert.Contains("Matrix3x2.CreateTranslation(origin.X, -(origin.Y + period))", fill, StringComparison.Ordinal);

        var drawing = SourceContract.ReadAppSource("WorldMapControl.Drawing.cs");
        Assert.Contains("overlayDrawsWater: _lastTopDownWaterNote is null", drawing, StringComparison.Ordinal);
        Assert.Contains("openSeaPeriodBitmap: openSea?.Bitmap", drawing, StringComparison.Ordinal);
    }
}
