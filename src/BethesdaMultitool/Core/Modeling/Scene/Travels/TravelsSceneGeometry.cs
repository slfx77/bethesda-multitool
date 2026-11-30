using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>What a quad of a map model is.</summary>
internal enum TravelsSceneFaceKind
{
    /// <summary>A wall: a side of an open cell that faces rock, or an edge side the game draws as a wall.</summary>
    Wall,

    /// <summary>A gate at a map edge (Dawnstar).</summary>
    Gate,

    /// <summary>A closing face at a map edge, where the game shows the next map.</summary>
    Closing,

    /// <summary>The floor of an open cell.</summary>
    Floor,

    /// <summary>The ceiling of an open cell.</summary>
    Ceiling
}

/// <summary>
///     One quad of a map model: four corners counter-clockwise seen from the side it fronts, bottom edge first and
///     running to the viewer's right, its one flat normal toward the front, and the texture coordinates of its corners.
/// </summary>
/// <param name="Kind">What the quad is.</param>
/// <param name="X">The column of the open cell it belongs to.</param>
/// <param name="Y">The row of the open cell it belongs to.</param>
/// <param name="Side">The side of the cell for a vertical quad, null for a floor or a ceiling.</param>
/// <param name="A">The first corner.</param>
/// <param name="B">The second corner.</param>
/// <param name="C">The third corner.</param>
/// <param name="D">The fourth corner.</param>
/// <param name="Normal">The normal toward the front.</param>
/// <param name="UvA">The texture coordinate of A.</param>
/// <param name="UvB">The texture coordinate of B.</param>
/// <param name="UvC">The texture coordinate of C.</param>
/// <param name="UvD">The texture coordinate of D.</param>
internal readonly record struct TravelsSceneQuad(
    TravelsSceneFaceKind Kind,
    int X,
    int Y,
    TravelsEdge? Side,
    Vector3 A,
    Vector3 B,
    Vector3 C,
    Vector3 D,
    Vector3 Normal,
    Vector2 UvA,
    Vector2 UvB,
    Vector2 UvC,
    Vector2 UvD);

/// <summary>
///     Every quad of a map model, by kind, in the order <see cref="TravelsSceneGeometry" /> builds them (the same
///     with or without openings).
/// </summary>
/// <param name="Walls">The walls.</param>
/// <param name="Closings">The closing faces.</param>
/// <param name="Gates">The gates.</param>
/// <param name="Floors">The floors.</param>
/// <param name="Ceilings">The ceilings.</param>
internal sealed record TravelsSceneFaces(
    IReadOnlyList<TravelsSceneQuad> Walls,
    IReadOnlyList<TravelsSceneQuad> Closings,
    IReadOnlyList<TravelsSceneQuad> Gates,
    IReadOnlyList<TravelsSceneQuad> Floors,
    IReadOnlyList<TravelsSceneQuad> Ceilings);

