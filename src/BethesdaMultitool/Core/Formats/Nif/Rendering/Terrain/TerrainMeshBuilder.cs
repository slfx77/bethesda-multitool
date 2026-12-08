using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;

/// <summary>
///     Converts a single <see cref="CellRecord" />'s heightmap into the
///     <see cref="TerrainVertex" /> layout used by the rest of the GPU pipeline.
///     Pure CPU; no graphics-API dependency, so the path can be exercised by ordinary unit tests
///     on the cross-platform TFM.
///     <para>
///         Data source preference: ESM <see cref="CellRecord.Heightmap" /> first, with
///         <see cref="CellRecord.RuntimeTerrainMesh" /> (converted via
///         <c>RuntimeTerrainMesh.ToLandHeightmap</c>) as a fallback for DMP-only loads.
///         Returns <c>null</c> / <c>false</c> when neither source is present or the cell
///         has no grid coordinates.
///     </para>
///     <para>
///         The LAND grid resolution is <b>not</b> fixed at 33×33. Fallout/Oblivion/Skyrim use
///         33×33 over a 4096-unit cell; Morrowind uses 65×65 over an 8192-unit cell. The grid
///         size <c>N</c> is derived from the ESM heightmap's array dimensions
///         (<see cref="LandHeightmap.ExactHeights" />) so each game's terrain renders at its
///         native resolution. The const <see cref="VertexCount" /> / <see cref="IndexCount" />
///         and the no-arg <see cref="BuildSharedIndexBufferData()" /> remain the 33×33 defaults
///         (runtime DMP terrain is always 33×33); the <c>int gridSize</c> overloads serve the
///         variable-resolution path.
///     </para>
///     <para>
///         Hot-path callers (<c>TerrainRenderer</c>) should use <see cref="TryBuild" />
///         with scratch arrays they reuse across cells — per-cell allocation here would produce
///         tens of MB/sec of garbage during a fill and trigger Gen 2 collections roughly every
///         second. The narrowing of the vertex to <see cref="TerrainVertex" /> cut that pressure by
///         a further 3.6× (a 33-grid cell's vertex block went from ~77 KB to ~21 KB), but the
///         scratch-array discipline is what keeps it off the heap at all.
///     </para>
/// </summary>
internal static class TerrainMeshBuilder
{
    /// <summary>
    ///     33×33 grid (1089 vertices) per cell. Mirrors <see cref="TerrainConstants.LandGridSize" />.
    ///     This is the default for Fallout/Oblivion/Skyrim and the runtime DMP path; Morrowind is 65×65.
    ///     (Named for the size rather than "Grid" so it cannot be confused with — or shadowed by —
    ///     <see cref="TerrainCellGrid" />, which is a cell's actual layout.)
    /// </summary>
    private const int DefaultGridSize = TerrainConstants.LandGridSize;

    private const int LastIndex = DefaultGridSize - 1;

    /// <summary>Vertex count for one 33×33 cell mesh: 33×33 = 1089 (the default-grid value).</summary>
    public const int VertexCount = DefaultGridSize * DefaultGridSize;

    /// <summary>Index count for one 33×33 cell mesh: 32×32 quads × 6 indices = 6144 (default grid).</summary>
    public const int IndexCount = LastIndex * LastIndex * 6;

    /// <summary>
    ///     Indices per quadrant for the default 33×33 grid: 16×16 quads × 6 indices = 1536. The full
    ///     index buffer is laid out as four contiguous quadrant ranges. Quadrant order matches the LAND
    ///     BTXT/ATXT <c>Quadrant</c> byte: <c>0 = bottom-left (SW)</c>, <c>1 = bottom-right (SE)</c>,
    ///     <c>2 = top-left (NW)</c>, <c>3 = top-right (NE)</c>.
    /// </summary>
    public const int IndicesPerQuadrant = 16 * 16 * 6;

    /// <summary>Spacing between adjacent grid vertices in world units for the default grid (4096 / 32 = 128).</summary>
    private const float VertexSpacing = TerrainConstants.LandVertexSpacing;

