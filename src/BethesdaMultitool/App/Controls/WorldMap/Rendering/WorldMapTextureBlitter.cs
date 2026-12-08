using System.Collections.Concurrent;
using System.Numerics;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.Water;

namespace BethesdaMultitool;

/// <summary>
///     Terrain-textures layer pixel rendering for the world map, extracted from
///     <see cref="WorldMapLayerRenderer" />. Builds a single cell's tile (<see cref="RenderTerrainTextureCellOverview" />)
///     on the triangles the game draws at its native grid (<see cref="DrawnTerrainSurface" />: 33, Morrowind 65,
///     Fallout 76 and Starfield 129). Fallout 3 and New Vegas select the material vertices of the triangle's quadrant.
///     The vertex colour on the same triangle and the map's light shade the result
///     (<see cref="MapGroundLight" />); <see cref="DrawnGroundSampling" /> does the per-sample work.
/// </summary>
internal static class WorldMapTextureBlitter
{
    private const int HmGridSize = 33;

    /// <summary>
    ///     The hill-shade DIAGNOSTIC (the Shading panel's "Hill-shade (diagnostic)", off by default): the darkest factor
    ///     its fixed north-west relief may apply. Not any game's light; it replaces the map's light while it is on.
    /// </summary>
    private const float HillshadeMultiplyFloor = 0.5f;

    /// <summary>
    ///     Why the layer is refused when no landscape texture can be loaded (no texture archives next to the plugin): the
    ///     regions view is not shown under this layer's name.
    /// </summary>
    internal const string NoPaletteReason =
        "Terrain textures are not drawn: no landscape textures were found (no texture archives next to the plugin). " +
        "The Regions layer shows which texture each area uses.";

    /// <summary>
    ///     Per-worker scratch <see cref="CellLayerWeightTable" />s, one per drawn grid edge (33, 65, 129), reused across
    ///     the streaming parallel-foreach so a viewport rebuild allocates no vertex grids (the <c>t_xScratch</c>
    ///     convention of the other world-map renderers).
    /// </summary>
    [ThreadStatic] private static Dictionary<int, CellLayerWeightTable>? t_weightTables;

    [ThreadStatic] private static FalloutLandQuadrantWeights? t_falloutQuadrants;

    /// <summary>The unresolved textures already reported, per palette, so each is logged once.</summary>
    private static readonly ConditionalWeakTable<LandscapeTexturePalette, ConcurrentDictionary<uint, byte>>
        s_reportedUnresolved = new();

    /// <summary>
    ///     Synthetic "all four quadrants are engine-default" layer set, used to represent a
    ///     neighbor cell that's part of the worldspace but has no LAND texture layers. The
    ///     <see cref="CellLayerWeightTable.EngineDefaultSentinelFormId" /> in each layer
    ///     routes through the same engine-default sampling path as missing-BTXT quadrants in
    ///     real cells, so the cross-cell blend treats "neighbor with no texture data" exactly
    ///     the way the renderer paints that neighbor.
    /// </summary>
    private static readonly IReadOnlyList<LandTextureLayer> s_engineDefaultSyntheticLayers =
    [
        new LandTextureLayer
        {
            Kind = LandTextureLayerKind.Base, TextureFormId = CellLayerWeightTable.EngineDefaultSentinelFormId,
            Quadrant = 0
        },
        new LandTextureLayer
        {
            Kind = LandTextureLayerKind.Base, TextureFormId = CellLayerWeightTable.EngineDefaultSentinelFormId,
            Quadrant = 1
        },
        new LandTextureLayer
        {
            Kind = LandTextureLayerKind.Base, TextureFormId = CellLayerWeightTable.EngineDefaultSentinelFormId,
            Quadrant = 2
        },
        new LandTextureLayer
        {
            Kind = LandTextureLayerKind.Base, TextureFormId = CellLayerWeightTable.EngineDefaultSentinelFormId,
            Quadrant = 3
        }
    ];

