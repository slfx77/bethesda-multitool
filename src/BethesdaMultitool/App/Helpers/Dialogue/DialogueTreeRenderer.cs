using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.EsmView.Dialogue.Rules;
using BethesdaMultitool.Core.Ui;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool;

/// <summary>One section of a row's stored rows in Details: its title, its lead rows, its stored rows.</summary>
internal sealed record DialogueDetailSection(
    string Title,
    IReadOnlyList<DialogueRecordDetailBuilder.DetailRow> Lead,
    IReadOnlyList<DialogueRecordDetailBuilder.DetailRow> Stored);

/// <summary>
///     Static UI element builders for the Dialogue tab's conversation pane (QUEST-DIALOGUE-UI P3-1, P3-MINIMAL): the
///     short condition line, the full When list with its state icons, links and the legend, the one Details
///     expander, the choice buttons' content and the secondary labels. Icons (R2-4) only where one icon has one
///     meaning: the When marks with their words and legend; no mark on a collapsed row or the header, no arrow on a
///     reply, no shield on the speech check. Every element uses the
///     platform's type ramp and theme brushes; no text inside a row is selectable (M2) but a code block's
///     (CodeBlockView, R2-1). The app's code face is for code only: script terms and scripts.
/// </summary>
internal static class DialogueTreeRenderer
{
    /// <summary>The state icons: holds, does not hold, play decides (Segoe Fluent Icons).</summary>
    private const string TrueGlyph = "\uE73E";

    private const string FalseGlyph = "\uE711";
    private const string UnknownGlyph = "\uE9CE";

    /// <summary>The automation id of a code block in Details (its Copy button adds ".Copy").</summary>
    private const string DialogueCodeBlockId = "Dialogue.CodeBlock";

    /// <summary>
    ///     A style of the type ramp or of App.xaml. Text and icons in a text color take App.xaml's AppSecondary* and
    ///     AppPrimaryCaptionTextStyle, ThemeResource setters that follow the element's own theme; a brush read here
    ///     from the application's resources is the system's theme (LIGHT-THEME-FIX: Dark #C5FFFFFF on a pane set
    ///     Light).
    /// </summary>
    internal static Style TextStyle(string key) => (Style)Application.Current.Resources[key];

    /// <summary>A Caption line in the secondary text color, wrapping.</summary>
    public static TextBlock Caption(string text)
    {
        return new TextBlock
        {
            Text = text,
            Style = TextStyle("AppSecondaryCaptionTextStyle"),
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = false
        };
    }

    /// <summary>A Body line, wrapping, not selectable (rows hold no selectable text: M2).</summary>
    public static TextBlock Body(string text)
    {
        return new TextBlock
        {
            Text = text,
            Style = TextStyle("BodyTextBlockStyle"),
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = false
        };
    }

    /// <summary>
    ///     The speech challenge line under the header: the challenge's words in Body secondary, no glyph and no
    ///     caution color (R2-4: the words say it).
    /// </summary>
    public static TextBlock CreateSpeechChallengeBanner(string text)
    {
        var line = Body(text);
        line.Style = TextStyle("AppSecondaryBodyTextStyle");
        AutomationProperties.SetAutomationId(line, "Dialogue.SpeechChallenge");
        return line;
    }

    /// <summary>
    ///     A collapsed row's short condition line (P3-MINIMAL B.2.7), or the header's line of what every row shares
    ///     (B.3): no mark (R2-4: the opened row's When shows it), the head in Caption secondary on one line, cut by an
    ///     ellipsis, then " and n more", never cut. Left-aligned, so the count follows the words and the text column
    ///     lines up in every game; the head carries the line's name for a screen reader, the count is raw.
    /// </summary>
    public static Grid BuildShortWhen(ShortWhen shortWhen, string automationId)
    {
        ArgumentNullException.ThrowIfNull(shortWhen);
        var grid = new Grid { ColumnSpacing = 4, HorizontalAlignment = HorizontalAlignment.Left };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var head = Caption(shortWhen.Head);
        head.TextWrapping = TextWrapping.NoWrap;
        head.MaxLines = 1;
        head.TextTrimming = TextTrimming.CharacterEllipsis;
        AutomationProperties.SetName(head, shortWhen.Name);
        AutomationProperties.SetAutomationId(head, automationId);
        if (shortWhen.Tooltip is { Length: > 0 } tooltip)
        {
            ToolTipService.SetToolTip(head, tooltip);
            AutomationProperties.SetHelpText(head, tooltip);
        }

        grid.Children.Add(head);
        if (shortWhen.Tail.Length > 0)
        {
            var tail = Caption(shortWhen.Tail);
            tail.TextWrapping = TextWrapping.NoWrap;
            AutomationProperties.SetAccessibilityView(tail, AccessibilityView.Raw);
            Grid.SetColumn(tail, 1);
            grid.Children.Add(tail);
        }

        return grid;
    }

