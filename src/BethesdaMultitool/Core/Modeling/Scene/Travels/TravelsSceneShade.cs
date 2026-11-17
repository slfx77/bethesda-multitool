using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.View;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>How one wall sheet's art darkens with distance, and the fade it gives (D9 rulings 3 and 4).</summary>
/// <remarks>
///     <para>
///         <b>The curve.</b> The games draw a front face in the reference tile's art one and two cells ahead, in piece 2
///         three cells ahead, in piece 3 four cells ahead, and nothing past the far edge of the fourth cell (TRAVELS-3D
///         S6 5.4, 6.1). The brightness of a piece is the mean of 0.299 R + 0.587 G + 0.114 B over the opaque pixels of
///         its columns as the game cuts them, every row. B1 is the reference tile's (piece 1), B2 piece 2's and B3
///         piece 3's. The level by view depth d from the eye is 1 to <see cref="NearStop" />, B2 / B1 at
///         <see cref="MiddleStop" />, B3 / B1 at <see cref="FarStop" />, 0 from <see cref="EndStop" />, linear between
///         (DERIVED: the art is drawn by hand, so the ratios are a fit to the install's own pictures, used as measured;
///         no ratio is a constant here).
///     </para>
///     <para>
///         <b>The factor of a surface</b> is <see cref="Level" /> over P, the brightness of the picture the surface
///         draws against B1: a picture shows its own colors at the depth where the game draws it. For the reference
///         tile P is 1; for Dawnstar's far wall it is the wall face's own brightness over B1
///         (<see cref="WallFacePicture" />). Floor, ceiling, closing faces, gates and cards take P = 1.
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
    public const string Rule = "bmt.travels.distance-fade/1";

    /// <summary>The depth to which the fade is full brightness: the face two cells ahead, 288 units.</summary>
    public const int NearStop = TravelsSceneLook.ReferenceDepth * TravelsSceneUnits.CellUnits;

    /// <summary>The depth of piece 2's brightness: three cells, 432 units.</summary>
    public const int MiddleStop = (TravelsSceneLook.ReferenceDepth + 1) * TravelsSceneUnits.CellUnits;

    /// <summary>The depth of piece 3's brightness: four cells, 576 units.</summary>
    public const int FarStop = (TravelsSceneLook.ReferenceDepth + 2) * TravelsSceneUnits.CellUnits;

    /// <summary>The depth from which the fade is black: the far edge of the fourth cell, 720 units.</summary>
    public const int EndStop = (TravelsSceneLook.ReferenceDepth + 3) * TravelsSceneUnits.CellUnits;

    private TravelsSceneShade(string sheet, double reference, double threeCells, double fourCells, double wallFace)
    {
        Sheet = sheet;
        Reference = reference;
        ThreeCells = threeCells;
        FourCells = fourCells;
        WallFace = wallFace;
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
    ///     The level at a view depth: 1 to <see cref="NearStop" />, linear to <see cref="MiddleLevel" />, then to
    ///     <see cref="FarLevel" />, then to 0 at <see cref="EndStop" />; 0 beyond.
    /// </summary>
    /// <param name="depth">The view depth from the eye, in units.</param>
    /// <returns>The level.</returns>
    public double Level(double depth)
    {
        if (depth <= NearStop)
        {
            return 1;
        }

        if (depth <= MiddleStop)
        {
            return 1 + (MiddleLevel - 1) * (depth - NearStop) / (MiddleStop - NearStop);
        }

        if (depth <= FarStop)
        {
            return MiddleLevel + (FarLevel - MiddleLevel) * (depth - MiddleStop) / (FarStop - MiddleStop);
        }

        if (depth < EndStop)
        {
            return FarLevel * (EndStop - depth) / (EndStop - FarStop);
        }

        return 0;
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
        return new TravelsSceneShade(sheet.Name, reference, threeCells, fourCells, wallFace);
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
