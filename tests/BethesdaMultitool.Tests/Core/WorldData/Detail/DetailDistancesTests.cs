using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData.Detail;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Detail;

/// <summary>
///     The View rows in game units (design PERF-P3A 4.8 and 5.3), step P3a, tests T22 to T27: what the owner's preset
///     table of November 13 resolves to per game and preset under a perspective view, with the production table. Every
///     expected value is a literal written from the design's tables (the games' values of 5.2 and cells of 4,096 units
///     unless a test says otherwise), never read back from the code under test. Every distance is a whole number of
///     units below 2^24, so each float comparison is exact.
/// </summary>
public sealed class DetailDistancesTests
{
    /// <summary>The exterior cell of every game but Morrowind and Starfield, in game units.</summary>
    private const float Cell = 4096f;

    private static readonly Func<string, string?> NoEnvironment = static _ => null;

    /// <summary>
    ///     T22: Fallout 76 under Faithful. Draw distance is Best, from the preset, applying, not read (the Fallout
    ///     76 value is Inferred from Fallout 4); LOD distance Game, applying, not read; Cell LODs does not apply (no
    ///     game's far models are drawn). D is the Ultra file's 250,000 units, R is 16 cells (65,536 units), the
    ///     view's edge is the LOD distance and the draw distance is not shown. Catches 161,232 (the compiled far-land
    ///     lane's default), Cell LODs applying to Fallout 76 (the November 11 lane), and a GameRead of true for an
    ///     Inferred value.
    /// </summary>
    [Fact]
    public void Fallout76UnderFaithful()
    {
        var resolved = Resolve(DetailMode.Defaults, BethesdaGame.Fallout76);

        Assert.Equal(Row(DetailValue.Best, DetailSource.Default, true, false), resolved.DrawDistance);
        Assert.Equal(Row(DetailValue.Game, DetailSource.Default, true, false), resolved.LodDistance);
        Assert.Equal(new ResolvedDetailValue<bool>(true, DetailSource.Default, false, false), resolved.CellLods);
        var distances = Distances(resolved, Cell);
        Assert.Equal(250_000f, distances.DrawDistanceUnits);
        Assert.Equal(65_536f, distances.FullDetailUnits);
        Assert.False(distances.DrawsCellLods);
        Assert.Equal("LodDistance", distances.ViewEdgeRow);
        Assert.False(distances.DrawDistanceShown);
    }

    /// <summary>
    ///     T23: Fallout 4 under Performance. Draw distance is Low, from the preset, applying, and read (GameRead comes
    ///     from Faithful's Best, whose use is read in Fallout4.exe, never from the preset); D is the Low file's 100,000
    ///     units, R 65,536, not shown. Catches Best's 250,000 under Performance and a GameRead taken from the preset.
    /// </summary>
    [Fact]
    public void Fallout4UnderPerformance()
    {
        var resolved = Resolve(DetailMode.Performance, BethesdaGame.Fallout4);

        Assert.Equal(Row(DetailValue.Low, DetailSource.Default, true, true), resolved.DrawDistance);
        var distances = Distances(resolved, Cell);
        Assert.Equal(100_000f, distances.DrawDistanceUnits);
        Assert.Equal(65_536f, distances.FullDetailUnits);
        Assert.Equal("LodDistance", distances.ViewEdgeRow);
        Assert.False(distances.DrawDistanceShown);
    }

    /// <summary>
    ///     T24: Fallout 4 under Quality. LOD distance is Never, from the preset, applying, not read; Cell LODs keeps
    ///     Faithful's on and does not apply. D = R = 250,000 units, the view's edge is the draw distance and it is
    ///     shown. Catches R left at 16 cells (65,536) under Never, and Quality's Cell LODs off given to a row that does
    ///     not apply.
    /// </summary>
    [Fact]
    public void Fallout4UnderQuality()
    {
        var resolved = Resolve(DetailMode.Quality, BethesdaGame.Fallout4);

        Assert.Equal(Row(DetailValue.Best, DetailSource.Default, true, true), resolved.DrawDistance);
        Assert.Equal(Row(DetailValue.Never, DetailSource.Default, true, false), resolved.LodDistance);
        Assert.Equal(new ResolvedDetailValue<bool>(true, DetailSource.Default, false, false), resolved.CellLods);
        var distances = Distances(resolved, Cell);
        Assert.Equal(250_000f, distances.DrawDistanceUnits);
        Assert.Equal(250_000f, distances.FullDetailUnits);
        Assert.False(distances.DrawsCellLods);
        Assert.Equal("DrawDistance", distances.ViewEdgeRow);
        Assert.True(distances.DrawDistanceShown);
    }