/// <summary>
///     The quads of one Stormhold or Dawnstar map: a floor and a ceiling over every cell without the rock bit, a wall on
///     each side of such a cell that faces rock, and at a map edge a wall, a gate or a closing face by the passage rule.
/// </summary>
/// <remarks>
///     <para>
///         <b>Cells.</b> Only bit 1 of a cell is geometry: a cell is solid exactly when its rock bit is set (S2 3.3).
///         After the walls a cell holds 0, 1, 8 or 32, so the special cell (8) and a person's cell (32) are open floor
///         here; their meaning for walking belongs to the scene, not to the mesh.
///     </para>
///     <para>
///         <b>Order.</b> Cells x outer, 0 to Size - 1, y inner (the engine's own order, S2 3.1); for an open cell its
///         floor, its ceiling, then its North, East, South and West sides. Nothing stands between two open cells.
///     </para>
///     <para>
///         <b>Passages.</b> For a side on the map's border the game reads the cell one past the edge and, when that one
///         is not rock, the cell two past it, in the map's own coordinates (S5 1.1 to 1.4, 3.1 and 3.2). Rock one past
///         the edge (a missing neighbor reads as rock) gives a wall. A gate two past the edge gives a gate quad, which
///         the model stands on the map edge, one cell nearer than the game draws it (APPROXIMATE: the model holds no
///         neighbor cell). Anything else gives a closing face, where the game shows the neighbor map. The cells past the
///         edge are read only through the caller's delegate, only for border sides, in the order above; no second cell
///         is read past rock. A gate seen from the side, which the game does not draw, is not modeled apart: the gate is
///         one quad. With openings (<see cref="TravelsSceneOpenings" />, the 3D view's neighbors) the closing faces of
///         the opened edges, and the gates of the edges whose gates are opened, are left out; the reads stay the same.
///     </para>
///     <para>
///         <b>Faces.</b> The corners run counter-clockwise seen from the open cell, bottom edge first, so u reads left to
///         right; v is 0 at the picture's top row. A wall repeats its tile
///         <see cref="TravelsSceneMetrics.WallRepeat" /> times across a cell, whatever the tile's width: a whole
///         number of at least 1, since u runs from 0 to the repeat and a fraction would break the picture at every
///         cell edge; a closing face or a gate 144 / width times. A floor or a ceiling takes its tile once from the cell's north
///         edge to its south edge, v 0 (the tile's far row) at the north edge on an even row and at the south edge on
///         an odd one (<see cref="TileRows" />), the tile's columns
///         <see cref="TravelsSceneLook.TileCopies" /> times from west to east. Every quad fronts its open cell.
///         Written from the clean-room specifications of the games' wall generator and view
///         (TRAVELS-3D S2, S5, S6), themselves read from the games' classes with <c>javap</c> as a behavior oracle;
///         nothing is transliterated.
///     </para>
/// </remarks>
internal static class TravelsSceneGeometry
{
    // The sides in the engine's door-code order with their step (x east, y south).
    private static readonly (TravelsEdge Side, int Dx, int Dy)[] Steps =
    [
        (TravelsEdge.North, 0, -1),
        (TravelsEdge.East, 1, 0),
        (TravelsEdge.South, 0, 1),
        (TravelsEdge.West, -1, 0)
    ];

    /// <summary>Builds every quad of a map (see the type remarks).</summary>
    /// <param name="grid">The map's cells.</param>
    /// <param name="outside">The cell the game reads past the map's edge, in the map's own coordinates.</param>
    /// <param name="metrics">The numbers taken from the map's art.</param>
    /// <returns>The quads.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A metric is out of range.</exception>
    /// <exception cref="InvalidDataException">No open cell, or a gate where the game has none.</exception>
    public static TravelsSceneFaces Build(TravelsInteriorGrid grid, Func<int, int, TravelsCellBits> outside,
        TravelsSceneMetrics metrics)
    {
        return Build(grid, outside, metrics, null);
    }

    /// <summary>
    ///     Builds every quad of a map (see the type remarks), leaving out the closing faces and gates of the edges the
    ///     openings name: there the 3D view shows the map beyond.
    /// </summary>
    /// <param name="grid">The map's cells.</param>
    /// <param name="outside">The cell the game reads past the map's edge, in the map's own coordinates.</param>
    /// <param name="metrics">The numbers taken from the map's art.</param>
    /// <param name="openings">The opened edges, or null for none.</param>
    /// <returns>The quads.</returns>
    /// <exception cref="ArgumentNullException">The grid, the outside or the metrics is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A metric is out of range.</exception>
    /// <exception cref="InvalidDataException">No open cell, or a gate where the game has none.</exception>
    public static TravelsSceneFaces Build(TravelsInteriorGrid grid, Func<int, int, TravelsCellBits> outside,
        TravelsSceneMetrics metrics, TravelsSceneOpenings? openings)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentNullException.ThrowIfNull(outside);
        ArgumentNullException.ThrowIfNull(metrics);
        CheckMetrics(metrics);
        // A whole count, not a width (TravelsSceneMetrics); under the game lens the face's span of the atlas.
        var wallRepeat = metrics.WallSpan ?? metrics.WallRepeat;
        var closingRepeat = (float)TravelsSceneUnits.CellUnits / metrics.ClosingTileWidth;
        var gateRepeat = 0f;
        if (metrics.HasGate)
        {
            gateRepeat = (float)TravelsSceneUnits.CellUnits / metrics.GateTileWidth;
        }