    /// <summary>
    ///     The vertex colour of a LAND without <c>VCLR</c>, (1, 1, 1, 0) packed: TESObjectLAND::CreateLandscape's template
    ///     colour, to which InitLandscape also rewrites every colour of a LAND whose DATA lacks the VCLR bit (Fallout 3 and
    ///     New Vegas FO3NV-A4, Skyrim SK-A4-colors, Oblivion OB-A3; read and emulated, independently verified). A VCLR
    ///     colour packs alpha 255, as the loaders store (r, g, b) / 255 with alpha 1.0, so the alpha tells the two apart.
    ///     What the engine's land shader does with that alpha is unread; BMT's terrain shaders read RGB only, so no pixel
    ///     changes. Other games' value is unread too and takes the same form. Internal so another terrain mesh
    ///     without vertex colors can write the same value.
    /// </summary>
    internal const uint UntintedWithoutVclr = 0x00FFFFFF;

    /// <summary>Vertex count for an <paramref name="gridSize" />×<paramref name="gridSize" /> cell mesh.</summary>
    public static int VertexCountFor(int gridSize)
    {
        return gridSize * gridSize;
    }

    /// <summary>
    ///     Vertex count for a <paramref name="gridSize" /> cell drawn with <paramref name="topology" />: the grid, or
    ///     Morrowind's repeated square-edge vertices (<see cref="MorrowindLandSquareMesh" />).
    /// </summary>
    internal static int VertexCountFor(int gridSize, TerrainTriangleTopology topology)
    {
        if (FalloutLandQuadrantMesh.Applies(gridSize, topology)) return FalloutLandQuadrantMesh.VertexCount;
        return UsesTextureSquares(gridSize, topology)
            ? MorrowindLandSquareMesh.VertexCountFor(gridSize)
            : VertexCountFor(gridSize);
    }

    /// <summary>
    ///     Whether a <paramref name="gridSize" /> cell drawn with <paramref name="topology" /> is built square by square
    ///     (Morrowind's topology on a grid of whole texture squares).
    /// </summary>
    internal static bool UsesTextureSquares(int gridSize, TerrainTriangleTopology topology)
    {
        return topology == TerrainTriangleTopology.MorrowindTextureSquares && MorrowindLandSquareMesh.Supports(gridSize);
    }

    /// <summary>
    ///     Index count for an <paramref name="gridSize" />×<paramref name="gridSize" /> cell mesh. The same for the
    ///     square-by-square layout: it draws the same two triangles per quad.
    /// </summary>
    public static int IndexCountFor(int gridSize)
    {
        return (gridSize - 1) * (gridSize - 1) * 6;
    }

    /// <summary>
    ///     The LAND grid resolution (vertices per edge) this cell's terrain will build at: the ESM
    ///     heightmap's array edge length when present (33 for Fallout-family, 65 for Morrowind), else
    ///     the default 33. Callers that pre-size shared GPU buffers (the terrain renderer's index
    ///     buffer + scratch) read this once per worldspace.
    /// </summary>
    public static int ResolveGridSize(CellRecord cell)
    {
        return cell.Heightmap?.ExactHeights?.GetLength(0) ?? DefaultGridSize;
    }

    /// <summary>
    ///     Allocates fresh vertex + index arrays and builds the mesh into them. Convenient for
    ///     tests and one-off use; the renderer hot path should call <see cref="TryBuild" />
    ///     with pre-allocated scratch arrays.
    /// </summary>
    public static TerrainMesh? Build(CellRecord cell)
    {
        var n = ResolveGridSize(cell);
        var vertices = new TerrainVertex[VertexCountFor(n)];
        var indices = new ushort[IndexCountFor(n)];
        return TryBuild(cell, vertices, indices, out var grid) ? new TerrainMesh(vertices, indices, grid) : null;
    }

    /// <summary>
    ///     Builds the invariant index buffer for a 33×33 LAND cell mesh (the default grid). Renderers
    ///     should upload this once and reuse it across all cells of the same grid size.
    /// </summary>
    public static ushort[] BuildSharedIndexBufferData()
    {
        return BuildSharedIndexBufferData(DefaultGridSize);
    }

