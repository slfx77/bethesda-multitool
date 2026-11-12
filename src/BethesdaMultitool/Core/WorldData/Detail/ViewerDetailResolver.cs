using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     The one resolver of the Performance values (design PERF-SECTION 3.3): pure, headless, the same for the 3D view and
///     the command line.
///     <para>
///         Per row, the first layer that has a value wins: (1) a developer environment override, (2) Full detail's forced
///         value, (3) a saved value that differs from the default, (4) the default. A row that does not apply to the game
///         is its default with <see cref="ResolvedDetailValue{T}.Applies" /> false. Merged models has no environment
///         override and Full detail does not exist yet, so for it only layers 3 and 4 exist; a later step inserts its
///         layer into the row's list in that order, and with Full detail off (its default) every result here stays the
///         same.
///     </para>
/// </summary>
internal static class ViewerDetailResolver
{
    private static readonly ViewerDetailSettings Defaults = new();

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
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="mode" /> is not a member of <see cref="DetailMode" />.</exception>
    internal static ResolvedViewerDetail Resolve(
        ViewerDetailSettings settings, DetailMode mode, BethesdaGame game, Func<string, string?> environment)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(environment);
        var input = mode switch
        {
            DetailMode.Saved => settings,
            DetailMode.Defaults => Defaults,
            _ => throw new ArgumentOutOfRangeException(nameof(mode), mode, "Unknown detail mode.")
        };

        return new ResolvedViewerDetail
        {
            Game = game,
            Mode = mode,
            // bUseCombinedObjects' default is the engine's compiled 1 (FO4-PRECOMBINE H5, Read): gameRead true.
            MergedModels = Layer(MergedModelsApplies(game), gameRead: true, Defaults.MergedModels,
                (SavedLayer(input.MergedModels, Defaults.MergedModels), DetailSource.Saved))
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

    /// <summary>The saved layer: the saved value where it differs from the default, else no value.</summary>
    private static T? SavedLayer<T>(T saved, T defaultValue) where T : struct, IEquatable<T>
    {
        return saved.Equals(defaultValue) ? default(T?) : saved;
    }

    /// <summary>The first layer with a value, in precedence order; the default when none has one or the row does not apply.</summary>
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
