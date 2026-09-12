using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;

namespace BethesdaMultitool;

/// <summary>Hosts the existing rich record and world views inside the shared Explore workspace.</summary>
public sealed partial class SingleFileTab
{
    private bool _exploreHost;
    private bool _recoveryHost;
    private bool _exploreMaps;
    private AnalysisSubTab _lastExploreDataTab = AnalysisSubTab.Summary;

    internal event EventHandler<bool>? ExploreMapSelected;
    internal event EventHandler<bool>? BusyChanged;
    internal bool IsBusy => _pipelinePhase != AnalysisPipelinePhase.Idle;
    internal AnalysisFileType SourceType => _session.FileType;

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
        ConfigureSubTabsForFileType(_session.FileType);
    }

    /// <summary>Selects Data or Maps without moving or recreating the native render surfaces.</summary>
    internal void ShowExploreMaps(bool maps)
    {
        if (!_exploreHost || _exploreMaps == maps) return;
        if (maps && SubTabOf(SubTabView.SelectedItem as Microsoft.UI.Xaml.Controls.TabViewItem) is { } tab)
            _lastExploreDataTab = tab;
        _exploreMaps = maps;
        ConfigureSubTabsForFileType(_session.FileType);
        if (!maps) TrySelectSubTab(_lastExploreDataTab);
    }

    /// <summary>Quiesces derived work before clearing the previous Explore document.</summary>
    internal async Task ClearExploreSourceAsync(bool preserveLoadOrder = false)
    {
        if (IsBusy) throw new InvalidOperationException("Wait for the current analysis to finish.");
        await DialogueAudioPanel.ClearAsync();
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
        if (requested is { } view) await AutoOpenRequestedViewAsync(view);
    }
}
