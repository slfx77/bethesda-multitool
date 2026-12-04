using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Presentation;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool;

/// <summary>The XAML parts of the Data pane's record detail column that the quest page uses.</summary>
/// <param name="Selector">The Quest | Fields switch.</param>
/// <param name="QuestItem">The switch's Quest item.</param>
/// <param name="FieldsItem">The switch's Fields item.</param>
/// <param name="FieldsHost">The record's property list.</param>
/// <param name="PageSlot">The content slot the quest page goes in.</param>
internal sealed record QuestRecordParts(SelectorBar Selector, SelectorBarItem QuestItem, SelectorBarItem FieldsItem,
    FrameworkElement FieldsHost, ContentControl PageSlot);

/// <summary>What the Quest view of a QUST record needs from its pane.</summary>
/// <param name="Build">
///     The view of a record node's data, or null when the record gets none (another record type, another game, a quest
///     whose record holds no stage entry and no objective).
/// </param>
/// <param name="Strings">The display language.</param>
/// <param name="OpenInDialogue">Opens a quest's topics in the Dialogue tab, recording the way back.</param>
/// <param name="OpenDaggerfallConversation">Opens the current DQST record’s admitted entry step.</param>
internal sealed record QuestSummaryRoutes(Func<object?, QuestSummary?> Build, Func<IStringCatalog> Strings,
    Action<uint> OpenInDialogue, Action<GenericEsmRecord> OpenDaggerfallConversation);

/// <summary>
///     Explore &gt; Data &gt; Records' Quest | Fields switch for a Daggerfall quest record (DQST): Quest shows the
///     quest page, prepared from the record's quest leaf in Explore's source (<see cref="DaggerfallQuestPageHost" />);
///     Fields shows the record's property list. A QUST record of Oblivion, Fallout 3 or New Vegas gets the same
///     switch, whose Quest shows its Quest view (<see cref="QuestSummaryView" />, built by QuestSummaryBuilder). The
///     choice is sticky for the pane's session, and every other record shows the property list with no switch and no
///     page. Both views share the pane's page slot through one Grid made here (the Daggerfall host owns an inner
///     slot), so no XAML changes. A collaborator of <see cref="SingleFileTab" />, not one of its partial parts. Use on
///     the UI thread.
/// </summary>
/// <remarks>
///     A record link on the page opens through the pane's unified history, which records the page's mode and scroll
///     position (<see cref="CaptureState" />, <see cref="PrepareRestore" />); a place or movie link is relayed to
///     Explore, whose way back restores both (<see cref="RestoreInPlace" />). Which record a restore applies to and
///     which links the page opens are Core's (<see cref="DaggerfallQuestPendingRestore" />,
///     <see cref="DaggerfallQuestLinkPolicy.ForHost" />).
/// </remarks>
internal sealed class QuestRecordDetails : IAsyncDisposable
{
    private readonly QuestRecordParts _parts;
    private readonly DaggerfallQuestPreviewOwner _previews;
    private readonly Func<bool> _mapsAvailable;
    private readonly DaggerfallQuestPageHost _host;
    private readonly ContentControl _hostSlot;
    private readonly QuestSummaryView _summaryView;
    private readonly HyperlinkButton _conversation = new() { Visibility = Visibility.Collapsed };
    private readonly QuestSummaryRoutes _summaries;
    private EsmBrowserNode? _node;
    private QuestSummary? _summary;
    private DaggerfallQuestPageMode _mode = DaggerfallQuestPageMode.Quest;
    private DaggerfallQuestPendingRestore? _restore;
    private bool _updating;
    private bool _disposed;