    /// <summary>
    ///     T25, the distances' half (the resolver's half is in ViewerDetailResolverTests): saved Faithful with Draw
    ///     distance 40 cells on Fallout 76 is 40 x 4,096 = 163,840 units, a number between Low's 100,000 and Best's
    ///     250,000; full detail still ends at 16 cells (65,536). Catches a number of cells read as game units (40) or
    ///     taken from the game's file (250,000).
    /// </summary>
    [Fact]
    public void Fallout76NumberBetweenLowAndBest()
    {
        var settings = ViewerDetailPresets.Settings(DetailPreset.Faithful) with { DrawDistance = DetailValue.Of(40f) };
        var distances = Distances(Resolve(settings, DetailMode.Saved, BethesdaGame.Fallout76), Cell);

        Assert.Equal(163_840f, distances.DrawDistanceUnits);
        Assert.Equal(65_536f, distances.FullDetailUnits);
        Assert.Equal("LodDistance", distances.ViewEdgeRow);
        Assert.False(distances.DrawDistanceShown);
    }

    /// <summary>
    ///     T26: saved Faithful with LOD distance Never on Fallout 76: LOD distance (Never, Saved, applying, not
    ///     read), R = D = 250,000 units, the view's edge is the draw distance, and no cell LODs draw. Catches R left at
    ///     16 cells (65,536) for a saved Never, and Cell LODs drawn because R reaches D.
    /// </summary>
    [Fact]
    public void Fallout76LodDistanceNever()
    {
        var settings = ViewerDetailPresets.Settings(DetailPreset.Faithful) with { LodDistance = DetailValue.Never };
        var resolved = Resolve(settings, DetailMode.Saved, BethesdaGame.Fallout76);

        Assert.Equal(Row(DetailValue.Never, DetailSource.Saved, true, false), resolved.LodDistance);
        var distances = Distances(resolved, Cell);
        Assert.Equal(250_000f, distances.DrawDistanceUnits);
        Assert.Equal(250_000f, distances.FullDetailUnits);
        Assert.Equal("DrawDistance", distances.ViewEdgeRow);
        Assert.False(distances.DrawsCellLods);
        Assert.True(distances.DrawDistanceShown);
    }

    /// <summary>
    ///     T27: Morrowind has no Draw distance value, so Best and Low are both ours, 16 cells, and with the caller's
    ///     8,192-unit cell D = R = 131,072 units under Faithful and Performance; its Draw distance applies, from the
    ///     preset, not read. Catches 65,536 (a 4,096-unit default cell, GameProfiles' Morrowind default) and a
    ///     Morrowind value that does not apply.
    /// </summary>
    [Fact]
    public void MorrowindTakesOurSixteenCellsOfItsOwnCellSize()
    {
        foreach (var (mode, value) in new[]
                 {
                     (DetailMode.Defaults, DetailValue.Best), (DetailMode.Performance, DetailValue.Low)
                 })
        {
            var resolved = Resolve(mode, BethesdaGame.Morrowind);

            Assert.Equal(Row(value, DetailSource.Default, true, false), resolved.DrawDistance);
            var distances = Distances(resolved, 8192f);
            Assert.Equal(131_072f, distances.DrawDistanceUnits);
            Assert.Equal(131_072f, distances.FullDetailUnits);
            Assert.Equal("DrawDistance", distances.ViewEdgeRow);
            Assert.True(distances.DrawDistanceShown);
        }
    }

    /// <summary>
    ///     T27: Starfield has no Draw distance value either: with the caller's 100-unit cell D = R = 16 x 100 = 1,600
    ///     units. Catches 65,536 (a 4,096-unit cell for every game) and a Starfield value taken from another game's
    ///     file (any of them is at least 75,000 units).
    /// </summary>
    [Fact]
    public void StarfieldTakesOurSixteenCellsOfItsOwnCellSize()
    {
        var distances = Distances(Resolve(DetailMode.Defaults, BethesdaGame.Starfield), 100f);

        Assert.Equal(1_600f, distances.DrawDistanceUnits);
        Assert.Equal(1_600f, distances.FullDetailUnits);
        Assert.Equal("DrawDistance", distances.ViewEdgeRow);
        Assert.True(distances.DrawDistanceShown);
    }

