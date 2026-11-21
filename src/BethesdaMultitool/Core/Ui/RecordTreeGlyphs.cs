namespace BethesdaMultitool.Core.Ui;

/// <summary>
///     The Records tree's icons (QUEST-DIALOGUE-UI R2-4, the owner's "the icon usage seems inconsistent and perhaps
///     unnecessary"): one Segoe Fluent glyph per top-level category, thirteen categories and thirteen distinct glyphs
///     (the twelve the design counts and "Other Records", whose glyph HEAD already drew), and none on the rows below a
///     category (a record type row and a record row say what they are by their name, their indent and their category:
///     P2, Q15). The rule for the Records and Dialogue tabs: an
///     icon appears only where it names a category the row's text does not name (these rows) or a state (the When
///     marks, Play); never one icon repeated on peers; every icon has words beside it or a tooltip and a name.
/// </summary>
internal static class RecordTreeGlyphs
{
    /// <summary>The category glyphs by the category's name, as EsmBrowserTreeBuilder names its categories.</summary>
    internal static readonly IReadOnlyDictionary<string, string> Categories =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Characters"] = "\uE77B",
            ["AI"] = "\uE8AB",
            ["Quests & Dialogue"] = "\uE8BD",
            ["Items"] = "\uE7BF",
            ["Abilities"] = "\uE945",
            ["World Objects"] = "\uE774",
            ["Game Data"] = "\uE8F1",
            ["Graphics"] = "\uE790",
            ["Audio"] = "\uE767",
            ["Misc Data"] = "\uE71D",
            ["Recoverable Gaps"] = "\uE9D9",

            // The catch-all of the record types no category above takes (every Morrowind type it does not place).
            ["Other Records"] = "\uE8FD",

            // MapPin, no longer World Objects' globe: no two categories share a glyph.
            ["Placed References"] = "\uE707"
        };

    /// <summary>The glyph of a top-level category, or null (a category without one, or any other row).</summary>
    internal static string? ForCategory(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Categories.GetValueOrDefault(name);
    }
}
