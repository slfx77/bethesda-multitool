using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool;

/// <summary>
///     The Dialogue tab's Choices region: one row per choice in the game's order, the end text of a response that
///     offers none, collapsed when there is neither; its list's height follows ChoicesMaxHeight.
///     <para>
///         The rows are made as DialogueFooterListView makes a footer list's: no selection, ItemClick, a Grid filled
///         in code per realized container, banded by its place in the list (RowBandPlan.IsShadedOrdinal, the first
///         unshaded), holding the choice's button out of the Tab order (AutomationId "Dialogue.Reply", the looks' id).
///         So Tab enters the list once, the arrows move in it, Enter or Space picks the focused row (ItemClick), and a
///         pointer click or a UI Automation Invoke on the button picks the same choice. A row is named by its
///         DialogueChoice's ToString, its button by FalloutDialoguePane.ChoiceName; the button draws no mark (no
///         Visited, No INFO or ends word: no game's menu reads one).
///     </para>
/// </summary>
internal sealed class DialogueChoicesView
{
    private readonly FrameworkElement _card;
    private readonly StackPanel _panel;
    private readonly ListView _list;
    private readonly TextBlock _endText;
    private readonly Func<IStringCatalog> _strings;
    private readonly Func<double> _textScale;
    private readonly Action<DialogueChoice> _pick;
    private readonly Action _focusElsewhere;

    /// <summary>The choices the list holds (its ItemsSource), in the game's order.</summary>
    private List<DialogueChoice> _rows = [];

    /// <summary>Whether the next shown list takes the focus (FocusOnShow).</summary>
    private bool _focusAsked;

    /// <summary>The topic of the choice taken from the stop shown, which the asked focus lands on, or null.</summary>
    private uint? _focusTaken;

    /// <summary>Whether a Show waits for the list's next layout (one handler at a time).</summary>
    private bool _layoutAwaited;