    /// <summary>
    ///     Renders the terrain-textures layer for a single cell: <paramref name="pixelsPerCell" /> squared RGBA,
    ///     premultiplied, row 0 north. Cells without LAND texture layers draw the game's engine-default land texture, as
    ///     the engine binds it. Null for a cell that draws no ground (no drawn surface).
    /// </summary>
    internal static byte[]? RenderTerrainTextureCellOverview(
        CellRecord cell, LandscapeTexturePalette palette,
        float? defaultWaterHeight, bool showWater,
        WorldRenderCache? cache,
        int pixelsPerCell,
        IReadOnlyDictionary<(int gx, int gy), CellRecord>? cellByGrid = null,
        MapWaterLook? water = null,
        TerrainShadingOptions shading = default,
        IReadOnlyDictionary<(int gx, int gy), CellRecord>? squareNeighbours = null)
    {
        if (!cell.GridX.HasValue || !cell.GridY.HasValue)
        {
            return null;
        }

        // The game's own triangles at its native grid: the render cache names the game (WorldViewData.RenderCache sets
        // it), so the surface splits its squares as TerrainSurfaceTopology.ForGame(cache.Game) says, Morrowind's
        // included, before the 3D view has loaded.
        var game = cache?.Game ?? BethesdaGame.Unknown;
        var surface = cache is not null
            ? DrawnTerrainSurface.Create(cell, cache)
            : DrawnTerrainSurface.Create(cell, DecodedTerrainCell.Decode(cell), game,
                cell.CellWorldSize > 0f ? cell.CellWorldSize : GameProfiles.CellWorldSizeOrDefault(game));
        if (surface is null || !surface.TryGetHeights(out var heights))
        {
            return null;
        }

        // Morrowind: the engine's own blend, one base and at most one partner texture per 512-unit square
        // (MorrowindLandTexturing, read from Morrowind.exe), as the 3D view draws it on the 65 grid.
        var morrowindSquares = surface.Topology == TerrainTriangleTopology.MorrowindTextureSquares &&
                               surface.Edge - 1 == MorrowindLandTexturing.SquaresPerEdge *
                               MorrowindLandTexturing.SquareQuads;
        var layers = cell.LandVisualData?.TextureLayers;

        CellLayerWeightTable? table = null;
        FalloutLandQuadrantWeights? quadrants = null;
        if (FalloutLandQuadrantWeights.Applies(game, surface.Edge))
        {
            if (layers is { Count: > 0 })
            {
                quadrants = t_falloutQuadrants ??= new FalloutLandQuadrantWeights();
                quadrants.Build(layers);
            }
        }
        else
        {
            table = SharedWeightTable(cell, (cell.GridX.Value, cell.GridY.Value), cellByGrid, surface, morrowindSquares);
        }

        var rgba = new byte[pixelsPerCell * pixelsPerCell * 4];
        // The hill-shade diagnostic replaces the game's light: it is a fixed north-west relief, not any game's sun.
        var light = shading.HillShade ? null : shading.Light;
        var report = UnresolvedReporter(palette);
        var originX = cell.GridX.Value * surface.CellWorldSize;
        var originY = cell.GridY.Value * surface.CellWorldSize;
        if (morrowindSquares)
        {
            // squareNeighbours: a single-cell view's neighbours for the squares alone, its shading staying unbordered.
            var key = (cell.GridX.Value, cell.GridY.Value);
            var neighbours = squareNeighbours ?? cellByGrid;
            WorldMapMorrowindSquareBlitter.Blit(rgba, pixelsPerCell, MorrowindLandTexturing.Build(key, cell, neighbours),
                palette, surface, heights, originX, originY, shading.VertexColors, light, report);
        }
        else
        {
            var albedo = new BlendedAlbedo(table, quadrants, surface, palette);
            if (game == BethesdaGame.Starfield)
            {
                var subpixel = surface.CellWorldSize / pixelsPerCell /
                               DrawnGroundSampling.SamplesPerSide(surface.Edge, pixelsPerCell);
                albedo = albedo with { StarfieldGrid = (originX, originY, subpixel) };
            }
            DrawnGroundSampling.Fill(rgba, pixelsPerCell, surface, heights, originX, originY, shading.VertexColors,
                light, ref albedo, report);
        }

        if (shading.HillShade)
        {
            ApplyHillshadeDiagnostic(rgba, pixelsPerCell, shading, cell, cache, cellByGrid);
        }

        WorldMapWaterRenderer.ApplyCellWater(rgba, cell, defaultWaterHeight, showWater, pixelsPerCell, cache, water);
        return rgba;
    }

