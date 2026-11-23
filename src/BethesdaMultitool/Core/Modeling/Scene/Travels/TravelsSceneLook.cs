using System.Globalization;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.View;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>
///     A floor or ceiling tile unprojected from a background picture (see <see cref="TravelsSceneLook" />).
/// </summary>
/// <param name="Picture">The background picture's name.</param>
/// <param name="Width">The tile's columns: the picture's columns 0 to 35, one texel each.</param>
/// <param name="Height">The tile's rows, <see cref="TravelsSceneLook.TileRows" />.</param>
/// <param name="Rgba">The tile's pixels: r, g, b, a, row-major, top row first; row 0 is the far edge.</param>
/// <param name="FarRow">The picture row of tile row 0, three cells ahead.</param>
/// <param name="NearRow">The picture row of the last tile row, two cells ahead.</param>
/// <param name="Horizon">The horizon row the rows were unprojected about.</param>
/// <param name="HasTransparency">Whether any pixel of the tile has alpha 0.</param>
/// <param name="PictureSha256">The lower-case hex SHA-256 of the whole picture's decoded RGBA bytes.</param>
internal sealed record TravelsSceneTile(
    string Picture,
    int Width,
    int Height,
    byte[] Rgba,
    int FarRow,
    int NearRow,
    double Horizon,
    bool HasTransparency,
    string PictureSha256)
{
    /// <summary>
    ///     The picture rows as copied, before <see cref="TravelsSceneLook.Evened" /> scaled them; null when the tile was
    ///     not evened (its <see cref="Rgba" /> is then the copy itself).
    /// </summary>
    public byte[]? Unevened { get; init; }

    /// <summary>The picture rows as copied: <see cref="Unevened" />, or <see cref="Rgba" /> for a tile not evened.</summary>
    public byte[] CopiedRgba => Unevened ?? Rgba;
}

/// <summary>
///     What a Stormhold or Dawnstar map model shows that the games hold no data for: the floor and ceiling tiles
///     unprojected from the background picture, the lens they are unprojected with, and how many times a wall repeats
///     its tile across a cell. All DERIVED; none was compared with the games.
/// </summary>
/// <remarks>
///     <para>
///         <b>The lens.</b> The games have no camera: they draw a front face one cell wide 180, 144, 108 and
///         72 pixels wide one to four cells ahead (S6 5.5), linear in depth, so no perspective lens reproduces
///         all four. The closest plain lens has a focal length of <see cref="FocalPixels" />, two cells times the
///         144-pixel face two cells ahead, with its eye at the back edge of the player's cell: 288, 144, 96 and
///         72 pixels. On that face one pixel is one unit, so a point d cells ahead and h units below or above the
///         eye lies <see cref="ReferenceDepth" /> h / d rows from the horizon. The floor and ceiling tiles keep
///         this lens from the back edge; the scene's camera states its own, the same fit seen from the start eye
///         25 units inside the back edge (<c>TravelsSceneCamera.FocalPixels</c>, about 267.3 pixels a cell).
///     </para>
///     <para>
///         <b>The horizon</b> of the game's view is row top + H a / (a + b) (<see cref="Horizon" />): the wall
///         tile's first row plus the wall height less the eye height of <see cref="TravelsSceneArt" />.
///     </para>
///     <para>
///         <b>The tiles.</b> The game draws one background picture behind its walls, its columns 0 to 35 five
///         times across, the same in every frame (S6 3). Tile row j of <see cref="TileRows" /> (row 0 the far
///         edge) lies 3 - (j + 0.5) / 108 cells ahead; the floor tile takes the picture row that lies there below
///         the horizon, the ceiling tile the row above it, each rounded down and clamped to the picture, in
///         integers (<see cref="FloorRow" />, <see cref="CeilingRow" />). Two to three cells is the nearest whole
///         cell the game's view shows floor for (its last row, 155, lies about 1.9 cells ahead). A tile's column
///         i is picture column i, and a cell repeats the 36 columns <see cref="TileCopies" /> times (at 2.5 cells
///         a cell is 115 pixels wide). 108 rows make a square texel and exceed the 56 picture rows a cell of depth
///         spans at the near edge, so every row of the range is taken. The rows are copied as they are
///         (<see cref="FloorTile" />, <see cref="CeilingTile" />); the art then evens them (<see cref="Evened" />, since
///         November 20, 2026), as the picture's shading for its fixed view would otherwise repeat as a gradient cell by
///         cell, and the geometry mirrors every other row of cells (TravelsSceneGeometry.TileRows), as the picture is
///         not periodic over one cell.
///     </para>
///     <para>
///         <b>The wall repeat.</b> A wall face repeats its picture across a cell the number of times its face states
///         (<see cref="TravelsSceneWallFace.Repeat" />, which the art's metrics carry to the geometry as
///         <see cref="TravelsSceneMetrics.WallRepeat" />), a whole number of at least 1: a face's u runs from 0 to the
///         repeat, so a fraction would break the picture at every cell edge, and the geometry refuses a repeat below
///         1. A face cut from the game's front pieces (Stormhold's strip two cells ahead, and the far wall a Dawnstar
///         sheet keeps where its flattening is refused) repeats its picture <see cref="WallTileRepeat" /> times: the
///         number of 18-pixel columns a front face fills four cells ahead (S6 5.5). One to four cells ahead a front
///         face fills 10, 8, 6 and 4 columns. Stormhold draws one 18-pixel strip a distance, four strips of its sheet;
///         Dawnstar draws a 36-pixel tile one half a column one and two cells ahead (5 and 4 times), another 36-pixel
///         tile three cells ahead and an 18-pixel strip four cells ahead (S6 6.2, 6.3). A side wall flattened by this
///         app (<see cref="TravelsSceneArt.WallFace" />) repeats by a presentation choice, since the art cannot tell
///         the wall's length: a brick sheet's one brick period <see cref="FlatWallRepeat" /> times
///         (<see cref="TravelsSceneSideWall" />); the ice's tile and its mirror image, one picture,
///         <see cref="IceWallRepeat" /> times, so a cell shows <see cref="IceWallTilesPerCell" /> tiles
///         (<see cref="TravelsSceneIceWall" />). Written from the clean-room specification of the games' view code
///         (TRAVELS-3D S6), itself read from the games' classes with <c>javap</c> as a behavior oracle; nothing is
///         transliterated.
///     </para>
/// </remarks>
internal static class TravelsSceneLook
{
    /// <summary>The cells ahead of the reference face, the front face drawn 144 pixels wide.</summary>
    public const int ReferenceDepth = 2; // S6 5.5, row (0, 2)

