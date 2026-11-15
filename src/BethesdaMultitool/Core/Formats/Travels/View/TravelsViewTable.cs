using System.Collections.Immutable;

namespace BethesdaMultitool.Core.Formats.Travels.View;

/// <summary>One row of a column's search list: the cell it reads and the face it draws when that cell is solid.</summary>
/// <param name="Front">True for a front face (the game's kind 12), false for a side face.</param>
/// <param name="Depth">The depth index, the forward distance less one.</param>
/// <param name="Lateral">The cell's sideways offset from the player: negative to the left.</param>
/// <param name="Forward">The cell's distance ahead of the player, 1 to 4.</param>
internal readonly record struct TravelsViewRow(bool Front, int Depth, int Lateral, int Forward);

/// <summary>
///     The fixed tables of the Stormhold and Dawnstar view: the view area's size, the ten columns and their six-row
///     search lists, and the piece a hit draws.
/// </summary>
/// <remarks>
///     <para>
///         <b>Columns.</b> The view area is 176 x 156 pixels; ten 18-pixel columns cover it, column 9 showing 14 of its
///         pixels. Columns 0 to 4 take the five entries of the game's column table in order; columns 5 to 9 take entries
///         4 to 0 with the sideways offset negated. Each entry lists six cells, nearest first, repeated rows included; the
///         first solid one ends the column's search.
///     </para>
///     <para>
///         <b>Pieces.</b> A front face at depth d draws piece d; a side face draws 8 + d in the left half and 7 - d in
///         the right half. Both games share these tables. Written from the clean-room specification of the games' view
///         code (TRAVELS-3D S6 1.2, 3, 5 and 6.1), itself read from the games' classes with <c>javap</c> as a behavior
///         oracle; nothing is transliterated.
///     </para>
/// </remarks>
internal static class TravelsViewTable
{
    /// <summary>The view area's width in pixels.</summary>
    public const int Width = 176; // S6 1.2

    /// <summary>The view area's height in pixels.</summary>
    public const int Height = 156; // S6 1.2

    /// <summary>The columns of the wall pass.</summary>
    public const int ColumnCount = 10; // S6 5.1

    /// <summary>The width of one column, and of one strip of a wall sheet.</summary>
    public const int ColumnWidth = 18; // S6 5.1

    /// <summary>The cells a column searches.</summary>
    public const int RowsPerColumn = 6; // S6 5.2

    /// <summary>The copies of the floor picture across the view.</summary>
    public const int FloorCopies = 5; // S6 3 item 3

    /// <summary>The width of one floor copy.</summary>
    public const int FloorCopyWidth = 36; // S6 3 item 3

    /// <summary>The screen row a gate's picture starts at.</summary>
    public const int GateTop = 8; // S6 7.1 item 2, 8 item 3

    /// <summary>The columns of the left half, which read the table's entries in order.</summary>
    private const int LeftColumns = 5;

    /// <summary>The piece of the nearest side faces in the right half.</summary>
    private const int RightSidePiece = 7;

    /// <summary>The piece of the nearest side faces in the left half.</summary>
    private const int LeftSidePiece = 8;

    // S6 5.2: the five entries of the column table, rows 1 to 6 each, as (front, depth, lateral, forward).
    // Retained record: docs/formats/reference/travels-mobile.md, "Stormhold and Dawnstar: the game's screen"
    /// <summary>The game's column table: five entries of six rows, as the game lists them.</summary>
    public static ImmutableArray<ImmutableArray<TravelsViewRow>> Entries { get; } =
    [
        [
            new TravelsViewRow(true, 0, 0, 1),
            new TravelsViewRow(false, 0, -1, 1),
            new TravelsViewRow(true, 1, -1, 2),
            new TravelsViewRow(true, 2, -1, 3),
            new TravelsViewRow(false, 2, -2, 3),
            new TravelsViewRow(true, 3, -2, 4)
        ],
        [
            new TravelsViewRow(true, 0, 0, 1),
            new TravelsViewRow(true, 1, 0, 2),
            new TravelsViewRow(false, 1, -1, 2),
            new TravelsViewRow(true, 2, -1, 3),
            new TravelsViewRow(true, 3, -1, 4),
            new TravelsViewRow(true, 3, -1, 4)
        ],
        [
            new TravelsViewRow(true, 0, 0, 1),
            new TravelsViewRow(true, 1, 0, 2),
            new TravelsViewRow(true, 2, 0, 3),
            new TravelsViewRow(false, 2, -1, 3),
            new TravelsViewRow(true, 3, -1, 4),
            new TravelsViewRow(true, 3, -1, 4)
        ],
        [
            new TravelsViewRow(true, 0, 0, 1),
            new TravelsViewRow(true, 1, 0, 2),
            new TravelsViewRow(true, 2, 0, 3),
            new TravelsViewRow(true, 3, 0, 4),
            new TravelsViewRow(false, 3, -1, 4),
            new TravelsViewRow(false, 3, -1, 4)
        ],
        [
            new TravelsViewRow(true, 0, 0, 1),
            new TravelsViewRow(true, 1, 0, 2),
            new TravelsViewRow(true, 2, 0, 3),
            new TravelsViewRow(true, 3, 0, 4),
            new TravelsViewRow(true, 3, 0, 4),
            new TravelsViewRow(true, 3, 0, 4)
        ]
    ];

    /// <summary>The half a column lies in.</summary>
    /// <param name="column">The column, 0 to 9.</param>
    /// <returns>-1 for columns 0 to 4 (left), 1 for columns 5 to 9 (right).</returns>
    /// <exception cref="ArgumentOutOfRangeException">The column is not 0 to 9.</exception>
    public static int Side(int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, ColumnCount);
        if (column < LeftColumns)
        {
            return -1;
        }

        return 1;
    }

    /// <summary>One row of a column's search list, the right half's sideways offset negated.</summary>
    /// <param name="column">The column, 0 to 9.</param>
    /// <param name="rowIndex">The row, 0 to 5 (rows 1 to 6).</param>
    /// <returns>The row.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The column or the row is out of range.</exception>
    public static TravelsViewRow Row(int column, int rowIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(column, ColumnCount);
        ArgumentOutOfRangeException.ThrowIfNegative(rowIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(rowIndex, RowsPerColumn);
        if (column < LeftColumns)
        {
            return Entries[column][rowIndex];
        }

        var mirrored = Entries[ColumnCount - 1 - column][rowIndex];
        return mirrored with { Lateral = -mirrored.Lateral };
    }

    /// <summary>The piece a hit on a row draws.</summary>
    /// <param name="row">The row that stopped the search.</param>
    /// <param name="side">The column's half: -1 left, 1 right.</param>
    /// <returns>The piece, 0 to 11.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The side is not -1 or 1.</exception>
    public static int Piece(TravelsViewRow row, int side)
    {
        if (side is not (-1 or 1))
        {
            throw new ArgumentOutOfRangeException(nameof(side), side, "A side is -1 (left) or 1 (right).");
        }

        if (row.Front)
        {
            return row.Depth;
        }

        if (side < 0)
        {
            return LeftSidePiece + row.Depth;
        }

        return RightSidePiece - row.Depth;
    }
}