    /// <summary>
    ///     Makes the region's view over its named elements and subscribes it: the list's ContainerContentChanging
    ///     (each realized row filled) and ItemClick (a pick), and the card's SizeChanged (the list's height bound).
    /// </summary>
    /// <param name="card">The conversation card, whose height bounds the list (ChoicesMaxHeight).</param>
    /// <param name="panel">The region (Dialogue.Choices), collapsed when it shows nothing.</param>
    /// <param name="list">The choices list (Dialogue.ChoicesList).</param>
    /// <param name="endText">The end text of a response that offers no choice (Dialogue.ChoicesEnd).</param>
    /// <param name="strings">The display strings, read when a row is filled.</param>
    /// <param name="textScale">The system's text scale factor, read when the height bound is set.</param>
    /// <param name="pick">What a pick does: the step the choice opens.</param>
    /// <param name="focusElsewhere">
    ///     Where an asked focus goes when the stop shown offers no choice (the response list): without it the
    ///     focused row of the stop before goes away and WinUI moves the focus out of the card.
    /// </param>
    internal DialogueChoicesView(FrameworkElement card, StackPanel panel, ListView list, TextBlock endText,
        Func<IStringCatalog> strings, Func<double> textScale, Action<DialogueChoice> pick, Action focusElsewhere)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(panel);
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(endText);
        ArgumentNullException.ThrowIfNull(strings);
        ArgumentNullException.ThrowIfNull(textScale);
        ArgumentNullException.ThrowIfNull(pick);
        ArgumentNullException.ThrowIfNull(focusElsewhere);
        _card = card;
        _panel = panel;
        _list = list;
        _endText = endText;
        _strings = strings;
        _textScale = textScale;
        _pick = pick;
        _focusElsewhere = focusElsewhere;
        list.ContainerContentChanging += (_, args) => FillRow(args);
        list.ItemClick += (_, args) =>
        {
            if (args.ClickedItem is DialogueChoice choice)
            {
                _pick(choice);
            }
        };
        card.SizeChanged += (_, _) => ApplyMaxHeight();
    }

    /// <summary>
    ///     Shows choices; Empty collapses the panel and hands a focus asked for to the fallback; otherwise the focus
    ///     asked for is applied after the next layout.
    /// </summary>
    /// <param name="choices">The region for the step shown (DialogueChoices.For).</param>
    internal void Show(DialogueChoiceList choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        if (choices.IsEmpty)
        {
            var asked = _focusAsked;
            Clear();
            if (asked)
            {
                _focusElsewhere();
            }

            return;
        }

        _rows = [.. choices.Choices];
        _list.ItemsSource = _rows.Count > 0 ? _rows : null;
        _list.Visibility = _rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        ShowEndText(choices.EndText);
        _panel.Visibility = Visibility.Visible;
        ApplyMaxHeight();
        AwaitLayout();
    }

    /// <summary>Asks the next Show to focus the row DialogueChoices.FocusRow gives for taken.</summary>
    /// <param name="taken">The topic of the choice taken from the stop shown (DialogueTrail.Taken), or null.</param>
    internal void FocusOnShow(uint? taken)
    {
        _focusAsked = true;
        _focusTaken = taken;
    }

    /// <summary>Empties and collapses the region; a focus asked for is dropped.</summary>
    internal void Clear()
    {
        _focusAsked = false;
        _rows = [];
        _list.ItemsSource = null;
        ShowEndText(null);
        _panel.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    ///     The end text, or none: a polite live region, announced when a new text is shown (the step's end said once).
    /// </summary>
    private void ShowEndText(string? text)
    {
        var announce = text is not null && !string.Equals(_endText.Text, text, StringComparison.Ordinal);
        RuntimeLocalization.SetRaw(_endText, TextBlock.TextProperty, text ?? "");
        _endText.Visibility = text is null ? Visibility.Collapsed : Visibility.Visible;
        if (announce)
        {
            FrameworkElementAutomationPeer.CreatePeerForElement(_endText)
                .RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }

    /// <summary>The list's height bound from the card's height (none is set before the card is laid out).</summary>
    private void ApplyMaxHeight()
    {
        if (_card.ActualHeight > 0)
        {
            _list.MaxHeight = DialoguePaneLayout.ChoicesMaxHeight(_card.ActualHeight, _textScale());
        }
    }

    /// <summary>
    ///     Waits for the list's next layout, after which its rows are realized: a focus asked for before then (also
    ///     one asked right after this Show) lands on its row. No scroll or focus on rows not yet realized.
    /// </summary>
    private void AwaitLayout()
    {
        if (_layoutAwaited)
        {
            return;
        }

        _layoutAwaited = true;
        _list.LayoutUpdated += List_LayoutUpdated;
    }

    /// <summary>
    ///     The list's layout after a Show: a focus asked for lands on the row DialogueChoices.FocusRow gives (the
    ///     choice taken from the stop, else the first), scrolled into view; the fallback when the list holds no
    ///     choice (an end text alone).
    /// </summary>
    private void List_LayoutUpdated(object? sender, object e)
    {
        _list.LayoutUpdated -= List_LayoutUpdated;
        _layoutAwaited = false;
        if (!_focusAsked)
        {
            return;
        }

        _focusAsked = false;
        var row = DialogueChoices.FocusRow(_rows, _focusTaken);
        if (row < 0)
        {
            _focusElsewhere();
            return;
        }

        _list.ScrollIntoView(_rows[row]);
        if (_list.ContainerFromIndex(row) is ListViewItem item)
        {
            item.Focus(FocusState.Programmatic);
        }
        else
        {
            _list.Focus(FocusState.Programmatic);
        }
    }

    /// <summary>
    ///     One realized row: its band, then its choice button (out of the Tab order: the row itself takes the focus).
    ///     A recycled container is cleared.
    /// </summary>
    private void FillRow(ContainerContentChangingEventArgs args)
    {
        if (args.ItemContainer.ContentTemplateRoot is not Grid root)
        {
            return;
        }

        root.Children.Clear();
        if (args.InRecycleQueue || args.Item is not DialogueChoice choice)
        {
            return;
        }

        args.ItemContainer.Margin = args.ItemIndex < _rows.Count - 1
            ? new Thickness(0, 0, 0, DialoguePaneLayout.ChoiceGap) : default;
        if (RowBandPlan.IsShadedOrdinal(args.ItemIndex))
        {
            var band = new Border { IsHitTestVisible = false };
            BandBrushes.Paint(band);
            root.Children.Add(band);
        }

        var button = ChoiceButton(choice);
        button.IsTabStop = false;
        root.Children.Add(button);
    }

    /// <summary>
    ///     A choice's button: the content a reply button shows (DialogueTreeRenderer.BuildChoiceContent: the challenge
    ///     outcome, the speech check, the text in AppReplyTextStyle, a classic choice's words) with no mark, named by
    ///     its text and words; its Click picks the choice.
    /// </summary>
    private Button ChoiceButton(DialogueChoice choice)
    {
        var strings = _strings();
        var button = new Button
        {
            Style = (Style)Application.Current.Resources["ExploreDialogueChoiceStyle"],
            Content = DialogueTreeRenderer.BuildChoiceContent(choice.Text, isVisited: false, strings,
                choice.Outcome, choice.SpeechDifficulty, words: choice.Words),
            VerticalAlignment = VerticalAlignment.Stretch,
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent)
        };
        AutomationProperties.SetName(button, FalloutDialoguePane.ChoiceName(choice.Text, choice.Words, strings));
        AutomationProperties.SetAutomationId(button, "Dialogue.Reply");
        button.Click += (_, _) => _pick(choice);
        return button;
    }
}