    /// <summary>
    ///     Builds the invariant index buffer for an <paramref name="gridSize" />×<paramref name="gridSize" />
    ///     LAND cell mesh. All cells of one worldspace share a single grid size, so this is built once
    ///     per worldspace load and reused across every cell.
    /// </summary>
    public static ushort[] BuildSharedIndexBufferData(int gridSize)
    {
        return BuildSharedIndexBufferData(gridSize, TerrainTriangleTopology.FixedSouthEastNorthWest);
    }

    /// <summary>
    ///     Builds the invariant index buffer for a LAND cell using the requested engine-family
    ///     triangle topology. The public/default overload remains the legacy fixed-diagonal path.
    /// </summary>
    internal static ushort[] BuildSharedIndexBufferData(
        int gridSize,
        TerrainTriangleTopology topology)
    {
        var indices = new ushort[IndexCountFor(gridSize)];
        if (UsesTextureSquares(gridSize, topology))
        {
            MorrowindLandSquareMesh.FillIndices(indices, gridSize, topology);
        }
        else
        {
            FillIndices(indices, gridSize, topology);
        }

        return indices;
    }

    /// <summary>
    ///     Builds the mesh into caller-provided buffers. Returns <c>true</c> on success. The buffers
    ///     must be at least <see cref="VertexCountFor" /> / <see cref="IndexCountFor" /> long for the
    ///     cell's grid size (33×33 for Fallout-family, 65×65 for Morrowind).
    /// </summary>
    public static bool TryBuild(
        CellRecord cell, Span<TerrainVertex> vertices, Span<ushort> indices, out TerrainCellGrid grid)
    {
        if (!TryBuildVertices(cell, vertices, null, out grid)) return false;
        FillIndices(indices, ResolveGridSize(cell));
        return true;
    }

    /// <summary>
    ///     Builds only the per-cell vertex data into a caller-provided buffer. The index buffer
    ///     is cell-invariant per grid size; hot-path renderers should use
    ///     <see cref="BuildSharedIndexBufferData(int)" /> once and call this method for each uploaded cell.
    /// </summary>
    public static bool TryBuildVertices(CellRecord cell, Span<TerrainVertex> vertices, out TerrainCellGrid grid)
    {
        return TryBuildVertices(cell, vertices, null, out grid);
    }

    /// <summary>
    ///     Builds the per-cell terrain vertices into <paramref name="vertices" />, optionally pulling decoded
    ///     heightmap/blend data from <paramref name="cache" />. Returns false when the cell has no grid coordinates.
    ///     <para>
    ///         <paramref name="grid" /> reports the layout the heights were written against. The
    ///         renderer must carry it to the draw call rather than re-deriving it: the vertices hold
    ///         no X or Y, so this is the only thing that says where the cell is, and a second copy of
    ///         the cell-size fallback rule at the draw site is how the geometry and the renderer
    ///         drift apart.
    ///     </para>
    /// </summary>
    public static bool TryBuildVertices(
        CellRecord cell,
        Span<TerrainVertex> vertices,
        WorldRenderCache? cache,
        out TerrainCellGrid grid)
    {
        return TryBuildGridVertices(cell, vertices, cache, out grid);
    }

    /// <summary>
    ///     Builds the cell's vertices for <paramref name="topology" />: the grid as
    ///     <see cref="TryBuildVertices(CellRecord, Span{TerrainVertex}, WorldRenderCache?, out TerrainCellGrid)" />
    ///     does, then, for Morrowind's texture squares, each square's 25 vertices out of it
    ///     (<see cref="MorrowindLandSquareMesh.ExpandVertices" />), with the layout recorded on
    ///     <paramref name="grid" />. <paramref name="vertices" /> must hold <see cref="VertexCountFor(int, TerrainTriangleTopology)" />.
    /// </summary>
    internal static bool TryBuildVertices(
        CellRecord cell,
        Span<TerrainVertex> vertices,
        WorldRenderCache? cache,
        TerrainTriangleTopology topology,
        out TerrainCellGrid grid)
    {
        var gridSize = ResolveGridSize(cell);
        var fallout = FalloutLandQuadrantMesh.Applies(gridSize, topology);
        if (!fallout && !UsesTextureSquares(gridSize, topology))
        {
            return TryBuildGridVertices(cell, vertices, cache, out grid);
        }

        var gridVertices = System.Buffers.ArrayPool<TerrainVertex>.Shared.Rent(VertexCountFor(gridSize));
        try
        {
            if (!TryBuildGridVertices(cell, gridVertices, cache, out grid))
            {
                return false;
            }

            if (fallout)
            {
                FalloutLandQuadrantMesh.ExpandVertices(gridVertices, vertices);
                grid = grid with { FalloutQuadrants = true };
            }
            else
            {
                MorrowindLandSquareMesh.ExpandVertices(gridVertices, grid.GridSize, vertices);
                grid = grid with { TextureSquares = true };
            }
            return true;
        }
        finally
        {
            System.Buffers.ArrayPool<TerrainVertex>.Shared.Return(gridVertices);
        }
    }

