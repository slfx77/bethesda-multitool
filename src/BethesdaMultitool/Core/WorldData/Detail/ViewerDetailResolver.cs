using System.Globalization;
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
///         comes from <see cref="ViewerDetailPresetTable.Current" /> per row (for Draw distance, from
///         <see cref="GameDetailValues" /> at Faithful's value) and never depends on the preset. No row has an
///         environment override yet, so only layers 2 and 3 exist; a later step (Trees) may pass its environment layer
///         first.
///     </para>
///     <para>
///         The View rows (Draw distance, LOD distance, Cell LODs; design PERF-P3A 4.6) apply only under
///         <see cref="DetailView.Perspective" /> (<see cref="ViewRowsApply" />). The two signatures without a view pass
///         <see cref="DetailView.Unset" />, so for their callers the View rows never apply and no list, log line or
///         receipt changes with them.
///     </para>
/// </summary>
internal static class ViewerDetailResolver
{
    /// <summary>
    ///     Resolves every row for one game with no view named (<see cref="DetailView.Unset" />): the View rows do not
    ///     apply.
    /// </summary>
    /// <param name="settings">The saved settings (<see cref="ViewerDetailSettingsStore.Current" />); ignored unless
    ///     <paramref name="mode" /> is <see cref="DetailMode.Saved" />.</param>
    /// <param name="mode">Which settings to start from.</param>
    /// <param name="game">The game being drawn.</param>
    /// <param name="environment">
    ///     Reads an environment variable (production: <c>EnvironmentVariables.Get</c>; tests: a dictionary). No row has
    ///     a developer override, so nothing is read: a later step (Trees) may read it; no row reads it yet.
    /// </param>
    /// <returns>The resolved values.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="mode" /> is not a member of <see cref="DetailMode" />, or the settings' preset is not a member
    ///     of <see cref="DetailPreset" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     A View row's value is not one its row takes (<see cref="DetailRowSpec" />).
    /// </exception>
    internal static ResolvedViewerDetail Resolve(
        ViewerDetailSettings settings, DetailMode mode, BethesdaGame game, Func<string, string?> environment)
    {
        return Resolve(settings, mode, game, environment, DetailView.Unset, ViewerDetailPresetTable.Current);
    }

    /// <summary>
    ///     As <see cref="Resolve(ViewerDetailSettings, DetailMode, BethesdaGame, Func{string, string?})" />, with every
    ///     preset value, Faithful's included, and every <see cref="ResolvedDetailValue{T}.GameRead" /> from
    ///     <paramref name="table" />: the test seam, so a test of the layers does not depend on the owner's values.
    ///     No view is named (<see cref="DetailView.Unset" />): the View rows do not apply.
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
    /// <exception cref="ArgumentException">
    ///     A View row's value is not one its row takes (<see cref="DetailRowSpec" />).
    /// </exception>
    internal static ResolvedViewerDetail Resolve(
        ViewerDetailSettings settings, DetailMode mode, BethesdaGame game, Func<string, string?> environment,
        ViewerDetailPresetTable table)
    {
        return Resolve(settings, mode, game, environment, DetailView.Unset, table);
    }

    /// <summary>
    ///     As <see cref="Resolve(ViewerDetailSettings, DetailMode, BethesdaGame, Func{string, string?})" />, for the
    ///     frame <paramref name="view" /> names (design PERF-P3A 4.6): the View rows apply under
    ///     <see cref="DetailView.Perspective" /> in Morrowind to Starfield.
    /// </summary>
    /// <param name="settings">
    ///     The saved settings; ignored unless <paramref name="mode" /> is <see cref="DetailMode.Saved" />.
    /// </param>
    /// <param name="mode">Which settings to start from.</param>
    /// <param name="game">The game being drawn.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="view">The kind of frame the values are resolved for.</param>
    /// <returns>The resolved values.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="mode" /> is not a member of <see cref="DetailMode" />, <paramref name="view" /> is not a
    ///     member of <see cref="DetailView" />, or the settings' preset is not a member of <see cref="DetailPreset" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     A View row's value is not one its row takes (<see cref="DetailRowSpec" />).
    /// </exception>
    internal static ResolvedViewerDetail Resolve(
        ViewerDetailSettings settings, DetailMode mode, BethesdaGame game, Func<string, string?> environment,
        DetailView view)
    {
        return Resolve(settings, mode, game, environment, view, ViewerDetailPresetTable.Current);
    }

    /// <summary>
    ///     The one body of every Resolve: as
    ///     <see cref="Resolve(ViewerDetailSettings, DetailMode, BethesdaGame, Func{string, string?}, DetailView)" />,
    ///     with every preset value and every <see cref="ResolvedDetailValue{T}.GameRead" /> of Merged models from
    ///     <paramref name="table" />.
    /// </summary>
    /// <param name="settings">
    ///     The saved settings; ignored unless <paramref name="mode" /> is <see cref="DetailMode.Saved" />.
    /// </param>
    /// <param name="mode">Which settings to start from.</param>
    /// <param name="game">The game being drawn.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="view">The kind of frame the values are resolved for.</param>
    /// <param name="table">The preset table (production: <see cref="ViewerDetailPresetTable.Current" />).</param>
    /// <returns>The resolved values.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="mode" /> is not a member of <see cref="DetailMode" />, <paramref name="view" /> is not a
    ///     member of <see cref="DetailView" />, or the settings' preset is not a member of <see cref="DetailPreset" />,
    ///     checked in that order.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     A View row's or Ground detail's value is not one its row takes (<see cref="DetailRowSpec" />), checked after
    ///     the preset and for every view.
    /// </exception>
    internal static ResolvedViewerDetail Resolve(
        ViewerDetailSettings settings, DetailMode mode, BethesdaGame game, Func<string, string?> environment,
        DetailView view, ViewerDetailPresetTable table)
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
        if (!Enum.IsDefined(view))
        {
            throw new ArgumentOutOfRangeException(nameof(view), view, "Unknown detail view.");
        }

