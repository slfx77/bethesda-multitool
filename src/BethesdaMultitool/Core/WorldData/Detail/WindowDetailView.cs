using System.Globalization;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     The 3D view's use of the View rows (design PERF-P3B 4.5): the line it logs when it applies them, whether a
///     re-resolve changed them, whether they were applied to the world the view shows now, the resolve its grid build
///     takes without waiting for the settings' first load, and (S5, 4.9) the settings a Page Up or Page Down saves
///     (<see cref="PageStep" />, stepped from the requested distance in whole cells) and its log line. Pure apart from
///     <see cref="LoadFollowUp" />, the one follow-up a view registers on that load; the window's distance writes and
///     saves stay in WorldView3DControl, whose funnel (SetRenderDistance) and memory policy decide the distance the
///     view draws.
/// </summary>
internal static class WindowDetailView
{
    /// <summary>
    ///     The line logged each time the view applies the rows:
    ///     <c>[Performance] {game}: full detail {R} cells ({R} units); draw distance {D} cells ({D} units)</c>, plus
    ///     <c>; the view stops at {drawn} units</c> when the view draws less than R: its 800,000-unit limit, or a
    ///     temporary memory limit of the view's memory policy. Cells as <see cref="DetailValueWords.Cells" />, units as
    ///     whole numbers (rounded half away from zero), invariant culture; the clause compares the whole numbers, so a
    ///     float rounding of the cell division never reads as a limit.
    /// </summary>
    /// <param name="resolved">The resolve the view applied (its game names the line).</param>
    /// <param name="distances">Its distances for the world's cell size (<see cref="DetailDistances.For" />).</param>
    /// <param name="cellSize">The open world's exterior cell size in game units.</param>
    /// <param name="drawnUnits">
    ///     The distance the view draws after the request went through its funnel: WorldView3DControl's _renderDistance,
    ///     the effective distance after the clamp and any memory limit.
    /// </param>
    /// <returns>The line.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="cellSize" /> or <paramref name="drawnUnits" /> is not finite or not above zero.
    /// </exception>
    internal static string AppliedLine(ResolvedViewerDetail resolved, DetailDistances distances, float cellSize,
        float drawnUnits)
    {
        ArgumentNullException.ThrowIfNull(resolved);
        ArgumentNullException.ThrowIfNull(distances);
        if (!float.IsFinite(cellSize) || cellSize <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(cellSize), cellSize,
                "The cell size must be finite and above zero.");
        }

