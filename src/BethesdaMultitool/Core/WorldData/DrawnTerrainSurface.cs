using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Esm.Land;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>Where a <see cref="DrawnTerrainSurface" /> reads its heights.</summary>
internal enum DrawnTerrainHeightSource
{
    /// <summary>
    ///     The 33-vertex VHGT games (Oblivion, Fallout 3, New Vegas, Skyrim, Fallout 4, runtime terrain): the analysis
    ///     grid, which is their native grid (<see cref="DecodedTerrainCell" />), shared, not copied.
    /// </summary>
    AnalysisGrid,

    /// <summary>
    ///     A native grid larger than 33 that the record keeps resident: Morrowind's 65, or a BTD grid loaded eagerly
    ///     (a worldspace small enough for <c>BtdTerrainInjector</c> to skip the lazy route). Read in place, not copied.
    /// </summary>
    ResidentNativeGrid,

    /// <summary>
    ///     The Fallout 76 and Starfield BTD grid (129) behind <c>LandHeightmap.ExactHeightsProvider</c>: fetched from the
    ///     provider on every call and never kept, since callers may not hold its array across frames.
    /// </summary>
    OnDemandNativeGrid
}

/// <summary>What <see cref="DrawnTerrainSurface.TryNormalAt" /> returns.</summary>
internal enum DrawnTerrainNormalSource
{
    /// <summary>The record's VNML vertex normals, interpolated over the drawn triangle and renormalised.</summary>
    StoredVertexNormals,

    /// <summary>
    ///     No stored normals at the drawn grid's size: the 3D view's mesh normals (<c>TerrainMeshBuilder.ComputeNormal</c>,
    ///     central differences of the drawn heights at each vertex, one-sided at the cell's edges), interpolated over the
    ///     drawn triangle and renormalised. The engine's own normals there are not read.
    /// </summary>
    HeightDerivedVertexNormals
}

/// <summary>
///     The ground one exterior cell draws, at the native resolution of the game's own grid, for the 2D map's
///     game-look layers: heights, vertex colours and normals sampled on the triangle the game draws
///     (<c>TerrainSurfaceTopology.TryLocateTriangle</c>), and the quadrants it hides. Local coordinates are world
///     units from the cell's south-west corner, x east and y north. It keeps only references the cell or the render
///     cache already holds, never a grid of its own: the
///     analysis grid's array for the 33-vertex games, the record's resident array for Morrowind, and for the BTD games
///     only the record's <see cref="LandHeightmap" />, asked for its grid on each call (<see cref="TryGetHeights" />).
///     Cross-platform, so the CLI preview can draw what the GUI draws.
/// </summary>
internal sealed class DrawnTerrainSurface
{
    private readonly float[]? _analysisHeights;
    private readonly LandHeightmap? _nativeHeights;
    private readonly byte[]? _vertexColors;
    private readonly byte[]? _vertexNormals;

    private DrawnTerrainSurface(int edge, float cellWorldSize, BethesdaGame game,
        DrawnTerrainHeightSource heightSource, float[]? analysisHeights, LandHeightmap? nativeHeights,
        LandVisualData? visual, byte hiddenQuadrants)
    {
        Edge = edge;
        CellWorldSize = cellWorldSize;
        Spacing = cellWorldSize / (edge - 1);
        Topology = TerrainSurfaceTopology.ForGame(game);
        UnitsPerTextureRepeat = cellWorldSize / TerrainTextureTiling.RepeatsPerCell(game);
        HeightSource = heightSource;
        HiddenQuadrants = hiddenQuadrants;
        _analysisHeights = analysisHeights;
        _nativeHeights = nativeHeights;

        // Per-vertex data counts only at the drawn grid's own size (VCLR and VNML are Edge x Edge x 3 bytes).
        var perVertexBytes = edge * edge * 3;
        _vertexColors = visual?.VertexColors is { } colors && colors.Length == perVertexBytes ? colors : null;
        _vertexNormals = visual?.VertexNormals is { } normals && normals.Length == perVertexBytes ? normals : null;
    }

    /// <summary>Vertices along one edge of the drawn grid: 33 (VHGT), 65 (Morrowind) or 129 (BTD).</summary>
    internal int Edge { get; }

