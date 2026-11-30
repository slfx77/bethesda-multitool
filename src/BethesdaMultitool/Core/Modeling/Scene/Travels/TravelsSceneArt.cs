using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>A rectangle cut from one view picture, its pixels copied as they are.</summary>
/// <param name="Picture">The source picture's name.</param>
/// <param name="X">The first column of the cut in the picture.</param>
/// <param name="Y">The first row of the cut in the picture.</param>
/// <param name="Width">The columns of the cut.</param>
/// <param name="Height">The rows of the cut.</param>
/// <param name="Rgba">The cut's own copy of its pixels: r, g, b, a, row-major, top row first.</param>
/// <param name="HasTransparency">Whether any pixel of the cut has alpha 0.</param>
/// <param name="PictureSha256">The lower-case hex SHA-256 of the whole source picture's decoded RGBA bytes.</param>
internal sealed record TravelsSceneCut(
    string Picture,
    int X,
    int Y,
    int Width,
    int Height,
    byte[] Rgba,
    bool HasTransparency,
    string PictureSha256)
{
    /// <summary>The last column of the cut in the picture.</summary>
    public int LastColumn => X + Width - 1;

    /// <summary>The last row of the cut in the picture.</summary>
    public int LastRow => Y + Height - 1;
}

/// <summary>A derived flat color.</summary>
/// <param name="R">Red.</param>
/// <param name="G">Green.</param>
/// <param name="B">Blue.</param>
internal readonly record struct TravelsSceneColor(byte R, byte G, byte B);

/// <summary>The numbers the geometry of a map takes from its art.</summary>
/// <param name="WallHeight">The wall height in units.</param>
/// <param name="WallTileWidth">The wall face's width in texels (a wall's repeat does not depend on it).</param>
/// <param name="ClosingTileWidth">The closing face picture's width in texels.</param>
/// <param name="HasGate">Whether the game has a gate picture.</param>
/// <param name="GateBottom">The gate's lowest Y in units, 0 without a gate.</param>
/// <param name="GateTop">The gate's highest Y in units, 0 without a gate.</param>
/// <param name="GateTileWidth">The gate tile's width in texels, 0 without a gate.</param>
/// <param name="WallRepeat">
///     How many times a wall face repeats its picture across a cell: a whole number of at least 1, since a face's u
///     runs from 0 to the repeat and a fraction would break the picture at every cell edge (the geometry refuses a
///     repeat below 1).
/// </param>
internal sealed record TravelsSceneMetrics(
    float WallHeight,
    int WallTileWidth,
    int ClosingTileWidth,
    bool HasGate,
    float GateBottom,
    float GateTop,
    int GateTileWidth,
    int WallRepeat)
{
    /// <summary>
    ///     How much of the wall image's width a wall face spans across a cell when that is not the whole repeat: under
    ///     the game lens the image is an atlas and a face spans its ordinary half
    ///     (<see cref="TravelsSceneWallFace.Span" />); null for <see cref="WallRepeat" />.
    /// </summary>
    public float? WallSpan { get; init; }
}