    /// <summary>Connects the switch and creates the page's host; the page itself is created on first use.</summary>
    /// <param name="parts">The detail column's XAML parts.</param>
    /// <param name="previews">Explore's preview services.</param>
    /// <param name="relay">Explore's relay for place and movie links.</param>
    /// <param name="mapsAvailable">Whether Explore &gt; Maps can show the source's world now.</param>
    /// <param name="navigateRecord">The pane's record navigation, which pushes its unified history.</param>
    /// <param name="summaries">What the Quest view of a QUST record needs.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal QuestRecordDetails(QuestRecordParts parts, DaggerfallQuestPreviewOwner previews,
        Func<DaggerfallQuestRelayRequest, DaggerfallQuestRelayOutcome> relay, Func<bool> mapsAvailable,
        Action<uint> navigateRecord, QuestSummaryRoutes summaries)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(previews);
        ArgumentNullException.ThrowIfNull(relay);
        ArgumentNullException.ThrowIfNull(mapsAvailable);
        ArgumentNullException.ThrowIfNull(navigateRecord);
        ArgumentNullException.ThrowIfNull(summaries);
        _parts = parts;
        _previews = previews;
        _mapsAvailable = mapsAvailable;
        _summaries = summaries;
        _hostSlot = new ContentControl
        {
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            IsTabStop = false,
            Visibility = Visibility.Collapsed
        };
        _summaryView = new QuestSummaryView { Visibility = Visibility.Collapsed };
        _summaryView.RecordLinkInvoked += (_, formId) => navigateRecord(formId);
        _summaryView.OpenInDialogueRequested += (_, quest) => summaries.OpenInDialogue(quest);
        RuntimeLocalization.Set(_conversation, ContentControl.ContentProperty, "Quest_OpenInDialogue");
        RuntimeLocalization.Set(_conversation, AutomationProperties.NameProperty, "Quest_OpenInDialogue");
        AutomationProperties.SetAutomationId(_conversation, "Records.Quest.OpenConversation");
        _conversation.Click += (_, _) =>
        {
            if (_node?.DataObject is GenericEsmRecord record && DaggerfallDialogueView.HasRecordEntry(record))
                _summaries.OpenDaggerfallConversation(record);
        };
        var pages = new Grid();
        pages.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        pages.RowDefinitions.Add(new RowDefinition());
        Grid.SetRow(_hostSlot, 1);
        Grid.SetRow(_summaryView, 1);
        pages.Children.Add(_conversation);
        pages.Children.Add(_hostSlot);
        pages.Children.Add(_summaryView);
        parts.PageSlot.Content = pages;
        _host = new DaggerfallQuestPageHost(DaggerfallQuestPageHostKind.Data, _hostSlot, previews,
            new DaggerfallQuestPageNavigation(() => previews.Current, relay, navigateRecord));
        // SelectorBar has no XAML default selection (the World panel's selector sets its own the same way).
        SelectMode(_mode);
        parts.Selector.SelectionChanged += OnModeChanged;
    }

    /// <summary>
    ///     Shows what a selected record node gets: the switch and the mode's view for a DQST, the fields otherwise.
    /// </summary>
    /// <param name="node">The selected record node.</param>
    /// <exception cref="ArgumentNullException">The node is null.</exception>
    internal void Select(EsmBrowserNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (_disposed)
        {
            return;
        }

        if (DaggerfallQuestAssetLocator.QuestNameOf(node.DataObject) is not { } name)
        {
            if (_summaries.Build(node.DataObject) is { } summary)
            {
                SelectSummary(node, summary);
                return;
            }

            Leave();
            return;
        }

        HideSummary();
        _node = node;
        DaggerfallQuestPageAnchor? anchor = null;
        if (_restore is { } restore && restore.Matches(node, node.DataObject))
        {
            _mode = restore.State.Mode;
            anchor = restore.State.Anchor;
        }

        _restore = null;
        _parts.Selector.Visibility = Visibility.Visible;
        SelectMode(_mode);
        ShowMode(node, name, anchor);
    }

    /// <summary>
    ///     Back to the plain property list: the switch hidden, the page hidden (and kept for an exact return).
    /// </summary>
    internal void Leave()
    {
        if (_disposed)
        {
            return;
        }

        _node = null;
        HideSummary();
        _parts.Selector.Visibility = Visibility.Collapsed;
        _parts.FieldsHost.Visibility = Visibility.Visible;
        _host.Hide();
        SyncPageSlot();
    }

    /// <summary>
    ///     What the history records for a node: the mode and scroll position when it is the DQST shown, else null.
    /// </summary>
    /// <param name="node">The node the history is about to record.</param>
    /// <returns>The state, or null.</returns>
    internal DaggerfallQuestPageState? CaptureState(EsmBrowserNode? node)
    {
        if (node is null || !ReferenceEquals(node, _node) || _summary is not null)
        {
            return null;
        }

        return new DaggerfallQuestPageState(_mode,
            _mode == DaggerfallQuestPageMode.Quest ? _host.CaptureAnchor() : new DaggerfallQuestPageAnchor(0, null));
    }

    /// <summary>Keeps a history entry's state for the node it is about to select again (null forgets any).</summary>
    /// <param name="node">The node the history selects.</param>
    /// <param name="state">Its recorded state, or null.</param>
    /// <exception cref="ArgumentNullException">The node is null.</exception>
    internal void PrepareRestore(EsmBrowserNode node, DaggerfallQuestPageState? state)
    {
        ArgumentNullException.ThrowIfNull(node);
        _restore = state is null ? null : DaggerfallQuestPendingRestore.ForNode(node, state);
    }

    /// <summary>
    ///     Restores a returned-to quest page in place when its DQST record is still the selected one; otherwise keeps
    ///     the state for that record's next selection and returns false, so the caller selects it.
    /// </summary>
    /// <param name="selected">The pane's selected node, or null.</param>
    /// <param name="formId">The DQST record's FormID.</param>
    /// <param name="state">The page's mode and scroll position.</param>
    /// <returns>Whether the page was restored in place.</returns>
    /// <exception cref="ArgumentNullException">The state is null.</exception>
    internal bool RestoreInPlace(EsmBrowserNode? selected, uint formId, DaggerfallQuestPageState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        _restore = DaggerfallQuestPendingRestore.ForRecord(formId, state);
        if (_disposed || selected is null || !ReferenceEquals(selected, _node) ||
            !_restore.Matches(selected, selected.DataObject))
        {
            return false;
        }

        Select(selected);
        return true;
    }

    /// <summary>
    ///     Forgets the page before the pane's source goes, after canceling and draining its preparation (which
    ///     refuses new runs until its drain completes).
    /// </summary>
    /// <returns>The reset.</returns>
    internal async Task ResetAsync()
    {
        _node = null;
        _restore = null;
        HideSummary();
        await _host.ClearAsync();
        SyncPageSlot();
    }

    /// <summary>Detaches the switch and retires the page.</summary>
    /// <returns>The disposal.</returns>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _parts.Selector.SelectionChanged -= OnModeChanged;
        await _host.DisposeAsync();
    }

    internal void ShowConversationUnavailable()
    {
        _host.ReportUnavailableConversation();
        _conversation.Visibility = Visibility.Collapsed;
    }

    private void ShowMode(EsmBrowserNode node, string name, DaggerfallQuestPageAnchor? anchor)
    {
        if (_mode == DaggerfallQuestPageMode.Fields)
        {
            _parts.FieldsHost.Visibility = Visibility.Visible;
            _host.Hide();
            SyncPageSlot();
            return;
        }

        _parts.FieldsHost.Visibility = Visibility.Collapsed;
        var snapshot = _previews.Current;
        if (snapshot?.Source is not BethesdaBrowseSource source || _previews.For(snapshot) is null)
        {
            _host.ShowMessage(snapshot, name, DaggerfallQuestPageStatus.NoSource());
            SyncPageSlot();
            return;
        }

        var match = DaggerfallQuestAssetLocator.FindQuest(source.Session.Root, name);
        if (match.Node is not { } leaf)
        {
            _host.ShowMessage(snapshot, name, match.Ambiguous
                ? DaggerfallQuestPageStatus.AmbiguousQuestFiles(name)
                : DaggerfallQuestPageStatus.NoQuestFiles(name));
            SyncPageSlot();
            return;
        }

        if (anchor is { } requested)
        {
            _host.RequestAnchor(leaf, requested);
        }

        var formId = node.DataObject is GenericEsmRecord record ? record.FormId : 0;
        var policy = DaggerfallQuestLinkPolicy.ForHost(DaggerfallQuestPageHostKind.Data, _mapsAvailable());
        _host.Show(snapshot, leaf, policy, formId, DaggerfallQuestPageMode.Quest);
        SyncPageSlot();
    }

    /// <summary>
    ///     A QUST with a Quest view: the switch shown, then the sticky mode's view. Unlike a DQST, the history records
    ///     no mode or scroll for it.
    /// </summary>
    private void SelectSummary(EsmBrowserNode node, QuestSummary summary)
    {
        _restore = null;
        _node = node;
        _summary = summary;
        _host.Hide();
        _parts.Selector.Visibility = Visibility.Visible;
        SelectMode(_mode);
        ShowSummaryMode();
    }

    /// <summary>Quest: the Quest view in place of the fields; Fields: the property list.</summary>
    private void ShowSummaryMode()
    {
        if (_summary is not { } summary)
        {
            return;
        }

        if (_mode == DaggerfallQuestPageMode.Fields)
        {
            _parts.FieldsHost.Visibility = Visibility.Visible;
            _summaryView.Visibility = Visibility.Collapsed;
        }
        else
        {
            _parts.FieldsHost.Visibility = Visibility.Collapsed;
            _summaryView.Show(summary, _summaries.Strings());
            _summaryView.Visibility = Visibility.Visible;
        }

        SyncPageSlot();
    }

    private void HideSummary()
    {
        if (_summary is null)
        {
            return;
        }

        _summary = null;
        _summaryView.Clear();
        _summaryView.Visibility = Visibility.Collapsed;
    }

    /// <summary>The page slot is shown while either view in it is.</summary>
    private void SyncPageSlot()
    {
        _conversation.Visibility = _mode == DaggerfallQuestPageMode.Quest && _hostSlot.Visibility == Visibility.Visible &&
            _node?.DataObject is GenericEsmRecord record && DaggerfallDialogueView.HasRecordEntry(record)
            ? Visibility.Visible : Visibility.Collapsed;
        _parts.PageSlot.Visibility = _hostSlot.Visibility == Visibility.Visible ||
                                     _summaryView.Visibility == Visibility.Visible
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void OnModeChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        if (_updating || _disposed)
        {
            return;
        }

        if (sender.SelectedItem is null)
        {
            // The switch always has a mode: a cleared selection selects the current one again.
            SelectMode(_mode);
            return;
        }

        _mode = ReferenceEquals(sender.SelectedItem, _parts.FieldsItem)
            ? DaggerfallQuestPageMode.Fields
            : DaggerfallQuestPageMode.Quest;
        if (_summary is not null)
        {
            ShowSummaryMode();
        }
        else if (_node is { } node && DaggerfallQuestAssetLocator.QuestNameOf(node.DataObject) is { } name)
        {
            ShowMode(node, name, null);
        }
    }

    private void SelectMode(DaggerfallQuestPageMode mode)
    {
        var item = mode == DaggerfallQuestPageMode.Fields ? _parts.FieldsItem : _parts.QuestItem;
        if (ReferenceEquals(_parts.Selector.SelectedItem, item))
        {
            return;
        }

        _updating = true;
        try
        {
            _parts.Selector.SelectedItem = item;
        }
        finally
        {
            _updating = false;
        }
    }
}
