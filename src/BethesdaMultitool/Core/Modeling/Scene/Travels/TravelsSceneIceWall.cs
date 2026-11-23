using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.View;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>The numbers of the ice rule's layout (<see cref="TravelsSceneIceWall.Layout" />).</summary>
/// <param name="EdgeColumn">
///     ex, the column where the fitted edges meet, in the coordinates where column x's center is x + 0.5: the edge
///     fit's column plus one half.
/// </param>
/// <param name="EdgeRow">ey, the row where the fitted edges meet.</param>
/// <param name="DNear">The distance in columns from ex to the near edge.</param>
/// <param name="DFar">The distance in columns from ex to the far edge, positive.</param>
/// <param name="LogLength">ln(DNear / DFar), the wall's length in log units.</param>
/// <param name="TileLog">The tile's length in log units: the tile share times <paramref name="LogLength" />.</param>
/// <param name="DEnd">The distance of the tile's far end: DNear e^(-TileLog).</param>
/// <param name="Width">W, the tile's columns: round(TileLog (DNear - 0.5)), half to even.</param>
/// <param name="Height">H, the tile's rows: the near column's drawn rows.</param>
internal sealed record TravelsSceneIceWallLayout(
    double EdgeColumn,
    double EdgeRow,
    double DNear,
    double DFar,
    double LogLength,
    double TileLog,
    double DEnd,
    int Width,
    int Height);

/// <summary>
///     The wall tile flattened from Dawnstar's ice side wall by its own edges, with every number that made it
///     (DERIVED: every texel is a sheet pixel, its color unchanged; the edges' point, the log spacing, the row rule, the
///     cut and the mirror image are this app's).
/// </summary>
/// <param name="Picture">The wall sheet's name.</param>
/// <param name="First">The side wall's first sheet column.</param>
/// <param name="Last">The side wall's last sheet column.</param>
/// <param name="NearColumn">The side wall's near end column: the taller end.</param>
/// <param name="EdgeColumn">ex, where the fitted edges meet, in column-center coordinates.</param>
/// <param name="EdgeRow">ey, the row where the fitted edges meet.</param>
/// <param name="FreeColumns">The columns the edge fit took.</param>
/// <param name="BrickPointX">The column of the brick search's point (the share's point).</param>
/// <param name="BrickPointY">The row of that point.</param>
/// <param name="BrickScore">That point's score.</param>
/// <param name="BrickShare">The whole wall's share at that point, under one half on art without courses.</param>
/// <param name="DNear">The distance in columns from ex to the near edge.</param>
/// <param name="DFar">The distance in columns from ex to the far edge.</param>
/// <param name="LogLength">ln(DNear / DFar).</param>
/// <param name="TileShare">The share of the wall's length the tile takes.</param>
/// <param name="TileLog">The tile's length in log units.</param>
/// <param name="DEnd">The distance of the tile's far end.</param>
/// <param name="CutFirst">The first sheet column the tile reads: the column at its last tile column.</param>
/// <param name="CutLast">The last sheet column the tile reads: the column at tile column 0.</param>
/// <param name="TileWidth">W, the tile's columns.</param>
/// <param name="Height">H, the rows of the tile and of the picture.</param>
/// <param name="Mirrored">Whether the picture is the tile followed by its mirror image.</param>
/// <param name="Width">The picture's columns: 2 W when mirrored, else W.</param>
/// <param name="Clamps">The texels whose row the guard clamped to the run (0 by construction).</param>
/// <param name="Fills">The texels taken from the see-through fill.</param>
/// <param name="Colors">The distinct opaque colors of the picture.</param>
/// <param name="TileRgba">The tile: r, g, b, a per texel, row-major, top row first; column 0 is the near end.</param>
/// <param name="Rgba">The picture drawn, in the same layout; every texel opaque.</param>
/// <param name="PictureSha256">The lower-case hex SHA-256 of the whole sheet's decoded RGBA bytes.</param>
internal sealed record TravelsSceneIceWallTile(
    string Picture,
    int First,
    int Last,
    int NearColumn,
    double EdgeColumn,
    double EdgeRow,
    int FreeColumns,
    int BrickPointX,
    int BrickPointY,
    double BrickScore,
    double BrickShare,
    double DNear,
    double DFar,
    double LogLength,
    double TileShare,
    double TileLog,
    double DEnd,
    int CutFirst,
    int CutLast,
    int TileWidth,
    int Height,
    bool Mirrored,
    int Width,
    int Clamps,
    int Fills,
    int Colors,
    byte[] TileRgba,
    byte[] Rgba,
    string PictureSha256);