    /// <summary>
    ///     Resolve one layer-weight entry to a diffuse color sample at pre-resolved tile-space
    ///     fractions. The engine-default sentinel
    ///     (<see cref="CellLayerWeightTable.EngineDefaultSentinelFormId" />) routes to the
    ///     palette's engine-default land texture; any other FormID samples the LTEX's tile, which the palette already
    ///     replaces with the engine default when it does not load (<c>LandscapeTexturePalette.TryGetTile</c>). Null only
    ///     when even the engine default is absent: the caller leaves that ground transparent and reports it.
    /// </summary>
    internal static (byte R, byte G, byte B)? SampleLayer(
        LandscapeTexturePalette palette, uint formId, float tileFracX, float tileFracY, int mipLevel)
    {
        if (formId == CellLayerWeightTable.EngineDefaultSentinelFormId)
        {
            return palette.SampleEngineDefault(tileFracX, tileFracY, mipLevel);
        }

        return palette.Sample(formId, tileFracX, tileFracY, mipLevel)
               ?? palette.SampleEngineDefault(tileFracX, tileFracY, mipLevel);
    }

    /// <summary>A texel as 0-to-1 RGB, the byte over 255 as the 3D shader samples a UNORM texture.</summary>
    internal static Vector3 ToVector((byte R, byte G, byte B) color)
    {
        return new Vector3(color.R, color.G, color.B) / 255f;
    }

    /// <summary>
    ///     Logs each texture a tile could not draw, once per palette: its ground stays transparent (missing) instead of a
    ///     stand-in colour.
    /// </summary>
    internal static Action<uint> UnresolvedReporter(LandscapeTexturePalette palette)
    {
        var reported = s_reportedUnresolved.GetValue(palette, static _ => new ConcurrentDictionary<uint, byte>());
        return formId =>
        {
            if (!reported.TryAdd(formId, 0))
            {
                return;
            }

            if (formId == CellLayerWeightTable.EngineDefaultSentinelFormId)
            {
                Logger.Instance.Warn(
                    "Terrain textures: the game's default land texture did not load; ground that uses it is left " +
                    "transparent (missing).");
                return;
            }

            Logger.Instance.Warn(
                "Terrain textures: LTEX {0:X8} has no loadable texture and the default land texture did not load; " +
                "ground that uses it is left transparent (missing).", formId);
        };
    }

    private static CellLayerWeightTable? SharedWeightTable(CellRecord cell, (int gx, int gy) key,
        IReadOnlyDictionary<(int gx, int gy), CellRecord>? cellByGrid, DrawnTerrainSurface surface,
        bool morrowindSquares)
    {
        // Cross-cell blend: with a (gx,gy)→CellRecord lookup, feed each direction's neighbor
        // layers to the weight-table builder so this cell's edge vertices accumulate the
        // neighbor's adjacent edge-quadrant BTXTs/ATXTs. Otherwise (single-cell detail view)
        // we skip the cross-cell fade and just render this cell's own contributions.
        IReadOnlyList<LandTextureLayer>? eastN = null, westN = null, northN = null, southN = null;
        // CreateLandscape's flat plane without layers of its own draws the default land texture alone, edges
        // included: the engine binds a quad's own textures only (EngineDefaultLandPlane.DrawsDefaultTextureAlone).
        // Without neighbor layers no table is built and every pixel samples the engine default; the neighbors still
        // blend toward the plane on their side, as every LAND does here.
        if (cellByGrid is not null && !EngineDefaultLandPlane.DrawsDefaultTextureAlone(cell))
        {
            var (gx, gy) = key;
            eastN = NeighborLayers(cellByGrid, gx + 1, gy);
            westN = NeighborLayers(cellByGrid, gx - 1, gy);
            northN = NeighborLayers(cellByGrid, gx, gy + 1);
            southN = NeighborLayers(cellByGrid, gx, gy - 1);
        }

        // Build a table when this cell or at least one neighbor has REAL layer data; a cell without layers next to one
        // with them takes the synthetic engine-default layers so the cross-cell fade reaches into it too.
        var layers = cell.LandVisualData?.TextureLayers;
        var hasOwnLayers = layers is { Count: > 0 };
        var hasRealNeighbor = IsRealLayerList(eastN) || IsRealLayerList(westN)
                                                     || IsRealLayerList(northN) || IsRealLayerList(southN);

        // Both tables are built at the drawn grid's edge, as TerrainCellCpuBuilder builds the 3D view's (W6, W7).
        CellLayerWeightTable? table = null;
        // A flat 16×16 VTEX grid outside Morrowind's own squares (Fallout 76's BTD fallback grid): the same source and
        // builder the 3D terrain uses. Checked first: a VTEX cell also carries a coarse quadrant fallback.
        if (!morrowindSquares && cell.LandVisualData?.VtexTextureFormIds is { Length: > 0 } vtex)
        {
            table = VtexCellWeightTableBuilder.Build(
                surface.Edge,
                key,
                vtex,
                cellByGrid);
        }
        else if (!morrowindSquares && (hasOwnLayers || hasRealNeighbor))
        {
            var srcLayers = hasOwnLayers ? layers! : s_engineDefaultSyntheticLayers;
            var pooled = WeightTableFor(surface.Edge);
            if (CellLayerWeightTable.BuildInto(pooled, srcLayers, eastN, westN, northN, southN))
            {
                table = pooled;
            }
        }

        return table;
    }

