using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Core.Ui;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool;

/// <summary>
///     Draws a <see cref="QuestSummary" /> (QuestSummaryBuilder decides every text and order; this class only lays
///     them out): the facts line, then one virtualized list. A section header is BodyStrong with its count in a fixed
///     right column and is a Level 3 heading; a stage's first row is a Level 4 heading. A row shows its number in a
///     48 px column, then the entry's label, its text (secondary when it says nothing is stored), its When lines with
///     record names as links, What it does with the note that it is read from the script's text, and the flag words
///     with xEdit's note. Type ramp styles and theme brushes only; no text is selectable. Rows are banded by
///     visible line (QuestViewBands, R2-3) on the item containers, the facts too; each section's first line unshaded.
///     The notes of our sentences are said once per section, by one Info button on its header (QuestSectionNotes,
///     R2-4), and a fact's note by an Info button beside it: each a button, so the keyboard reaches it; no row
///     repeats an Info icon.
/// </summary>
public sealed partial class QuestSummaryView : UserControl
{
    /// <summary>The Info glyph (Segoe Fluent Icons) of a section's or a fact's Info button.</summary>
    private const string InfoGlyph = "\uE946";

    private IStringCatalog? _strings;
    private QuestSummary? _summary;
    private bool[] _bands = [];
    private string?[] _sectionNotes = [];

    public QuestSummaryView()
    {
        InitializeComponent();
        ActualThemeChanged += OnActualThemeChanged;
    }

    /// <summary>A record name in the view was clicked: its Form ID (a speaker, the script, a condition).</summary>
    internal event EventHandler<uint>? RecordLinkInvoked;

    /// <summary>The dialogue row's link was clicked: the quest's Form ID.</summary>
    internal event EventHandler<uint>? OpenInDialogueRequested;

    /// <summary>Shows a quest's view; the rows are drawn as the list realizes them.</summary>
    /// <param name="summary">The quest's view.</param>
    /// <param name="strings">The display language, for the words the view adds (labels and notes).</param>
    internal void Show(QuestSummary summary, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(summary);
        ArgumentNullException.ThrowIfNull(strings);
        _strings = strings;
        _summary = summary;
        _bands = QuestViewBands.For(summary.Rows);
        _sectionNotes = QuestSectionNotes.For(summary.Rows, strings);
        BuildFacts(summary.Facts, strings);
        QuestSummaryList.ItemsSource = summary.Rows;
    }

