using System.Numerics;
using BethesdaMultitool.Core.Formats.Tes3;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Water;

/// <summary>
///     One lattice-aligned rectangle of Morrowind's sea: tiles <see cref="TileX" />.. and <see cref="TileY" />.. counted
///     from the anchor's lattice origin, in world units.
/// </summary>
internal readonly record struct MorrowindSeaTile(int TileX, int TileY, float MinX, float MinY, float MaxX, float MaxY);

/// <summary>
///     The tile lattice of Morrowind's plain exterior sea, built as the game builds it. Sources (Morrowind.exe, Steam,
///     SHA-256 eac72e1b...; map-3.md section 1 and map-0.md section 1): 0x484120 passes the half extent 12288.0
///     (<c>PUSH 0x46400000</c> at 0x484183) through 0x51bb30 to 0x51e240, which takes the half tile
///     <c>h = (uint)12288 / SurfaceTileCount</c> (integer division, 0x51e42d-0x51e438), places the N x N tiles 2h
///     apart from the first centre <c>h - 12288</c> (0x51e45f-0x51e463, 0x51e6ce-0x51e6e4) and gives each the
///     quad of 0x51d470, whose UVs run 0..r east and north from the tile's south-west corner, with
///     <c>r = max(1, h / (TileTextureDivisor * W))</c> (0x51e697-0x51e6b6; W is frame 00's width, read at 0x51e489,
///     the slot taken to be its width). 0x51ba20 centres the Water Node on the player's cell, so the lattice origin
///     is the south-west corner of the cell one west and one south of it. The game covers that 3 x 3 cell area only;
///     a view that draws the lattice further is the draw-distance increase BMT allows, and says so where it draws.
/// </summary>
internal sealed class MorrowindSeaLattice
{
    /// <summary>The half extent 0x484120 passes to the tile builder (12288.0f at 0x484183).</summary>
    internal const float HalfExtent = 12288f;

    /// <summary>Morrowind's exterior cell size; 0x51ba20 builds the node's position as <c>(grid &lt;&lt; 13) + 4096</c>.</summary>
    internal const int CellSize = 8192;

    /// <summary>
    ///     BMT's stated anchor cell for views that do not follow a player (the 2D map, top-down captures, exports):
    ///     cell (0, 0), so the lattice origin is (-8192, -8192) and the pattern does not move while panning. The game
    ///     anchors at the player's cell (<see cref="AnchorCellOf" />).
    /// </summary>
    internal const int MapAnchorCellX = 0;

    /// <inheritdoc cref="MapAnchorCellX" />
    internal const int MapAnchorCellY = 0;

    private const int CellShift = 13;
    private const int MaxRectangles = 1 << 20;

    private MorrowindSeaLattice(int halfTile, int repeatsPerTile)
    {
        HalfTile = halfTile;
        RepeatsPerTile = repeatsPerTile;
    }

    /// <summary>The half tile h (1228 with the shipped ini, 1536 with the engine defaults).</summary>
    internal int HalfTile { get; }

    /// <summary>A tile's side, 2h (2456 with the shipped ini).</summary>
    internal int TileSide => 2 * HalfTile;

    /// <summary>Texture repeats across one tile, r (2 with the shipped ini).</summary>
    internal int RepeatsPerTile { get; }

    /// <summary>World units per texture repeat, 2h / r (1228 with the shipped ini, 512 with the engine defaults).</summary>
    internal float TexturePeriod => (float)TileSide / RepeatsPerTile;

