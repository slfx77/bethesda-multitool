using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Worlds.Travels;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>How one wall sheet's art darkens with distance, and the fade it gives (D9 rulings 3 and 4).</summary>
/// <remarks>
///     <para>
///         <b>The curve.</b> The games draw a front face in the reference tile's art one and two cells ahead, in piece 2
///         three cells ahead, in piece 3 four cells ahead, and nothing past the far edge of the fourth cell (TRAVELS-3D
///         S6 5.4, 6.1). The brightness of a piece is the mean of 0.299 R + 0.587 G + 0.114 B over the opaque pixels of
///         its columns as the game cuts them, every row. B1 is the reference tile's (piece 1), B2 piece 2's and B3
///         piece 3's (DERIVED: the art is drawn by hand, so the ratios are a fit to the install's own pictures, used as
///         measured; no ratio is a constant here).
///     </para>
///     <para>
///         <b>The size on screen.</b> The level is keyed to the width w in pixels that the scene's lens, F pixels a
///         cell (<see cref="TravelsSceneCamera.FocalPixels" />, the camera's one definition of it), gives a face one
///         cell wide at view depth d from the eye, w = F x 144 / d, not to a count of cells. The games draw that face
///         144, 108 and 72 pixels wide two to four cells ahead and leave a 36-pixel opening at the far edge of the
///         fourth (<see cref="TravelsSceneCamera.GameFaceWidth" />; S6 5.4, 5.5), shrinking linearly, where a
///         perspective lens draws the far edge of the fourth cell wider than the game's art does. The level is 1 for
///         w at or above <see cref="NearWidth" />, B2 / B1 at <see cref="MiddleWidth" />, B3 / B1 at
///         <see cref="FarWidth" /> and 0 at or below <see cref="EndWidth" />, linear in w between
///         (<see cref="LevelAtWidth" />). In depth that is 1 to <see cref="NearStop" /> (F), B2 / B1 at
///         <see cref="MiddleStop" /> (4 F / 3), B3 / B1 at <see cref="FarStop" /> (2 F) and 0 from
///         <see cref="EndStop" /> (4 F), and NOT linear in depth between: at w = 54, halfway from 72 to 36, the level
///         is B3 / B1 / 2, where a line in depth would give two thirds of B3 / B1. So with the fade on the view shows
///         walls past the fourth cell, dark where the game shows darkness; the game draws nothing there. DERIVED, a
///         presentation choice: the games have no fog or light.
///     </para>
///     <para>
///         <b>The factor of a surface</b> is <see cref="Level" /> over its divisor. For a cut face the divisor is P,
///         the brightness of the picture the surface draws against B1, measured on the picture drawn
///         (<see cref="WallFacePicture" />), so a picture shows its own colors at the depth where the game draws it:
///         P is 1 for the reference tile and the far wall's own brightness over B1 for Dawnstar's far wall. A
///         flattened brick side wall (<see cref="TravelsSceneSideWall" />) is evened toward B1, so its P is near 1 and
///         it is drawn at about its own colors up to <see cref="NearStop" />. A flattened ice side wall
///         (<see cref="TravelsSceneIceWall" />) is its own brightness reference: its divisor is 1
///         (<see cref="WallFaceDivisor" />), so it is drawn at its own colors up to <see cref="NearStop" />, and its P,
///         its ratio to the face two cells ahead, is stated, not applied (measured on the retail sheet: about 1.22, so
///         its front faces draw that much brighter than the game's front faces at the same distance). Floor, ceiling,
///         closing faces, gates and cards take P = 1.
///     </para>
///     <para>
///         <b>Refusals.</b> A piece or a wall face without an opaque pixel gives no brightness and is refused
///         (<see cref="InvalidDataException" />), never filled in. Written from the clean-room specification of the
///         games' view code (TRAVELS-3D S6), itself read from the games' classes with <c>javap</c> as a behavior oracle;
///         nothing is transliterated.
///     </para>
/// </remarks>
internal sealed class TravelsSceneShade
{
    /// <summary>The rule of the fade.</summary>
    public const string Rule = "bmt.travels.distance-fade/2";

