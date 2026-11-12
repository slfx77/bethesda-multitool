namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     The Performance card's saved choices (design PERF-SECTION 3.1, PERF-PRESETS 2.1): what the user picked, before
///     the resolver applies the detail mode, the game and any developer override (<see cref="ViewerDetailResolver" />).
///     <para>
///         A preset and one concrete value per row. A row is changed when its value differs from the value of
///         <see cref="Preset" /> (<see cref="ViewerDetailPresets.ChangedRows(ViewerDetailSettings)" />).
///         <c>new ViewerDetailSettings()</c> is Faithful with no row changed: every row starts at Faithful's value in
///         <see cref="ViewerDetailPresetTable.Current" />, so a later step adds a property with its own Faithful value
///         and neither this record's existing members nor the persisted keys of <see cref="ViewerDetailSettingsStore" />
///         change. The store never writes a row whose value equals the active preset's value (the key is removed
///         instead).
///     </para>
/// </summary>
internal sealed record ViewerDetailSettings
{
    /// <summary>
    ///     The preset the rows follow (design PERF-PRESETS 2.1). Persisted as
    ///     <see cref="ViewerDetailSettingsStore.PresetKey" />; absent means Faithful.
    /// </summary>
    public DetailPreset Preset { get; init; } = DetailPreset.Faithful;

    /// <summary>
    ///     Merged models (Fallout 4 only): true draws a cell's precombined shapes in place of the references its XCRI
    ///     lists; false draws every reference from its own model. The default is Faithful's value, Fallout 4's
    ///     bUseCombinedObjects compiled default (FO4-PRECOMBINE H5, Read in Fallout4.exe). Persisted as
    ///     <see cref="ViewerDetailSettingsStore.MergedModelsKey" />.
    /// </summary>
    public bool MergedModels { get; init; } = ViewerDetailPresetTable.Current.MergedModels.Faithful;
}
