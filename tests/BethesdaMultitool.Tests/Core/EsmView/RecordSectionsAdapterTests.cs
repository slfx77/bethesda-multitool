using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Ui;
using Slfx77.Multitool.Core.Records;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     A record's panel rows as Shared's record view draws them: each case is a row as a record-panel producer makes it,
///     and the expected field is what PropertyPanelBuilder drew for it (its texts, links, lists, code and colors).
/// </summary>
public sealed class RecordSectionsAdapterTests
{
    private const uint Known = 0x0001_2345;
    private const uint Unknown = 0x0009_9999;

    private static RecordPanelContext Context(bool showsOffset = false) => new()
    {
        Words = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US")),
        IsNavigable = id => id == Known,
        AssetKind = (_, value) => Path.GetExtension(value).ToUpperInvariant() switch
        {
            ".DDS" => AssetNodeKind.Texture,
            ".NIF" => AssetNodeKind.Model,
            _ => null
        },
        ShowsOffset = showsOffset
    };

    private static IReadOnlyList<RecordSection> Convert(IReadOnlyList<EsmPropertyEntry> rows, bool showsOffset = false) =>
        RecordSectionsAdapter.Convert(PropertySectionLayout.Build(rows), Context(showsOffset));

    /// <summary>
    ///     Rows before the first heading form an untitled section; the advanced rows leave for the Source section, last,
    ///     with the offset link after them. Fails an adapter that drops the untitled rows or titles the Source section
    ///     by its catalog key.
    /// </summary>
    [Fact]
    public void Sections_keep_their_order_and_the_source_section_comes_last()
    {
        var sections = Convert(
        [
            new EsmPropertyEntry { Name = "Editor ID", Value = "VMS01" },
            new EsmPropertyEntry { Name = "Form Type", Value = "QUST", IsAdvanced = true },
            new EsmPropertyEntry { Name = "Health", Value = "100", Category = "Stats" }
        ], showsOffset: true);

        Assert.Collection(sections,
            untitled => Assert.Equal(("", "Editor ID"), (untitled.Title, untitled.Fields.Single().Name)),
            stats => Assert.Equal(("Stats", "100"), (stats.Title, stats.Fields.Single().Value)),
            source =>
            {
                Assert.Equal("Source", source.Title);
                Assert.Equal(("Form Type", "QUST"), (source.Fields[0].Name, source.Fields[0].Value));
                Assert.Equal(("", "View Offset in File"), (source.Fields[1].Name, source.Fields[1].Value));
                Assert.Same(RecordOffsetLink.Instance, source.Fields[1].LinkTarget);
            });
    }

    /// <summary>A list whose name repeats its heading is the section: its items, its stated count, folded as it was.</summary>
    [Fact]
    public void A_heading_list_is_its_section_with_its_count()
    {
        var sections = Convert(
        [
            new EsmPropertyEntry
            {
                Name = "Placements", Category = "Placements", IsExpandable = true, TotalCount = 1234,
                SubItems = [new EsmPropertyEntry { Name = "First", Value = "1" }, new EsmPropertyEntry { Name = "Second", Value = "2" }]
            }
        ]);

        var section = Assert.Single(sections);
        Assert.Equal(("Placements", 1234, true), (section.Title, section.Count, section.IsFoldedByDefault));
        Assert.Equal(["First", "Second"], section.Fields.Select(field => field.Name));
    }

    /// <summary>
    ///     A top-level FormID row links its value when it can be opened, else shows the text it stored; a Dialogue row
    ///     states its lines; code is code. Fails an adapter that links an unknown FormID or links the name.
    /// </summary>
    [Fact]
    public void Top_rows_link_their_values()
    {
        var fields = Convert(
        [
            new EsmPropertyEntry { Name = "Race", Value = "Caucasian", LinkedFormId = Known, LinkTooltip = "Caucasian (CaucasianOld) [0x00012345]", Category = "General" },
            new EsmPropertyEntry { Name = "Class", Value = "Guard", LinkedFormId = Unknown, LinkTooltip = "Guard (Editor ID: GuardClass) [0x00099999]", Category = "General" },
            new EsmPropertyEntry { Name = "", OpensInDialogue = true, LinkedFormId = Unknown, TotalCount = 1234, Category = "General" },
            new EsmPropertyEntry { Name = "Script", Value = "begin GameMode\nend", IsCode = true, Category = "General" }
        ]).Single().Fields;

        Assert.Equal(new RecordFormLink(Known), fields[0].LinkTarget);
        Assert.False(fields[0].IsNameLink);
        Assert.Equal("Caucasian (CaucasianOld) [0x00012345]", fields[0].LinkToolTip);
        Assert.Equal("Guard (Editor ID: GuardClass) [0x00099999]", fields[1].Value);
        Assert.Null(fields[1].LinkTarget);
        Assert.Equal(("Open all 1,234 in the Dialogue tab", (object)new RecordDialogueLink(Unknown)), (fields[2].Value, fields[2].LinkTarget!));
        Assert.True(fields[3].IsCode);
    }