    /// <summary>Drops the shown quest.</summary>
    internal void Clear()
    {
        _summary = null;
        _bands = [];
        _sectionNotes = [];
        QuestSummaryList.ItemsSource = null;
        QuestFactsGrid.Children.Clear();
        QuestFactsGrid.RowDefinitions.Clear();
        QuestFactsGrid.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    ///     A theme or High Contrast switch: the rows and facts are drawn again, so the brushes read in code follow it.
    /// </summary>
    private void OnActualThemeChanged(FrameworkElement sender, object args)
    {
        if (_summary is { } summary && _strings is { } strings)
        {
            QuestSummaryList.ItemsSource = null;
            Show(summary, strings);
        }
    }

    private static Style TextStyle(string key) => (Style)Application.Current.Resources[key];

    private static Brush ThemeBrush(string key) => (Brush)Application.Current.Resources[key];

    private static TextBlock Text(string text, string style, string? brush = null)
    {
        var block = new TextBlock
        {
            Text = text,
            Style = TextStyle(style),
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = false
        };
        if (brush is not null)
        {
            block.Foreground = ThemeBrush(brush);
        }

        return block;
    }

    /// <summary>An empty TextBlock of a ramp style, for Runs and Hyperlinks; wrapping, not selectable.</summary>
    private static TextBlock Inlines(string style) => new()
    {
        Style = TextStyle(style),
        TextWrapping = TextWrapping.Wrap,
        IsTextSelectionEnabled = false
    };

    /// <summary>
    ///     An Info button (R2-4), as the Dialogue header's DialogueOrderInfo: WinUI's SubtleButtonStyle around the Info
    ///     glyph (12 epx, secondary, raw), a pointer target of at least 24 by 24 epx (WCAG 2.2 2.5.8), its note as
    ///     tooltip and help text, named <paramref name="name" /> ("About Stages"), so the keyboard can reach it and a
    ///     screen reader says the name, then the note once.
    /// </summary>
    private static Button InfoButton(string note, string name, string automationId)
    {
        var icon = new FontIcon
        {
            Glyph = InfoGlyph,
            FontSize = 12,
            Foreground = ThemeBrush("TextFillColorSecondaryBrush")
        };
        AutomationProperties.SetAccessibilityView(icon, AccessibilityView.Raw);
        var button = new Button
        {
            Content = icon,
            Style = TextStyle("SubtleButtonStyle"),
            Padding = new Thickness(4, 2, 4, 2),
            MinWidth = 24,
            MinHeight = 24,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        ToolTipService.SetToolTip(button, note);
        AutomationProperties.SetName(button, name);
        AutomationProperties.SetHelpText(button, note);
        AutomationProperties.SetAutomationId(button, automationId);
        return button;
    }

    /// <summary>
    ///     One row per fact in the facts grid: the label (Body secondary) and, beside it, the value (wrapping, the
    ///     script a link) and, for a fact with a note, an Info button of its note. The facts run one under
    ///     another: banded by visible line from the first, unshaded (R2-3), a square band across both columns.
    /// </summary>
    private void BuildFacts(IReadOnlyList<QuestFact> facts, IStringCatalog strings)
    {
        QuestFactsGrid.Children.Clear();
        QuestFactsGrid.RowDefinitions.Clear();
        for (var i = 0; i < facts.Count; i++)
        {
            var fact = facts[i];
            QuestFactsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var label = Text(fact.Label, "BodyTextBlockStyle", "TextFillColorSecondaryBrush");
            Grid.SetRow(label, i);
            QuestFactsGrid.Children.Add(label);
            var value = new Grid { ColumnSpacing = 6 };
            value.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            value.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            if (fact.Value is { } text)
            {
                var valueBlock = Inlines("BodyTextBlockStyle");
                AddText(valueBlock, text, fact.LinkFormId);
                value.Children.Add(valueBlock);
            }

            if (fact.Note is { } note)
            {
                var info = InfoButton(note, strings.Format("Quest_InfoName", fact.Label), "Records.QuestFactInfo");
                Grid.SetColumn(info, fact.Value is null ? 0 : 1);
                value.Children.Add(info);
                ToolTipService.SetToolTip(label, note);
                AutomationProperties.SetHelpText(label, note);
            }

            Grid.SetRow(value, i);
            Grid.SetColumn(value, 1);
            QuestFactsGrid.Children.Add(value);
            if (RowBandPlan.IsShadedOrdinal(i))
            {
                var band = new Border { IsHitTestVisible = false };
                BandBrushes.Paint(band);
                Grid.SetRow(band, i);
                Grid.SetColumnSpan(band, 2);
                QuestFactsGrid.Children.Insert(0, band);
            }
        }

        QuestFactsGrid.Visibility = facts.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Text or, with a Form ID, a Hyperlink that raises RecordLinkInvoked.</summary>
    private void AddText(TextBlock block, string text, uint? formId)
    {
        if (formId is not { } id)
        {
            block.Inlines.Add(new Run { Text = text });
            return;
        }

        var link = new Hyperlink();
        link.Inlines.Add(new Run { Text = text });
        link.Click += (_, _) => RecordLinkInvoked?.Invoke(this, id);
        block.Inlines.Add(link);
    }

    /// <summary>
    ///     Fills a realized row (containers are recycled, so the root is cleared and the band taken off first) and
    ///     sets its heading level: Level 3 for a section header, Level 4 for a stage's first row, none otherwise. The
    ///     item template (QuestSummaryView.xaml) holds the band, then the row's root over it.
    /// </summary>
    private void QuestSummaryList_ContainerContentChanging(ListViewBase sender,
        ContainerContentChangingEventArgs args)
    {
        if (args.ItemContainer?.ContentTemplateRoot is not Grid item || item.Children.Count != 2 ||
            item.Children[0] is not Border band || item.Children[1] is not Grid root)
        {
            return;
        }

        root.Children.Clear();
        band.ClearValue(Border.BackgroundProperty);
        if (args.InRecycleQueue || args.Item is not QuestViewRow row || _strings is not { } strings)
        {
            AutomationProperties.SetHeadingLevel(args.ItemContainer, AutomationHeadingLevel.None);
            AutomationProperties.SetHelpText(args.ItemContainer, string.Empty);
            args.Handled = true;
            return;
        }

        // The row's notes reach keyboard and screen-reader users on the item itself (its tooltips need a pointer).
        AutomationProperties.SetHelpText(args.ItemContainer, Notes(row, strings));

        var level = row switch
        {
            { Kind: QuestViewRowKind.SectionHeader } => AutomationHeadingLevel.Level3,
            { StartsStage: true } => AutomationHeadingLevel.Level4,
            _ => AutomationHeadingLevel.None
        };
        AutomationProperties.SetHeadingLevel(args.ItemContainer, level);
        if (args.ItemIndex >= 0 && args.ItemIndex < _bands.Length && _bands[args.ItemIndex])
        {
            // The band behind the row across the whole item (S1: the item has no padding, the row's root takes it),
            // by the row's index in the shown quest's plan and in the band's own theme; it is taken off above on every
            // fill, and a theme change shows the quest again (OnActualThemeChanged), which fills every row anew. Not
            // the item container's Background: the default item template binds none to its ListViewItemPresenter,
            // and a band set there did not show in the window (November 20, 2026).
            band.Background = BandBrushes.For(band);
        }

        var sectionNote = args.ItemIndex >= 0 && args.ItemIndex < _sectionNotes.Length
            ? _sectionNotes[args.ItemIndex]
            : null;
        root.Children.Add(row.Kind switch
        {
            QuestViewRowKind.SectionHeader => Header(row, sectionNote, strings),
            QuestViewRowKind.Speakers => Labeled(row, Speakers(row), strings.GetString("Quest_SpeakersNote")),
            QuestViewRowKind.Dialogue => Labeled(row, Dialogue(row, strings), null),
            _ => Numbered(row, strings)
        });
        args.Handled = true;
    }

    /// <summary>The notes of a row's sentences that are ours, joined by a space; empty for none.</summary>
    private static string Notes(QuestViewRow row, IStringCatalog strings)
    {
        var notes = new List<string>();
        if (row.WhatItDoesText is not null)
        {
            notes.Add(strings.GetString("Quest_ScriptNote"));
        }

        if (row.Flags.Any(flag => flag.IsXEditLabel))
        {
            notes.Add(strings.GetString("Quest_XEditLabelNote"));
        }

        if (row.Kind == QuestViewRowKind.Speakers)
        {
            notes.Add(strings.GetString("Quest_SpeakersNote"));
        }

        return string.Join(" ", notes);
    }

    /// <summary>
    ///     "Stages" in BodyStrong, then the section's one Info button when its rows hold sentences of ours
    ///     (<paramref name="note" />, QuestSectionNotes), with its count in a fixed 56 px right column (digits only,
    ///     raw).
    /// </summary>
    private static Grid Header(QuestViewRow row, string? note, IStringCatalog strings)
    {
        var grid = new Grid { Padding = new Thickness(0, 12, 0, 4) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(56) });
        var title = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        title.Children.Add(Text(row.NameLead, "BodyStrongTextBlockStyle"));
        if (note is not null)
        {
            title.Children.Add(InfoButton(note, strings.Format("Quest_InfoName", row.NameLead),
                "Records.QuestSectionInfo"));
        }

        grid.Children.Add(title);
        if (row.CountText is { } count)
        {
            var number = Text(count, "CaptionTextBlockStyle", "TextFillColorSecondaryBrush");
            number.HorizontalAlignment = HorizontalAlignment.Right;
            number.VerticalAlignment = VerticalAlignment.Center;
            number.Margin = new Thickness(0, 0, 12, 0);
            AutomationProperties.SetAccessibilityView(number, AccessibilityView.Raw);
            Grid.SetColumn(number, 1);
            grid.Children.Add(number);
        }

        return grid;
    }

    /// <summary>
    ///     A stage entry or an objective: the number column (48 px); for a stage with several entries the entry's
    ///     label in a column of its own (72 px) beside the text, as the design's second drawing (4.4); then the text
    ///     with the When lines, What it does and the flags under it.
    /// </summary>
    private Grid Numbered(QuestViewRow row, IStringCatalog strings)
    {
        var grid = new Grid { Padding = new Thickness(0, 6, 0, 6) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) });
        if (row.EntryLabel is not null)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(72) });
        }

        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        if (row.Number is { } number)
        {
            var numberBlock = Text(number, "BodyTextBlockStyle", "TextFillColorSecondaryBrush");
            AutomationProperties.SetAccessibilityView(numberBlock, AccessibilityView.Raw);
            grid.Children.Add(numberBlock);
        }

        var body = new StackPanel { Spacing = 4 };
        if (row.EntryLabel is { } entry)
        {
            var label = Text(entry, "BodyTextBlockStyle", "TextFillColorSecondaryBrush");
            label.TextWrapping = TextWrapping.NoWrap;
            Grid.SetColumn(label, 1);
            grid.Children.Add(label);
        }

        if (row.Text is { } text)
        {
            body.Children.Add(row.TextIsPlaceholder
                ? Text(text, "BodyTextBlockStyle", "TextFillColorSecondaryBrush")
                : Text(text, "BodyTextBlockStyle"));
        }

        if (row.When.Count > 0)
        {
            body.Children.Add(When(row.When, strings));
        }

        if (row.WhatItDoesText is { } whatItDoes)
        {
            body.Children.Add(Noted(whatItDoes, strings.GetString("Quest_ScriptNote")));
        }

        if (row.FlagText is { } flags)
        {
            body.Children.Add(row.Flags.Any(flag => flag.IsXEditLabel)
                ? Noted(flags, strings.GetString("Quest_XEditLabelNote"))
                : Text(flags, "CaptionTextBlockStyle", "TextFillColorSecondaryBrush"));
        }

        Grid.SetColumn(body, row.EntryLabel is null ? 1 : 2);
        grid.Children.Add(body);
        return grid;
    }

    /// <summary>"When" in Caption secondary, then a Caption line per condition group, names as links.</summary>
    private Grid When(IReadOnlyList<ConditionLine> lines, IStringCatalog strings)
    {
        var grid = new Grid { ColumnSpacing = 8 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var label = Text(strings.GetString("Quest_When"), "CaptionTextBlockStyle", "TextFillColorSecondaryBrush");
        AutomationProperties.SetAccessibilityView(label, AccessibilityView.Raw);
        grid.Children.Add(label);
        var list = new StackPanel { Spacing = 2 };
        foreach (var line in lines)
        {
            var block = Inlines("CaptionTextBlockStyle");
            foreach (var part in line.Parts)
            {
                if (part.FormId is { } formId)
                {
                    AddText(block, part.Text, formId);
                }
                else
                {
                    var run = new Run { Text = part.Text };
                    if (part.Raw)
                    {
                        // Script terms take the app's one code face (App.xaml AppCodeFontFamily; R2-1).
                        run.FontFamily = CodeBlockView.CodeFontFamily;
                    }

                    block.Inlines.Add(run);
                }
            }

            AutomationProperties.SetName(block, line.Text);
            list.Children.Add(block);
        }

        Grid.SetColumn(list, 1);
        grid.Children.Add(list);
        return grid;
    }

    /// <summary>
    ///     A Caption sentence that is ours; the note is its tooltip and help text. No Info icon (R2-4): the section's
    ///     header carries the one Info button.
    /// </summary>
    private static TextBlock Noted(string text, string note)
    {
        var block = Text(text, "CaptionTextBlockStyle", "TextFillColorSecondaryBrush");
        AutomationProperties.SetHelpText(block, note);
        ToolTipService.SetToolTip(block, note);
        return block;
    }

    /// <summary>The speakers and dialogue rows: the label (Body secondary) in 200 px, then the value.</summary>
    private static Grid Labeled(QuestViewRow row, FrameworkElement value, string? note)
    {
        var grid = new Grid { Padding = new Thickness(0, 8, 0, 8), ColumnSpacing = 12 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(200) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var label = Text(row.NameLead, "BodyTextBlockStyle", "TextFillColorSecondaryBrush");
        if (note is not null)
        {
            ToolTipService.SetToolTip(label, note);
            AutomationProperties.SetHelpText(label, note);
        }

        grid.Children.Add(label);
        Grid.SetColumn(value, 1);
        grid.Children.Add(value);
        return grid;
    }

    /// <summary>The speakers' names, each a link, separated as the row's text separates them.</summary>
    private TextBlock Speakers(QuestViewRow row)
    {
        var block = Inlines("BodyTextBlockStyle");
        for (var i = 0; i < row.Speakers.Count; i++)
        {
            if (i > 0)
            {
                block.Inlines.Add(new Run { Text = ", " });
            }

            AddText(block, row.Speakers[i].Name, row.Speakers[i].FormId);
        }

        return block;
    }

    /// <summary>The topic count, then "Open in the Dialogue tab" (a HyperlinkButton named by its text).</summary>
    private StackPanel Dialogue(QuestViewRow row, IStringCatalog strings)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        if (row.Text is { } count)
        {
            var countBlock = Text(count, "BodyTextBlockStyle");
            countBlock.VerticalAlignment = VerticalAlignment.Center;
            panel.Children.Add(countBlock);
        }

        if (row.QuestFormId is { } quest)
        {
            var open = new HyperlinkButton { Content = strings.GetString("Quest_OpenInDialogue") };
            AutomationProperties.SetAutomationId(open, "Records.QuestOpenInDialogue");
            open.Click += (_, _) => OpenInDialogueRequested?.Invoke(this, quest);
            panel.Children.Add(open);
        }

        return panel;
    }
}
