using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     The one resolver of the Performance values (design PERF-SECTION 3.3, PERF-PRESETS 2): pure, headless, the same for
///     the 3D view and the command line.
///     <para>
///         Per applying row, the first layer that has a value wins: (1) a developer environment override, (2) a row
///         changed from the preset (<see cref="DetailSource.Saved" />), (3) the active preset's value
///         (<see cref="DetailSource.Default" />, from <see cref="ViewerDetailPresets.Settings(DetailPreset)" />). A row
///         that does not apply to the game keeps Faithful's value (<c>new ViewerDetailSettings()</c>'s) whatever the
///         preset, with <see cref="ResolvedDetailValue{T}.Applies" /> false. <see cref="ResolvedDetailValue{T}.GameRead" />
///         comes from <see cref="ViewerDetailPresetTable.Current" /> per row and never depends on the preset. Merged
///         models has no environment override, so for it only layers 2 and 3 exist; a later row passes its environment
///         layer first.
///     </para>
/// </summary>
internal static class ViewerDetailResolver
{
    /// <summary>Resolves every row for one game.</summary>
    /// <param name="settings">The saved settings (<see cref="ViewerDetailSettingsStore.Current" />); ignored unless
    ///     <paramref name="mode" /> is <see cref="DetailMode.Saved" />.</param>
    /// <param name="mode">Which settings to start from.</param>
    /// <param name="game">The game being drawn.</param>
    /// <param name="environment">
    ///     Reads an environment variable (production: <c>EnvironmentVariables.Get</c>; tests: a dictionary). No row of
    ///     this step has a developer override, so nothing is read yet; the clutter fade and tree detail overrides read it
    ///     when their rows are added.
    /// </param>
    /// <returns>The resolved values.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="mode" /> is not a member of <see cref="DetailMode" />, or the settings' preset is not a member
    ///     of <see cref="DetailPreset" />.
    /// </exception>
    internal static ResolvedViewerDetail Resolve(
        ViewerDetailSettings settings, DetailMode mode, BethesdaGame game, Func<string, string?> environment)
    {
        return Resolve(settings, mode, game, environment, ViewerDetailPresetTable.Current);
    }

    /// <summary>
    ///     As <see cref="Resolve(ViewerDetailSettings, DetailMode, BethesdaGame, Func{string, string?})" />, with every
    ///     preset value, Faithful's included, and every <see cref="ResolvedDetailValue{T}.GameRead" /> from
    ///     <paramref name="table" />: the test seam, so a test of the layers does not depend on the owner's values.
    /// </summary>
    /// <param name="settings">The saved settings; ignored unless <paramref name="mode" /> is <see cref="DetailMode.Saved" />.</param>
    /// <param name="mode">Which settings to start from.</param>
    /// <param name="game">The game being drawn.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="table">The preset table (production: <see cref="ViewerDetailPresetTable.Current" />).</param>
    /// <returns>The resolved values.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="mode" /> is not a member of <see cref="DetailMode" />, or the settings' preset is not a member
    ///     of <see cref="DetailPreset" />.
    /// </exception>
    internal static ResolvedViewerDetail Resolve(
        ViewerDetailSettings settings, DetailMode mode, BethesdaGame game, Func<string, string?> environment,
        ViewerDetailPresetTable table)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(table);
        var faithful = ViewerDetailPresets.Settings(DetailPreset.Faithful, table);
        var input = mode switch
        {
            DetailMode.Saved => settings,
            DetailMode.Defaults => faithful,
            DetailMode.Performance => ViewerDetailPresets.Settings(DetailPreset.Performance, table),
            DetailMode.Quality => ViewerDetailPresets.Settings(DetailPreset.Quality, table),
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown detail mode.")
        };
        var preset = ViewerDetailPresets.Settings(input.Preset, table);

        return new ResolvedViewerDetail
        {
            Game = game,
            Mode = mode,
            Preset = input.Preset,
            // GameRead comes from the table per row and never from the preset.
            MergedModels = Layer(MergedModelsApplies(game), table.MergedModelsGameRead, faithful.MergedModels,
                (ChangedLayer(input.MergedModels, preset.MergedModels), DetailSource.Saved),
                (PresetLayer(preset.MergedModels), DetailSource.Default))
        };
    }

    /// <summary>
    ///     Whether Merged models applies: Fallout 4 alone. The bake reads <c>WorldRenderCache.UseCombinedObjects</c> for
    ///     Fallout 4 only, and only Fallout 4 publishes a precombined art source; whether Fallout 76 ships merged-model
    ///     data is not read (design PERF-SECTION 9), so it does not apply there.
    /// </summary>
    /// <param name="game">The game.</param>
    /// <returns>True for <see cref="BethesdaGame.Fallout4" />.</returns>
    internal static bool MergedModelsApplies(BethesdaGame game)
    {
        return game == BethesdaGame.Fallout4;
    }

    /// <summary>The changed-row layer: the saved value where it differs from the active preset's value, else no value.</summary>
    private static T? ChangedLayer<T>(T saved, T presetValue) where T : struct, IEquatable<T>
    {
        return saved.Equals(presetValue) ? default(T?) : saved;
    }

    /// <summary>The preset's layer: always has a value, so it is the last layer of an applying row.</summary>
    private static T? PresetLayer<T>(T presetValue) where T : struct
    {
        return presetValue;
    }

    /// <summary>
    ///     The first layer with a value, in precedence order; <paramref name="defaultValue" /> (Faithful's) when the row
    ///     does not apply, or when no layer has a value.
    /// </summary>
    private static ResolvedDetailValue<T> Layer<T>(
        bool applies, bool gameRead, T defaultValue, params ReadOnlySpan<(T? Value, DetailSource Source)> layers)
        where T : struct
    {
        if (!applies)
        {
            return new ResolvedDetailValue<T>(defaultValue, DetailSource.Default, false, false);
        }

        foreach (var (value, source) in layers)
        {
            if (value is { } chosen)
            {
                return new ResolvedDetailValue<T>(chosen, source, true, gameRead);
            }
        }

        return new ResolvedDetailValue<T>(defaultValue, DetailSource.Default, true, gameRead);
    }
}
