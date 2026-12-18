using System.Globalization;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     The record panel's rules for a record's rows (PanelRowRules, design P3 4.3): developer facts marked for the
///     Advanced area, a "names (0x0066)" Flags value split, a coded value shown by its meaning, links labeled by their
///     target's name, one count per list (Morrowind's folded "Responses" row and its "Not listed" link, "Used By (2)"),
///     the reflection path's "Use" row, a second pass that changes nothing, and the kind line under the title. The
///     rows are Fallout 3's Frag Mine and Morrowind's "latest rumors" as the adapters build them (design 1.2, 4.2).
/// </summary>
public sealed class PanelRowRulesTests
{
    private const uint ExplosionFormId = 0x0001ABCD;
    private const uint TopicFormId = 0x00000100;

    // U+00B7 between spaces, built from its code so no literal non-ASCII character is written.
    private static readonly string Dot = " " + (char)0x00B7 + " ";

    private static readonly string[] AdvancedNames =
    [
        "Form ID",
        "Record Type",
        "Offset",
        "Is Big Endian"
    ];

    /// <summary>
    ///     Form ID, Record Type, Offset and the reflection path's Is Big Endian are developer facts; Editor ID and a
    ///     Speed row are not. The row stays where it was, only marked. Near miss: a case-sensitive compare misses
    ///     "Is big endian" (written in another case here on purpose); a rule that drops the rows loses them.
    /// </summary>
    [Fact]
    public void Developer_facts_are_marked_for_the_advanced_area()
    {
        var rows = PanelRowRules.Apply(
        [
            Row("Identity", "Form ID", "0x0001F00D"),
            Row("Identity", "Editor ID", "MineFragProjectile"),
            Row("Identity", "Record Type", "PROJ"),
            Row("Attributes", "Speed", "400.00"),
            Row("Metadata", "Offset", "0x00ABCDEF"),
            Row("Metadata", "Is big endian", "False")
        ]);

        Assert.Equal(6, rows.Count);
        Assert.Equal(AdvancedNames, rows.Where(row => row.IsAdvanced).Select(row => row.Name),
            StringComparer.OrdinalIgnoreCase);
        Assert.False(Named(rows, "Editor ID").IsAdvanced);
        Assert.False(Named(rows, "Speed").IsAdvanced);
    }

    /// <summary>
    ///     Frag Mine's Flags "Explosion, Alt Trigger, Can Be Disabled, Can Be Picked Up (0x0066)" keeps its names in
    ///     place and gives Advanced a "Flags" row of "0x0066"; a hex-only Flags value moves whole; "None" stays. Near
    ///     miss: a split that keeps " (0x0066)" on the names; a rule that also moves "None".
    /// </summary>
    [Fact]
    public void A_flags_value_keeps_its_names_and_gives_its_code_to_advanced()
    {
        var rows = PanelRowRules.Apply(
        [
            Row("General", "Flags", "Explosion, Alt Trigger, Can Be Disabled, Can Be Picked Up (0x0066)"),
            Row("Bounds & Stats", "Parent Use Flags", "0x0004"),
            Row("Lock", "Lock Flags", "None")
        ]);

        Assert.Equal(4, rows.Count);
        Assert.Equal("Explosion, Alt Trigger, Can Be Disabled, Can Be Picked Up", rows[0].Value);
        Assert.False(rows[0].IsAdvanced);
        Assert.Equal("Flags", rows[1].Name);
        Assert.Equal("0x0066", rows[1].Value);
        Assert.True(rows[1].IsAdvanced);
        Assert.True(rows[2].IsAdvanced);
        Assert.Equal("0x0004", rows[2].Value);
        Assert.False(rows[3].IsAdvanced);
        Assert.Equal("None", rows[3].Value);
    }