    private static bool TryBuildGridVertices(
        CellRecord cell,
        Span<TerrainVertex> vertices,
        WorldRenderCache? cache,
        out TerrainCellGrid grid)
    {
        grid = default;
        if (cell.GridX is not int gx || cell.GridY is not int gy) return false;

        // Most games use the engine-default 4096-unit cell; Morrowind exterior cells are 8192. The
        // origin tracks the cell's absolute world coordinates (matching its placed objects), and the
        // vertex spacing scales with both the cell size and the grid resolution.
        var cellSize = cell.CellWorldSize > 0f ? cell.CellWorldSize : TerrainConstants.LandCellWorldSize;
        var originX = gx * cellSize;
        var originY = gy * cellSize;

        // The shared WorldRenderCache decodes terrain to a flat 33×33 grid (it also feeds the 2D map),
        // so it can only serve cells whose native grid IS 33×33 (Fallout/Oblivion/Skyrim + runtime
        // DMP). Morrowind's native 65×65 LAND bypasses the cache and builds from the float[,] heights
        // directly, so the 3D viewer renders it at full resolution instead of the cache's downsample.
        if (ResolveGridSize(cell) == DefaultGridSize)
        {
            var terrain = cache?.GetTerrain(cell);
            if (terrain is not null)
            {
                if (vertices.Length < VertexCount)
                    throw new ArgumentException($"Vertex span must be at least {VertexCount} long.", nameof(vertices));
                if (!terrain.HasTerrain) return false;

                FillVertices(
                    terrain.Heights,
                    cell.LandVisualData?.VertexColors,
                    cell.LandVisualData?.VertexNormals,
                    vertices);
                grid = new TerrainCellGrid(originX, originY, VertexSpacing, DefaultGridSize);
                return true;
            }
        }

        var heights = ResolveHeights(cell);
        if (heights is null) return false;

        // Grid resolution is intrinsic to the heightmap data: 33×33 (Fallout-family) or 65×65 (Morrowind).
        var n = heights.GetLength(0);
        if (vertices.Length < n * n)
            throw new ArgumentException($"Vertex span must be at least {n * n} long.", nameof(vertices));

        var spacing = cellSize / (n - 1);
        FillVertices(
            heights,
            spacing,
            cell.LandVisualData?.VertexColors,
            cell.LandVisualData?.VertexNormals,
            vertices,
            n);
        grid = new TerrainCellGrid(originX, originY, spacing, n);
        return true;
    }

    private static float[,]? ResolveHeights(CellRecord cell)
    {
        if (cell.Heightmap is { } esmHeights) return esmHeights.CalculateHeights();
        var runtime = cell.RuntimeTerrainMesh?.ToLandHeightmap();
        return runtime?.CalculateHeights();
    }

    private static void FillVertices(
        float[,] heights,
        float spacing,
        byte[]? vertexColors,
        byte[]? vertexNormals,
        Span<TerrainVertex> vertices,
        int n)
    {
        var hasColors = vertexColors is { } c && c.Length >= n * n * 3;
        var hasNormals = vertexNormals is { } vn && vn.Length >= n * n * 3;

        for (var j = 0; j < n; j++)
        {
            for (var i = 0; i < n; i++)
            {
                var idx = j * n + i;
                // X/Y are deliberately not stored: TerrainCellGrid + SV_VertexID rebuild them on the
                // GPU, exactly (every intermediate is an integer-valued float).
                vertices[idx] = new TerrainVertex(
                    heights[j, i],
                    hasNormals
                        ? ReadVertexNormal(vertexNormals!, idx)
                        : ComputeNormal(heights, i, j, spacing, n),
                    hasColors ? ReadVertexColor(vertexColors!, idx) : UntintedWithoutVclr);
            }
        }
    }