    /// <summary>The focal length in pixels a cell: two cells times the 144-pixel face, 288.</summary>
    public const int FocalPixels =
        ReferenceDepth * TravelsViewTable.ColumnWidth * TravelsSceneUnits.ReferenceFaceColumns;

    /// <summary>The nearest depth a tile covers, in cells ahead of the eye.</summary>
    public const int TileNearDepth = ReferenceDepth;

    /// <summary>The farthest depth a tile covers, in cells ahead of the eye.</summary>
    public const int TileFarDepth = ReferenceDepth + 1;

    /// <summary>A tile's columns: the background picture's columns 0 to 35.</summary>
    public const int TileWidth = TravelsViewTable.FloorCopyWidth; // S6 3 item 3

    /// <summary>How many times a tile's columns repeat across a cell.</summary>
    public const int TileCopies = 3;

    /// <summary>A tile's rows: 3 x 36, so a texel is square in the model.</summary>
    public const int TileRows = TileCopies * TileWidth;

    /// <summary>
    ///     How many times a wall face cut from the game's front pieces repeats its picture across a cell; the art's
    ///     metrics carry it to the geometry (<see cref="TravelsSceneMetrics.WallRepeat" />).
    /// </summary>
    public const int WallTileRepeat = 4; // S6 5.5, row (0, 4): four 18-pixel columns

    /// <summary>
    ///     How many times a flattened brick side wall (<see cref="TravelsSceneSideWall" />) repeats its tile across a
    ///     cell: a presentation choice, a whole number, since the art cannot tell the wall's length. The tile spans
    ///     <see cref="TravelsSceneSideWall.TilePeriods" /> (2) brick periods, so at 1 a brick is about 72 units long.
    /// </summary>
    public const int FlatWallRepeat = 1;

    /// <summary>
    ///     How many tiles of a flattened ice side wall (<see cref="TravelsSceneIceWall" />) a cell face shows: a
    ///     presentation choice, a whole number; with the tile and its mirror image in one picture
    ///     (<see cref="TravelsSceneIceWall.Mirrored" />) it is even, as the picture holds two tiles.
    /// </summary>
    public const int IceWallTilesPerCell = 2;