        if (!float.IsFinite(drawnUnits) || drawnUnits <= 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(drawnUnits), drawnUnits,
                "The drawn distance must be finite and above zero.");
        }

        var fullDetail = WholeUnits(distances.FullDetailUnits);
        var drawn = WholeUnits(drawnUnits);
        var line = $"[Performance] {resolved.Game}: " +
                   $"full detail {DetailValueWords.Cells(distances.FullDetailUnits / cellSize)} cells " +
                   $"({UnitsText(fullDetail)} units); " +
                   $"draw distance {DetailValueWords.Cells(distances.DrawDistanceUnits / cellSize)} cells " +
                   $"({UnitsText(WholeUnits(distances.DrawDistanceUnits))} units)";
        return drawn < fullDetail ? line + $"; the view stops at {UnitsText(drawn)} units" : line;
    }

    /// <summary>
    ///     True when Draw distance, LOD distance, Cell LODs or Ground detail (FO76-CLIPMAP-DRAW addendum C2) differs
    ///     between the two, in value or in Applies. Merged models is not compared: it is the pipeline's, changed only
    ///     by a rebuild. A row's source alone is not a difference: the same value from a preset or from a changed row
    ///     draws the same.
    /// </summary>
    /// <param name="applied">The resolve the view last applied.</param>
    /// <param name="resolved">A newer resolve of the same world.</param>
    /// <returns>Whether the view must apply <paramref name="resolved" />.</returns>
    internal static bool ViewRowsDiffer(ResolvedViewerDetail applied, ResolvedViewerDetail resolved)
    {
        ArgumentNullException.ThrowIfNull(applied);
        ArgumentNullException.ThrowIfNull(resolved);
        return RowDiffers(applied.DrawDistance, resolved.DrawDistance) ||
               RowDiffers(applied.LodDistance, resolved.LodDistance) ||
               RowDiffers(applied.CellLods, resolved.CellLods) ||
               RowDiffers(applied.GroundDetail, resolved.GroundDetail);
    }

    /// <summary>
    ///     Whether the View rows were last applied to the world the view shows now, at its cell size:
    ///     <paramref name="appliedData" /> is <paramref name="currentData" /> (the same object, compared by reference)
    ///     and the view's cell size equals the data's. False when nothing was applied since the last reset (null), when
    ///     a new data object replaced the applied one (between LoadData and that world's first grid build), and when
    ///     the view has not adopted the data's cell size. The grid build applies the rows when this is false; a
    ///     re-resolve may move full detail only when it is true, so a queued settings event never applies one world's
    ///     rows at another world's cell size: the new world's first grid build applies the rows it has, and where a
    ///     later value exists, the follow-up queued after it applies it.
    /// </summary>
    /// <param name="appliedData">The data object the rows were last applied to, or null.</param>
    /// <param name="viewCellSize">The view's cell size now.</param>
    /// <param name="currentData">The data object the view shows now.</param>
    /// <param name="currentCellSize">That data's exterior cell size.</param>
    /// <returns>Whether the rows were applied to this world at its cell size.</returns>
    internal static bool AppliedToWorld(object? appliedData, float viewCellSize, object currentData,
        float currentCellSize)
    {
        ArgumentNullException.ThrowIfNull(currentData);
        return ReferenceEquals(appliedData, currentData) && viewCellSize.Equals(currentCellSize);
    }

    /// <summary>
    ///     The pipeline build's resolve when it was made for the data object the view shows now, else null: the grid
    ///     build reuses it and resolves nothing. A record that is merely there is not enough: the pipeline's record is
    ///     never cleared and can be an earlier world's, so <paramref name="snapshotData" /> must be
    ///     <paramref name="currentData" /> itself.
    /// </summary>
    /// <param name="snapshot">The pipeline's last resolve, or null.</param>
    /// <param name="snapshotData">The data object it was resolved for, or null.</param>
    /// <param name="currentData">The data object the view shows now.</param>
    /// <returns><paramref name="snapshot" />, or null.</returns>
    internal static ResolvedViewerDetail? SameWorldSnapshot(ResolvedViewerDetail? snapshot, object? snapshotData,
        object currentData)
    {
        ArgumentNullException.ThrowIfNull(currentData);
        return ReferenceEquals(snapshotData, currentData) ? snapshot : null;
    }

    /// <summary>
    ///     Resolves for a perspective view without waiting for the settings' first load: with no store (the profilers)
    ///     the defaults (<see cref="DetailMode.Defaults" />); otherwise what the store holds now
    ///     (<see cref="ViewerDetailSettingsStore.Current" />, <see cref="DetailMode.Saved" />): the saved settings once
    ///     the load is done, the defaults (or a save asked for meanwhile) before. While the load is not done it asks
    ///     <paramref name="followUp" /> to run <paramref name="applyWhenLoaded" /> when it lands, which registers once
    ///     per load, so the saved rows are applied then however many resolves found the load unfinished.
    /// </summary>
    /// <param name="store">The window's store, or null in a host without one.</param>
    /// <param name="game">The game being drawn.</param>
    /// <param name="environment">Reads an environment variable.</param>
    /// <param name="followUp">The view's one follow-up on the load.</param>
    /// <param name="applyWhenLoaded">
    ///     Runs once when the load lands, on the thread that completes it (or at once on this thread when it completed
    ///     meanwhile); it marshals to the view's thread itself.
    /// </param>
    /// <param name="followUpRegistered">True when this call registered the follow-up.</param>
    /// <returns>The resolved values.</returns>
    internal static ResolvedViewerDetail ResolveWithoutWaiting(ViewerDetailSettingsStore? store, BethesdaGame game,
        Func<string, string?> environment, LoadFollowUp followUp, Action applyWhenLoaded,
        out bool followUpRegistered)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(followUp);
        ArgumentNullException.ThrowIfNull(applyWhenLoaded);
        followUpRegistered = false;
        if (store is null)
        {
            return ViewerDetailResolver.Resolve(new ViewerDetailSettings(), DetailMode.Defaults, game, environment,
                DetailView.Perspective);
        }

        var ready = store.Ready;
        if (!ready.IsCompleted)
        {
            // Registered before Current is read: a load that lands in between still runs the follow-up.
            followUpRegistered = followUp.Register(ready, applyWhenLoaded);
        }

        return ViewerDetailResolver.Resolve(store.Current, DetailMode.Saved, game, environment,
            DetailView.Perspective);
    }

    /// <summary>
    ///     Page Up (factor 1.25) or Page Down (1 / 1.25), stepping from the distance the view REQUESTS (its memory
    ///     policy's requested cells, already clamped to 800,000 units by the funnel; a temporary memory limit is not
    ///     part of it): c = requestedUnits / cellSize x factor in whole cells (owner, review page, December 8),
    ///     rounded half away from zero, at least the next whole cell past the request (Page Up from 1 cell gives 2 and
    ///     Page Down from 2 gives 1, where 1.25 and 1.6 would round back), then clamped to 1 to 200 cells. Saved as
    ///     LOD distance = c when c x cellSize is below the draw distance D (the next full detail R is c x cellSize).
    ///     The game's own D need not be whole (New Vegas's 125,000 units are 30.52 cells) and stays exact: a press that
    ///     reaches or passes D from a request below it stops at D first: LOD distance Never with Draw distance as it
    ///     is, so R is D and the Draw row keeps its value (the fix pass of November 15, B2). Only a press from D (the
    ///     request at or past D, or LOD distance already Never, where R is D already) saves LOD distance Never and
    ///     Draw distance = c, and R becomes c x cellSize. Null when the request would not change
    ///     (Math.Clamp(c x cellSize, 4 x cellSize, maxDrawnUnits) equals requestedUnits: at a bound or past the
    ///     view's limit) or when the result equals current (design PERF-P3B 4.9; addendum of November 15, S5-1). The
    ///     effective distance the view draws is never an input, so a memory limit never enters a saved value.
    /// </summary>
    /// <param name="current">The settings the store holds now.</param>
    /// <param name="distances">Their distances for the open world (<see cref="DetailDistances.For" />).</param>
    /// <param name="requestedUnits">
    ///     The view's requested distance (_fullDetailMemoryPolicy.RequestedCells x _cellSize), never the drawn one.
    /// </param>
    /// <param name="cellSize">The open world's exterior cell size in game units.</param>
    /// <param name="maxDrawnUnits">The farthest the view draws (WorldView3DControl.MaxRenderDistance).</param>
    /// <param name="factor">The step: 1.25 for Page Up, 1 / 1.25 for Page Down.</param>
    /// <returns>The settings to save, or null when nothing is saved.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="factor" /> is not finite, not above zero, or 1; <paramref name="requestedUnits" />,
    ///     <paramref name="cellSize" /> or <paramref name="maxDrawnUnits" /> is not finite or not above zero; or
    ///     <paramref name="maxDrawnUnits" /> is below one cell.
    /// </exception>
    internal static ViewerDetailSettings? PageStep(ViewerDetailSettings current, DetailDistances distances,
        float requestedUnits, float cellSize, float maxDrawnUnits, float factor)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(distances);
        if (!float.IsFinite(factor) || factor <= 0f || factor.Equals(1f))
        {
            throw new ArgumentOutOfRangeException(nameof(factor), factor,
                "The step must be finite, above zero and not 1.");
        }

        RequireFinitePositive(requestedUnits, nameof(requestedUnits));
        RequireFinitePositive(cellSize, nameof(cellSize));
        RequireFinitePositive(maxDrawnUnits, nameof(maxDrawnUnits));
        var minimumUnits = RenderDistanceScale.MinCells * cellSize;
        if (maxDrawnUnits < minimumUnits)
        {
            throw new ArgumentOutOfRangeException(nameof(maxDrawnUnits), maxDrawnUnits,
                "The view's limit must be at least one cell.");
        }

        var requestedCells = requestedUnits / cellSize;
        var stepped = MathF.Round(requestedCells * factor, MidpointRounding.AwayFromZero);
        var whole = factor > 1f
            ? MathF.Max(stepped, MathF.Floor(requestedCells) + 1f)
            : MathF.Min(stepped, MathF.Ceiling(requestedCells) - 1f);
        var cells = DetailValue.Of(Math.Clamp(whole, RenderDistanceScale.MinCells, RenderDistanceScale.MaxCells));
        var units = cells.Number * cellSize;
        if (Math.Clamp(units, minimumUnits, maxDrawnUnits).Equals(requestedUnits))
        {
            return null;
        }

        ViewerDetailSettings next;
        if (units < distances.DrawDistanceUnits)
        {
            next = current with { LodDistance = cells };
        }
        else if (requestedUnits < distances.DrawDistanceUnits && current.LodDistance.Kind != DetailValueKind.Never)
        {
            // Stop at D first: full detail ends at the draw distance and Draw distance keeps its value.
            next = current with { LodDistance = DetailValue.Never };
        }
        else
        {
            next = current with
            {
                LodDistance = DetailValue.Never,
                DrawDistance = cells
            };
        }

        return next == current ? null : next;
    }

    /// <summary>
    ///     The line logged for a saved press:
    ///     <c>[Performance] {key}: full detail {c} cells; saved {Row} = {word}[, {Row} = {word}]</c>, the distance rows
    ///     (Draw distance, then LOD distance, the row order) that differ between before and after, words as
    ///     <see cref="DetailValueWords.Text" />; c is the next full detail in cells: after's LOD distance when it is a
    ///     number, else (LOD distance Never) its Draw distance when that is a number, else the draw distance D of
    ///     <paramref name="distances" /> (a press that stopped at D and kept a game word, fix pass of November 15, B2).
    ///     Invariant culture.
    /// </summary>
    /// <param name="key">The key pressed, as the log names it ("Page Up", "Page Down").</param>
    /// <param name="before">The settings before the press.</param>
    /// <param name="after">The settings saved (<see cref="PageStep" />'s result).</param>
    /// <param name="distances">
    ///     The distances of <paramref name="before" />, as <see cref="PageStep" /> took them.
    /// </param>
    /// <param name="cellSize">The open world's exterior cell size in game units.</param>
    /// <returns>The line.</returns>
    /// <exception cref="ArgumentException">
    ///     <paramref name="key" /> is null, empty or white space; <paramref name="after" />'s LOD distance is neither a
    ///     number nor Never (no step saves that); or no distance row differs.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     <paramref name="cellSize" /> is not finite or not above zero.
    /// </exception>
    internal static string PageLine(string key, ViewerDetailSettings before, ViewerDetailSettings after,
        DetailDistances distances, float cellSize)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(distances);
        RequireFinitePositive(cellSize, nameof(cellSize));
        float cells;
        if (after.LodDistance.Kind == DetailValueKind.Number)
        {
            cells = after.LodDistance.Number;
        }
        else if (after.LodDistance.Kind != DetailValueKind.Never)
        {
            throw new ArgumentException("A saved press holds LOD distance as a number or Never.", nameof(after));
        }
        else if (after.DrawDistance.Kind == DetailValueKind.Number)
        {
            cells = after.DrawDistance.Number;
        }
        else
        {
            cells = distances.DrawDistanceUnits / cellSize;
        }

        var saved = new List<string>();
        if (before.DrawDistance != after.DrawDistance)
        {
            saved.Add(ViewerDetailPresets.DrawDistanceRow + " = " + DetailValueWords.Text(after.DrawDistance));
        }

        if (before.LodDistance != after.LodDistance)
        {
            saved.Add(ViewerDetailPresets.LodDistanceRow + " = " + DetailValueWords.Text(after.LodDistance));
        }

        if (saved.Count == 0)
        {
            throw new ArgumentException("No distance row differs between before and after.", nameof(after));
        }

        return $"[Performance] {key}: full detail {DetailValueWords.Cells(cells)} cells; saved " +
               string.Join(", ", saved);
    }

    /// <summary>Throws when a distance is not finite or not above zero.</summary>
    private static void RequireFinitePositive(float value, string name)
    {
        if (!float.IsFinite(value) || value <= 0f)
        {
            throw new ArgumentOutOfRangeException(name, value, "The value must be finite and above zero.");
        }
    }

    /// <summary>Whether one row's value or Applies differs.</summary>
    private static bool RowDiffers<T>(ResolvedDetailValue<T> applied, ResolvedDetailValue<T> resolved)
    {
        return applied.Applies != resolved.Applies ||
               !EqualityComparer<T>.Default.Equals(applied.Value, resolved.Value);
    }

    /// <summary>A distance in whole game units, rounded half away from zero.</summary>
    private static float WholeUnits(float units)
    {
        return MathF.Round(units, MidpointRounding.AwayFromZero);
    }

    /// <summary>A whole number of units as text, invariant culture.</summary>
    private static string UnitsText(float wholeUnits)
    {
        return wholeUnits.ToString("0", CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     At most one follow-up per load of the Performance settings: however many resolves of one view find the
    ///     store's first load unfinished, one continuation is registered on that load task, and it runs the view's
    ///     follow-up once when the load completes. It runs on the thread that completes the load, or at once on the
    ///     caller's thread when the load completed before the registration (a load that lands between a caller's check
    ///     and its registration still runs it), so the follow-up marshals to the view's thread itself. Not
    ///     thread-safe: one view calls it from its UI thread only.
    /// </summary>
    internal sealed class LoadFollowUp
    {
        private Task? _registeredOn;

        /// <summary>
        ///     Registers <paramref name="followUp" /> on <paramref name="load" /> unless this instance registered one
        ///     on that load already.
        /// </summary>
        /// <param name="load">The settings' load (<see cref="ViewerDetailSettingsStore.Ready" />).</param>
        /// <param name="followUp">Runs once when the load completes.</param>
        /// <returns>True when this call registered it; false when the load has this instance's follow-up.</returns>
        internal bool Register(Task load, Action followUp)
        {
            ArgumentNullException.ThrowIfNull(load);
            ArgumentNullException.ThrowIfNull(followUp);
            if (ReferenceEquals(_registeredOn, load))
            {
                return false;
            }

            _registeredOn = load;
            _ = load.ContinueWith(_ => followUp(), CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return true;
        }
    }
}
