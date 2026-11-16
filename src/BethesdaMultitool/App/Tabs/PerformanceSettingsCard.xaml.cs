using System.Globalization;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.WorldData.Detail;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.WinUI.Settings;

namespace BethesdaMultitool;

/// <summary>
///     The Performance card on the Settings page (design PERF-SECTION 1 and 2, step P1; PERF-P3B 4.7 and 4.8, step
///     P3b): the preset group (Faithful, Performance, Quality) with its changed line and Use preset values, the View
///     rows (Draw distance, LOD distance: a choice, its cells and a word, for the world a 3D view has open), and the
///     Merged models switch (Fallout 4) and the Ground detail list (Fallout 76: the game's width, or 8, 16, 32 or 64
///     cells of full ground; FO76-CLIPMAP-DRAW addendum C2), over the window's
///     <see cref="ViewerDetailSettingsStore" />, after Appearance, Language and the thumbnail cache. Each pick, row
///     change, button press and toggle saves at once; an open 3D view
///     follows it live (<c>WorldView3DControl.ApplyViewerDetail</c>), any other load reads it when it builds its
///     pipelines, and the status line says which: for a preset pick and a row change through
///     <see cref="DetailCard.StatusKey" /> (the distances the settings request, never the distance a memory limit
///     lets the view draw), for the switch through
///     <see cref="MainWindow.HasLiveMergedModels" />. The card's logic is headless in <see cref="DetailCard" />.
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
    private DetailCardRow? _drawDistanceRow;
    private DetailCardRow? _lodDistanceRow;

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

    /// <summary>
    ///     Waits for the store's one load (started by the window), then shows the values and enables the preset group,
    ///     Use preset values, the View rows and the switch.
    /// </summary>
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
        SetControlsEnabled(true);
    }

    /// <summary>
    ///     Runs each time Settings becomes the visible destination (after <see cref="InitializeAsync" />): once the last
    ///     change's save has finished, its status line ("reload now", "next load" or "not saved") is old news and is
    ///     hidden; a save still being written keeps its line. The values are shown again (design PERF-P3B 4.8), so a
    ///     Page Up saved in the 3D view and the world open now show; before the store's first load nothing is shown
    ///     (<see cref="InitializeAsync" /> shows the loaded values).
    /// </summary>
    /// <returns>A completed task: nothing here waits.</returns>
    private Task RefreshAsync()
    {
        if (!_retired && _lastReport.IsCompleted)
        {
            StatusText.Visibility = Visibility.Collapsed;
        }

        if (!_retired && _store is { } store && store.Ready.IsCompleted)
        {
            Show(store.Current);
        }

        return Task.CompletedTask;
    }

    /// <summary>Stops taking changes and waits for the last save to be written.</summary>
    private async ValueTask RetireAsync()
    {
        _retired = true;
        SetControlsEnabled(false);
        await _lastReport;
    }

    /// <summary>
    ///     Enables or disables every control that saves: the three radios, the button, the two View rows' lists and
    ///     number boxes (a number box only while its row shows Custom), the switch and the Ground detail list.
    /// </summary>
    /// <param name="enabled">Whether they take changes.</param>
    private void SetControlsEnabled(bool enabled)
    {
        PresetFaithfulRadio.IsEnabled = enabled;
        PresetPerformanceRadio.IsEnabled = enabled;
        PresetQualityRadio.IsEnabled = enabled;
        UsePresetValuesButton.IsEnabled = enabled;
        DrawDistanceChoice.IsEnabled = enabled;
        DrawDistanceCells.IsEnabled = enabled && _drawDistanceRow?.Choice == DetailChoice.Custom;
        LodDistanceChoice.IsEnabled = enabled;
        LodDistanceCells.IsEnabled = enabled && _lodDistanceRow?.Choice == DetailChoice.Custom;
        MergedModelsToggle.IsEnabled = enabled;
        GroundDetailChoice.IsEnabled = enabled;
    }

    /// <summary>
    ///     Sets the controls from stored values without saving them again: checks the radio of the settings' preset,
    ///     sets the switch, shows or hides the changed line, shows the View rows and the Ground detail row.
    /// </summary>
    /// <param name="settings">The values to show.</param>
    private void Show(ViewerDetailSettings settings)
    {
        _showing = true;
        try
        {
            PresetFaithfulRadio.IsChecked = settings.Preset == DetailPreset.Faithful;
            PresetPerformanceRadio.IsChecked = settings.Preset == DetailPreset.Performance;
            PresetQualityRadio.IsChecked = settings.Preset == DetailPreset.Quality;
            MergedModelsToggle.IsOn = settings.MergedModels;
            ShowChangedLine(settings);
            ShowRows(settings);
            ShowGroundDetail(settings);
        }
        finally
        {
            _showing = false;
        }
    }

    /// <summary>
    ///     Shows the View group for the world a 3D view last reported (<see cref="MainWindow.LiveWorld" />, read now):
    ///     the numbers line, each row's choice, cells, word and help text (<see cref="DetailCard" />), and the view's
    ///     limit line when a row passes the view's clamp. The rows are the saved settings' requests; the distance the
    ///     view's memory policy lets it draw is never read (the 3D view says that itself).
    /// </summary>
    /// <param name="settings">The values to show.</param>
    private void ShowRows(ViewerDetailSettings settings)
    {
        var world = MainWindow.Instance?.LiveWorld;
        RuntimeLocalization.SetText(NumbersLine, DetailCard.NumbersKey(world));
        var drawDistance = DetailCard.DrawDistance(settings, world);
        var lodDistance = DetailCard.LodDistance(settings, world);
        _drawDistanceRow = drawDistance;
        _lodDistanceRow = lodDistance;
        ShowRow(drawDistance, DrawDistanceChoice, DrawDistanceCells, DrawDistanceWord);
        ShowRow(lodDistance, LodDistanceChoice, LodDistanceCells, LodDistanceWord);
        if (world is not null && DetailCard.ViewLimitKey(drawDistance, lodDistance) is { } limitKey)
        {
            RuntimeLocalization.SetText(ViewLimitLine, limitKey, FormatCells(world.MaxDrawnUnits / world.CellSize));
            ViewLimitLine.Visibility = Visibility.Visible;
        }
        else
        {
            ViewLimitLine.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>
    ///     Shows one View row: the list's item of its choice (the items stand in <see cref="DetailCard.Choices" />
    ///     order), its cells rounded to two decimals as the store keeps a number (empty for none), the number box
    ///     enabled only for Custom while the list is enabled, its word, and its help text on both controls.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <param name="choice">The row's list.</param>
    /// <param name="cells">The row's number box.</param>
    /// <param name="word">The row's word.</param>
    private static void ShowRow(DetailCardRow row, ComboBox choice, NumberBox cells, TextBlock word)
    {
        choice.SelectedIndex = DetailCard.Choices(row.Row).ToList().IndexOf(row.Choice);
        cells.Value = row.Cells is { } shown ? Math.Round(shown, 2, MidpointRounding.AwayFromZero) : double.NaN;
        cells.IsEnabled = choice.IsEnabled && row.Choice == DetailChoice.Custom;
        if (DetailCard.WordKey(row.Word) is { } wordKey)
        {
            RuntimeLocalization.SetText(word, wordKey);
            word.Visibility = Visibility.Visible;
        }
        else
        {
            word.Visibility = Visibility.Collapsed;
        }

        ShowHelp(choice, row);
        ShowHelp(cells, row);
    }

    /// <summary>
    ///     Sets a row control's help text for Narrator (<see cref="DetailCard.HelpKey" />, formatted with the row's
    ///     cells), or clears it when the row has none (addendum of November 15, S4-2).
    /// </summary>
    /// <param name="control">The row's list or number box.</param>
    /// <param name="row">The row.</param>
    private static void ShowHelp(DependencyObject control, DetailCardRow row)
    {
        if (DetailCard.HelpKey(row.Row, row.Choice, row.Word, row.Cells) is not { } key)
        {
            RuntimeLocalization.SetRaw(control, AutomationProperties.HelpTextProperty, null);
            return;
        }

        if (row.Cells is { } cells)
        {
            RuntimeLocalization.Set(control, AutomationProperties.HelpTextProperty, key, FormatCells(cells));
        }
        else
        {
            RuntimeLocalization.Set(control, AutomationProperties.HelpTextProperty, key);
        }
    }

    /// <summary>Cells for a line or a help text: up to two decimals, in the display culture (the HUD's rule).</summary>
    /// <param name="cells">The number of cells.</param>
    /// <returns>The text.</returns>
    private static string FormatCells(float cells)
    {
        return cells.ToString("0.##", CultureInfo.CurrentCulture);
    }

    /// <summary>
    ///     Shows the Ground detail row (Fallout 76; FO76-CLIPMAP-DRAW addendum C2): the list's item of the saved value
    ///     (the items stand in <see cref="GroundDetail.Choices" /> order) and its word for the world a 3D view last
    ///     reported (<see cref="DetailCard.GroundDetailWord" />). The row shows the saved request; the width the view's
    ///     ground memory step lets it draw is never read (the 3D view says that itself).
    /// </summary>
    /// <param name="settings">The values to show.</param>
    private void ShowGroundDetail(ViewerDetailSettings settings)
    {
        GroundDetailChoice.SelectedIndex = GroundDetail.ChoiceIndex(settings.GroundDetail);
        var word = DetailCard.GroundDetailWord(settings, MainWindow.Instance?.LiveWorld);
        if (DetailCard.WordKey(word) is { } wordKey)
        {
            RuntimeLocalization.SetText(GroundDetailWord, wordKey);
            GroundDetailWord.Visibility = Visibility.Visible;
        }
        else
        {
            GroundDetailWord.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>
    ///     Shows "1 row changed from Faithful." or "N rows changed from Faithful." with Use preset values
    ///     (<see cref="DetailCard.ChangedLineKey" />), or hides both when no row the card shows is changed. The
    ///     preset's name is captured in the display language of this call: a language switch shows it at the next call.
    /// </summary>
    /// <param name="settings">The saved settings.</param>
    private void ShowChangedLine(ViewerDetailSettings settings)
    {
        if (DetailCard.ChangedLineKey(settings) is not { } key)
        {
            ChangedPanel.Visibility = Visibility.Collapsed;
            return;
        }

        var count = DetailCard.ChangedRowCount(settings);
        var name = Localization.Strings.Get(DetailCard.PresetNameKey(settings.Preset));
        if (count == 1)
        {
            RuntimeLocalization.SetText(ChangedLine, key, name);
        }
        else
        {
            RuntimeLocalization.SetText(ChangedLine, key, count, name);
        }

        ChangedPanel.Visibility = Visibility.Visible;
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
        // Merged models is one of the card's rows: the changed line follows (SaveAsync made the value Current).
        ShowChangedLine(store.Current);
        // Live: an open 3D view draws a Fallout 4 world and reloads its objects once the value is written.
        ShowStatus(MainWindow.Instance?.HasLiveMergedModels == true
            ? "Performance_StatusLive"
            : "Performance_StatusNextLoad");
        _lastReport = ReportAsync(save);
    }

    /// <summary>
    ///     A preset pick: saves the preset with no row changed
    ///     (<see cref="ViewerDetailSettingsStore.SelectPresetAsync" />) and says whether the open 3D view changes
    ///     (<see cref="DetailCard.StatusKey" />). Nothing while the card shows stored values, after retirement, or when
    ///     the preset is already the saved one, changed rows or not: a click never raises Checked on the checked
    ///     radio, so that event can only come from Show, and Use preset values is the one control that resets the rows
    ///     (fix pass of November 15, B4).
    /// </summary>
    /// <param name="sender">The radio picked.</param>
    /// <param name="e">Unused.</param>
    private void PresetRadio_Checked(object sender, RoutedEventArgs e)
    {
        if (_showing || _retired || _store is not { } store || PresetOf(sender) is not { } preset)
        {
            return;
        }

        var before = store.Current;
        if (before.Preset == preset)
        {
            // Only Show checks the saved preset's radio: never a reset (Use preset values is the one), fix pass B4.
            return;
        }

        SaveSelection(store.SelectPresetAsync(preset), before, ViewerDetailPresets.Settings(preset));
    }

    /// <summary>Use preset values: the saved preset again with no row changed, said as a preset pick is.</summary>
    /// <param name="sender">The button.</param>
    /// <param name="e">Unused.</param>
    private void UsePresetValuesButton_Click(object sender, RoutedEventArgs e)
    {
        if (_retired || _store is not { } store)
        {
            return;
        }

        var before = store.Current;
        SaveSelection(store.SelectPresetAsync(store.Current.Preset), before,
            ViewerDetailPresets.Settings(before.Preset));
    }

    /// <summary>
    ///     Shows what a preset selection stored (the store made it Current at once), says whether the open 3D view
    ///     changes, and reports a failed write.
    /// </summary>
    /// <param name="save">The store's write.</param>
    /// <param name="before">The settings before the selection.</param>
    /// <param name="after">The preset's settings with no row changed.</param>
    private void SaveSelection(Task<bool> save, ViewerDetailSettings before, ViewerDetailSettings after)
    {
        _lastSave = save;
        Show(after);
        ShowStatus(DetailCard.StatusKey(before, after, MainWindow.Instance?.LiveWorld));
        _lastReport = ReportAsync(save);
    }

    /// <summary>The preset a radio of the group stands for; null for any other sender.</summary>
    /// <param name="sender">The radio.</param>
    /// <returns>The preset, or null.</returns>
    private DetailPreset? PresetOf(object sender)
    {
        if (ReferenceEquals(sender, PresetFaithfulRadio))
        {
            return DetailPreset.Faithful;
        }

        if (ReferenceEquals(sender, PresetPerformanceRadio))
        {
            return DetailPreset.Performance;
        }

        return ReferenceEquals(sender, PresetQualityRadio) ? DetailPreset.Quality : null;
    }

    /// <summary>
    ///     The Ground detail row's choice (FO76-CLIPMAP-DRAW addendum C2): saves the row's new value through the
    ///     store's row change and says whether the open 3D view changes (<see cref="DetailCard.StatusKey" />), as a
    ///     preset selection is shown. Nothing while the card shows stored values, after retirement, or when the choice
    ///     is the saved one.
    /// </summary>
    /// <param name="sender">The row's list.</param>
    /// <param name="e">Unused.</param>
    private void GroundDetailChoice_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_showing || _retired || _store is not { } store)
        {
            return;
        }

        var index = GroundDetailChoice.SelectedIndex;
        if (index < 0 || index >= GroundDetail.Choices.Count)
        {
            return;
        }

        var value = GroundDetail.Choices[index];
        var before = store.Current;
        if (value == before.GroundDetail)
        {
            return;
        }

        var save = store.SaveAsync(before with { GroundDetail = value });
        // SaveAsync made the saved settings Current at once.
        SaveSelection(save, before, store.Current);
    }

    /// <summary>
    ///     A View row's choice (design PERF-P3B 4.8): saves the row's new value and says whether the open 3D view
    ///     changes. Custom starts from the row's shown cells, else 16 cells (GameDetailValues.OursFullDetailCells).
    ///     Nothing while the card shows stored values, after retirement, or when the choice is the saved one.
    /// </summary>
    /// <param name="sender">The row's list.</param>
    /// <param name="e">Unused.</param>
    private void DistanceChoice_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_showing || _retired || _store is not { } store || sender is not ComboBox list)
        {
            return;
        }

        var drawDistance = ReferenceEquals(list, DrawDistanceChoice);
        if (!drawDistance && !ReferenceEquals(list, LodDistanceChoice))
        {
            return;
        }

        var choices = DetailCard.Choices(drawDistance
            ? ViewerDetailPresets.DrawDistanceRow
            : ViewerDetailPresets.LodDistanceRow);
        if (list.SelectedIndex < 0 || list.SelectedIndex >= choices.Count)
        {
            return;
        }

        var choice = choices[list.SelectedIndex];
        var current = drawDistance ? store.Current.DrawDistance : store.Current.LodDistance;
        if (choice == DetailCard.ChoiceOf(current))
        {
            return;
        }

        var shown = (drawDistance ? DrawDistanceCells : LodDistanceCells).Value;
        SaveRow(store, drawDistance,
            DetailCard.ValueOf(choice, double.IsFinite(shown) ? shown : GameDetailValues.OursFullDetailCells));
    }

    /// <summary>
    ///     A committed number in a Custom row: saves it (clamped to 4 to 200 cells and rounded as the store keeps it)
    ///     and says whether the open 3D view changes. An empty box (NaN), a number equal to the saved one after
    ///     rounding, or a row that is not Custom shows the saved value again and saves nothing.
    /// </summary>
    /// <param name="sender">The row's number box.</param>
    /// <param name="args">The new value.</param>
    private void DistanceCells_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (_showing || _retired || _store is not { } store)
        {
            return;
        }

        var drawDistance = ReferenceEquals(sender, DrawDistanceCells);
        if (!drawDistance && !ReferenceEquals(sender, LodDistanceCells))
        {
            return;
        }

        var current = drawDistance ? store.Current.DrawDistance : store.Current.LodDistance;
        if (!double.IsFinite(args.NewValue) || DetailCard.ChoiceOf(current) != DetailChoice.Custom)
        {
            Show(store.Current);
            return;
        }

        var value = DetailCard.ValueOf(DetailChoice.Custom, args.NewValue);
        if (value == current)
        {
            Show(store.Current);
            return;
        }

        SaveRow(store, drawDistance, value);
    }

    /// <summary>
    ///     Saves one View row's new value (the store makes it Current at once and writes only the keys that change),
    ///     shows what is stored, says whether the open 3D view changes, and reports a failed write.
    /// </summary>
    /// <param name="store">The window's store.</param>
    /// <param name="drawDistance">True for Draw distance, false for LOD distance.</param>
    /// <param name="value">The row's new value (<see cref="DetailCard.ValueOf" />).</param>
    private void SaveRow(ViewerDetailSettingsStore store, bool drawDistance, DetailValue value)
    {
        var before = store.Current;
        var save = drawDistance
            ? store.SaveAsync(store.Current with { DrawDistance = value })
            : store.SaveAsync(store.Current with { LodDistance = value });
        _lastSave = save;
        Show(store.Current);
        ShowStatus(DetailCard.StatusKey(before, store.Current, MainWindow.Instance?.LiveWorld));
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