/// <summary>
///     The art of one Stormhold or Dawnstar map model, cut from the install's own view pictures, and the numbers derived
///     from it: the wall tile, the gate, the closing face picture, the wall and eye heights, the horizon, the
///     floor and ceiling tiles, and the floor and ceiling colors.
/// </summary>
/// <remarks>
///     <para>
///         <b>Which pictures.</b> The wall sheet and the background picture are picked by the map the viewer stands in
///         (Dawnstar's town takes <c>wallsr.png</c> over <c>floor3.png</c>, its dungeons <c>wallsi.png</c> over
///         <c>floorIce.png</c>; Stormhold always <c>newwallsnok.png</c> over its <c>floor3.png</c>), and only Dawnstar
///         has a gate picture (S6 2.3, 2.4, 8). The pictures and sheet columns taken here are those the games draw: the
///         view rules were compared on 2026-11-15 with frames captured from both running games, at 41 positions in the
///         town or camp and map 2, with no differing pixel outside the games' overlays. Everything this type derives
///         from the cut (the heights, the colors) is this reader's derivation, not a value of the games.
///     </para>
///     <para>
///         <b>The reference tile</b> is the front face two cells ahead, piece 1 (S6 6.1): its first sheet column is the
///         piece's source column, its width 36 texels where the game draws both halves of a front tile (Dawnstar, S6
///         6.3) and 18 where it draws one strip (Stormhold, S6 6.2), its rows the first to the last row in which any of
///         those columns has an opaque pixel. The cut keeps every pixel as it is, transparent ones included. The wall
///         height is its row count (DERIVED): one unit a screen row of that face, which the game draws unscaled, as a
///         cell is 144 units (eight 18-pixel columns).
///     </para>
///     <para>
///         <b>The eye.</b> The face three cells ahead (piece 2) is measured by the same rule. Its top edge lies a rows
///         lower and its bottom edge b rows higher than the reference face's; continued linearly the two edges meet at
///         the art's horizon, which stands b / (a + b) of the wall height above the floor (DERIVED; the art is drawn by
///         hand, so this is a linear fit, not a value of the games).
///     </para>
///     <para>
///         <b>The wall face</b> (<see cref="WallFace" />, rule <see cref="WallFaceRule" />). Every wall face of a map
///         draws one picture, decided per wall sheet by a table, <see cref="WallFaceOf" />, one entry a sheet: the
///         game's front pieces as they are (<see cref="TravelsSceneWallFaceKind.Cut" />), the side wall flattened by
///         its brick lines (<see cref="TravelsSceneWallFaceKind.Flattened" />, <see cref="TravelsSceneSideWall" />,
///         drawn <see cref="TravelsSceneLook.FlatWallRepeat" /> times a cell), or the side wall flattened between its
///         own top and bottom edges (<see cref="TravelsSceneWallFaceKind.FlattenedIce" />,
///         <see cref="TravelsSceneIceWall" />, the tile followed by its mirror image, drawn
///         <see cref="TravelsSceneLook.IceWallRepeat" /> times a cell). Stormhold's <c>newwallsnok.png</c> draws its
///         strip two cells ahead, whose far strip draws the same four brick courses (measured); Dawnstar's town brick
///         <c>wallsr.png</c> its side wall flattened by its brick lines; Dawnstar's ice <c>wallsi.png</c>, which draws
///         no brick courses, its side wall flattened by its edges. A flattened face is DERIVED: the art is the game's
///         (every texel a sheet pixel, scaled in brightness on a brick sheet, unchanged on the ice) and the leveling,
///         the spacing, the cut, the evening, the mirror image and the repeat are this app's; the games draw no flat
///         wall. The table names the rule and the art confirms it: each rule refuses the other's art by the brick
///         search's whole-wall share (one half or more draws courses). Where a flattening refuses a sheet, its faces
///         keep the cut of the game's front pieces (Stormhold the reference tile, Dawnstar its far wall), the
///         refusal's words kept in <see cref="TravelsSceneWallFace.Refusal" />: the art is not refused for it. The far
///         wall is the 18 columns of piece 3 (S6 6.2) in the rows every column fills, where most of those columns are
///         opaque on exactly those rows; else, for Stormhold only, the same run one column to the left, where its
///         sheet holds the block its cut overlaps (S6 6.2: the cut's last column is the side kite's); else refused
///         (<see cref="FarWall" />). Everything else stays the reference tile's: the wall height, the eye, the
///         horizon, the closing face, the gate's columns and the floor and ceiling tiles.
///     </para>
///     <para>
///         <b>The gate</b> (Dawnstar) is cut from the same columns of the gate picture by the same rule; the game draws
///         it 8 rows lower than a wall (S6 7.2, 8 items 3 and 4), so screen row r of it covers Y from B - r to
///         B + 1 - r, B being the reference tile's last row.
///     </para>
///     <para>
///         <b>Closing face, floor and ceiling.</b> The games have no floor or ceiling picture: they draw one background
///         picture behind the walls (S6 3 item 3). The closing face picture is that background's columns 0 to 35 in the
///         reference tile's rows. The ceiling color is the mean of every pixel of the background's rows above the
///         reference tile, the floor color the mean of its rows below it down to the view's last row, 155 (S6 1.2); each
///         channel (sum + count / 2) / count, rounded half up (recipe
///         <c>bmt.travels.background-beside-reference-face/1</c>, a presentation choice). The model no longer draws
///         them: they stay as a measurement of the background picture, which the retail tests pin.
///     </para>
///     <para>
///         <b>The horizon and the tiles</b> (<see cref="TravelsSceneLook" />). The horizon row is the wall tile's
///         first row plus the wall height less the eye height, top + H a / (a + b) exactly. The floor and ceiling
///         tiles are the background picture's rows unprojected about it (recipe
///         <c>bmt.travels.background-unprojected/1</c>, DERIVED), cut here with the rest of the art.
///     </para>
///     <para>
///         <b>Refusals.</b> A picture on which a rule finds nothing to measure is refused
///         (<see cref="InvalidDataException" />), never filled in: it means the install's pictures are not those the
///         rules were measured on. Every multi-byte field of these games is BIG-endian; none is read here, as the
///         pictures arrive decoded. Written from the clean-room specification of the games' view code (TRAVELS-3D S6),
///         itself read from the games' classes with <c>javap</c> as a behavior oracle; nothing is transliterated.
///     </para>
/// </remarks>
internal sealed class TravelsSceneArt
{
    /// <summary>The piece of the front face two cells ahead.</summary>
    public const int ReferencePiece = 1; // S6 6.1: front, two cells ahead

    /// <summary>The piece of the front face three cells ahead.</summary>
    public const int FarPiece = 2; // S6 6.1: front, three cells ahead

    /// <summary>The piece of the front face four cells ahead, the game's far wall.</summary>
    public const int FarWallPiece = 3; // S6 6.1: front, four cells ahead

    /// <summary>The rule of the picture a wall face draws.</summary>
    public const string WallFaceRule = "bmt.travels.wall-face/2";

    /// <summary>The recipe of every cut image.</summary>
    public const string CutRecipe = "bmt.travels.picture-cut/1";

