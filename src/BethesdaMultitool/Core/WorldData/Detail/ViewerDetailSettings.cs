namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     The Performance card's saved choices (design PERF-SECTION 3.1): what the user picked, before the resolver applies
///     the detail mode, the game and any developer override (<see cref="ViewerDetailResolver" />).
///     <para>
///         <c>new ViewerDetailSettings()</c> is the defaults. Every property starts at its default, so a later step adds
///         a property with its own default and neither this record's existing members nor the persisted keys of
///         <see cref="ViewerDetailSettingsStore" /> change. The store never writes a property whose value equals its
///         default (the key is removed instead).
///     </para>
/// </summary>
internal sealed record ViewerDetailSettings
{
    /// <summary>
    ///     Merged models (Fallout 4 only): true draws a cell's precombined shapes in place of the references its XCRI
    ///     lists; false draws every reference from its own model. The default, true, is Fallout 4's bUseCombinedObjects
    ///     compiled default 1 (FO4-PRECOMBINE H5, Read in Fallout4.exe). Persisted as
    ///     <see cref="ViewerDetailSettingsStore.MergedModelsKey" />.
    /// </summary>
    public bool MergedModels { get; init; } = true;
}