    /// <summary>
    ///     T27: Oblivion under Performance takes its one value, 25 cells of 4,096 (102,400 units), and Fallout 3 under
    ///     Faithful its 125,000; both keep full detail to 16 cells (65,536). Catches Oblivion's 100,000 or 98,304 (the
    ///     Xbox 360 file's 24 cells), Fallout 3's 81,920 (uGridDistantCount 20 read as cells), and a game with a value
    ///     whose LOD distance Game becomes D.
    /// </summary>
    [Fact]
    public void OblivionAndFallout3TakeTheirOneValue()
    {
        var oblivion = Distances(Resolve(DetailMode.Performance, BethesdaGame.Oblivion), Cell);
        Assert.Equal(102_400f, oblivion.DrawDistanceUnits);
        Assert.Equal(65_536f, oblivion.FullDetailUnits);

        var fallout3 = Distances(Resolve(DetailMode.Defaults, BethesdaGame.Fallout3), Cell);
        Assert.Equal(125_000f, fallout3.DrawDistanceUnits);
        Assert.Equal(65_536f, fallout3.FullDetailUnits);
        Assert.Equal("LodDistance", fallout3.ViewEdgeRow);
    }

    /// <summary>
    ///     T27: a cell size of 0, -1 or NaN is refused, also for a resolution whose Draw distance does not apply; and
    ///     there are no distances where Draw distance does not apply: an orthographic capture, an unnamed view (the
    ///     signature without a view) and an unknown game under Perspective. Catches a zero or negative D, a NaN that
    ///     reaches the view, and distances made for a view the rows do not apply to.
    /// </summary>
    [Fact]
    public void BadCellSizesAreRefused_AndRowsThatDoNotApplyHaveNoDistances()
    {
        var applying = Resolve(DetailMode.Defaults, BethesdaGame.Fallout4);
        var orthographic = ViewerDetailResolver.Resolve(
            new ViewerDetailSettings(), DetailMode.Defaults, BethesdaGame.Fallout4, NoEnvironment,
            DetailView.Orthographic);
        foreach (var cellSize in new[] { 0f, -1f, float.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => DetailDistances.For(applying, cellSize));
            Assert.Throws<ArgumentOutOfRangeException>(() => DetailDistances.For(orthographic, cellSize));
        }

        Assert.Null(DetailDistances.For(orthographic, Cell));
        Assert.Null(DetailDistances.For(
            ViewerDetailResolver.Resolve(
                new ViewerDetailSettings(), DetailMode.Defaults, BethesdaGame.Fallout4, NoEnvironment),
            Cell));
        Assert.Null(DetailDistances.For(
            ViewerDetailResolver.Resolve(
                new ViewerDetailSettings(), DetailMode.Defaults, BethesdaGame.Fallout4, NoEnvironment,
                DetailView.Unset),
            Cell));
        Assert.Null(DetailDistances.For(Resolve(DetailMode.Defaults, BethesdaGame.Unknown), Cell));
    }

    /// <summary>
    ///     The View rows apply to Morrowind through Starfield only (design PERF-P3A D8 and 4.6 rule 5): for every
    ///     member of BethesdaGame under Perspective, Draw distance applies exactly for the eight games of the literal
    ///     set below, and there are no distances for Unknown or for any member after Starfield (the classic games, the
    ///     Travels titles, Brotherhood of Steel). Catches 'view == Perspective &amp;&amp; game != Unknown' (Draw
    ///     distance and our 16 cells applied to a classic world) and a missing upper bound (game &gt;= Morrowind).
    ///     LOD distance is checked the same way: catches a separate LOD distance condition that DetailDistances.For
    ///     never reads (LOD distance applied to a classic world while Draw distance is right).
    /// </summary>
    [Fact]
    public void ViewRowsApplyToMorrowindThroughStarfieldOnly()
    {
        var applying = new HashSet<BethesdaGame>
        {
            BethesdaGame.Morrowind, BethesdaGame.Oblivion, BethesdaGame.Fallout3, BethesdaGame.FalloutNewVegas,
            BethesdaGame.Skyrim, BethesdaGame.Fallout4, BethesdaGame.Fallout76, BethesdaGame.Starfield
        };
        foreach (var game in Enum.GetValues<BethesdaGame>())
        {
            var resolved = Resolve(DetailMode.Defaults, game);

            Assert.Equal(applying.Contains(game), resolved.DrawDistance.Applies);
            Assert.Equal(applying.Contains(game), resolved.LodDistance.Applies);
            if (!applying.Contains(game))
            {
                Assert.Null(DetailDistances.For(resolved, Cell));
            }
        }
    }