    /// <summary>
    ///     The opened row's full When block (P3-MINIMAL B.4, Dialogue.ConditionLines): "When" (heading level 4) with
    ///     the row's mark in words and its icon, and on the right the legend when a line has a state (the only legend
    ///     of the pane: one row is open); then the lines every row shares under "For every response here" and the
    ///     row's own under "This response" (the sub-headings only when both exist), each group's lines in script
    ///     terms last. Null when the row has no line and no mark. Inside a conversation (<paramref name="here" />,
    ///     NV-ANSWER) the lines are judged in the conversation's state: their states read "Holds here", "Does not hold
    ///     here" and "Play decides", and the heading has no mark (the verdict of "How the game picks" stands for it).
    /// </summary>
    public static StackPanel? BuildFullWhen(ResponseWhen own, IReadOnlyList<ConditionLine> shared,
        Action<uint> navigate, IStringCatalog strings, bool here = false)
    {
        ArgumentNullException.ThrowIfNull(own);
        ArgumentNullException.ThrowIfNull(shared);
        ArgumentNullException.ThrowIfNull(navigate);
        ArgumentNullException.ThrowIfNull(strings);
        if (own.Lines.Count == 0 && shared.Count == 0 && own.Mark is null)
        {
            return null;
        }

        var panel = new StackPanel { Spacing = 2 };
        // The ids sit on elements with an automation peer (look 27's N3: a StackPanel has none): the block's id on
        // its "When" heading, each line's on its TextBlock (Dialogue.ConditionLine).
        var heading = new Grid { ColumnSpacing = 12 };
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        heading.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var lead = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var when = Caption(strings.GetString("Dialogue_When"));
        AutomationProperties.SetAutomationId(when, "Dialogue.ConditionLines");
        AutomationProperties.SetHeadingLevel(when, AutomationHeadingLevel.Level4);
        lead.Children.Add(when);
        if (own.Mark is { } mark && own.MarkText is { } markText)
        {
            var markPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
            var icon = StateIcon(MarkGlyph(mark));
            icon.VerticalAlignment = VerticalAlignment.Center;
            icon.Margin = new Thickness(0);
            markPanel.Children.Add(icon);
            var words = Caption(markText);
            AutomationProperties.SetAutomationId(words, "Dialogue.NewGameMark");
            AutomationProperties.SetName(words, strings.Format("Dialogue_NewGame_MarkName", markText, own.Detail));
            markPanel.Children.Add(words);
            ToolTipService.SetToolTip(markPanel, own.Detail);
            lead.Children.Add(markPanel);
        }

        heading.Children.Add(lead);
        if (shared.Concat(own.Lines).Any(line => line.Truth is not null))
        {
            var legend = BuildLegend(strings);
            legend.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(legend, 1);
            heading.Children.Add(legend);
        }

        panel.Children.Add(heading);
        var both = shared.Count > 0 && own.Lines.Count > 0;
        AddLineGroup(panel, both ? strings.GetString("Dialogue_SharedBlockHeader") : null, shared, navigate, strings,
            here: here, banded: true);
        AddLineGroup(panel, both ? strings.GetString("Dialogue_When_This") : null, own.Lines, navigate, strings,
            here: here, banded: true);
        return panel;
    }

