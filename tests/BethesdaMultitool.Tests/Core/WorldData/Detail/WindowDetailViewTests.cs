using System.Globalization;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData.Detail;
using Slfx77.Multitool.Core.Settings;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Detail;

/// <summary>
///     T37 to T39 (design PERF-P3B 4.5, 7.1): what the 3D view sets and logs when it applies the View rows. Every case
///     resolves with the production table (<see cref="ViewerDetailPresetTable.Current" />) for a perspective view, the
///     3D view's frame. Every expected value is a literal written from the design's tables (P3B-SPEC 5.2, the games'
///     values of PERF-P3A 5.2, cells of 4,096 units unless a case says otherwise), never read back from the code under
///     test. Every expected distance is a whole number of units below 2^24, so each float comparison is exact;
///     two inputs, the drawn distances 52,428.8 and 1,599.9999, are deliberately not whole. Revision 2 (the
///     integrator's review of November 14, 22:37) adds the decisions the window takes from this class: the grid build's
///     resolve that never waits for the settings' first load, with at most one follow-up per load, and the guard that
///     keeps a re-resolve from moving full detail before a new world's first grid build. The incomplete load is a real
///     store whose load is held by the test (no timer decides anything; every wait is bounded by
///     <see cref="Deadline" />). T46 (PERF-P3B S5, 4.9; addendum of November 15, S5-1) adds the settings a Page Up or
///     Page Down saves: PageStep steps from the distance the view REQUESTS; the effective, possibly memory-limited
///     distance the view draws is not an input, so each case passes a request (equal to what an unlimited view draws).
/// </summary>
public sealed class WindowDetailViewTests : IDisposable
{
    /// <summary>T46: the view's clamp, WorldView3DControl.MaxRenderDistance.</summary>
    private const float ViewLimitUnits = 800_000f;

    /// <summary>T46: Page Up's step, WorldView3DControl.RenderDistanceStep.</summary>
    private const float PageUp = 1.25f;

    /// <summary>T46: Page Down's step, as the window passes it (1f / RenderDistanceStep).</summary>
    private const float PageDown = 1f / 1.25f;

    private static readonly Func<string, string?> NoEnvironment = static _ => null;

    /// <summary>The bound of every wait in these tests; a correct run never reaches it.</summary>
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(10);

