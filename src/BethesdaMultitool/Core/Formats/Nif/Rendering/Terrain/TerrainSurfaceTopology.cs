using System.Numerics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;

/// <summary>
///     Triangle topology used to turn a LAND height grid into a renderable surface.
///     The legacy/default path keeps one south-east-to-north-west diagonal in every quad;
///     Fallout 3, New Vegas, Skyrim and Oblivion draw the engines' alternating checkerboard
///     (docs/formats/landscape-triangulation-20261027.md), and Morrowind draws the same checkerboard as one mesh per
///     texture square.
/// </summary>
internal enum TerrainTriangleTopology
{
    FixedSouthEastNorthWest,
    AlternatingCheckerboard,

    /// <summary>
    ///     Morrowind: the alternating checkerboard, drawn as one 5 x 5 mesh per 512-unit texture square with its own
    ///     vertices (<see cref="MorrowindLandSquareMesh" />), each square blended by <see cref="MorrowindLandTexturing" />.
    /// </summary>
    MorrowindTextureSquares,

    /// <summary>Four separately textured 17 by 17 LAND shapes sharing the alternating grid diagonals.</summary>
    FalloutLandQuadrants
}

/// <summary>
///     The square a point on an interior grid line of a LAND grid belongs to, and with it the one-unit band after the
///     line (docs/formats/landscape-triangulation-20261027.md, section 2).
/// </summary>
internal enum TerrainGridLineOwner
{
    /// <summary>
    ///     The square after the line (the floor of the coordinate): the walk (TerrainHeightSampler) and the grass
    ///     of Fallout 3 and New Vegas (SA-3 in the note's section 6). The drawn mesh and picking do not sample here.
    /// </summary>
    NextSquare,

    /// <summary>
    ///     The square before the line, as the engines' GetCoordData gives it: the index is trunc(v / 128), less one
    ///     when trunc(v) is a non-zero multiple of 128 (ev-15, confirmed in five builds), so the line and the one-unit
    ///     band after it take the previous square's triangle, extrapolated in the band. Skyrim's grass samples it
    ///     here; Oblivion's grass has its own reading of the same rule (Tes4GrassLand.LatticeIndex).
    /// </summary>
    PreviousSquare
}

/// <summary>
///     Shared terrain-triangle selection and plane sampling. Keeping mesh indices, CPU raycasts,
///     and engine-generated placements on this one policy prevents the three surfaces from
///     disagreeing inside non-planar heightfield quads.
/// </summary>
internal static class TerrainSurfaceTopology
{
    /// <summary>
    ///     The diagonal <paramref name="game" />'s engine draws every LAND square with
    ///     (docs/formats/landscape-triangulation-20261027.md); the 3D view, picking and the grass that stands on the
    ///     drawn surface take it from here.
    /// </summary>
    internal static TerrainTriangleTopology ForGame(BethesdaGame game)
    {
        return game switch
        {
            // Quadrant square (c, r), counted from the quadrant's south-west vertex, is drawn with the south-west to
            // north-east diagonal when c + r is even and the south-east to north-west one when odd. Skyrim builds one
            // 512-triangle list (InitSDM, TESV.map image 0x0050F1A6; the shipped 1.9.32 builds the same bytes;
            // Special Edition's list is identical, its drawing use not traced) that every quadrant copies. Oblivion
            // stores one 1,021-index strip (0x00B08BA8, MakeLandTriStrips 0x004BFF00) that Fallout 3 (0x01108990)
            // and New Vegas (0x0118AE90; X360 big-endian) copy byte for byte. 16 and 32 are even, so quadrant, cell
            // and world parity agree. GetCoordData's height query (Fallout 3 0x007220D0) takes the same triangle in
            // every build read.
            BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas => TerrainTriangleTopology.FalloutLandQuadrants,
            BethesdaGame.Skyrim or BethesdaGame.Oblivion =>
                TerrainTriangleTopology.AlternatingCheckerboard,
            // Morrowind.exe (Steam, SHA-256 eac72e1b…f5) builds one 25-vertex, 32-triangle NiTriShape per 512-unit
            // texture square (0x412bf0) from one shared triangle table whose quad (row r, column c) is split
            // south-west to north-east when r + c is even (DAT_007caf2c, built at 0x4ca3c0). Squares start on
            // multiples of 4, so square, cell and world parity agree.
            BethesdaGame.Morrowind => TerrainTriangleTopology.MorrowindTextureSquares,
            // Fallout 4, Fallout 76 and Starfield: unread.
            _ => TerrainTriangleTopology.FixedSouthEastNorthWest
        };
    }

    /// <summary>
    ///     The topology a terrain consumer loaded with <paramref name="cache" /> draws or picks with: the cache's game
    ///     (<see cref="ForGame" />), and the legacy fixed diagonal for a caller without a cache.
    ///     <c>TerrainRenderer12.LoadData</c> and <see cref="TerrainRaycaster" /> both ask here, so drawing and picking
    ///     cannot disagree.
    /// </summary>
    internal static TerrainTriangleTopology ForRenderCache(WorldRenderCache? cache)
    {
        return cache is null
            ? TerrainTriangleTopology.FixedSouthEastNorthWest
            : ForGame(cache.Game);
    }