    /// <summary>
    ///     Draw distance's GameRead is true for Fallout 4 only, LOD distance's for no game (design PERF-P3A 4.6 rule
    ///     6 and the labels of 5.2): under Perspective and Faithful, Fallout 4's values are Read, Skyrim's, Fallout 3's
    ///     and New Vegas's ValueOnly, Fallout 76's and Oblivion's Inferred, and Morrowind and Starfield have none.
    ///     Catches a GameRead taken as 'Label is Read or ValueOnly' (Skyrim, Fallout 3 and New Vegas marked read) or
    ///     as 'Label is not Inferred' (the same three, and Morrowind and Starfield if a missing value counts), and a
    ///     LOD distance whose Game (ours, 16 cells) is marked read.
    /// </summary>
    [Fact]
    public void DrawDistanceIsGameReadForFallout4Only()
    {
        foreach (var (game, drawDistanceRead) in new[]
                 {
                     (BethesdaGame.Morrowind, false), (BethesdaGame.Oblivion, false), (BethesdaGame.Fallout3, false),
                     (BethesdaGame.FalloutNewVegas, false), (BethesdaGame.Skyrim, false),
                     (BethesdaGame.Fallout4, true), (BethesdaGame.Fallout76, false), (BethesdaGame.Starfield, false)
                 })
        {
            var resolved = Resolve(DetailMode.Defaults, game);

            Assert.Equal(drawDistanceRead, resolved.DrawDistance.GameRead);
            Assert.False(resolved.LodDistance.GameRead);
        }
    }

    /// <summary>
    ///     T44 (design PERF-P3B 4.8, X16): L, the LOD distance in game units, which the Performance card shows. Game is
    ///     our 16 cells where the game has a draw distance value (Fallout 4: 65,536) and D where it has none (Morrowind
    ///     at its 8,192-unit cell: 131,072 under Faithful; with Draw distance 40 cells, 327,680); a number is that many
    ///     cells (Fallout 4, 24 cells: 98,304, which is also R, below D = 250,000); Never has none (null), while R is
    ///     still D. Near misses: Never given D as its L (the card would show a number for Never), Morrowind's Game
    ///     given our 16 cells (131,072 with Draw distance 40 cells), and R changed by the new member.
    /// </summary>
    [Fact]
    public void LodDistanceUnitsIsTheLodDistanceInGameUnits()
    {
        var fallout4 = Distances(Resolve(DetailMode.Defaults, BethesdaGame.Fallout4), Cell);
        Assert.Equal(65_536f, fallout4.LodDistanceUnits);
        Assert.Equal(65_536f, fallout4.FullDetailUnits);

        var morrowind = Distances(Resolve(DetailMode.Defaults, BethesdaGame.Morrowind), 8192f);
        Assert.Equal(131_072f, morrowind.LodDistanceUnits);
        Assert.Equal(131_072f, morrowind.FullDetailUnits);

        var draw40 = ViewerDetailPresets.Settings(DetailPreset.Faithful) with { DrawDistance = DetailValue.Of(40f) };
        var morrowind40 = Distances(Resolve(draw40, DetailMode.Saved, BethesdaGame.Morrowind), 8192f);
        Assert.Equal(327_680f, morrowind40.LodDistanceUnits);
        Assert.Equal(327_680f, morrowind40.FullDetailUnits);

        var lod24 = ViewerDetailPresets.Settings(DetailPreset.Faithful) with { LodDistance = DetailValue.Of(24f) };
        var number = Distances(Resolve(lod24, DetailMode.Saved, BethesdaGame.Fallout4), Cell);
        Assert.Equal(98_304f, number.LodDistanceUnits);
        Assert.Equal(98_304f, number.FullDetailUnits);
        Assert.Equal(250_000f, number.DrawDistanceUnits);

        var never = Distances(Resolve(DetailMode.Quality, BethesdaGame.Fallout4), Cell);
        Assert.Null(never.LodDistanceUnits);
        Assert.Equal(250_000f, never.FullDetailUnits);
    }

    /// <summary>The production table's values for one mode and game, under a perspective view.</summary>
    private static ResolvedViewerDetail Resolve(DetailMode mode, BethesdaGame game)
    {
        return Resolve(new ViewerDetailSettings(), mode, game);
    }

    /// <summary>The settings resolved for one mode and game with the production table, under Perspective.</summary>
    private static ResolvedViewerDetail Resolve(ViewerDetailSettings settings, DetailMode mode, BethesdaGame game)
    {
        return ViewerDetailResolver.Resolve(settings, mode, game, NoEnvironment, DetailView.Perspective);
    }

    /// <summary>The distances of an applying resolution; fails the test where there are none.</summary>
    private static DetailDistances Distances(ResolvedViewerDetail resolved, float cellSize)
    {
        var distances = DetailDistances.For(resolved, cellSize);
        Assert.NotNull(distances);
        return distances;
    }

    /// <summary>One resolved distance row.</summary>
    private static ResolvedDetailValue<DetailValue> Row(
        DetailValue value, DetailSource source, bool applies, bool gameRead)
    {
        return new ResolvedDetailValue<DetailValue>(value, source, applies, gameRead);
    }
}
