using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     QUEST-DIALOGUE-UI R2-4, the owner's "the icon usage seems inconsistent and perhaps unnecessary": an icon only
///     where one icon has one meaning (the Records tree's categories, the When marks, Play), never repeated on peers.
///     A source contract because App/** is compiled by no test and the trees, rows and buttons cannot run headless;
///     each pin names one construct in the narrowest extract that holds it. The rules themselves are tested for real
///     in RecordTreeGlyphsTests, PickerTopicKindTests, ConditionShortFormTests, PropertyRowExpansionTests,
///     QuestSectionNotesTests, DialogueInfoNoteTests and ReplyTextContrastTests.
/// </summary>
public sealed class IconUseSourceContractTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly Regex CategoryCall = new(@"AddCategory\(root, ""([^""]+)"",",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2));

    /// <summary>
    ///     The plugin's Records tree: every category the builder adds is a key of RecordTreeGlyphs (and every key is
    ///     added), AddCategory takes its glyph from there, and no type or record row sets one (EsmBrowserNode's glyph
    ///     is null unless set). Near miss: HEAD's builder, a glyph per call and the sub-category table's glyph or the
    ///     category's on every type and record.
    /// </summary>
    [Fact]
    public void Only_the_records_trees_categories_carry_a_glyph()
    {
        var builder = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "EsmView", "EsmBrowserTreeBuilder.cs");
        var names = CategoryCall.Matches(builder).Select(match => match.Groups[1].Value)
            .Order(StringComparer.Ordinal).ToList();
        Assert.Equal(RecordTreeGlyphs.Categories.Keys.Order(StringComparer.Ordinal), names);
        SourceContract.AssertContainsIgnoringWhitespace("IconGlyph = RecordTreeGlyphs.ForCategory(categoryName),",
            SourceContract.Extract(builder, "private static void AddCategory(", "root.Add(categoryNode);"));
        foreach (var (start, end) in new[]
                 {
                     ("public static void LoadCategoryChildren(", "public static void LoadRecordTypeChildren("),
                     ("public static void LoadRecordTypeChildren(", "internal static IStringCatalog Words()"),
                     ("private static EsmBrowserNode BuildPlacementNode(", "private static void AddCategory("),
                     ("private static EsmBrowserNode BuildRecoverableGapNode(",
                         "private static List<EsmPropertyEntry> BuildRecoverableGapProperties(")
                 })
        {
            Assert.DoesNotMatch(@"\bIconGlyph =", SourceContract.Extract(builder, start, end));
        }

        Assert.DoesNotContain("SubCategoryIcons", SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "EsmView", "PropertyPanel", "EsmPropertyFormatter.cs"),
            StringComparison.Ordinal);
        Assert.DoesNotContain("= \"", SourceContract.Extract(SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "EsmView", "EsmBrowserNode.cs"),
            "public string? IconGlyph", "\n"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A save file's Records tree (fix list S1): its categories and its two top rows (the header, the player) keep
    ///     their glyph; a changed form's row and the rows under Global Data set none, the change type staying the first
    ///     word of the row's detail. Near miss: HEAD's GetIconForType glyph on every changed form.
    /// </summary>
    [Fact]
    public void A_save_files_rows_below_a_category_carry_no_glyph()
    {
        var save = SourceContract.ReadAppSource("SaveBrowserTreeBuilder.cs");
        Assert.DoesNotContain("GetIconForType", save, StringComparison.Ordinal);
        var form = SourceContract.Extract(save, "private static EsmBrowserNode BuildFormNode(",
            "private static List<EsmPropertyEntry> BuildFormProperties(");
        Assert.DoesNotContain("IconGlyph", form, StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace("var detail = $\"{form.TypeName} |", form);
        var global = SourceContract.Extract(save, "globalNode.Children.Add(", "return globalNode;");
        Assert.DoesNotContain("IconGlyph", global, StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace("IconGlyph = icon,",
            SourceContract.Extract(save, "var categoryNode = new EsmBrowserNode", "};"));
    }

    /// <summary>
    ///     The Dialogue picker sets no glyph on any row and keeps the topic-type word through PickerTopicKind. Near
    ///     miss: the chat bubble on every quest row, the kind's glyph on a topic.
    /// </summary>
    [Fact]
    public void The_dialogue_picker_draws_no_glyph_and_keeps_the_word()
    {
        var picker = SourceContract.ReadAppSource("DialoguePickerTreeBuilder.cs");
        Assert.DoesNotContain("IconGlyph", picker, StringComparison.Ordinal);
        Assert.DoesNotContain("GetTopicTypeIcon", picker, StringComparison.Ordinal);
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(picker, "private static void ExpandTopicRows(", "parentNode.Children.Add("),
            "var kind = PickerTopicKind.For(topic.Topic, speakerFormId is not null);",
            "Detail = kind.Detail,", "SpokenDetail = kind.Spoken,");
    }

    /// <summary>
    ///     Both trees' row templates collapse the icon of a row without a glyph (its margin with it), raw to UI
    ///     Automation; the Records tree keeps a type row's signatures as the row's tooltip; the Dialogue header's Info
    ///     button is a pointer target of at least 24 by 24 epx. Near miss: a FontIcon always shown; MinWidth="0".
    /// </summary>
    [Fact]
    public void The_row_templates_collapse_an_empty_icon()
    {
        var markup = XDocument.Parse(SourceContract.ReadAppSource("SingleFileTab.xaml"));
        var converter = Assert.Single(markup.Descendants(), element =>
            (string?)element.Attribute(Xaml + "Key") == "GlyphShown");
        Assert.Equal("TreeRowGlyphVisibilityConverter", converter.Name.LocalName);
        var icons = markup.Descendants(Presentation + "FontIcon")
            .Where(icon => (string?)icon.Attribute("Glyph") == "{Binding Content.IconGlyph}").ToList();
        Assert.NotEmpty(icons);
        Assert.All(icons, icon =>
        {
            Assert.Equal("{Binding Content.IconGlyph, Converter={StaticResource GlyphShown}}",
                (string?)icon.Attribute("Visibility"));
            Assert.Equal("Raw", (string?)icon.Attribute("AutomationProperties.AccessibilityView"));
            Assert.Null(icon.Attribute("ToolTipService.ToolTip"));
        });
        Assert.Contains(markup.Descendants(Presentation + "Grid"), grid =>
            (string?)grid.Attribute("ToolTipService.ToolTip") == "{Binding Content.TypeTooltip}");

        var info = Assert.Single(markup.Descendants(), element =>
            (string?)element.Attribute(Xaml + "Name") == "DialogueOrderInfo");
        Assert.True(double.Parse((string?)info.Attribute("MinWidth") ?? "0", CultureInfo.InvariantCulture) >= 24);
        Assert.True(double.Parse((string?)info.Attribute("MinHeight") ?? "0", CultureInfo.InvariantCulture) >= 24);
    }

    /// <summary>
    ///     The conversation: no mark line on a collapsed row, no state icon in the short line, no arrow on a reply and
    ///     its text in AppReplyTextStyle (link color and underline: App.xaml, pinned by ReplyTextContrastTests), no
    ///     shield or caution color on the speech check, and Morrowind's choice rule on the header's Info button
    ///     instead of a bare icon on the replies: the Choices region (CHOICES-STEPPER) draws each reply through
    ///     BuildChoiceContent and no icon of its own, and the opened row's Replies heading is gone. Near miss: HEAD's
    ///     renderer (StateIcon in BuildShortWhen, the U+203A arrow, the E8D4 shield), a FontIcon on the Choices region.
    /// </summary>
    [Fact]
    public void The_conversation_draws_icons_only_for_the_when_marks()
    {
        var renderer = SourceContract.ReadAppSource("DialogueTreeRenderer.cs");
        Assert.DoesNotContain("BuildMarkLine", renderer, StringComparison.Ordinal);
        Assert.DoesNotContain("StateIcon", SourceContract.Extract(renderer, "public static Grid BuildShortWhen(",
            "return grid;"), StringComparison.Ordinal);
        var banner = SourceContract.Extract(renderer, "public static TextBlock CreateSpeechChallengeBanner(",
            "return line;");
        Assert.DoesNotContain("FontIcon", banner, StringComparison.Ordinal);
        Assert.DoesNotContain("Caution", banner, StringComparison.Ordinal);
        var choice = SourceContract.Extract(renderer, "public static Grid BuildChoiceContent(", "return content;");
        Assert.DoesNotContain("u203A", choice, StringComparison.Ordinal);
        SourceContract.AssertOrderIgnoringWhitespace(choice, "var textBlock = Body(displayText);",
            "textBlock.Style = TextStyle(\"AppReplyTextStyle\");");

        Assert.DoesNotContain("BuildMarkLine", SourceContract.ReadAppSource("DialogueConversationBuilder.cs"),
            StringComparison.Ordinal);

        var tab = SourceContract.ReadAppSource("SingleFileTab.DialogueViewer.cs");
        Assert.DoesNotContain("RepliesHeader(", tab, StringComparison.Ordinal);
        var choicesView = SourceContract.ReadAppSource("DialogueChoicesView.cs");
        SourceContract.AssertContainsIgnoringWhitespace("DialogueTreeRenderer.BuildChoiceContent(", choicesView);
        Assert.DoesNotContain("FontIcon", choicesView, StringComparison.Ordinal);
        SourceContract.AssertOrderIgnoringWhitespace(SourceContract.Extract(tab,
                "private void ApplyListSummary(", "DialogueSharedShortHost"),
            "var note = DialogueInfoNote.Join(plan.InfoNote, choiceRule);",
            "ToolTipService.SetToolTip(DialogueOrderInfo, note);");
    }

    /// <summary>
    ///     The Quest view: its Info buttons are buttons of at least 24 by 24 epx named "About ..." (the note is said
    ///     once, as help text); a section header carries one when its rows hold sentences of ours (QuestSectionNotes);
    ///     a sentence of ours draws no icon. The record panel's rows expand with the trees' chevrons in a FontIcon.
    ///     Near miss: HEAD's Noted (an icon after every "What it does"), a fact's button named by its note, a 0 by 0
    ///     button, the panel's text arrows.
    /// </summary>
    [Fact]
    public void Quest_view_info_is_one_button_per_section_and_the_panel_uses_chevrons()
    {
        var quest = SourceContract.ReadAppSource("QuestSummaryView.xaml.cs");
        var button = SourceContract.Extract(quest, "private static Button InfoButton(", "return button;");
        SourceContract.AssertContainsIgnoringWhitespace("MinWidth = 24,", button);
        SourceContract.AssertContainsIgnoringWhitespace("MinHeight = 24,", button);
        SourceContract.AssertContainsIgnoringWhitespace("AutomationProperties.SetHelpText(button, note);", button);
        SourceContract.AssertContainsIgnoringWhitespace(
            "InfoButton(note, strings.Format(\"Quest_InfoName\", fact.Label), \"Records.QuestFactInfo\")",
            SourceContract.Extract(quest, "private void BuildFacts(", "QuestFactsGrid.Visibility"));
        SourceContract.AssertContainsIgnoringWhitespace(
            "InfoButton(note, strings.Format(\"Quest_InfoName\", row.NameLead),",
            SourceContract.Extract(quest, "private static Grid Header(", "return grid;"));
        SourceContract.AssertContainsIgnoringWhitespace(
            "_sectionNotes = QuestSectionNotes.For(summary.Rows, strings);", quest);
        var noted = SourceContract.Extract(quest, "private static TextBlock Noted(", "return block;");
        Assert.DoesNotContain("FontIcon", noted, StringComparison.Ordinal);
        Assert.DoesNotContain("InfoButton", noted, StringComparison.Ordinal);

        var panel = SourceContract.ReadAppSource("PropertyPanelBuilder.cs");
        Assert.DoesNotContain("Text = expansion.Glyph", panel, StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace("glyph.Glyph = expansion.Glyph;", panel);
        SourceContract.AssertContainsIgnoringWhitespace("expandIcon.Glyph = expansion.Glyph;", panel);
        SourceContract.AssertContainsIgnoringWhitespace("var icon = new FontIcon",
            SourceContract.Extract(panel, "private static FontIcon ExpandGlyph(", "return icon;"));
    }
}