    internal static bool UsesSouthwestNortheastDiagonal(
        TerrainTriangleTopology topology,
        int quadX,
        int quadY)
    {
        return topology != TerrainTriangleTopology.FixedSouthEastNorthWest &&
               ((quadX + quadY) & 1) == 0;
    }

    /// <summary>
    ///     Samples the exact plane of the selected heightfield triangle at a cell-local XY point.
    ///     Returns the same +Z-facing triangle normal used by the rendered index topology.
    ///     A point on an interior grid line belongs to the square after it here (floor), as the walk
    ///     (TerrainHeightSampler) takes it; the engines' GetCoordData gives the line and the one-unit band after it to
    ///     the square before (the overload that takes a <see cref="TerrainGridLineOwner" />). Heights agree on the
    ///     line itself; in the band, and for the face normal, they can differ
    ///     (docs/formats/landscape-triangulation-20261027.md, section 2).
    /// </summary>
    internal static bool TrySampleTriangle(
        ReadOnlySpan<float> heights,
        int gridSize,
        float localX,
        float localY,
        float spacing,
        TerrainTriangleTopology topology,
        out float height,
        out Vector3 normal)
    {
        return TrySampleTriangle(heights, gridSize, localX, localY, spacing, topology,
            TerrainGridLineOwner.NextSquare, out height, out normal);
    }

    /// <summary>
    ///     Samples the plane and face normal of the selected triangle as the overload above does, with
    ///     <paramref name="gridLineOwner" /> naming the square an interior grid line belongs to. With
    ///     <see cref="TerrainGridLineOwner.PreviousSquare" /> a point on the line or less than one unit past it takes
    ///     the square before, whose fraction there runs from 1 to just under 1 + 1 / <paramref name="spacing" />: the
    ///     line gets the shared edge's height and that square's face normal, the band its extrapolated plane. The
    ///     cell's own edges keep their squares. The triangle and its weights are <c>TryLocateTriangle</c>'s, with the
    ///     same grid-line owner.
    /// </summary>
    internal static bool TrySampleTriangle(
        ReadOnlySpan<float> heights,
        int gridSize,
        float localX,
        float localY,
        float spacing,
        TerrainTriangleTopology topology,
        TerrainGridLineOwner gridLineOwner,
        out float height,
        out Vector3 normal)
    {
        height = 0f;
        normal = Vector3.UnitZ;
        if (heights.Length < gridSize * gridSize ||
            !TryLocateTriangle(gridSize, localX, localY, spacing, topology, gridLineOwner,
                out var i0, out var i1, out var i2, out var b0, out var b1, out var b2))
        {
            return false;
        }

        // The square's four corners, all of which must be finite (a non-finite corner off the triangle still refuses).
        var column0 = i0 % gridSize;
        var column1 = i1 % gridSize;
        var column2 = i2 % gridSize;
        var row0 = i0 / gridSize;
        var row1 = i1 / gridSize;
        var row2 = i2 / gridSize;
        var quadX = Math.Min(column0, Math.Min(column1, column2));
        var quadY = Math.Min(row0, Math.Min(row1, row2));
        var corner = quadY * gridSize + quadX;
        if (!float.IsFinite(heights[corner]) || !float.IsFinite(heights[corner + 1]) ||
            !float.IsFinite(heights[corner + gridSize]) || !float.IsFinite(heights[corner + gridSize + 1]))
        {
            return false;
        }

        height = heights[i0] * b0 + heights[i1] * b1 + heights[i2] * b2;

        // Quad-local positions; the normal faces +Z, so the cross product takes the vertices counter-clockwise.
        var v0 = new Vector3(column0 == quadX ? 0f : spacing, row0 == quadY ? 0f : spacing, heights[i0]);
        var v1 = new Vector3(column1 == quadX ? 0f : spacing, row1 == quadY ? 0f : spacing, heights[i1]);
        var v2 = new Vector3(column2 == quadX ? 0f : spacing, row2 == quadY ? 0f : spacing, heights[i2]);
        var counterClockwise = (column1 - column0) * (row2 - row0) - (row1 - row0) * (column2 - column0) > 0;
        var faceNormal = counterClockwise ? Vector3.Cross(v1 - v0, v2 - v0) : Vector3.Cross(v2 - v0, v1 - v0);
        var lengthSquared = faceNormal.LengthSquared();
        if (!float.IsFinite(height) || !float.IsFinite(lengthSquared) || lengthSquared <= 1e-20f)
        {
            height = 0f;
            normal = Vector3.UnitZ;
            return false;
        }

        normal = faceNormal / MathF.Sqrt(lengthSquared);
        return true;
    }

