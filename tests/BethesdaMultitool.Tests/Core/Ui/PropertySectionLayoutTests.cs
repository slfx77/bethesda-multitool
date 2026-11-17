using System.Globalization;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The record panel's sections (PropertySectionLayout): a heading starts where the Category changes, and a list
///     row whose name repeats its section's heading becomes the heading's list, so no row repeats its heading.
/// </summary>
public sealed class PropertySectionLayoutTests
{
    private static readonly string[] AlternatingTitles = ["A", "B", "A"];
    private static readonly string[] IdentityRows = ["Editor ID", "Speed"];

    /// <summary>
    ///     A quest's lists, which ListSection labels with their section's title, become their headings' lists, ignoring
    ///     case and outer spaces ("Related NPCs" against "related NPCs "); the scalar section keeps its row.
    ///     Near miss: a case-sensitive or untrimmed comparison keeps the fourth section's row.
    /// </summary>
    [Fact]
    public void List_row_named_like_its_heading_becomes_the_heading_list()
    {
        var formId = Scalar("Identity", "Form ID");
        var objectives = List("Objectives", "Objectives", 4, true);
        var variables = List("Variables", "Variables", 12, false);
        var npcs = List("Related NPCs", "related NPCs ", 3, true);

        var sections = PropertySectionLayout.Build([formId, objectives, variables, npcs]);

        Assert.Equal(4, sections.Count);
        Assert.Equal("Identity", sections[0].Title);
        Assert.Null(sections[0].HeadingList);
        Assert.Same(formId, Assert.Single(sections[0].Rows));
        Assert.Same(objectives, sections[1].HeadingList);
        Assert.Empty(sections[1].Rows);
        Assert.Same(variables, sections[2].HeadingList);
        Assert.Empty(sections[2].Rows);
        Assert.Equal("Related NPCs", sections[3].Title);
        Assert.Same(npcs, sections[3].HeadingList);
        Assert.Empty(sections[3].Rows);
    }

    /// <summary>The section's other rows stay under the heading's list, in their order.</summary>
    [Fact]
    public void Other_rows_of_the_section_stay_after_the_list()
    {
        var conditions = List("Conditions", "Conditions", 3, true);
        var grouping = Scalar("Conditions", "Grouping");

        var section = Assert.Single(PropertySectionLayout.Build([conditions, grouping]));

        Assert.Same(conditions, section.HeadingList);
        Assert.Same(grouping, Assert.Single(section.Rows));
    }

    /// <summary>A list named other than its heading (Destruction's Stages) stays a row of its own.</summary>
    [Fact]
    public void A_list_with_another_name_stays_a_row()
    {
        var stages = List("Destruction", "Stages", 2, true);

        var section = Assert.Single(PropertySectionLayout.Build([stages]));

        Assert.Null(section.HeadingList);
        Assert.Same(stages, Assert.Single(section.Rows));
    }

    /// <summary>
    ///     Headings follow each change of Category as the panel drew them (A, A, B, A is three sections), and rows
    ///     without a Category before any heading form a first section without a title.
    /// </summary>
    [Fact]
    public void Headings_follow_category_changes_as_before()
    {
        var loose = Scalar(null, "Loose");
        var sections = PropertySectionLayout.Build(
        [
            loose,
            Scalar("A", "One"),
            Scalar("A", "Two"),
            Scalar("B", "Three"),
            Scalar("A", "Four")
        ]);

        Assert.Equal(4, sections.Count);
        Assert.Null(sections[0].Title);
        Assert.Same(loose, Assert.Single(sections[0].Rows));
        Assert.Equal(AlternatingTitles, sections.Skip(1).Select(section => section.Title));
        Assert.Equal(2, sections[1].Rows.Count);
        Assert.Equal("Four", Assert.Single(sections[3].Rows).Name);
    }

    /// <summary>A list without items is not folded into its heading: the panel draws it as a simple row.</summary>
    [Fact]
    public void An_empty_list_is_not_folded_into_the_heading()
    {
        var empty = List("Objectives", "Objectives", 0, true);

        var section = Assert.Single(PropertySectionLayout.Build([empty]));

        Assert.Null(section.HeadingList);
        Assert.Same(empty, Assert.Single(section.Rows));
    }

