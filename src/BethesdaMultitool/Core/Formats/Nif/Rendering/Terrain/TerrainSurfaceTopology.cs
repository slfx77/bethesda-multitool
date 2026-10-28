using System.Numerics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Terrain;

/// <summary>
///     Triangle topology used to turn a LAND height grid into a renderable surface.
///     The legacy/default path keeps one south-east-to-north-west diagonal in every quad;
///     Fallout 3, New Vegas, Skyrim and Oblivion draw the engines' alternating checkerboard
///     (docs/formats/landscape-triangulation-20261027.md).
/// </summary>
internal enum TerrainTriangleTopology
{
    FixedSouthEastNorthWest,
    AlternatingCheckerboard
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
            BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim or BethesdaGame.Oblivion =>
                TerrainTriangleTopology.AlternatingCheckerboard,
            // Morrowind, Fallout 4, Fallout 76 and Starfield: unread.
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
        return topology == TerrainTriangleTopology.AlternatingCheckerboard &&
               ((quadX + quadY) & 1) == 0;
    }

    /// <summary>
    ///     Samples the exact plane of the selected heightfield triangle at a cell-local XY point.
    ///     Returns the same +Z-facing triangle normal used by the rendered index topology.
    ///     A point on an interior grid line belongs to the square after it here (floor); the engines' GetCoordData
    ///     gives the line and the one-unit band after it to the square before. Heights agree on the line itself; in
    ///     the band, and for the face normal, they can differ (docs/formats/landscape-triangulation-20261027.md,
    ///     section 2).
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
        height = 0f;
        normal = Vector3.UnitZ;
        if (gridSize < 2 || heights.Length < gridSize * gridSize ||
            !float.IsFinite(localX) || !float.IsFinite(localY) ||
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
        var quadX = Math.Min((int)vertexX, gridSize - 2);
        var quadY = Math.Min((int)vertexY, gridSize - 2);
        var fractionX = vertexX - quadX;
        var fractionY = vertexY - quadY;

        var row0 = quadY * gridSize;
        var row1 = (quadY + 1) * gridSize;
        var h00 = heights[row0 + quadX];
        var h10 = heights[row0 + quadX + 1];
        var h01 = heights[row1 + quadX];
        var h11 = heights[row1 + quadX + 1];
        if (!float.IsFinite(h00) || !float.IsFinite(h10) ||
            !float.IsFinite(h01) || !float.IsFinite(h11))
        {
            return false;
        }

        Vector3 v0;
        Vector3 v1;
        Vector3 v2;
        if (UsesSouthwestNortheastDiagonal(topology, quadX, quadY))
        {
            // Even checkerboard quad: v00-v11 diagonal. GetCoordData selects the west triangle for
            // fractionX <= fractionY and the south triangle otherwise.
            if (fractionX <= fractionY)
            {
                height = h00 * (1f - fractionY) +
                         h01 * (fractionY - fractionX) +
                         h11 * fractionX;
                v0 = new Vector3(0f, 0f, h00);
                v1 = new Vector3(spacing, spacing, h11);
                v2 = new Vector3(0f, spacing, h01);
            }
            else
            {
                height = h00 * (1f - fractionX) +
                         h10 * (fractionX - fractionY) +
                         h11 * fractionY;
                v0 = new Vector3(0f, 0f, h00);
                v1 = new Vector3(spacing, 0f, h10);
                v2 = new Vector3(spacing, spacing, h11);
            }
        }
        else if (fractionX + fractionY <= 1f)
        {
            // Fixed/default diagonal, or an odd checkerboard quad: south-west triangle.
            height = h00 * (1f - fractionX - fractionY) +
                     h10 * fractionX +
                     h01 * fractionY;
            v0 = new Vector3(0f, 0f, h00);
            v1 = new Vector3(spacing, 0f, h10);
            v2 = new Vector3(0f, spacing, h01);
        }
        else
        {
            // Fixed/default diagonal, or an odd checkerboard quad: north-east triangle.
            height = h01 * (1f - fractionX) +
                     h10 * (1f - fractionY) +
                     h11 * (fractionX + fractionY - 1f);
            v0 = new Vector3(0f, spacing, h01);
            v1 = new Vector3(spacing, 0f, h10);
            v2 = new Vector3(spacing, spacing, h11);
        }

        var faceNormal = Vector3.Cross(v1 - v0, v2 - v0);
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
}
