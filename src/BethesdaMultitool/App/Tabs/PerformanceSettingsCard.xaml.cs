using System.Globalization;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.WorldData.Detail;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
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
        // Whole cells at the right end too (owner, review page, December 8): 195, not the limit's 195.31.
        var maximum = DetailCard.SliderMaximum(world);
        DrawDistanceCells.Maximum = LodDistanceCells.Maximum = maximum;
        ShowRow(drawDistance, world, DrawDistanceChoice, DrawDistanceCells, DrawDistanceMinimum, DrawDistanceMaximum,
            DrawDistanceValue, DrawDistanceWord);
        ShowRow(lodDistance, world, LodDistanceChoice, LodDistanceCells, LodDistanceMinimum, LodDistanceMaximum,
            LodDistanceValue, LodDistanceWord);
        if (world is not null && DetailCard.ViewLimitKey(drawDistance, lodDistance) is { } limitKey)
        {
            RuntimeLocalization.SetText(ViewLimitLine, limitKey,
                world.MaxDrawnUnits.ToString("N0", CultureInfo.CurrentCulture),
                FormatCells(MathF.Round(world.MaxDrawnUnits / world.CellSize, 1, MidpointRounding.AwayFromZero)));
            ViewLimitLine.Visibility = Visibility.Visible;
        }
        else
        {
            ViewLimitLine.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>
    ///     Shows one View row: the list's item of its choice (the items stand in <see cref="DetailCard.Choices" />
    ///     order), its slider's position and two ends, the line under it and the help text. The line holds the row's
    ///     resolved cells where the word Changed stood (owner, review page, December 7); the preset line above still
    ///     counts the changed rows, and the row's other words (Our choice, Not drawn) follow the cells or stand alone.
    ///     The slider changes in whole-cell steps. A distance stored in game units shows units first and the
    ///     equivalent cell count (<see cref="DetailCard.Amount" />); game presets keep their exact values.
    ///     The help text says the same number as the line.
    /// </summary>
    /// <param name="row">The row.</param>
    /// <param name="world">The open world the row was made for, or null.</param>
    /// <param name="choice">The row's list.</param>
    /// <param name="cells">The row's slider.</param>
    /// <param name="minimum">The slider's left end.</param>
    /// <param name="maximum">The slider's right end.</param>
    /// <param name="amount">The value on the line under the slider.</param>
    /// <param name="word">The optional secondary status on the same line.</param>
    private static void ShowRow(DetailCardRow row, DetailWorld? world, ComboBox choice, Slider cells,
        TextBlock minimum, TextBlock maximum, Run amount, Run word)
    {
        choice.SelectedIndex = DetailCard.Choices(row.Row).ToList().IndexOf(row.Choice);
        cells.Value = Math.Clamp(row.Cells ?? GameDetailValues.OursFullDetailCells, cells.Minimum, cells.Maximum);
        ShowEnds(cells, minimum, maximum, DetailCard.UsesGameUnits(row.Row, world) ? world!.CellSize : null);
        var wordKey = row.Word == DetailRowWord.Changed ? null : DetailCard.WordKey(row.Word);
        var number = DetailCard.Amount(row, world) is { } shown ? AmountText(shown) : null;
        ShowAmount(cells, amount, word, number, wordKey);

        ShowHelp(choice, row, number);
        ShowHelp(cells, row, number);
    }

    /// <summary>A slider's two ends, in the setting's own units.</summary>
    /// <param name="slider">The slider.</param>
    /// <param name="minimum">The left end's text.</param>
    /// <param name="maximum">The right end's text.</param>
    /// <param name="cellSize">The game's cell size for a unit-based row, or null for cell and count rows.</param>
    private static void ShowEnds(Slider slider, TextBlock minimum, TextBlock maximum, float? cellSize = null)
    {
        if (cellSize is { } size)
        {
            RuntimeLocalization.SetText(minimum, "Performance_Units", (slider.Minimum * size).ToString("N0", CultureInfo.CurrentCulture));
            RuntimeLocalization.SetText(maximum, "Performance_Units", (slider.Maximum * size).ToString("N0", CultureInfo.CurrentCulture));
            return;
        }

        RuntimeLocalization.SetRaw(minimum, TextBlock.TextProperty, FormatCells((float)slider.Minimum));
        RuntimeLocalization.SetRaw(maximum, TextBlock.TextProperty, FormatCells((float)slider.Maximum));
    }

    /// <summary>Shows a distance and optional secondary status, using the active display language.</summary>
    private static void ShowAmount(Slider slider, Run amount, Run word,
        Func<Slfx77.Multitool.Core.Localization.IStringCatalog, string>? value, string? wordKey)
    {
        // Runs have no visual parent for the localization controller's lookup.
        RuntimeLocalization.InheritContext(amount, slider);
        RuntimeLocalization.InheritContext(word, slider);
        RuntimeLocalization.Bind(amount, Run.TextProperty, catalog => value?.Invoke(catalog) ?? string.Empty);
        RuntimeLocalization.Bind(word, Run.TextProperty, catalog => wordKey is null ? string.Empty
            : value is null ? catalog.GetString(wordKey)
            : catalog.Format("Performance_WordAfterValue", catalog.GetString(wordKey)));
    }

    /// <summary>"1 cell" or "16 cells", the number in <see cref="FormatCells" />'s form.</summary>
    /// <param name="cells">The cells.</param>
    /// <returns>The text in a catalog.</returns>
    private static Func<Slfx77.Multitool.Core.Localization.IStringCatalog, string> CellsText(float cells)
    {
        return catalog => cells == 1f
            ? catalog.GetString("Performance_ValueOneCell")
            : catalog.Format("Performance_ValueCells", FormatCells(cells));
    }

    /// <summary>
    ///     An authored game distance uses units first and gives the cell count in parentheses.
    /// </summary>
    /// <param name="amount">The row's number.</param>
    /// <returns>The text in a catalog.</returns>
    private static Func<Slfx77.Multitool.Core.Localization.IStringCatalog, string> AmountText(DetailRowAmount amount)
    {
        if (amount.GameUnits is not { } units)
        {
            return CellsText(amount.Cells);
        }

        var cells = CellsText(MathF.Round(amount.Cells, 1, MidpointRounding.AwayFromZero));
        return catalog => catalog.Format("Performance_ValueWholeCells", units.ToString("N0", catalog.Culture), cells(catalog));
    }

    /// <summary>"All lights", "1 light" or "N lights" for the Maximum placed lights row (0 is all).</summary>
    /// <param name="limit">The limit.</param>
    /// <returns>The text in a catalog.</returns>
    private static Func<Slfx77.Multitool.Core.Localization.IStringCatalog, string> LightsText(int limit)
    {
        return catalog => limit switch
        {
            0 => catalog.GetString("Performance_ValueAllLights"),
            1 => catalog.GetString("Performance_ValueOneLight"),
            _ => catalog.Format("Performance_ValueLights", limit.ToString("N0", CultureInfo.CurrentCulture))
        };
    }

    /// <summary>
    ///     Sets a row control's help text for Narrator (<see cref="DetailCard.HelpKey" />, formatted with the number
    ///     the line under the slider shows, so Narrator says "125,000 units (30.5 cells)" as the line
    ///     does), or clears it when the row has none (addendum of November 15, S4-2).
    /// </summary>
    /// <param name="control">The row's list or slider.</param>
    /// <param name="row">The row.</param>
    /// <param name="number">The line's number (<see cref="AmountText" />), or null when the row has none.</param>
    private static void ShowHelp(DependencyObject control, DetailCardRow row,
        Func<Slfx77.Multitool.Core.Localization.IStringCatalog, string>? number)
    {
        if (DetailCard.HelpKey(row.Row, row.Choice, row.Word, row.Cells) is not { } key)
        {
            RuntimeLocalization.SetRaw(control, AutomationProperties.HelpTextProperty, null);
            return;
        }

        if (number is not null)
        {
            RuntimeLocalization.Bind(control, AutomationProperties.HelpTextProperty,
                catalog => catalog.Format(key, number(catalog)));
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
    ///     Shows the saved Placed lighting values in the switch and the two sliders, then their end labels and value
    ///     lines (called under the showing guard, so their handlers save nothing). The distance is shown with the two
    ///     decimals the store keeps.
    /// </summary>
    /// <param name="settings">The values to show.</param>
    private void ShowPlacedLighting(ViewerDetailSettings settings)
    {
        PlacedLightsToggle.IsOn = settings.PlacedLights;
        PlacedLightDistance.Value = Math.Round(settings.PlacedLightDistance, 2);
        PlacedLightLimit.Value = settings.PlacedLightLimit;
        ShowLightLines();
    }

    /// <summary>The two light sliders' ends and the value lines under them, as the sliders stand now.</summary>
    private void ShowLightLines()
    {
        // A slider's ValueChanged can arrive while the markup loads, before the texts after it exist.
        if (PlacedLightDistanceAmount is null || PlacedLightLimitAmount is null) return;
        ShowEnds(PlacedLightDistance, PlacedLightDistanceMinimum, PlacedLightDistanceMaximum);
        ShowEnds(PlacedLightLimit, PlacedLightLimitMinimum, PlacedLightLimitMaximum);
        RuntimeLocalization.Bind(PlacedLightDistanceAmount, TextBlock.TextProperty,
            CellsText((float)Math.Round(PlacedLightDistance.Value, 2)));
        RuntimeLocalization.Bind(PlacedLightLimitAmount, TextBlock.TextProperty, LightsText((int)PlacedLightLimit.Value));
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
    ///     changes. Custom starts from the row's cells, else 16 cells (GameDetailValues.OursFullDetailCells), and
    ///     <see cref="DetailCard.ValueOf" /> makes them whole (New Vegas's 30.52 cells start Custom at 31).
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
        if (_showing || _retired || sender is not Slider slider) return;
        var drawDistance = ReferenceEquals(slider, DrawDistanceCells);
        if (!drawDistance && !ReferenceEquals(sender, LodDistanceCells)) return;

        var value = DetailCard.ValueOf(DetailChoice.Custom, args.NewValue);
        // Follow the thumb in the same units as the saved distance, including while a save is pending.
        var amount = drawDistance ? DrawDistanceValue : LodDistanceValue;
        var word = drawDistance ? DrawDistanceWord : LodDistanceWord;
        if (amount is not null && word is not null)
        {
            var row = drawDistance ? ViewerDetailPresets.DrawDistanceRow : ViewerDetailPresets.LodDistanceRow;
            var units = DetailCard.UsesGameUnits(row, _world) ? value.Number * _world!.CellSize : (float?)null;
            ShowAmount(slider, amount, word, AmountText(new DetailRowAmount(value.Number, units)), null);
        }
        if (_store is not { } store) return;
        var current = drawDistance ? store.Current.DrawDistance : store.Current.LodDistance;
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
    ///     The Light draw distance slider: shows its value and saves the cells it stands for
    ///     (<see cref="PlacedLightDetail.DistanceOf" />).
    /// </summary>
    /// <param name="sender">The slider.</param>
    /// <param name="args">The new value.</param>
    private void PlacedLightDistance_ValueChanged(object sender, RangeBaseValueChangedEventArgs args)
    {
        ShowLightLines();
        if (PlacedLightingStore() is not { } store || PlacedLightDetail.DistanceOf(args.NewValue) is not { } cells)
        {
            return;
        }

        SavePlacedLighting(store, store.Current with { PlacedLightDistance = cells });
    }

    /// <summary>
    ///     The Maximum placed lights slider: shows its value and saves the limit it stands for
    ///     (<see cref="PlacedLightDetail.LimitOf" />).
    /// </summary>
    /// <param name="sender">The slider.</param>
    /// <param name="args">The new value.</param>
    private void PlacedLightLimit_ValueChanged(object sender, RangeBaseValueChangedEventArgs args)
    {
        ShowLightLines();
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
