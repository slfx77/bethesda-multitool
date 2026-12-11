using System.Collections;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The per-game tables that place a game's record types the record tree's builder does not name into the category
///     vocabulary of the record tree and <c>stats</c>: a classic game's synthesized types
///     (<see cref="ClassicGameAnalyzer" />, Daggerfall's <see cref="DaggerfallRecordCategories" />, Battlespire's
///     <see cref="BattlespireRecordCategories" />, Fallout's and Fallout 2's <see cref="FalloutRecordCategories" />,
///     Fallout Tactics' <see cref="TacticsRecordCategories" />) and Morrowind's
///     topics, responses, start scripts, cells, landscape and path grids (<see cref="Tes3RecordCategories" />). Every
///     other game gets none, so its types stay where they were: the tree's "Other Records" and <c>stats</c>' "Other".
///     <see cref="RowsFor" /> is the one place that picks a table, from the loaded collection, never by a signature
///     prefix (Dawnstar's types also begin with D).
/// </summary>
internal static class ClassicRecordCategories
{
    /// <summary>
    ///     The table of the load <paramref name="records" /> came from, in display order, or an empty list: the record
    ///     tree and <c>stats</c> both read it here. A TES3-framed load (<see cref="RecordCollection.IsTes3" />) takes
    ///     Morrowind's table whatever its game says (the marker that also picks the TES3 parser,
    ///     SemanticFileLoader.ParseRecords). A real Morrowind plugin loads with its game Morrowind since
    ///     MW-GAME-IDENTITY (before, the file analyzer read the game from a TES4 header only and it loaded with <see
    ///     cref="BethesdaGame.Unknown" />); the table still follows the marker, so a collection built with TES3 framing
    ///     and no game takes it too. Every other load is chosen by its game (Daggerfall's install loads with its game,
    ///     ClassicGameAnalyzer).
    /// </summary>
    /// <param name="records">The loaded records (a merged load order included).</param>
    /// <returns>The table's rows, or an empty list.</returns>
    public static IReadOnlyList<ClassicRecordCategoryRow> RowsFor(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        if (records.IsTes3)
        {
            return Tes3RecordCategories.Rows;
        }

        return records.Game switch
        {
            BethesdaGame.Daggerfall => DaggerfallRecordCategories.Rows,
            BethesdaGame.Battlespire => BattlespireRecordCategories.Rows,
            BethesdaGame.Fallout1 or BethesdaGame.Fallout2 => FalloutRecordCategories.Rows,
            BethesdaGame.FalloutTactics => TacticsRecordCategories.Rows,
            _ => []
        };
    }

    /// <summary>
    ///     The record tree's type groups of <paramref name="treeCategory" /> for the load of
    ///     <paramref name="records" /> (<see cref="RowsFor" />), in table order: one (label, records) pair per row of
    ///     that category whose type has records. Every row's type of that category is REMOVED from
    ///     <paramref name="byType" /> (an empty list too), as the tree builder's own Pick does, so the "Other Records"
    ///     catch-all does not list it again. A type the table does not name stays.
    /// </summary>
    /// <param name="records">The loaded records the tree is built from.</param>
    /// <param name="treeCategory">The tree category the builder is filling.</param>
    /// <param name="byType">The builder's generic records by signature, not yet placed.</param>
    /// <returns>The category's type groups.</returns>
    public static (string Name, IList Records)[] TakeTreeGroups(
        RecordCollection records,
        string treeCategory,
        Dictionary<string, IList> byType)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(treeCategory);
        ArgumentNullException.ThrowIfNull(byType);

        var groups = new List<(string Name, IList Records)>();
        foreach (var row in RowsFor(records))
        {
            if (!string.Equals(row.TreeCategory, treeCategory, StringComparison.Ordinal))
            {
                continue;
            }

            byType.Remove(row.RecordType, out var typeRecords);
            if (records.IsTes3 && row.RecordType == "CELL" && records.Cells.Count > 0)
            {
                typeRecords = records.Cells;
            }

            if (typeRecords is { Count: > 0 })
            {
                groups.Add((row.TypeName, typeRecords));
            }
        }

        return [.. groups];
    }
}