    /// <summary>The settings file's whole content in the held-load tests: a saved LOD distance of 40 cells.</summary>
    private static readonly IReadOnlyDictionary<string, string> SavedLodDistance40 =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Viewer.Detail.LodDistance"] = "40"
        };

    private static readonly float[] _badDistances =
    [
        0f,
        -1f,
        float.NaN,
        float.PositiveInfinity
    ];

    /// <summary>T46: steps PageStep refuses (1 changes nothing; zero, negative and non-finite are no step).</summary>
    private static readonly float[] _badFactors =
    [
        1f,
        0f,
        -1.25f,
        float.NaN,
        float.PositiveInfinity
    ];

    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "bmt-window-detail-" + Guid.NewGuid().ToString("N"));

    /// <summary>Deletes only this test instance's temporary directory.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    /// <summary>
    ///     T37, the no-surprise proof of S2: under Faithful and Performance, and under the profilers' Defaults, full
    ///     detail R is 16 cells of the world's own cell size in every game, today's start distance (the window's
    ///     DefaultRenderDistanceCells times its cell size): 131,072 units in Morrowind (8,192-unit cells), 1,600 in
    ///     Starfield (100-unit cells), 65,536 elsewhere. Catches a game whose start distance moves with S2 (Skyrim's
    ///     Low 75,000 or Fallout 4's Low 100,000 taken as R under Performance, Oblivion's 102,400), a per-game cell
    ///     constant in place of the world's (65,536 in Morrowind), and Fallout 76's compiled far-land 161,232.
    /// </summary>
    /// <param name="game">The game.</param>
    /// <param name="cellSize">Its exterior cell size in game units.</param>
    /// <param name="expectedUnits">Sixteen cells of that size.</param>
    [Theory]
    [InlineData(BethesdaGame.Morrowind, 8192f, 131_072f)]
    [InlineData(BethesdaGame.Oblivion, 4096f, 65_536f)]
    [InlineData(BethesdaGame.Fallout3, 4096f, 65_536f)]
    [InlineData(BethesdaGame.FalloutNewVegas, 4096f, 65_536f)]
    [InlineData(BethesdaGame.Skyrim, 4096f, 65_536f)]
    [InlineData(BethesdaGame.Fallout4, 4096f, 65_536f)]
    [InlineData(BethesdaGame.Fallout76, 4096f, 65_536f)]
    [InlineData(BethesdaGame.Starfield, 100f, 1_600f)]
    public void FaithfulAndPerformance_StartAtSixteenCellsInEveryGame(
        BethesdaGame game, float cellSize, float expectedUnits)
    {
        Assert.Equal(expectedUnits, FullDetailUnits(Saved(DetailPreset.Faithful, game), cellSize));
        Assert.Equal(expectedUnits, FullDetailUnits(Saved(DetailPreset.Performance, game), cellSize));
        Assert.Equal(expectedUnits, FullDetailUnits(
            ViewerDetailResolver.Resolve(new ViewerDetailSettings(), DetailMode.Defaults, game, NoEnvironment,
                DetailView.Perspective),
            cellSize));
    }

    /// <summary>
    ///     T37: under Quality (Draw distance Best, LOD distance Never) R is the draw distance: Oblivion 102,400,
    ///     Fallout 3 and New Vegas 125,000, Skyrim, Fallout 4 and Fallout 76 250,000, Morrowind 16 of its 8,192-unit
    ///     cells (131,072) and Starfield 16 of its 100-unit cells (1,600). Catches LOD distance Never left at 16 cells
    ///     (65,536), Skyrim's or Fallout 4's Low file value under Quality (75,000, 100,000), and Fallout 76's 161,232.
    /// </summary>
    /// <param name="game">The game.</param>
    /// <param name="cellSize">Its exterior cell size in game units.</param>
    /// <param name="expectedUnits">The draw distance of the game's best value, in game units.</param>
    [Theory]
    [InlineData(BethesdaGame.Morrowind, 8192f, 131_072f)]
    [InlineData(BethesdaGame.Oblivion, 4096f, 102_400f)]
    [InlineData(BethesdaGame.Fallout3, 4096f, 125_000f)]
    [InlineData(BethesdaGame.FalloutNewVegas, 4096f, 125_000f)]
    [InlineData(BethesdaGame.Skyrim, 4096f, 250_000f)]
    [InlineData(BethesdaGame.Fallout4, 4096f, 250_000f)]
    [InlineData(BethesdaGame.Fallout76, 4096f, 250_000f)]
    [InlineData(BethesdaGame.Starfield, 100f, 1_600f)]
    public void Quality_FullDetailIsTheDrawDistance(BethesdaGame game, float cellSize, float expectedUnits)
    {
        Assert.Equal(expectedUnits, FullDetailUnits(Saved(DetailPreset.Quality, game), cellSize));
    }

    /// <summary>
    ///     T37's near miss: R follows the cell size the window passes, never a per-game constant. Morrowind under
    ///     Faithful is 65,536 units at a 4,096-unit cell and 131,072 at its own 8,192. Catches a window that passes
    ///     WorldGridConstants' 4,096 (or the field initializer's 16 x 4,096) for every world.
    /// </summary>
    [Fact]
    public void FullDetail_FollowsTheCellSizeTheWindowPasses()
    {
        var morrowind = Saved(DetailPreset.Faithful, BethesdaGame.Morrowind);

        Assert.Equal(65_536f, FullDetailUnits(morrowind, 4096f));
        Assert.Equal(131_072f, FullDetailUnits(morrowind, 8192f));
    }

    /// <summary>
    ///     T38: Fallout 4 under Faithful at 4,096-unit cells, drawn to its full 65,536 units: full detail 16 cells,
    ///     draw distance the Ultra file's 250,000 units (61.04 cells), no clause. Catches the cells printed as units,
    ///     units printed with decimals or a thousands separator, the rows in the other order, and a clause when nothing
    ///     is cut.
    /// </summary>
    [Fact]
    public void AppliedLine_Fallout4Faithful()
    {
        var resolved = Saved(DetailPreset.Faithful, BethesdaGame.Fallout4);

        Assert.Equal(
            "[Performance] Fallout4: full detail 16 cells (65536 units); draw distance 61.04 cells (250000 units)",
            WindowDetailView.AppliedLine(resolved, Distances(resolved, 4096f), 4096f, 65_536f));
    }

    /// <summary>
    ///     T38: Morrowind (8,192-unit cells) with a saved Draw distance of 200 cells and LOD distance Never: R = D =
    ///     1,638,400 units, past the view's 800,000-unit limit, so the line ends with the distance the view draws.
    ///     Catches a missing clause past the limit, the drawn distance printed as R, and R printed as the clamped
    ///     value.
    /// </summary>
    [Fact]
    public void AppliedLine_MorrowindPastTheViewsLimit()
    {
        var settings = ViewerDetailPresets.Settings(DetailPreset.Faithful) with
        {
            DrawDistance = DetailValue.Of(200f),
            LodDistance = DetailValue.Never
        };
        var resolved = Resolve(settings, BethesdaGame.Morrowind);

        Assert.Equal(
            "[Performance] Morrowind: full detail 200 cells (1638400 units); " +
            "draw distance 200 cells (1638400 units); the view stops at 800000 units",
            WindowDetailView.AppliedLine(resolved, Distances(resolved, 8192f), 8192f, 800_000f));
    }

    /// <summary>
    ///     T38, the memory policy's case (step P4): Fallout 4 under Faithful while a temporary memory limit holds the
    ///     view at one step below 16 cells (12.8 cells, 52,428.8 units): the clause prints the drawn distance in whole
    ///     units, 52429. Catches a line that reports the requested distance as drawn, and drawn units with decimals.
    /// </summary>
    [Fact]
    public void AppliedLine_ReportsAMemoryLimitedDistance()
    {
        var resolved = Saved(DetailPreset.Faithful, BethesdaGame.Fallout4);

        Assert.Equal(
            "[Performance] Fallout4: full detail 16 cells (65536 units); draw distance 61.04 cells (250000 units); " +
            "the view stops at 52429 units",
            WindowDetailView.AppliedLine(resolved, Distances(resolved, 4096f), 4096f, 52_428.8f));
    }

    /// <summary>
    ///     T38: the clause compares whole units. Starfield (100-unit cells) under Faithful, R = D = 1,600 units: a
    ///     drawn distance a float step below 1,600 (the request divided into cells and multiplied back) prints no
    ///     clause; a drawn 1,599 does. Catches a raw float comparison that reports a rounding as a limit, and a clause
    ///     dropped for a real one-unit cut.
    /// </summary>
    [Fact]
    public void AppliedLine_TheClauseComparesWholeUnits()
    {
        var resolved = Saved(DetailPreset.Faithful, BethesdaGame.Starfield);
        var distances = Distances(resolved, 100f);

        Assert.Equal(
            "[Performance] Starfield: full detail 16 cells (1600 units); draw distance 16 cells (1600 units)",
            WindowDetailView.AppliedLine(resolved, distances, 100f, 1_599.9999f));
        Assert.Equal(
            "[Performance] Starfield: full detail 16 cells (1600 units); draw distance 16 cells (1600 units); " +
            "the view stops at 1599 units",
            WindowDetailView.AppliedLine(resolved, distances, 100f, 1_599f));
    }

    /// <summary>
    ///     T38: a drawn distance or a cell size of 0, -1, NaN or infinity is refused. Catches a NaN or a zero printed
    ///     into the log, and a division by a zero cell.
    /// </summary>
    [Fact]
    public void AppliedLine_RefusesABadDistanceOrCellSize()
    {
        var resolved = Saved(DetailPreset.Faithful, BethesdaGame.Fallout4);
        var distances = Distances(resolved, 4096f);

        foreach (var bad in _badDistances)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                WindowDetailView.AppliedLine(resolved, distances, 4096f, bad));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                WindowDetailView.AppliedLine(resolved, distances, bad, 65_536f));
        }
    }

    /// <summary>
    ///     T39: two resolves of the same settings (and one resolve with itself) do not differ. Catches a reference
    ///     comparison, which would re-apply and log on every store event.
    /// </summary>
    [Fact]
    public void ViewRowsDiffer_FalseForTheSameSettings()
    {
        var first = Saved(DetailPreset.Faithful, BethesdaGame.Fallout4);
        var second = Saved(DetailPreset.Faithful, BethesdaGame.Fallout4);

        Assert.False(WindowDetailView.ViewRowsDiffer(first, second));
        Assert.False(WindowDetailView.ViewRowsDiffer(first, first));
    }

    /// <summary>
    ///     T39: a saved LOD distance of 24 cells differs from Faithful's Game, both ways; Performance's Draw distance
    ///     Low differs from Faithful's Best. Catches a comparison that skips LOD distance or Draw distance.
    /// </summary>
    [Fact]
    public void ViewRowsDiffer_TrueForAChangedLodOrDrawDistance()
    {
        var faithful = Saved(DetailPreset.Faithful, BethesdaGame.Fallout4);
        var lod24 = Resolve(
            ViewerDetailPresets.Settings(DetailPreset.Faithful) with { LodDistance = DetailValue.Of(24f) },
            BethesdaGame.Fallout4);
        var performance = Saved(DetailPreset.Performance, BethesdaGame.Fallout4);

        Assert.True(WindowDetailView.ViewRowsDiffer(faithful, lod24));
        Assert.True(WindowDetailView.ViewRowsDiffer(lod24, faithful));
        Assert.True(WindowDetailView.ViewRowsDiffer(faithful, performance));
    }

    /// <summary>
    ///     T39: Cell LODs is compared too (it applies to no game today, so the case is built with a with-expression on
    ///     a production resolve). Catches a comparison of the two distance rows alone, which step P7 would outgrow.
    /// </summary>
    [Fact]
    public void ViewRowsDiffer_TrueForAChangedCellLods()
    {
        var faithful = Saved(DetailPreset.Faithful, BethesdaGame.Fallout4);
        var cellLodsOff = faithful with
        {
            CellLods = new ResolvedDetailValue<bool>(false, DetailSource.Saved, true, false)
        };

        Assert.True(WindowDetailView.ViewRowsDiffer(faithful, cellLodsOff));
    }

    /// <summary>
    ///     Ground detail (FO76-CLIPMAP-DRAW addendum C2) is compared too: on Fallout 76, Faithful against Faithful with
    ///     64 cells saved differs both ways, and Quality (64 cells from the preset) with LOD distance saved at the
    ///     game's value, so that Ground detail is its only View row unlike Faithful's (Draw distance Best in both, Cell
    ///     LODs applying in neither), differs from Faithful; on Fallout 4 the same saved 64 cells does not apply, so
    ///     nothing differs. Catches a comparison without Ground detail (a row change would not reach the view until the
    ///     next world load) and one that ignores Applies (every Fallout 4 save of the row would re-apply and log).
    /// </summary>
    [Fact]
    public void ViewRowsDiffer_TrueForAChangedGroundDetailWhereItApplies()
    {
        var sixtyFour = ViewerDetailPresets.Settings(DetailPreset.Faithful) with { GroundDetail = DetailValue.Of(64f) };
        var fallout76 = Saved(DetailPreset.Faithful, BethesdaGame.Fallout76);
        var fallout76SixtyFour = Resolve(sixtyFour, BethesdaGame.Fallout76);
        var qualityAtTheGamesLod = Resolve(
            ViewerDetailPresets.Settings(DetailPreset.Quality) with { LodDistance = DetailValue.Game },
            BethesdaGame.Fallout76);

        Assert.True(WindowDetailView.ViewRowsDiffer(fallout76, fallout76SixtyFour));
        Assert.True(WindowDetailView.ViewRowsDiffer(fallout76SixtyFour, fallout76));
        Assert.Equal((fallout76.DrawDistance.Applies, fallout76.DrawDistance.Value),
            (qualityAtTheGamesLod.DrawDistance.Applies, qualityAtTheGamesLod.DrawDistance.Value));
        Assert.Equal((fallout76.LodDistance.Applies, fallout76.LodDistance.Value),
            (qualityAtTheGamesLod.LodDistance.Applies, qualityAtTheGamesLod.LodDistance.Value));
        Assert.Equal((fallout76.CellLods.Applies, fallout76.CellLods.Value),
            (qualityAtTheGamesLod.CellLods.Applies, qualityAtTheGamesLod.CellLods.Value));
        Assert.True(WindowDetailView.ViewRowsDiffer(fallout76, qualityAtTheGamesLod));
        Assert.False(WindowDetailView.ViewRowsDiffer(
            Saved(DetailPreset.Faithful, BethesdaGame.Fallout4), Resolve(sixtyFour, BethesdaGame.Fallout4)));
    }

    /// <summary>
    ///     T39: Merged models alone is not a View row change. Fallout 4 under Faithful with Merged models saved off
    ///     resolves Merged models off, the View rows unchanged. Catches a whole-record comparison, which would move R
    ///     (and undo a temporary memory limit) when only Merged models changed.
    /// </summary>
    [Fact]
    public void ViewRowsDiffer_FalseWhenOnlyMergedModelsChanged()
    {
        var faithful = Saved(DetailPreset.Faithful, BethesdaGame.Fallout4);
        var mergedOff = Resolve(
            ViewerDetailPresets.Settings(DetailPreset.Faithful) with { MergedModels = false },
            BethesdaGame.Fallout4);

        Assert.NotEqual(faithful.MergedModels.Value, mergedOff.MergedModels.Value);
        Assert.False(WindowDetailView.ViewRowsDiffer(faithful, mergedOff));
    }

    /// <summary>
    ///     T39: the same value from another source is not a change. Fallout 4 under Faithful with Draw distance saved
    ///     Low (a changed row) against the Performance preset (Low from the preset): same values, same Applies, other
    ///     sources. Catches a comparison of the whole row record, which would log a re-apply that changes nothing.
    /// </summary>
    [Fact]
    public void ViewRowsDiffer_FalseWhenOnlyTheSourceDiffers()
    {
        var savedLow = Resolve(
            ViewerDetailPresets.Settings(DetailPreset.Faithful) with { DrawDistance = DetailValue.Low },
            BethesdaGame.Fallout4);
        var performance = Saved(DetailPreset.Performance, BethesdaGame.Fallout4);

        Assert.NotEqual(savedLow.DrawDistance.Source, performance.DrawDistance.Source);
        Assert.False(WindowDetailView.ViewRowsDiffer(savedLow, performance));
    }

    /// <summary>
    ///     T39: an unnamed view against a perspective view of the same settings differs, though every value is the
    ///     same: only Applies changes. Catches a comparison of values alone.
    /// </summary>
    [Fact]
    public void ViewRowsDiffer_TrueWhenOnlyAppliesDiffers()
    {
        var settings = ViewerDetailPresets.Settings(DetailPreset.Faithful);
        var unset = ViewerDetailResolver.Resolve(settings, DetailMode.Saved, BethesdaGame.Skyrim, NoEnvironment);
        var perspective = Resolve(settings, BethesdaGame.Skyrim);

        Assert.Equal(unset.DrawDistance.Value, perspective.DrawDistance.Value);
        Assert.Equal(unset.LodDistance.Value, perspective.LodDistance.Value);
        Assert.Equal(unset.DrawDistance.GameRead, perspective.DrawDistance.GameRead);
        Assert.Equal(unset.LodDistance.GameRead, perspective.LodDistance.GameRead);
        Assert.True(WindowDetailView.ViewRowsDiffer(unset, perspective));
    }

    /// <summary>
    ///     Review 22:37 (1), the one follow-up: three registrations on one unfinished load register one (true, false,
    ///     false); nothing runs before the load completes; completing it runs the follow-up exactly once. The load is a
    ///     TaskCompletionSource the test completes on its own thread, and the continuation executes synchronously, so
    ///     it has run when SetResult returns. Catches a registration per request (three applies and three log lines
    ///     for one late load), a follow-up run at registration (it would apply the defaults again, not the saved
    ///     rows), and no registration at all (the saved rows would never be applied).
    /// </summary>
    [Fact]
    public void LoadFollowUp_RegistersOnePerLoadAndRunsItOnceWhenTheLoadCompletes()
    {
        var load = new TaskCompletionSource();
        var followUp = new WindowDetailView.LoadFollowUp();
        var runs = 0;
        var count = () => Interlocked.Increment(ref runs);

        Assert.True(followUp.Register(load.Task, () => count()));
        Assert.False(followUp.Register(load.Task, () => count()));
        Assert.False(followUp.Register(load.Task, () => count()));
        Assert.Equal(0, Volatile.Read(ref runs));

        load.SetResult();
        Assert.Equal(1, Volatile.Read(ref runs));
    }

    /// <summary>
    ///     Review 22:37 (1), the race: a load that completed between a caller's check and its registration still runs
    ///     the follow-up, at once, and only once. Catches a registration that skips a completed load: the caller read
    ///     the defaults, and the saved rows would never be applied.
    /// </summary>
    [Fact]
    public void LoadFollowUp_ALoadThatCompletedMeanwhileRunsTheFollowUpAtOnce()
    {
        var followUp = new WindowDetailView.LoadFollowUp();
        var runs = 0;
        var count = () => Interlocked.Increment(ref runs);

        Assert.True(followUp.Register(Task.CompletedTask, () => count()));
        Assert.Equal(1, Volatile.Read(ref runs));
        Assert.False(followUp.Register(Task.CompletedTask, () => count()));
        Assert.Equal(1, Volatile.Read(ref runs));
    }

    /// <summary>
    ///     Review 22:37 (1), an incomplete initial settings load: a real store whose first load the test holds (its
    ///     file does not exist, so the load reads the legacy import, which waits for the test). Three resolves return
    ///     while the load is still held, each with the store's values now (Faithful's defaults: LOD distance Game, R =
    ///     16 cells, 65,536 units in Fallout 4); the first registers the follow-up, the other two do not. Once the test
    ///     lets the load finish, the follow-up runs once, and the next resolve gives the saved rows (LOD distance 40
    ///     cells, R = 163,840 units) and registers nothing. Catches a resolve that waits for the load (it would return
    ///     only when the hold's bound ran out, with the load complete: the second IsCompleted assertion fails, it never
    ///     hangs), a follow-up per resolve, none, and a later resolve that keeps the defaults. It cannot tell a wait
    ///     that gives up before the load completes from no wait; the source contract pins that the grid build does not
    ///     call the waiting resolve.
    /// </summary>
    [Fact]
    public async Task ResolveWithoutWaiting_AnIncompleteInitialLoad_ReturnsAtOnceAndAppliesTheSavedRowsLater()
    {
        using var release = new ManualResetEventSlim();
        var store = HeldStore(release);
        var followUp = new WindowDetailView.LoadFollowUp();
        var followUps = 0;
        var followedUp = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var applyWhenLoaded = () =>
        {
            Interlocked.Increment(ref followUps);
            followedUp.TrySetResult();
        };
        var load = store.Ready;
        try
        {
            Assert.False(load.IsCompleted);

            var first = WindowDetailView.ResolveWithoutWaiting(store, BethesdaGame.Fallout4, NoEnvironment, followUp,
                applyWhenLoaded, out var firstRegistered);
            _ = WindowDetailView.ResolveWithoutWaiting(store, BethesdaGame.Fallout4, NoEnvironment, followUp,
                applyWhenLoaded, out var secondRegistered);
            var third = WindowDetailView.ResolveWithoutWaiting(store, BethesdaGame.Fallout4, NoEnvironment, followUp,
                applyWhenLoaded, out var thirdRegistered);

            Assert.False(load.IsCompleted);
            Assert.True(firstRegistered);
            Assert.False(secondRegistered);
            Assert.False(thirdRegistered);
            Assert.Equal(0, Volatile.Read(ref followUps));
            Assert.Equal(DetailMode.Saved, first.Mode);
            Assert.Equal(DetailValue.Game, first.LodDistance.Value);
            Assert.Equal(65_536f, FullDetailUnits(first, 4096f));
            Assert.Equal(65_536f, FullDetailUnits(third, 4096f));
        }
        finally
        {
            release.Set();
            // The load writes into the directory Dispose deletes: wait for it here too, bounded and never throwing,
            // so that a failed assertion above stays the failure reported.
            _ = await Task.WhenAny(load, Task.Delay(Deadline, TestContext.Current.CancellationToken));
        }

        await load.WaitAsync(Deadline, TestContext.Current.CancellationToken);
        await followedUp.Task.WaitAsync(Deadline, TestContext.Current.CancellationToken);
        var later = WindowDetailView.ResolveWithoutWaiting(store, BethesdaGame.Fallout4, NoEnvironment, followUp,
            applyWhenLoaded, out var laterRegistered);

        Assert.False(laterRegistered);
        Assert.Equal(DetailValue.Of(40f), later.LodDistance.Value);
        Assert.Equal(163_840f, FullDetailUnits(later, 4096f));
        Assert.Equal(1, Volatile.Read(ref followUps));
    }

    /// <summary>
    ///     Review 22:37 (1), a host without the store (the profilers): the defaults for a perspective view, no
    ///     follow-up registered, none run. Catches a resolve without a view (the rows would not apply) and a
    ///     registration with nothing to wait for.
    /// </summary>
    [Fact]
    public void ResolveWithoutWaiting_NoStore_ResolvesTheDefaultsAndRegistersNothing()
    {
        var followUp = new WindowDetailView.LoadFollowUp();
        var runs = 0;

        var resolved = WindowDetailView.ResolveWithoutWaiting(null, BethesdaGame.Fallout4, NoEnvironment, followUp,
            () => Interlocked.Increment(ref runs), out var registered);

        Assert.False(registered);
        Assert.Equal(0, Volatile.Read(ref runs));
        Assert.Equal(DetailMode.Defaults, resolved.Mode);
        Assert.True(resolved.DrawDistance.Applies);
        Assert.Equal(65_536f, FullDetailUnits(resolved, 4096f));
    }

    /// <summary>
    ///     Review 22:37 (1), the same-world snapshot: the pipeline build's resolve is reused only when it was made for
    ///     the data object the grid is built for. Catches a reuse of a record that is merely there (revision 1's
    ///     pipeline record is never cleared: another world's resolve, another game's rows, at the new world's cell
    ///     size), and a snapshot invented where there is none.
    /// </summary>
    [Fact]
    public void SameWorldSnapshot_OnlyTheCurrentDataObjectsResolve()
    {
        var snapshot = Saved(DetailPreset.Faithful, BethesdaGame.Fallout4);
        var previous = new object();
        var current = new object();

        Assert.Same(snapshot, WindowDetailView.SameWorldSnapshot(snapshot, current, current));
        Assert.Null(WindowDetailView.SameWorldSnapshot(snapshot, previous, current));
        Assert.Null(WindowDetailView.SameWorldSnapshot(snapshot, null, current));
        Assert.Null(WindowDetailView.SameWorldSnapshot(null, current, current));
    }

    /// <summary>
    ///     Review 22:37 (2), a world replacement before the first grid construction: a re-resolve may move full detail
    ///     only in the world the rows were applied to, at its cell size. Refused when nothing was applied since the
    ///     last reset, when LoadData replaced the data object (same cell size, and a new one: a Fallout world, then
    ///     Morrowind), when the replacing object is equal but not the same, and when the view's cell size is not the
    ///     data's; allowed once the grid build applied this world at its cell size. Catches a guard on the data object
    ///     alone, on the cell size alone, an Equals comparison in place of the reference, and revision 1's test (an
    ///     applied record exists), which applied the new game's rows at the previous world's cell size.
    /// </summary>
    [Fact]
    public void AppliedToWorld_RefusesUntilTheCurrentWorldsGridAppliedItAtItsCellSize()
    {
        var previous = new object();
        var current = new object();

        Assert.False(WindowDetailView.AppliedToWorld(null, 4096f, current, 4096f));
        Assert.False(WindowDetailView.AppliedToWorld(previous, 4096f, current, 4096f));
        Assert.False(WindowDetailView.AppliedToWorld(previous, 4096f, current, 8192f));
        Assert.False(WindowDetailView.AppliedToWorld(new Version(1, 0), 4096f, new Version(1, 0), 4096f));
        Assert.False(WindowDetailView.AppliedToWorld(current, 4096f, current, 8192f));
        Assert.True(WindowDetailView.AppliedToWorld(current, 8192f, current, 8192f));
        Assert.True(WindowDetailView.AppliedToWorld(current, 4096f, current, 4096f));
    }

    /// <summary>
    ///     T46: inside the draw distance a press saves LOD distance = c, in whole cells (owner, review page, December
    ///     8). Fallout 4 under Faithful requests 16 cells (65,536 units; D is 250,000): Page Up saves 20 cells (81,920
    ///     units), Page Down 13 (12.8 rounded), Draw distance still Best. Fallout 4 under Quality (LOD distance Never)
    ///     requests its 250,000-unit draw distance (61.04 cells): Page Down saves LOD distance 49 cells (48.83 rounded;
    ///     200,704 units, inside D). The same call from 200,000 units (48.83 cells) saves 39 cells: that is what the
    ///     window would save if it stepped from a memory-limited drawn distance, which T47 bans. Near misses: Draw
    ///     distance stepped where LOD distance is the edge (no visible change), the step taken from the saved row
    ///     instead of the request, a request that is not the input, and the two decimals of before (12.8, 48.83).
    /// </summary>
    [Fact]
    public void PageStep_InsideTheDrawDistance_SavesTheLodDistance()
    {
        var faithful = ViewerDetailPresets.Settings(DetailPreset.Faithful);
        var fallout4 = Distances(Resolve(faithful, BethesdaGame.Fallout4), 4096f);

        Assert.Equal(faithful with { LodDistance = DetailValue.Of(20f) },
            WindowDetailView.PageStep(faithful, fallout4, 65_536f, 4096f, ViewLimitUnits, PageUp));
        Assert.Equal(faithful with { LodDistance = DetailValue.Of(13f) },
            WindowDetailView.PageStep(faithful, fallout4, 65_536f, 4096f, ViewLimitUnits, PageDown));

        var quality = ViewerDetailPresets.Settings(DetailPreset.Quality);
        var fallout4Quality = Distances(Resolve(quality, BethesdaGame.Fallout4), 4096f);
        Assert.Equal(quality with { LodDistance = DetailValue.Of(49f) },
            WindowDetailView.PageStep(quality, fallout4Quality, 250_000f, 4096f, ViewLimitUnits, PageDown));
        Assert.Equal(quality with { LodDistance = DetailValue.Of(39f) },
            WindowDetailView.PageStep(quality, fallout4Quality, 200_000f, 4096f, ViewLimitUnits, PageDown));
    }

    /// <summary>
    ///     T46, whole cells (owner, review page, December 8: "why are the LOD and draw distance not an integer amount
    ///     of cells?"): every press saves a whole number of cells, at least one cell past the request. Fallout 4 under
    ///     Faithful (D = 250,000 units), LOD distance pressed up from 1 cell: 2, 3, 4, 5, 6, 8, 10, 13, 16, 20, 25, 31,
    ///     39, 49 and 61 cells (249,856 units, still inside D; the press after it stops at D, as
    ///     PageStep_ReachingTheDrawDistance_StopsAtItFirst shows). Pressed down from 16 cells: 13, 10, 8, 6, 5, 4, 3, 2
    ///     and 1, where the next press saves nothing. A number with decimals saved before this change (LOD distance
    ///     31.25 cells, 128,000 units) steps to whole cells: 39 up, 25 down. Near misses: the two decimals of before
    ///     (31.25, 39.06, 12.8), Page Up stuck at 1 cell and Page Down stuck at 2 (1.25 and 1.6 rounded back), 2.5
    ///     rounded to 2 (half to even), and 61.25 rounded past D.
    /// </summary>
    [Fact]
    public void PageStep_SavesWholeCellsAtLeastOneCellPastTheRequest()
    {
        var faithful = ViewerDetailPresets.Settings(DetailPreset.Faithful);
        float[] up = [2f, 3f, 4f, 5f, 6f, 8f, 10f, 13f, 16f, 20f, 25f, 31f, 39f, 49f, 61f];
        float[] down = [13f, 10f, 8f, 6f, 5f, 4f, 3f, 2f, 1f];

        var cells = 1f;
        foreach (var next in up)
        {
            var lod = faithful with { LodDistance = DetailValue.Of(cells) };
            Assert.Equal(faithful with { LodDistance = DetailValue.Of(next) },
                WindowDetailView.PageStep(lod, Distances(Resolve(lod, BethesdaGame.Fallout4), 4096f), cells * 4096f,
                    4096f, ViewLimitUnits, PageUp));
            cells = next;
        }

        cells = 16f;
        foreach (var next in down)
        {
            var lod = faithful with { LodDistance = DetailValue.Of(cells) };
            Assert.Equal(faithful with { LodDistance = DetailValue.Of(next) },
                WindowDetailView.PageStep(lod, Distances(Resolve(lod, BethesdaGame.Fallout4), 4096f), cells * 4096f,
                    4096f, ViewLimitUnits, PageDown));
            cells = next;
        }

        var lod1 = faithful with { LodDistance = DetailValue.Of(1f) };
        Assert.Null(WindowDetailView.PageStep(lod1, Distances(Resolve(lod1, BethesdaGame.Fallout4), 4096f), 4096f,
            4096f, ViewLimitUnits, PageDown));

        var lod3125 = faithful with { LodDistance = DetailValue.Of(31.25f) };
        var before = Distances(Resolve(lod3125, BethesdaGame.Fallout4), 4096f);
        Assert.Equal(faithful with { LodDistance = DetailValue.Of(39f) },
            WindowDetailView.PageStep(lod3125, before, 128_000f, 4096f, ViewLimitUnits, PageUp));
        Assert.Equal(faithful with { LodDistance = DetailValue.Of(25f) },
            WindowDetailView.PageStep(lod3125, before, 128_000f, 4096f, ViewLimitUnits, PageDown));
    }

    /// <summary>
    ///     T46: a press made from the draw distance D saves LOD distance Never and Draw distance = c. Morrowind
    ///     (8,192-unit cells) under Faithful requests 16 cells, which is D (LOD distance Game is D there): Page Up's
    ///     20 cells (163,840 units) pass D = 131,072. Fallout 3 with LOD distance Never requests its 125,000-unit D
    ///     (30.517578125 cells): Page Up's 38 cells (38.15 rounded; 155,648 units) pass it. Near misses: LOD distance
    ///     = c saved past D, which draws nothing more (R = min(L, D)), and 38.15 (the two decimals of before).
    /// </summary>
    [Fact]
    public void PageStep_FromTheDrawDistance_SavesNeverAndTheDrawDistance()
    {
        var faithful = ViewerDetailPresets.Settings(DetailPreset.Faithful);
        Assert.Equal(
            faithful with
            {
                LodDistance = DetailValue.Never,
                DrawDistance = DetailValue.Of(20f)
            },
            WindowDetailView.PageStep(faithful, Distances(Resolve(faithful, BethesdaGame.Morrowind), 8192f),
                131_072f, 8192f, ViewLimitUnits, PageUp));

        var never = faithful with { LodDistance = DetailValue.Never };
        Assert.Equal(
            faithful with
            {
                LodDistance = DetailValue.Never,
                DrawDistance = DetailValue.Of(38f)
            },
            WindowDetailView.PageStep(never, Distances(Resolve(never, BethesdaGame.Fallout3), 4096f), 125_000f,
                4096f, ViewLimitUnits, PageUp));
    }

    /// <summary>
    ///     T46, the fix pass of November 15 (B2): a press that reaches or passes D from a request below it stops at D
    ///     first: LOD distance Never, Draw distance kept, so the Draw row keeps its preset and the game's exact D.
    ///     Fallout 4 under Faithful, the seventh Page Up from 16 cells (LOD distance 61 cells, request 249,856 units):
    ///     c is 76 cells (311,296 units, past D = 250,000), saved as LOD distance Never with Draw distance Best; the
    ///     press after it (request 250,000, 61.04 cells) saves Draw distance 76 cells; Page Down from D saves LOD
    ///     distance 49 with Draw distance Best. Skyrim under Performance (D, the game's Low, is 75,000 units): the
    ///     first Page Up from 16 cells (20 cells, 81,920 units) saves LOD distance Never with Draw distance Low; the
    ///     press after it (request 75,000, 18.31 cells) saves Draw distance 23 cells. Fallout 3 with LOD distance 25
    ///     cells (request 102,400): 31 cells (126,976 units) pass its 125,000-unit D, so LOD distance Never with Draw
    ///     distance Best. A request below D whose LOD distance is already Never (R is D in the saved rows; an unsaved
    ///     press lowered the request to 50 cells) writes Draw distance = c, 63 cells (62.5 rounded half away from
    ///     zero), never the same settings again. Near misses: Draw distance = c written on the crossing press (the
    ///     owner's "Performance keeps the game's draw distance" lost after one press, and with it the game's exact D),
    ///     and a press that saves nothing forever.
    /// </summary>
    [Fact]
    public void PageStep_ReachingTheDrawDistance_StopsAtItFirst()
    {
        var faithful = ViewerDetailPresets.Settings(DetailPreset.Faithful);
        var faithfulNever = faithful with { LodDistance = DetailValue.Never };
        var lod61 = faithful with { LodDistance = DetailValue.Of(61f) };
        Assert.Equal(faithfulNever,
            WindowDetailView.PageStep(lod61, Distances(Resolve(lod61, BethesdaGame.Fallout4), 4096f),
                249_856f, 4096f, ViewLimitUnits, PageUp));
        var fallout4AtD = Distances(Resolve(faithfulNever, BethesdaGame.Fallout4), 4096f);
        Assert.Equal(faithfulNever with { DrawDistance = DetailValue.Of(76f) },
            WindowDetailView.PageStep(faithfulNever, fallout4AtD, 250_000f, 4096f, ViewLimitUnits, PageUp));
        Assert.Equal(faithful with { LodDistance = DetailValue.Of(49f) },
            WindowDetailView.PageStep(faithfulNever, fallout4AtD, 250_000f, 4096f, ViewLimitUnits, PageDown));

        var performance = ViewerDetailPresets.Settings(DetailPreset.Performance);
        var performanceNever = performance with { LodDistance = DetailValue.Never };
        Assert.Equal(performanceNever,
            WindowDetailView.PageStep(performance, Distances(Resolve(performance, BethesdaGame.Skyrim), 4096f),
                65_536f, 4096f, ViewLimitUnits, PageUp));
        Assert.Equal(performanceNever with { DrawDistance = DetailValue.Of(23f) },
            WindowDetailView.PageStep(performanceNever, Distances(Resolve(performanceNever, BethesdaGame.Skyrim),
                4096f), 75_000f, 4096f, ViewLimitUnits, PageUp));

        var lod25 = faithful with { LodDistance = DetailValue.Of(25f) };
        Assert.Equal(faithfulNever,
            WindowDetailView.PageStep(lod25, Distances(Resolve(lod25, BethesdaGame.Fallout3), 4096f), 102_400f,
                4096f, ViewLimitUnits, PageUp));

        Assert.Equal(faithfulNever with { DrawDistance = DetailValue.Of(63f) },
            WindowDetailView.PageStep(faithfulNever, fallout4AtD, 204_800f, 4096f, ViewLimitUnits, PageUp));
    }

    /// <summary>
    ///     T46, the view's limit: Morrowind with Draw distance 200 cells and LOD distance Never requests the clamp's
    ///     800,000 units (97.66 cells). Page Up saves nothing (the saved 200 cells would draw nothing more); Page Down
    ///     saves LOD distance 78 cells (78.13 rounded) with Draw distance still 200, stepped from the request. Fallout
    ///     4 at the clamp: Page Up saves nothing. Near misses: LOD distance 160 cells (a step from the saved 200), and
    ///     a save past the view's limit.
    /// </summary>
    [Fact]
    public void PageStep_AtTheViewsLimit_StepsFromTheRequestAndSavesNothingPastIt()
    {
        var draw200 = ViewerDetailPresets.Settings(DetailPreset.Faithful) with
        {
            DrawDistance = DetailValue.Of(200f),
            LodDistance = DetailValue.Never
        };
        var morrowind = Distances(Resolve(draw200, BethesdaGame.Morrowind), 8192f);

        Assert.Null(WindowDetailView.PageStep(draw200, morrowind, 800_000f, 8192f, ViewLimitUnits, PageUp));
        Assert.Equal(draw200 with { LodDistance = DetailValue.Of(78f) },
            WindowDetailView.PageStep(draw200, morrowind, 800_000f, 8192f, ViewLimitUnits, PageDown));
        Assert.Null(WindowDetailView.PageStep(draw200, Distances(Resolve(draw200, BethesdaGame.Fallout4), 4096f),
            800_000f, 4096f, ViewLimitUnits, PageUp));
    }

    /// <summary>
    ///     T46, the rows' bounds: Starfield (100-unit cells) at 200 cells (20,000 units) Page Up, and Fallout 4 and
    ///     Morrowind at 4 cells Page Down, save nothing. Near miss: a save at a bound (Fallout 4's LOD distance 4 cells
    ///     written over Faithful's Game while the view stays at 4 cells).
    /// </summary>
    [Fact]
    public void PageStep_AtTheRowsBounds_SavesNothing()
    {
        var draw200 = ViewerDetailPresets.Settings(DetailPreset.Faithful) with
        {
            DrawDistance = DetailValue.Of(200f),
            LodDistance = DetailValue.Never
        };
        var faithful = ViewerDetailPresets.Settings(DetailPreset.Faithful);

        Assert.Null(WindowDetailView.PageStep(draw200, Distances(Resolve(draw200, BethesdaGame.Starfield), 100f),
            20_000f, 100f, ViewLimitUnits, PageUp));
        Assert.Null(WindowDetailView.PageStep(faithful, Distances(Resolve(faithful, BethesdaGame.Fallout4), 4096f),
            4096f, 4096f, ViewLimitUnits, PageDown));
        Assert.Null(WindowDetailView.PageStep(faithful, Distances(Resolve(faithful, BethesdaGame.Morrowind), 8192f),
            8192f, 8192f, ViewLimitUnits, PageDown));
    }

    /// <summary>
    ///     T46: a step whose result is what the store holds saves nothing. Fallout 4 with a saved LOD distance of 20
    ///     cells while the view requests 16 (the stress bookmark's unsaved distance): Page Up gives 20 again. Near
    ///     miss: a write that changes no key.
    /// </summary>
    [Fact]
    public void PageStep_ToTheStoredSettings_SavesNothing()
    {
        var lod20 = ViewerDetailPresets.Settings(DetailPreset.Faithful) with { LodDistance = DetailValue.Of(20f) };

        Assert.Null(WindowDetailView.PageStep(lod20, Distances(Resolve(lod20, BethesdaGame.Fallout4), 4096f),
            65_536f, 4096f, ViewLimitUnits, PageUp));
    }

    /// <summary>
    ///     T46: a factor of 1, 0, below zero or not finite, a request, cell size or limit not finite or not above
    ///     zero, and a limit below 4 cells (16,000 units at 4,096-unit cells) throw. Catches a step of 1 that would
    ///     save the request as a row, and a limit that would make the clamp's bounds cross.
    /// </summary>
    [Fact]
    public void PageStep_ThrowsForABadStepDistanceCellSizeOrLimit()
    {
        var faithful = ViewerDetailPresets.Settings(DetailPreset.Faithful);
        var distances = Distances(Resolve(faithful, BethesdaGame.Fallout4), 4096f);

        foreach (var factor in _badFactors)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                WindowDetailView.PageStep(faithful, distances, 65_536f, 4096f, ViewLimitUnits, factor));
        }

        foreach (var bad in _badDistances)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                WindowDetailView.PageStep(faithful, distances, bad, 4096f, ViewLimitUnits, PageUp));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                WindowDetailView.PageStep(faithful, distances, 65_536f, bad, ViewLimitUnits, PageUp));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                WindowDetailView.PageStep(faithful, distances, 65_536f, 4096f, bad, PageUp));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            WindowDetailView.PageStep(faithful, distances, 4_000f, 4096f, 4_000f, PageUp));
    }

    /// <summary>
    ///     T46, the log line: the key, the next full detail in cells and the rows saved, in row order, invariant
    ///     culture (the Skyrim and Page Down cases run under de-DE). A press that stopped at D (fix pass of November
    ///     15, B2) names D's cells, which keep the game's decimals: 61.04 for Fallout 4's 250,000 units, 18.31 for
    ///     Skyrim's Low 75,000. A step names its whole cells (78 for Morrowind's Page Down from the view's limit).
    ///     Catches the cells of the wrong row, the step's c named for a press that stopped at D (20 for Skyrim),
    ///     "Never" in place of the stored word "never", the rows in the other order, a comma decimal (18,31), a line
    ///     for a press that saved nothing, a LOD distance no step saves, and a cell size that is not finite and above
    ///     zero.
    /// </summary>
    [Fact]
    public void PageLine_NamesTheKeyTheCellsAndTheSavedRows()
    {
        var faithful = ViewerDetailPresets.Settings(DetailPreset.Faithful);
        var lod20 = faithful with { LodDistance = DetailValue.Of(20f) };
        var fallout4 = Distances(Resolve(faithful, BethesdaGame.Fallout4), 4096f);
        Assert.Equal("[Performance] Page Up: full detail 20 cells; saved LodDistance = 20",
            WindowDetailView.PageLine("Page Up", faithful, lod20, fallout4, 4096f));
        Assert.Equal("[Performance] Page Up: full detail 20 cells; saved DrawDistance = 20, LodDistance = never",
            WindowDetailView.PageLine("Page Up", faithful, faithful with
            {
                LodDistance = DetailValue.Never,
                DrawDistance = DetailValue.Of(20f)
            }, fallout4, 4096f));

        var lod61 = faithful with { LodDistance = DetailValue.Of(61f) };
        Assert.Equal("[Performance] Page Up: full detail 61.04 cells; saved LodDistance = never",
            WindowDetailView.PageLine("Page Up", lod61, faithful with { LodDistance = DetailValue.Never },
                Distances(Resolve(lod61, BethesdaGame.Fallout4), 4096f), 4096f));
        var performance = ViewerDetailPresets.Settings(DetailPreset.Performance);

        var draw200 = faithful with
        {
            DrawDistance = DetailValue.Of(200f),
            LodDistance = DetailValue.Never
        };
        var morrowind = Distances(Resolve(draw200, BethesdaGame.Morrowind), 8192f);
        var culture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            Assert.Equal("[Performance] Page Up: full detail 18.31 cells; saved LodDistance = never",
                WindowDetailView.PageLine("Page Up", performance, performance with { LodDistance = DetailValue.Never },
                    Distances(Resolve(performance, BethesdaGame.Skyrim), 4096f), 4096f));
            Assert.Equal("[Performance] Page Down: full detail 78 cells; saved LodDistance = 78",
                WindowDetailView.PageLine("Page Down", draw200, draw200 with { LodDistance = DetailValue.Of(78f) },
                    morrowind, 8192f));
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        Assert.Throws<ArgumentException>(() => WindowDetailView.PageLine("Page Up", lod20, lod20, fallout4, 4096f));
        Assert.Throws<ArgumentException>(() =>
            WindowDetailView.PageLine("Page Up", lod20, faithful, fallout4, 4096f));
        foreach (var bad in _badDistances)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                WindowDetailView.PageLine("Page Up", faithful, lod20, fallout4, bad));
        }
    }

    /// <summary>
    ///     A store over this instance's directory and no file: its first load reads the legacy import, which holds the
    ///     load until <paramref name="release" /> is set (at most <see cref="Deadline" />), then gives
    ///     <see cref="SavedLodDistance40" />.
    /// </summary>
    private ViewerDetailSettingsStore HeldStore(ManualResetEventSlim release)
    {
        var file = new WorkflowSettingsStore(Path.Combine(_directory, "workflows.json"), () =>
        {
            _ = release.Wait(Deadline, TestContext.Current.CancellationToken);
            return SavedLodDistance40;
        });
        return new ViewerDetailSettingsStore(file, static _ => { });
    }

    /// <summary>A preset's settings, saved, resolved for a perspective view with the production table.</summary>
    private static ResolvedViewerDetail Saved(DetailPreset preset, BethesdaGame game)
    {
        return Resolve(ViewerDetailPresets.Settings(preset), game);
    }

    /// <summary>The settings, saved, resolved for a perspective view with the production table.</summary>
    private static ResolvedViewerDetail Resolve(ViewerDetailSettings settings, BethesdaGame game)
    {
        return ViewerDetailResolver.Resolve(settings, DetailMode.Saved, game, NoEnvironment, DetailView.Perspective);
    }

    /// <summary>The distances of an applying resolve; fails the test where there are none.</summary>
    private static DetailDistances Distances(ResolvedViewerDetail resolved, float cellSize)
    {
        var distances = DetailDistances.For(resolved, cellSize);
        Assert.NotNull(distances);
        return distances;
    }

    /// <summary>R, the full detail distance the window hands its funnel, in game units.</summary>
    private static float FullDetailUnits(ResolvedViewerDetail resolved, float cellSize)
    {
        return Distances(resolved, cellSize).FullDetailUnits;
    }
}
