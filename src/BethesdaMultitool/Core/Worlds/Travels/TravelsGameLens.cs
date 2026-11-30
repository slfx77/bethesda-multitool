using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     The game's vertical depth rule, measured from an install's own art: the side walls' height in rows falls on a
///     straight line in the cell boundary k (s_v = <see cref="Alpha" /> - <see cref="Beta" /> D, D = 144 k), about the
///     eye row <see cref="EyeRow" />.
/// </summary>
/// <param name="Alpha">The vertical scale at D = 0, in view pixels a unit.</param>
/// <param name="Beta">The vertical scale's fall per unit of D.</param>
/// <param name="EyeRow">The row the eye's height is drawn on.</param>
internal sealed record TravelsGameLensRows(double Alpha, double Beta, double EyeRow);

/// <summary>
///     The game's depth scale for Stormhold and Dawnstar: the screen size of a wall falls LINEARLY with depth in these
///     games (every cell of side wall is 18 columns wide, each wall about 40 rows shorter a cell), which no focal
///     length reproduces; drawn as Shared's palette light depth scale (<see cref="ScenePaletteLightDepthScale" />).
/// </summary>
/// <remarks>
///     <para>
///         Across: s_h(D) = (216 - D / 4) / 144 view pixels a unit, D the depth from the eye's cell's back edge: a face
///         one cell (144 units) wide at D = 144 k is <see cref="TravelsSceneCamera.GameFaceWidth" />(k) pixels, 180,
///         144, 108, 72 and 36 (the game's column table). Up and down: MEASURED from the install's own art when the
///         scene loads (<see cref="Measure" />): the game's own compositor draws a straight corridor facing north, and at
///         the cell boundaries 2 to 5 the side walls' first and last rows (a left and a right column each, as the game's
///         screen shows them) give the wall's height in rows, fitted by a straight line in k, and the eye row, the mean
///         of top + h (H - e) / H. The game draws nothing past the fourth cell (D = 720), where a real lens from the eye
///         takes over. See docs/formats/reference/travels-mobile.md.
///     </para>
///     <para>
///         Not the game's own and never the default: the owner chooses it on the overlay of the game's screen. Exact for
///         the level, unturned eye the scene's start places when it is on (<see cref="TravelsSceneCamera.StartPose" />);
///         a turned camera bows a corridor's walls. Only the fog's faded copy draws through it.
///     </para>
/// </remarks>
internal static class TravelsGameLens
{
    /// <summary>The rule of the depth scale.</summary>
    public const string Rule = "bmt.travels.game-lens/2";

    /// <summary>The depth past which the game draws nothing: the far edge of the fourth cell ahead, 720 units.</summary>
    public const float EndDepth = TravelsSceneUnits.CellUnits * TravelsSceneCamera.LastFittedDepth;

    /// <summary>The least depth the scale is read at, in units.</summary>
    public const float NearDepth = 16f;

    /// <summary>The first and last boundary the vertical rule is measured at.</summary>
    public const int FirstBoundary = 2;

    /// <summary>The last boundary the vertical rule is measured at: the far edge of the fourth cell.</summary>
    public const int LastBoundary = 5;

    /// <summary>The depth scale across at D = 0, in view pixels a unit: 216 / 144.</summary>
    public const float Across = 216f / 144f;

    /// <summary>The depth scale's fall across per unit of D: 1 / (4 x 144).</summary>
    public const float Fall = 1f / (4f * 144f);

    /// <summary>Half the game's 176-column view: the middle column of a level, unturned lens, 88.</summary>
    private const float ViewMiddleColumn = TravelsViewTable.Width / 2f;

    /// <summary>The depth scale of a measured rule at a strength.</summary>
    /// <param name="rows">The vertical rule measured from the install's art (<see cref="Measure" />).</param>
    /// <param name="strength">Above 0 and at most 1: 1 is the game's scale, between it blends with the real lens.</param>
    /// <returns>The depth scale.</returns>
    /// <exception cref="ArgumentNullException">The rule is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The strength is not above 0 and at most 1.</exception>
    public static ScenePaletteLightDepthScale For(TravelsGameLensRows rows, double strength)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (!(strength > 0 && strength <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(strength), strength,
                "The game lens's strength is above 0 and at most 1.");
        }