    /// <summary>The recipe of the floor and ceiling colors.</summary>
    public const string ColorRecipe = "bmt.travels.background-beside-reference-face/1";

    /// <summary>The rule of the wall height.</summary>
    public const string WallHeightRule = "bmt.travels.wall-height/1";

    /// <summary>The rule of the eye height.</summary>
    public const string EyeHeightRule = "bmt.travels.eye-height/1";

    // The sheets the table of WallFaceOf names, one entry each.
    private const string StormholdBrickSheet = "newwallsnok.png";

    private const string TownBrickSheet = "wallsr.png";

    private const string IceSheet = "wallsi.png";

    // The flattenings already tried, per pictures store, per sheet and kind: every map of a sheet reuses one outcome,
    // and an entry lives as long as its pictures do.
    private static readonly ConditionalWeakTable<TravelsViewPictures,
        ConcurrentDictionary<(string Sheet, TravelsSceneWallFaceKind Kind), Lazy<FlatteningOutcome>>> Flattenings =
        new();

    private readonly Lazy<TravelsSceneWallFace> _wallFace;

    private readonly Lazy<TravelsSceneMetrics> _metrics;

    private TravelsSceneArt(TravelsViewGame game, int viewerMapId, TravelsSceneCut wall, TravelsSceneCut? gate,
        TravelsSceneCut closing, (int First, int Last) far, string floorPicture, (int First, int Last) floorRows,
        TravelsSceneColor ceiling, TravelsSceneColor floor, float eyeHeight, float gateBottom, float gateTop,
        (TravelsSceneTile Floor, TravelsSceneTile Ceiling) tiles, Func<TravelsSceneWallFace> wallFace)
    {
        Game = game;
        ViewerMapId = viewerMapId;
        Wall = wall;
        _wallFace = new Lazy<TravelsSceneWallFace>(wallFace, LazyThreadSafetyMode.ExecutionAndPublication);
        Gate = gate;
        Closing = closing;
        FarFirstRow = far.First;
        FarLastRow = far.Last;
        FloorPicture = floorPicture;
        FloorFirstRow = floorRows.First;
        FloorLastRow = floorRows.Last;
        Ceiling = ceiling;
        Floor = floor;
        WallHeight = wall.Height;
        EyeHeight = eyeHeight;
        GateBottom = gateBottom;
        GateTop = gateTop;
        Horizon = tiles.Floor.Horizon;
        FloorTile = tiles.Floor;
        CeilingTile = tiles.Ceiling;
        // The metrics carry the face's width and repeat, so they are made with the face, at their first read.
        _metrics = new Lazy<TravelsSceneMetrics>(MakeMetrics, LazyThreadSafetyMode.ExecutionAndPublication);
    }

    /// <summary>
    ///     The metrics, made at their first read: the face's width and repeat, and under the game lens the face's span
    ///     of its atlas (<see cref="TravelsSceneWallFace.Span" />).
    /// </summary>
    private TravelsSceneMetrics MakeMetrics()
    {
        var face = WallFace;
        float? span = null;
        if (face.LensArt is not null)
        {
            span = face.Span;
        }

        return new TravelsSceneMetrics(WallHeight, face.Width, Closing.Width, Gate is not null, GateBottom, GateTop,
            Gate?.Width ?? 0, face.Repeat) { WallSpan = span };
    }

    /// <summary>The game.</summary>
    public TravelsViewGame Game { get; }

    /// <summary>The map the viewer stands in, which picks the wall sheet and the background picture.</summary>
    public int ViewerMapId { get; }

    /// <summary>The reference wall tile.</summary>
    public TravelsSceneCut Wall { get; }

    /// <summary>
    ///     The picture every wall face draws and its repeat (see the type remarks), as the table of
    ///     <see cref="WallFaceOf" /> names it: a cut of the game's front pieces, the brick side wall flattened, or the
    ///     ice side wall flattened; the cut where a flattening refuses the sheet. Made at its first read (the game's
    ///     screen and the walk read no wall face), its flattening tried once per sheet of one pictures store.
    /// </summary>
    public TravelsSceneWallFace WallFace => _wallFace.Value;

    /// <summary>
    ///     The piece a cut <see cref="WallFace" /> was cut from: <see cref="FarWallPiece" /> or
    ///     <see cref="ReferencePiece" />; 0 for a flattened face.
    /// </summary>
    public int WallFacePiece => WallFace.CutPiece;

    /// <summary>Whether <see cref="WallFace" /> has been made (for the tests of its first read).</summary>
    internal bool IsWallFaceMade => _wallFace.IsValueCreated;

    /// <summary>The gate tile, or null when the game has no gate picture.</summary>
    public TravelsSceneCut? Gate { get; }

    /// <summary>The closing face picture: the background's columns 0 to 35 in the wall tile's rows.</summary>
    public TravelsSceneCut Closing { get; }

    /// <summary>The first opaque row of the face three cells ahead.</summary>
    public int FarFirstRow { get; }

    /// <summary>The last opaque row of the face three cells ahead.</summary>
    public int FarLastRow { get; }

    /// <summary>The background picture's name.</summary>
    public string FloorPicture { get; }

    /// <summary>The first background row of the floor color: the wall tile's last row plus one.</summary>
    public int FloorFirstRow { get; }

