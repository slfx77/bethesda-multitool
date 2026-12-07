using System.Globalization;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.WorldData.Detail;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool;

/// <summary>Map performance controls for this document. Saved distance and detail settings also apply to other open maps.</summary>
public sealed partial class PerformanceSettingsCard : UserControl
{
    private DetailWorld? _world;
    private bool _panelShowing;
    private ViewerDetailSettingsStore? _store;
    private Task _lastReport = Task.CompletedTask;
    private Task<bool>? _lastSave;
    private bool _showing;
    private bool _retired;

    /// <summary>Creates the rows; the switch stays disabled until the saved values are shown.</summary>
    public PerformanceSettingsCard()
    {
        InitializeComponent();
        RuntimeLocalization.SetText(NoGamePrompt, "Performance_NumbersNone");
    }

    internal async void SetPanelShowing(bool showing)
    {
        if (_retired || _panelShowing == showing) return;
        _panelShowing = showing;
        if (MainWindow.Instance?.ViewerDetail is not { } store) return;
        _store = store;
        if (!showing)
        {
            store.Changed -= SettingsChanged;
            store.Restored -= SettingsChanged;
            return;
        }
        store.Changed += SettingsChanged;
        store.Restored += SettingsChanged;
        StatusText.Visibility = Visibility.Collapsed;
        await store.Ready;
        if (!_retired && _panelShowing) Refresh();
    }

    internal void SetWorld(WorldViewData? data)
    {
        _world = data is null ? null : new DetailWorld(data.Game, data.CellWorldSize, WorldView3DControl.MaxRenderDistance);
        Options.Visibility = data is null ? Visibility.Collapsed : Visibility.Visible;
        NoGamePrompt.Visibility = data is null ? Visibility.Visible : Visibility.Collapsed;
        if (_panelShowing) Refresh();
    }

    private void SettingsChanged(object? sender, ViewerDetailSettings settings) =>
        DispatcherQueue.TryEnqueue(() => { if (!_retired && _panelShowing) Refresh(); });

    private void Refresh()
    {
        if (_store is not { } store || !store.Ready.IsCompletedSuccessfully) return;
        Show(store.Current);
        SetControlsEnabled(_world is not null);
    }

    /// <summary>Stops taking changes and waits for the last save to be written.</summary>
    internal async ValueTask RetireAsync()
    {
        SetPanelShowing(false);
        _retired = true;
        SetControlsEnabled(false);
        await _lastReport;
    }

    /// <summary>
    ///     Enables or disables every control that saves: the three radios, the button, the two View rows' lists and
    ///     sliders, the switch and the Ground detail list. The three Placed lighting controls are not among them: the
    ///     3D view enables them with its Lighting switch (WorldView3DControl.AttachPerformanceControls), and their
    ///     handlers take no change before the saved values are loaded or after retirement.
    /// </summary>
    /// <param name="enabled">Whether they take changes.</param>
    private void SetControlsEnabled(bool enabled)
    {
        PresetFaithfulRadio.IsEnabled = enabled;
        PresetPerformanceRadio.IsEnabled = enabled;
        PresetQualityRadio.IsEnabled = enabled;
        UsePresetValuesButton.IsEnabled = enabled;
        DrawDistanceChoice.IsEnabled = enabled;
        DrawDistanceCells.IsEnabled = enabled;
        LodDistanceChoice.IsEnabled = enabled;
        LodDistanceCells.IsEnabled = enabled;
        MergedModelsToggle.IsEnabled = enabled;
        GroundDetailChoice.IsEnabled = enabled;
    }

