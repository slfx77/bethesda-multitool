using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     Makes the game lens's side art (<see cref="TravelsSceneLensArt" />) from the game's own screen: the compositor
///     draws a straight corridor facing north (an open column of cells between rock, as
///     <see cref="TravelsGameLens.Measure" /> draws it), and the art is that screen's side walls laid out for Shared's
///     art map.
/// </summary>
/// <remarks>
///     <para>
///         <b>Where the lens draws a corridor's wall.</b> Across, the depth scale is s_h(D) = <see cref="TravelsGameLens.Across" />
///         - <see cref="TravelsGameLens.Fall" /> D view pixels a unit, so the right wall (half a cell right of the eye)
///         stands at screen column gx = 90 + 72 s_h(D) = 198 - D / 8 and the left wall at its mirror image about column
///         90 (<see cref="TravelsSceneCamera.FaceCenterColumn" />). Up and down, s_v(D) = alpha - beta D
///         (<see cref="TravelsGameLensRows" />), which is 0 at D* = alpha / beta: there, at column gx* = 90 + 72
///         s_h(D*), row <see cref="TravelsGameLensRows.EyeRow" />, the right wall's top and bottom edges meet, and
///         s_v = (beta / (72 fall)) (gx - gx*). The top edge is the row EyeRow - (H - e) s_v and the bottom EyeRow + e
///         s_v, H the wall's height and e the eye's: straight lines through that point with slopes -(beta / (72 fall))
///         (H - e) and (beta / (72 fall)) e.
///     </para>
///     <para>
///         <b>The wall's rows in a screen column</b> are read from the piece the game copied there: the column of the
///         sheet (read left to right, or right to left when the piece is mirrored), its opaque rows from the first to
///         the last inside the view. The art fits those rows between the lens's own two lines, which are one fit
///         over the whole wall and so differ from the art's stepped edges by a row or a few near the viewer: a pixel
///         there reads a row that much above or below its own, and the wall's outline stays at the silhouette. A
///         column the screen clips takes the lens's lines for its rows, each row at its own screen row. See
///         <see cref="TravelsSceneLensArt" /> for the layout and the reasons.
///     </para>
///     <para>
///         <b>Size.</b> The art gives a screen column at least <see cref="Oversample" /> columns at its largest
///         distance (the left wall's nearest column) and a screen row at least <see cref="Oversample" /> rows there,
///         in whole multiples of the ordinary picture's size; a picture that would pass <see cref="MaximumSize" />
///         texels a side is refused. No multi-byte field of the games is read: the pictures arrive decoded. One
///         evaluation order, no time, no randomness: the same pictures give the same bytes.
///     </para>
/// </remarks>
internal static class TravelsGameLensArt
{
    /// <summary>The art's texels a screen pixel gets at least, each way, where the art is coarsest.</summary>
    public const int Oversample = 2;

    /// <summary>The most texels a side of the art may have.</summary>
    public const int MaximumSize = 4096;

    /// <summary>
    ///     How many screen columns past the right wall's far column the art still covers, in black: a right wall just
    ///     past the fourth cell lands there and not in the atlas's ordinary half; the left wall's such pixels land in
    ///     the black between the two ranges. (The thin bright line in Stormhold's capture of November 29, 2026 was
    ///     not this: it was the end wall's edge reading the art's first column, which
    ///     <see cref="TravelsSceneLensArt.GuardColumns" /> ends.)
    /// </summary>
    public const double FarPad = 4;

    /// <summary>
    ///     How many screen columns past the left wall's nearest column the art's distances reach, so that the art map
    ///     never reads the atlas's guard columns (<see cref="TravelsSceneLensArt.GuardColumns" />) at the art's start:
    ///     half of one more than the guard. That always suffices: an art column spans (periodLog / 2) / width of ln d,
    ///     the width is at least <see cref="Oversample" /> / 2 x most x periodLog (whole repeats round up), and
    ///     ln(most / (most - NearPad)) is more than NearPad / most, so the left wall's nearest column lies more than
    ///     2 NearPad = guard + 1 art columns in. At the art's far end the guard lies inside the black past the right
    ///     wall's far column (<see cref="FarPad" />): more than a hundred art columns from that column on retail, and
    ///     <see cref="Build" /> refuses an art where it would be fewer than guard + 1 (the right wall's far column
    ///     within about 1.5 columns of the lens's point, where <see cref="FarPad" /> is cut off at a distance of 1).
    /// </summary>
    public const double NearPad = (TravelsSceneLensArt.GuardColumns + 1) / 2.0;

    private const int CorridorColumn = 10;

    private const int CorridorRow = 20;