    /// <summary>The last background row of the floor color: row 155, or the picture's last if shorter.</summary>
    public int FloorLastRow { get; }

    /// <summary>The ceiling color.</summary>
    public TravelsSceneColor Ceiling { get; }

    /// <summary>The floor color.</summary>
    public TravelsSceneColor Floor { get; }

    /// <summary>The wall height in units: the wall tile's rows.</summary>
    public float WallHeight { get; }

    /// <summary>The eye height in units (see the type remarks).</summary>
    public float EyeHeight { get; }

    /// <summary>The game's horizon row: the wall tile's first row plus the wall height less the eye height.</summary>
    public double Horizon { get; }

    /// <summary>The floor tile, unprojected from the background picture (<see cref="TravelsSceneLook" />).</summary>
    public TravelsSceneTile FloorTile { get; }

    /// <summary>The ceiling tile, unprojected from the background picture (<see cref="TravelsSceneLook" />).</summary>
    public TravelsSceneTile CeilingTile { get; }

    /// <summary>The gate's lowest Y in units, 0 without a gate.</summary>
    public float GateBottom { get; }

    /// <summary>The gate's highest Y in units, 0 without a gate.</summary>
    public float GateTop { get; }

    /// <summary>
    ///     The numbers the geometry takes; made at their first read, with the wall face whose width and repeat they
    ///     carry.
    /// </summary>
    public TravelsSceneMetrics Metrics => _metrics.Value;

    /// <summary>Cuts the art of a map from a game's view pictures (see the type remarks).</summary>
    /// <param name="pictures">The game's view pictures.</param>
    /// <param name="viewerMapId">The 1-based id of the map being modeled, the map the viewer stands in.</param>
    /// <returns>The art.</returns>
    /// <exception cref="ArgumentNullException">The pictures are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The map id is below 1.</exception>
    /// <exception cref="InvalidDataException">A rule finds nothing to measure on the pictures.</exception>
    public static TravelsSceneArt Cut(TravelsViewPictures pictures, int viewerMapId)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        var game = pictures.Game;
        var wallName = game.WallPicture(viewerMapId);
        var wallSheet = pictures[wallName];
        var start = game.WallSource(ReferencePiece, false).Start;
        var width = TravelsViewTable.ColumnWidth;
        if (game.SplitsFrontTiles)
        {
            width = 2 * TravelsViewTable.ColumnWidth; // S6 6.3: both halves of a 36-pixel front tile
        }

