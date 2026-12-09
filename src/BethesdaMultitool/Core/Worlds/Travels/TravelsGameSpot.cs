using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     What the Game lens reads of the camera that draws one frame (design d20 3.6 j): the environment, the eye, the
///     forward direction and the projection kind. BMT's own mirror of Shared's <see cref="ScenePaletteLightLensFrame" />,
///     which the spot's lens control maps to this one (REQUEST-LENS).
/// </summary>
/// <param name="EnvironmentId">
///     The environment being drawn: carried for the shape of Shared's frame and not read, since the lens is a function
///     of the camera pose and the scene alone (D1).
/// </param>
/// <param name="Eye">The eye's world position.</param>
/// <param name="Forward">The forward direction, any nonzero length.</param>
/// <param name="IsPerspective">Whether the projection is a perspective one; an orthographic eye has no spot (D8).</param>
internal readonly record struct TravelsLensFrame(
    string EnvironmentId,
    Vector3 Eye,
    Vector3 Forward,
    bool IsPerspective);

/// <summary>
///     The Game lens's state for one frame (design d20 D4, 3.6 j), BMT's own mirror of Shared's
///     <see cref="ScenePaletteLightLensState" />, which the spot's lens control returns: how far the game's depth scale has eased toward a true perspective, the facing its bend
///     follows, and how far the game's side-wall pictures have eased out.
/// </summary>
/// <param name="Fade">0 at a game spot (the game's depth scale in full) to 1 (a true perspective).</param>
/// <param name="Ahead">The spot's facing direction, a unit axis; zero without a spot.</param>
/// <param name="ArtFade">0 where the side-wall pictures show in full to 1 where they are gone.</param>
internal readonly record struct TravelsLensState(float Fade, Vector3 Ahead, float ArtFade)
{
    /// <summary>
    ///     The state without a spot (D4's forced values, D8): an orthographic eye, or an eye in no usable cell. Fade 1,
    ///     no direction, art fade 1.
    /// </summary>
    public static TravelsLensState None { get; } = new(1f, Vector3.Zero, 1f);
}

/// <summary>
///     What one reading of a game spot found (design d20 D2, D4): the spot, the five quantities the ease reads and the
///     state they give.
/// </summary>
/// <param name="Place">The spot: its map, its cell in that map and the facing (1 north to 4 west).</param>
/// <param name="CanonicalEye">The spot's eye: where the game lens's pose stands, at the shown map's eye height.</param>
/// <param name="Yaw">The level turn from the facing to the level forward, in radians, positive to the right.</param>
/// <param name="Pitch">The forward direction's angle above level, in radians, positive up.</param>
/// <param name="Side">The eye's offset from the spot's eye toward the facing's right, in units.</param>
/// <param name="Height">The eye's height above the shown map's eye height, in units.</param>
/// <param name="Along">The eye's offset from the spot's eye along the facing, in units.</param>
/// <param name="State">The lens state these give.</param>
internal readonly record struct TravelsGameSpotReading(
    TravelsScreenPlace Place,
    Vector3 CanonicalEye,
    double Yaw,
    double Pitch,
    double Side,
    double Height,
    double Along,
    TravelsLensState State);

