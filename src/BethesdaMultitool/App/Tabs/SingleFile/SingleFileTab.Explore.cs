using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Slfx77.Multitool.Core.Browsing;

namespace BethesdaMultitool;

/// <summary>Hosts the existing rich record and world views inside the shared Explore workspace.</summary>
public sealed partial class SingleFileTab
{
    private bool _exploreHost;
    private bool _recoveryHost;
    private bool _exploreMaps;
    private Grid? _exploreTabStrip;
    private AnalysisSubTab _lastExploreDataTab = AnalysisSubTab.Summary;
    private QuestRecordDetails? _questDetails;

    internal event EventHandler<bool>? ExploreMapSelected;
    internal event EventHandler<bool>? BusyChanged;
    internal bool IsBusy => _pipelinePhase != AnalysisPipelinePhase.Idle;
    internal AnalysisFileType SourceType => _session.FileType;

    /// <summary>Identifies the authored Dialogue Views tab whose picker and states work without a record source.</summary>
    internal bool IsStandaloneDialogueViewSelected =>
        _exploreHost && ReferenceEquals(SubTabView.SelectedItem, DialogueViewsTab);

    /// <summary>Forwards retained tab selection so Explore can project its record-only empty state.</summary>
    internal event SelectionChangedEventHandler ExploreSelectionChanged
    {
        add => SubTabView.SelectionChanged += value;
        remove => SubTabView.SelectionChanged -= value;
    }

    /// <summary>Reformats retained presentation values without repeating analysis or changing the active scene.</summary>
    internal void RefreshLocalization()
    {
        RefreshActorDetailsText();
        _ = CompatibilityViewerLocalization.RefreshAsync(NpcModelViewer, "Viewer_SelectNpc");
    }

    /// <summary>Configures this instance as an Explore document or an independent recovery document.</summary>
    internal void ConfigureWorkspaceHost(bool recovery)
    {
        _exploreHost = !recovery;
        _recoveryHost = recovery;
        DocumentLayout.Padding = new Thickness(recovery ? 16 : 0);
        SourceInputPanel.Visibility = recovery ? Visibility.Visible : Visibility.Collapsed;
        ToolOptionsPanel.Visibility = recovery ? Visibility.Visible : Visibility.Collapsed;
        ToolOptionsColumn.MinWidth = recovery ? 220 : 0;
        ToolOptionsColumn.Width = new GridLength(recovery ? 280 : 0);
        ToolOptionsSplitterColumn.Width = new GridLength(recovery ? 8 : 0);
        ToolOptionsSplitter.Visibility = recovery ? Visibility.Visible : Visibility.Collapsed;
        LoadOrderButton.Visibility = recovery ? Visibility.Visible : Visibility.Collapsed;
        LoadOrderStatusText.Visibility = recovery ? Visibility.Visible : Visibility.Collapsed;
        ConfigureSubTabsForFileType(_session.FileType);
        UpdateExploreTabStrip();
    }

    /// <summary>
    ///     Gives Data &gt; Records its Daggerfall quest page (a DQST record's Quest | Fields switch,
    ///     <see cref="QuestRecordDetails" />), prepared through Explore's quest preview service; once, Explore host
    ///     only (a recovery document never gets a quest page).
    /// </summary>
    /// <param name="previews">Explore's preview services.</param>
    /// <param name="relay">Explore's relay for place and movie links.</param>
    /// <param name="mapsAvailable">Whether Explore &gt; Maps can show the source's world now.</param>
    internal void ConfigureQuestPages(DaggerfallQuestPreviewOwner previews,
        Func<DaggerfallQuestRelayRequest, DaggerfallQuestRelayOutcome> relay, Func<bool> mapsAvailable)
    {
        ArgumentNullException.ThrowIfNull(previews);
        ArgumentNullException.ThrowIfNull(relay);
        ArgumentNullException.ThrowIfNull(mapsAvailable);
        if (!_exploreHost || _questDetails is not null) return;
        _questDetails = new QuestRecordDetails(new QuestRecordParts(QuestModeSelector, QuestModeQuestItem,
            QuestModeFieldsItem, RecordFieldsHost, QuestPageSlot), previews, relay, mapsAvailable, NavigateToFormId);
    }

    /// <summary>Selects Data or Maps through the existing TabView content and render-surface lifecycle.</summary>
    internal void ShowExploreMaps(bool maps)
    {
        if (!_exploreHost || _exploreMaps == maps) return;
        if (maps && SubTabOf(SubTabView.SelectedItem as Microsoft.UI.Xaml.Controls.TabViewItem) is { } tab)
            _lastExploreDataTab = tab;
        _exploreMaps = maps;
        ConfigureSubTabsForFileType(_session.FileType);
        if (!maps) TrySelectSubTab(_lastExploreDataTab);
        UpdateExploreTabStrip();
    }