    /// <summary>
    ///     Frag Mine's "Projectile Type 2" and "Type Name Lobber" (both under General) become one row "Projectile Type
    ///     Lobber"; Advanced keeps "Projectile Type 2". Near miss: the name row kept (the owner's "number with its name
    ///     further down"); the code lost from Advanced.
    /// </summary>
    [Fact]
    public void A_coded_value_shows_its_meaning_and_advanced_keeps_its_code()
    {
        var rows = PanelRowRules.Apply(
        [
            Row("General", "Model Path", @"Weapons\1handMineDrop\MineFrag.NIF"),
            Row("General", "Projectile Type", "2"),
            Row("General", "Gravity", "1.00"),
            Row("General", "Type Name", "Lobber")
        ]);

        Assert.DoesNotContain(rows, row => row.Name == "Type Name");
        var shown = Assert.Single(rows, row => row.Name == "Projectile Type" && !row.IsAdvanced);
        Assert.Equal("Lobber", shown.Value);
        var code = Assert.Single(rows, row => row.Name == "Projectile Type" && row.IsAdvanced);
        Assert.Equal("2", code.Value);
        Assert.Equal("1.00", Named(rows, "Gravity").Value);
    }

    /// <summary>
    ///     A name the model does not know ("Unknown(5)", ProjectileRecord.TypeName's default) is no meaning: the code
    ///     stays a number where it was and the name row goes. "X" beside "X Name" pairs the same way (a note's type),
    ///     but not across sections, and not when X holds no whole number. Near miss: "Unknown(5)" shown as a meaning;
    ///     a pair matched across sections.
    /// </summary>
    [Fact]
    public void An_unknown_code_stays_a_number_and_pairs_stay_inside_their_section()
    {
        var unknown = PanelRowRules.Apply(
        [
            Row("General", "Projectile Type", "5"),
            Row("General", "Type Name", "Unknown(5)")
        ]);
        var shown = Assert.Single(unknown);
        Assert.Equal("5", shown.Value);
        Assert.False(shown.IsAdvanced);

        var note = PanelRowRules.Apply(
        [
            Row("General", "Note Type", "1"),
            Row("General", "Note Type Name", "Text")
        ]);
        Assert.Equal("Text", Assert.Single(note, row => !row.IsAdvanced).Value);

        var apart = PanelRowRules.Apply(
        [
            Row("Attributes", "Note Type", "1"),
            Row("General", "Note Type Name", "Text"),
            Row("General", "Equipment", "Big Guns"),
            Row("General", "Equipment Name", "Big Guns")
        ]);
        Assert.Equal(4, apart.Count);
        Assert.Equal("1", apart[0].Value);
        Assert.DoesNotContain(apart, row => row.IsAdvanced);
    }

    /// <summary>
    ///     A link is labeled by its target's name and keeps its stored text as the tooltip: the reflection path's
    ///     "Name (Editor ID: X) [0x...]" and "X [0x...]", the typed path's "X (0x...)". A form ID that is not the row's
    ///     own target, and a value that is only the form ID, stay as stored. Near miss: stripping any bracketed hex
    ///     (a name that ends in another record's id would lose it).
    /// </summary>
    [Fact]
    public void A_link_is_labeled_by_its_target_name()
    {
        var rows = PanelRowRules.Apply(
        [
            Link("Explosion", "Frag Explosion (Editor ID: FragMineExplosion) [0x0001ABCD]", ExplosionFormId),
            Link("Countdown Sound", "WPNMineTick [0x0001ABCD]", ExplosionFormId),
            Link("Script", "LegionUniform (0x0001ABCD)", ExplosionFormId),
            Link("Light", "Glow [0x00000042]", ExplosionFormId),
            Link("Muzzle Flash Light", "0x0001ABCD", ExplosionFormId)
        ]);

        Assert.Equal("Frag Explosion", rows[0].Value);
        Assert.Equal("Frag Explosion (Editor ID: FragMineExplosion) [0x0001ABCD]", rows[0].LinkTooltip);
        Assert.Equal("WPNMineTick", rows[1].Value);
        Assert.Equal("LegionUniform", rows[2].Value);
        Assert.Equal("Glow [0x00000042]", rows[3].Value);
        Assert.Null(rows[3].LinkTooltip);
        Assert.Equal("0x0001ABCD", rows[4].Value);
        Assert.Null(rows[4].LinkTooltip);
        Assert.All(rows, row => Assert.Equal(ExplosionFormId, row.LinkedFormId));
    }