/// <summary>
///     The game spots of one Stormhold or Dawnstar scene and the Game lens's ease away from them (design d20 D2, D4,
///     D8): for an eye and a forward direction, the nearest pose the game puts the player in among the scene's usable
///     cells, how far the eye has moved and turned off it, and the lens state that gives. Built once per scene from its
///     snapshot; immutable, pure and allocation-free to read, so a live view and a capture may read one at once.
/// </summary>
/// <remarks>
///     <para>
///         <b>The facing</b> is <see cref="TravelsScreenPlaces.Facing" /> (the level direction's larger component, a tie
///         going to north or south, pitch ignored); its direction is <see cref="TravelsWorldSceneBuilder.Forward" />,
///         and its right is that direction crossed with up: east facing north, south facing east, west facing south and
///         north facing west.
///     </para>
///     <para>
///         <b>The spot.</b> A cell's canonical eye for a facing is where the game lens's pose stands
///         (<see cref="TravelsSceneCamera.LensPose" />): the cell's middle moved
///         <see cref="TravelsSceneUnits.HalfCell" /> - <see cref="TravelsSceneCamera.BackEdgeClearance" /> (47)
///         units back against the facing, at the shown map's eye height. For one facing those eyes lie on a 144-unit
///         lattice, so the nearest to an eye is the one of the cell holding the eye moved 47 units along the facing.
///         That cell is the spot's when it is usable; otherwise the eye's own cell is; and when the eye's own cell is
///         not usable there is no spot. A cell is usable when exactly one map of the scene holds it (the hub's corner
///         squares, which two maps beyond neighboring edges hold, are not), its value has no rock bit (the rule is rock
///         only: a person, a monster, a chest or any other object bit does not refuse it), and its map's art eye height
///         and background picture are the shown map's, whose background the lens shows.
///     </para>
///     <para>
///         <b>The ease.</b> With E the eye and P the spot's eye, the quantities are the yaw (the level angle from the
///         facing to the level forward, positive to the right), the pitch (the arcsine of the normalized forward's up
///         part), the side offset l = (E - P) . right, the height h = E.y - e (e the shown map's eye height) and the
///         offset along the facing a = (E - P) . facing. Each eases as S(q) = 1 - smoothstep(q0, q1, |q|): 1 up to its
///         plateau q0, 0 from its gone value q1 (the constants below; the height's gone value is a share of e). The
///         fade is one minus the PRODUCT of S over the yaw, the pitch, l and h, so any one of them can end the lens; the
///         art fade is one minus the product of the art's S over a, l and h; the direction is the facing's.
///     </para>
///     <para>
///         <b>No spot</b> (<see cref="TravelsLensState.None" />): an orthographic eye (the bend never reads the
///         projection), a non-finite eye or direction, a zero direction, an eye outside every map of the scene, or an
///         eye whose own cell is not usable.
///     </para>
///     <para>
///         <b>Cost.</b> Two lookups in tables built once over the box around the scene's maps, a few products and seven
///         smoothsteps (four for the fade, three for the art fade, over the five quantities); no allocation. Written
///         from design d20, itself from the clean-room specifications of the games' view (TRAVELS-3D S5, S6); nothing
///         is transliterated.
///     </para>
/// </remarks>
internal sealed class TravelsGameSpot : IScenePaletteLightLensControl
{
    /// <summary>The rule of the spot and its ease.</summary>
    public const string Rule = "bmt.travels.game-spot/1";

    /// <summary>The yaw up to which the geometry's ease stays 1, in degrees.</summary>
    public const double YawPlateauDegrees = 0.5;

    /// <summary>The yaw from which the geometry's ease is 0, in degrees.</summary>
    public const double YawGoneDegrees = 15;

    /// <summary>The pitch up to which the geometry's ease stays 1, in degrees.</summary>
    public const double PitchPlateauDegrees = 0.5;

    /// <summary>The pitch from which the geometry's ease is 0, in degrees.</summary>
    public const double PitchGoneDegrees = 10;

    /// <summary>The side offset up to which the geometry's ease stays 1, in units.</summary>
    public const double SidePlateauUnits = 2;

    /// <summary>The side offset from which the geometry's ease is 0, in units: a quarter cell.</summary>
    public const double SideGoneUnits = 36;

    /// <summary>The height offset up to which the geometry's ease stays 1, in units.</summary>
    public const double HeightPlateauUnits = 2;

    /// <summary>The height offset from which the geometry's ease is 0, a share of the shown map's eye height.</summary>
    public const double HeightGoneShare = 0.25;