    /// <summary>
    ///     How many times a flattened ice side wall repeats its picture across a cell: <see cref="IceWallTilesPerCell" />
    ///     over 2 when the picture is the tile and its mirror image, else <see cref="IceWallTilesPerCell" />.
    /// </summary>
    public const int IceWallRepeat = TravelsSceneIceWall.Mirrored ? IceWallTilesPerCell / 2 : IceWallTilesPerCell;

    /// <summary>The recipe of the floor and ceiling tiles and of the horizon.</summary>
    public const string TileRecipe = "bmt.travels.background-unprojected/1";

    /// <summary>The recipe of a floor or ceiling tile with its rows evened (<see cref="EvenRows" />).</summary>
    public const string EvenedTileRecipe = "bmt.travels.background-unprojected-evened/2";

    /// <summary>The rule of the wall repeat.</summary>
    public const string WallRepeatRule = "bmt.travels.wall-repeat/2";

    /// <summary>The horizon row of the game's view: top + height a / (a + b).</summary>
    /// <param name="top">The wall tile's first row.</param>
    /// <param name="height">The wall tile's rows, the wall height.</param>
    /// <param name="a">How many rows lower the face three cells ahead begins.</param>
    /// <param name="b">How many rows higher the face three cells ahead ends.</param>
    /// <returns>The row, a fraction.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The top is negative, or the height, a or b is not positive.
    /// </exception>
    public static double Horizon(int top, int height, int a, int b)
    {
        CheckArt(top, height, a, b);
        return top + (double)height * a / (a + b);
    }

    /// <summary>The picture row a floor tile row takes (see the type remarks).</summary>
    /// <param name="top">The wall tile's first row.</param>
    /// <param name="height">The wall height.</param>
    /// <param name="a">How many rows lower the face three cells ahead begins.</param>
    /// <param name="b">How many rows higher the face three cells ahead ends.</param>
    /// <param name="row">The tile row, 0 the far edge.</param>
    /// <returns>The picture row, not clamped.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An art number or the row is out of range.</exception>
    public static int FloorRow(int top, int height, int a, int b, int row)
    {
        CheckArt(top, height, a, b);
        var depth = Depth(row);
        var numerator = (long)height * a * depth + 2L * ReferenceDepth * TileRows * height * b;
        return top + (int)(numerator / ((long)(a + b) * depth));
    }

    /// <summary>The picture row a ceiling tile row takes (see the type remarks).</summary>
    /// <param name="top">The wall tile's first row.</param>
    /// <param name="height">The wall height.</param>
    /// <param name="a">How many rows lower the face three cells ahead begins.</param>
    /// <param name="b">How many rows higher the face three cells ahead ends.</param>
    /// <param name="row">The tile row, 0 the far edge.</param>
    /// <returns>The picture row, not clamped.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An art number or the row is out of range.</exception>
    public static int CeilingRow(int top, int height, int a, int b, int row)
    {
        CheckArt(top, height, a, b);
        var depth = Depth(row);
        var numerator = (long)height * a * (depth - 2L * ReferenceDepth * TileRows);
        return top + (int)(numerator / ((long)(a + b) * depth));
    }

    /// <summary>The floor tile of a background picture (see the type remarks).</summary>
    /// <param name="background">The background picture.</param>
    /// <param name="top">The wall tile's first row.</param>
    /// <param name="height">The wall height.</param>
    /// <param name="a">How many rows lower the face three cells ahead begins.</param>
    /// <param name="b">How many rows higher the face three cells ahead ends.</param>
    /// <returns>The tile.</returns>
    /// <exception cref="ArgumentNullException">The picture is null.</exception>
    /// <exception cref="ArgumentException">The picture is narrower than 36 pixels.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An art number is out of range.</exception>
    public static TravelsSceneTile FloorTile(TravelsPicture background, int top, int height, int a, int b)
    {
        return Tile(background, top, height, a, b, false);
    }