    /// <summary>
    ///     Morrowind's "latest rumors": the Identity row "Responses 266" folds into the Responses list (200 listed),
    ///     and
    ///     the "Not listed" row becomes the link that opens the topic (its form ID from the Identity row) with all 266.
    ///     The heading then counts 266 (PropertySectionLayout.ListCount). Near miss: the heading counting the 200
    ///     listed, or the scalar kept beside it ("Responses 266" and "Responses 200", the owner's observation 4).
    /// </summary>
    [Fact]
    public void Morrowind_response_count_folds_into_its_list_and_the_rest_opens_in_dialogue()
    {
        var rows = PanelRowRules.Apply(LatestRumors(stated: true));

        Assert.DoesNotContain(rows, row => row.Name == "Responses" && !row.IsExpandable);
        var list = Assert.Single(rows, row => row.IsExpandable);
        Assert.Equal(266, list.TotalCount);
        Assert.Equal(Tes3DialogueRecordViews.MaxListedResponses, list.SubItems!.Count);
        var open = Assert.Single(rows, row => row.OpensInDialogue);
        Assert.Equal(TopicFormId, open.LinkedFormId);
        Assert.Equal(266, open.TotalCount);

        var section = Assert.Single(PropertySectionLayout.Build(rows), candidate => candidate.Title == "Responses");
        Assert.Equal(266, PropertySectionLayout.ListCount(section.HeadingList!));
        Assert.True(Assert.Single(section.Rows).OpensInDialogue);
    }

    /// <summary>
    ///     A developer fact stated twice with the same value (a Morrowind response's ids: the response view's Identity
    ///     rows and the record's field list both hold INAM, PNAM and NNAM) is shown once in Advanced; the same label
    ///     with another value stays, and a second pass changes nothing. Near miss: each id listed twice, as `esm
    ///     records` printed them for Greeting 0's first guard response (Morrowind.esm 0x00008B82).
    /// </summary>
    [Fact]
    public void A_developer_fact_stated_twice_is_shown_once()
    {
        var rows = PanelRowRules.Apply(
        [
            Row("Identity", "Response ID", "227322281661726892"),
            Row("Identity", "Previous Response ID", "5532282632337618941"),
            Row("Identity", "Next Response ID", "62342927712254319"),
            Row("Fields", "Response ID", "227322281661726892"),
            Row("Fields", "previous response id ", "5532282632337618941"),
            Row("Fields", "Next Response ID", "62342927712254319"),
            Row("Identity", "Form ID", "0x00008B82"),
            Row("Metadata", "Form ID", "0x00008B83")
        ]);

        Assert.Equal(["Response ID", "Previous Response ID", "Next Response ID", "Form ID", "Form ID"],
            rows.Select(row => row.Name));
        Assert.All(rows, row => Assert.True(row.IsAdvanced));
        Assert.Equal(["0x00008B82", "0x00008B83"], rows.Where(row => row.Name == "Form ID").Select(row => row.Value));
        Assert.Equal(Shape(rows), Shape(PanelRowRules.Apply(rows)));
    }

    /// <summary>
    ///     Without the Identity count the link's total is the listed responses plus the number the row states (200 +
    ///     66); without the record's Form ID row the "Not listed" row stays as stored (nothing to open). Near miss: a
    ///     total of 66 (the row's number alone).
    /// </summary>
    [Fact]
    public void The_dialogue_link_counts_listed_and_unlisted_responses_and_needs_the_topic_id()
    {
        var rows = PanelRowRules.Apply(LatestRumors(stated: false));
        Assert.Equal(266, Assert.Single(rows, row => row.OpensInDialogue).TotalCount);

        var withoutId = PanelRowRules.Apply(LatestRumors(stated: true).Where(row => row.Name != "Form ID").ToList());
        Assert.DoesNotContain(withoutId, row => row.OpensInDialogue);
        Assert.Contains(withoutId, row => row.Name == Tes3DialogueRecordViews.NotListedLabel);
    }

