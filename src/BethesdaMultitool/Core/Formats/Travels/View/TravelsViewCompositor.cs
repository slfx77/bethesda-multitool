using System.Collections.Immutable;
using BethesdaMultitool.Core.Formats.Travels.Generation;

namespace BethesdaMultitool.Core.Formats.Travels.View;

/// <summary>The cell that stopped one column's search, and how its piece was drawn.</summary>
/// <param name="RowNumber">The row of the column's list, 1 to 6.</param>
/// <param name="Row">The row as the column reads it (the right half's sideways offset negated).</param>
/// <param name="Value">The cell's value that stopped the search.</param>
/// <param name="Gate">Whether a gate was drawn rather than a wall.</param>
/// <param name="Piece">The piece, 0 to 11.</param>
/// <param name="SecondHalf">Whether the second half of a Dawnstar tile was drawn.</param>
/// <param name="Picture">The picture drawn from.</param>
/// <param name="Top">The screen row the picture's row 0 lands on: 0, or 8 for a gate.</param>
/// <param name="SourceStart">The picture column of the column's first screen column.</param>
/// <param name="Mirrored">Whether the picture columns were read right to left.</param>
internal sealed record TravelsViewHit(
    int RowNumber,
    TravelsViewRow Row,
    TravelsCellBits Value,
    bool Gate,
    int Piece,
    bool SecondHalf,
    string Picture,
    int Top,
    int SourceStart,
    bool Mirrored);

/// <summary>One column of the wall pass.</summary>
/// <param name="Column">The column, 0 to 9.</param>
/// <param name="X">Its first screen column.</param>
/// <param name="VisibleWidth">The screen columns it covers inside the view area: 18, or 14 for column 9.</param>
/// <param name="Hit">The cell that stopped its search, or null when none did and nothing was drawn.</param>
internal sealed record TravelsViewColumnDraw(int Column, int X, int VisibleWidth, TravelsViewHit? Hit);

/// <summary>The view area of one frame and the record of how it was drawn.</summary>
/// <param name="Game">The game.</param>
/// <param name="ViewerMapId">The map the player stands in.</param>
/// <param name="X">The player's column, as given.</param>
/// <param name="Y">The player's row, as given.</param>
/// <param name="Facing">The facing, 1 to 4.</param>
/// <param name="FloorPicture">The background picture.</param>
/// <param name="Rgba">The 176 x 156 RGBA pixels, row-major, alpha 255 everywhere.</param>
/// <param name="Columns">The ten columns of the wall pass in order.</param>
internal sealed record TravelsViewFrame(
    TravelsViewGame Game,
    int ViewerMapId,
    int X,
    int Y,
    int Facing,
    string FloorPicture,
    ReadOnlyMemory<byte> Rgba,
    ImmutableArray<TravelsViewColumnDraw> Columns);

