using System.Collections;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The per-game tables that place a game's record types the record tree's builder does not name into the category
///     vocabulary of the record tree and <c>stats</c>: a classic game's synthesized types
///     (<see cref="ClassicGameAnalyzer" />, Daggerfall's <see cref="DaggerfallRecordCategories" />) and Morrowind's
///     topics, responses, start scripts, cells, landscape and path grids (<see cref="Tes3RecordCategories" />). Every
///     other game gets none, so its types stay where they were: the tree's "Other Records" and <c>stats</c>' "Other".
///     A table is chosen by GAME, never by a signature prefix (Dawnstar's types also begin with D).
/// </summary>
internal static class ClassicRecordCategories
{
    /// <summary>The game's table in display order, or an empty list.</summary>
    public static IReadOnlyList<ClassicRecordCategoryRow> RowsFor(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Daggerfall => DaggerfallRecordCategories.Rows,
            BethesdaGame.Morrowind => Tes3RecordCategories.Rows,
            _ => []
        };
    }

    /// <summary>
    ///     The record tree's type groups of <paramref name="treeCategory" /> for <paramref name="game" />, in table
    ///     order: one (label, records) pair per row of that category whose type has records. Every row's type of that
    ///     category is REMOVED from <paramref name="byType" /> (an empty list too), as the tree builder's own Pick
    ///     does, so the "Other Records" catch-all does not list it again. A type the table does not name stays.
    /// </summary>
    public static (string Name, IList Records)[] TakeTreeGroups(
        BethesdaGame game,
        string treeCategory,
        Dictionary<string, IList> byType)
    {
        ArgumentNullException.ThrowIfNull(treeCategory);
        ArgumentNullException.ThrowIfNull(byType);

        var groups = new List<(string Name, IList Records)>();
        foreach (var row in RowsFor(game))
        {
            if (!string.Equals(row.TreeCategory, treeCategory, StringComparison.Ordinal))
            {
                continue;
            }

            if (byType.Remove(row.RecordType, out var records) && records.Count > 0)
            {
                groups.Add((row.TypeName, records));
            }
        }

        return [.. groups];
    }
}
