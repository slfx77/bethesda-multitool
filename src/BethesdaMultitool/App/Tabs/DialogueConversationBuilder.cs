using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool;

/// <summary>
///     What a response row needs from its tab: the strings, link navigation, the INFO of a row, the link builder, the
///     Play button of a response (null where the tab plays no voice), the opened row's own blocks (its named and
///     unlocked topics; what it offers next is the Choices region under the list) and whether a row is opened
///     (selected, or the only row), the plan's column widths (ResponseRowPlan.ColumnWidths), and the opened row's
///     Details expander.
/// </summary>
internal sealed record DialogueRowCallbacks(
    IStringCatalog Strings,
    Action<uint> Navigate,
    Func<uint, DialogueRecord?> InfoOf,
    Func<string, uint, int, bool, FrameworkElement> CreateLink,
    Func<DialogueRecord, UIElement?>? Play,
    Func<ResponseRow, UIElement?> SelectedBlocks,
    Func<ResponseRow, bool> ShowsBlocks,
    ResponseRowColumns Columns,
    Func<ResponseRow, UIElement?> Details);

/// <summary>
///     Builds the Dialogue tab's response rows (QUEST-DIALOGUE-UI P3-1, P3-MINIMAL A, the main session's R2) into the
///     RowRoot Grid of each realized ListView container, in phases. A collapsed row (phase 0): its number, speaker,
///     what is said (at most three lines) and one short condition line, never a mark (R2-4: the opened row's When
///     shows it, so the text column lines up in every game). Selecting a row opens it, the one expansion mechanism,
///     and the opened row is light: phase 0 draws its text whole and its one Play button, phase 1 its named and
///     unlocked topics (its replies and end line are the Choices region's, under the list), phase 2 its one collapsed
///     Details expander with everything else. INVARIANT: one container, one row, each phase at most once per fill.
///     Phase 0 starts a fill and stamps the root with it (the row, in a new object per fill); a later phase draws only
///     when the root's stamp is that row's fill and the phase is not drawn yet, so a pending phase callback after a
///     refill (a selection landing on a row still filling) draws nothing twice. Containers are recycled, so phase 0
///     clears the root first. The row menu is the container's (the tab sets it). Rows are banded by the number they
///     show (R2-3, RowBandPlan.ByNumber): even numbers shaded, beneath the row's own line; an opened row's topic
///     buttons alternate inside it from the row's own shade; no other row changes when a row opens, closes or is
///     recycled. ONE band shape in the conversation: a square band behind the line, as wide as the row's band (every
///     column of the row), the line's own content laid over it, its text where the reply texts start. The row's band
///     is inserted at the root's index 0: a later package must not assume the root's first child.
/// </summary>
internal static class DialogueConversationBuilder
{
    private const int MaxDisplayedFollowUps = 12;
    private const int MaxFollowUpDisplayDepth = 8;

    /// <summary>A collapsed row shows at most this many lines of what is said (the main session's ruling 2).</summary>
    private const int CollapsedTextLines = 3;

    /// <summary>The row's padding above and below its content, which its band covers too.</summary>
    private const double RowPadding = 8;

    /// <summary>The space between a row's lines; an opened row's band stops half of it below its own line.</summary>
    private const double RowSpacing = 4;

    /// <summary>A reply's text inside its button (its padding): an end line's text starts where it does.</summary>
    private const double ReplyTextInset = 8;

    /// <summary>
    ///     How far the card's edges lie outside the row's content (DialogueResponseItemStyle: the content sits at the
    ///     item's 16,0,12,0 Padding, the card at its 4,2,4,2 inset). A band reaches the card's left and right edges and
    ///     no higher than its top, so it ends where the selection outline is drawn (owner, 2026-12-07: the band showed
    ///     above the card and stopped short of its left edge).
    /// </summary>
    private const double CardOutsetLeft = 16 - 4;

    private const double CardOutsetRight = 12 - 4;

    private const double CardInsetTop = 2;

    /// <summary>
    ///     Fills one phase of a row. Phase 0 starts a fill: it clears the root (a recycled container keeps old
    ///     children) and stamps it. Phases 1 and 2 draw only into the fill of the same row that has not drawn them yet
    ///     (the class's invariant).
    /// </summary>
    public static void FillRow(Grid root, ResponseRow row, int phase, DialogueRowCallbacks callbacks)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(callbacks);
        var opened = callbacks.ShowsBlocks(row);
        if (phase == 0)
        {
            root.Tag = new RowFill(row, opened);
            FillPhase0(root, row, opened, callbacks, (RowFill)root.Tag);
            return;
        }