    /// <summary>Makes the side art of a map's wall sheet for an ordinary lens picture of a given size.</summary>
    /// <param name="pictures">The install's view pictures.</param>
    /// <param name="mapId">The map whose wall sheet the corridor is drawn with.</param>
    /// <param name="rows">The lens's vertical rule, measured on the same sheet.</param>
    /// <param name="wallHeight">The art's wall height in units.</param>
    /// <param name="eyeHeight">The art's eye height in units.</param>
    /// <param name="ordinaryWidth">The ordinary lens picture's columns.</param>
    /// <param name="ordinaryHeight">The ordinary lens picture's rows.</param>
    /// <returns>The side art.</returns>
    /// <exception cref="ArgumentNullException">The pictures or the rule are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A size is not positive.</exception>
    /// <exception cref="InvalidDataException">
    ///     The corridor shows no side wall on one side or a broken one, the lens's vertical rule does not shrink a wall
    ///     with depth, the lens's edges do not meet behind the far wall, the black past the right wall's far column
    ///     leaves no room for the atlas's guard columns, or the art would be larger than <see cref="MaximumSize" />.
    /// </exception>
    public static TravelsSceneLensArt Build(TravelsViewPictures pictures, int mapId, TravelsGameLensRows rows,
        double wallHeight, double eyeHeight, int ordinaryWidth, int ordinaryHeight)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ordinaryWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ordinaryHeight);
        var corridor = TravelsViewCompositor.Compose(pictures,
            static (x, _) => x == CorridorColumn ? TravelsCellBits.Open : TravelsCellBits.Rock, mapId, CorridorColumn,
            CorridorRow, 1);
        var screen = SideColumns(pictures, corridor);
        var right = Range(screen, 1);
        var left = Range(screen, -1);

        // The lens's lines (see the type remarks).
        if (!(rows.Alpha > 0) || !(rows.Beta > 0) || !(wallHeight > eyeHeight) || !(eyeHeight > 0))
        {
            throw Refusal("the lens's vertical rule does not shrink a wall with depth");
        }

        const double center = TravelsSceneCamera.FaceCenterColumn;
        const double halfCell = TravelsSceneUnits.HalfCell;
        var meetDepth = rows.Alpha / rows.Beta;
        var pointX = center + halfCell * (TravelsGameLens.Across - TravelsGameLens.Fall * meetDepth);
        var pointLeft = 2 * center - pointX;
        var perColumn = rows.Beta / (halfCell * TravelsGameLens.Fall);
        var slopeTop = -perColumn * (wallHeight - eyeHeight);
        var slopeBottom = perColumn * eyeHeight;
        var pad = TravelsSceneLensArt.SlopePad * (slopeBottom - slopeTop);
        var slopeLow = slopeTop - pad;
        var slopeHigh = slopeBottom + pad;

        // The two ranges of d, the distance from the point: the right wall's own, and the left wall's moved out by
        // the gap.
        var rightMin = right.First - pointX;
        var rightMax = right.Last + 1 - pointX;
        var leftMin = pointLeft - (left.Last + 1) + TravelsSceneLensArt.Gap;
        var leftMax = pointLeft - left.First + TravelsSceneLensArt.Gap;
        if (!(rightMin >= 1) || !(pointLeft - (left.Last + 1) >= 1) || !(leftMin > rightMax + 2))
        {
            throw Refusal(string.Create(CultureInfo.InvariantCulture,
                $"the lens's edges meet at column {pointX:0.##}, not behind the far side walls (right columns " +
                $"{right.First} to {right.Last}, left {left.First} to {left.Last})"));
        }

        var least = Math.Max(1, rightMin - FarPad);
        var most = leftMax + NearPad;
        var periodLog = 2 * Math.Log(most / least);
        var distanceNear = most * most / least;

        // The size: whole multiples of the ordinary picture's.
        var columnRepeat = (int)Math.Ceiling(Oversample * most * periodLog / 2 / ordinaryWidth);
        var rowRepeat = (int)Math.Ceiling(Oversample * (slopeHigh - slopeLow) * most / ordinaryHeight);
        var width = columnRepeat * ordinaryWidth;
        var height = rowRepeat * ordinaryHeight;
        if (width > MaximumSize || height > MaximumSize)
        {
            throw Refusal(string.Create(CultureInfo.InvariantCulture,
                $"the side art would be {width} x {height} texels, more than {MaximumSize} a side"));
        }

        // The far end: the right wall's far column lies more than a guard of art columns from the atlas's end (the
        // near end holds by NearPad's construction).
        if (2 * width / periodLog * Math.Log((rightMin - 0.5) / least) < TravelsSceneLensArt.GuardColumns + 1)
        {
            throw Refusal("the black past its right wall's far column leaves no room for the atlas's guard columns");
        }

        var frame = corridor.Rgba.Span;
        var art = new byte[4 * width * height];
        var colors = new HashSet<int>();
        for (var j = 0; j < width; j++)
        {
            var u = 0.5 + 0.5 * (j + 0.5) / width;
            var d = distanceNear * Math.Exp(-u * periodLog);
            bool isRight;
            double trueDistance;
            int x;
            if (d >= rightMin - 0.5 && d <= rightMax + 0.5)
            {
                isRight = true;
                trueDistance = d;
                x = Math.Clamp((int)Math.Floor(pointX + d), right.First, right.Last);
            }
            else if (d >= leftMin - 0.5)
            {
                isRight = false;
                trueDistance = d - TravelsSceneLensArt.Gap;
                x = Math.Clamp((int)Math.Floor(pointLeft - trueDistance), left.First, left.Last);
            }
            else
            {
                // Past the right wall's far column, and between the walls' ranges: black, opaque (a wall just
                // past the fourth cell lands here, the right one in the first, the left one in the second).
                for (var i = 0; i < height; i++)
                {
                    art[4 * (i * width + j) + 3] = 255;
                }

                colors.Add(0);
                continue;
            }

            var column = screen[x];
            var middle = isRight ? x + 0.5 - pointX : pointLeft - (x + 0.5);
            // The column's rows run from its own first wall row to its last. A column the screen clips (its wall
            // reaches the first or the last row) has no edge to run to there: it takes the lens's own lines at both
            // ends, so that each of its rows is read at its own screen row.
            double top = column.First;
            double bottom = column.Last + 1;
            if (column.First == 0 || column.Last == TravelsViewTable.Height - 1)
            {
                top = rows.EyeRow + slopeTop * middle;
                bottom = rows.EyeRow + slopeBottom * middle;
            }

            for (var i = 0; i < height; i++)
            {
                var slope = slopeLow + (i + 0.5) / height * (slopeHigh - slopeLow);
                if (!isRight)
                {
                    slope = slope * d / trueDistance;
                }

                var t = Math.Clamp((slope - slopeTop) / (slopeBottom - slopeTop), 0, 1);
                var row = Math.Clamp((int)Math.Floor(top + t * (bottom - top)), column.First, column.Last);
                var from = 4 * (row * TravelsViewTable.Width + x);
                var to = 4 * (i * width + j);
                art[to] = frame[from];
                art[to + 1] = frame[from + 1];
                art[to + 2] = frame[from + 2];
                art[to + 3] = 255;
                colors.Add((frame[from] << 16) | (frame[from + 1] << 8) | frame[from + 2]);
            }
        }

        return new TravelsSceneLensArt(width, height, art, columnRepeat, rowRepeat, (float)pointX, (float)rows.EyeRow,
            (float)distanceNear, (float)periodLog, (float)slopeLow, (float)slopeHigh,
            (float)(center + TravelsSceneLensArt.Gap / 2), right, left, colors.Count);
    }

    /// <summary>
    ///     Per screen column: the side it shows a side wall of (-1 left, 1 right, 0 none) and the wall's first and last
    ///     row inside the view, read from the piece the game copied there.
    /// </summary>
    private static (int Side, int First, int Last)[] SideColumns(TravelsViewPictures pictures, TravelsViewFrame corridor)
    {
        var screen = new (int Side, int First, int Last)[TravelsViewTable.Width];
        foreach (var draw in corridor.Columns)
        {
            if (draw.Hit is not { } hit || hit.Gate || hit.Row.Front)
            {
                continue;
            }

            var sheet = pictures[hit.Picture];
            var side = TravelsViewTable.Side(draw.Column);
            for (var k = 0; k < draw.VisibleWidth; k++)
            {
                var source = hit.Mirrored ? hit.SourceStart - k : hit.SourceStart + k;
                if (source < 0 || source >= sheet.Width)
                {
                    continue;
                }

                var first = -1;
                var last = -1;
                for (var y = 0; y < TravelsViewTable.Height; y++)
                {
                    var v = y - hit.Top;
                    if (v < 0 || v >= sheet.Height || sheet.IsTransparent(source, v))
                    {
                        continue;
                    }

                    if (first < 0)
                    {
                        first = y;
                    }

                    last = y;
                }

                if (first >= 0)
                {
                    screen[draw.X + k] = (side, first, last);
                }
            }
        }

        return screen;
    }

    /// <summary>The first and last screen column that shows a side wall of one side; they must be one run.</summary>
    private static (int First, int Last) Range((int Side, int First, int Last)[] screen, int side)
    {
        var first = Array.FindIndex(screen, column => column.Side == side);
        var last = Array.FindLastIndex(screen, column => column.Side == side);
        if (first < 0)
        {
            throw Refusal(side > 0 ? "its corridor shows no right side wall" : "its corridor shows no left side wall");
        }

        for (var x = first; x <= last; x++)
        {
            if (screen[x].Side != side)
            {
                throw Refusal(string.Create(CultureInfo.InvariantCulture,
                    $"its corridor's side wall is broken at screen column {x}"));
            }
        }

        return (first, last);
    }

    private static InvalidDataException Refusal(string why)
    {
        return new InvalidDataException("The game lens reads no side art: " + why + ".");
    }
}