    private static void FillVertices(
        float[] heights,
        byte[]? vertexColors,
        byte[]? vertexNormals,
        Span<TerrainVertex> vertices)
    {
        var hasColors = vertexColors is { Length: >= VertexCount * 3 };
        var hasNormals = vertexNormals is { Length: >= VertexCount * 3 };

        for (var j = 0; j < DefaultGridSize; j++)
        {
            for (var i = 0; i < DefaultGridSize; i++)
            {
                var idx = j * DefaultGridSize + i;
                vertices[idx] = new TerrainVertex(
                    heights[idx],
                    hasNormals
                        ? ReadVertexNormal(vertexNormals!, idx)
                        : ComputeNormal(heights, i, j),
                    hasColors ? ReadVertexColor(vertexColors!, idx) : UntintedWithoutVclr);
            }
        }
    }

    /// <summary>
    ///     The normal of grid vertex (<paramref name="i" />, <paramref name="j" />) of <paramref name="heights" />
    ///     (indexed <c>[j, i]</c>, row 0 south): central differences inside, one-sided at the grid's edges. Internal so
    ///     another terrain mesh can take the same normal (the Fallout 76 clipmap's level normals follow its form:
    ///     <c>TerrainClipmapLevelData</c>).
    /// </summary>
    internal static Vector3 ComputeNormal(float[,] heights, int i, int j, float spacing, int n)
    {
        var lastIndex = n - 1;
        // Central differences in cell-local units, falling back to forward/backward at edges.
        // dz/dx ≈ (h[i+1] - h[i-1]) / (2 * spacing); same for dz/dy. The surface normal of
        // z = f(x,y) is (-dz/dx, -dz/dy, 1) normalized — for a flat heightmap this is exactly +Z.
        var hxMinus = i > 0 ? heights[j, i - 1] : heights[j, i];
        var hxPlus = i < lastIndex ? heights[j, i + 1] : heights[j, i];
        var hyMinus = j > 0 ? heights[j - 1, i] : heights[j, i];
        var hyPlus = j < lastIndex ? heights[j + 1, i] : heights[j, i];

        // Span = 2 * spacing for interior, 1 * spacing at edges (forward/backward diff).
        var xSpan = i > 0 && i < lastIndex ? 2f * spacing : spacing;
        var ySpan = j > 0 && j < lastIndex ? 2f * spacing : spacing;

        var dx = (hxPlus - hxMinus) / xSpan;
        var dy = (hyPlus - hyMinus) / ySpan;

        var normal = new Vector3(-dx, -dy, 1f);
        var length = normal.Length();
        return length > 0 ? normal / length : Vector3.UnitZ;
    }

    private static Vector3 ComputeNormal(float[] heights, int i, int j)
    {
        var hxMinus = i > 0 ? heights[j * DefaultGridSize + i - 1] : heights[j * DefaultGridSize + i];
        var hxPlus = i < LastIndex ? heights[j * DefaultGridSize + i + 1] : heights[j * DefaultGridSize + i];
        var hyMinus = j > 0 ? heights[(j - 1) * DefaultGridSize + i] : heights[j * DefaultGridSize + i];
        var hyPlus = j < LastIndex ? heights[(j + 1) * DefaultGridSize + i] : heights[j * DefaultGridSize + i];

        var xSpan = i > 0 && i < LastIndex ? 2f * VertexSpacing : VertexSpacing;
        var ySpan = j > 0 && j < LastIndex ? 2f * VertexSpacing : VertexSpacing;

        var dx = (hxPlus - hxMinus) / xSpan;
        var dy = (hyPlus - hyMinus) / ySpan;

        var normal = new Vector3(-dx, -dy, 1f);
        var length = normal.Length();
        return length > 0 ? normal / length : Vector3.UnitZ;
    }

    /// <summary>
    ///     Straight from the three <c>VCLR</c> bytes to the packed vertex colour — no float in
    ///     between, so the value on the GPU is the value in the record.
    /// </summary>
    private static uint ReadVertexColor(byte[] colors, int vertexIndex)
    {
        var offset = vertexIndex * 3;
        return TerrainVertex.PackColor(colors[offset], colors[offset + 1], colors[offset + 2]);
    }