        var preset = ViewerDetailPresets.Settings(input.Preset, table);
        // A programming error, not a file's: the store, the table and Settings(preset) only make accepted values.
        // Checked for every view, so a bad record fails before any caller names a view.
        if (!DetailRowSpec.DrawDistance.Accepts(input.DrawDistance))
        {
            throw new ArgumentException(
                NotAcceptedMessage(ViewerDetailPresets.DrawDistanceRow, input.DrawDistance), nameof(settings));
        }

        if (!DetailRowSpec.LodDistance.Accepts(input.LodDistance))
        {
            throw new ArgumentException(
                NotAcceptedMessage(ViewerDetailPresets.LodDistanceRow, input.LodDistance), nameof(settings));
        }

        if (!DetailRowSpec.GroundDetail.Accepts(input.GroundDetail))
        {
            throw new ArgumentException(
                NotAcceptedMessage(ViewerDetailPresets.GroundDetailRow, input.GroundDetail), nameof(settings));
        }

        var viewRowsApply = ViewRowsApply(game, view);

        return new ResolvedViewerDetail
        {
            Game = game,
            Mode = mode,
            Preset = input.Preset,
            // GameRead comes from the table per row and never from the preset.
            MergedModels = Layer(MergedModelsApplies(game), table.MergedModelsGameRead, faithful.MergedModels,
                (ChangedLayer(input.MergedModels, preset.MergedModels), DetailSource.Saved),
                (PresetLayer(preset.MergedModels), DetailSource.Default)),
            // The View rows' GameRead: Faithful's Draw distance read in the game's executable (Fallout 4 only); LOD
            // distance's Game value is ours (16 cells) and Cell LODs draws no game's far models, so both are false.
            DrawDistance = Layer(viewRowsApply, DrawDistanceGameRead(game, faithful.DrawDistance),
                faithful.DrawDistance,
                (ChangedLayer(input.DrawDistance, preset.DrawDistance), DetailSource.Saved),
                (PresetLayer(preset.DrawDistance), DetailSource.Default)),
            LodDistance = Layer(viewRowsApply, false, faithful.LodDistance,
                (ChangedLayer(input.LodDistance, preset.LodDistance), DetailSource.Saved),
                (PresetLayer(preset.LodDistance), DetailSource.Default)),
            CellLods = Layer(viewRowsApply && GameDetailValues.DrawsGameFarModels(game), false, faithful.CellLods,
                (ChangedLayer(input.CellLods, preset.CellLods), DetailSource.Saved),
                (PresetLayer(preset.CellLods), DetailSource.Default)),
            // Ground detail's GameRead: the game's level-0 width of 1,024 texels is Read (FO76-CLIPMAP-DRAW r2 2.1).
            GroundDetail = Layer(GroundDetailApplies(game, view), true, faithful.GroundDetail,
                (ChangedLayer(input.GroundDetail, preset.GroundDetail), DetailSource.Saved),
                (PresetLayer(preset.GroundDetail), DetailSource.Default))
        };
    }

    /// <summary>
    ///     Whether Ground detail applies (FO76-CLIPMAP-DRAW r2 7.2): Fallout 76 alone, under
    ///     <see cref="DetailView.Perspective" />. Fallout 76's ground is drawn by the game's five grids only in a
    ///     perspective frame; projection modes, the 3D export, the 2D map and the command-line captures keep the near
    ///     ground (design D11).
    /// </summary>
    /// <param name="game">The game.</param>
    /// <param name="view">The kind of frame.</param>
    /// <returns>True for a perspective frame of Fallout 76.</returns>
    internal static bool GroundDetailApplies(BethesdaGame game, DetailView view)
    {
        return view == DetailView.Perspective && game == BethesdaGame.Fallout76;
    }

    /// <summary>
    ///     Whether Draw distance and LOD distance apply (design PERF-P3A 4.6): Morrowind to Starfield
    ///     (<see cref="BethesdaGame" /> members 1 to 8), under <see cref="DetailView.Perspective" />. Never for
    ///     <see cref="BethesdaGame.Unknown" />, a classic game, an unnamed view or an orthographic capture.
    /// </summary>
    /// <param name="game">The game.</param>
    /// <param name="view">The kind of frame.</param>
    /// <returns>True for a perspective frame of Morrowind to Starfield.</returns>
    internal static bool ViewRowsApply(BethesdaGame game, DetailView view)
    {
        return view == DetailView.Perspective && game is >= BethesdaGame.Morrowind and <= BethesdaGame.Starfield;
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

    /// <summary>
    ///     Draw distance's GameRead: Faithful's value is the game's Low or best file value and that value's use is read
    ///     in the game's executable (<see cref="GameValueLabel.Read" />: Fallout 4 only). Independent of the preset.
    /// </summary>
    private static bool DrawDistanceGameRead(BethesdaGame game, DetailValue faithfulValue)
    {
        // GameDetailValues.DrawDistance takes GameLow or GameBest only, so the kind is checked first.
        return faithfulValue.Kind is DetailValueKind.GameLow or DetailValueKind.GameBest &&
               GameDetailValues.DrawDistance(game, faithfulValue.Kind) is { Label: GameValueLabel.Read };
    }

    /// <summary>The message of a View row value its row does not take, naming the row and the value.</summary>
    private static string NotAcceptedMessage(string row, DetailValue value)
    {
        return $"The {row} value {value.Kind} " +
               $"({value.Number.ToString("0.##", CultureInfo.InvariantCulture)} cells) is not one the row takes.";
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