    /// <summary>
    ///     The reflection path's "Used By (2)" becomes "Used by" with a total of 2, and its Statistics "Use 2" goes
    ///     (the
    ///     same fact); "Count" stays. Without a Used By list the Use row stays. A list whose name carries "(3 items)"
    ///     loses it too. Near miss: the count left in the name (two counts per list) or the Use row kept.
    /// </summary>
    [Fact]
    public void A_list_name_loses_its_count_and_the_use_row_goes_where_used_by_says_it()
    {
        var rows = PanelRowRules.Apply(
        [
            Row("Statistics", "Count", "1"),
            Row("Statistics", "Use", "2"),
            List("References", "Used By (2)", 2),
            List("Associations", "Factions (3 items)", 3)
        ]);

        Assert.DoesNotContain(rows, row => row.Name == "Use");
        Assert.Contains(rows, row => row.Name == "Count");
        var usedBy = Assert.Single(rows, row => row.Name == "Used by");
        Assert.Equal(2, usedBy.TotalCount);
        Assert.Equal(3, Assert.Single(rows, row => row.Name == "Factions").TotalCount);

        Assert.Contains(PanelRowRules.Apply([Row("Statistics", "Use", "2")]), row => row.Name == "Use");
    }

    /// <summary>
    ///     A second pass changes nothing (the Records tab passes Morrowind's rows through the rules twice: once in
    ///     RecordDetailPropertyAdapter.Convert, once in BuildProperties), and the input rows are not changed. Near
    ///     miss:
    ///     a second split of the advanced "Flags 0x0066", or a coded row paired again with its own advanced copy.
    /// </summary>
    [Fact]
    public void A_second_pass_changes_nothing_and_the_input_stays()
    {
        var input = new List<EsmPropertyEntry>(LatestRumors(stated: true))
        {
            Row("General", "Flags", "Explosion, Alt Trigger (0x0006)"),
            Row("General", "Projectile Type", "2"),
            Row("General", "Type Name", "Lobber"),
            Link("Explosion", "Frag Explosion (Editor ID: FragMineExplosion) [0x0001ABCD]", ExplosionFormId),
            Row("Statistics", "Use", "2"),
            List("References", "Used By (2)", 2),
            Marked("Fields", "DNAM", "Lobber (2)", "Lobber", "2"),
            Row("Statistics", "Count", "3"),
            List("General", "World Placements (3 instances)", 3)
        };
        var before = Shape(input);

        var once = PanelRowRules.Apply(input);
        var twice = PanelRowRules.Apply(once);

        Assert.Equal(Shape(once), Shape(twice));
        Assert.Equal(before, Shape(input));
    }

    /// <summary>
    ///     The kind line: "Projectile &#183; MineFragProjectile" from the catalog's Records_KindLine; the editor ID
    ///     left
    ///     out when it is the title (case and outer spaces ignored); the kind alone, the editor ID alone, or nothing.
    ///     Near miss: "Quest &#183; VES34Vault" under the title "VES34Vault" (the name twice in the header).
    /// </summary>
    [Fact]
    public void The_kind_line_names_the_kind_and_an_editor_id_that_is_not_the_title()
    {
        var catalog = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

        Assert.Equal("Projectile" + Dot + "MineFragProjectile",
            PanelRowRules.KindLine("Projectile", "MineFragProjectile", "Frag Mine", catalog));
        Assert.Equal("Quest", PanelRowRules.KindLine("Quest", "VES34Vault", " ves34vault", catalog));
        Assert.Equal("chargen class", PanelRowRules.KindLine(null, "chargen class", "Socucius Ergalla", catalog));
        Assert.Null(PanelRowRules.KindLine(" ", null, "0x00012345", catalog));
    }

    /// <summary>
    ///     M1: a link row the panel cannot draw as a link keeps its stored text: UnlinkedText gives the text Apply
    ///     moved to the tooltip ("Frag Explosion (Editor ID: FragMineExplosion) [0x0001ABCD]"), and a row without a
    ///     tooltip its value. Near miss: the bare name "Frag Explosion" with no editor ID or form ID anywhere.
    /// </summary>
    [Fact]
    public void A_link_that_is_not_drawn_keeps_its_stored_text()
    {
        const string stored = "Frag Explosion (Editor ID: FragMineExplosion) [0x0001ABCD]";
        var link = Assert.Single(PanelRowRules.Apply([Link("Explosion", stored, ExplosionFormId)]));

        Assert.Equal("Frag Explosion", link.Value);
        Assert.Equal(stored, PanelRowRules.UnlinkedText(link));
        Assert.Equal("400.00", PanelRowRules.UnlinkedText(Row("Attributes", "Speed", "400.00")));
    }