    /// <summary>
    ///     "How the game picks" (NV-ANSWER, DIALOGUE-SYSTEM-RE DESIGN-WALK-R3 2.6; Dialogue.Walk, Caption, heading
    ///     level 4), first in the opened row's Details inside a conversation: the row's verdict in Body
    ///     (Dialogue.Verdict), then the walk's numbered lines in Caption (Dialogue.WalkLine; each line's tooltip and
    ///     help text its rule's provenance), banded by visible line (R2-3), then the state's lines. Text only: no
    ///     control, no link, no icon, no color of its own.
    /// </summary>
    public static StackPanel BuildWalkBlock(string? verdict, AnswerPlan answer, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(answer);
        ArgumentNullException.ThrowIfNull(strings);
        var panel = new StackPanel { Spacing = 2 };
        var heading = Caption(strings.GetString("Dialogue_Walk_Header"));
        AutomationProperties.SetAutomationId(heading, "Dialogue.Walk");
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level4);
        panel.Children.Add(heading);
        if (verdict is not null)
        {
            var line = Body(verdict);
            AutomationProperties.SetAutomationId(line, "Dialogue.Verdict");
            panel.Children.Add(line);
        }

        var ordinal = 0;
        foreach (var walkLine in answer.Lines)
        {
            var text = walkLine.Number is { } number
                ? strings.Format("Dialogue_Copy_Numbered", number.ToString(strings.Culture), walkLine.Text)
                : walkLine.Text;
            var block = Caption(text);
            block.Style = TextStyle("AppPrimaryCaptionTextStyle");
            AutomationProperties.SetAutomationId(block, "Dialogue.WalkLine");
            var host = new Grid();
            host.Children.Add(block);
            if (walkLine.Provenance.Length > 0)
            {
                ToolTipService.SetToolTip(host, walkLine.Provenance);
                AutomationProperties.SetHelpText(block, walkLine.Provenance);
            }

            if (RowBandPlan.IsShadedOrdinal(ordinal))
            {
                BandBrushes.Paint(host);
            }

            ordinal++;
            panel.Children.Add(host);
        }

        foreach (var stateLine in answer.StateLines)
        {
            panel.Children.Add(Caption(stateLine));
        }