    /// <summary>World units between neighbouring vertices: <see cref="CellWorldSize" /> / (<see cref="Edge" /> - 1).</summary>
    internal float Spacing { get; }

    /// <summary>World-space length of one repeat of a ground texture in this cell.</summary>
    internal float UnitsPerTextureRepeat { get; }

    /// <summary>
    ///     The triangle split the game draws its squares with (<see cref="TerrainSurfaceTopology.ForGame" />): read for
    ///     Morrowind, Oblivion, Fallout 3, New Vegas and Skyrim; Fallout 4, Fallout 76 and Starfield keep the legacy
    ///     diagonal BMT's 3D view draws, their own split not read.
    /// </summary>
    internal TerrainTriangleTopology Topology { get; }

    /// <summary>The cell's width in world units (4096; Morrowind 8192; Starfield 100).</summary>
    internal float CellWorldSize { get; }

    /// <summary>Where the heights come from.</summary>
    internal DrawnTerrainHeightSource HeightSource { get; }

    /// <summary>The cell's hidden-quadrant mask as the analysis grid decoded it (<see cref="LandQuadrants" />).</summary>
    internal byte HiddenQuadrants { get; }

    /// <summary>Whether the record carries vertex colours at <see cref="Edge" /> (VCLR; BTD cells carry none).</summary>
    internal bool HasVertexColors => _vertexColors is not null;

    /// <summary>Which normal <see cref="TryNormalAt" /> returns.</summary>
    internal DrawnTerrainNormalSource NormalSource => _vertexNormals is null
        ? DrawnTerrainNormalSource.HeightDerivedVertexNormals
        : DrawnTerrainNormalSource.StoredVertexNormals;

    /// <summary>
    ///     The surface <paramref name="cell" /> draws, or null when it draws no terrain (<paramref name="analysisGrid" />
    ///     has none) or <paramref name="cellWorldSize" /> is not a positive size. The heights follow what the record
    ///     holds, which is what each game stores: a BTD provider (Fallout 76, Starfield) is read on demand at
    ///     <see cref="BtdTerrainInjector.HeightGridSize" />; a resident grid larger than the analysis grid (Morrowind's
    ///     65) is read in place; anything else (the VHGT games' 33) is the analysis grid itself.
    /// </summary>
    internal static DrawnTerrainSurface? Create(CellRecord cell, DecodedTerrainCell analysisGrid, BethesdaGame game,
        float cellWorldSize)
    {
        ArgumentNullException.ThrowIfNull(cell);
        ArgumentNullException.ThrowIfNull(analysisGrid);
        if (!analysisGrid.HasTerrain || !float.IsFinite(cellWorldSize) || cellWorldSize <= 0f)
        {
            return null;
        }

        var hidden = analysisGrid.HiddenQuadrants;
        if (cell.Heightmap is { } heightmap)
        {
            if (heightmap.ExactHeightsProvider is not null)
            {
                // LOD0: 128 samples a cell edge plus the neighbour's shared edge (BtdTerrainInjector). The BTD cell
                // stores no vertex colours or normals.
                return new DrawnTerrainSurface(BtdTerrainInjector.HeightGridSize, cellWorldSize, game,
                    DrawnTerrainHeightSource.OnDemandNativeGrid, null, heightmap, null, hidden);
            }

            // Morrowind.exe builds each 512-unit square's mesh from the 65-vertex grid at 128 units (0x412bf0;
            // morrowind-engine.md, "Morrowind land texture blending").
            if (heightmap.ExactHeights is { } resident && resident.GetLength(0) > DecodedTerrainCell.GridSize &&
                resident.GetLength(0) == resident.GetLength(1))
            {
                return new DrawnTerrainSurface(resident.GetLength(0), cellWorldSize, game,
                    DrawnTerrainHeightSource.ResidentNativeGrid, null, heightmap, cell.LandVisualData, hidden);
            }
        }

        return new DrawnTerrainSurface(DecodedTerrainCell.GridSize, cellWorldSize, game,
            DrawnTerrainHeightSource.AnalysisGrid, analysisGrid.Heights, null, cell.LandVisualData, hidden);
    }