    /// <summary>
    ///     A heading's accessible name counts its items in the catalog's words: no heading list for 0 items, "Related
    ///     NPCs, 1 item" for 1 and "Objectives, 2 items" for 2. Near miss: one key for every count ("1 items"); a
    ///     missing catalog key (the catalog returns the key itself).
    /// </summary>
    [Fact]
    public void Heading_name_says_item_for_one_and_items_otherwise()
    {
        var catalog = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

        Assert.Null(Assert.Single(PropertySectionLayout.Build([List("Objectives", "Objectives", 0, true)]))
            .HeadingList);
        Assert.Equal("Related NPCs, 1 item",
            catalog.Format(PropertySectionLayout.HeadingNameKey(1), "Related NPCs", "1"));
        Assert.Equal("Objectives, 2 items",
            catalog.Format(PropertySectionLayout.HeadingNameKey(2), "Objectives", "2"));
    }

    /// <summary>
    ///     Rows marked IsAdvanced leave their sections, in their order, for one last section marked IsAdvanced and
    ///     without a title; a section they leave empty (Metadata) is not drawn, and the rows around a removed one join
    ///     one section. Near miss: an empty "Metadata" heading kept; the Advanced rows in another order; the Advanced
    ///     section anywhere but last.
    /// </summary>
    [Fact]
    public void Advanced_rows_leave_their_sections_for_one_last_section()
    {
        var formId = Advanced(Scalar("Identity", "Form ID"));
        var editorId = Scalar("Identity", "Editor ID");
        var code = Advanced(Scalar("General", "Projectile Type"));
        var speed = Scalar("Identity", "Speed");
        var offset = Advanced(Scalar("Metadata", "Offset"));
        var endian = Advanced(Scalar("Metadata", "Is Big Endian"));

        var sections = PropertySectionLayout.Build([formId, editorId, code, speed, offset, endian]);

        Assert.Equal(2, sections.Count);
        Assert.Equal("Identity", sections[0].Title);
        Assert.False(sections[0].IsAdvanced);
        Assert.Equal(IdentityRows, sections[0].Rows.Select(row => row.Name));
        Assert.True(sections[1].IsAdvanced);
        Assert.Null(sections[1].Title);
        Assert.Null(sections[1].HeadingList);
        Assert.Equal(new[] { formId, code, offset, endian }, sections[1].Rows);
        Assert.DoesNotContain(sections, section => section.Title == "Metadata");
    }

    /// <summary>A record without developer facts has no Advanced section.</summary>
    [Fact]
    public void No_advanced_row_means_no_advanced_section()
    {
        Assert.DoesNotContain(PropertySectionLayout.Build([Scalar("A", "One"), Scalar("B", "Two")]),
            section => section.IsAdvanced);
    }

    /// <summary>
    ///     A list's count is its stated total when the record states one (Morrowind's 266 responses of which 200 are
    ///     listed), else its items; a row that is no list counts 0. Near miss: the heading counting the 200 listed.
    /// </summary>
    [Fact]
    public void A_list_counts_its_stated_total_before_its_items()
    {
        var listed = List("Responses", "Responses", 200, false);
        var stated = new EsmPropertyEntry(listed) { TotalCount = 266 };

        Assert.Equal(200, PropertySectionLayout.ListCount(listed));
        Assert.Equal(266, PropertySectionLayout.ListCount(stated));
        Assert.Equal(0, PropertySectionLayout.ListCount(Scalar("Identity", "Responses")));
    }

    private static EsmPropertyEntry Advanced(EsmPropertyEntry row) => new(row) { IsAdvanced = true };

    private static EsmPropertyEntry Scalar(string? category, string name) => new()
    {
        Name = name,
        Value = "1",
        Category = category
    };

    private static EsmPropertyEntry List(string category, string name, int count, bool expanded) => new()
    {
        Name = name,
        Category = category,
        IsExpandable = true,
        IsExpandedByDefault = expanded,
        SubItems = Enumerable.Range(0, count)
            .Select(_ => new EsmPropertyEntry { Name = "Item", Value = "0" })
            .ToList()
    };
}