    /// <summary>The ceiling tile of a background picture (see the type remarks).</summary>
    /// <param name="background">The background picture.</param>
    /// <param name="top">The wall tile's first row.</param>
    /// <param name="height">The wall height.</param>
    /// <param name="a">How many rows lower the face three cells ahead begins.</param>
    /// <param name="b">How many rows higher the face three cells ahead ends.</param>
    /// <returns>The tile.</returns>
    /// <exception cref="ArgumentNullException">The picture is null.</exception>
    /// <exception cref="ArgumentException">The picture is narrower than 36 pixels.</exception>
    /// <exception cref="ArgumentOutOfRangeException">An art number is out of range.</exception>
    public static TravelsSceneTile CeilingTile(TravelsPicture background, int top, int height, int a, int b)
    {
        return Tile(background, top, height, a, b, true);
    }

    /// <summary>Twice the tile rows times a tile row's depth in cells: 2 N TileFarDepth - 2 row - 1.</summary>
    /// <param name="row">The tile row.</param>
    /// <returns>The doubled depth, an odd integer.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row is outside 0 to TileRows - 1.</exception>
    private static long Depth(int row)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, TileRows);
        return 2L * TileRows * TileFarDepth - 2L * row - 1;
    }

    /// <summary>Copies a tile's rows from a background picture.</summary>
    /// <param name="background">The picture.</param>
    /// <param name="top">The wall tile's first row.</param>
    /// <param name="height">The wall height.</param>
    /// <param name="a">How many rows lower the face three cells ahead begins.</param>
    /// <param name="b">How many rows higher the face three cells ahead ends.</param>
    /// <param name="ceiling">The ceiling's rows (true) or the floor's (false).</param>
    /// <returns>The tile.</returns>
    private static TravelsSceneTile Tile(TravelsPicture background, int top, int height, int a, int b, bool ceiling)
    {
        ArgumentNullException.ThrowIfNull(background);
        CheckArt(top, height, a, b);
        if (background.Width < TileWidth)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"{background.Name} is {background.Width} pixels wide; a floor or ceiling tile reads its columns 0 " +
                $"to {TileWidth - 1}."), nameof(background));
        }

        var rgba = new byte[4 * TileWidth * TileRows];
        var source = background.Rgba;
        var far = 0;
        var near = 0;
        for (var row = 0; row < TileRows; row++)
        {
            var at = ceiling ? CeilingRow(top, height, a, b, row) : FloorRow(top, height, a, b, row);
            at = Math.Clamp(at, 0, background.Height - 1);
            if (row == 0)
            {
                far = at;
            }

            near = at;
            source.Slice(4 * at * background.Width, 4 * TileWidth).CopyTo(rgba.AsSpan(4 * TileWidth * row));
        }

        var transparent = false;
        for (var alpha = 3; alpha < rgba.Length; alpha += 4)
        {
            if (rgba[alpha] == 0)
            {
                transparent = true;
                break;
            }
        }

        var digest = Convert.ToHexStringLower(SHA256.HashData(source));
        return new TravelsSceneTile(background.Name, TileWidth, TileRows, rgba, far, near,
            Horizon(top, height, a, b), transparent, digest);
    }

    /// <summary>
    ///     A floor or ceiling tile as the scene draws it (since November 20, 2026, the owner's review of the tiles): its
    ///     near half (<see cref="NearHalfMirrored" />, the picture's best and most even rows, two to two and a half cells
    ///     ahead) followed by that half's mirror image, so the tile repeats without a seam at the same scale, then its
    ///     rows evened (<see cref="EvenRows" />), so the picture's darkening with distance does not repeat as a gradient.
    ///     The far half's rows are left out: on Dawnstar's ice they are a deeper blue that no gain keeping the hue can
    ///     lift. <see cref="TravelsSceneTile.Unevened" /> keeps the rows as copied.
    /// </summary>
    /// <param name="tile">The tile as copied.</param>
    /// <returns>The tile evened; a tile already evened is returned as it is.</returns>
    /// <exception cref="ArgumentNullException">The tile is null.</exception>
    public static TravelsSceneTile Evened(TravelsSceneTile tile)
    {
        ArgumentNullException.ThrowIfNull(tile);
        if (tile.Unevened is not null)
        {
            return tile;
        }

        var half = NearHalfMirrored(tile.Rgba, tile.Width, tile.Height);
        return tile with { Rgba = EvenRows(half, tile.Width, tile.Height), Unevened = tile.Rgba };
    }

    /// <summary>
    ///     A tile's near half (its last height / 2 rows, the rows nearest the eye) followed by the same rows in reverse
    ///     order: a tile symmetric top to bottom that repeats without a seam; every texel is a texel of the near half.
    /// </summary>
    /// <param name="rgba">The tile: r, g, b, a per texel, row-major, row 0 the far edge.</param>
    /// <param name="width">The tile's columns.</param>
    /// <param name="height">The tile's rows, even.</param>
    /// <returns>A new array of the same size.</returns>
    /// <exception cref="ArgumentNullException">The pixels are null.</exception>
    /// <exception cref="ArgumentException">The pixels are not width x height x 4 bytes, or the height is odd.</exception>
    public static byte[] NearHalfMirrored(byte[] rgba, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (rgba.Length != 4L * width * height || height % 2 != 0)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A {width} x {height} tile of {rgba.Length} bytes cannot be halved."), nameof(rgba));
        }

        var row = 4 * width;
        var half = height / 2;
        var result = new byte[rgba.Length];
        for (var index = 0; index < half; index++)
        {
            // Rows 0 .. half - 1: the near half as it is (far to near); rows half .. height - 1: the same, near to far.
            Array.Copy(rgba, row * (half + index), result, row * index, row);
            Array.Copy(rgba, row * (half + index), result, row * (height - 1 - index), row);
        }

        return result;
    }

    /// <summary>
    ///     Evens a tile's rows (recipe <see cref="EvenedTileRecipe" />): each row's opaque texels are scaled by one gain,
    ///     the same for r, g and b, to the mean brightness ((r + g + b) / 3) of every opaque texel of the tile, each
    ///     texel's gain stopping where its brightest channel reaches 255 so that no hue moves; a see-through texel and
    ///     every alpha are left as they are, and a row without light keeps its texels.
    /// </summary>
    /// <param name="rgba">The tile: r, g, b, a per texel, row-major.</param>
    /// <param name="width">The tile's columns.</param>
    /// <param name="height">The tile's rows.</param>
    /// <returns>A new array, the tile evened.</returns>
    /// <exception cref="ArgumentNullException">The pixels are null.</exception>
    /// <exception cref="ArgumentException">The pixels are not width x height x 4 bytes.</exception>
    public static byte[] EvenRows(byte[] rgba, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        if (rgba.Length != 4L * width * height)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A {width} x {height} tile holds {4L * width * height} bytes, not {rgba.Length}."), nameof(rgba));
        }

        var total = 0.0;
        var count = 0;
        var rowMeans = new double[height];
        for (var row = 0; row < height; row++)
        {
            var sum = 0.0;
            var opaque = 0;
            for (var at = 4 * width * row; at < 4 * width * (row + 1); at += 4)
            {
                if (rgba[at + 3] == 0)
                {
                    continue;
                }

                sum += (rgba[at] + rgba[at + 1] + rgba[at + 2]) / 3.0;
                opaque++;
            }

            rowMeans[row] = opaque > 0 ? sum / opaque : 0;
            total += sum;
            count += opaque;
        }

        var evened = (byte[])rgba.Clone();
        if (count == 0)
        {
            return evened;
        }

        var target = total / count;
        for (var row = 0; row < height; row++)
        {
            if (!(rowMeans[row] > 0))
            {
                continue;
            }

            var gain = target / rowMeans[row];
            for (var at = 4 * width * row; at < 4 * width * (row + 1); at += 4)
            {
                if (rgba[at + 3] == 0)
                {
                    continue;
                }

                // Each texel keeps its hue: its gain stops where its brightest channel reaches 255, so a channel at 255
                // already (the deep blue of Dawnstar's ice) never lets the other two rise toward gray.
                var brightest = Math.Max(rgba[at], Math.Max(rgba[at + 1], rgba[at + 2]));
                var texelGain = brightest > 0 ? Math.Min(gain, 255.0 / brightest) : gain;
                for (var channel = 0; channel < 3; channel++)
                {
                    evened[at + channel] = (byte)Math.Min(255,
                        (int)Math.Round(rgba[at + channel] * texelGain, MidpointRounding.ToEven));
                }
            }
        }

        return evened;
    }

    /// <summary>Refuses art numbers the recipe cannot use.</summary>
    /// <param name="top">The wall tile's first row, 0 or more.</param>
    /// <param name="height">The wall height, positive.</param>
    /// <param name="a">Positive.</param>
    /// <param name="b">Positive.</param>
    /// <exception cref="ArgumentOutOfRangeException">A number is out of range.</exception>
    private static void CheckArt(int top, int height, int a, int b)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(top);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(a);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(b);
    }
}