    /// <summary>The offset along the facing up to which the side art's ease stays 1, in units.</summary>
    public const double ArtAlongPlateauUnits = 2;

    /// <summary>The offset along the facing from which the side art's ease is 0, in units.</summary>
    public const double ArtAlongGoneUnits = 24;

    /// <summary>The side or height offset up to which the side art's ease stays 1, in units.</summary>
    public const double ArtOffsetPlateauUnits = 1;

    /// <summary>The side or height offset from which the side art's ease is 0, in units.</summary>
    public const double ArtOffsetGoneUnits = 8;

    /// <summary><see cref="YawPlateauDegrees" /> in radians.</summary>
    public const double YawPlateauRadians = YawPlateauDegrees * Math.PI / 180;

    /// <summary><see cref="YawGoneDegrees" /> in radians.</summary>
    public const double YawGoneRadians = YawGoneDegrees * Math.PI / 180;

    /// <summary><see cref="PitchPlateauDegrees" /> in radians.</summary>
    public const double PitchPlateauRadians = PitchPlateauDegrees * Math.PI / 180;

    /// <summary><see cref="PitchGoneDegrees" /> in radians.</summary>
    public const double PitchGoneRadians = PitchGoneDegrees * Math.PI / 180;

    /// <summary>The most maps a spot takes: a cell's map is kept as an index in a signed byte.</summary>
    private const int MaximumParts = sbyte.MaxValue;

    /// <summary>The most scene cells the box around the maps may span.</summary>
    private const int MaximumBoxCells = 1 << 20;

    /// <summary>A box cell no map holds, or (once built) one two maps hold.</summary>
    private const sbyte NoPart = -1;

    /// <summary>A box cell two or more maps hold, while the tables are built.</summary>
    private const sbyte HeldTwice = -2;

    /// <summary>How far a canonical eye stands back from its cell's middle: 72 - 25 = 47 units.</summary>
    private const double Back = TravelsSceneUnits.HalfCell - (double)TravelsSceneCamera.BackEdgeClearance;

    private readonly TravelsSnapPart[] _parts;
    private readonly sbyte[] _partOf;
    private readonly bool[] _usable;
    private readonly int _west;
    private readonly int _north;
    private readonly int _columns;
    private readonly int _rows;
    private readonly double _heightGone;

    private TravelsGameSpot(TravelsSnapPart[] parts, sbyte[] partOf, bool[] usable, int west, int north, int columns,
        int rows, float eyeHeight, string floorPicture)
    {
        _parts = parts;
        _partOf = partOf;
        _usable = usable;
        _west = west;
        _north = north;
        _columns = columns;
        _rows = rows;
        MapId = parts[0].MapId;
        EyeHeight = eyeHeight;
        FloorPicture = floorPicture;
        _heightGone = (double)eyeHeight * HeightGoneShare;
    }

    /// <summary>The shown map's id.</summary>
    public int MapId { get; }

    /// <summary>The shown map's art eye height: every canonical eye stands at it.</summary>
    public float EyeHeight { get; }

    /// <summary>The shown map's background picture.</summary>
    public string FloorPicture { get; }

    /// <summary>The spots of a scene, from its snapshot's maps in claiming order.</summary>
    /// <param name="snapshot">The scene's snapshot.</param>
    /// <returns>The spots.</returns>
    /// <exception cref="ArgumentNullException">The snapshot is null.</exception>
    /// <exception cref="ArgumentException">As <see cref="Of" />.</exception>
    /// <exception cref="ArgumentOutOfRangeException">As <see cref="Of" />.</exception>
    public static TravelsGameSpot For(TravelsSceneSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return Of(snapshot.ClaimingOrder());
    }

