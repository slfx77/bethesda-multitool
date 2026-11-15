using System.Collections.Immutable;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.Generation;

/// <summary>
///     The one wall generator of Stormhold and Dawnstar: builds a dungeon's 35 x 35 grid (maps 2 to 37) from its id
///     and its two door codes, as the engine does when it loads the dungeons.
/// </summary>
/// <remarks>
///     <para>
///         <b>Source.</b> The rules were read from both games' classes with <c>javap</c> as a behavior oracle and written
///         down as a specification (clean room: nothing is transliterated); this port is written from that text. The two
///         games run the same rules; where they differ, <see cref="TravelsGeneratorProfile" /> holds the difference.
///     </para>
///     <para>
///         <b>The rules, in the engine's order.</b> (1) A new <c>java.util.Random</c> per map, seeded with the id times
///         the game's constant, made before the fill. (2) Every cell is set to 1, rock. (3) Door code 1 (geomin.dat
///         column 4), then door code 2 (column 5): a code of 1 to 4 (north, east, south, west) carves a passage one cell
///         wide and 5 deep from cell 17 of that edge and lists the passage's inner end as a point; any other code does
///         nothing. (4) Rooms are attempted until 15 are accepted. An attempt always makes six draws, each reduced as
///         <see cref="FormA" /> reduces it: width 2 + (draw mod 4), height likewise, origin x 3 + (draw mod (30 - width)),
///         origin y likewise, then the room's point, x0 + (draw mod width) and y0 + (draw mod height), inside the room
///         except at a draw of the minimum int with a side of 3 or 5. The attempt is rejected when its box
///         (the room and a one-cell margin, each end clamped to 0 to 34) holds a cell whose value is exactly 0;
///         a rejected attempt writes nothing. An accepted room is carved, kept, counted, and its point is listed. (5)
///         After each acceptance, the special cell goes to the first accepted room, from the second on, whose
///         sides are both at least 3 and whose center (x0 + width / 2, y0 + height / 2) differs from its point: the
///         center is ORed with the game's value (8, or 32 in Dawnstar's person maps). (6) The corridor pass visits the
///         listed points in order; each joins the nearest point not yet visited (squared distance, strictly less, the
///         earlier entry winning a tie, the visited point's last equal entry removed after the carve) with an L path
///         whose first leg is horizontal when <see cref="FormB" /> of one draw with bound 2 is 0 and vertical when it is
///         1. A point with no partner left makes no draw. Every carve walks x outer and y inner and skips a cell the
///         game's guard keeps.
///     </para>
///     <para>
///         <b>Draws.</b> 6 x attempts + listed points - 1, where the listed points are 15 plus the valid door codes.
///         The six-argument <see cref="Generate(TravelsGeneratorProfile, int, int, int, Func{int}, int)" /> takes every
///         draw from a delegate and counts them itself, so a caller can script the draws, keep the Random to read the
///         draws after the walls, or later continue the same stream for the objects.
///     </para>
///     <para>
///         <b>Refusals.</b> The game's room loop has no bound; this port stops at <see cref="AttemptCap" /> attempts and
///         refuses the map. A room drawn at a negative origin (an origin draw of the minimum int) passes the game's test
///         without reading a cell, and the game's carve then fails before any write; the port refuses that map, checked
///         before any cell of the room is written. A passage or corridor that would leave the grid is refused too; no
///         reachable input does so. A refused map has no grid; the port never clamps a room and never returns a partial
///         grid. In the game a generator failure stops the whole load, so no later map is built; the port refuses only
///         that map and still generates the others, each from its own Random. No retail map is refused.
///     </para>
///     <para>
///         <b>Not generated</b>: monsters, chests and items (the engine's object step, which continues the same Random),
///         and any cell the game writes later while it runs. The grid is the one right after the walls.
///     </para>
/// </remarks>
internal static class TravelsWallGenerator
{
    /// <summary>The cells along each side of a dungeon.</summary>
    public const int Size = TravelsDungeonLayout.DungeonSize;

    /// <summary>The rooms the loop accepts before it ends.</summary>
    public const int RoomCount = 15;

    /// <summary>The attempts this port makes before it refuses a map (the game's loop has no bound).</summary>
    public const int AttemptCap = 100_000;

    /// <summary>The first map id the generator builds (map 1 is the hub's fixed pattern).</summary>
    public const int FirstMapId = 2;

    /// <summary>The last map id the generator builds.</summary>
    public const int LastMapId = TravelsGeometryTable.RowCount;

    /// <summary>The lowest column or row a room may occupy.</summary>
    private const int RoomLow = 3;

    /// <summary>The highest column or row a room may occupy.</summary>
    private const int RoomHigh = 31;