    /// <summary>
    ///     <see cref="Create(CellRecord, DecodedTerrainCell, BethesdaGame, float)" /> with the cache's analysis grid and
    ///     game (<see cref="WorldRenderCache.Game" />, set where <c>WorldViewData.RenderCache</c> is read), and the
    ///     cell's own width, else the game's (<see cref="GameProfiles.CellWorldSizeOrDefault" />).
    /// </summary>
    internal static DrawnTerrainSurface? Create(CellRecord cell, WorldRenderCache cache)
    {
        ArgumentNullException.ThrowIfNull(cell);
        ArgumentNullException.ThrowIfNull(cache);
        var cellWorldSize = cell.CellWorldSize > 0f
            ? cell.CellWorldSize
            : GameProfiles.CellWorldSizeOrDefault(cache.Game);
        return Create(cell, cache.GetTerrain(cell), cache.Game, cellWorldSize);
    }

    /// <summary>
    ///     The heights for the length of one call (a tile): the analysis grid's or the record's array in place, the BTD
    ///     grid fetched from its provider now. False when the record no longer gives a grid of <see cref="Edge" />.
    /// </summary>
    internal bool TryGetHeights(out DrawnTerrainHeights heights)
    {
        if (_analysisHeights is { } analysis)
        {
            heights = new DrawnTerrainHeights(this, analysis);
            return true;
        }

        if (_nativeHeights?.ExactHeights is { } grid && grid.GetLength(0) == Edge && grid.GetLength(1) == Edge)
        {
            heights = new DrawnTerrainHeights(this, Flatten(grid));
            return true;
        }

        heights = default;
        return false;
    }

    /// <summary>
    ///     The drawn plane's height at a local point. Fetches the heights for this one sample: a caller sampling many
    ///     points takes <see cref="TryGetHeights" /> once and samples through it.
    /// </summary>
    internal bool TryHeightAt(float localX, float localY, out float z)
    {
        z = 0f;
        return TryGetHeights(out var heights) && heights.TryHeightAt(localX, localY, out z);
    }

    /// <summary>
    ///     The vertex colour at a local point, 0 to 1 per channel: the record's VCLR bytes over 255, interpolated with the
    ///     drawn triangle's weights, as the 3D view hands the same bytes to its terrain vertices
    ///     (<c>TerrainMeshBuilder.ReadVertexColor</c>) for the rasteriser to interpolate over that triangle. False
    ///     without VCLR at <see cref="Edge" /> (65 for Morrowind; BTD cells have none).
    /// </summary>
    internal bool TryVertexColorAt(float localX, float localY, out Vector3 rgb01)
    {
        rgb01 = Vector3.Zero;
        if (_vertexColors is not { } colors ||
            !TryLocate(localX, localY, out var i0, out var i1, out var i2, out var b0, out var b1, out var b2))
        {
            return false;
        }

        rgb01 = (ColorAt(colors, i0) * b0 + ColorAt(colors, i1) * b1 + ColorAt(colors, i2) * b2) / 255f;
        return true;
    }

    /// <summary>
    ///     The ground normal at a local point, +Z up. With VNML at <see cref="Edge" />
    ///     (<see cref="DrawnTerrainNormalSource.StoredVertexNormals" />) the record's normals, decoded as the 3D mesh
    ///     decodes them (<c>TerrainMeshBuilder.ReadVertexNormal</c>), interpolated with the drawn triangle's weights and
    ///     renormalised; how each engine's land shader treats the interpolated normal is not read. Without VNML
    ///     (<see cref="DrawnTerrainNormalSource.HeightDerivedVertexNormals" />: Morrowind, whose VNML Morrowind.exe reads
    ///     under LAND DATA bit 0x01 (0x4caf40) but BMT does not parse, and the BTD games) the normals the 3D view's mesh
    ///     takes from the heights, interpolated the same way; what each engine lights such ground with is not read.
    /// </summary>
    internal bool TryNormalAt(float localX, float localY, out Vector3 normal)
    {
        if (_vertexNormals is not null)
        {
            return TryStoredNormalAt(localX, localY, out normal);
        }

        normal = Vector3.UnitZ;
        return TryGetHeights(out var heights) && heights.TryNormalAt(localX, localY, out normal);
    }

