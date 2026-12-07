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
///     <para>
///         The three Placed lighting values (<see cref="PlacedLights" />, <see cref="PlacedLightDistance" />,
///         <see cref="PlacedLightLimit" />) are saved with the rows but are not rows: no preset holds a value for
///         them (<see cref="PlacedLightDetail" />), they are never a changed row, and a preset pick keeps them.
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

    /// <summary>
    ///     Draw distance (design PERF-P3A 4.4): how far away models load in the game, as a game word (the game's Low or
    ///     best preset file) or a number of cells. The default is Faithful's value. Persisted as
    ///     <see cref="ViewerDetailSettingsStore.DrawDistanceKey" />.
    /// </summary>
    public DetailValue DrawDistance { get; init; } = ViewerDetailPresetTable.Current.DrawDistance.Faithful;

    /// <summary>
    ///     LOD distance: where stand-ins begin; nearer, every model is full. The default is Faithful's value. Persisted
    ///     as <see cref="ViewerDetailSettingsStore.LodDistanceKey" />.
    /// </summary>
    public DetailValue LodDistance { get; init; } = ViewerDetailPresetTable.Current.LodDistance.Faithful;

    /// <summary>
    ///     Cell LODs: whether the game's far models for whole cells draw (no game in step P3a). The default is
    ///     Faithful's value. Persisted as <see cref="ViewerDetailSettingsStore.CellLodsKey" />.
    /// </summary>
    public bool CellLods { get; init; } = ViewerDetailPresetTable.Current.CellLods.Faithful;

    /// <summary>
    ///     Ground detail (Fallout 76; FO76-CLIPMAP-DRAW r2 7.2): how far the ground is drawn in full, the width of the
    ///     finest of the game's five ground grids, as the game's width (<see cref="DetailValue.Game" />, about 4 cells)
    ///     or 8, 16, 32 or 64 cells (<see cref="DetailRowSpec.GroundDetail" />; <c>GroundDetail.Level0Width</c>
    ///     gives the grid's width in texels). The default is Faithful's value. Persisted as
    ///     <see cref="ViewerDetailSettingsStore.GroundDetailKey" />.
    /// </summary>
    public DetailValue GroundDetail { get; init; } = ViewerDetailPresetTable.Current.GroundDetail.Faithful;

    /// <summary>
    ///     Placed lights: true lights the 3D view with the placed LIGH point emitters in range. The default is on.
    ///     Persisted as <see cref="ViewerDetailSettingsStore.PlacedLightsKey" />.
    /// </summary>
    public bool PlacedLights { get; init; } = PlacedLightDetail.DefaultEnabled;

    /// <summary>
    ///     Light draw distance: how far from the camera placed lights are taken, in cells from 1 to 256
    ///     (<see cref="PlacedLightDetail.AcceptsDistance" />). The default is 16 cells. Persisted as
    ///     <see cref="ViewerDetailSettingsStore.PlacedLightDistanceKey" />.
    /// </summary>
    public float PlacedLightDistance { get; init; } = PlacedLightDetail.DefaultDistanceCells;

    /// <summary>
    ///     Maximum placed lights: the nearest that many are kept, from 0 to 65,536
    ///     (<see cref="PlacedLightDetail.AcceptsLimit" />); 0, the default, keeps every light in range. Persisted as
    ///     <see cref="ViewerDetailSettingsStore.PlacedLightLimitKey" />.
    /// </summary>
    public int PlacedLightLimit { get; init; } = PlacedLightDetail.DefaultLimit;
}
