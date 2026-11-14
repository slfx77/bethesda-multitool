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

    /// <summary>
    ///     The Draw distance row's name (design PERF-P3A 4.5). Rows run in this order in every list and key:
    ///     MergedModels, DrawDistance, LodDistance, CellLods.
    /// </summary>
    internal const string DrawDistanceRow = "DrawDistance";

    /// <summary>The LOD distance row's name.</summary>
    internal const string LodDistanceRow = "LodDistance";

    /// <summary>The Cell LODs row's name.</summary>
    internal const string CellLodsRow = "CellLods";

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
            MergedModels = Pick(table.MergedModels, preset),
            DrawDistance = Pick(table.DrawDistance, preset),
            LodDistance = Pick(table.LodDistance, preset),
            CellLods = Pick(table.CellLods, preset)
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

        // The View rows compare the chosen values (kind and number), not the distances they give in a game: a value
        // the user picked stays theirs if a later read changes the game's number (design PERF-P3A 4.5).
        if (settings.DrawDistance != preset.DrawDistance)
        {
            rows.Add(DrawDistanceRow);
        }

        if (settings.LodDistance != preset.LodDistance)
        {
            rows.Add(LodDistanceRow);
        }

        if (settings.CellLods != preset.CellLods)
        {
            rows.Add(CellLodsRow);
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

        if (resolved.DrawDistance is { Applies: true, Source: DetailSource.Saved })
        {
            rows.Add(DrawDistanceRow);
        }

        if (resolved.LodDistance is { Applies: true, Source: DetailSource.Saved })
        {
            rows.Add(LodDistanceRow);
        }

        if (resolved.CellLods is { Applies: true, Source: DetailSource.Saved })
        {
            rows.Add(CellLodsRow);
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
///     requires. A later step adds its row as a new required property. The View rows' game numbers and labels are in
///     <see cref="GameDetailValues" />; this table holds the words.
/// </summary>
internal sealed record ViewerDetailPresetTable
{
    /// <summary>
    ///     The table this build draws with. The labels of each value (Read, Inferred, the owner's choice) are in
    ///     design PERF-PRESETS 3 and the package that last changed it; the values are written here only. The View rows
    ///     are the owner's table of November 13 (design PERF-P3A 5.1).
    /// </summary>
    internal static readonly ViewerDetailPresetTable Current = new()
    {
        MergedModels = (Faithful: true, Performance: true, Quality: false),
        MergedModelsGameRead = true,
        DrawDistance = (Faithful: DetailValue.Best, Performance: DetailValue.Low, Quality: DetailValue.Best),
        LodDistance = (Faithful: DetailValue.Game, Performance: DetailValue.Game, Quality: DetailValue.Never),
        CellLods = (Faithful: true, Performance: true, Quality: false)
    };

    /// <summary>Merged models (Fallout 4) under each preset.</summary>
    public required (bool Faithful, bool Performance, bool Quality) MergedModels { get; init; }

    /// <summary>
    ///     Whether Fallout 4's own Merged models value (bUseCombinedObjects) is read; the same under every preset
    ///     (<see cref="ResolvedDetailValue{T}.GameRead" />).
    /// </summary>
    public required bool MergedModelsGameRead { get; init; }

    /// <summary>Draw distance under each preset: a game word or a number of cells.</summary>
    public required (DetailValue Faithful, DetailValue Performance, DetailValue Quality) DrawDistance { get; init; }

    /// <summary>LOD distance under each preset.</summary>
    public required (DetailValue Faithful, DetailValue Performance, DetailValue Quality) LodDistance { get; init; }

    /// <summary>Cell LODs under each preset.</summary>
    public required (bool Faithful, bool Performance, bool Quality) CellLods { get; init; }
}