/// <summary>
///     The flattened ice wall (DERIVED, recipe <see cref="Recipe" />): the slanted side wall of Dawnstar's ice sheet
///     <c>wallsi.png</c> straightened by its own fitted top and bottom edges, each column's drawn rows spread over the
///     tile's height, columns spaced in equal ratios of the distance to the point where the edges meet, the near
///     <see cref="TileShare" /> of its length cut as the tile, and the tile followed by its mirror image. Pure functions
///     over a decoded picture; nothing calls them yet.
/// </summary>
/// <remarks>
///     <para>
///         <b>The art and what is ours.</b> The side columns are the pieces the game draws as the wall beside the
///         corridor one to four cells away (Dawnstar 90 to 161, <see cref="TravelsSceneSideWall.Columns" />). Every
///         texel of the tile is a sheet pixel, its color unchanged: no gain, no evening, no quantizing. The edges'
///         point, the log spacing along the wall, the row rule, the cut and the mirror image are this app's
///         derivation, not the game's drawing: the game draws no flat wall.
///     </para>
///     <para>
///         <b>Why the ice takes its own rule.</b> The ice draws no brick courses, so the brick rule of
///         <see cref="TravelsSceneSideWall" /> has no lines to level: its point search finds noise there (measured on
///         the retail sheet: the best point (65, 45) scores 0.0038810, about a sixth of the two brick sheets', and covers
///         0.389006 of the span of the fitted edges, against 0.783804 and 0.695470 on Stormhold's and Dawnstar's town
///         brick sheets). The only straight lines the ice draws are its top and bottom edges, so the columns are
///         spaced about the point where those edges meet. <see cref="Tile" /> confirms the art: a wall whose brick
///         share is one half or more draws courses and is refused, so each rule refuses the other's art.
///     </para>
///     <para>
///         <b>The steps.</b> <see cref="TravelsSceneSideWall.Runs" />, <see cref="TravelsSceneSideWall.EdgePoint" />,
///         <see cref="TravelsSceneSideWall.FindPoint" /> and <see cref="TravelsSceneSideWall.WholeWallShare" />
///         unchanged. <see cref="Layout" />: ex = the edge fit's column plus one half (the fit is over column indices,
///         the spacing over column centers), ey its row; dNear and dFar the distances to the near and far edges;
///         ln(dNear / dFar); the tile's length in log units, its far end dEnd; H the near column's drawn rows, so tile
///         column 0 maps the near column one texel a row; W = round(TileLog (dNear - 0.5)), one texel a sheet column
///         at the near column's center. <see cref="Flatten" />: tile column ox reads sheet column
///         floor(ex + dNear (dEnd / dNear)^((ox + 0.5) / W)), clamped to the side columns, and tile row oy reads the
///         share (oy + 0.5) / H of that column's own drawn run, through the see-through fill, so no texel is ever the
///         color under alpha 0. <see cref="Pair" />: the tile followed by its mirror image, so both seams of the
///         repeated picture join a tile column to itself.
///     </para>
///     <para>
///         <b>Measured on the retail sheet.</b> The edges meet at column 81.196, row 36.010; dNear 80.804 and dFar
///         8.804; the tile is 45 x 176, reads columns 127 to 161, needs no clamp and no fill, and its picture of 90 x 176
///         holds 50 colors.
///     </para>
///     <para>
///         <b>Arithmetic.</b> One evaluation order, so the same sheet gives the same bytes: one <c>Math.Log</c> for the
///         length, one <c>Math.Exp</c> for dEnd, one <c>Math.Pow</c> per tile column; columns and rows take the floor,
///         W rounds half to even. A row is (oy + 0.5) / H times the run's rows, under the run's rows in doubles, so the
///         row guard never fires; it counts what it clamps.
///     </para>
///     <para>
///         <b>Refusals.</b> A sheet on which a step finds nothing to measure, or whose art does not fit the rule, is
///         refused (<see cref="InvalidDataException" />, naming the sheet), never filled in: the refusals of the side
///         wall's own steps in their words, a wall whose near end is its first column, art that draws courses, edges
///         that do not meet beyond the far end, a side outside 1 to <see cref="TravelsSceneSideWall.MaximumTileSide" />,
///         over <see cref="ColorLimit" /> colors and a black picture. Every multi-byte field of these games is
///         BIG-endian; none is read here, as the pictures arrive decoded. The side columns come from the clean-room
///         specification of the games' view code that <see cref="TravelsSceneSideWall" /> also reads; nothing is
///         transliterated.
///     </para>
/// </remarks>
internal static class TravelsSceneIceWall
{
    /// <summary>The recipe of a flattened ice wall.</summary>
    public const string Recipe = "bmt.travels.flattened-ice-wall/1";