    /// <summary>Hides only the redundant Maps strip after the TabView template has been applied.</summary>
    private void ExploreSubTabView_Loaded(object sender, RoutedEventArgs args)
    {
        UpdateExploreTabStrip();
        if (_exploreTabStrip is null)
        {
            SubTabView.LayoutUpdated -= ExploreSubTabView_LayoutUpdated;
            SubTabView.LayoutUpdated += ExploreSubTabView_LayoutUpdated;
        }
    }

    /// <summary>Retires the template lookup when the owning view is unloaded.</summary>
    private void ExploreSubTabView_Unloaded(object sender, RoutedEventArgs args)
    {
        SubTabView.LayoutUpdated -= ExploreSubTabView_LayoutUpdated;
        _exploreTabStrip = null;
    }

    /// <summary>Retries only until the current TabView has created its template parts.</summary>
    private void ExploreSubTabView_LayoutUpdated(object? sender, object args) => UpdateExploreTabStrip();

    /// <summary>Preserves selected-content ownership while collapsing the pinned WinUI template's Auto strip row.</summary>
    private void UpdateExploreTabStrip()
    {
        if (_exploreTabStrip is null && VisualTreeHelper.GetChildrenCount(SubTabView) > 0 &&
            VisualTreeHelper.GetChild(SubTabView, 0) is Grid templateRoot &&
            templateRoot.Children.OfType<ContentPresenter>().Any(child => child.Name == "TabContentPresenter"))
        {
            // WinUI 2.3.6: these are sibling parts in Auto,* rows. Do not search nested map controls.
            _exploreTabStrip = templateRoot.Children.OfType<Grid>()
                .FirstOrDefault(child => child.Name == "TabContainerGrid");
        }
        if (_exploreTabStrip is not { } strip) return;
        var visibility = _exploreHost && _exploreMaps ? Visibility.Collapsed : Visibility.Visible;
        if (strip.Visibility != visibility) strip.Visibility = visibility;
        SubTabView.LayoutUpdated -= ExploreSubTabView_LayoutUpdated;
    }

    /// <summary>
    ///     Shares Explore's source with the DMUS record's Play (MusicRecordControl), which reads the song from it and
    ///     never owns it.
    /// </summary>
    internal void AttachMusicRecordSource(BrowserSnapshot snapshot) => MusicRecordPanel.SetSource(snapshot);

    /// <summary>Quiesces derived work before clearing the previous Explore document.</summary>
    internal async Task ClearExploreSourceAsync(bool preserveLoadOrder = false)
    {
        if (IsBusy) throw new InvalidOperationException("Wait for the current analysis to finish.");
        _statusOwner?.RenewSource();
        _navAuthority.RenewSource();
        await DialogueAudioPanel.ClearAsync();
        await MusicRecordPanel.ClearAsync();
        // The quest page's preparation reads this source: cancel and drain every run (new ones are refused meanwhile)
        // before the records, and on a replacement the source, go.
        if (_questDetails is { } quest) await quest.ResetAsync();
        await _tasks.CancelAllAndDrainAsync();
        await CancelNpcViewerLoadAndDrainAsync();
        _carvedFiles.ReplaceAll([]);
        _allCarvedFiles.Clear();
        HexViewer.Clear();
        ResetSubTabs();
        _analysisResult = null;
        MinidumpPathTextBox.Text = string.Empty;
        if (!preserveLoadOrder)
        {
            _pendingLoadOrderEntries = null;
            _pendingSubtitleCsvPath = null;
        }
        ConfigureSubTabsForFileType(AnalysisFileType.Unknown);
        UpdateButtonStates();
    }

    /// <summary>Loads a selected record source through the existing analysis pipeline.</summary>
    internal async Task LoadExploreSourceAsync(string path, CancellationToken cancellationToken, bool autoOpen = false)
    {
        cancellationToken.ThrowIfCancellationRequested();
        MinidumpPathTextBox.Text = path;
        UpdateButtonStates();
        var requested = autoOpen ? ResolveAutoOpenTab() : null;
        if (requested is { } tab) TrySelectSubTab(tab);
        await AnalyzeCurrentSourceAsync(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        if (requested is { } view) await AutoOpenRequestedViewAsync(view, cancellationToken);
    }

    /// <summary>
    ///     Back to a Data quest page a place or movie link left (Explore's Back to quest): selects Records, then
    ///     restores the record's mode and scroll position in place when it is still selected, else selects it again
    ///     without a history entry (the page restores both when it is shown).
    /// </summary>
    /// <param name="context">The way back Explore took.</param>
    internal async Task RestoreQuestPageAsync(DaggerfallQuestReturnContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (_questDetails is not { } quest) return;
        TrySelectSubTab(AnalysisSubTab.Records);
        if (!quest.RestoreInPlace(_selectedBrowserNode, context.RecordFormId, context.State))
            await NavigateToFormIdAsync(context.RecordFormId, pushHistory: false);
    }
}