    /// <summary>
    ///     S5: a value its producer marked (CodeMeaning, CodeText) shows the meaning; Advanced keeps the code; the
    ///     same text without a mark stays as stored (nothing is parsed). Near miss: splitting "Beam (4)" by its text,
    ///     which would also split a name that ends in parentheses.
    /// </summary>
    [Fact]
    public void A_marked_value_shows_its_meaning_and_an_unmarked_one_stays()
    {
        var rows = PanelRowRules.Apply(
        [
            Marked("Fields", "DNAM", "Lobber (2)", "Lobber", "2"),
            Marked("Identity", "Flags", "0x0000000A (Essential, Can Hold Items)", "Essential, Can Hold Items",
                "0x0000000A"),
            Row("Fields", "TNAM", "Beam (4)")
        ]);

        Assert.Equal(5, rows.Count);
        Assert.Equal("Lobber", rows[0].Value);
        Assert.False(rows[0].IsAdvanced);
        Assert.Null(rows[0].CodeMeaning);
        Assert.Equal("2", rows[1].Value);
        Assert.True(rows[1].IsAdvanced);
        Assert.Equal("Essential, Can Hold Items", rows[2].Value);
        Assert.Equal("0x0000000A", rows[3].Value);
        Assert.True(rows[3].IsAdvanced);
        Assert.Equal("Beam (4)", rows[4].Value);
        Assert.False(rows[4].IsAdvanced);
    }

    /// <summary>
    ///     Note ruling: Statistics "Count 3" beside "World Placements (3 instances)" is the same fact twice and goes;
    ///     a Count that differs from the list stays. Near miss: the Count kept (two counts of one fact), or dropped
    ///     whatever its number.
    /// </summary>
    [Fact]
    public void A_count_row_goes_where_the_placements_list_states_it()
    {
        var same = PanelRowRules.Apply(
        [
            Row("Statistics", "Count", "3"),
            List("General", "World Placements (3 instances)", 3)
        ]);
        Assert.DoesNotContain(same, row => row.Name == "Count");
        Assert.Equal(3, Assert.Single(same, row => row.Name == "World Placements").TotalCount);

        var differs = PanelRowRules.Apply(
        [
            Row("Statistics", "Count", "4"),
            List("General", "World Placements (3 instances)", 3)
        ]);
        Assert.Contains(differs, row => row.Name == "Count");
    }

    /// <summary>
    ///     S4: Frag Mine's Identity rows the header shows (Editor ID MineFragProjectile under the kind line, Full Name
    ///     Frag Mine as the title) go to Advanced, so with Form ID and Record Type there no Identity section is drawn.
    ///     Near miss: the name three times in the header area.
    /// </summary>
    [Fact]
    public void Identity_rows_the_header_shows_go_to_advanced()
    {
        var rows = PanelRowRules.MoveHeaderFacts(PanelRowRules.Apply(
        [
            Row("Identity", "Form ID", "0x0001F00D"),
            Row("Identity", "Editor ID", "MineFragProjectile"),
            Row("Identity", "Full Name", "Frag Mine"),
            Row("Identity", "Record Type", "PROJ"),
            Row("Attributes", "Speed", "400.00")
        ]), "Frag Mine", "MineFragProjectile");

        Assert.All(rows.Where(row => row.Category == "Identity"), row => Assert.True(row.IsAdvanced));
        var sections = PropertySectionLayout.Build(rows);
        Assert.DoesNotContain(sections, section => section.Title == "Identity");
        Assert.Equal("Attributes", sections[0].Title);
        Assert.True(sections[^1].IsAdvanced);
    }