    /// <summary>
    ///     The lattice for <paramref name="settings" /> and frame 00's width; null where the game would build no tile
    ///     (a half tile of 0) or no frame width is known.
    /// </summary>
    internal static MorrowindSeaLattice? TryCreate(MorrowindWaterSettings settings, int frameWidth)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return TryCreate(settings.SurfaceTileCount, settings.TileTextureDivisor, frameWidth);
    }

    /// <summary>
    ///     The lattice from the stored ini integers (after 0x51bb30's 0-to-1 rule) and frame 00's width, with the
    ///     engine's unsigned arithmetic; null when the half tile would be 0, the tile count is 0 or the width is not
    ///     positive.
    /// </summary>
    internal static MorrowindSeaLattice? TryCreate(int surfaceTileCount, int tileTextureDivisor, int frameWidth)
    {
        if (surfaceTileCount == 0 || frameWidth <= 0)
        {
            return null;
        }

        var halfTile = (uint)HalfExtent / unchecked((uint)surfaceTileCount);
        var texelsPerRepeat = unchecked((uint)tileTextureDivisor * (uint)frameWidth);
        if (halfTile == 0 || texelsPerRepeat == 0)
        {
            return null;
        }

        var repeats = Math.Max(1u, halfTile / texelsPerRepeat);
        return new MorrowindSeaLattice((int)halfTile, (int)repeats);
    }

    /// <summary>
    ///     The cell 0x51ba20 centres the sea on for a player at <paramref name="position" />:
    ///     <c>ROUND(pos) &gt;&gt; 13</c> per axis (0x485610, 0x485680). Half rounds to even, the x87 default mode
    ///     (inferred: the game's FPU control word is not read).
    /// </summary>
    internal static (int X, int Y) AnchorCellOf(Vector2 position)
    {
        return ((int)MathF.Round(position.X) >> CellShift, (int)MathF.Round(position.Y) >> CellShift);
    }

    /// <summary>
    ///     The lattice origin for an anchor cell: the Water Node at the cell's centre minus the half extent, i.e. the
    ///     south-west corner of the cell one west and one south, <c>((gx - 1) * 8192, (gy - 1) * 8192)</c>.
    /// </summary>
    internal static Vector2 Origin(int anchorCellX, int anchorCellY)
    {
        return new Vector2((anchorCellX - 1f) * CellSize, (anchorCellY - 1f) * CellSize);
    }

    /// <summary>
    ///     The texture coordinate the game's tile gives <paramref name="worldXY" />: u grows east and v north from the
    ///     south-west corner of the tile holding the point, 0..r across the tile (0x51d470). (0, 0) addresses the
    ///     frame's first stored texel row and column, as the game hands the UV to the texture unit.
    /// </summary>
    internal Vector2 Uv(Vector2 worldXY, int anchorCellX, int anchorCellY)
    {
        var origin = Origin(anchorCellX, anchorCellY);
        return new Vector2(TileFraction(worldXY.X - (double)origin.X), TileFraction(worldXY.Y - (double)origin.Y));
    }

    /// <summary>
    ///     Lattice-aligned rectangles covering the square of half side <paramref name="radius" /> around
    ///     <paramref name="center" />, each <paramref name="tilesPerSide" /> tiles on a side and aligned to multiples of
    ///     that many tiles from the anchor's origin, so the same rectangles come back as the centre moves. Ordered
    ///     south to north, then west to east.
    /// </summary>
    internal IReadOnlyList<MorrowindSeaTile> TilesCovering(Vector2 center, float radius, int anchorCellX,
        int anchorCellY, int tilesPerSide = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tilesPerSide);
        if (!float.IsFinite(radius) || radius < 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(radius), radius, "The radius must be finite and not negative.");
        }

        var origin = Origin(anchorCellX, anchorCellY);
        var groupSide = (double)TileSide * tilesPerSide;
        var firstX = (long)Math.Floor((center.X - (double)radius - origin.X) / groupSide);
        var lastX = (long)Math.Floor((center.X + (double)radius - origin.X) / groupSide);
        var firstY = (long)Math.Floor((center.Y - (double)radius - origin.Y) / groupSide);
        var lastY = (long)Math.Floor((center.Y + (double)radius - origin.Y) / groupSide);
        var count = (lastX - firstX + 1) * (lastY - firstY + 1);
        if (count > MaxRectangles)
        {
            throw new ArgumentOutOfRangeException(nameof(radius), radius,
                $"{count} sea rectangles; pass more tiles a side.");
        }

        var tiles = new List<MorrowindSeaTile>((int)count);
        for (var gy = firstY; gy <= lastY; gy++)
        {
            for (var gx = firstX; gx <= lastX; gx++)
            {
                var minX = origin.X + gx * groupSide;
                var minY = origin.Y + gy * groupSide;
                tiles.Add(new MorrowindSeaTile((int)(gx * tilesPerSide), (int)(gy * tilesPerSide),
                    (float)minX, (float)minY, (float)(minX + groupSide), (float)(minY + groupSide)));
            }
        }

        return tiles;
    }

    // One axis of the per-tile UV: the offset from the holding tile's south-west corner over 2h, times r.
    private float TileFraction(double fromOrigin)
    {
        var side = (double)TileSide;
        var local = fromOrigin - Math.Floor(fromOrigin / side) * side;
        return (float)(local / side * RepeatsPerTile);
    }
}
