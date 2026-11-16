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
    ///     MergedModels, DrawDistance, LodDistance, CellLods, GroundDetail.
    /// </summary>
    internal const string DrawDistanceRow = "DrawDistance";

    /// <summary>The LOD distance row's name.</summary>
    internal const string LodDistanceRow = "LodDistance";

    /// <summary>The Cell LODs row's name.</summary>
    internal const string CellLodsRow = "CellLods";

    /// <summary>The Ground detail row's name (Fallout 76; FO76-CLIPMAP-DRAW r2 7.2): last in every list.</summary>
    internal const string GroundDetailRow = "GroundDetail";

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
            CellLods = Pick(table.CellLods, preset),
            GroundDetail = Pick(table.GroundDetail, preset)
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

        if (settings.GroundDetail != preset.GroundDetail)
        {
            rows.Add(GroundDetailRow);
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

        if (resolved.GroundDetail is { Applies: true, Source: DetailSource.Saved })
        {
            rows.Add(GroundDetailRow);
        }

        return rows;
    }

    /// <summary>
    ///     The applying rows whose game value is read (<see cref="ResolvedDetailValue{T}.GameRead" />) and whose value
    ///     differs from Faithful's (the game's), by row name in row order: "unlike the game" of the first-resolve log line.
    ///     The rows are Merged models and the View rows, Draw distance, LOD distance and Cell LODs (design PERF-P3B
    ///     4.3), which apply only under a perspective view. Today Draw distance's game value is read in Fallout 4
    ///     alone, and LOD distance's and Cell LODs' in no game, so those two are never listed until a read makes their
    ///     GameRead true. Ground detail (Fallout 76, perspective) comes last: its game value is read, so it is listed
    ///     whenever its value is above the game's width (Quality's 64 cells).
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

        if (resolved.DrawDistance is { Applies: true, GameRead: true } drawDistance &&
            drawDistance.Value != faithful.DrawDistance)
        {
            rows.Add(DrawDistanceRow);
        }

        if (resolved.LodDistance is { Applies: true, GameRead: true } lodDistance &&
            lodDistance.Value != faithful.LodDistance)
        {
            rows.Add(LodDistanceRow);
        }

        if (resolved.CellLods is { Applies: true, GameRead: true } cellLods &&
            cellLods.Value != faithful.CellLods)
        {
            rows.Add(CellLodsRow);
        }

        if (resolved.GroundDetail is { Applies: true, GameRead: true } groundDetail &&
            groundDetail.Value != faithful.GroundDetail)
        {
            rows.Add(GroundDetailRow);
        }

        return rows;
    }

    /// <summary>
    ///     The applying rows whose game value is not read (<see cref="ResolvedDetailValue{T}.GameRead" /> false), by row
    ///     name in row order: "not read from the game yet" of the first-resolve log line. Independent of the preset.
    ///     The rows are Merged models and the View rows, Draw distance, LOD distance and Cell LODs (design PERF-P3B
    ///     4.3), which apply only under a perspective view.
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

        if (resolved.DrawDistance is { Applies: true, GameRead: false })
        {
            rows.Add(DrawDistanceRow);
        }

        if (resolved.LodDistance is { Applies: true, GameRead: false })
        {
            rows.Add(LodDistanceRow);
        }

        if (resolved.CellLods is { Applies: true, GameRead: false })
        {
            rows.Add(CellLodsRow);
        }

        // Ground detail's game value is read wherever it applies, so it is never listed today; kept for a later read.
        if (resolved.GroundDetail is { Applies: true, GameRead: false })
        {
            rows.Add(GroundDetailRow);
        }

        return rows;
    }

    /// <summary>
    ///     The log line written once per world load when the values are first resolved (design PERF-PRESETS 7):
    ///     <c>[Performance] {game}: preset {name}; rows changed: {names or none}; unlike the game: {names or none}; not
    ///     read from the game yet: {names or none}</c>, and under Quality <c>; not traced: NiLODNode children, Oblivion's
    ///     grass fade</c>. The lists hold Merged models, the View rows (design PERF-P3B 4.3) and Ground detail (Fallout
    ///     76 only), which apply only under a perspective view. In "not read from the game yet" each View row carries
    ///     in brackets where FAITHFUL's value
    ///     comes from (the same source as the row's GameRead), not the value the row now holds:
    ///     <c>DrawDistance (game value)</c> where Faithful's value is a game word and the game has that file value
    ///     (Inferred or ValueOnly; a Read value is never in this list), else <c>DrawDistance (our choice)</c>;
    ///     <c>LodDistance (our choice)</c> and <c>CellLods (our choice)</c>; Merged models and Ground detail have no
    ///     bracket. So Skyrim
    ///     with a saved Draw distance of 40 cells still prints <c>DrawDistance (game value)</c>; the drawn distance is
    ///     in the receipt.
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
        ArgumentNullException.ThrowIfNull(table);
        var notRead = NotReadFromTheGame(resolved).Select(row => NotReadName(resolved, row, table)).ToList();
        var line = $"[Performance] {resolved.Game}: preset {resolved.Preset}; " +
                   $"rows changed: {Names(ChangedRows(resolved))}; " +
                   $"unlike the game: {Names(UnlikeTheGame(resolved, table))}; " +
                   $"not read from the game yet: {Names(notRead)}";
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

    /// <summary>
    ///     A row's name in "not read from the game yet" (design PERF-P3B 4.3): Merged models bare; Draw distance with
    ///     <c>(game value)</c> where Faithful's value in <paramref name="table" /> is a game word and
    ///     <see cref="GameDetailValues.DrawDistance" /> has that value for the game, else <c>(our choice)</c>; LOD
    ///     distance and Cell LODs with <c>(our choice)</c> (LOD distance's Game value is ours: 16 cells, or D); Ground
    ///     detail bare (never listed while its GameRead is true; named so the switch cannot throw if that changes).
    /// </summary>
    private static string NotReadName(ResolvedViewerDetail resolved, string row, ViewerDetailPresetTable table)
    {
        // GameDetailValues.DrawDistance takes GameLow or GameBest only, so the kind is checked first.
        var faithful = Settings(DetailPreset.Faithful, table).DrawDistance;
        var gameValue = faithful.Kind is DetailValueKind.GameLow or DetailValueKind.GameBest &&
                        GameDetailValues.DrawDistance(resolved.Game, faithful.Kind) is not null;
        return row switch
        {
            MergedModelsRow => row,
            DrawDistanceRow => row + (gameValue ? " (game value)" : " (our choice)"),
            LodDistanceRow or CellLodsRow => row + " (our choice)",
            GroundDetailRow => row,
            _ => throw new ArgumentOutOfRangeException(nameof(row), row, "Unknown detail row.")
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
        CellLods = (Faithful: true, Performance: true, Quality: false),
        GroundDetail = (Faithful: DetailValue.Game, Performance: DetailValue.Game, Quality: DetailValue.Of(64f))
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

    /// <summary>
    ///     Ground detail (Fallout 76) under each preset (FO76-CLIPMAP-DRAW r2 7.2): As the game (Read: level 0 is
    ///     1,024 texels), As the game, 64 cells (our choice beyond the game's value).
    /// </summary>
    public required (DetailValue Faithful, DetailValue Performance, DetailValue Quality) GroundDetail { get; init; }
}