    /// <summary>The share of the wall's length, from its near end, that the tile takes.</summary>
    public const double TileShare = 0.25;

    /// <summary>
    ///     The largest tile share: measured on the retail sheet, the ice flattened whole falls under 0.8 of its near
    ///     brightness from 0.483 of its length on.
    /// </summary>
    public const double MaximumTileShare = 0.5;

    /// <summary>Whether the picture drawn is the tile followed by its mirror image.</summary>
    public const bool Mirrored = true;

    /// <summary>The most colors a picture may hold: the fade keeps a palettized copy of 256.</summary>
    public const int ColorLimit = 256;

    // The named choice as a value, so that the code that follows it is not a constant condition.
    private static readonly bool MirroredPicture = Mirrored;

    /// <summary>
    ///     The point, the distances, the tile's length and its size: ex = <paramref name="edges" />' column + 0.5,
    ///     dNear = near edge - ex, dFar = far edge - ex (refused unless positive), ln(dNear / dFar), the tile's log
    ///     length, dEnd = dNear e^(-TileLog), H the near column's drawn rows, W = round(TileLog (dNear - 0.5)).
    /// </summary>
    /// <param name="runs">The runs of the side wall; its near end must be its last column.</param>
    /// <param name="edges">The fitted edges (<see cref="TravelsSceneSideWall.EdgePoint" />).</param>
    /// <param name="tileShare">
    ///     The share of the length the tile takes, over 0 and at most <see cref="MaximumTileShare" />.
    /// </param>
    /// <returns>The layout.</returns>
    /// <exception cref="ArgumentNullException">The runs are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The tile share is outside its range.</exception>
    /// <exception cref="InvalidDataException">
    ///     The near end is the first column, the edges do not meet beyond the far edge, or a side of the tile or its
    ///     picture is outside 1 to <see cref="TravelsSceneSideWall.MaximumTileSide" />.
    /// </exception>
    public static TravelsSceneIceWallLayout Layout(TravelsSceneSideWallRuns runs, TravelsSceneSideWallEdges edges,
        double tileShare)
    {
        ArgumentNullException.ThrowIfNull(runs);
        if (!(tileShare > 0 && tileShare <= MaximumTileShare))
        {
            throw new ArgumentOutOfRangeException(nameof(tileShare), tileShare, string.Create(
                CultureInfo.InvariantCulture, $"The tile share must lie over 0 and at most {MaximumTileShare}."));
        }

        var sheet = runs.Sheet.Name;
        RequireNearEndLast(runs, sheet);
        var edgeColumn = edges.X + 0.5;
        var edgeRow = edges.Y;
        var dNear = runs.NearEdge - edgeColumn;
        var dFar = runs.FarEdge - edgeColumn;
        if (!(dFar > 0))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{sheet}: the fitted top and bottom edges of the side wall (columns {runs.First} to {runs.Last}) " +
                $"meet at column {edgeColumn:F6}, not beyond its far edge at column {runs.FarEdge}, so they do not " +
                $"converge toward its far end; it is not flattened."));
        }

        var logLength = Math.Log(dNear / dFar);
        var tileLog = tileShare * logLength;
        var dEnd = dNear * Math.Exp(-tileLog);
        var height = runs.Bottom(runs.NearColumn) - runs.Top(runs.NearColumn) + 1;
        var widthArgument = tileLog * (dNear - 0.5);
        var width = Math.Round(widthArgument);
        var pictureWidth = MirroredPicture ? 2 * width : width;
        if (!(height >= 1 && height <= TravelsSceneSideWall.MaximumTileSide && width >= 1 &&
              pictureWidth <= TravelsSceneSideWall.MaximumTileSide))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{sheet}: the flattened ice tile would be {width} x {height} (a picture {pictureWidth} wide), " +
                $"outside 1 to {TravelsSceneSideWall.MaximumTileSide} a side; it is not flattened."));
        }

        return new TravelsSceneIceWallLayout(edgeColumn, edgeRow, dNear, dFar, logLength, tileLog, dEnd, (int)width,
            height);
    }

    /// <summary>
    ///     The sheet column tile column <paramref name="ox" /> reads: floor(ex + dNear (dEnd / dNear)^((ox + 0.5) / W)),
    ///     clamped to the side columns.
    /// </summary>
    /// <param name="runs">The runs.</param>
    /// <param name="edgeColumn">ex.</param>
    /// <param name="dNear">The distance from ex to the near edge.</param>
    /// <param name="dEnd">The distance of the tile's far end.</param>
    /// <param name="width">W.</param>
    /// <param name="ox">The tile column, 0 the near end.</param>
    /// <returns>The sheet column.</returns>
    /// <exception cref="ArgumentNullException">The runs are null.</exception>
    public static int Column(TravelsSceneSideWallRuns runs, double edgeColumn, double dNear, double dEnd, int width,
        int ox)
    {
        ArgumentNullException.ThrowIfNull(runs);
        var d = dNear * Math.Pow(dEnd / dNear, (ox + 0.5) / width);
        return Math.Clamp((int)Math.Floor(edgeColumn + d), runs.First, runs.Last);
    }

    /// <summary>
    ///     The tile: texel (ox, oy) is Fill(column, row) with column = <see cref="Column" /> and row = top +
    ///     floor((oy + 0.5) / H n), top and n the column's first drawn row and its drawn rows; a row past the run's last
    ///     is clamped to it as a guard. Column 0 is the near end, row 0 the top.
    /// </summary>
    /// <param name="runs">The runs.</param>
    /// <param name="edgeColumn">ex.</param>
    /// <param name="dNear">The distance from ex to the near edge.</param>
    /// <param name="dEnd">The distance of the tile's far end.</param>
    /// <param name="width">W, 1 to 1,024.</param>
    /// <param name="height">H, 1 to 1,024.</param>
    /// <returns>The tile with its clamps and fills.</returns>
    /// <exception cref="ArgumentNullException">The runs are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A side is outside 1 to 1,024.</exception>
    public static TravelsSceneSideWallFlat Flatten(TravelsSceneSideWallRuns runs, double edgeColumn, double dNear,
        double dEnd, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, TravelsSceneSideWall.MaximumTileSide);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, TravelsSceneSideWall.MaximumTileSide);
        var rgba = new byte[4 * width * height];
        var sheet = runs.Sheet.Rgba;
        var clamps = 0;
        var fills = 0;
        for (var ox = 0; ox < width; ox++)
        {
            var column = Column(runs, edgeColumn, dNear, dEnd, width, ox);
            var top = runs.Top(column);
            var bottom = runs.Bottom(column);
            var rows = bottom + 1 - top;
            for (var oy = 0; oy < height; oy++)
            {
                var row = top + (int)Math.Floor((oy + 0.5) / height * rows);
                if (row > bottom)
                {
                    clamps++;
                    row = bottom;
                }

                var source = runs.FillOffset(column, row, out var filled);
                if (filled)
                {
                    fills++;
                }

                sheet.Slice(source, 4).CopyTo(rgba.AsSpan(4 * (oy * width + ox), 4));
            }
        }

        return new TravelsSceneSideWallFlat(rgba, clamps, fills);
    }

    /// <summary>
    ///     The tile followed by its mirror image: a picture 2 W x H whose texel (px, oy) is tile (px, oy) for px &lt; W
    ///     and tile (2 W - 1 - px, oy) for px &gt;= W. Columns W - 1 and W are the far end twice; the picture's first and
    ///     last columns are both the near end.
    /// </summary>
    /// <param name="rgba">The tile: r, g, b, a per texel, row-major.</param>
    /// <param name="width">W, 1 to 1,024.</param>
    /// <param name="height">H, 1 to 1,024.</param>
    /// <returns>The picture, in the same layout.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A side is outside 1 to 1,024.</exception>
    /// <exception cref="ArgumentException">The byte count is not the size's.</exception>
    public static byte[] Pair(ReadOnlySpan<byte> rgba, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, TravelsSceneSideWall.MaximumTileSide);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, TravelsSceneSideWall.MaximumTileSide);
        if (rgba.Length != 4L * width * height)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A {width} x {height} tile holds {4L * width * height} RGBA bytes; {rgba.Length} were given."),
                nameof(rgba));
        }

        var pairWidth = 2 * width;
        var pair = new byte[4 * pairWidth * height];
        for (var oy = 0; oy < height; oy++)
        {
            for (var px = 0; px < pairWidth; px++)
            {
                var ox = px;
                if (px >= width)
                {
                    ox = pairWidth - 1 - px;
                }

                rgba.Slice(4 * (oy * width + ox), 4).CopyTo(pair.AsSpan(4 * (oy * pairWidth + px), 4));
            }
        }

        return pair;
    }

    /// <summary>The distinct opaque colors of a picture, refused over <see cref="ColorLimit" />.</summary>
    /// <param name="sheet">The wall sheet's name, for the message.</param>
    /// <param name="cutFirst">The first sheet column the tile reads, for the message.</param>
    /// <param name="cutLast">The last sheet column the tile reads, for the message.</param>
    /// <param name="picture">The picture: r, g, b, a per texel.</param>
    /// <returns>The count of distinct RGBA values with alpha not 0.</returns>
    /// <exception cref="ArgumentNullException">The sheet's name is null.</exception>
    /// <exception cref="ArgumentException">The byte count is not a multiple of 4.</exception>
    /// <exception cref="InvalidDataException">The picture holds over <see cref="ColorLimit" /> colors.</exception>
    public static int ColorCount(string sheet, int cutFirst, int cutLast, ReadOnlySpan<byte> picture)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        if (picture.Length % 4 != 0)
        {
            throw new ArgumentException("RGBA bytes come four a texel.", nameof(picture));
        }

        var colors = new HashSet<uint>();
        for (var at = 0; at < picture.Length; at += 4)
        {
            if (picture[at + 3] != 0)
            {
                colors.Add(((uint)picture[at] << 24) | ((uint)picture[at + 1] << 16) | ((uint)picture[at + 2] << 8) |
                           picture[at + 3]);
            }
        }

        if (colors.Count > ColorLimit)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{sheet}: the flattened ice tile (columns {cutFirst} to {cutLast}) holds {colors.Count} colors, " +
                $"over the {ColorLimit} the fade's palettized copy keeps; it is not flattened."));
        }

        return colors.Count;
    }

    /// <summary>
    ///     The mean brightness (0.299 R + 0.587 G + 0.114 B) of a picture's opaque texels, as the fade measures a
    ///     picture; refused when no texel is opaque or the mean is 0.
    /// </summary>
    /// <param name="sheet">The wall sheet's name, for the message.</param>
    /// <param name="cutFirst">The first sheet column the tile reads, for the message.</param>
    /// <param name="cutLast">The last sheet column the tile reads, for the message.</param>
    /// <param name="picture">The picture: r, g, b, a per texel.</param>
    /// <returns>The brightness, over 0.</returns>
    /// <exception cref="ArgumentNullException">The sheet's name is null.</exception>
    /// <exception cref="ArgumentException">The byte count is not a multiple of 4.</exception>
    /// <exception cref="InvalidDataException">No texel is opaque, or every opaque texel is black.</exception>
    public static double PictureBrightness(string sheet, int cutFirst, int cutLast, ReadOnlySpan<byte> picture)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        if (picture.Length % 4 != 0)
        {
            throw new ArgumentException("RGBA bytes come four a texel.", nameof(picture));
        }

        var opaque = false;
        for (var at = 3; at < picture.Length; at += 4)
        {
            if (picture[at] != 0)
            {
                opaque = true;
                break;
            }
        }

        var brightness = 0.0;
        if (opaque)
        {
            brightness = TravelsSceneShade.Brightness(picture, "the ice tile");
        }

        if (!(brightness > 0))
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{sheet}: the flattened ice tile (columns {cutFirst} to {cutLast}) is black, so it gives no " +
                $"brightness to draw it by; it is not flattened."));
        }

        return brightness;
    }

    /// <summary>
    ///     The flattened ice wall of a wall sheet (see the type remarks): the side columns from the game's piece table,
    ///     the runs, the near end, the edges, the brick share's confirmation, the layout, the tile, the picture and its
    ///     colors and brightness.
    /// </summary>
    /// <param name="pictures">The game's view pictures.</param>
    /// <param name="game">The game the pictures are of.</param>
    /// <param name="sheet">The wall sheet's name.</param>
    /// <returns>The tile, the picture and every number that made them.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The pictures are another game's, or the sheet is not a view picture.</exception>
    /// <exception cref="InvalidDataException">A step finds nothing to measure, or the art does not fit the rule.</exception>
    public static TravelsSceneIceWallTile Tile(TravelsViewPictures pictures, TravelsViewGame game, string sheet)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(game);
        ArgumentNullException.ThrowIfNull(sheet);
        if (!ReferenceEquals(pictures.Game, game))
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"The pictures are {pictures.Game.Title}'s, not {game.Title}'s."), nameof(game));
        }

        _ = game.Spec(sheet);
        var sheetPicture = pictures[sheet];
        var (first, last) = TravelsSceneSideWall.Columns(game);
        var runs = TravelsSceneSideWall.Runs(sheetPicture, first, last);
        RequireNearEndLast(runs, sheet);
        var edges = TravelsSceneSideWall.EdgePoint(runs);

        // The art's confirmation: a share of one half or more at the brick search's point means brick courses.
        var search = TravelsSceneSideWall.FindPoint(runs);
        var point = search.Point;
        var share = TravelsSceneSideWall.WholeWallShare(runs, point) ?? 0;
        if (share >= TravelsSceneSideWall.MinimumShare)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{sheet}: the side wall (columns {first} to {last}) seen from its brick point ({point.X}, " +
                $"{point.Y}) covers {share:F6} of the span of its fitted edges, one half or more, so its art draws " +
                $"brick courses: it takes the brick rule, not the ice rule."));
        }

        var layout = Layout(runs, edges, TileShare);
        var flat = Flatten(runs, layout.EdgeColumn, layout.DNear, layout.DEnd, layout.Width, layout.Height);
        var drawn = MirroredPicture ? Pair(flat.Rgba, layout.Width, layout.Height) : flat.Rgba;
        var drawnWidth = MirroredPicture ? 2 * layout.Width : layout.Width;
        var cutLast = Column(runs, layout.EdgeColumn, layout.DNear, layout.DEnd, layout.Width, 0);
        var cutFirst = Column(runs, layout.EdgeColumn, layout.DNear, layout.DEnd, layout.Width, layout.Width - 1);
        var colors = ColorCount(sheet, cutFirst, cutLast, drawn);
        _ = PictureBrightness(sheet, cutFirst, cutLast, drawn);
        var digest = Convert.ToHexStringLower(SHA256.HashData(sheetPicture.Rgba));
        return new TravelsSceneIceWallTile(sheet, first, last, runs.NearColumn, layout.EdgeColumn, layout.EdgeRow,
            edges.FreeColumns, point.X, point.Y, search.Score, share, layout.DNear, layout.DFar, layout.LogLength,
            TileShare, layout.TileLog, layout.DEnd, cutFirst, cutLast, layout.Width, layout.Height, Mirrored,
            drawnWidth, flat.Clamps, flat.Fills, colors, flat.Rgba, drawn, digest);
    }

    /// <summary>Refuses a side wall whose near end is its first column: its tile is not verified.</summary>
    /// <exception cref="InvalidDataException">The near end is the first column.</exception>
    private static void RequireNearEndLast(TravelsSceneSideWallRuns runs, string sheet)
    {
        if (!runs.NearIsLast)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{sheet}: the side wall's near end is its first column {runs.First}; the ice tile of such a wall is " +
                $"not verified, so it is not made."));
        }
    }
}