        var (top, bottom) = OpaqueRows(wallSheet, start, width, game.Title, "wall tile two cells ahead");
        var wall = Crop(wallSheet, start, top, width, bottom - top + 1);
        var farStart = game.WallSource(FarPiece, false).Start;
        var far = OpaqueRows(wallSheet, farStart, width, game.Title, "wall tile three cells ahead");
        var a = far.First - top;
        var b = bottom - far.Last;
        if (a <= 0 || b <= 0)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"The faces two and three cells ahead (rows {top} to {bottom} and {far.First} to {far.Last} of " +
                $"{wallName}) do not narrow toward a horizon, so no eye height follows from them."));
        }

        var eyeHeight = (float)((double)wall.Height * b / (a + b));
        var floorName = game.FloorPicture(viewerMapId);
        var floor = pictures[floorName];
        var floorFirst = bottom + 1;
        var floorLast = Math.Min(TravelsViewTable.Height, floor.Height) - 1; // S6 1.2: view rows 0 to 155
        if (top == 0)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"The wall tile starts at row 0 of {wallName}, so no background row lies above it to give the " +
                $"ceiling color."));
        }

        if (floorFirst > floorLast)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"The wall tile ends at row {bottom} of {wallName}; {floorName} has no row below it within the " +
                $"view's {TravelsViewTable.Height} rows to give the floor color."));
        }

        if (floor.Width < TravelsViewTable.FloorCopyWidth)
        {
            throw NarrowPicture(floor, 0, TravelsViewTable.FloorCopyWidth, game.Title, "background picture");
        }

        // S6 3 item 3: the background is copies of the floor picture's columns 0 to 35.
        var ceiling = Mean(floor, 0, top - 1);
        var floorColor = Mean(floor, floorFirst, floorLast);
        var closing = Crop(floor, 0, top, TravelsViewTable.FloorCopyWidth, bottom - top + 1);
        TravelsSceneCut? gate = null;
        var gateBottom = 0f;
        var gateTop = 0f;
        if (game.GatePicture is { } gateName)
        {
            // S6 8 items 3 and 4: the gate takes the reference tile's columns and is drawn 8 rows lower.
            var gateSheet = pictures[gateName];
            var (g0, g1) = OpaqueRows(gateSheet, start, width, game.Title, "gate");
            gate = Crop(gateSheet, start, g0, width, g1 - g0 + 1);
            gateBottom = bottom - g1 - TravelsViewTable.GateTop;
            gateTop = bottom + 1 - g0 - TravelsViewTable.GateTop;
            if (gateBottom < 0 || gateTop > wall.Height)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{gateName} rows {g0} to {g1}, drawn {TravelsViewTable.GateTop} rows down, reach outside the " +
                    $"wall's rows {top} to {bottom}."));
            }
        }

        // The picture a wall face draws, decided per sheet by the table (WallFaceOf). The cut of the game's front
        // pieces is made now, after every older refusal; a flattening only when a reader first asks for the face.
        var kind = WallFaceOf(game, wallName);
        var (cutPiece, frontCut) = CutOf(pictures, wall);

        // TravelsSceneLook: the background's rows unprojected about the horizon row, top + H a / (a + b), then evened
        // row by row so that the picture's darkening with distance does not repeat as a gradient in every cell.
        var tiles = (TravelsSceneLook.Evened(TravelsSceneLook.FloorTile(floor, top, wall.Height, a, b)),
            TravelsSceneLook.Evened(TravelsSceneLook.CeilingTile(floor, top, wall.Height, a, b)));
        return new TravelsSceneArt(game, viewerMapId, wall, gate, closing, far, floorName, (floorFirst, floorLast),
            ceiling, floorColor, eyeHeight, gateBottom, gateTop, tiles,
            () => Compose(pictures, wallName, kind, cutPiece, frontCut));
    }

    /// <summary>
    ///     This art with another wall face, every picture, row and number else the same; the metrics' wall tile width
    ///     and repeat are the face's, so they cannot disagree with it. <see cref="Cut(TravelsViewPictures, int)" />
    ///     gives the face the table names; this is the seam through which a test draws a map with a face of another
    ///     kind (<see cref="MakeWallFace" />), so that each flattening is tested whatever the table says.
    /// </summary>
    /// <param name="face">The face, of this art's wall sheet.</param>
    /// <returns>The art.</returns>
    /// <exception cref="ArgumentNullException">The face is null.</exception>
    /// <exception cref="ArgumentException">The face is of another sheet.</exception>
    internal TravelsSceneArt WithWallFace(TravelsSceneWallFace face)
    {
        ArgumentNullException.ThrowIfNull(face);
        if (!string.Equals(face.Picture, Wall.Picture, StringComparison.Ordinal))
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"The wall face is of {face.Picture}, not of this art's sheet {Wall.Picture}."), nameof(face));
        }

        return new TravelsSceneArt(Game, ViewerMapId, Wall, Gate, Closing, (FarFirstRow, FarLastRow), FloorPicture,
            (FloorFirstRow, FloorLastRow), Ceiling, Floor, EyeHeight, GateBottom, GateTop, (FloorTile, CeilingTile),
            () => face);
    }

    /// <summary>
    ///     This art with other floor and ceiling tiles (the game's depth scale takes its own,
    ///     Core/Worlds/Travels/TravelsGameLensTiles), every picture, row, number and the wall face else the same.
    /// </summary>
    /// <param name="tiles">The floor and ceiling tiles.</param>
    /// <returns>The art.</returns>
    /// <exception cref="ArgumentNullException">A tile is null.</exception>
    internal TravelsSceneArt WithTiles((TravelsSceneTile Floor, TravelsSceneTile Ceiling) tiles)
    {
        ArgumentNullException.ThrowIfNull(tiles.Floor);
        ArgumentNullException.ThrowIfNull(tiles.Ceiling);
        return new TravelsSceneArt(Game, ViewerMapId, Wall, Gate, Closing, (FarFirstRow, FarLastRow), FloorPicture,
            (FloorFirstRow, FloorLastRow), Ceiling, Floor, EyeHeight, GateBottom, GateTop, tiles, () => WallFace);
    }

    /// <summary>The first and the last row in which any pixel of a run of columns is opaque.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="start">The first column.</param>
    /// <param name="width">The columns.</param>
    /// <param name="title">The game's title, for the message.</param>
    /// <param name="role">What the columns are, for the message.</param>
    /// <returns>The two rows.</returns>
    /// <exception cref="InvalidDataException">Too narrow a picture, or no opaque pixel there.</exception>
    private static (int First, int Last) OpaqueRows(TravelsPicture picture, int start, int width, string title,
        string role)
    {
        if (start + width > picture.Width)
        {
            throw NarrowPicture(picture, start, width, title, role);
        }

        var first = -1;
        var last = -1;
        for (var y = 0; y < picture.Height; y++)
        {
            for (var x = start; x < start + width; x++)
            {
                if (!picture.IsTransparent(x, y))
                {
                    if (first < 0)
                    {
                        first = y;
                    }

                    last = y;
                    break;
                }
            }
        }

        if (first < 0)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{picture.Name} draws nothing in columns {start} to {start + width - 1}: {title}'s {role} has no " +
                $"opaque pixel there."));
        }

        return (first, last);
    }

    /// <summary>The refusal of a picture narrower than the columns a rule reads.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="start">The first column.</param>
    /// <param name="width">The columns.</param>
    /// <param name="title">The game's title.</param>
    /// <param name="role">What the columns are.</param>
    /// <returns>The exception.</returns>
    private static InvalidDataException NarrowPicture(TravelsPicture picture, int start, int width, string title,
        string role)
    {
        return new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
            $"{picture.Name} is {picture.Width} pixels wide; {title}'s {role} needs columns {start} to " +
            $"{start + width - 1}."));
    }

    /// <summary>What a wall sheet's faces draw: the table, one entry a sheet, the one place that decides it.</summary>
    /// <remarks>
    ///     Stormhold's <c>newwallsnok.png</c>: its side wall flattened by its brick lines (Flattened; the owner's
    ///     request of November 17, 2026, drawn from November 18 in place of the strip two cells ahead). Dawnstar's town brick
    ///     <c>wallsr.png</c>: its side wall flattened by its brick lines (Flattened). Dawnstar's ice <c>wallsi.png</c>:
    ///     its side wall flattened by its own edges (FlattenedIce). Any other sheet: Cut. A table, because whether art
    ///     draws brick courses is a reading of the art that three sheets cannot calibrate as a threshold; each rule
    ///     confirms it on the art and refuses the other's (see the type remarks).
    /// </remarks>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="sheet">The wall sheet's name, matched exactly (ordinal).</param>
    /// <returns>The kind of face the sheet's walls draw.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    public static TravelsSceneWallFaceKind WallFaceOf(TravelsViewGame game, string sheet)
    {
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(sheet);
        return game.Game switch
        {
            BethesdaGame.Stormhold when string.Equals(sheet, StormholdBrickSheet, StringComparison.Ordinal) =>
                TravelsSceneWallFaceKind.Flattened,
            BethesdaGame.Dawnstar when string.Equals(sheet, TownBrickSheet, StringComparison.Ordinal) =>
                TravelsSceneWallFaceKind.Flattened,
            BethesdaGame.Dawnstar when string.Equals(sheet, IceSheet, StringComparison.Ordinal) =>
                TravelsSceneWallFaceKind.FlattenedIce,
            BethesdaGame.Stormhold or BethesdaGame.Dawnstar => TravelsSceneWallFaceKind.Cut,
            _ => throw new ArgumentOutOfRangeException(nameof(game), game.Game,
                "Only Stormhold and Dawnstar share this engine.")
        };
    }

    /// <summary>
    ///     The picture a sheet's wall faces draw for a kind (see the type remarks).
    ///     <see cref="Cut(TravelsViewPictures, int)" /> calls it with the kind <see cref="WallFaceOf" /> names, a test
    ///     with any kind. A flattened face where the flattening holds; else the cut of the game's front pieces, with
    ///     the flattening's refusal in its own words when one was tried, or this method's own when the reference tile
    ///     is black (the brick rule's evening aims at its brightness). A refused flattening never refuses the art.
    /// </summary>
    /// <param name="pictures">The game's view pictures.</param>
    /// <param name="wall">The reference tile, cut from the wall sheet, which it names.</param>
    /// <param name="kind">The kind of face to make.</param>
    /// <returns>The face.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The kind is not a kind of wall face.</exception>
    /// <exception cref="InvalidDataException">The far wall a cut face needs is refused (<see cref="FarWall" />).</exception>
    internal static TravelsSceneWallFace MakeWallFace(TravelsViewPictures pictures, TravelsSceneCut wall,
        TravelsSceneWallFaceKind kind)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(wall);
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not a kind of wall face.");
        }

        var (piece, cut) = CutOf(pictures, wall);
        return Compose(pictures, wall.Picture, kind, piece, cut);
    }

    /// <summary>
    ///     The cut of the game's front pieces a sheet's cut face draws: Stormhold its reference tile, Dawnstar its far
    ///     wall (<see cref="FarWall" />).
    /// </summary>
    /// <param name="pictures">The game's view pictures.</param>
    /// <param name="wall">The reference tile, cut from the wall sheet, which it names.</param>
    /// <returns>The piece and the cut.</returns>
    /// <exception cref="InvalidDataException">The far wall is refused.</exception>
    private static (int Piece, TravelsSceneCut Cut) CutOf(TravelsViewPictures pictures, TravelsSceneCut wall)
    {
        var game = pictures.Game;
        var piece = CutPieceOf(game);
        if (piece == ReferencePiece)
        {
            return (piece, wall);
        }

        return (piece, FarWall(pictures[wall.Picture], game));
    }

    /// <summary>
    ///     The face of a kind over its cut: the cut itself for <see cref="TravelsSceneWallFaceKind.Cut" />; else the
    ///     flattening's face, tried once per sheet and kind of one pictures store and reused by every map of the sheet,
    ///     or, where it is refused, the cut with the refusal's words.
    /// </summary>
    /// <param name="pictures">The game's view pictures.</param>
    /// <param name="sheetName">The wall sheet's name.</param>
    /// <param name="kind">The kind of face.</param>
    /// <param name="piece">The piece the cut was cut from.</param>
    /// <param name="cut">The cut of the game's front pieces.</param>
    /// <returns>The face.</returns>
    private static TravelsSceneWallFace Compose(TravelsViewPictures pictures, string sheetName,
        TravelsSceneWallFaceKind kind, int piece, TravelsSceneCut cut)
    {
        string? refusal = null;
        if (kind != TravelsSceneWallFaceKind.Cut)
        {
            var sheets = Flattenings.GetValue(pictures,
                static _ => new ConcurrentDictionary<(string Sheet, TravelsSceneWallFaceKind Kind),
                    Lazy<FlatteningOutcome>>());
            var outcome = sheets.GetOrAdd((sheetName, kind), key => new Lazy<FlatteningOutcome>(
                () => Flatten(pictures, key.Sheet, key.Kind), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
            if (outcome.Face is { } face)
            {
                return face;
            }

            refusal = outcome.Refusal;
        }

        return TravelsSceneWallFace.OfCut(cut, piece, TravelsSceneLook.WallTileRepeat, refusal);
    }

    /// <summary>
    ///     One flattening of a sheet: the brick rule's face (a black reference tile refused here, in words, since the
    ///     evening aims at its brightness and refuses a target that is not positive with an argument exception) or the
    ///     ice rule's; a refusal of either rule's steps, each an <see cref="InvalidDataException" />, in its own words.
    /// </summary>
    /// <param name="pictures">The game's view pictures.</param>
    /// <param name="sheetName">The wall sheet's name.</param>
    /// <param name="kind">Flattened or FlattenedIce.</param>
    /// <returns>The face, or the refusal.</returns>
    private static FlatteningOutcome Flatten(TravelsViewPictures pictures, string sheetName,
        TravelsSceneWallFaceKind kind)
    {
        var game = pictures.Game;
        try
        {
            if (kind == TravelsSceneWallFaceKind.FlattenedIce)
            {
                return new FlatteningOutcome(TravelsSceneWallFace.OfIceTile(
                    TravelsSceneIceWall.Tile(pictures, game, sheetName), TravelsSceneLook.IceWallRepeat), null);
            }

            var target = TravelsSceneShade.PieceBrightness(pictures[sheetName], game, ReferencePiece);
            if (!(target > 0))
            {
                return new FlatteningOutcome(null, string.Create(CultureInfo.InvariantCulture,
                    $"{sheetName}: the face two cells ahead (piece {ReferencePiece}) is black, so the side wall " +
                    $"cannot be evened toward its brightness; it is not flattened."));
            }

            var face = TravelsSceneWallFace.OfTile(TravelsSceneSideWall.Tile(pictures, game, sheetName),
                TravelsSceneLook.FlatWallRepeat);

            // Since November 20, 2026 (the owner's review): the picture is the side wall flattened by its own edges,
            // one brick period, repeated so that a cell holds as many periods as the brick-lines tile gave it; where
            // the edge rule refuses, the brick-lines tile stays and the refusal is kept.
            try
            {
                face = face.WithEdges(TravelsSceneEdgeWall.Tile(pictures[sheetName], game),
                    TravelsSceneSideWall.TilePeriods * TravelsSceneLook.FlatWallRepeat);
            }
            catch (InvalidDataException exception)
            {
                face = face with { EdgesRefusal = exception.Message };
            }

            return new FlatteningOutcome(face, null);
        }
        catch (InvalidDataException exception)
        {
            // A refused flattening keeps the cut of the game's front pieces; the document states the refusal.
            return new FlatteningOutcome(null, exception.Message);
        }
    }

    /// <summary>
    ///     The piece a game's cut wall face draws: Dawnstar its far wall; Stormhold its strip two cells ahead, whose far
    ///     strip draws the same four brick courses (measured: correlation 0.70).
    /// </summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <returns><see cref="FarWallPiece" /> or <see cref="ReferencePiece" />.</returns>
    private static int CutPieceOf(TravelsViewGame game)
    {
        return game.Game == BethesdaGame.Dawnstar ? FarWallPiece : ReferencePiece;
    }

    /// <summary>What one flattening of a sheet gave: its face, or the refusal's words.</summary>
    /// <param name="Face">The flattened face, or null when refused.</param>
    /// <param name="Refusal">The refusal, or null when flattened.</param>
    private sealed record FlatteningOutcome(TravelsSceneWallFace? Face, string? Refusal);

    /// <summary>
    ///     The face four cells ahead as one block of 18 columns (see the type remarks): the 18 columns of piece 3 where
    ///     most of them are opaque on exactly the rows every one of them fills, else, for Stormhold only, the same
    ///     run one column to the left; the block's rows are those full rows, every pixel as it is.
    /// </summary>
    /// <remarks>
    ///     The run one column to the left is tried only where the front pieces are single 18-column strips
    ///     (<see cref="TravelsViewGame.SplitsFrontTiles" /> false: Stormhold, whose far art stands one column left of
    ///     the game's cut, S6 6.2). On a Dawnstar sheet that run would take piece 2's last column and leave piece 3's
    ///     last column out, a face that mixes two pieces, so Dawnstar's far wall is the game's cut or a refusal
    ///     (D9 ADDENDUM 6). The retail Dawnstar sheets take the game's cut (measured).
    /// </remarks>
    /// <param name="sheet">The wall sheet.</param>
    /// <param name="game">The game, which places piece 3 on its sheet.</param>
    /// <returns>The block.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidDataException">The sheet is too narrow, or no run tried holds.</exception>
    public static TravelsSceneCut FarWall(TravelsPicture sheet, TravelsViewGame game)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(game);
        var start = game.WallSource(FarWallPiece, false).Start;
        var width = TravelsViewTable.ColumnWidth; // S6 6.2: piece 3 is one 18-pixel strip in both games
        if (start + width > sheet.Width)
        {
            throw NarrowPicture(sheet, start, width, game.Title, "face four cells ahead");
        }

        // D9 ADDENDUM 6 (S6 6.2): one column left only for Stormhold's single strips; on Dawnstar it would take
        // piece 2's last column, so its far wall is the game's cut or a refusal.
        int[] candidates = [start];
        if (!game.SplitsFrontTiles)
        {
            candidates = [start, start - 1];
        }

        foreach (var candidate in candidates)
        {
            if (candidate >= 0 && FaceRows(sheet, candidate, width) is { } rows)
            {
                return Crop(sheet, candidate, rows.First, width, rows.Last - rows.First + 1);
            }
        }

        if (game.SplitsFrontTiles)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{sheet.Name} holds no face four cells ahead in columns {start} to {start + width - 1}: most of " +
                $"its columns do not stand opaque over exactly the rows every column fills."));
        }

        throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
            $"{sheet.Name} holds no face four cells ahead in columns {start} to {start + width - 1} or " +
            $"{start - 1} to {start + width - 2}: in neither run do most columns stand opaque over exactly the rows " +
            $"every column fills."));
    }

    /// <summary>
    ///     The rows of a run of columns in which every column is opaque, when they are one block and more than half of
    ///     the columns are opaque on exactly those rows and transparent on every other row of the sheet; else null.
    /// </summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="start">The run's first column.</param>
    /// <param name="width">The run's columns.</param>
    /// <returns>The first and the last full row, or null.</returns>
    private static (int First, int Last)? FaceRows(TravelsPicture sheet, int start, int width)
    {
        var first = -1;
        var last = -1;
        for (var y = 0; y < sheet.Height; y++)
        {
            var full = true;
            for (var x = start; x < start + width; x++)
            {
                if (sheet.IsTransparent(x, y))
                {
                    full = false;
                    break;
                }
            }

            if (!full)
            {
                continue;
            }

            if (first >= 0 && last != y - 1)
            {
                return null; // a full row after a gap: the full rows are not one block
            }

            if (first < 0)
            {
                first = y;
            }

            last = y;
        }

        if (first < 0)
        {
            return null;
        }

        var matching = 0;
        for (var x = start; x < start + width; x++)
        {
            if (ColumnMatches(sheet, x, first, last))
            {
                matching++;
            }
        }

        if (2 * matching > width)
        {
            return (first, last);
        }

        return null;
    }

    /// <summary>
    ///     Whether a column is opaque on exactly the rows first to last and transparent on every other row of the
    ///     sheet.
    /// </summary>
    /// <param name="sheet">The sheet.</param>
    /// <param name="x">The column.</param>
    /// <param name="first">The first row.</param>
    /// <param name="last">The last row.</param>
    /// <returns>True when the column stands on exactly those rows.</returns>
    private static bool ColumnMatches(TravelsPicture sheet, int x, int first, int last)
    {
        for (var y = 0; y < sheet.Height; y++)
        {
            var inside = y >= first && y <= last;
            if (sheet.IsTransparent(x, y) == inside)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Copies a rectangle of a picture, every pixel as it is.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="x">The first column.</param>
    /// <param name="y">The first row.</param>
    /// <param name="width">The columns.</param>
    /// <param name="height">The rows.</param>
    /// <returns>The cut.</returns>
    private static TravelsSceneCut Crop(TravelsPicture picture, int x, int y, int width, int height)
    {
        var rgba = new byte[4 * width * height];
        var source = picture.Rgba;
        for (var row = 0; row < height; row++)
        {
            source.Slice(4 * ((y + row) * picture.Width + x), 4 * width).CopyTo(rgba.AsSpan(4 * width * row));
        }

        var transparent = false;
        for (var at = 3; at < rgba.Length; at += 4)
        {
            if (rgba[at] == 0)
            {
                transparent = true;
                break;
            }
        }

        var digest = Convert.ToHexStringLower(SHA256.HashData(source));
        return new TravelsSceneCut(picture.Name, x, y, width, height, rgba, transparent, digest);
    }

    /// <summary>The mean color of every pixel of a run of rows, each channel rounded half up.</summary>
    /// <param name="picture">The picture (opaque: a background picture).</param>
    /// <param name="first">The first row.</param>
    /// <param name="last">The last row.</param>
    /// <returns>The color.</returns>
    private static TravelsSceneColor Mean(TravelsPicture picture, int first, int last)
    {
        var source = picture.Rgba;
        long red = 0;
        long green = 0;
        long blue = 0;
        for (var y = first; y <= last; y++)
        {
            for (var x = 0; x < picture.Width; x++)
            {
                var at = 4 * (y * picture.Width + x);
                red += source[at];
                green += source[at + 1];
                blue += source[at + 2];
            }
        }

        var count = (long)picture.Width * (last - first + 1);
        return new TravelsSceneColor((byte)((red + count / 2) / count), (byte)((green + count / 2) / count),
            (byte)((blue + count / 2) / count));
    }
}
