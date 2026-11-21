using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The Records tree's icons (QUEST-DIALOGUE-UI R2-4): one glyph per top-level category, each distinct, and none on
///     a record type or a record. The builder (EsmBrowserTreeBuilder, App) takes every category glyph from this table
///     and gives the rows below none: IconUseSourceContractTests pins that side.
/// </summary>
public sealed class RecordTreeGlyphsTests
{
    private static readonly string[] TypeNames =
        ["Creatures", "Weapons", "Cells", "Map Markers", "AI Packages", "Responses", "NPCs", "Topics"];

    /// <summary>
    ///     Thirteen categories, thirteen distinct glyphs, each one Segoe Fluent private-use character. Near miss:
    ///     HEAD's "Placed References" glyph, World Objects' globe U+E774, which made two categories share one (twelve
    ///     distinct): the test computes that table too and shows it fails.
    /// </summary>
    [Fact]
    public void Every_category_has_its_own_glyph()
    {
        Assert.Equal(13, RecordTreeGlyphs.Categories.Count);
        Assert.Equal(13, RecordTreeGlyphs.Categories.Values.Distinct(StringComparer.Ordinal).Count());
        Assert.All(RecordTreeGlyphs.Categories.Values,
            glyph => Assert.InRange(Assert.Single(glyph), '\uE000', '\uF8FF'));
        Assert.Equal("\uE707", RecordTreeGlyphs.ForCategory("Placed References"));
        Assert.Equal("\uE774", RecordTreeGlyphs.ForCategory("World Objects"));

        var head = RecordTreeGlyphs.Categories.ToDictionary(pair => pair.Key, pair => pair.Value,
            StringComparer.Ordinal);
        head["Placed References"] = "\uE774";
        Assert.Equal(12, head.Values.Distinct(StringComparer.Ordinal).Count());
    }

    /// <summary>
    ///     A record type's name gets no glyph, including the names HEAD's sub-category table gave one (Creatures,
    ///     Weapons, Cells, Map Markers, AI Packages, Responses): the row's name says it. Near miss: a lookup that fell
    ///     back to the category's glyph for its types (HEAD's GetValueOrDefault(name, category glyph)).
    /// </summary>
    [Fact]
    public void A_record_type_gets_no_glyph()
    {
        Assert.All(TypeNames, name => Assert.Null(RecordTreeGlyphs.ForCategory(name)));
        Assert.Null(RecordTreeGlyphs.ForCategory("characters"));
        Assert.Equal("\uE77B", RecordTreeGlyphs.ForCategory("Characters"));
    }
}