        var walls = new List<TravelsSceneQuad>();
        var closings = new List<TravelsSceneQuad>();
        var gates = new List<TravelsSceneQuad>();
        var floors = new List<TravelsSceneQuad>();
        var ceilings = new List<TravelsSceneQuad>();
        for (var x = 0; x < grid.Size; x++)
        {
            for (var y = 0; y < grid.Size; y++)
            {
                if (grid.IsRock(x, y))
                {
                    continue;
                }

                floors.Add(Floor(x, y));
                ceilings.Add(Ceiling(x, y, metrics.WallHeight));
                foreach (var (side, dx, dy) in Steps)
                {
                    var nx = x + dx;
                    var ny = y + dy;
                    if (nx >= 0 && ny >= 0 && nx < grid.Size && ny < grid.Size)
                    {
                        if (grid.IsRock(nx, ny))
                        {
                            walls.Add(Side(TravelsSceneFaceKind.Wall, x, y, side, 0f, metrics.WallHeight, wallRepeat));
                        }

                        continue;
                    }

                    // S5 1.3, 3.1: past the edge, rock (or no neighbor) is drawn as a wall.
                    var first = outside(nx, ny);
                    if ((first & TravelsCellBits.Rock) != 0)
                    {
                        walls.Add(Side(TravelsSceneFaceKind.Wall, x, y, side, 0f, metrics.WallHeight, wallRepeat));
                        continue;
                    }

                    // S5 1.4: the game makes a gate up two cells past a town edge (Dawnstar only, S5 3.2).
                    var second = outside(x + 2 * dx, y + 2 * dy);
                    if (second == TravelsCellBits.Gate)
                    {
                        if (!metrics.HasGate)
                        {
                            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                                $"Two cells past the {TravelsDungeonLayout.Name(side)} side of cell ({x}, {y}) the " +
                                $"game shows a gate, but this game has no gate picture."));
                        }

                        // D6: a neighbor's side facing the map shown carries no gate.
                        if (openings is null || !openings.OpensGate(side))
                        {
                            gates.Add(Side(TravelsSceneFaceKind.Gate, x, y, side, metrics.GateBottom,
                                metrics.GateTop, gateRepeat));
                        }

                        continue;
                    }

                    // D6: where the 3D view shows the map beyond, no closing face stands.
                    if (openings is null || !openings.OpensClosing(side))
                    {
                        closings.Add(Side(TravelsSceneFaceKind.Closing, x, y, side, 0f, metrics.WallHeight,
                            closingRepeat));
                    }
                }
            }
        }

        if (floors.Count == 0)
        {
            throw new InvalidDataException("The map has no cell without the rock bit, so it has no floor to build.");
        }

        return new TravelsSceneFaces(walls.AsReadOnly(), closings.AsReadOnly(), gates.AsReadOnly(),
            floors.AsReadOnly(), ceilings.AsReadOnly());
    }

    /// <summary>
    ///     The floor of a cell, at Y 0, facing up; u runs 0 to <see cref="TravelsSceneLook.TileCopies" /> west to east,
    ///     v 0 at the north edge.
    /// </summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The quad.</returns>
    public static TravelsSceneQuad Floor(int x, int y)
    {
        var (x0, x1, z0, z1) = Bounds(x, y);
        var (north, south) = TileRows(y);
        return new TravelsSceneQuad(TravelsSceneFaceKind.Floor, x, y, null, new Vector3(x0, 0f, z1),
            new Vector3(x1, 0f, z1), new Vector3(x1, 0f, z0), new Vector3(x0, 0f, z0), Vector3.UnitY,
            new Vector2(0f, south), new Vector2(TravelsSceneLook.TileCopies, south),
            new Vector2(TravelsSceneLook.TileCopies, north), new Vector2(0f, north));
    }

    /// <summary>
    ///     The tile's v at a floor or ceiling cell's north and south edges: 0 and 1 on an even row, 1 and 0 on an odd one,
    ///     so that every other row of cells shows the tile's mirror image and each seam joins a tile row to itself (the
    ///     picture is not periodic over one cell, so a plain repeat jumps at every seam; since November 20, 2026, the
    ///     owner's review of the tiles).
    /// </summary>
    /// <param name="y">The cell's row.</param>
    /// <returns>The v at the north and the south edge.</returns>
    public static (float North, float South) TileRows(int y)
    {
        return (y & 1) == 0 ? (0f, 1f) : (1f, 0f);
    }

    /// <summary>
    ///     The ceiling of a cell, at the wall height, facing down; u runs 0 to
    ///     <see cref="TravelsSceneLook.TileCopies" /> west to east, v 0 at the north edge.
    /// </summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="height">The wall height.</param>
    /// <returns>The quad.</returns>
    public static TravelsSceneQuad Ceiling(int x, int y, float height)
    {
        var (x0, x1, z0, z1) = Bounds(x, y);
        var (north, south) = TileRows(y);
        return new TravelsSceneQuad(TravelsSceneFaceKind.Ceiling, x, y, null, new Vector3(x0, height, z0),
            new Vector3(x1, height, z0), new Vector3(x1, height, z1), new Vector3(x0, height, z1), -Vector3.UnitY,
            new Vector2(0f, north), new Vector2(TravelsSceneLook.TileCopies, north),
            new Vector2(TravelsSceneLook.TileCopies, south), new Vector2(0f, south));
    }

    /// <summary>A vertical quad on one side of a cell, fronting the cell.</summary>
    /// <param name="kind">Wall, gate or closing face.</param>
    /// <param name="x">The column of the cell.</param>
    /// <param name="y">The row of the cell.</param>
    /// <param name="side">The side.</param>
    /// <param name="bottom">The lowest Y.</param>
    /// <param name="top">The highest Y.</param>
    /// <param name="repeat">How many times the tile repeats across the side.</param>
    /// <returns>The quad.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The side is not one of the four.</exception>
    public static TravelsSceneQuad Side(TravelsSceneFaceKind kind, int x, int y, TravelsEdge side, float bottom,
        float top, float repeat)
    {
        var (x0, x1, z0, z1) = Bounds(x, y);
        var uvA = new Vector2(0f, 1f);
        var uvB = new Vector2(repeat, 1f);
        var uvC = new Vector2(repeat, 0f);
        var uvD = new Vector2(0f, 0f);
        switch (side)
        {
            case TravelsEdge.North:
                return new TravelsSceneQuad(kind, x, y, side, new Vector3(x0, bottom, z0), new Vector3(x1, bottom, z0),
                    new Vector3(x1, top, z0), new Vector3(x0, top, z0), Vector3.UnitZ, uvA, uvB, uvC, uvD);
            case TravelsEdge.East:
                return new TravelsSceneQuad(kind, x, y, side, new Vector3(x1, bottom, z0), new Vector3(x1, bottom, z1),
                    new Vector3(x1, top, z1), new Vector3(x1, top, z0), -Vector3.UnitX, uvA, uvB, uvC, uvD);
            case TravelsEdge.South:
                return new TravelsSceneQuad(kind, x, y, side, new Vector3(x1, bottom, z1), new Vector3(x0, bottom, z1),
                    new Vector3(x0, top, z1), new Vector3(x1, top, z1), -Vector3.UnitZ, uvA, uvB, uvC, uvD);
            case TravelsEdge.West:
                return new TravelsSceneQuad(kind, x, y, side, new Vector3(x0, bottom, z1), new Vector3(x0, bottom, z0),
                    new Vector3(x0, top, z0), new Vector3(x0, top, z1), Vector3.UnitX, uvA, uvB, uvC, uvD);
            default:
                throw new ArgumentOutOfRangeException(nameof(side), side, "A side is North, East, South or West.");
        }
    }

    /// <summary>A cell's west and east X and its north and south Z.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>The four bounds.</returns>
    private static (float X0, float X1, float Z0, float Z1) Bounds(int x, int y)
    {
        var corner = TravelsSceneUnits.CellCorner(x, y);
        var far = TravelsSceneUnits.CellCorner(x + 1, y + 1);
        return (corner.X, far.X, corner.Z, far.Z);
    }

    /// <summary>Refuses metrics the geometry cannot use.</summary>
    /// <param name="metrics">The metrics.</param>
    /// <exception cref="ArgumentOutOfRangeException">A metric is out of range.</exception>
    private static void CheckMetrics(TravelsSceneMetrics metrics)
    {
        if (!float.IsFinite(metrics.WallHeight) || metrics.WallHeight <= 0 || metrics.WallTileWidth <= 0 ||
            metrics.ClosingTileWidth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(metrics),
                "The wall height and the tile widths must be positive.");
        }

        if (metrics.WallRepeat < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(metrics), metrics.WallRepeat,
                "A wall repeats its picture a whole number of times across a cell, at least once.");
        }

        if (metrics.WallSpan is { } span && !(span > 0 && span <= metrics.WallRepeat))
        {
            throw new ArgumentOutOfRangeException(nameof(metrics), span,
                "A wall face's span of its image is above 0 and at most its repeat.");
        }

        if (metrics.HasGate && (metrics.GateTileWidth <= 0 || !float.IsFinite(metrics.GateBottom) ||
                                !float.IsFinite(metrics.GateTop) || metrics.GateBottom < 0 ||
                                metrics.GateBottom >= metrics.GateTop || metrics.GateTop > metrics.WallHeight))
        {
            throw new ArgumentOutOfRangeException(nameof(metrics),
                "A gate needs a positive tile width and must lie within the wall: 0 <= bottom < top <= height.");
        }
    }
}
