using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The state behind every expandable row of the record panel (PropertyRowExpander): its glyph, content built
///     exactly once, and its accessible name taken from the row's visible text. The glyphs are the trees' own
///     chevrons since R2-4, Segoe Fluent ChevronRight U+E76C and ChevronDown U+E70D (near miss: the text arrows
///     U+25B6 and U+25BC the panel drew before, a third expand glyph on one screen).
/// </summary>
public sealed class PropertyRowExpansionTests
{
    private const string Collapsed = "\uE76C";
    private const string Expanded = "\uE70D";

    /// <summary>A row that starts collapsed builds its content on its first expansion only.</summary>
    [Fact]
    public void Collapsed_row_builds_content_once()
    {
        var row = new PropertyRowExpansion(false);
        Assert.Equal(Collapsed, row.Glyph);
        Assert.False(row.IsContentBuilt);

        Assert.True(row.TrySet(true, out var first));
        Assert.True(first);
        Assert.Equal(Expanded, row.Glyph);
        Assert.True(row.IsContentBuilt);

        Assert.True(row.TrySet(false, out var second));
        Assert.False(second);
        Assert.Equal(Collapsed, row.Glyph);

        Assert.True(row.TrySet(true, out var third));
        Assert.False(third);
        Assert.Equal(Expanded, row.Glyph);
    }

    /// <summary>The row glyphs are the trees' chevrons, never the text arrows U+25B6 and U+25BC (near miss).</summary>
    [Fact]
    public void Glyphs_are_the_trees_chevrons()
    {
        Assert.Equal("\uE76C", PropertyRowExpansion.CollapsedGlyph);
        Assert.Equal("\uE70D", PropertyRowExpansion.ExpandedGlyph);
        Assert.NotEqual("\u25B6", new PropertyRowExpansion(false).Glyph);
        Assert.NotEqual("\u25BC", new PropertyRowExpansion(true).Glyph);
    }

    /// <summary>A row that starts expanded was built with the panel and never builds again.</summary>
    [Fact]
    public void Expanded_row_never_builds_again()
    {
        var row = new PropertyRowExpansion(true);
        Assert.True(row.IsExpanded);
        Assert.True(row.IsContentBuilt);
        Assert.Equal(Expanded, row.Glyph);

        Assert.True(row.TrySet(false, out var collapse));
        Assert.False(collapse);
        Assert.True(row.TrySet(true, out var expand));
        Assert.False(expand);
    }

    /// <summary>
    ///     A request for the current state is no change: no build, no state event. Both directions: Collapse on a
    ///     collapsed row, and Expand on a row that starts expanded (a pattern Expand on Objectives).
    /// </summary>
    [Fact]
    public void Setting_the_same_state_is_no_change()
    {
        var row = new PropertyRowExpansion(false);
        Assert.False(row.TrySet(false, out var build));
        Assert.False(build);
        Assert.False(row.IsExpanded);
        Assert.False(row.IsContentBuilt);

        var open = new PropertyRowExpansion(true);
        Assert.False(open.TrySet(true, out var rebuild));
        Assert.False(rebuild);
        Assert.True(open.IsExpanded);
        Assert.True(open.IsContentBuilt);
    }

    /// <summary>The name is the row's name, then its value when the row shows one, joined by one space.</summary>
    [Theory]
    [InlineData("[10]", "", "[10]")]
    [InlineData("Used By (2)", "", "Used By (2)")]
    [InlineData("Compiled Data", "12 bytes", "Compiled Data 12 bytes")]
    [InlineData("Stages", "  ", "Stages")]
    public void Accessible_name_is_the_visible_text(string name, string value, string expected)
    {
        Assert.Equal(expected, PropertyRowExpansion.AccessibleName(name, value));
    }
}