        return panel;
    }

    /// <summary>
    ///     The opened row's one "Details" expander (the main session's R2; Dialogue.Details): a platform Expander,
    ///     collapsed, holding everything the opened row does not show up front (the emotion and flag words, the full
    ///     When list with its legend, the follow-ups and the stored record rows). Its content is built the first time
    ///     it opens, by <paramref name="buildContent" />, for this expander alone (never shared between containers).
    ///     Its header is a focusable toggle named "Details": Tab reaches it, Enter or Space toggles it, the Expander
    ///     announces its state; the links inside are reached only once it is open.
    /// </summary>
    public static Expander BuildDetails(Func<UIElement> buildContent, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(buildContent);
        ArgumentNullException.ThrowIfNull(strings);
        var header = strings.GetString("Dialogue_Details");
        var expander = new Expander
        {
            Header = header,
            IsExpanded = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            // Stretched, so a code block in Details is as wide as Details and its Copy at the label row's end (N3).
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 4, 0, 0)
        };
        AutomationProperties.SetName(expander, header);
        AutomationProperties.SetAutomationId(expander, "Dialogue.Details");
        expander.Expanding += (_, _) =>
        {
            if (expander.Content is not null)
            {
                return;
            }

            expander.Content = buildContent();
        };
        return expander;
    }

    /// <summary>
    ///     One section of the stored rows in Details: its title (BodyStrong, heading level 4), the lead rows, then,
    ///     under "Stored in the record" when both exist, the record's stored rows, each set a visible two-column grid.
    /// </summary>
    public static StackPanel BuildDetailSection(DialogueDetailSection section,
        Func<string, uint, int, bool, FrameworkElement>? createLink, IStringCatalog strings,
        bool insideListRow = true)
    {
        ArgumentNullException.ThrowIfNull(section);
        ArgumentNullException.ThrowIfNull(strings);
        var panel = new StackPanel { Spacing = 4 };
        var title = new TextBlock
        {
            Text = section.Title,
            Style = TextStyle("BodyStrongTextBlockStyle"),
            TextWrapping = TextWrapping.Wrap
        };
        AutomationProperties.SetHeadingLevel(title, AutomationHeadingLevel.Level4);
        panel.Children.Add(title);
        if (section.Lead.Count > 0)
        {
            panel.Children.Add(BuildDetailGrid(section.Lead, createLink, insideListRow));
        }

        if (section.Stored.Count > 0)
        {
            if (section.Lead.Count > 0)
            {
                panel.Children.Add(Caption(strings.GetString("Dialogue_More_Stored")));
            }

            panel.Children.Add(BuildDetailGrid(section.Stored, createLink, insideListRow));
        }

        return panel;
    }

    /// <summary>
    ///     The stored rows as a two-column Grid, visible: a label in Caption secondary, its value in Caption or a link
    ///     in the body face; a linked row without a value draws its label as the link (Morrowind Keywords and found
    ///     Added Topics), in the label's column. A row in script terms (DetailRow.Code Phrase: "Condition 1") takes
    ///     the app's code face; a script (Code Block: a result script) is a code block under its label, with Copy at
    ///     the label row's right end, not a tab stop and not selectable when <paramref name="insideListRow" /> (the
    ///     conversation's opened row: every caller today; R2-6's details column passes false). The grid is banded as
    ///     its own list from its first row, a line per row, the code block no line (RowBandPlan, R2-3).
    /// </summary>
    public static Grid BuildDetailGrid(
        IReadOnlyList<DialogueRecordDetailBuilder.DetailRow> rows,
        Func<string, uint, int, bool, FrameworkElement>? createLink = null, bool insideListRow = true)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var detailGrid = new Grid { ColumnSpacing = 12 };
        detailGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        detailGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var row = 0;
        var lines = new List<(int Row, BandLineKind Kind)>();
        foreach (var entry in rows)
        {
            if (string.IsNullOrEmpty(entry.Value) && entry.LinkFormId is null or 0)
            {
                continue;
            }

            detailGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            lines.Add((row, BandLineKind.Line));

            if (createLink != null && LinkedSubItemValueRule.LabelIsLink(entry.Value, entry.LinkFormId))
            {
                var labelLink = createLink(entry.Label, entry.LinkFormId.GetValueOrDefault(), 12, false);
                labelLink.Margin = new Thickness(0, 1, 0, 1);
                Grid.SetRow(labelLink, row);
                Grid.SetColumn(labelLink, 0);
                detailGrid.Children.Add(labelLink);
                row++;
                continue;
            }

            var nameBlock = Caption(entry.Label);
            nameBlock.Padding = new Thickness(0, 1, 0, 1);
            Grid.SetRow(nameBlock, row);
            Grid.SetColumn(nameBlock, 0);
            detailGrid.Children.Add(nameBlock);

            if (entry is { Code: CodeRole.Block, Value: { Length: > 0 } script })
            {
                var plan = CodeBlockPlan.For(script, CodeBlockKind.Inline);
                var copy = CodeBlockView.BuildCopyButton(plan, entry.Label, DialogueCodeBlockId);
                Grid.SetRow(copy, row);
                Grid.SetColumn(copy, 1);
                detailGrid.Children.Add(copy);
                row++;
                detailGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                lines.Add((row, BandLineKind.Surface));
                var block = CodeBlockView.Build(plan, entry.Label, DialogueCodeBlockId, insideListRow);
                Grid.SetRow(block, row);
                Grid.SetColumnSpan(block, 2);
                detailGrid.Children.Add(block);
            }
            else if (entry.LinkFormId is > 0 && createLink != null)
            {
                var link = createLink(
                    entry.Value ?? $"0x{entry.LinkFormId.Value:X8}",
                    entry.LinkFormId.Value, 12, false);
                Grid.SetRow(link, row);
                Grid.SetColumn(link, 1);
                detailGrid.Children.Add(link);
            }
            else
            {
                var valueBlock = new TextBlock
                {
                    Text = entry.Value ?? "",
                    Style = TextStyle("CaptionTextBlockStyle"),
                    TextWrapping = TextWrapping.Wrap,
                    Padding = new Thickness(0, 1, 0, 1)
                };
                if (entry.Code == CodeRole.Phrase)
                {
                    valueBlock.FontFamily = CodeBlockView.CodeFontFamily;
                }

                Grid.SetRow(valueBlock, row);
                Grid.SetColumn(valueBlock, 1);
                detailGrid.Children.Add(valueBlock);
            }

            row++;
        }

        AddBands(detailGrid, lines);
        return detailGrid;
    }

    /// <summary>
    ///     The bands of a grid's lines, beneath their rows' texts (inserted first), across both columns, square; each
    ///     in its own element's theme (BandBrushes).
    /// </summary>
    private static void AddBands(Grid grid, List<(int Row, BandLineKind Kind)> lines)
    {
        var shades = RowBandPlan.ByVisibleLine([.. lines.Select(line => line.Kind)]);
        for (var i = 0; i < lines.Count; i++)
        {
            if (!shades[i])
            {
                continue;
            }

            var band = new Border { IsHitTestVisible = false };
            BandBrushes.Paint(band);
            Grid.SetRow(band, lines[i].Row);
            Grid.SetColumnSpan(band, 2);
            grid.Children.Insert(0, band);
        }
    }

    /// <summary>
    ///     A secondary Caption label (status, notes and the reply blocks' headings).
    /// </summary>
    public static TextBlock CreateSecondaryLabel(string text, Thickness? margin = null)
    {
        var label = Caption(text);
        label.Margin = margin ?? new Thickness(0);
        return label;
    }

    /// <summary>The end line of a selected response (2.5 item 4), Body in the secondary color.</summary>
    public static TextBlock CreateEndOfDialogueLabel(string text)
    {
        var label = Body(text);
        label.Style = TextStyle("AppSecondaryBodyTextStyle");
        label.Margin = new Thickness(0, 4, 0, 0);
        AutomationProperties.SetAutomationId(label, "Dialogue.EndLine");
        return label;
    }

    /// <summary>
    ///     A player choice button's content: the words a choice carries (challenge outcome, Speech, Visited, No INFO)
    ///     in Caption, the display text in Body, and "(ends conversation)" in Caption. No arrow (R2-4): every choice
    ///     button navigates (its Click goes on), so its display text takes App.xaml's AppReplyTextStyle, the app's
    ///     link color and a link's underline (P19: link color only on what navigates, and never color alone); the
    ///     button keeps its hover fill and focus. A Fallout choice's <paramref name="words" /> (its Intelligence gate
    ///     and short condition, or "candidate") follow the text in the same Caption word. Each part takes its own
    ///     column, the text's star-sized and every word's Auto, so a long text wraps inside the button and the words
    ///     after it stay drawn (look 147's A3: in build 87's horizontal StackPanel the text had unbounded width, so a
    ///     long Van Buren reply ran past the pane's edge and its "opens N8" or "When: RC2_N2" was cut off).
    /// </summary>
    public static Grid BuildChoiceContent(
        string displayText, bool isVisited, IStringCatalog strings,
        string? challengeOutcome = null, string? speechChallengeDifficulty = null,
        bool isGoodbyeTopic = false, bool hasNoInfo = false, string? words = null)
    {
        ArgumentNullException.ThrowIfNull(strings);
        var content = new Grid { ColumnSpacing = 6 };
        if (challengeOutcome != null)
        {
            AddChoiceCell(content, Word(challengeOutcome), GridLength.Auto);
        }

        if (speechChallengeDifficulty != null)
        {
            AddChoiceCell(content, Word(strings.Format("Dialogue_Flag_Speech", speechChallengeDifficulty)),
                GridLength.Auto);
        }

        if (isVisited)
        {
            AddChoiceCell(content, Word(strings.GetString("Dialogue_Choice_Visited")), GridLength.Auto);
        }

        if (hasNoInfo)
        {
            AddChoiceCell(content, Word(strings.GetString("Dialogue_Choice_NoInfo")), GridLength.Auto);
        }

        var textBlock = Body(displayText);
        textBlock.Style = TextStyle("AppReplyTextStyle");
        textBlock.VerticalAlignment = VerticalAlignment.Center;
        AddChoiceCell(content, textBlock, new GridLength(1, GridUnitType.Star));

        if (isGoodbyeTopic)
        {
            AddChoiceCell(content, Word(strings.GetString("Dialogue_Choice_EndsConversation")), GridLength.Auto);
        }

        if (words is not null)
        {
            AddChoiceCell(content, Word(words), GridLength.Auto);
        }

        return content;
    }

    /// <summary>
    ///     A follow-up response's When lines: "When" in Caption secondary (when <paramref name="label" /> is set),
    ///     then each line with its state icon (raw to UI Automation; the line's name carries the state in words), its
    ///     record names as Hyperlinks inside the TextBlock, and its tooltip; the lines in script terms last. Null when
    ///     there is no line.
    /// </summary>
    public static StackPanel? BuildWhenLines(IReadOnlyList<ConditionLine> lines, Action<uint> navigate,
        IStringCatalog strings, string automationId, bool label)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(navigate);
        ArgumentNullException.ThrowIfNull(strings);
        if (lines.Count == 0)
        {
            return null;
        }

        var panel = new StackPanel { Spacing = 2 };
        AutomationProperties.SetAutomationId(panel, automationId);
        if (label)
        {
            panel.Children.Add(Caption(strings.GetString("Dialogue_When")));
        }

        AddLineGroup(panel, null, lines, navigate, strings);
        return panel;
    }

    /// <summary>
    ///     The legend: the three state icons with their Caption words; its tooltip says the states are our evaluation
    ///     (Dialogue_Legend_Note). The id Dialogue.Legend and the note as help text sit on its first words ("holds"), a
    ///     TextBlock with an automation peer (look 27's N3); the other two words are Dialogue.Legend.False and
    ///     Dialogue.Legend.Unknown.
    /// </summary>
    public static StackPanel BuildLegend(IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        var legend = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        var note = strings.GetString("Dialogue_Legend_Note");
        legend.Children.Add(LegendEntry(TrueGlyph, strings.GetString("Dialogue_Legend_True"), "Dialogue.Legend", note));
        legend.Children.Add(LegendEntry(FalseGlyph, strings.GetString("Dialogue_Legend_False"),
            "Dialogue.Legend.False", null));
        legend.Children.Add(LegendEntry(UnknownGlyph, strings.GetString("Dialogue_Legend_Unknown"),
            "Dialogue.Legend.Unknown", null));
        ToolTipService.SetToolTip(legend, note);
        return legend;
    }

    /// <summary>
    ///     One When line: its state icon (raw to UI Automation), then a TextBlock of Runs and Hyperlinks; its state in
    ///     words in its name ("Holds here" inside a conversation, <paramref name="here" />).
    /// </summary>
    private static Grid BuildLine(ConditionLine line, Action<uint> navigate, IStringCatalog strings, bool here)
    {
        var grid = new Grid { ColumnSpacing = 6 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (line.Truth is { } truth)
        {
            grid.Children.Add(StateIcon(truth switch
            {
                ConditionTruth.True => TrueGlyph,
                ConditionTruth.False => FalseGlyph,
                _ => UnknownGlyph
            }));
        }

        var block = new TextBlock
        {
            Style = TextStyle("AppPrimaryCaptionTextStyle"),
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = false
        };
        foreach (var part in line.Parts)
        {
            if (part.FormId is { } formId)
            {
                var link = new Hyperlink();
                link.Inlines.Add(new Run { Text = part.Text });
                link.Click += (_, _) => navigate(formId);
                block.Inlines.Add(link);
            }
            else if (part.Raw)
            {
                block.Inlines.Add(new Run { Text = part.Text, FontFamily = CodeBlockView.CodeFontFamily });
            }
            else
            {
                block.Inlines.Add(new Run { Text = part.Text });
            }
        }

        Grid.SetColumn(block, 1);
        grid.Children.Add(block);
        var state = line.Truth switch
        {
            ConditionTruth.True => strings.GetString(here ? "Dialogue_LineState_TrueHere" : "Dialogue_LineState_True"),
            ConditionTruth.False => strings.GetString(
                here ? "Dialogue_LineState_FalseHere" : "Dialogue_LineState_False"),
            ConditionTruth.Unknown => strings.GetString("Dialogue_LineState_Unknown"),
            _ => null
        };
        AutomationProperties.SetAutomationId(block, "Dialogue.ConditionLine");
        AutomationProperties.SetName(block,
            state is null ? line.Text : strings.Format("Dialogue_LineName", state, line.Text));
        if (line.Tooltip is { Length: > 0 } tooltip)
        {
            // The note says the wording or the reading is ours: a screen reader reads it as the line's help text.
            ToolTipService.SetToolTip(grid, tooltip);
            AutomationProperties.SetHelpText(block, tooltip);
        }

        return grid;
    }

    /// <summary>
    ///     A group of When lines, indented under its sub-heading when it has one: the phrased lines in stored order,
    ///     then the lines in script terms (runs in the app's code face), each with its state icon and tooltip. In
    ///     Details' full When (<paramref name="banded" />) the lines are a list: they alternate from the group's first,
    ///     unshaded (R2-3); a follow-up's When lines are its own parts, one line with it.
    /// </summary>
    private static void AddLineGroup(StackPanel panel, string? subHeading, IReadOnlyList<ConditionLine> lines,
        Action<uint> navigate, IStringCatalog strings, bool banded = false, bool here = false)
    {
        if (lines.Count == 0)
        {
            return;
        }

        var indent = 0.0;
        if (subHeading is not null)
        {
            panel.Children.Add(Caption(subHeading));
            indent = 12;
        }

        var ordinal = 0;
        foreach (var line in lines.Where(line => !line.IsScript).Concat(lines.Where(line => line.IsScript)))
        {
            var built = BuildLine(line, navigate, strings, here);
            built.Padding = new Thickness(indent, 0, 0, 0);
            if (banded && RowBandPlan.IsShadedOrdinal(ordinal))
            {
                BandBrushes.Paint(built);
            }

            ordinal++;
            panel.Children.Add(built);
        }
    }

    /// <summary>A state or mark icon: Caption size, secondary, raw to UI Automation (words beside it say it).</summary>
    private static FontIcon StateIcon(string glyph)
    {
        var icon = new FontIcon
        {
            Glyph = glyph,
            FontSize = 12,
            Style = TextStyle("AppSecondaryIconStyle"),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 2, 0, 0)
        };
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        return icon;
    }

    /// <summary>A mark's icon: said as a line that holds, not said as one that does not, play's as play's.</summary>
    private static string MarkGlyph(NewGameMark mark) => mark switch
    {
        NewGameMark.Said => TrueGlyph,
        NewGameMark.NotSaid => FalseGlyph,
        _ => UnknownGlyph
    };

    private static StackPanel LegendEntry(string glyph, string text, string automationId, string? helpText)
    {
        var entry = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var icon = new FontIcon
        {
            Glyph = glyph,
            FontSize = 12,
            Style = TextStyle("AppSecondaryIconStyle"),
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        entry.Children.Add(icon);
        var words = Caption(text);
        words.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetAutomationId(words, automationId);
        if (helpText is not null)
        {
            AutomationProperties.SetHelpText(words, helpText);
        }

        entry.Children.Add(words);
        return entry;
    }

    /// <summary>
    ///     Puts <paramref name="cell" /> in a new last column of a choice's <paramref name="content" />,
    ///     <paramref name="width" /> wide.
    /// </summary>
    private static void AddChoiceCell(Grid content, FrameworkElement cell, GridLength width)
    {
        content.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        Grid.SetColumn(cell, content.ColumnDefinitions.Count - 1);
        content.Children.Add(cell);
    }

    private static TextBlock Word(string text)
    {
        var word = Caption(text);
        word.TextWrapping = TextWrapping.NoWrap;
        word.VerticalAlignment = VerticalAlignment.Center;
        return word;
    }
}