    /// <summary>
    ///     Sets the controls from stored values without saving them again: checks the radio of the settings' preset,
    ///     sets the switch, shows or hides the changed line, shows the View rows, the Ground detail row and the Placed
    ///     lighting values.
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
            ShowPlacedLighting(settings);
        }
        finally
        {
            _showing = false;
        }
    }

    /// <summary>
    ///     Shows the View group for the world in this map document:
    ///     the numbers line, each row's choice, cells, word and help text (<see cref="DetailCard" />), and the view's
    ///     limit line when a row passes the view's clamp. The rows are the saved settings' requests; the distance the
    ///     view's memory policy lets it draw is never read (the 3D view says that itself).
    /// </summary>
    /// <param name="settings">The values to show.</param>
    private void ShowRows(ViewerDetailSettings settings)
    {
        var world = _world;
        RuntimeLocalization.SetText(NumbersLine, DetailCard.NumbersKey(world));
        var drawDistance = DetailCard.DrawDistance(settings, world);
        var lodDistance = DetailCard.LodDistance(settings, world);
        double maximum = world is null ? RenderDistanceScale.MaxCells :
            Math.Clamp(world.MaxDrawnUnits / world.CellSize, RenderDistanceScale.MinCells, RenderDistanceScale.MaxCells);
        DrawDistanceCells.Maximum = LodDistanceCells.Maximum = maximum;
        ShowRow(drawDistance, DrawDistanceChoice, DrawDistanceCells, DrawDistanceAmount, DrawDistanceWord);
        ShowRow(lodDistance, LodDistanceChoice, LodDistanceCells, LodDistanceAmount, LodDistanceWord);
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
    ///     order), its resolved cells, slider position, word and help text.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <param name="choice">The row's list.</param>
    /// <param name="cells">The row's slider.</param>
    /// <param name="amount">The resolved cell count.</param>
    /// <param name="word">The row's word.</param>
    private static void ShowRow(DetailCardRow row, ComboBox choice, Slider cells, TextBlock amount, TextBlock word)
    {
        choice.SelectedIndex = DetailCard.Choices(row.Row).ToList().IndexOf(row.Choice);
        cells.Value = Math.Clamp(row.Cells ?? GameDetailValues.OursFullDetailCells, cells.Minimum, cells.Maximum);
        amount.Text = row.Cells is { } shown ? FormatCells(shown) : string.Empty;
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
        var word = DetailCard.GroundDetailWord(settings, _world);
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
    ///     Shows the saved Placed lighting values in the switch and the two number boxes (called under the showing
    ///     guard, so their handlers save nothing). The distance is shown with the two decimals the store keeps.
    /// </summary>
    /// <param name="settings">The values to show.</param>
    private void ShowPlacedLighting(ViewerDetailSettings settings)
    {
        PlacedLightsToggle.IsOn = settings.PlacedLights;
        PlacedLightDistance.Value = Math.Round(settings.PlacedLightDistance, 2);
        PlacedLightLimit.Value = settings.PlacedLightLimit;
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
        ShowStatus(_world?.Game == Core.Games.BethesdaGame.Fallout4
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

        var save = store.SelectPresetAsync(preset);
        // The store made the preset's settings Current at once, with the Placed lighting values it keeps.
        SaveSelection(save, before, store.Current);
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
        var save = store.SelectPresetAsync(store.Current.Preset);
        // As a preset pick: Current is the preset's settings with the Placed lighting values kept.
        SaveSelection(save, before, store.Current);
    }

    /// <summary>
    ///     Shows what a preset selection stored (the store made it Current at once), says whether the open 3D view
    ///     changes, and reports a failed write.
    /// </summary>
    /// <param name="save">The store's write.</param>
    /// <param name="before">The settings before the selection.</param>
    /// <param name="after">The settings the store holds now: the preset's with no row changed, or a saved row's.</param>
    private void SaveSelection(Task<bool> save, ViewerDetailSettings before, ViewerDetailSettings after)
    {
        _lastSave = save;
        Show(after);
        ShowStatus(DetailCard.StatusKey(before, after, _world));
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

        var row = drawDistance ? DetailCard.DrawDistance(store.Current, _world) : DetailCard.LodDistance(store.Current, _world);
        var slider = drawDistance ? DrawDistanceCells : LodDistanceCells;
        var shown = Math.Clamp(row.Cells ?? GameDetailValues.OursFullDetailCells, slider.Minimum, slider.Maximum);
        SaveRow(store, drawDistance,
            DetailCard.ValueOf(choice, shown));
    }

    /// <summary>
    ///     Moving a slider selects Custom and applies that distance to the map.
    /// </summary>
    /// <param name="sender">The row's slider.</param>
    /// <param name="args">The new value.</param>
    private void DistanceCells_ValueChanged(object sender, RangeBaseValueChangedEventArgs args)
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
        var value = DetailCard.ValueOf(DetailChoice.Custom, args.NewValue);
        if (value == current) return;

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
        ShowStatus(DetailCard.StatusKey(before, store.Current, _world));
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
    ///     The Placed lights switch: saves its new value through the store's row change, as the Merged models switch
    ///     is saved; every open 3D view takes it on its next frame.
    /// </summary>
    /// <param name="sender">The switch.</param>
    /// <param name="e">Unused.</param>
    private void PlacedLightsToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (PlacedLightingStore() is not { } store)
        {
            return;
        }

        SavePlacedLighting(store, store.Current with { PlacedLights = PlacedLightsToggle.IsOn });
    }

    /// <summary>
    ///     The Light draw distance box: saves the cells its value stands for
    ///     (<see cref="PlacedLightDetail.DistanceOf" />). Nothing for an emptied box.
    /// </summary>
    /// <param name="sender">The number box.</param>
    /// <param name="args">The new value.</param>
    private void PlacedLightDistance_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (PlacedLightingStore() is not { } store || PlacedLightDetail.DistanceOf(args.NewValue) is not { } cells)
        {
            return;
        }

        SavePlacedLighting(store, store.Current with { PlacedLightDistance = cells });
    }

    /// <summary>
    ///     The Maximum placed lights box: saves the limit its value stands for
    ///     (<see cref="PlacedLightDetail.LimitOf" />). Nothing for an emptied box.
    /// </summary>
    /// <param name="sender">The number box.</param>
    /// <param name="args">The new value.</param>
    private void PlacedLightLimit_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
    {
        if (PlacedLightingStore() is not { } store || PlacedLightDetail.LimitOf(args.NewValue) is not { } limit)
        {
            return;
        }

        SavePlacedLighting(store, store.Current with { PlacedLightLimit = limit });
    }

    /// <summary>
    ///     The store a Placed lighting control saves to, or null while it must not save: the card shows stored values,
    ///     is retired, has no store yet (the controls' starting values are set while the markup loads), or the saved
    ///     values are not loaded. The last one matters here only: the 3D view enables these controls, so one can take
    ///     input before the load, and a save made then would write the defaults over the other rows of the file.
    /// </summary>
    /// <returns>The store, or null.</returns>
    private ViewerDetailSettingsStore? PlacedLightingStore()
    {
        if (_showing || _retired || _store is not { } store || !store.Ready.IsCompletedSuccessfully)
        {
            return null;
        }

        return store;
    }

    /// <summary>
    ///     Saves changed Placed lighting values (the store makes them Current at once and writes only the keys that
    ///     change), says that the 3D view follows, and reports a failed write. Nothing when they are the saved ones.
    /// </summary>
    /// <param name="store">The window's store.</param>
    /// <param name="next">The store's current settings with one Placed lighting value changed.</param>
    private void SavePlacedLighting(ViewerDetailSettingsStore store, ViewerDetailSettings next)
    {
        if (next == store.Current)
        {
            return;
        }

        var save = store.SaveAsync(next);
        _lastSave = save;
        // No row of DetailCard.StatusKey changes: the view reads these values each frame, in every game.
        ShowStatus(_world is null ? null : "Performance_StatusViewLive");
        _lastReport = ReportAsync(save);
    }

    /// <summary>
    ///     Shows one status line (a resource key) and announces it: a TextBlock's text change raises no live region event
    ///     by itself, so the line is raised explicitly, as Shared's thumbnail cache section does.
    /// </summary>
    /// <param name="key">The status text's resource key.</param>
    private void ShowStatus(string? key)
    {
        if (key is null)
        {
            StatusText.Visibility = Visibility.Collapsed;
            return;
        }
        RuntimeLocalization.SetText(StatusText, key);
        StatusText.Visibility = Visibility.Visible;
        var peer = FrameworkElementAutomationPeer.FromElement(StatusText) ??
                   FrameworkElementAutomationPeer.CreatePeerForElement(StatusText);
        peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }
}