    /// <summary>
    ///     S4: an unnamed record titled by its editor ID keeps the rows the header does not show (its "Full Name"
    ///     placeholder), and a record whose name differs from its title keeps its name row (a response titled by its
    ///     line). Near miss: every Identity row moved whatever it holds.
    /// </summary>
    [Fact]
    public void Identity_rows_the_header_does_not_show_stay()
    {
        var unnamed = PanelRowRules.MoveHeaderFacts(
        [
            Row("Identity", "Editor ID", "WPNMineTick"),
            Row("Identity", "Full Name", "-")
        ], "WPNMineTick", "WPNMineTick");
        Assert.True(Named(unnamed, "Editor ID").IsAdvanced);
        Assert.False(Named(unnamed, "Full Name").IsAdvanced);

        var differs = PanelRowRules.MoveHeaderFacts(
        [
            Row("Identity", "Name", "Newheim the Portly"),
            Row("General", "Level", "10")
        ], "I can't thank you enough for returning it, friend.", null);
        Assert.False(Named(differs, "Name").IsAdvanced);
        Assert.False(Named(differs, "Level").IsAdvanced);
    }

    /// <summary>
    ///     S1: an expandable row shows a count only where the record stated one ("Used By (2)", a folded count row),
    ///     not a quest stage "[10]" with three entries or a list without a stated count. Near miss: "[10], 3 items".
    /// </summary>
    [Fact]
    public void Only_a_stated_count_is_shown_on_an_expandable_row()
    {
        var rows = PanelRowRules.Apply(
        [
            List("Stages", "[10]", 3),
            List("References", "Used By (2)", 2),
            List("Responses", "Responses", 5)
        ]);

        Assert.False(PropertySectionLayout.ShowsCount(Named(rows, "[10]")));
        Assert.True(PropertySectionLayout.ShowsCount(Named(rows, "Used by")));
        Assert.False(PropertySectionLayout.ShowsCount(Named(rows, "Responses")));
        Assert.False(PropertySectionLayout.ShowsCount(Row("Identity", "Level", "10")));
    }

    private static EsmPropertyEntry Marked(string category, string name, string value, string meaning, string code) =>
        new()
        {
            Name = name,
            Value = value,
            Category = category,
            CodeMeaning = meaning,
            CodeText = code
        };

    private static List<EsmPropertyEntry> LatestRumors(bool stated)
    {
        var rows = new List<EsmPropertyEntry>
        {
            Row("Identity", "Form ID", "0x00000100"),
            Row("Identity", "Topic", "latest rumors"),
            Row("Identity", "Dialog Type", "Topic")
        };
        if (stated)
        {
            rows.Add(Row("Identity", "Responses", "266"));
        }

        rows.Add(List("Responses", "Responses", Tes3DialogueRecordViews.MaxListedResponses));
        rows.Add(Row("Responses", Tes3DialogueRecordViews.NotListedLabel,
            "66 more; open the topic in the Dialogue tab"));
        return rows;
    }

    private static List<string> Shape(IEnumerable<EsmPropertyEntry> rows) =>
        rows.Select(row => string.Join("|", row.Name, row.Value, row.Category, row.IsAdvanced, row.TotalCount,
            row.LinkTooltip, row.OpensInDialogue, row.LinkedFormId, row.CodeMeaning, row.CodeText, row.IsCode))
            .ToList();

    private static EsmPropertyEntry Named(IEnumerable<EsmPropertyEntry> rows, string name) =>
        Assert.Single(rows, row => row.Name == name);

    private static EsmPropertyEntry Row(string category, string name, string value) => new()
    {
        Name = name,
        Value = value,
        Category = category
    };

    private static EsmPropertyEntry Link(string name, string value, uint formId) => new()
    {
        Name = name,
        Value = value,
        Category = "References",
        LinkedFormId = formId
    };

    private static EsmPropertyEntry List(string category, string name, int count) => new()
    {
        Name = name,
        Category = category,
        IsExpandable = true,
        SubItems = Enumerable.Range(0, count)
            .Select(index => new EsmPropertyEntry
            {
                Name = index.ToString(CultureInfo.InvariantCulture),
                Value = "Line."
            })
            .ToList()
    };
}