    /// <summary>The width of full brightness: the game's face one cell wide two cells ahead, 144 pixels.</summary>
    public static int NearWidth { get; } = TravelsSceneCamera.GameFaceWidth(TravelsSceneLook.ReferenceDepth);

    /// <summary>The width of piece 2's brightness: the game's face three cells ahead, 108 pixels.</summary>
    public static int MiddleWidth { get; } = TravelsSceneCamera.GameFaceWidth(TravelsSceneLook.ReferenceDepth + 1);

    /// <summary>The width of piece 3's brightness: the game's face four cells ahead, 72 pixels.</summary>
    public static int FarWidth { get; } = TravelsSceneCamera.GameFaceWidth(TravelsSceneLook.ReferenceDepth + 2);

    /// <summary>
    ///     The width at and below which the fade is black: the opening the game leaves at the far edge of the fourth
    ///     cell, 36 pixels.
    /// </summary>
    public static int EndWidth { get; } = TravelsSceneCamera.GameFaceWidth(TravelsSceneLook.ReferenceDepth + 3);

    /// <summary>
    ///     The depth to which the fade is full brightness: where the camera's lens draws a face one cell wide
    ///     <see cref="NearWidth" /> pixels wide, F units (F the lens in pixels a cell).
    /// </summary>
    public static double NearStop { get; } = StopDepth(NearWidth, TravelsSceneCamera.FocalPixels);

    /// <summary>
    ///     The depth of piece 2's brightness: where the lens draws that face <see cref="MiddleWidth" /> pixels wide,
    ///     4 F / 3.
    /// </summary>
    public static double MiddleStop { get; } = StopDepth(MiddleWidth, TravelsSceneCamera.FocalPixels);

    /// <summary>
    ///     The depth of piece 3's brightness: where the lens draws that face <see cref="FarWidth" /> pixels wide, 2 F.
    /// </summary>
    public static double FarStop { get; } = StopDepth(FarWidth, TravelsSceneCamera.FocalPixels);

    /// <summary>
    ///     The depth from which the fade is black: where the lens draws that face <see cref="EndWidth" /> pixels wide,
    ///     4 F.
    /// </summary>
    public static double EndStop { get; } = StopDepth(EndWidth, TravelsSceneCamera.FocalPixels);

    private TravelsSceneShade(string sheet, double reference, double threeCells, double fourCells, double wallFace,
        bool wallFaceIsOwnReference)
    {
        Sheet = sheet;
        Reference = reference;
        ThreeCells = threeCells;
        FourCells = fourCells;
        WallFace = wallFace;
        WallFaceIsOwnReference = wallFaceIsOwnReference;
    }

    /// <summary>The wall sheet's name.</summary>
    public string Sheet { get; }

    /// <summary>B1: the brightness of the reference tile, piece 1.</summary>
    public double Reference { get; }

    /// <summary>B2: the brightness of piece 2, the face three cells ahead.</summary>
    public double ThreeCells { get; }

    /// <summary>B3: the brightness of piece 3, the face four cells ahead.</summary>
    public double FourCells { get; }

    /// <summary>The brightness of the picture a wall face draws (<see cref="TravelsSceneArt.WallFace" />).</summary>
    public double WallFace { get; }

    /// <summary>The level at <see cref="MiddleStop" />: B2 / B1.</summary>
    public double MiddleLevel => ThreeCells / Reference;

    /// <summary>The level at <see cref="FarStop" />: B3 / B1.</summary>
    public double FarLevel => FourCells / Reference;

    /// <summary>P of the wall face: its brightness over B1 (1 for the reference tile itself).</summary>
    public double WallFacePicture => WallFace / Reference;

    /// <summary>
    ///     Whether the wall face is its own brightness reference: a flattened ice side wall
    ///     (<see cref="TravelsSceneWallFaceKind.FlattenedIce" />), whose P is stated, not applied.
    /// </summary>
    public bool WallFaceIsOwnReference { get; }