    /// <summary>
    ///     A <c>VNML</c> vertex normal, signed bytes over 127, normalised (+Z when degenerate). Internal so the 2D map's
    ///     drawn surface (<c>DrawnTerrainSurface</c>) reads the record's normals as the 3D mesh does.
    /// </summary>
    internal static Vector3 ReadVertexNormal(byte[] normals, int vertexIndex)
    {
        var offset = vertexIndex * 3;
        var normal = new Vector3(
            unchecked((sbyte)normals[offset]) / 127f,
            unchecked((sbyte)normals[offset + 1]) / 127f,
            unchecked((sbyte)normals[offset + 2]) / 127f);
        var lengthSquared = normal.LengthSquared();
        return lengthSquared > 1e-8f
            ? normal / MathF.Sqrt(lengthSquared)
            : Vector3.UnitZ;
    }

    private static void FillIndices(Span<ushort> indices, int n)
    {
        FillIndices(indices, n, TerrainTriangleTopology.FixedSouthEastNorthWest);
    }

    private static void FillIndices(
        Span<ushort> indices,
        int n,
        TerrainTriangleTopology topology)
    {
        // Four quadrant ranges, in order 0=SW, 1=SE, 2=NW, 3=NE. Each quadrant emits (mid×mid) quads,
        // each quad = 2 CCW triangles (mid = (n-1)/2). Vertices on the center cross (i=mid or j=mid)
        // are NOT duplicated — adjacent quadrant ranges both reference the shared vertex indices, so
        // the seam is geometrically watertight. The grouping is load-bearing: the renderer draws one range
        // per run of visible quadrants (LandQuadrants.VisibleIndexRanges), a hidden quadrant being a gap.
        var mid = (n - 1) / 2;
        var split = FalloutLandQuadrantMesh.Applies(n, topology);
        var stride = split ? FalloutLandQuadrantMesh.VertexEdge : n;
        var k = 0;
        for (var q = 0; q < 4; q++)
        {
            var iStart = (q & 1) == 0 ? 0 : mid;
            var jStart = (q & 2) == 0 ? 0 : mid;
            var first = split ? q * FalloutLandQuadrantMesh.VerticesPerQuadrant : jStart * n + iStart;
            for (var j = jStart; j < jStart + mid; j++)
            {
                for (var i = iStart; i < iStart + mid; i++)
                {
                    // Quad corners: v00 = (i, j), v10 = (i+1, j), v01 = (i, j+1), v11 = (i+1, j+1).
                    // CCW winding when viewed from +Z (matches CullMode.Back if/when we tighten it).
                    var v00 = (ushort)(first + (j - jStart) * stride + i - iStart);
                    var v10 = (ushort)(v00 + 1);
                    var v01 = (ushort)(v00 + stride);
                    var v11 = (ushort)(v01 + 1);

                    if (TerrainSurfaceTopology.UsesSouthwestNortheastDiagonal(topology, i, j))
                    {
                        indices[k++] = v00;
                        indices[k++] = v10;
                        indices[k++] = v11;
                        indices[k++] = v00;
                        indices[k++] = v11;
                        indices[k++] = v01;
                    }
                    else
                    {
                        indices[k++] = v00;
                        indices[k++] = v10;
                        indices[k++] = v01;
                        indices[k++] = v01;
                        indices[k++] = v10;
                        indices[k++] = v11;
                    }
                }
            }
        }
    }

    /// <summary>
    ///     A built terrain cell mesh: its GPU vertices, triangle index buffer, and the grid the
    ///     vertices were laid out on. The grid is not optional bookkeeping — the vertices carry only
    ///     heights, so without it nothing can say where in the world this cell sits.
    /// </summary>
    public readonly record struct TerrainMesh(TerrainVertex[] Vertices, ushort[] Indices, TerrainCellGrid Grid)
    {
        /// <summary>World position of vertex <paramref name="index" />, as the vertex shader rebuilds it.</summary>
        public Vector3 PositionOf(int index)
        {
            return Grid.PositionOf(index, Vertices[index].Height);
        }
    }
}
