using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.View;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>
///     The side art of the game lens: the side walls of a straight corridor as the game's own screen draws them, laid
///     out so that Shared's art map (<see cref="ScenePaletteLightArtMap" />) lands every side wall pixel of the lens
///     view on the screen pixel the game draws there. DERIVED (recipe <see cref="Recipe" />): every texel is a pixel of
///     the game's composed screen, its color unchanged; the layout is this app's.
/// </summary>
/// <remarks>
///     <para>
///         <b>Why (the owner, November 29, 2026).</b> Of Dawnstar under the lens: the game draws the far side walls deep
///         blue, the lens view kept light ice fading to gray, "Yes, follow the game". Of Stormhold under the lens: "The
///         seam in Stormhold still noticably loses saturation, and the top and bottom seems to be skewed slightly as
///         the dark brown border doesn't run the whole length." Until then the lens read a tile this app flattened and
///         evened (the brick-lines tile, two periods) and darkened it again by the fade: a brick wall's far piece lay
///         outside the tile and faded gray, its outline did not follow the wall's own edges, and an ice wall was not
///         read at all.
///     </para>
///     <para>
///         <b>The layout.</b> The art map reads a picture at u = ln(<see cref="DistanceNear" /> / d) /
///         <see cref="PeriodLog" /> and v = ((gy - <see cref="PointY" />) / d - <see cref="SlopeLow" />) /
///         (<see cref="SlopeHigh" /> - <see cref="SlopeLow" />), d the distance of the pixel's column from
///         <see cref="PointX" />. Here the column is the SCREEN column itself (sheet mapping a = 0, b = 1): the point is
///         where the lens draws the right wall's top and bottom edges to meet, and the slopes are those edges' own,
///         widened by <see cref="SlopePad" /> (below), so the wall's silhouette lies a twelfth of the art's height
///         inside its first and last rows in every column. The right wall's columns
///         give one range of d. The left wall is read through a mirror column <see cref="MirrorX" /> moved right by
///         half of <see cref="Gap" />, which gives it a second range <see cref="Gap" /> columns further out: the left
///         wall has its own art there (Dawnstar draws its left walls from columns of their own; Stormhold's are the
///         right strips mirrored, and its screen is read all the same). Between the two ranges the art is black: there
///         a left wall past the fourth cell lands, where the game draws nothing; the art is black as well for a few
///         columns past the right wall's far column, where a right wall just past the fourth cell lands.
///     </para>
///     <para>
///         <b>Inside a screen column</b> the rows run from the column's own first wall row to its last, so the outline
///         the art draws along a wall's top and bottom sits at the silhouette in every column; a column the screen
///         clips at its first or last row takes the lens's own lines at BOTH ends, so that each of its rows is read at
///         its own screen row. The rows above and below the silhouette (the
///         slopes are widened by <see cref="SlopePad" /> of their range each way, against the art map's wrap) repeat
///         the edge row.
///     </para>
///     <para>
///         <b>The atlas.</b> A wall face draws ONE picture, and a face the art map does not reach (at the four
///         facings, a front face: Shared's shader applies the map only where a face's depth runs across the screen)
///         reads it by its ordinary coordinates. The picture is therefore an atlas: its left half
///         the ordinary lens picture, each texel repeated <see cref="ColumnRepeat" /> x <see cref="RowRepeat" /> times
///         (so an ordinary read is unchanged), its right half the art. A wall face spans u 0 to <see cref="Span" />;
///         <see cref="DistanceNear" /> and <see cref="PeriodLog" /> place the art's distances in u 0.5 to 1. The art's
///         colors take palette entries of their own, after the ordinary picture's, and their rows of the fade's table
///         do not fade: the game's pictures hold their own darkness. In the table's first row (fade depth 1,072 and
///         beyond, just past the black stop at the far edge of the fourth cell) they are black, as the game draws
///         nothing there; a side wall past the fourth cell reads the art's black, or the ordinary half faded to black.
///         The first and last <see cref="GuardColumns" /> columns of the art half hold the ordinary picture instead
///         (see there).
///     </para>
/// </remarks>
/// <param name="Width">The art's columns: the ordinary picture's times <paramref name="ColumnRepeat" />.</param>
/// <param name="Height">The art's rows: the ordinary picture's times <paramref name="RowRepeat" />.</param>
/// <param name="Rgba">The art: r, g, b, a per texel, row-major, top row first; every texel opaque.</param>
/// <param name="ColumnRepeat">How many times the atlas repeats each column of the ordinary picture.</param>
/// <param name="RowRepeat">How many times the atlas repeats each row of the ordinary picture.</param>
/// <param name="PointX">The screen column where the lens draws the right wall's edges to meet.</param>
/// <param name="PointY">The screen row where they meet: the lens's eye row.</param>
/// <param name="DistanceNear">The art map's near distance: it puts the art's largest distance at u = 0.5.</param>
/// <param name="PeriodLog">The art map's length in log units: it puts the art's least distance at u = 1.</param>
/// <param name="SlopeLow">The art's first row's slope: the wall's top edge less the pad.</param>
/// <param name="SlopeHigh">The art's last row's slope: the wall's bottom edge plus the pad.</param>
/// <param name="MirrorX">The screen column the art map mirrors the left wall about.</param>
/// <param name="RightColumns">The first and last screen column of the right wall's art.</param>
/// <param name="LeftColumns">The first and last screen column of the left wall's art.</param>
/// <param name="Colors">The art's distinct colors.</param>
internal sealed record TravelsSceneLensArt(
    int Width,
    int Height,
    byte[] Rgba,
    int ColumnRepeat,
    int RowRepeat,
    float PointX,
    float PointY,
    float DistanceNear,
    float PeriodLog,
    float SlopeLow,
    float SlopeHigh,
    float MirrorX,
    (int First, int Last) RightColumns,
    (int First, int Last) LeftColumns,
    int Colors)
{
    /// <summary>The recipe of the side art.</summary>
    public const string Recipe = "bmt.travels.lens-side-art/1";

    /// <summary>The share of the atlas's width a wall face spans: the ordinary picture's half.</summary>
    public const float Span = 0.5f;

    /// <summary>How many columns further out than the right wall's the left wall's distances lie.</summary>
    public const float Gap = 96f;

    /// <summary>
    ///     The atlas columns at each end of its art half that hold the ordinary picture instead of the art (as faded
    ///     ordinary texels): the first ones repeat the picture's first columns, the last ones its last columns. A wall
    ///     face's own coordinate runs 0 to <see cref="Span" />, and at the face's edge the interpolated value reaches
    ///     the boundary: without the guard it read the art's first column there, one bright pixel column down the edge
    ///     of every such face (seen on the corridor's end wall, November 30, 2026). Under multisampling the lens's
    ///     coordinate (Shared's, interpolated without centroid) is also read up to 0.375 of a pixel outside a face: it
    ///     reaches 0.375 times the art's width over the face's width in device pixels columns past the edge. The
    ///     narrowest face the lens still draws unfaded is the one-cell front face at the far edge of the fourth cell,
    ///     36 game pixels wide (fade row 1); twelve columns cover it while it is at least about 42 device pixels wide,
    ///     a 3D pane about 185 pixels tall (Inferred, with Dawnstar's art 1,350 columns wide). The art map never reads
    ///     these columns: the art's distances are padded past them (<c>TravelsGameLensArt.NearPad</c>), and the art is
    ///     refused where the black past the right wall's far column would be narrower than them.
    /// </summary>
    public const int GuardColumns = 12;

    /// <summary>The share of the slopes' range the art is widened by above the top edge and below the bottom edge.</summary>
    public const double SlopePad = 0.1;

    /// <summary>The last atlas made and the picture it was made of (see <see cref="Atlas" />).</summary>
    private KeptAtlas? _atlas;

    /// <summary>The atlas's columns: twice the art's.</summary>
    public int AtlasWidth => 2 * Width;

    /// <summary>The atlas's first column that holds art: after the ordinary half and the guard.</summary>
    public int AtlasArtFirst => Width + GuardColumns;

    /// <summary>The atlas's last column that holds art: before the guard at the atlas's end.</summary>
    public int AtlasArtLast => AtlasWidth - 1 - GuardColumns;

    /// <summary>
    ///     The atlas of a face: the ordinary picture, each texel <see cref="ColumnRepeat" /> x <see cref="RowRepeat" />
    ///     times, then the art.
    /// </summary>
    /// <param name="width">The ordinary picture's columns.</param>
    /// <param name="height">The ordinary picture's rows.</param>
    /// <param name="rgba">The ordinary picture: r, g, b, a per texel.</param>
    /// <returns>The atlas: <see cref="AtlasWidth" /> x <see cref="Height" /> texels of r, g, b, a.</returns>
    /// <exception cref="ArgumentNullException">The picture is null.</exception>
    /// <exception cref="ArgumentException">The picture is not the size the art was made for.</exception>
    public byte[] Atlas(int width, int height, byte[] rgba)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        if (width * ColumnRepeat != Width || height * RowRepeat != Height || rgba.Length != 4 * width * height)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"The lens art of {Width} x {Height} texels was made for a picture of {Width / ColumnRepeat} x " +
                $"{Height / RowRepeat}; one of {width} x {height} was given."), nameof(rgba));
        }

        // Every map of a sheet asks for the atlas of the same picture: the last one made is kept (the same bytes
        // for the same picture, so a race only makes it twice).
        var kept = _atlas;
        if (kept is not null && ReferenceEquals(kept.Picture, rgba))
        {
            return kept.Atlas;
        }

        var made = MakeAtlas(width, rgba);
        _atlas = new KeptAtlas(rgba, made);
        return made;
    }

    /// <summary>The atlas's texels: the ordinary picture's, repeated, then the art's, row by row.</summary>
    private byte[] MakeAtlas(int width, byte[] rgba)
    {
        var atlas = new byte[4 * AtlasWidth * Height];
        for (var y = 0; y < Height; y++)
        {
            var sourceRow = y / RowRepeat;
            for (var x = 0; x < Width; x++)
            {
                Array.Copy(rgba, 4 * (sourceRow * width + x / ColumnRepeat), atlas, 4 * (y * AtlasWidth + x), 4);
            }

            Array.Copy(Rgba, 4 * y * Width, atlas, 4 * (y * AtlasWidth + Width), 4 * Width);

            // The guard: the ordinary picture goes on where a coordinate just past its last column, or just before
            // its first, lands (the picture's first columns after it, its last columns before the atlas's end).
            Array.Copy(atlas, 4 * y * AtlasWidth, atlas, 4 * (y * AtlasWidth + Width), 4 * GuardColumns);
            Array.Copy(atlas, 4 * (y * AtlasWidth + Width - GuardColumns), atlas,
                4 * (y * AtlasWidth + AtlasWidth - GuardColumns), 4 * GuardColumns);
        }

        return atlas;
    }

    /// <summary>An atlas and the picture (by reference) it was made of.</summary>
    private sealed record KeptAtlas(byte[] Picture, byte[] Atlas);

    /// <summary>The art map that reads this art in an atlas of the given palette light image.</summary>
    /// <param name="imageDigest">The digest of the atlas's palette light image.</param>
    /// <param name="centerX">The view's middle column.</param>
    /// <param name="centerY">The view's middle row.</param>
    /// <returns>The art map: sheet mapping a = 0, b = 1, direction 1.</returns>
    public ScenePaletteLightArtMap ArtMap(string imageDigest, float centerX, float centerY)
    {
        return new ScenePaletteLightArtMap(imageDigest, centerX, centerY, 0f, 1f, PointX, PointY, 1f, DistanceNear,
            PeriodLog, SlopeLow, SlopeHigh, MirrorX, TravelsViewTable.Width, TravelsViewTable.Height);
    }
}
