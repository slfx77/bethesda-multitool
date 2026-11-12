namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     The three presets' values (design PERF-PRESETS 2 and 3) and the lists the log and the receipt print. A preset
///     holds one value per row for every game; the resolver turns it into each game's value and
///     <see cref="ResolvedDetailValue{T}.Applies" />. The values themselves live in one place,
///     <see cref="ViewerDetailPresetTable.Current" />; the overloads that take a table are the test seam for a preset
///     whose contents change in a later build.
/// </summary>
internal static class ViewerDetailPresets
{
    /// <summary>The Merged models row's name in <see cref="ChangedRows(ViewerDetailSettings)" />, the log and the receipt.</summary>
    internal const string MergedModelsRow = "MergedModels";

    private const string NotTracedUnderQuality = "NiLODNode children, Oblivion's grass fade";

    /// <summary>The settings of <paramref name="preset" /> with no row changed, from <see cref="ViewerDetailPresetTable.Current" />.</summary>
    /// <param name="preset">The preset.</param>
    /// <returns>The preset's settings; Faithful's equal <c>new ViewerDetailSettings()</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="preset" /> is not a member of <see cref="DetailPreset" />.</exception>
    internal static ViewerDetailSettings Settings(DetailPreset preset)
    {
        return Settings(preset, ViewerDetailPresetTable.Current);
    }

    /// <summary>The settings of <paramref name="preset" /> with no row changed, from <paramref name="table" />.</summary>
    /// <param name="preset">The preset.</param>
    /// <param name="table">The preset table (production: <see cref="ViewerDetailPresetTable.Current" />).</param>
    /// <returns>The preset's settings, <see cref="ViewerDetailSettings.Preset" /> included.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="preset" /> is not a member of <see cref="DetailPreset" />.</exception>
    internal static ViewerDetailSettings Settings(DetailPreset preset, ViewerDetailPresetTable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return new ViewerDetailSettings
        {
            Preset = preset,
            MergedModels = Pick(table.MergedModels, preset)
        };
    }

    /// <summary>
    ///     The rows of <paramref name="settings" /> whose value differs from its preset's value in
    ///     <see cref="ViewerDetailPresetTable.Current" />, by row name in row order, whether or not the row applies to a
    ///     game: what the card counts as changed.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>The changed rows' names; empty when every row follows the preset.</returns>
    internal static IReadOnlyList<string> ChangedRows(ViewerDetailSettings settings)
    {
        return ChangedRows(settings, ViewerDetailPresetTable.Current);
    }

    /// <summary>
    ///     The rows of <paramref name="settings" /> whose value differs from its preset's value in <paramref name="table" />,
    ///     by row name in row order.
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <param name="table">The preset table (production: <see cref="ViewerDetailPresetTable.Current" />).</param>
    /// <returns>The changed rows' names; empty when every row follows the preset.</returns>
    internal static IReadOnlyList<string> ChangedRows(ViewerDetailSettings settings, ViewerDetailPresetTable table)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(table);
        var preset = Settings(settings.Preset, table);
        var rows = new List<string>();
        if (settings.MergedModels != preset.MergedModels)
        {
            rows.Add(MergedModelsRow);
        }