        if (root.Tag is not RowFill fill || !ReferenceEquals(fill.Row, row) || !fill.TryDraw(phase))
        {
            return;
        }

        if (!fill.Opened)
        {
            return;
        }

        if (phase == 1)
        {
            FillPhase1(root, row, callbacks);
        }
        else
        {
            FillPhase2(root, row, callbacks);
            fill.CloseBand(root);
        }
    }

    /// <summary>Rebuilds a realized row whole (a selection change: the old and the new selected rows).</summary>
    public static void RefillRow(Grid root, ResponseRow row, DialogueRowCallbacks callbacks)
    {
        FillRow(root, row, 0, callbacks);
        FillRow(root, row, 1, callbacks);
        FillRow(root, row, 2, callbacks);
    }

    /// <summary>
    ///     A selected response's follow-up responses (today's cap of 12 per level and 8 levels deep: a row's item is
    ///     not virtualized inside), each a block named by its speaker and text, drawn inside the row's Details (R2);
    ///     their stored rows are there too. Null when it has none.
    /// </summary>
    public static StackPanel? BuildFollowUps(InfoDialogueNode sourceNode, Func<DialogueRecord, ResponseRow> rowOf,
        DialogueRowCallbacks callbacks)
    {
        ArgumentNullException.ThrowIfNull(sourceNode);
        ArgumentNullException.ThrowIfNull(rowOf);
        ArgumentNullException.ThrowIfNull(callbacks);
        var panel = new StackPanel { Spacing = 4 };
        AddFollowUps(panel, sourceNode, rowOf, callbacks, [sourceNode.Info.FormId], 0);
        if (panel.Children.Count == 0)
        {
            return null;
        }

        BandLines(panel);
        return panel;
    }

    /// <summary>
    ///     The follow-up responses whose stored rows Details lists, in the order BuildFollowUps draws them (the same
    ///     cap and depth), each with its speaker.
    /// </summary>
    public static List<InfoDialogueNode> FollowUpNodes(InfoDialogueNode sourceNode)
    {
        ArgumentNullException.ThrowIfNull(sourceNode);
        var nodes = new List<InfoDialogueNode>();
        CollectFollowUps(nodes, sourceNode, [sourceNode.Info.FormId], 0);
        return nodes;
    }

    /// <summary>
    ///     Resolves the prompt text for a player choice button and creates a styled button. Its goodbye mark and
    ///     speech challenge come from the flags the linked topic's responses store, read for <paramref name="game" />
    ///     (StoredInfoFlags); a Fallout choice's <paramref name="words" /> (FalloutDialoguePane.ChoiceWords) are drawn
    ///     after its text.
    /// </summary>
    public static Button CreatePlayerChoiceButton(
        TopicDialogueNode linkedTopic,
        InfoDialogueNode sourceInfo,
        HashSet<uint> visitedTopicFormIds,
        Action<TopicDialogueNode, string> onNavigate,
        BethesdaGame game,
        IStringCatalog strings,
        bool showEditorId = false,
        string? words = null)
    {
        var promptText = showEditorId
            ? DialogueViewerHelper.ResolveEditorIdDisplay(linkedTopic)
            : DialogueViewerHelper.ResolvePromptText(sourceInfo, linkedTopic);
        var challengeOutcome = DialogueMetadataBuilder.DetectChallengeOutcome(ref promptText);
        var speechInfo = linkedTopic.InfoChain.FirstOrDefault(i => StoredInfoFlags.For(i.Info, game).IsSpeechChallenge);
        var isGoodbyeTopic = linkedTopic.InfoChain.Count > 0 &&
                             linkedTopic.InfoChain.All(i => StoredInfoFlags.For(i.Info, game).IsGoodbye);

        return CreateStyledChoiceButton(
            promptText, linkedTopic, visitedTopicFormIds, onNavigate, strings,
            challengeOutcome, speechInfo?.Info.DifficultyName, isGoodbyeTopic, words);
    }

    /// <summary>
    ///     Creates a styled dialogue choice button (used for both player choices and unlocked topics): Body text in the
    ///     app's link color, underlined (its Click goes on: R2-4, no arrow; AppReplyTextStyle), the choice's words in
    ///     Caption, named by its display text and, for a Fallout choice, its <paramref name="words" /> too ("text,
    ///     words": FalloutDialoguePane.ChoiceName).
    /// </summary>
    public static Button CreateStyledChoiceButton(
        string displayText, TopicDialogueNode targetTopic,
        HashSet<uint> visitedTopicFormIds,
        Action<TopicDialogueNode, string> onNavigate,
        IStringCatalog strings,
        string? challengeOutcome = null, string? speechChallengeDifficulty = null,
        bool isGoodbyeTopic = false, string? words = null)
    {
        var isVisited = visitedTopicFormIds.Contains(targetTopic.TopicFormId);
        var hasNoInfo = targetTopic.InfoChain.Count == 0;
        var contentPanel = DialogueTreeRenderer.BuildChoiceContent(
            displayText, isVisited, strings, challengeOutcome, speechChallengeDifficulty, isGoodbyeTopic, hasNoInfo,
            words);

        var button = new Button
        {
            Content = contentPanel,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(8, 6, 8, 6),
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            BorderThickness = new Thickness(0)
        };
        AutomationProperties.SetName(button, FalloutDialoguePane.ChoiceName(displayText, words, strings));
        AutomationProperties.SetAutomationId(button, "Dialogue.Reply");

        button.Click += (_, _) => onNavigate(targetTopic, displayText);
        return button;
    }

    /// <summary>
    ///     Collects unlocked topics (AddedTopics) from a filtered info chain, deduplicating by FormID.
    /// </summary>
    public static Dictionary<uint, TopicDialogueNode> CollectUnlockedTopics(List<InfoDialogueNode> filteredInfoChain)
    {
        return DialogueViewerHelper.CollectUnlockedTopics(filteredInfoChain);
    }

    /// <summary>
    ///     The lead rows of a response's section of the stored rows in Details: the speaker with its link, and the
    ///     response its lines are stored in (Skyrim DNAM). The record's stored rows follow under their own heading.
    /// </summary>
    public static List<DialogueRecordDetailBuilder.DetailRow> MoreLeadRows(ResponseRow row, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(strings);
        var rows = new List<DialogueRecordDetailBuilder.DetailRow>
        {
            new(strings.GetString("Dialogue_Who_Speaker"), row.Speaker, row.SpeakerFormId)
        };
        if (row.SharedInfoFormId is { } shared)
        {
            rows.Add(new DialogueRecordDetailBuilder.DetailRow(strings.GetString("Dialogue_More_SharedInfo"),
                $"0x{shared:X8}", shared));
        }

        return rows;
    }

    private static void FillPhase0(Grid root, ResponseRow row, bool opened, DialogueRowCallbacks callbacks,
        RowFill fill)
    {
        root.Children.Clear();
        root.RowDefinitions.Clear();
        root.ColumnDefinitions.Clear();
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(callbacks.Columns.Number) });
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        // The trailing Auto column: the opened row's Play button, and the place kept for a later mark of the row.
        root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        root.RowSpacing = RowSpacing;
        root.Padding = new Thickness(0, RowPadding, 0, RowPadding);

        var first = NextRow(root);
        var number = DialogueTreeRenderer.Body(row.NumberText);
        number.Style = DialogueTreeRenderer.TextStyle("AppSecondaryBodyTextStyle");
        AutomationProperties.SetAccessibilityView(number, AccessibilityView.Raw);
        Place(root, number, first, 0);

        // A row with no speaker (Daggerfall's quest texts, for one) starts its text on the number's line, not under an
        // empty one (review update 141: the number on "the same line the dialog starts", to save height).
        var hasSpeaker = !string.IsNullOrWhiteSpace(row.Speaker);
        if (hasSpeaker)
        {
            Place(root, Speaker(row), first, 1);
        }

        // Children are added in the keyboard's order (S2): Play, then (phase 1) the topic buttons, then (phase 2) the
        // Details toggle; the text between them takes no focus.
        if (opened && callbacks.InfoOf(row.InfoFormId) is { } info && callbacks.Play?.Invoke(info) is { } play)
        {
            Place(root, play, first, 2);
        }

        AddLines(root, row, opened, textColumn: 1, firstRow: hasSpeaker ? null : first);
        if (opened)
        {
            AddRowBand(root, row, opened, fill);
            return;
        }

        if (row.Short is { } shortWhen)
        {
            Add(root, DialogueTreeRenderer.BuildShortWhen(shortWhen, "Dialogue.ShortWhen"), 1);
        }

        AddRowBand(root, row, opened, fill);
    }

    /// <summary>
    ///     The row's band (R2-3): its number's parity decides it (RowBandPlan.ByNumber, even numbers shaded), so
    ///     opening, closing or recycling a row changes no other row's shade. It lies beneath the rows phase 0 drew
    ///     (inserted at index 0, across every column, over the padding), in its own element's theme (BandBrushes); an
    ///     opened row's inner lines take their own. An opened row that draws nothing more keeps it to its bottom
    ///     (RowFill.CloseBand, N4).
    /// </summary>
    private static void AddRowBand(Grid root, ResponseRow row, bool opened, RowFill fill)
    {
        fill.OwnRows = root.RowDefinitions.Count;
        if (!RowBandPlan.ByNumber(row.Number, 0).Row)
        {
            return;
        }

        var band = new Border { IsHitTestVisible = false };
        ShapeRowBand(band, opened);
        BandBrushes.Paint(band);
        Grid.SetRowSpan(band, root.RowDefinitions.Count);
        Grid.SetColumnSpan(band, root.ColumnDefinitions.Count);
        root.Children.Insert(0, band);
        fill.Band = band;
    }

    /// <summary>
    ///     The row band's shape, the card's own: it reaches the card's left, right and top edges with the card's
    ///     rounded corners. A closed row's band also reaches the card's bottom; an opened row's stops half a line
    ///     space below its own line, square there, where its inner lines' bands go on.
    /// </summary>
    private static void ShapeRowBand(Border band, bool opened)
    {
        var top = CardInsetTop - RowPadding;
        band.Margin = new Thickness(-CardOutsetLeft, top, -CardOutsetRight, opened ? -RowSpacing / 2 : top);
        var corner = CardCornerRadius();
        band.CornerRadius = opened ? new CornerRadius(corner.TopLeft, corner.TopRight, 0, 0) : corner;
    }

    /// <summary>The card's corners: WinUI's ListViewItemCornerRadius, as DialogueResponseItemStyle draws it.</summary>
    private static CornerRadius CardCornerRadius() =>
        Application.Current?.Resources.TryGetValue("ListViewItemCornerRadius", out var value) == true &&
        value is CornerRadius radius
            ? radius
            : new CornerRadius(4);

    private static void FillPhase1(Grid root, ResponseRow row, DialogueRowCallbacks callbacks)
    {
        if (callbacks.SelectedBlocks(row) is { } blocks)
        {
            if (blocks is Panel panel)
            {
                // The blocks span every column, as the row's band does; their content keeps the text column.
                BandInnerLines(panel, row.Number, callbacks.Columns.Number);
                var line = NextRow(root);
                Place(root, panel, line, 0);
                Grid.SetColumnSpan(panel, root.ColumnDefinitions.Count);
                return;
            }

            Add(root, blocks, 1);
        }
    }

    /// <summary>
    ///     An opened row's inner lines (each topic button: its named and unlocked topics) alternate inside the row from
    ///     its own shade (RowBandPlan.ByNumber); a heading (the unlocked topics' label) is no line. Every child moves
    ///     <paramref name="inset" /> right (the panel spans the row's columns); every line is laid over its square band
    ///     (WrapLine). The replies and the end line of a response without choices are the Choices region's
    ///     (DialogueChoicesView), not the row's.
    /// </summary>
    private static void BandInnerLines(Panel blocks, int rowNumber, double inset)
    {
        var lines = new List<int>();
        for (var i = 0; i < blocks.Children.Count; i++)
        {
            if (IsInnerLine(blocks.Children[i]))
            {
                lines.Add(i);
            }
            else if (blocks.Children[i] is FrameworkElement heading)
            {
                heading.Margin = Inset(heading.Margin, inset);
            }
        }

        // Inside the card: each line's band reaches the card's left and right edges, as the row's own band does.
        var shades = RowBandPlan.ByNumber(rowNumber, lines.Count).Inner;
        var outset = new Thickness(-CardOutsetLeft, 0, -CardOutsetRight, 0);
        for (var k = 0; k < lines.Count; k++)
        {
            WrapLine(blocks, lines[k], shades[k], inset, outset);
        }
    }

    /// <summary>
    ///     A list of lines that run one under another outside a response row (the footer's unlocked topics and
    ///     loop-back list, the follow-ups in Details), banded by visible line from its first, unshaded; a heading
    ///     starts its section again (RowBandPlan.ByVisibleLine). Each line is laid over its square band (WrapLine).
    /// </summary>
    internal static void BandLines(Panel panel)
    {
        ArgumentNullException.ThrowIfNull(panel);
        var kinds = new List<BandLineKind>();
        var lines = new List<int>();
        for (var i = 0; i < panel.Children.Count; i++)
        {
            var isLine = IsInnerLine(panel.Children[i]) || IsFollowUp(panel.Children[i]);
            kinds.Add(isLine ? BandLineKind.Line : BandLineKind.Header);
            if (isLine)
            {
                lines.Add(i);
            }
        }

        var shades = RowBandPlan.ByVisibleLine(kinds);
        foreach (var index in lines)
        {
            WrapLine(panel, index, shades[index], 0, default);
        }
    }

    /// <summary>
    ///     Lays a line over a square band in its place: a Grid holding the band (stretched, beneath) and the line,
    ///     the line's top and bottom margins moved to the Grid (outside the band), its left one moved by
    ///     <paramref name="inset" /> (and a text by ReplyTextInset more, where the reply texts start). The band reaches
    ///     <paramref name="bandOutset" /> past the holder (the card's edges inside a response row). The button keeps
    ///     its template and its own Background.
    /// </summary>
    private static void WrapLine(Panel panel, int index, bool shaded, double inset, Thickness bandOutset)
    {
        if (panel.Children[index] is not FrameworkElement element)
        {
            return;
        }

        panel.Children.RemoveAt(index);
        var margin = element.Margin;
        var holder = new Grid { Margin = new Thickness(0, margin.Top, 0, margin.Bottom) };
        var band = new Border { IsHitTestVisible = false, Margin = bandOutset };
        if (shaded)
        {
            BandBrushes.Paint(band);
        }

        holder.Children.Add(band);
        var textInset = element is TextBlock ? ReplyTextInset : 0;
        element.Margin = new Thickness(margin.Left + inset + textInset, 0, margin.Right, 0);
        holder.Children.Add(element);
        panel.Children.Insert(index, holder);
    }

    private static Thickness Inset(Thickness margin, double inset) =>
        new(margin.Left + inset, margin.Top, margin.Right, margin.Bottom);

    /// <summary>A follow-up response's block in Details (FollowUpBlock): a line of the follow-ups' list.</summary>
    private static bool IsFollowUp(UIElement element) =>
        element is Grid grid && AutomationProperties.GetAutomationId(grid) == "Dialogue.FollowUp";

    /// <summary>A line of an opened row: a reply or topic button, a panel holding one, or the end line.</summary>
    private static bool IsInnerLine(UIElement element) => element switch
    {
        ButtonBase => true,
        Panel panel => panel.Children.Any(child => child is ButtonBase),
        TextBlock text => AutomationProperties.GetAutomationId(text) == "Dialogue.EndLine",
        _ => false
    };

    private static void FillPhase2(Grid root, ResponseRow row, DialogueRowCallbacks callbacks)
    {
        if (callbacks.Details(row) is { } details)
        {
            Add(root, details, 1);
        }
    }

    /// <summary>
    ///     What is said in <paramref name="textColumn" />. Collapsed: the parts as paragraphs of one TextBlock, cut
    ///     at three lines with an ellipsis (the row's name says the whole line). Opened: each part whole. A note in
    ///     place of missing text, and the subtitles note, in both. The emotion and flag words are in Details.
    /// </summary>
    private static void AddLines(Grid root, ResponseRow row, bool opened, int textColumn, int? firstRow = null)
    {
        // The first block goes on firstRow when one is given (a row with no speaker line), every later one below.
        var pending = firstRow;
        void Put(UIElement element)
        {
            if (pending is { } place)
            {
                Place(root, element, place, textColumn);
                pending = null;
                return;
            }

            Add(root, element, textColumn);
        }

        if (row.Parts.Count == 0)
        {
            var note = DialogueTreeRenderer.Body(row.TextNote ?? "");
            note.Style = DialogueTreeRenderer.TextStyle("AppSecondaryBodyTextStyle");
            Put(note);
        }
        else if (!opened)
        {
            var text = DialogueTreeRenderer.Body("");
            for (var i = 0; i < row.Parts.Count; i++)
            {
                if (i > 0)
                {
                    text.Inlines.Add(new LineBreak());
                }

                text.Inlines.Add(new Run { Text = row.Parts[i].Text });
            }

            text.MaxLines = CollapsedTextLines;
            text.TextTrimming = TextTrimming.CharacterEllipsis;
            Put(text);
        }
        else
        {
            foreach (var part in row.Parts)
            {
                Put(DialogueTreeRenderer.Body(part.Text));
            }
        }

        if (row.Parts.Count > 0 && row.TextNote is { } subtitles)
        {
            Put(DialogueTreeRenderer.Caption(subtitles));
        }
    }

    /// <summary>
    ///     The words Details opens with: the row's place in the file's order where the game has story order ("1st of 3
    ///     in the file.", its tooltip the order's provenance; DIALOGUE-STORY-ORDER B.2), each part's emotion words
    ///     (numbered when the response has two or more parts), the flag words, and "Same words as n"; null when there
    ///     are none.
    /// </summary>
    public static StackPanel? DetailsWords(ResponseRow row, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(strings);
        var panel = new StackPanel { Spacing = 2 };
        if (row.TestOrderText is { } testOrder)
        {
            var line = DialogueTreeRenderer.Caption(testOrder);
            AutomationProperties.SetAutomationId(line, "Dialogue.TestOrder");
            if (row.TestOrderTip is { } tip)
            {
                ToolTipService.SetToolTip(line, tip);
                AutomationProperties.SetHelpText(line, tip);
            }

            panel.Children.Add(line);
        }

        for (var i = 0; i < row.Parts.Count; i++)
        {
            if (row.Parts[i].EmotionWords is not { } emotion)
            {
                continue;
            }

            panel.Children.Add(DialogueTreeRenderer.Caption(row.Parts.Count > 1
                ? strings.Format("Dialogue_Copy_Numbered", (i + 1).ToString(strings.Culture), emotion)
                : emotion));
        }

        if (row.FlagWords.Count > 0)
        {
            panel.Children.Add(DialogueTreeRenderer.Caption(RowAccessibleName.Columns([.. row.FlagWords])));
        }

        if (row.SameWordsAsText is { } same)
        {
            panel.Children.Add(DialogueTreeRenderer.Caption(strings.Format("Dialogue_SameWordsAs", same)));
        }

        return panel.Children.Count == 0 ? null : panel;
    }

    private static TextBlock Speaker(ResponseRow row)
    {
        return new TextBlock
        {
            Text = row.Speaker,
            Style = DialogueTreeRenderer.TextStyle("BodyStrongTextBlockStyle"),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    /// <summary>
    ///     One follow-up as a block inside Details: its speaker, its lines whole with their words, its When lines;
    ///     named by its speaker and its text. Its stored rows are further down in the same Details.
    /// </summary>
    private static Grid FollowUpBlock(ResponseRow row, DialogueRowCallbacks callbacks)
    {
        var s = callbacks.Strings;
        var block = new Grid { RowSpacing = 4 };
        block.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (!string.IsNullOrWhiteSpace(row.Speaker))
        {
            Add(block, Speaker(row), 0);
        }
        AddLines(block, row, opened: true, textColumn: 0);
        if (DetailsWords(row, s) is { } words)
        {
            Add(block, words, 0);
        }

        if (DialogueTreeRenderer.BuildWhenLines(row.When.Lines, callbacks.Navigate, s, "Dialogue.ConditionLines",
                label: true) is { } when)
        {
            Add(block, when, 0);
        }

        AutomationProperties.SetName(block, RowAccessibleName.Columns(row.Speaker, row.LineText));
        AutomationProperties.SetAutomationId(block, "Dialogue.FollowUp");
        return block;
    }

    private static void AddFollowUps(StackPanel panel, InfoDialogueNode sourceNode,
        Func<DialogueRecord, ResponseRow> rowOf, DialogueRowCallbacks callbacks, HashSet<uint> visited, int depth)
    {
        if (depth >= MaxFollowUpDisplayDepth || sourceNode.FollowUpInfos.Count == 0)
        {
            return;
        }

        var followUps = sourceNode.FollowUpInfos
            .Where(f => !visited.Contains(f.Info.FormId))
            .Take(MaxDisplayedFollowUps + 1)
            .ToList();
        if (followUps.Count == 0)
        {
            return;
        }

        var s = callbacks.Strings;
        var truncated = followUps.Count > MaxDisplayedFollowUps;
        var shown = truncated ? followUps.Take(MaxDisplayedFollowUps).ToList() : followUps;
        panel.Children.Add(DialogueTreeRenderer.CreateSecondaryLabel(
            s.GetString(shown.Count == 1 ? "Dialogue_FollowUp_One" : "Dialogue_FollowUp_Many"),
            new Thickness(0, 6, 0, 2)));
        foreach (var followUp in shown)
        {
            visited.Add(followUp.Info.FormId);
            panel.Children.Add(FollowUpBlock(rowOf(followUp.Info), callbacks));
            AddFollowUps(panel, followUp, rowOf, callbacks, visited, depth + 1);
        }

        if (truncated)
        {
            panel.Children.Add(DialogueTreeRenderer.CreateSecondaryLabel(
                s.Format("Dialogue_FollowUp_ShowingOf", MaxDisplayedFollowUps.ToString(s.Culture),
                    sourceNode.FollowUpInfos.Count.ToString(s.Culture)),
                new Thickness(0, 2, 0, 0)));
        }
    }

    private static void CollectFollowUps(List<InfoDialogueNode> nodes, InfoDialogueNode sourceNode,
        HashSet<uint> visited, int depth)
    {
        if (depth >= MaxFollowUpDisplayDepth)
        {
            return;
        }

        foreach (var followUp in sourceNode.FollowUpInfos
                     .Where(f => !visited.Contains(f.Info.FormId))
                     .Take(MaxDisplayedFollowUps)
                     .ToList())
        {
            visited.Add(followUp.Info.FormId);
            nodes.Add(followUp);
            CollectFollowUps(nodes, followUp, visited, depth + 1);
        }
    }

    /// <summary>Whether a row's root holds an opened row in its current fill (the timing line's count).</summary>
    public static bool IsOpenedFill(Grid root)
    {
        ArgumentNullException.ThrowIfNull(root);
        return root.Tag is RowFill { Opened: true };
    }

    /// <summary>
    ///     A root's fill (its stamp: a new object per fill, so a fill is told from an earlier one of the same row by
    ///     reference): its row, whether the row was opened when the fill began, and the phases drawn.
    /// </summary>
    private sealed class RowFill(ResponseRow row, bool opened)
    {
        private int _drawn = 1;

        internal ResponseRow Row { get; } = row;

        internal bool Opened { get; } = opened;

        /// <summary>The rows phase 0 drew (the row's own line); its band, when the row is shaded.</summary>
        internal int OwnRows { get; set; }

        internal Border? Band { get; set; }

        /// <summary>
        ///     After the last phase: an opened row that drew nothing below its own line keeps its band to its bottom
        ///     (the padding included), as a collapsed row's does (N4).
        /// </summary>
        internal void CloseBand(Grid root)
        {
            if (Band is { } band && root.RowDefinitions.Count == OwnRows)
            {
                ShapeRowBand(band, opened: false);
            }
        }

        /// <summary>Marks a phase drawn; false when it was drawn already in this fill.</summary>
        internal bool TryDraw(int phase)
        {
            var bit = 1 << phase;
            if ((_drawn & bit) != 0)
            {
                return false;
            }

            _drawn |= bit;
            return true;
        }
    }

    private static int NextRow(Grid root)
    {
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        return root.RowDefinitions.Count - 1;
    }

    private static void Add(Grid root, UIElement element, int column)
    {
        Place(root, element, NextRow(root), column);
    }

    private static void Place(Grid root, UIElement element, int row, int column)
    {
        Grid.SetRow((FrameworkElement)element, row);
        Grid.SetColumn((FrameworkElement)element, column);
        root.Children.Add(element);
    }
}