    /// <summary>
    ///     The drawn triangle under a local point and the point's weights on it, at <see cref="Edge" />: indices row-major
    ///     from the south-west corner (row 0 the south edge), weights summing to 1, for any per-vertex value, a layer
    ///     weight table included (<see cref="NorthOriginIndex" />). False outside the cell.
    /// </summary>
    internal bool TryLocate(float localX, float localY, out int i0, out int i1, out int i2,
        out float b0, out float b1, out float b2)
    {
        return TerrainSurfaceTopology.TryLocateTriangle(Edge, localX, localY, Spacing, Topology,
            out i0, out i1, out i2, out b0, out b1, out b2);
    }

    /// <summary>
    ///     The index of the same vertex counted from the north-west corner, row 0 the north edge, as
    ///     <c>CellLayerWeightTable</c> stores its vertices: row <see cref="Edge" /> - 1 - r. The triangle and its parity
    ///     stay those <see cref="TryLocate" /> chose on the south-origin rows (Edge - 2 is odd for 33, 65 and 129, so
    ///     parity taken on north-origin rows would flip every diagonal).
    /// </summary>
    internal int NorthOriginIndex(int southOriginIndex)
    {
        var row = southOriginIndex / Edge;
        var column = southOriginIndex - row * Edge;
        return (Edge - 1 - row) * Edge + column;
    }

    /// <summary>
    ///     Whether the point lies in no drawn quadrant: Attach3D culls quadrant q by bit q of the mask
    ///     (<see cref="LandQuadrants" />, read in New Vegas, Fallout 3 and Skyrim). The middle lines belong to both
    ///     halves, as the vertices there do (<see cref="LandQuadrants.IsVertexHidden" />); a point outside the cell takes
    ///     the nearest quadrant.
    /// </summary>
    internal bool IsHidden(float localX, float localY)
    {
        if ((HiddenQuadrants & LandQuadrants.All) == 0)
        {
            return false;
        }

        var half = CellWorldSize * 0.5f;
        var west = localX <= half;
        var east = localX >= half;
        var south = localY <= half;
        var north = localY >= half;
        var drawn = (south && west && !LandQuadrants.IsHidden(HiddenQuadrants, 0)) ||
                    (south && east && !LandQuadrants.IsHidden(HiddenQuadrants, 1)) ||
                    (north && west && !LandQuadrants.IsHidden(HiddenQuadrants, 2)) ||
                    (north && east && !LandQuadrants.IsHidden(HiddenQuadrants, 3));
        return !drawn;
    }

    private bool TryStoredNormalAt(float localX, float localY, out Vector3 normal)
    {
        normal = Vector3.UnitZ;
        if (_vertexNormals is not { } normals ||
            !TryLocate(localX, localY, out var i0, out var i1, out var i2, out var b0, out var b1, out var b2))
        {
            return false;
        }

        var sum = TerrainMeshBuilder.ReadVertexNormal(normals, i0) * b0 +
                  TerrainMeshBuilder.ReadVertexNormal(normals, i1) * b1 +
                  TerrainMeshBuilder.ReadVertexNormal(normals, i2) * b2;
        var lengthSquared = sum.LengthSquared();
        if (!float.IsFinite(lengthSquared) || lengthSquared <= 1e-12f)
        {
            return false;
        }

        normal = sum / MathF.Sqrt(lengthSquared);
        return true;
    }

    private static Vector3 ColorAt(byte[] colors, int vertex)
    {
        var offset = vertex * 3;
        return new Vector3(colors[offset], colors[offset + 1], colors[offset + 2]);
    }

    /// <summary>
    ///     The grid as one span over the record's own array: a float[,] is a single row-major block ([row, column]), so
    ///     nothing is copied.
    /// </summary>
    private static ReadOnlySpan<float> Flatten(float[,] grid)
    {
        return MemoryMarshal.CreateReadOnlySpan(
            ref Unsafe.As<byte, float>(ref MemoryMarshal.GetArrayDataReference(grid)), grid.Length);
    }
}