    private static CellLayerWeightTable WeightTableFor(int edge)
    {
        var tables = t_weightTables ??= new Dictionary<int, CellLayerWeightTable>();
        if (!tables.TryGetValue(edge, out var table))
        {
            table = new CellLayerWeightTable(edge);
            tables[edge] = table;
        }

        return table;
    }

    /// <summary>
    ///     The hill-shade DIAGNOSTIC: multiplies the tile by a Lambertian relief of the 33 analysis grid under the fixed
    ///     north-west light, eased toward <see cref="HillshadeMultiplyFloor" />, sampled bilinearly. An analysis aid
    ///     (the Slope layer's shading), not the game's light; the tile was drawn unlit for it.
    /// </summary>
    private static void ApplyHillshadeDiagnostic(
        byte[] rgba, int pixelsPerCell, TerrainShadingOptions shading,
        CellRecord cell, WorldRenderCache? cache,
        IReadOnlyDictionary<(int gx, int gy), CellRecord>? cellByGrid)
    {
        var terrain = cache?.GetTerrain(cell) ?? DecodedTerrainCell.Decode(cell);
        if (!terrain.HasTerrain || pixelsPerCell < 2)
        {
            return;
        }

        var shadeGray = WorldMapLayerRenderer.ComputeCellHillshadeGray(
            cell, terrain, cellByGrid, cache, shading.LightDir, shading.ZScale);

        var pixelToVertex = (float)(HmGridSize - 1) / (pixelsPerCell - 1);
        for (var py = 0; py < pixelsPerCell; py++)
        {
            var vyFloat = py * pixelToVertex;
            var vy0 = Math.Min((int)vyFloat, HmGridSize - 2);
            var fy = vyFloat - vy0;
            for (var px = 0; px < pixelsPerCell; px++)
            {
                var vxFloat = px * pixelToVertex;
                var vx0 = Math.Min((int)vxFloat, HmGridSize - 2);
                var fx = vxFloat - vx0;
                var m = HillshadeMultiplyFloor
                        + (1f - HillshadeMultiplyFloor) * BilinearGray(shadeGray, vx0, vy0, fx, fy);
                var dst = (py * pixelsPerCell + px) * 4;
                rgba[dst] = (byte)(rgba[dst] * m);
                rgba[dst + 1] = (byte)(rgba[dst + 1] * m);
                rgba[dst + 2] = (byte)(rgba[dst + 2] * m);
            }
        }
    }

    /// <summary>Bilinearly samples the image-order gray grid at (vx0+fx, vy0+fy), returning 0..1.</summary>
    private static float BilinearGray(byte[] gray, int vx0, int vy0, float fx, float fy)
    {
        var g00 = gray[vy0 * HmGridSize + vx0];
        var g10 = gray[vy0 * HmGridSize + vx0 + 1];
        var g01 = gray[(vy0 + 1) * HmGridSize + vx0];
        var g11 = gray[(vy0 + 1) * HmGridSize + vx0 + 1];
        return (g00 * (1f - fx) * (1f - fy) + g10 * fx * (1f - fy)
                                            + g01 * (1f - fx) * fy + g11 * fx * fy) / 255f;
    }

    private static IReadOnlyList<LandTextureLayer>? NeighborLayers(
        IReadOnlyDictionary<(int gx, int gy), CellRecord> index, int gx, int gy)
    {
        // Cell absent from the grid (e.g. worldspace edge) → no contribution: this cell's
        // edge keeps its own BTXT, matching the fact that nothing is drawn beyond the
        // worldspace boundary.
        if (!index.TryGetValue((gx, gy), out var neighbor))
        {
            return null;
        }

        // Cell present but with no layers → contribute the engine-default sentinel, the texture that neighbor is
        // painted with, so this cell's edge blends toward it instead of meeting it at a hard line.
        var layers = neighbor.LandVisualData?.TextureLayers;
        return layers is { Count: > 0 } ? layers : s_engineDefaultSyntheticLayers;
    }

