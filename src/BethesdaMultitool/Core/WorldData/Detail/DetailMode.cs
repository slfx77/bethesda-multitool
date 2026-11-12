namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     Which settings <see cref="ViewerDetailResolver" /> starts from (design PERF-SECTION 3.3 and 6,
///     PERF-PRESETS 2.4): the saved settings, or one preset with no row changed. Members are only appended.
/// </summary>
internal enum DetailMode
{
    /// <summary>The saved settings the caller passes: the 3D view always resolves with this mode.</summary>
    Saved,

    /// <summary>
    ///     <c>new ViewerDetailSettings()</c>, which is Faithful with no row changed, whatever the caller passes: a
    ///     command-line capture resolves with this mode by default and never reads the saved file, so a capture does not
    ///     change with what someone saved in the app.
    /// </summary>
    Defaults,

    /// <summary>
    ///     The Performance preset with no row changed (<see cref="ViewerDetailPresets.Settings(DetailPreset)" />),
    ///     whatever the caller passes; the saved file is not read.
    /// </summary>
    Performance,

    /// <summary>
    ///     The Quality preset with no row changed (<see cref="ViewerDetailPresets.Settings(DetailPreset)" />), whatever
    ///     the caller passes; the saved file is not read.
    /// </summary>
    Quality
}