    /// <summary>
    ///     A list row states its count at the right when it has no value of its own, else its summary; a row whose one item
    ///     is code is that code named by the row. Fails an adapter that shows both or neither.
    /// </summary>
    [Fact]
    public void Expandable_rows_state_their_count_or_their_summary()
    {
        var fields = Convert(
        [
            new EsmPropertyEntry { Name = "Spells", IsExpandable = true, TotalCount = 3, Category = "Magic", SubItems = [new EsmPropertyEntry { Name = "a", Value = "b" }] },
            new EsmPropertyEntry { Name = "Stage 10", Value = "Find the courier", IsExpandable = true, Category = "Magic", SubItems = [new EsmPropertyEntry { Name = "a", Value = "b" }] },
            new EsmPropertyEntry { Name = "Result", Value = "1 line", IsExpandable = true, Category = "Magic", SubItems = [new EsmPropertyEntry { Value = "set x to 1", IsCode = true }] }
        ]).Single().Fields;

        Assert.Equal(("", 3), (fields[0].Value, fields[0].Count));
        Assert.Equal(("Find the courier", (int?)null), (fields[1].Value, fields[1].Count));
        Assert.Equal(("Result", "set x to 1", true), (fields[2].Name, fields[2].Value, fields[2].IsCode));
        Assert.Empty(fields[2].Children);
    }

    /// <summary>
    ///     List items: the name is the link (the value beside it only when it says more), columns link their own cells,
    ///     a line group's lines join the list under its name, a color keeps its stored bytes, a code label and its code
    ///     are one row. Fails an adapter that applies the top-level rules to items.
    /// </summary>
    [Fact]
    public void List_items_follow_the_list_rules()
    {
        var items = Convert(
        [
            new EsmPropertyEntry
            {
                Name = "Items", IsExpandable = true, Category = "Inventory",
                SubItems =
                [
                    new EsmPropertyEntry { Name = "Stimpak", Value = "3", LinkedFormId = Known },
                    new EsmPropertyEntry { Name = "Stimpak", Value = "0x00012345", LinkedFormId = Known },
                    new EsmPropertyEntry { Name = "x", Value = "y", Col1 = "Goodsprings", Col2 = "12", Col3 = "Doc", CellNavigationFormId = 0x0000_1111, Col3FormId = Known },
                    new EsmPropertyEntry
                    {
                        Name = "Sky Upper", IsLineGroup = true,
                        SubItems = [new EsmPropertyEntry { Name = "Sunrise", Value = "120, 80, 40", Swatch = new RgbSwatch(120, 80, 40) }]
                    },
                    new EsmPropertyEntry { Name = "Source", Value = "Source (SCTX), 1 line" },
                    new EsmPropertyEntry { Value = "begin GameMode", IsCode = true }
                ]
            }
        ]).Single().Fields.Single().Children;

        Assert.Equal(("Stimpak", "3", true), (items[0].Name, items[0].Value, items[0].IsNameLink));
        Assert.Equal(("", "Stimpak", false), (items[1].Name, items[1].Value, items[1].IsNameLink));
        Assert.Equal(["Goodsprings", "12", "Doc"], items[2].Cells!);
        Assert.Equal(new RecordCellLink(0x0000_1111), items[2].LinkTarget);
        Assert.Equal(new RecordFormLink(Known), items[2].CellLink(2));
        Assert.Null(items[2].CellLink(1));
        Assert.Equal(("Sky Upper", true), (items[3].Name, items[3].IsHeading));
        Assert.Equal(("Sunrise", (int?)0x785028), (items[4].Name, items[4].Color));
        Assert.Equal(("Source", "begin GameMode", true), (items[5].Name, items[5].Value, items[5].IsCode));
        Assert.Equal(6, items.Count);
    }

    /// <summary>
    ///     A field that names a file links it to the Assets pane, labeled by its field, and opens to its picture; a value
    ///     alone is labeled by its list. Fails an adapter that loses the label (an icon's folder depends on it).
    /// </summary>
    [Fact]
    public void Files_link_to_the_assets_pane_with_their_label()
    {
        var sections = Convert(
        [
            new EsmPropertyEntry { Name = "Icon", Value = "interface\\icons\\stimpak.dds", Category = "Art" },
            new EsmPropertyEntry { Name = "Models", IsExpandable = true, Category = "Art", SubItems = [new EsmPropertyEntry { Value = "stimpak.nif" }] }
        ]);

        var icon = sections.Single().Fields[0];
        Assert.Equal(new RecordAssetLink("Icon", "interface\\icons\\stimpak.dds", AssetNodeKind.Texture), icon.LinkTarget);
        Assert.Equal(("Open in Assets", true), (icon.LinkToolTip, icon.HasDetail));
        var model = sections.Single().Fields[1].Children.Single();
        Assert.Equal(new RecordAssetLink("Models", "stimpak.nif", AssetNodeKind.Model), model.LinkTarget);
        Assert.False(model.HasDetail);
    }

    /// <summary>
    ///     A music record's file links say so, since only the record tells a song's folder (Data\Music\) from a sound's;
    ///     another record's links do not. Fails an adapter that drops the context's MusicRecord.
    /// </summary>
    [Fact]
    public void A_music_records_file_links_carry_it()
    {
        IReadOnlyList<EsmPropertyEntry> rows =
            [new EsmPropertyEntry { Name = "File Name", Value = @"scr\mus_scr_goodspringsstinger.mp3", Category = "General" }];
        RecordAssetLink? Link(bool musicRecord)
        {
            var context = new RecordPanelContext
            {
                Words = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US")),
                IsNavigable = _ => false,
                AssetKind = (_, _) => AssetNodeKind.Audio,
                MusicRecord = musicRecord
            };
            return RecordSectionsAdapter.Convert(PropertySectionLayout.Build(rows), context).Single().Fields[0].LinkTarget as RecordAssetLink;
        }

        Assert.Equal(new RecordAssetLink("File Name", @"scr\mus_scr_goodspringsstinger.mp3", AssetNodeKind.Audio, true), Link(true));
        Assert.Equal(new RecordAssetLink("File Name", @"scr\mus_scr_goodspringsstinger.mp3", AssetNodeKind.Audio), Link(false));
    }
}
