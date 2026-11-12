namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     The Performance preset (design PERF-PRESETS 2.1): one stored choice that <see cref="ViewerDetailResolver" />
///     expands into each row's value through <see cref="ViewerDetailPresets" />. Persisted as
///     <see cref="ViewerDetailSettingsStore.PresetKey" /> (absent means Faithful). Members are only appended.
/// </summary>
internal enum DetailPreset
{
    /// <summary>
    ///     The default: the game's own best settings where they are read from its executable; where they are not read
    ///     yet, BMT's choice until read.
    /// </summary>
    Faithful,

    /// <summary>The cheapest settings: the fewest pieces drawn.</summary>
    Performance,

    /// <summary>No stand-in the app knows of and no detail steps: every object draws from its own full model.</summary>
    Quality
}