        return rows;
    }

    /// <summary>
    ///     The applying rows whose value is a changed row's (<see cref="DetailSource.Saved" />), by row name in row order:
    ///     <c>detail.changedRows</c> of a receipt and "rows changed" of the first-resolve log line. A changed row that does
    ///     not apply to <see cref="ResolvedViewerDetail.Game" /> is not listed, so a receipt of a game the row does not
    ///     touch does not change with it.
    /// </summary>
    /// <param name="resolved">The resolved values.</param>
    /// <returns>The row names; empty when every applying row follows the preset.</returns>
    internal static IReadOnlyList<string> ChangedRows(ResolvedViewerDetail resolved)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        var rows = new List<string>();
        if (resolved.MergedModels is { Applies: true, Source: DetailSource.Saved })
        {
            rows.Add(MergedModelsRow);
        }

        return rows;
    }

    /// <summary>
    ///     The applying rows whose game value is read (<see cref="ResolvedDetailValue{T}.GameRead" />) and whose value
    ///     differs from Faithful's (the game's), by row name in row order: "unlike the game" of the first-resolve log line.
    /// </summary>
    /// <param name="resolved">The resolved values.</param>
    /// <returns>The row names; empty when every such row draws as the game does.</returns>
    internal static IReadOnlyList<string> UnlikeTheGame(ResolvedViewerDetail resolved)
    {
        return UnlikeTheGame(resolved, ViewerDetailPresetTable.Current);
    }

    /// <summary>As <see cref="UnlikeTheGame(ResolvedViewerDetail)" />, with Faithful's values from <paramref name="table" />.</summary>
    /// <param name="resolved">The resolved values.</param>
    /// <param name="table">The preset table the values were resolved with (production: <see cref="ViewerDetailPresetTable.Current" />).</param>
    /// <returns>The row names; empty when every such row draws as the game does.</returns>
    internal static IReadOnlyList<string> UnlikeTheGame(ResolvedViewerDetail resolved, ViewerDetailPresetTable table)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        var faithful = Settings(DetailPreset.Faithful, table);
        var rows = new List<string>();
        if (resolved.MergedModels is { Applies: true, GameRead: true } mergedModels &&
            mergedModels.Value != faithful.MergedModels)
        {
            rows.Add(MergedModelsRow);
        }

        return rows;
    }

    /// <summary>
    ///     The applying rows whose game value is not read (<see cref="ResolvedDetailValue{T}.GameRead" /> false), by row
    ///     name in row order: "not read from the game yet" of the first-resolve log line. Independent of the preset.
    /// </summary>
    /// <param name="resolved">The resolved values.</param>
    /// <returns>The row names; empty when every applying row's game value is read.</returns>
    internal static IReadOnlyList<string> NotReadFromTheGame(ResolvedViewerDetail resolved)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        var rows = new List<string>();
        if (resolved.MergedModels is { Applies: true, GameRead: false })
        {
            rows.Add(MergedModelsRow);
        }

        return rows;
    }

    /// <summary>
    ///     The log line written once per world load when the values are first resolved (design PERF-PRESETS 7):
    ///     <c>[Performance] {game}: preset {name}; rows changed: {names or none}; unlike the game: {names or none}; not
    ///     read from the game yet: {names or none}</c>, and under Quality <c>; not traced: NiLODNode children, Oblivion's
    ///     grass fade</c>.
    /// </summary>
    /// <param name="resolved">The resolved values.</param>
    /// <returns>The line.</returns>
    internal static string FirstResolveLine(ResolvedViewerDetail resolved)
    {
        return FirstResolveLine(resolved, ViewerDetailPresetTable.Current);
    }

    /// <summary>As <see cref="FirstResolveLine(ResolvedViewerDetail)" />, with Faithful's values from <paramref name="table" />.</summary>
    /// <param name="resolved">The resolved values.</param>
    /// <param name="table">The preset table the values were resolved with (production: <see cref="ViewerDetailPresetTable.Current" />).</param>
    /// <returns>The line.</returns>
    internal static string FirstResolveLine(ResolvedViewerDetail resolved, ViewerDetailPresetTable table)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        var line = $"[Performance] {resolved.Game}: preset {resolved.Preset}; " +
                   $"rows changed: {Names(ChangedRows(resolved))}; " +
                   $"unlike the game: {Names(UnlikeTheGame(resolved, table))}; " +
                   $"not read from the game yet: {Names(NotReadFromTheGame(resolved))}";
        return resolved.Preset == DetailPreset.Quality ? line + "; not traced: " + NotTracedUnderQuality : line;
    }

    /// <summary>
    ///     The 3D view's line when its Fallout 4 references draw unlike <c>render world</c>, whose default is Faithful
    ///     (design PERF-PRESETS 4): an applying Merged models value that is off while Faithful's is on, whatever its
    ///     source. Names the preset.
    /// </summary>
    /// <param name="resolved">The resolved values.</param>
    /// <returns>The line, or null when the references draw as <c>render world</c> draws them by default.</returns>
    internal static string? UnlikeRenderWorldLine(ResolvedViewerDetail resolved)
    {
        return UnlikeRenderWorldLine(resolved, ViewerDetailPresetTable.Current);
    }

    /// <summary>As <see cref="UnlikeRenderWorldLine(ResolvedViewerDetail)" />, with Faithful's values from <paramref name="table" />.</summary>
    /// <param name="resolved">The resolved values.</param>
    /// <param name="table">The preset table the values were resolved with (production: <see cref="ViewerDetailPresetTable.Current" />).</param>
    /// <returns>The line, or null when the references draw as <c>render world</c> draws them by default.</returns>
    internal static string? UnlikeRenderWorldLine(ResolvedViewerDetail resolved, ViewerDetailPresetTable table)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        if (resolved.MergedModels is not { Applies: true, Value: false } ||
            !Settings(DetailPreset.Faithful, table).MergedModels)
        {
            return null;
        }

        return $"WorldView3DControl: Merged models off ({resolved.Preset}); Fallout 4 references draw from their own " +
               "models, unlike render world.";
    }

    /// <summary>One row's value under <paramref name="preset" />.</summary>
    private static T Pick<T>((T Faithful, T Performance, T Quality) row, DetailPreset preset)
    {
        return preset switch
        {
            DetailPreset.Faithful => row.Faithful,
            DetailPreset.Performance => row.Performance,
            DetailPreset.Quality => row.Quality,
            _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Unknown detail preset.")
        };
    }

    /// <summary>The names joined with ", ", or <c>none</c>.</summary>
    private static string Names(IReadOnlyList<string> rows)
    {
        return rows.Count == 0 ? "none" : string.Join(", ", rows);
    }
}

/// <summary>
///     The preset table (design PERF-PRESETS 3): per row, its value under Faithful, Performance and Quality, and whether
///     the game's own value for the row (Faithful's) is read from its executable. <see cref="Current" /> is the one place
///     the values are written; <c>ViewerDetailPresetsTests.OwnerTable</c> holds them as literals and T1 compares the
///     two. Every other test passes its own table through the overloads that take one, or builds its expectation from
///     <c>OwnerTable</c>, so a change of a Performance or a Quality value is these two edits. A change of a Faithful
///     value also changes P1's pins (the command line's and the 3D view's default picture), as design PERF-PRESETS 2.4
///     requires. A later step adds its row as a new required property.
/// </summary>
internal sealed record ViewerDetailPresetTable
{
    /// <summary>
    ///     The table this build draws with. The labels of each value (Read, Inferred, the owner's choice) are in
    ///     design PERF-PRESETS 3 and the package that last changed it; the values are written here only.
    /// </summary>
    internal static readonly ViewerDetailPresetTable Current = new()
    {
        MergedModels = (Faithful: true, Performance: true, Quality: false),
        MergedModelsGameRead = true
    };

    /// <summary>Merged models (Fallout 4) under each preset.</summary>
    public required (bool Faithful, bool Performance, bool Quality) MergedModels { get; init; }

    /// <summary>
    ///     Whether Fallout 4's own Merged models value (bUseCombinedObjects) is read; the same under every preset
    ///     (<see cref="ResolvedDetailValue{T}.GameRead" />).
    /// </summary>
    public required bool MergedModelsGameRead { get; init; }
}