/// <summary>
///     Draws the view area of the Stormhold or Dawnstar screen, 176 x 156 pixels, for a map, a cell and a facing: black,
///     the background, the walls and, in Dawnstar, the gates.
/// </summary>
/// <remarks>
///     <para>
///         <b>Order.</b> The window of cells is filled first (a refusal of the cell read stops the frame before any
///         pixel). Then the whole area is black; then five copies of the floor picture at x 0, 36, 72, 108 and 144, as
///         when the player is neither Blind nor under status 4; then the ten columns in order, each drawing the piece
///         of the first of its six cells that is rock (or, in Dawnstar, a gate), clipped to its own 18 screen columns.
///         Dawnstar's pieces 0 and 1 alternate their tile halves through one flag and piece 2 through another; both are
///         false at the start of the pass, carried across the middle, and moved alike by walls and gates; Stormhold has
///         no flags. Written from the clean-room specification of the games' view code (TRAVELS-3D S6 1.4, 3, 5 to 8),
///         itself read from the games' classes with <c>javap</c> as a behavior oracle; nothing is transliterated.
///     </para>
///     <para>
///         <b>Exact for the area (Inferred).</b> The game draws into a 176 x 208 canvas whose clip height is the canvas
///         height; every draw is a per-pixel copy, so nothing drawn at row 156 or below changes a pixel above it, and a
///         176 x 156 canvas gets the same rows 0 to 155. The clip reset after a piece changes nothing, since every piece
///         sets its own clip first. The F = 0 cells and Stormhold's own-cell zero are never read.
///     </para>
///     <para>
///         <b>Pure.</b> No file, clock, random or state between calls: the frame depends only on the arguments.
///     </para>
/// </remarks>
internal static class TravelsViewCompositor
{
    /// <summary>Draws one frame's view area (see the type remarks).</summary>
    /// <param name="pictures">The game's pictures.</param>
    /// <param name="sample">The cell read of the viewer's map: the value of cell (x, y) of its grid.</param>
    /// <param name="viewerMapId">The 1-based id of the map the player stands in.</param>
    /// <param name="x">The player's column.</param>
    /// <param name="y">The player's row.</param>
    /// <param name="facing">The facing: 1 north, 2 east, 3 south, 4 west.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="ArgumentNullException">The pictures or the cell read are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The map id is below 1, or the facing is not 1 to 4.</exception>
    public static TravelsViewFrame Compose(TravelsViewPictures pictures, Func<int, int, TravelsCellBits> sample,
        int viewerMapId, int x, int y, int facing)
    {
        ArgumentNullException.ThrowIfNull(pictures);
        ArgumentOutOfRangeException.ThrowIfLessThan(viewerMapId, 1);
        var game = pictures.Game;
        var window = TravelsViewWindow.Fill(sample, x, y, facing);

        var canvas = new byte[TravelsViewTable.Width * TravelsViewTable.Height * 4];
        for (var alpha = 3; alpha < canvas.Length; alpha += 4)
        {
            canvas[alpha] = 255;
        }

        var floor = pictures[game.FloorPicture(viewerMapId)];
        for (var copy = 0; copy < TravelsViewTable.FloorCopies; copy++)
        {
            TravelsPictureCopy.CopyColumns(canvas, TravelsViewTable.Width, TravelsViewTable.Height, floor,
                TravelsViewTable.FloorCopyWidth * copy, TravelsViewTable.FloorCopyWidth, 0, 0, false);
        }

        var nearTilePhase = false;
        var farTilePhase = false;
        var columns = new List<TravelsViewColumnDraw>(TravelsViewTable.ColumnCount);
        for (var column = 0; column < TravelsViewTable.ColumnCount; column++)
        {
            var x0 = TravelsViewTable.ColumnWidth * column;
            var visible = Math.Min(TravelsViewTable.ColumnWidth, TravelsViewTable.Width - x0);
            var side = TravelsViewTable.Side(column);
            TravelsViewHit? hit = null;
            for (var rowIndex = 0; rowIndex < TravelsViewTable.RowsPerColumn; rowIndex++)
            {
                var row = TravelsViewTable.Row(column, rowIndex);
                var value = window[row.Lateral, row.Forward];
                var wall = (value & TravelsCellBits.Rock) != 0;
                var gate = game.DrawsGates && !wall && (value & TravelsCellBits.Gate) != 0;
                if (!wall && !gate)
                {
                    continue;
                }

                var piece = TravelsViewTable.Piece(row, side);
                bool second;
                if (!game.SplitsFrontTiles)
                {
                    second = false;
                }
                else if (piece <= 1)
                {
                    second = nearTilePhase;
                    nearTilePhase = !nearTilePhase;
                    farTilePhase = false;
                }
                else if (piece == 2)
                {
                    second = farTilePhase;
                    nearTilePhase = false;
                    farTilePhase = !farTilePhase;
                }
                else
                {
                    second = false;
                    nearTilePhase = false;
                }

                var source = game.WallSource(piece, second);
                string name;
                int top;
                if (gate)
                {
                    name = game.GatePicture!;
                    top = TravelsViewTable.GateTop;
                }
                else
                {
                    name = game.WallPicture(viewerMapId);
                    top = 0;
                }

                TravelsPictureCopy.CopyColumns(canvas, TravelsViewTable.Width, TravelsViewTable.Height, pictures[name],
                    x0, TravelsViewTable.ColumnWidth, top, source.Start, source.Mirrored);
                hit = new TravelsViewHit(rowIndex + 1, row, value, gate, piece, second, name, top, source.Start,
                    source.Mirrored);
                break;
            }

            columns.Add(new TravelsViewColumnDraw(column, x0, visible, hit));
        }

        return new TravelsViewFrame(game, viewerMapId, x, y, facing, floor.Name, canvas, [.. columns]);
    }
}
