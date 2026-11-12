using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.WorldData.Detail;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.WinUI.Settings;

namespace BethesdaMultitool;

/// <summary>
///     The Performance card on the Settings page (design PERF-SECTION 1 and 2, step P1): the Merged models switch
///     (Fallout 4) over the window's <see cref="ViewerDetailSettingsStore" />, after Appearance, Language and the
///     thumbnail cache. The card's place on the Settings page and the absence of presets are the recommended answers to
///     the owner's open choices 1 and 2, staged provisionally. Each toggle saves at once; a 3D view drawing a Fallout 4
///     world follows it live (<c>WorldView3DControl.ApplyViewerDetail</c>), any other load reads it when it builds its
///     pipelines, and the status line says which.
/// </summary>
public sealed partial class PerformanceSettingsCard : UserControl
{
    /// <summary>The card's stable automation identifier; its controls' identifiers start with it.</summary>
    internal const string SectionAutomationId = "Settings.Performance";

    private ViewerDetailSettingsStore? _store;
    private Task _lastReport = Task.CompletedTask;
    private Task<bool>? _lastSave;
    private bool _showing;
    private bool _retired;

    /// <summary>Creates the rows; the switch stays disabled until the saved values are shown.</summary>
    public PerformanceSettingsCard() => InitializeComponent();

    /// <summary>
    ///     Creates the card and the Settings page section that hosts it: header "Performance", the one-line description,
    ///     and the section callbacks that show the saved values once loaded, clear a finished change's status line each
    ///     time Settings is shown again, and drain the last save on retirement.
    /// </summary>
    /// <param name="store">The window's store (<see cref="MainWindow.ViewerDetail" />).</param>
    /// <returns>The section to add with <see cref="SettingsView.AddSection" />.</returns>
    internal static SettingsSection CreateSection(ViewerDetailSettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        var card = new PerformanceSettingsCard { _store = store };
        var header = new TextBlock();
        RuntimeLocalization.SetText(header, "Performance_Title");
        var description = new TextBlock();
        RuntimeLocalization.SetText(description, "Performance_Description");
        return new SettingsSection(SectionAutomationId, header, card)
        {
            Description = description,
            Initialize = card.InitializeAsync,
            Refresh = _ => card.RefreshAsync(),
            Retire = card.RetireAsync
        };
    }

    /// <summary>Waits for the store's one load (started by the window), then shows the values and enables the switch.</summary>
    /// <param name="cancellationToken">The page's lifetime.</param>
    private async Task InitializeAsync(CancellationToken cancellationToken)
    {
        var store = _store!;
        await store.Ready.WaitAsync(cancellationToken);
        if (_retired)
        {
            return;
        }

        // Current, not the load's result: a save asked for meanwhile wins (ViewerDetailSettingsStore.SaveAsync).
        Show(store.Current);
        MergedModelsToggle.IsEnabled = true;
    }

    /// <summary>
    ///     Runs each time Settings becomes the visible destination (after <see cref="InitializeAsync" />): once the last
    ///     change's save has finished, its status line ("reload now", "next load" or "not saved") is old news and is
    ///     hidden; a save still being written keeps its line.
    /// </summary>
    /// <returns>A completed task: nothing here waits.</returns>
    private Task RefreshAsync()
    {
        if (!_retired && _lastReport.IsCompleted)
        {
            StatusText.Visibility = Visibility.Collapsed;
        }

        return Task.CompletedTask;
    }

    /// <summary>Stops taking changes and waits for the last save to be written.</summary>
    private async ValueTask RetireAsync()
    {
        _retired = true;
        MergedModelsToggle.IsEnabled = false;
        await _lastReport;
    }

    /// <summary>Sets the switch from stored values without saving them again.</summary>
    /// <param name="settings">The values to show.</param>
    private void Show(ViewerDetailSettings settings)
    {
        _showing = true;
        try
        {
            MergedModelsToggle.IsOn = settings.MergedModels;
        }
        finally
        {
            _showing = false;
        }
    }

    /// <summary>Saves the switch's new value and says when it takes effect.</summary>
    /// <param name="sender">The switch.</param>
    /// <param name="e">Unused.</param>
    private void MergedModelsToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (_showing || _retired || _store is not { } store)
        {
            return;
        }

        var save = store.SaveAsync(store.Current with { MergedModels = MergedModelsToggle.IsOn });
        _lastSave = save;
        // Live: an open 3D view draws a Fallout 4 world and reloads its objects once the value is written.
        ShowStatus(MainWindow.Instance?.HasLiveMergedModels == true
            ? "Performance_StatusLive"
            : "Performance_StatusNextLoad");
        _lastReport = ReportAsync(save);
    }

    /// <summary>
    ///     When the write failed (the store logged why): shows the stored value again, which the store has made
    ///     <see cref="ViewerDetailSettingsStore.Current" /> unless a later save is queued, and replaces the status with
    ///     the failure line. Only for the card's last save: a later one queued behind it reports its own result.
    /// </summary>
    /// <param name="save">The store's write; it never faults.</param>
    private async Task ReportAsync(Task<bool> save)
    {
        bool written;
        try
        {
            written = await save;
        }
        catch (Exception error)
        {
            Logger.Instance.Warn("[Performance] The settings write failed: {0}", error.Message);
            written = false;
        }

        if (!written && !_retired && ReferenceEquals(save, _lastSave) && _store is { } store)
        {
            Show(store.Current);
            ShowStatus("Performance_StatusSaveFailed");
        }
    }

    /// <summary>
    ///     Shows one status line (a resource key) and announces it: a TextBlock's text change raises no live region event
    ///     by itself, so the line is raised explicitly, as Shared's thumbnail cache section does.
    /// </summary>
    /// <param name="key">The status text's resource key.</param>
    private void ShowStatus(string key)
    {
        RuntimeLocalization.SetText(StatusText, key);
        StatusText.Visibility = Visibility.Visible;
        var peer = FrameworkElementAutomationPeer.FromElement(StatusText) ??
                   FrameworkElementAutomationPeer.CreatePeerForElement(StatusText);
        peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