    /// <summary>
    ///     The divisor of the wall face's factor, which is <see cref="Level" /> over it: 1 for a wall face that is its
    ///     own brightness reference, else P (<see cref="WallFacePicture" />).
    /// </summary>
    public double WallFaceDivisor => WallFaceIsOwnReference ? 1 : WallFacePicture;

    /// <summary>
    ///     The level at a view depth under the camera's lens: <see cref="LevelThroughLens" /> with
    ///     <see cref="TravelsSceneCamera.FocalPixels" />, so exactly 1 to <see cref="NearStop" /> and exactly 0 from
    ///     <see cref="EndStop" />.
    /// </summary>
    /// <param name="depth">The view depth from the eye, in units.</param>
    /// <returns>The level.</returns>
    public double Level(double depth)
    {
        return LevelThroughLens(depth, TravelsSceneCamera.FocalPixels);
    }

    /// <summary>
    ///     The level at a view depth under a lens of <paramref name="focalPixels" /> pixels a cell: exactly 1 at or
    ///     nearer than the depth at which the lens draws a face one cell wide <see cref="NearWidth" /> pixels wide,
    ///     exactly 0 at or past the depth at which it draws it <see cref="EndWidth" /> pixels wide, and between them
    ///     <see cref="LevelAtWidth" /> of the width F x 144 / depth; a depth that is not a number gives 0.
    /// </summary>
    /// <param name="depth">The view depth from the eye, in units.</param>
    /// <param name="focalPixels">The lens in pixels a cell, positive and finite.</param>
    /// <returns>The level.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The lens is not positive and finite.</exception>
    public double LevelThroughLens(double depth, double focalPixels)
    {
        if (depth <= StopDepth(NearWidth, focalPixels))
        {
            return 1;
        }

        if (depth >= StopDepth(EndWidth, focalPixels))
        {
            return 0;
        }

        return LevelAtWidth(focalPixels * TravelsSceneUnits.CellUnits / depth);
    }

    /// <summary>
    ///     The level for the width in pixels a lens gives a face one cell wide: 1 at or above <see cref="NearWidth" />,
    ///     linear in the width to <see cref="MiddleLevel" /> at <see cref="MiddleWidth" />, to <see cref="FarLevel" />
    ///     at <see cref="FarWidth" /> and to 0 at <see cref="EndWidth" />; 0 at or below it, and for a width that is
    ///     not a number.
    /// </summary>
    /// <param name="width">The width in pixels.</param>
    /// <returns>The level.</returns>
    public double LevelAtWidth(double width)
    {
        if (width >= NearWidth)
        {
            return 1;
        }

        if (width >= MiddleWidth)
        {
            return MiddleLevel + (1 - MiddleLevel) * (width - MiddleWidth) / (NearWidth - MiddleWidth);
        }

        if (width >= FarWidth)
        {
            return FarLevel + (MiddleLevel - FarLevel) * (width - FarWidth) / (MiddleWidth - FarWidth);
        }

        if (width > EndWidth)
        {
            return FarLevel * (width - EndWidth) / (FarWidth - EndWidth);
        }

        return 0;
    }

