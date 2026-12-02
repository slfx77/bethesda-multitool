using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Water;

/// <summary>
///     Morrowind's exterior sea in the 3D view, built as the game builds it (map-3.md section 4; morrowind-engine.md,
///     "Morrowind exterior sea"): one plane at the world's sea height (-1, 0x51ba20) tiled on
///     <see cref="MorrowindSeaLattice" />, whatever the CELL and LAND records hold, so no exterior cell carries water of
///     its own (<see cref="WorldWaterCatalog.ResolveHeight" />). The game's N x N tiles cover the 3 x 3 cells around the
///     player's cell (+-12288 about its centre, 0x484120 and 0x51e240); BMT draws the same lattice out to its own draw
///     distance plus one tile, the draw-distance increase the owner's rule allows. A live perspective view anchors the
///     lattice at the camera's cell as the game anchors it at the player's (0x485610, 0x485680); views that follow no
///     player (top-down, export) and interiors, whose anchor is not read, use BMT's fixed map anchor
///     (<see cref="MorrowindSeaLattice.MapAnchorCellX" />).
/// </summary>
internal sealed class MorrowindExteriorSea
{
    /// <summary>
    ///     Why no Morrowind water draws without a frame: the surface is the frame texture itself (0x51e240 loads
    ///     <c>%s00.TGA</c> as frame 0), so there is nothing to draw it with; BMT draws no stand-in colour.
    /// </summary>
    internal const string NoFramesReason =
        "no textures\\water\\water00-31 frame resolved, and Morrowind's water is that texture: no water is drawn";

    /// <summary>
    ///     Why no Morrowind water draws without a lattice: the texture period of every tile (0x51e240) is unknown.
    /// </summary>
    internal const string NoLatticeReason =
        "the water tile lattice could not be built (frame 00's width or the [Water] tile values): no water is drawn";

    /// <summary>
    ///     The most rectangles a side the drawn square is split into; beyond that, whole tiles are grouped into one
    ///     rectangle. The pixel shader places the texture from world position, so grouping does not show.
    /// </summary>
    private const int MaxRectanglesPerSide = 32;

    /// <summary>
    ///     The farthest reach drawn, 2^23 units (1024 cells), so every tile corner stays an exact float; the 3D view's
    ///     own maximum draw distance is far less.
    /// </summary>
    private const float MaxReach = 8_388_608f;

    /// <summary>
    ///     The record every sea rectangle carries: the sea belongs to the world, not to a CELL. Only the Fallout 3 and New
    ///     Vegas material route reads a water rectangle's cell (its XCWT, which this empty record lacks), and that route
    ///     decides nothing for Morrowind.
    /// </summary>
    private static readonly CellRecord WorldSea = new();

    internal MorrowindExteriorSea(MorrowindSeaLattice lattice, float height)
    {
        ArgumentNullException.ThrowIfNull(lattice);
        if (!float.IsFinite(height))
        {
            throw new ArgumentOutOfRangeException(nameof(height), height, "The sea height must be finite.");
        }

        Lattice = lattice;
        Height = height;
    }

    /// <summary>The tile lattice the sea is built and textured on.</summary>
    internal MorrowindSeaLattice Lattice { get; }

    /// <summary>The sea's world Z (the world's <see cref="WorldWaterSelection.SeaHeight" />, -1 in Morrowind).</summary>
    internal float Height { get; }

    /// <summary>
    ///     The lattice for <paramref name="settings" /> and frame 00's stored width, or null with the stated reason:
    ///     without the width the tile repeat r of 0x51e240 (and so the texture period) is unknown, and some
    ///     <c>[Water]</c> values build no tile at all.
    /// </summary>
    internal static MorrowindSeaLattice? TryCreateLattice(MorrowindWaterSettings settings, int? frameWidth,
        out string? reason)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (frameWidth is not { } width)
        {
            reason = $"{LegacyWaterAnimation.FramePath(0)} did not resolve, so the tile repeat of 0x51e240 is unknown";
            return null;
        }