    /// <summary>
    ///     "Real" = a neighbor that actually has authored LAND texture layers, NOT the
    ///     synthetic engine-default stand-in that <see cref="NeighborLayers" /> returns for
    ///     no-layer cells. Distinguishes "this cell has a real neighbor to blend toward"
    ///     (worth building a table) from "this cell and its neighbors are all engine-default"
    ///     (no table: every sample draws the engine default).
    /// </summary>
    private static bool IsRealLayerList(IReadOnlyList<LandTextureLayer>? layers)
        => layers is { Count: > 0 } && !ReferenceEquals(layers, s_engineDefaultSyntheticLayers);

    /// <summary>
    ///     The blended albedo at one sample: the drawn triangle's three vertices' layer weights from the cell's table
    ///     (<see cref="DrawnGroundSampling.AccumulateLayerWeights" />), each texture sampled once and the sum divided by
    ///     the total weight, as terrain_textured.frag.hlsl does; with no weight there (no table, or empty vertices) the
    ///     engine-default land texture, as that shader's zero-weight branch draws. A texture that does not resolve leaves
    ///     the sample missing (no stand-in colour).
    /// </summary>
    private readonly struct BlendedAlbedo : IDrawnGroundAlbedo
    {
        private readonly LayerWeight[] _combined;
        private readonly FalloutLandQuadrantWeights? _quadrants;
        private readonly LandscapeTexturePalette _palette;
        private readonly DrawnTerrainSurface _surface;
        private readonly CellLayerWeightTable? _table;

        internal BlendedAlbedo(CellLayerWeightTable? table, FalloutLandQuadrantWeights? quadrants,
            DrawnTerrainSurface surface, LandscapeTexturePalette palette)
        {
            _table = table;
            _quadrants = quadrants;
            _surface = surface;
            _palette = palette;
            // Up to 4 BTXTs and 12 ATXTs meet at the cell centre. A per-cell managed array, not stackalloc: crash dumps
            // of the GUI texture-mode switch put workers inside the old stackalloc accumulation with an
            // ExecutionEngineException.
            _combined = new LayerWeight[16];
        }

        internal (float OriginX, float OriginY, float UnitsPerSample)? StarfieldGrid { get; init; }

        public bool TryAlbedo(float localX, float localY, float tileU, float tileV, int mipLevel, out Vector3 albedo,
            out uint? unresolvedFormId)
        {
            albedo = Vector3.Zero;
            unresolvedFormId = null;
            if (!_surface.TryLocate(localX, localY, out var i0, out var i1, out var i2,
                    out var b0, out var b1, out var b2))
            {
                return false;
            }

            var count = 0;
            if (_quadrants is not null)
            {
                count = _quadrants.Accumulate(i0, i1, i2, b0, b1, b2, _combined);
            }
            else if (_table is not null)
            {
                count = DrawnGroundSampling.AccumulateLayerWeights(_table, _surface, i0, i1, i2, b0, b1, b2, _combined);
            }

            if (count == 0)
            {
                if (SampleLayer(_palette, CellLayerWeightTable.EngineDefaultSentinelFormId, tileU, tileV, mipLevel)
                    is not { } fallback)
                {
                    unresolvedFormId = CellLayerWeightTable.EngineDefaultSentinelFormId;
                    return false;
                }

                albedo = ToVector(fallback);
                return true;
            }

            var sum = Vector3.Zero;
            var total = 0f;
            for (var i = 0; i < count; i++)
            {
                var entry = _combined[i];
                var sample = StarfieldGrid is { } grid && entry.FormId != CellLayerWeightTable.EngineDefaultSentinelFormId
                    ? _palette.SampleStarfieldGround(entry.FormId, grid.OriginX + localX,
                        grid.OriginY + localY, grid.UnitsPerSample)
                    : SampleLayer(_palette, entry.FormId, tileU, tileV, mipLevel);
                if (sample is not { } color)
                {
                    unresolvedFormId = entry.FormId;
                    return false;
                }

                sum += ToVector(color) * entry.Weight;
                total += entry.Weight;
            }

            albedo = sum / total;
            return true;
        }
    }
}