    /// <summary>The shortest side of a room.</summary>
    private const int ShortestSide = 2;

    /// <summary>The bound of the side draw: a side is <see cref="ShortestSide" /> plus 0 to 3.</summary>
    private const int SideBound = 4;

    /// <summary>The shortest side of a room that can take the special cell.</summary>
    private const int SpecialSide = 3;

    /// <summary>Builds a map's grid as the game does: one new Random seeded from the map id, the cap of this port.</summary>
    /// <param name="profile">The game's rules.</param>
    /// <param name="mapId">The map id, 2 to 37.</param>
    /// <param name="doorCode1">The first door code: geomin.dat column 4, the row's exit direction.</param>
    /// <param name="doorCode2">The second door code: geomin.dat column 5, the row's return direction.</param>
    /// <returns>The interior, or a refused interior that says why.</returns>
    /// <exception cref="ArgumentNullException">The profile is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The map id is outside 2 to 37.</exception>
    public static TravelsInterior Generate(TravelsGeneratorProfile profile, int mapId, int doorCode1, int doorCode2)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var random = new JavaRandom(profile.Seed(mapId));
        return Generate(profile, mapId, doorCode1, doorCode2, random.NextInt, AttemptCap);
    }

    /// <summary>Builds a map's grid from a stream of draws (the seam for scripted draws and later object steps).</summary>
    /// <param name="profile">The game's rules.</param>
    /// <param name="mapId">The map id, 2 to 37.</param>
    /// <param name="doorCode1">The first door code (geomin.dat column 4).</param>
    /// <param name="doorCode2">The second door code (geomin.dat column 5).</param>
    /// <param name="nextInt">Each draw, as <c>nextInt()</c> returns it.</param>
    /// <param name="attemptCap">The attempts made before the map is refused.</param>
    /// <returns>The interior, or a refused interior that says why.</returns>
    /// <exception cref="ArgumentNullException">The profile or the draw source is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The map id is outside 2 to 37, or the cap is 0 or less.</exception>
    internal static TravelsInterior Generate(TravelsGeneratorProfile profile, int mapId, int doorCode1,
        int doorCode2, Func<int> nextInt, int attemptCap)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(nextInt);
        if (mapId is < FirstMapId or > LastMapId)
        {
            throw new ArgumentOutOfRangeException(nameof(mapId), mapId,
                "The wall generator builds maps 2 to 37; map 1 is the hub's fixed pattern.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(attemptCap);

        var builder = new Builder(profile, mapId, nextInt);

        // The engine's order: door 1, door 2, the room loop, the corridor pass; the first refusal stops the map.
        var refusal = builder.OpenDoor(doorCode1)
                      ?? builder.OpenDoor(doorCode2)
                      ?? builder.PlaceRooms(attemptCap)
                      ?? builder.JoinPoints();
        var provenance = new TravelsInteriorProvenance(profile.RuleId, profile.Seed(mapId), builder.Draws,
            builder.Attempts, refusal);
        return refusal is null
            ? new TravelsInterior(mapId, builder.Grid(), builder.Rooms(), builder.Special, provenance)
            : new TravelsInterior(mapId, null, [], null, provenance);
    }

    /// <summary>
    ///     Form A of the engine's bounded draw (the six room draws): the absolute value first, then the remainder. At
    ///     the minimum int the result is 0 or negative.
    /// </summary>
    /// <param name="draw">The draw.</param>
    /// <param name="bound">The bound, at least 1.</param>
    /// <returns>0 to bound - 1, or 0 or a negative value at the minimum int.</returns>
    internal static int FormA(int draw, int bound)
    {
        return JavaInt.Remainder(JavaInt.Abs(draw), bound);
    }

    /// <summary>
    ///     Form B of the engine's bounded draw (the corridor elbow): the remainder first, then the absolute value; always
    ///     0 to bound - 1.
    /// </summary>
    /// <param name="draw">The draw.</param>
    /// <param name="bound">The bound, at least 1.</param>
    /// <returns>0 to bound - 1.</returns>
    internal static int FormB(int draw, int bound)
    {
        return JavaInt.Abs(JavaInt.Remainder(draw, bound));
    }

    /// <summary>One map's generation state: the cells, the listed points, the rooms and the counts.</summary>
    private sealed class Builder
    {
        private readonly byte[] _cells = new byte[Size * Size];
        private readonly Func<int> _nextInt;
        private readonly List<(int X, int Y)> _points = new(RoomCount + 2);
        private readonly TravelsGeneratorProfile _profile;
        private readonly ImmutableArray<TravelsRoom>.Builder _rooms =
            ImmutableArray.CreateBuilder<TravelsRoom>(RoomCount);
        private readonly TravelsCellBits _specialValue;

        /// <summary>Fills the grid with rock; no draw.</summary>
        public Builder(TravelsGeneratorProfile profile, int mapId, Func<int> nextInt)
        {
            _profile = profile;
            _nextInt = nextInt;
            _specialValue = profile.SpecialCellValue(mapId);
            Array.Fill(_cells, (byte)TravelsCellBits.Rock);
        }

        /// <summary>The draws taken so far.</summary>
        public int Draws { get; private set; }

        /// <summary>The room attempts made so far.</summary>
        public int Attempts { get; private set; }

        /// <summary>The special cell, once written.</summary>
        public TravelsCell? Special { get; private set; }

        /// <summary>The finished grid.</summary>
        public TravelsInteriorGrid Grid()
        {
            return new TravelsInteriorGrid(Size, _cells);
        }

        /// <summary>The accepted rooms in acceptance order.</summary>
        public ImmutableArray<TravelsRoom> Rooms()
        {
            return _rooms.ToImmutable();
        }

        /// <summary>
        ///     A door code's passage and point: a code of 1 to 4 carves its passage and lists the passage's inner end;
        ///     any other code does nothing. No draw.
        /// </summary>
        /// <returns>Null, or a refusal when the passage would leave the grid (not reachable).</returns>
        public string? OpenDoor(int code)
        {
            if (code is < (int)TravelsEdge.North or > (int)TravelsEdge.West)
            {
                return null;
            }

            var edge = (TravelsEdge)code;
            var passage = TravelsDungeonLayout.PassageCells(Size, edge, TravelsDungeonLayout.DoorwayDepth);
            if (Carve(passage.X, passage.Width, passage.Y, passage.Height) is { } refusal)
            {
                return refusal;
            }

            _points.Add(InnerEnd(passage, edge));
            return null;
        }

        /// <summary>The room loop, up to <see cref="RoomCount" /> accepted rooms, and the special cell.</summary>
        /// <returns>Null, or the refusal at the cap or at a room outside the grid.</returns>
        public string? PlaceRooms(int attemptCap)
        {
            var accepted = 0;
            var specialWritten = false;
            while (accepted < RoomCount)
            {
                if (Attempts == attemptCap)
                {
                    return string.Create(CultureInfo.InvariantCulture,
                        $"the room loop made {Attempts:N0} attempts and accepted {accepted} of {RoomCount} rooms; " +
                        $"the game's own loop has no limit, this port stops at {attemptCap:N0}");
                }

                Attempts++;
                var width = ShortestSide + FormA(Draw(), SideBound);
                var height = ShortestSide + FormA(Draw(), SideBound);
                var x0 = RoomLow + FormA(Draw(), RoomHigh - RoomLow + 1 - (width - 1));
                var y0 = RoomLow + FormA(Draw(), RoomHigh - RoomLow + 1 - (height - 1));
                var x1 = x0 + width - 1;
                var y1 = y0 + height - 1;
                var pointX = x0 + FormA(Draw(), width);
                var pointY = y0 + FormA(Draw(), height);
                if (!BoxHoldsNoOpenCell(x0, y0, x1, y1))
                {
                    continue;
                }

                if (x0 < 0 || y0 < 0 || x1 > Size - 1 || y1 > Size - 1)
                {
                    return string.Create(CultureInfo.InvariantCulture,
                        $"attempt {Attempts:N0} draws a room at x {x0} to {x1}, y {y0} to {y1}, outside the 35 x 35 " +
                        $"grid; the game's own generator fails on such a draw and builds no map");
                }

                if (Carve(x0, width, y0, height) is { } refusal)
                {
                    return refusal;
                }

                if (x1 != x0 && y1 != y0)
                {
                    _rooms.Add(new TravelsRoom(x0, y0, x1, y1, pointX, pointY));
                }

                accepted++;
                _points.Add((pointX, pointY));
                if (specialWritten || accepted < 2 || width < SpecialSide || height < SpecialSide)
                {
                    continue;
                }

                var centerX = x0 + width / 2;
                var centerY = y0 + height / 2;
                if (centerX == pointX && centerY == pointY)
                {
                    continue;
                }

                var at = TravelsInteriorGrid.Offset(Size, centerX, centerY);
                _cells[at] = (byte)(_cells[at] | (byte)_specialValue);
                Special = new TravelsCell(centerX, centerY);
                specialWritten = true;
            }

            return null;
        }

        /// <summary>
        ///     The corridor pass: each listed point, in order, joined to its nearest point not yet visited.
        /// </summary>
        /// <returns>Null, or a refusal when a corridor would leave the grid (not reachable).</returns>
        public string? JoinPoints()
        {
            var pool = new List<(int X, int Y)>(_points);
            var count = _points.Count;
            for (var index = 0; index < count; index++)
            {
                var from = _points[index];
                var best = int.MaxValue;
                (int X, int Y)? nearest = null;
                var removal = -1;
                for (var scan = 0; scan < pool.Count; scan++)
                {
                    var candidate = pool[scan];
                    if (candidate == from)
                    {
                        // The last equal entry is the one removed.
                        removal = scan;
                        continue;
                    }

                    var dx = candidate.X - from.X;
                    var dy = candidate.Y - from.Y;
                    var distance = unchecked(dx * dx + dy * dy);
                    if (distance < best)
                    {
                        best = distance;
                        nearest = candidate;
                    }
                }

                if (nearest is { } to && Corridor(from, to) is { } refusal)
                {
                    return refusal;
                }

                if (removal != -1)
                {
                    pool.RemoveAt(removal);
                }
            }

            return null;
        }

        /// <summary>The inner end of a door's passage, the point the engine lists for it.</summary>
        private static (int X, int Y) InnerEnd(TravelsCellRectangle passage, TravelsEdge edge)
        {
            return edge switch
            {
                TravelsEdge.North => (passage.X, passage.Y + passage.Height - 1),
                TravelsEdge.East => (passage.X, passage.Y),
                TravelsEdge.South => (passage.X, passage.Y),
                TravelsEdge.West => (passage.X + passage.Width - 1, passage.Y),
                _ => throw new ArgumentOutOfRangeException(nameof(edge))
            };
        }

        /// <summary>One draw from the source, counted.</summary>
        private int Draw()
        {
            Draws++;
            return _nextInt();
        }

        /// <summary>
        ///     The acceptance test: the room and a one-cell margin, each end clamped to the grid, scanned x outer and y
        ///     inner; false at the first cell whose value is exactly 0. A box whose high end stays below 0 is scanned
        ///     zero times and passes, as in the game.
        /// </summary>
        private bool BoxHoldsNoOpenCell(int x0, int y0, int x1, int y1)
        {
            var lowX = Math.Max(x0 - 1, 0);
            var highX = Math.Min(x1 + 1, Size - 1);
            var lowY = Math.Max(y0 - 1, 0);
            var highY = Math.Min(y1 + 1, Size - 1);
            for (var x = lowX; x <= highX; x++)
            {
                for (var y = lowY; y <= highY; y++)
                {
                    if (_cells[TravelsInteriorGrid.Offset(Size, x, y)] == (byte)TravelsCellBits.Open)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>
        ///     The L path between two points: one draw, then the horizontal leg first for 0 and the vertical leg first
        ///     for 1; each leg one carve from its lower coordinate, both ends and the elbow included.
        /// </summary>
        private string? Corridor((int X, int Y) from, (int X, int Y) to)
        {
            var elbow = FormB(Draw(), 2);
            var lowX = Math.Min(from.X, to.X);
            var spanX = JavaInt.Abs(from.X - to.X) + 1;
            var lowY = Math.Min(from.Y, to.Y);
            var spanY = JavaInt.Abs(from.Y - to.Y) + 1;
            if (elbow == 0)
            {
                if (Carve(lowX, spanX, from.Y, 1) is { } row)
                {
                    return row;
                }

                return Carve(to.X, 1, lowY, spanY);
            }

            if (Carve(from.X, 1, lowY, spanY) is { } column)
            {
                return column;
            }

            return Carve(lowX, spanX, to.Y, 1);
        }

        /// <summary>
        ///     The one carve of passages, rooms and corridors: x outer, y inner, every cell set to 0 unless the game's
        ///     guard keeps it. A rectangle that does not lie wholly in the grid writes nothing and is refused (the game's
        ///     generator fails there).
        /// </summary>
        private string? Carve(int x, int countX, int y, int countY)
        {
            if (x < 0 || y < 0 || x + countX > Size || y + countY > Size)
            {
                // Not reachable from the rooms (checked before their carve) nor from the passages and corridors, whose
                // points all lie in 0 to 34; kept so that no path writes outside the grid or produces another map.
                return string.Create(CultureInfo.InvariantCulture,
                    $"a carve at x {x} to {x + countX - 1}, y {y} to {y + countY - 1} leaves the 35 x 35 grid; " +
                    $"the game's own generator fails there and builds no map");
            }

            for (var column = x; column < x + countX; column++)
            {
                for (var row = y; row < y + countY; row++)
                {
                    var at = TravelsInteriorGrid.Offset(Size, column, row);
                    if (!_profile.Guards((TravelsCellBits)_cells[at]))
                    {
                        _cells[at] = (byte)TravelsCellBits.Open;
                    }
                }
            }

            return null;
        }
    }
}