    /// <summary>The spots of a scene's maps (see the type remarks).</summary>
    /// <param name="parts">
    ///     The scene's maps in claiming order, the shown map first (<see cref="TravelsSceneSnapshot.ClaimingOrder" />).
    /// </param>
    /// <returns>The spots.</returns>
    /// <exception cref="ArgumentNullException">The list, a map's grid or a map's picture is null.</exception>
    /// <exception cref="ArgumentException">
    ///     The list is empty or holds more than 127 maps, a map's grid is not the size it is placed at, or the maps span
    ///     a box of more than 1,048,576 scene cells.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The shown map's eye height is not finite, or not above 8 units (the height's ease would have no room).
    /// </exception>
    public static TravelsGameSpot Of(IReadOnlyList<TravelsSnapshotPart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        if (parts.Count == 0)
        {
            throw new ArgumentException("A scene holds at least the map it shows.", nameof(parts));
        }

        if (parts.Count > MaximumParts)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A scene's spots take at most {MaximumParts} maps; {parts.Count} were given."), nameof(parts));
        }

        var placed = new TravelsSnapPart[parts.Count];
        var west = int.MaxValue;
        var north = int.MaxValue;
        var east = long.MinValue;
        var south = long.MinValue;
        for (var index = 0; index < parts.Count; index++)
        {
            var part = parts[index];
            ArgumentNullException.ThrowIfNull(part.Grid, nameof(parts));
            ArgumentNullException.ThrowIfNull(part.FloorPicture, nameof(parts));
            var at = part.Part;
            if (part.Grid.Size != at.Size)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                        $"Map {at.MapId} is placed {at.Size} cells a side, but its grid is {part.Grid.Size}."),
                    nameof(parts));
            }

            placed[index] = at;
            west = Math.Min(west, at.OriginX);
            north = Math.Min(north, at.OriginY);
            east = Math.Max(east, (long)at.OriginX + at.Size);
            south = Math.Max(south, (long)at.OriginY + at.Size);
        }

        var shown = parts[0];
        if (!float.IsFinite(shown.EyeHeight) || (double)shown.EyeHeight * HeightGoneShare <= HeightPlateauUnits)
        {
            throw new ArgumentOutOfRangeException(nameof(parts), string.Create(CultureInfo.InvariantCulture,
                $"The shown map's eye height {shown.EyeHeight} leaves the height's ease no room: it must be finite " +
                $"and above {HeightPlateauUnits / HeightGoneShare} units."));
        }

        var columns = east - west;
        var rows = south - north;
        if (columns > MaximumBoxCells || rows > MaximumBoxCells || columns * rows > MaximumBoxCells)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"The maps span {columns} x {rows} scene cells; a scene's spots take at most {MaximumBoxCells}."),
                nameof(parts));
        }

        var width = (int)columns;
        var partOf = new sbyte[width * (int)rows];
        Array.Fill(partOf, NoPart);
        for (var index = 0; index < placed.Length; index++)
        {
            var at = placed[index];
            for (var y = 0; y < at.Size; y++)
            {
                for (var x = 0; x < at.Size; x++)
                {
                    var cell = BoxCell(at, x, y, west, north, width);
                    partOf[cell] = partOf[cell] == NoPart ? (sbyte)index : HeldTwice;
                }
            }
        }

        var usable = new bool[partOf.Length];
        for (var index = 0; index < placed.Length; index++)
        {
            var part = parts[index];
            if (!part.EyeHeight.Equals(shown.EyeHeight) ||
                !string.Equals(part.FloorPicture, shown.FloorPicture, StringComparison.Ordinal))
            {
                // A map with other art: the lens shows the shown map's background, so none of its cells is a spot.
                continue;
            }

            var at = placed[index];
            for (var y = 0; y < at.Size; y++)
            {
                for (var x = 0; x < at.Size; x++)
                {
                    // Rock only: the grid is read d[x][y] (x east, y south), and no object bit refuses a cell.
                    var cell = BoxCell(at, x, y, west, north, width);
                    if (partOf[cell] == index && (part.Grid[x, y] & TravelsCellBits.Rock) == 0)
                    {
                        usable[cell] = true;
                    }
                }
            }
        }

        for (var cell = 0; cell < partOf.Length; cell++)
        {
            if (partOf[cell] == HeldTwice)
            {
                partOf[cell] = NoPart;
            }
        }

        return new TravelsGameSpot(placed, partOf, usable, west, north, width, (int)rows, shown.EyeHeight,
            shown.FloorPicture);
    }

    /// <summary>
    ///     The lens state for a camera (see the type remarks): <see cref="TravelsLensState.None" /> without a spot.
    /// </summary>
    /// <param name="frame">The camera's eye, forward direction and projection kind.</param>
    /// <returns>The state.</returns>
    public TravelsLensState Evaluate(in TravelsLensFrame frame)
    {
        return Read(frame.Eye, frame.Forward, frame.IsPerspective) is { } reading
            ? reading.State
            : TravelsLensState.None;
    }

    /// <summary>
    ///     The lens state Shared's palette-light draw reads at its camera (REQUEST-LENS): the state of
    ///     <see cref="Evaluate(in TravelsLensFrame)" /> for the same eye, direction and projection, as Shared's type.
    /// </summary>
    /// <param name="frame">The draw's environment and uncorrected camera.</param>
    /// <returns>The state.</returns>
    ScenePaletteLightLensState IScenePaletteLightLensControl.Evaluate(in ScenePaletteLightLensFrame frame)
    {
        var state = Evaluate(new TravelsLensFrame(frame.EnvironmentId, frame.Eye, frame.Forward, frame.IsPerspective));
        return new ScenePaletteLightLensState(state.Fade, state.Ahead, state.ArtFade);
    }

    /// <summary>The spot of a camera and the quantities the ease reads there (see the type remarks), or null.</summary>
    /// <param name="eye">The eye's world position.</param>
    /// <param name="forward">The forward direction, any nonzero length.</param>
    /// <param name="isPerspective">Whether the projection is a perspective one.</param>
    /// <returns>The reading, or null when there is no spot.</returns>
    public TravelsGameSpotReading? Read(Vector3 eye, Vector3 forward, bool isPerspective)
    {
        if (!isPerspective || !IsFinite(eye) || !IsFinite(forward))
        {
            return null;
        }

        double forwardX = forward.X;
        double forwardY = forward.Y;
        double forwardZ = forward.Z;
        var length = Math.Sqrt(forwardX * forwardX + forwardY * forwardY + forwardZ * forwardZ);
        if (!(length > 0))
        {
            return null;
        }

        var facing = TravelsScreenPlaces.Facing(forward);
        var direction = TravelsWorldSceneBuilder.Forward(facing);
        double aheadX = direction.X;
        double aheadZ = direction.Z;
        var rightX = -aheadZ;
        var rightZ = aheadX;
        double eyeX = eye.X;
        double eyeY = eye.Y;
        double eyeZ = eye.Z;

        // D2: the eye's own cell, and the cell holding the eye moved 47 units along the facing, whose canonical eye is
        // the nearest for this facing. The nearer usable one wins; with no usable own cell there is no spot.
        var column = Math.Floor(eyeX / TravelsSceneUnits.CellUnits);
        var row = Math.Floor(eyeZ / TravelsSceneUnits.CellUnits);
        var cell = BoxIndex(column, row);
        if (cell < 0 || !_usable[cell])
        {
            return null;
        }

        var aheadColumn = Math.Floor((eyeX + Back * aheadX) / TravelsSceneUnits.CellUnits);
        var aheadRow = Math.Floor((eyeZ + Back * aheadZ) / TravelsSceneUnits.CellUnits);
        var ahead = BoxIndex(aheadColumn, aheadRow);
        if (ahead >= 0 && _usable[ahead])
        {
            cell = ahead;
            column = aheadColumn;
            row = aheadRow;
        }

        // The canonical eye (TravelsSceneCamera.LensPose's lattice), worked out here so that a reading allocates nothing.
        var spotX = (double)TravelsSceneUnits.CellUnits * column + TravelsSceneUnits.HalfCell - Back * aheadX;
        var spotZ = (double)TravelsSceneUnits.CellUnits * row + TravelsSceneUnits.HalfCell - Back * aheadZ;
        var offsetX = eyeX - spotX;
        var offsetZ = eyeZ - spotZ;
        var side = offsetX * rightX + offsetZ * rightZ;
        var along = offsetX * aheadX + offsetZ * aheadZ;
        var height = eyeY - EyeHeight;
        var yaw = Math.Atan2(forwardX * rightX + forwardZ * rightZ, forwardX * aheadX + forwardZ * aheadZ);
        var pitch = Math.Asin(Math.Clamp(forwardY / length, -1, 1));

        // D4: each fade is one minus a PRODUCT of eases, so any one quantity can end it.
        var fade = 1 - Ease(Math.Abs(yaw), YawPlateauRadians, YawGoneRadians) *
            Ease(Math.Abs(pitch), PitchPlateauRadians, PitchGoneRadians) *
            Ease(Math.Abs(side), SidePlateauUnits, SideGoneUnits) *
            Ease(Math.Abs(height), HeightPlateauUnits, _heightGone);
        var artFade = 1 - Ease(Math.Abs(along), ArtAlongPlateauUnits, ArtAlongGoneUnits) *
            Ease(Math.Abs(side), ArtOffsetPlateauUnits, ArtOffsetGoneUnits) *
            Ease(Math.Abs(height), ArtOffsetPlateauUnits, ArtOffsetGoneUnits);

        var part = _parts[_partOf[cell]];
        var place = new TravelsScreenPlace(part.MapId, (int)(column - part.OriginX), (int)(row - part.OriginY), facing);
        var state = new TravelsLensState((float)fade, direction, (float)artFade);
        return new TravelsGameSpotReading(place, new Vector3((float)spotX, EyeHeight, (float)spotZ), yaw, pitch, side,
            height, along, state);
    }

    /// <summary>
    ///     The ease S of design d20 D4: 1 - smoothstep(plateau, gone, magnitude), so exactly 1 up to the plateau and
    ///     exactly 0 from the gone value, with no kink at either end.
    /// </summary>
    /// <param name="magnitude">The quantity's magnitude, 0 or more.</param>
    /// <param name="plateau">The magnitude up to which the ease is 1.</param>
    /// <param name="gone">The magnitude from which the ease is 0, above the plateau.</param>
    /// <returns>The ease, 0 to 1.</returns>
    internal static double Ease(double magnitude, double plateau, double gone)
    {
        var u = Math.Clamp((magnitude - plateau) / (gone - plateau), 0, 1);
        return 1 - u * u * (3 - 2 * u);
    }

    /// <summary>Whether every component of a vector is finite.</summary>
    private static bool IsFinite(Vector3 vector)
    {
        return float.IsFinite(vector.X) && float.IsFinite(vector.Y) && float.IsFinite(vector.Z);
    }

    /// <summary>The box index of a map's cell (x, y).</summary>
    private static int BoxCell(TravelsSnapPart at, int x, int y, int west, int north, int width)
    {
        return (int)((long)at.OriginY + y - north) * width + (int)((long)at.OriginX + x - west);
    }

    /// <summary>
    ///     The box index of a scene cell, or -1 outside the box. The cell numbers are compared as doubles first, so an
    ///     eye far outside the scene never reaches an integer cast.
    /// </summary>
    private int BoxIndex(double column, double row)
    {
        var x = column - _west;
        var y = row - _north;
        if (!(x >= 0 && x < _columns && y >= 0 && y < _rows))
        {
            return -1;
        }

        return (int)y * _columns + (int)x;
    }
}