        var lattice = MorrowindSeaLattice.TryCreate(settings, width);
        reason = lattice is null
            ? $"[Water] SurfaceTileCount={settings.SurfaceTileCount} and TileTextureDivisor=" +
              $"{settings.TileTextureDivisor} with a {width}-texel frame build no tile (0x51e240)"
            : null;
        return lattice;
    }

    /// <summary>
    ///     The half side of the square drawn around the anchor cell's centre for a view reaching
    ///     <paramref name="drawRadius" /> from the camera: the camera's cell (half a cell), the draw distance and one
    ///     tile more, and never less than the game's own +-12288.
    /// </summary>
    internal float CoverageHalfSide(float drawRadius)
    {
        var reach = float.IsFinite(drawRadius) ? Math.Clamp(drawRadius, 0f, MaxReach) : 0f;
        return MathF.Max(MorrowindSeaLattice.HalfExtent,
            reach + MorrowindSeaLattice.CellSize / 2f + Lattice.TileSide);
    }

    /// <summary>
    ///     Appends the sea's lattice-aligned rectangles for a camera at <paramref name="cameraPosition" /> reaching
    ///     <paramref name="drawRadius" />, anchored at the camera's cell as 0x51ba20 centres the Water Node on the
    ///     player's cell, each a square block of whole tiles at <see cref="Height" />; returns how many it added.
    /// </summary>
    internal int AppendVisible(Vector3 cameraPosition, float drawRadius, List<WorldWaterCell> visible)
    {
        ArgumentNullException.ThrowIfNull(visible);
        if (!float.IsFinite(cameraPosition.X) || !float.IsFinite(cameraPosition.Y))
        {
            return 0;
        }

        var (anchorX, anchorY) = MorrowindSeaLattice.AnchorCellOf(new Vector2(cameraPosition.X, cameraPosition.Y));
        var halfSide = CoverageHalfSide(drawRadius);
        var tilesPerSide = Math.Max(1,
            (int)Math.Ceiling(2.0 * halfSide / ((double)Lattice.TileSide * MaxRectanglesPerSide)));
        var tiles = Lattice.TilesCovering(NodeCentre(anchorX, anchorY), halfSide, anchorX, anchorY, tilesPerSide);
        foreach (var tile in tiles)
        {
            visible.Add(new WorldWaterCell((tile.TileX, tile.TileY), WorldSea, Height,
                new Vector2(tile.MinX, tile.MinY), tile.MaxX - tile.MinX));
        }

        return tiles.Count;
    }

    /// <summary>
    ///     The pixel shader's lattice register: the origin (x, y) of the anchor's lattice, where u = v = 0, and the
    ///     texture period 2h / r (z, world units per repeat). <paramref name="followsCamera" /> anchors at the camera's
    ///     cell (a live perspective view of the exterior, as the game follows the player); otherwise BMT's fixed map
    ///     anchor, so a top-down view, an export or an interior does not shift its pattern.
    /// </summary>
    internal static Vector4 ShaderLattice(MorrowindSeaLattice lattice, Vector3 cameraPosition, bool followsCamera)
    {
        ArgumentNullException.ThrowIfNull(lattice);
        var (anchorX, anchorY) = followsCamera && float.IsFinite(cameraPosition.X) && float.IsFinite(cameraPosition.Y)
            ? MorrowindSeaLattice.AnchorCellOf(new Vector2(cameraPosition.X, cameraPosition.Y))
            : (MorrowindSeaLattice.MapAnchorCellX, MorrowindSeaLattice.MapAnchorCellY);
        return new Vector4(MorrowindSeaLattice.Origin(anchorX, anchorY), lattice.TexturePeriod, 0f);
    }

    // The Water Node's xy for an anchor cell: 0x51ba20 places it at (grid << 13) + 4096 on each axis.
    private static Vector2 NodeCentre(int anchorX, int anchorY)
    {
        return new Vector2(
            (anchorX + 0.5f) * MorrowindSeaLattice.CellSize,
            (anchorY + 0.5f) * MorrowindSeaLattice.CellSize);
    }
}