    /// <summary>
    ///     The triangle <paramref name="topology" /> draws (<see cref="ForGame" />: read for Morrowind, Oblivion, Fallout 3,
    ///     New Vegas and Skyrim, the legacy diagonal for the games not read) under a cell-local XY point (world units
    ///     from the cell's south-west corner) of a <paramref name="gridSize" />-vertex grid with
    ///     <paramref name="spacing" /> between vertices, and the point's barycentric weights on it. The indices are
    ///     row-major from the south-west corner (row * gridSize + column, row 0 the south edge); the weights sum to 1
    ///     and give <c>h[i0] * b0 + h[i1] * b1 + h[i2] * b2</c>, the drawn plane's height, and any other per-vertex
    ///     value on the same triangle. A square splits south-west to
    ///     north-east when <see cref="UsesSouthwestNortheastDiagonal" /> says so (the west triangle takes
    ///     fractionX &lt;= fractionY), else south-east to north-west (the south-west triangle takes
    ///     fractionX + fractionY &lt;= 1). A point on an interior grid line takes the square after it; the cell's far
    ///     edges stay in the last square. False outside the grid or for a non-finite input.
    /// </summary>
    internal static bool TryLocateTriangle(
        int gridSize,
        float localX,
        float localY,
        float spacing,
        TerrainTriangleTopology topology,
        out int i0,
        out int i1,
        out int i2,
        out float b0,
        out float b1,
        out float b2)
    {
        return TryLocateTriangle(gridSize, localX, localY, spacing, topology, TerrainGridLineOwner.NextSquare,
            out i0, out i1, out i2, out b0, out b1, out b2);
    }

    /// <summary>
    ///     The triangle and weights as the overload above gives them, with <paramref name="gridLineOwner" /> naming the
    ///     square an interior grid line belongs to. With <see cref="TerrainGridLineOwner.PreviousSquare" /> the
    ///     one-unit band after a line takes the square before, so a weight there can fall below 0 (that triangle's
    ///     plane extrapolated, as GetCoordData gives it).
    /// </summary>
    internal static bool TryLocateTriangle(
        int gridSize,
        float localX,
        float localY,
        float spacing,
        TerrainTriangleTopology topology,
        TerrainGridLineOwner gridLineOwner,
        out int i0,
        out int i1,
        out int i2,
        out float b0,
        out float b1,
        out float b2)
    {
        i0 = 0;
        i1 = 0;
        i2 = 0;
        b0 = 0f;
        b1 = 0f;
        b2 = 0f;
        if (gridSize < 2 || !float.IsFinite(localX) || !float.IsFinite(localY) ||
            !float.IsFinite(spacing) || spacing <= 0f)
        {
            return false;
        }

        var span = spacing * (gridSize - 1);
        if (localX < 0f || localY < 0f || localX > span || localY > span)
        {
            return false;
        }

        var vertexX = Math.Clamp(localX / spacing, 0f, gridSize - 1f);
        var vertexY = Math.Clamp(localY / spacing, 0f, gridSize - 1f);
        var quadX = SquareIndex(localX, vertexX, spacing, gridSize, gridLineOwner);
        var quadY = SquareIndex(localY, vertexY, spacing, gridSize, gridLineOwner);
        var fractionX = vertexX - quadX;
        var fractionY = vertexY - quadY;

        var v00 = quadY * gridSize + quadX;
        var v10 = v00 + 1;
        var v01 = v00 + gridSize;
        var v11 = v01 + 1;
        if (UsesSouthwestNortheastDiagonal(topology, quadX, quadY))
        {
            // Even checkerboard quad: v00-v11 diagonal. GetCoordData selects the west triangle for
            // fractionX <= fractionY and the south triangle otherwise.
            if (fractionX <= fractionY)
            {
                (i0, i1, i2) = (v00, v01, v11);
                (b0, b1, b2) = (1f - fractionY, fractionY - fractionX, fractionX);
            }
            else
            {
                (i0, i1, i2) = (v00, v10, v11);
                (b0, b1, b2) = (1f - fractionX, fractionX - fractionY, fractionY);
            }
        }
        else if (fractionX + fractionY <= 1f)
        {
            // Fixed/default diagonal, or an odd checkerboard quad: south-west triangle.
            (i0, i1, i2) = (v00, v10, v01);
            (b0, b1, b2) = (1f - fractionX - fractionY, fractionX, fractionY);
        }
        else
        {
            // Fixed/default diagonal, or an odd checkerboard quad: north-east triangle.
            (i0, i1, i2) = (v01, v10, v11);
            (b0, b1, b2) = (1f - fractionX, 1f - fractionY, fractionX + fractionY - 1f);
        }

        return true;
    }

    /// <summary>
    ///     The square index along one axis: the floor of <paramref name="vertex" />, or for
    ///     <see cref="TerrainGridLineOwner.PreviousSquare" /> one less on an interior grid line and less than one unit
    ///     past it. That is GetCoordData's trunc(v / 128), less one when trunc(v) is a non-zero multiple of 128; it
    ///     drops the 2,048-unit quadrant index the same way, and 2,048 is a multiple of 128, so one cell-wide index
    ///     gives the same square. The cell's far edge stays the last square either way.
    /// </summary>
    private static int SquareIndex(float local, float vertex, float spacing, int gridSize, TerrainGridLineOwner owner)
    {
        var index = (int)vertex;
        if (owner == TerrainGridLineOwner.PreviousSquare && index > 0 && local - index * spacing < 1f)
        {
            index--;
        }

        return Math.Min(index, gridSize - 2);
    }
}