    /// <summary>The view depth at which a lens draws a face one cell wide a given width: F x 144 / width.</summary>
    /// <param name="width">The width in pixels, positive.</param>
    /// <param name="focalPixels">The lens in pixels a cell, positive and finite.</param>
    /// <returns>The depth in units.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The width is not positive, or the lens is not positive and finite.
    /// </exception>
    public static double StopDepth(int width, double focalPixels)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        if (!double.IsFinite(focalPixels) || focalPixels <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(focalPixels), focalPixels, "A lens is positive and finite.");
        }

        return focalPixels * TravelsSceneUnits.CellUnits / width;
    }

    /// <summary>Measures the shade of an art's wall sheet (see the type remarks).</summary>
    /// <param name="pictures">The game's view pictures.</param>
    /// <param name="art">The art, which names the sheet and holds the wall face.</param>
    /// <returns>The shade.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidDataException">A piece or the wall face has no opaque pixel.</exception>
    public static TravelsSceneShade Measure(TravelsViewPictures pictures, TravelsSceneArt art)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentNullException.ThrowIfNull(art);
        var sheet = pictures[art.Wall.Picture];
        var game = pictures.Game;
        var reference = PieceBrightness(sheet, game, TravelsSceneArt.ReferencePiece);
        var threeCells = PieceBrightness(sheet, game, TravelsSceneArt.FarPiece);
        var fourCells = PieceBrightness(sheet, game, TravelsSceneArt.FarWallPiece);
        var wallFace = Brightness(art.WallFace.Rgba, "the wall face");
        return new TravelsSceneShade(sheet.Name, reference, threeCells, fourCells, wallFace,
            art.WallFace.Kind == TravelsSceneWallFaceKind.FlattenedIce);
    }

    /// <summary>
    ///     The mean 0.299 R + 0.587 G + 0.114 B over the opaque pixels (alpha not 0) of the columns of a piece as the
    ///     game cuts it, every row: 36 columns for Dawnstar's pieces 0 to 2, 18 otherwise (S6 6.2, 6.3).
    /// </summary>
    /// <param name="sheet">The wall sheet.</param>
    /// <param name="game">The game, which places the piece on its sheet.</param>
    /// <param name="piece">The piece, 0 to 11.</param>
    /// <returns>The brightness.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="InvalidDataException">The sheet is too narrow, or the columns hold no opaque pixel.</exception>
    public static double PieceBrightness(TravelsPicture sheet, TravelsViewGame game, int piece)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(game);
        var start = game.WallSource(piece, false).Start;
        var width = TravelsViewTable.ColumnWidth;
        if (game.SplitsFrontTiles && piece <= TravelsSceneArt.FarPiece)
        {
            width = 2 * TravelsViewTable.ColumnWidth; // S6 6.3: both halves of a 36-pixel front tile
        }

        if (start + width > sheet.Width)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{sheet.Name} is {sheet.Width} pixels wide; {game.Title}'s face {piece + 1} cells ahead needs " +
                $"columns {start} to {start + width - 1}."));
        }

        var rgba = sheet.Rgba;
        var sum = 0.0;
        var count = 0;
        for (var y = 0; y < sheet.Height; y++)
        {
            for (var x = start; x < start + width; x++)
            {
                var at = 4 * (y * sheet.Width + x);
                if (rgba[at + 3] == 0)
                {
                    continue;
                }

                sum += Luma(rgba[at], rgba[at + 1], rgba[at + 2]);
                count++;
            }
        }

        if (count == 0)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{sheet.Name} has no opaque pixel in columns {start} to {start + width - 1}: {game.Title}'s face " +
                $"{piece + 1} cells ahead gives no brightness."));
        }

        return sum / count;
    }

    /// <summary>The mean 0.299 R + 0.587 G + 0.114 B over the opaque pixels (alpha not 0) of RGBA bytes.</summary>
    /// <param name="rgba">r, g, b, a per pixel, row-major.</param>
    /// <param name="what">What the pixels are, for the message.</param>
    /// <returns>The brightness.</returns>
    /// <exception cref="ArgumentException">The byte count is not a multiple of 4.</exception>
    /// <exception cref="InvalidDataException">No opaque pixel; the message names <paramref name="what" />.</exception>
    public static double Brightness(ReadOnlySpan<byte> rgba, string what)
    {
        if (rgba.Length % 4 != 0)
        {
            throw new ArgumentException("RGBA bytes come four a pixel.", nameof(rgba));
        }

        var sum = 0.0;
        var count = 0;
        for (var at = 0; at < rgba.Length; at += 4)
        {
            if (rgba[at + 3] == 0)
            {
                continue;
            }

            sum += Luma(rgba[at], rgba[at + 1], rgba[at + 2]);
            count++;
        }

        if (count == 0)
        {
            throw new InvalidDataException(what + " has no opaque pixel, so it gives no brightness.");
        }

        return sum / count;
    }

    /// <summary>0.299 R + 0.587 G + 0.114 B.</summary>
    private static double Luma(byte red, byte green, byte blue)
    {
        return 0.299 * red + 0.587 * green + 0.114 * blue;
    }
}