        var shiftX = TravelsSceneCamera.FaceCenterColumn - ViewMiddleColumn;
        var shiftY = (float)(rows.EyeRow - TravelsSceneCamera.ViewCenterRow);
        return new ScenePaletteLightDepthScale((float)strength, (float)TravelsSceneCamera.FocalPixels,
            TravelsSceneCamera.BackEdgeClearance, Across, Fall, (float)rows.Alpha, (float)rows.Beta, EndDepth,
            NearDepth, shiftX, shiftY, TravelsWorldFrame.WorldUp, Rule);
    }

    /// <summary>
    ///     Measures the vertical rule on the install's own art: the game's compositor draws a straight corridor (an open
    ///     column of cells between rock) facing north and the same view with every cell open; a pixel is wall where the
    ///     two differ. At boundary k (2 to 5) the wall's first and last rows are read at the left column 18 (k - 1) (71
    ///     at k = 5) and the right column 179 - 18 (k - 1) (108 at k = 5), and their mean height and eye row taken.
    /// </summary>
    /// <param name="pictures">The install's view pictures.</param>
    /// <param name="mapId">The map whose wall sheet is drawn.</param>
    /// <param name="wallHeight">The art's wall height in units.</param>
    /// <param name="eyeHeight">The art's eye height in units.</param>
    /// <returns>The rule.</returns>
    /// <exception cref="ArgumentNullException">The pictures are null.</exception>
    /// <exception cref="InvalidDataException">A boundary column draws no wall.</exception>
    public static TravelsGameLensRows Measure(TravelsViewPictures pictures, int mapId, double wallHeight,
        double eyeHeight)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        const int column = 10;
        const int row = 20;
        var corridor = TravelsViewCompositor.Compose(pictures,
            static (x, _) => x == column ? TravelsCellBits.Open : TravelsCellBits.Rock, mapId, column, row, 1);
        var open = TravelsViewCompositor.Compose(pictures, static (_, _) => TravelsCellBits.Open, mapId, column,
            row, 1);
        var walls = corridor.Rgba.Span;
        var background = open.Rgba.Span;
        var count = LastBoundary - FirstBoundary + 1;
        var ks = new double[count];
        var heights = new double[count];
        double eyeRows = 0;
        for (var k = FirstBoundary; k <= LastBoundary; k++)
        {
            var left = Math.Min(18 * (k - 1), 71);
            var right = Math.Max(179 - 18 * (k - 1), 108);
            var (leftTop, leftBottom) = WallRows(walls, background, left);
            var (rightTop, rightBottom) = WallRows(walls, background, right);
            var top = (leftTop + rightTop) / 2.0;
            var height = (leftBottom - leftTop + 1 + rightBottom - rightTop + 1) / 2.0;
            ks[k - FirstBoundary] = k;
            heights[k - FirstBoundary] = height;
            eyeRows += top + height * (wallHeight - eyeHeight) / wallHeight;
        }

        // Least squares: height = a + b k; s_v = height / H at D = 144 k.
        var meanK = ks.Average();
        var meanH = heights.Average();
        double sxy = 0;
        double sxx = 0;
        for (var i = 0; i < count; i++)
        {
            sxy += (ks[i] - meanK) * (heights[i] - meanH);
            sxx += (ks[i] - meanK) * (ks[i] - meanK);
        }

        var slope = sxy / sxx;
        var intercept = meanH - slope * meanK;
        return new TravelsGameLensRows(intercept / wallHeight, -slope / (wallHeight * TravelsSceneUnits.CellUnits),
            eyeRows / count);
    }

    /// <summary>
    ///     Where the game's own compositor reads the right side wall from its sheet: on the straight corridor
    ///     <see cref="Measure" /> draws, every right-hand column that hits a side wall gives sheet column = a + b x for
    ///     screen column x (a picture read left to right: a = start - x0, b = 1; read right to left: a = start + x0 + 1,
    ///     b = -1, in pixel-center coordinates). The left wall is read as the mirror image of the right about the column
    ///     m where the left strips' own mapping a' + b' x equals the right one's of 2m - x (b' = -b, m = (a' - a) /
    ///     2b): the screen's columns are 18 wide from 0 and the last is cut to 14, so m need not be the view's middle
    ///     (Stormhold: m 90). Where the left strips read another picture, disagree, or step the same way, m is the
    ///     view's middle and the art map approximates that left wall (Dawnstar draws its own).
    /// </summary>
    /// <param name="pictures">The install's view pictures.</param>
    /// <param name="mapId">The map whose wall sheet is drawn.</param>
    /// <returns>(a, b, m), or null when the right strips disagree or no right strip hits a side wall.</returns>
    /// <exception cref="ArgumentNullException">The pictures are null.</exception>
    public static (float A, float B, float MirrorX)? SideWallSheet(TravelsViewPictures pictures, int mapId)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        const int column = 10;
        const int row = 20;
        var corridor = TravelsViewCompositor.Compose(pictures,
            static (x, _) => x == column ? TravelsCellBits.Open : TravelsCellBits.Rock, mapId, column, row, 1);
        if (Strips(corridor, 1) is not { } right)
        {
            return null;
        }

        var middle = TravelsViewTable.Width / 2f;
        var mirror = Strips(corridor, -1) is { } left && left.Picture == right.Picture && left.B == -right.B
            ? (left.A - right.A) / (2f * right.B)
            : middle;
        return (right.A, right.B, mirror);
    }

    /// <summary>The one sheet mapping every side wall strip of one half agrees on, or null.</summary>
    private static (string Picture, float A, float B)? Strips(TravelsViewFrame corridor, int side)
    {
        (string Picture, float A, float B)? found = null;
        foreach (var draw in corridor.Columns)
        {
            if (draw.Hit is not { } hit || hit.Gate || hit.Row.Front || TravelsViewTable.Side(draw.Column) != side)
            {
                continue;
            }

            var mapping = hit.Mirrored ? (hit.Picture, A: (float)(hit.SourceStart + draw.X + 1), B: -1f)
                : (hit.Picture, A: (float)(hit.SourceStart - draw.X), B: 1f);
            if (found is { } known && known != mapping)
            {
                return null;
            }

            found = mapping;
        }

        return found;
    }

    /// <summary>The first and last row of a column where the two frames differ.</summary>
    private static (int First, int Last) WallRows(ReadOnlySpan<byte> walls, ReadOnlySpan<byte> background, int x)
    {
        var first = -1;
        var last = -1;
        for (var y = 0; y < TravelsViewTable.Height; y++)
        {
            var at = 4 * (TravelsViewTable.Width * y + x);
            if (walls[at] != background[at] || walls[at + 1] != background[at + 1] || walls[at + 2] != background[at + 2])
            {
                if (first < 0)
                {
                    first = y;
                }

                last = y;
            }
        }

        if (first < 0)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"The game's corridor draws no wall in column {x}."));
        }

        return (first, last);
    }
}
