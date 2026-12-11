using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData.Detail;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Detail;

/// <summary>
///     T41 and T44 (design PERF-P3B 4.7, 4.8, 7.1; addendum of November 15, B1, B2): the Performance card's preset
///     group and View rows, headless.
///     Every case uses the production table (<see cref="ViewerDetailPresetTable.Current" />); every expected key is a
///     literal written from the design, never read back from the code under test. The worlds are the 3D view's: cells
///     of 4,096 units (Morrowind 8,192) and the view's 800,000-unit clamp.
/// </summary>
public sealed class DetailCardTests
{
    private const float ViewLimit = 800_000f;

    private static readonly string[] _cardRows =
    [
        "MergedModels",
        "DrawDistance",
        "LodDistance",
        "GroundDetail"
    ];

    private static readonly DetailChoice[] _drawDistanceChoices =
    [
        DetailChoice.GameBest,
        DetailChoice.GameLow,
        DetailChoice.Custom
    ];

    private static readonly DetailChoice[] _lodDistanceChoices =
    [
        DetailChoice.Game,
        DetailChoice.Custom,
        DetailChoice.Never
    ];

    private static readonly (DetailValue Value, DetailChoice Choice)[] _valuesAndChoices =
    [
        (DetailValue.Best, DetailChoice.GameBest),
        (DetailValue.Low, DetailChoice.GameLow),
        (DetailValue.Game, DetailChoice.Game),
        (DetailValue.Never, DetailChoice.Never),
        (DetailValue.Of(24f), DetailChoice.Custom)
    ];

    private static readonly DetailWorld Fallout4World = new(BethesdaGame.Fallout4, 4096f, ViewLimit);
    private static readonly DetailWorld Fallout76World = new(BethesdaGame.Fallout76, 4096f, ViewLimit);
    private static readonly DetailWorld MorrowindWorld = new(BethesdaGame.Morrowind, 8192f, ViewLimit);

    /// <summary>
    ///     The changed line: no key for 0 changed rows, One for 1, Many for 2 and 3; a hand-written Cell LODs key alone
    ///     has no row on the card and gives no line. Near misses: Cell LODs counted (its only change would show "1 row
    ///     changed"), and a count of the applying rows only (Merged models changed in a file the card shows for every
    ///     game would be missed).
    /// </summary>
    [Fact]
    public void ChangedLineKey_CountsTheCardsRowsOnly()
    {
        var faithful = new ViewerDetailSettings();
        Assert.Null(DetailCard.ChangedLineKey(faithful));
        Assert.Equal(0, DetailCard.ChangedRowCount(faithful));
        Assert.Null(DetailCard.ChangedLineKey(ViewerDetailPresets.Settings(DetailPreset.Quality)));

        var lod24 = faithful with { LodDistance = DetailValue.Of(24f) };
        Assert.Equal("Performance_ChangedOne", DetailCard.ChangedLineKey(lod24));
        Assert.Equal(1, DetailCard.ChangedRowCount(lod24));

        var lod24MergedOff = faithful with
        {
            LodDistance = DetailValue.Of(24f),
            MergedModels = false
        };
        Assert.Equal("Performance_ChangedMany", DetailCard.ChangedLineKey(lod24MergedOff));
        Assert.Equal(2, DetailCard.ChangedRowCount(lod24MergedOff));

        var allThree = lod24MergedOff with { DrawDistance = DetailValue.Of(40f) };
        Assert.Equal("Performance_ChangedMany", DetailCard.ChangedLineKey(allThree));
        Assert.Equal(3, DetailCard.ChangedRowCount(allThree));

        // Ground detail (FO76-CLIPMAP-DRAW addendum C2) is a card row: alone it is one row, with the other three four.
        var ground64 = faithful with { GroundDetail = DetailValue.Of(64f) };
        Assert.Equal("Performance_ChangedOne", DetailCard.ChangedLineKey(ground64));
        Assert.Equal(1, DetailCard.ChangedRowCount(ground64));
        var allFour = allThree with { GroundDetail = DetailValue.Of(64f) };
        Assert.Equal("Performance_ChangedMany", DetailCard.ChangedLineKey(allFour));
        Assert.Equal(4, DetailCard.ChangedRowCount(allFour));

        var cellLodsOnly = faithful with { CellLods = false };
        Assert.Null(DetailCard.ChangedLineKey(cellLodsOnly));
        Assert.Equal(0, DetailCard.ChangedRowCount(cellLodsOnly));

        var cellLodsAndLod = faithful with
        {
            CellLods = false,
            LodDistance = DetailValue.Of(24f)
        };
        Assert.Equal("Performance_ChangedOne", DetailCard.ChangedLineKey(cellLodsAndLod));
    }

    /// <summary>
    ///     The card's rows, literally, in row order, Ground detail last; no Cell LODs row (it applies to no game).
    /// </summary>
    [Fact]
    public void CardRows_AreLiteral()
    {
        Assert.Equal(_cardRows, DetailCard.CardRows);
    }

    /// <summary>The preset names' catalog keys; a value outside the enum throws.</summary>
    /// <param name="preset">The preset.</param>
    /// <param name="expected">Its name's key.</param>
    [Theory]
    [InlineData(DetailPreset.Faithful, "Performance_PresetNameFaithful")]
    [InlineData(DetailPreset.Performance, "Performance_PresetNamePerformance")]
    [InlineData(DetailPreset.Quality, "Performance_PresetNameQuality")]
    internal void PresetNameKey_NamesEachPreset(DetailPreset preset, string expected)
    {
        Assert.Equal(expected, DetailCard.PresetNameKey(preset));
    }

    /// <summary>A preset that is not a member of the enum is a programming error.</summary>
    [Fact]
    public void PresetNameKey_ThrowsForAnUnknownPreset()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => DetailCard.PresetNameKey((DetailPreset)99));
    }

    /// <summary>
    ///     No world open: whatever changes, it applies when a world opens. Near miss: "updates now" with nothing open.
    /// </summary>
    [Fact]
    public void StatusKey_WithNoWorld_ShowsNoSaveMessage()
    {
        Assert.Null(DetailCard.StatusKey(new ViewerDetailSettings(), ViewerDetailPresets.Settings(DetailPreset.Quality), null));
    }

    /// <summary>
    ///     A world the View rows do not apply to (a classic game, Unknown): its distance stays its default, and Merged
    ///     models does not apply, so nothing changes there. Near miss: "Applies when a world opens." for an open world.
    /// </summary>
    [Fact]
    public void StatusKey_InAWorldTheRowsDoNotApplyTo_ChangesNothing()
    {
        var unknown = new DetailWorld(BethesdaGame.Unknown, 4096f, ViewLimit);
        var quality = ViewerDetailPresets.Settings(DetailPreset.Quality);
        Assert.Equal("Performance_StatusViewNoChange",
            DetailCard.StatusKey(new ViewerDetailSettings(), quality, unknown));
    }

    /// <summary>
    ///     Live only where full detail R or an applying Merged models value moves. Fallout 76, Faithful to Performance:
    ///     R is 16 cells both ways (L = Game, 65,536, below both draw distances), and Merged models does not apply.
    ///     Fallout 4, Faithful to Performance: R 16 cells both ways, Merged models on both ways. Fallout 4, Faithful
    ///     to Quality: R 16 to 61.04 cells (65,536 to 250,000), Merged models off. Morrowind, Faithful to Quality: R is
    ///     the app's draw distance, 131,072, both ways. Near misses: a status read from the preset name alone ("updates
    ///     now" for every pick), and a status that ignores Merged models.
    /// </summary>
    [Fact]
    public void StatusKey_IsLiveOnlyWhereTheViewChanges()
    {
        var faithful = new ViewerDetailSettings();
        var performance = ViewerDetailPresets.Settings(DetailPreset.Performance);
        var quality = ViewerDetailPresets.Settings(DetailPreset.Quality);

        Assert.Equal("Performance_StatusViewNoChange", DetailCard.StatusKey(faithful, performance, Fallout76World));
        Assert.Equal("Performance_StatusViewNoChange", DetailCard.StatusKey(faithful, performance, Fallout4World));
        Assert.Equal("Performance_StatusViewLive", DetailCard.StatusKey(faithful, quality, Fallout4World));
        Assert.Equal("Performance_StatusViewLive", DetailCard.StatusKey(quality, faithful, Fallout4World));
        Assert.Equal("Performance_StatusViewNoChange", DetailCard.StatusKey(faithful, quality, MorrowindWorld));
    }

    /// <summary>
    ///     A changed row and the card's own Use preset values: Fallout 4 with LOD distance 24 cells (98,304 units,
    ///     below the 250,000 draw distance) against Faithful moves R between 98,304 and 65,536, both ways.
    /// </summary>
    [Fact]
    public void StatusKey_IsLiveWhenALodDistanceMovesFullDetail()
    {
        var faithful = new ViewerDetailSettings();
        var lod24 = new ViewerDetailSettings { LodDistance = DetailValue.Of(24f) };
        Assert.Equal("Performance_StatusViewLive", DetailCard.StatusKey(lod24, faithful, Fallout4World));
        Assert.Equal("Performance_StatusViewLive", DetailCard.StatusKey(faithful, lod24, Fallout4World));
    }

    /// <summary>
    ///     Merged models alone: live in Fallout 4, where it applies; nothing in Fallout 76, where it does not. Near
    ///     miss: a Merged models compare that ignores Applies.
    /// </summary>
    [Fact]
    public void StatusKey_MergedModelsCountsOnlyWhereItApplies()
    {
        var mergedOff = new ViewerDetailSettings { MergedModels = false };
        Assert.Equal("Performance_StatusViewLive",
            DetailCard.StatusKey(new ViewerDetailSettings(), mergedOff, Fallout4World));
        Assert.Equal("Performance_StatusViewNoChange",
            DetailCard.StatusKey(new ViewerDetailSettings(), mergedOff, Fallout76World));
    }

    /// <summary>
    ///     Past the view's clamp nothing changes: Morrowind (8,192-unit cells) with LOD distance Never and Draw
    ///     distance 150 cells (1,228,800 units) or 200 cells (1,638,400) is clamped to 800,000 both ways, as the view's
    ///     funnel clamps it. Near miss: the unclamped R, which says "updates now" for a change the view cannot draw.
    /// </summary>
    [Fact]
    public void StatusKey_PastTheViewsClamp_ChangesNothing()
    {
        var draw150 = new ViewerDetailSettings
        {
            DrawDistance = DetailValue.Of(150f),
            LodDistance = DetailValue.Never
        };
        var draw200 = draw150 with { DrawDistance = DetailValue.Of(200f) };
        Assert.Equal("Performance_StatusViewNoChange", DetailCard.StatusKey(draw150, draw200, MorrowindWorld));

        // Below the clamp the same change is live: 50 cells (409,600 units) to 90 (737,280).
        var draw50 = draw150 with { DrawDistance = DetailValue.Of(50f) };
        var draw90 = draw150 with { DrawDistance = DetailValue.Of(90f) };
        Assert.Equal("Performance_StatusViewLive", DetailCard.StatusKey(draw50, draw90, MorrowindWorld));
    }

    /// <summary>
    ///     Ground detail alone (FO76-CLIPMAP-DRAW addendum C2): in Fallout 76, the game's width to 64 cells and back,
    ///     and 16 to 32 cells, are live (R and Merged models do not move); in Fallout 4 the same change, which the row
    ///     does not apply to, changes nothing. Near misses: a status that ignores the row (Fallout 76 "No change" for
    ///     a wider ground), and one that ignores Applies (Fallout 4 "updates now" for a row it does not have).
    /// </summary>
    [Fact]
    public void StatusKey_GroundDetailIsLiveOnlyInFallout76()
    {
        var faithful = new ViewerDetailSettings();
        var sixtyFour = faithful with { GroundDetail = DetailValue.Of(64f) };
        var sixteen = faithful with { GroundDetail = DetailValue.Of(16f) };
        var thirtyTwo = faithful with { GroundDetail = DetailValue.Of(32f) };

        Assert.Equal("Performance_StatusViewLive", DetailCard.StatusKey(faithful, sixtyFour, Fallout76World));
        Assert.Equal("Performance_StatusViewLive", DetailCard.StatusKey(sixtyFour, faithful, Fallout76World));
        Assert.Equal("Performance_StatusViewLive", DetailCard.StatusKey(sixteen, thirtyTwo, Fallout76World));
        Assert.Equal("Performance_StatusViewNoChange", DetailCard.StatusKey(faithful, sixtyFour, Fallout4World));
        Assert.Null(DetailCard.StatusKey(faithful, sixtyFour, null));
    }

    /// <summary>
    ///     The Ground detail row's word (addendum C2; design 7.2's label "Our choice beyond the game's value"). Fallout
    ///     76 open: Faithful and Performance (the game's width) None; Quality (64 cells from the preset) Our choice; 16
    ///     cells saved under Faithful, or the game's width saved under Quality, Changed. Fallout 4 open: None whatever
    ///     is saved. No world: Changed for a changed row, else None (Quality's own 64 cells too), as the distance rows.
    ///     Its key is WordKey's (Performance_LabelOurs, Performance_LabelChanged). Near misses: Our choice at the
    ///     game's width, Changed for Quality's own value, a word in a game the row does not apply to, and Our choice
    ///     with no world open.
    /// </summary>
    [Fact]
    public void GroundDetailWord_FollowsTheRowsRules()
    {
        var faithful = new ViewerDetailSettings();
        var performance = ViewerDetailPresets.Settings(DetailPreset.Performance);
        var quality = ViewerDetailPresets.Settings(DetailPreset.Quality);
        var sixteen = faithful with { GroundDetail = DetailValue.Of(16f) };
        var qualityGame = quality with { GroundDetail = DetailValue.Game };

        Assert.Equal(DetailRowWord.None, DetailCard.GroundDetailWord(faithful, Fallout76World));
        Assert.Equal(DetailRowWord.None, DetailCard.GroundDetailWord(performance, Fallout76World));
        Assert.Equal(DetailRowWord.OurChoice, DetailCard.GroundDetailWord(quality, Fallout76World));
        Assert.Equal(DetailRowWord.Changed, DetailCard.GroundDetailWord(sixteen, Fallout76World));
        Assert.Equal(DetailRowWord.Changed, DetailCard.GroundDetailWord(qualityGame, Fallout76World));

        Assert.Equal(DetailRowWord.None, DetailCard.GroundDetailWord(quality, Fallout4World));
        Assert.Equal(DetailRowWord.None, DetailCard.GroundDetailWord(sixteen, Fallout4World));

        Assert.Equal(DetailRowWord.Changed, DetailCard.GroundDetailWord(sixteen, null));
        Assert.Equal(DetailRowWord.None, DetailCard.GroundDetailWord(quality, null));
        Assert.Equal(DetailRowWord.None, DetailCard.GroundDetailWord(faithful, null));

        Assert.Equal("Performance_LabelOurs", DetailCard.WordKey(DetailCard.GroundDetailWord(quality, Fallout76World)));
        Assert.Throws<ArgumentNullException>(() => DetailCard.GroundDetailWord(null!, Fallout76World));
    }

    /// <summary>A world whose numbers the view could not have reported is a programming error.</summary>
    [Fact]
    public void StatusKey_ThrowsForAWorldWithoutAUsableCellSizeOrLimit()
    {
        var faithful = new ViewerDetailSettings();
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DetailCard.StatusKey(faithful, faithful, new DetailWorld(BethesdaGame.Fallout4, 0f, ViewLimit)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DetailCard.StatusKey(faithful, faithful, new DetailWorld(BethesdaGame.Fallout4, 4096f, float.NaN)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DetailCard.StatusKey(faithful, faithful, new DetailWorld(BethesdaGame.Fallout4, 4096f, 4_000f)));
    }

    /// <summary>
    ///     T44 (design PERF-P3B 4.8, 5.2): the owner's table as the card shows it, for every game Morrowind to
    ///     Starfield and every preset, with the world open (cells of 4,096 units; Morrowind 8,192, Starfield 100): the
    ///     Draw distance's cells (D / cell: 30.517578125 is Fallout 3's 125,000, 61.03515625 the best files' 250,000,
    ///     24.4140625 the Low files' 100,000, 18.310546875 Skyrim's Low 75,000) and word, the LOD distance's cells
    ///     (null for Quality's Never) and word, and no row past the view's limit. Near misses: Fallout 4 Quality's
    ///     word None ("As the game") or Changed; Fallout 76 Quality's FullModels (its value is Inferred, not Read),
    ///     and likewise Oblivion, Fallout 3, New Vegas and Skyrim; a Not drawn under Quality, where R reaches D; a
    ///     Morrowind number at a 4,096-unit cell (8 cells); a number for Never.
    /// </summary>
    /// <param name="game">The open world's game.</param>
    /// <param name="preset">The preset, with no row changed.</param>
    /// <param name="drawCells">The Draw distance's cells.</param>
    /// <param name="drawWord">The Draw distance's word.</param>
    /// <param name="lodCells">The LOD distance's cells, or null.</param>
    /// <param name="lodWord">The LOD distance's word.</param>
    [Theory]
    [InlineData(BethesdaGame.Morrowind, DetailPreset.Faithful,
        16f, DetailRowWord.OurChoice, 16f, DetailRowWord.OurChoice)]
    [InlineData(BethesdaGame.Morrowind, DetailPreset.Performance,
        16f, DetailRowWord.OurChoice, 16f, DetailRowWord.OurChoice)]
    [InlineData(BethesdaGame.Morrowind, DetailPreset.Quality,
        16f, DetailRowWord.OurChoice, null, DetailRowWord.None)]
    [InlineData(BethesdaGame.Oblivion, DetailPreset.Faithful,
        25f, DetailRowWord.NotDrawn, 16f, DetailRowWord.OurChoice)]
    [InlineData(BethesdaGame.Oblivion, DetailPreset.Performance,
        25f, DetailRowWord.NotDrawn, 16f, DetailRowWord.OurChoice)]
    [InlineData(BethesdaGame.Oblivion, DetailPreset.Quality,
        25f, DetailRowWord.GameValue, null, DetailRowWord.None)]
    [InlineData(BethesdaGame.Fallout3, DetailPreset.Faithful,
        30.517578125f, DetailRowWord.NotDrawn, 16f, DetailRowWord.OurChoice)]
    [InlineData(BethesdaGame.Fallout3, DetailPreset.Performance,
        30.517578125f, DetailRowWord.NotDrawn, 16f, DetailRowWord.OurChoice)]
    [InlineData(BethesdaGame.Fallout3, DetailPreset.Quality,
        30.517578125f, DetailRowWord.GameValue, null, DetailRowWord.None)]
    [InlineData(BethesdaGame.FalloutNewVegas, DetailPreset.Faithful,
        30.517578125f, DetailRowWord.NotDrawn, 16f, DetailRowWord.OurChoice)]
    [InlineData(BethesdaGame.FalloutNewVegas, DetailPreset.Performance,
        30.517578125f, DetailRowWord.NotDrawn, 16f, DetailRowWord.OurChoice)]
    [InlineData(BethesdaGame.FalloutNewVegas, DetailPreset.Quality,
        30.517578125f, DetailRowWord.GameValue, null, DetailRowWord.None)]
    [InlineData(BethesdaGame.Skyrim, DetailPreset.Faithful,
        61.03515625f, DetailRowWord.NotDrawn, 16f, DetailRowWord.OurChoice)]
    [InlineData(BethesdaGame.Skyrim, DetailPreset.Performance,
        18.310546875f, DetailRowWord.NotDrawn, 16f, DetailRowWord.OurChoice)]
    [InlineData(BethesdaGame.Skyrim, DetailPreset.Quality,
        61.03515625f, DetailRowWord.GameValue, null, DetailRowWord.None)]
    [InlineData(BethesdaGame.Fallout4, DetailPreset.Faithful,
        61.03515625f, DetailRowWord.NotDrawn, 16f, DetailRowWord.OurChoice)]
    [InlineData(BethesdaGame.Fallout4, DetailPreset.Performance,
        24.4140625f, DetailRowWord.NotDrawn, 16f, DetailRowWord.OurChoice)]
    [InlineData(BethesdaGame.Fallout4, DetailPreset.Quality,
        61.03515625f, DetailRowWord.FullModels, null, DetailRowWord.None)]
    [InlineData(BethesdaGame.Fallout76, DetailPreset.Faithful,
        61.03515625f, DetailRowWord.NotDrawn, 16f, DetailRowWord.OurChoice)]
    [InlineData(BethesdaGame.Fallout76, DetailPreset.Performance,
        24.4140625f, DetailRowWord.NotDrawn, 16f, DetailRowWord.OurChoice)]
    [InlineData(BethesdaGame.Fallout76, DetailPreset.Quality,
        61.03515625f, DetailRowWord.GameValue, null, DetailRowWord.None)]
    [InlineData(BethesdaGame.Starfield, DetailPreset.Faithful,
        16f, DetailRowWord.OurChoice, 16f, DetailRowWord.OurChoice)]
    [InlineData(BethesdaGame.Starfield, DetailPreset.Performance,
        16f, DetailRowWord.OurChoice, 16f, DetailRowWord.OurChoice)]
    [InlineData(BethesdaGame.Starfield, DetailPreset.Quality,
        16f, DetailRowWord.OurChoice, null, DetailRowWord.None)]
    internal void Rows_ShowTheOwnersTable(
        BethesdaGame game, DetailPreset preset, float drawCells, DetailRowWord drawWord, float? lodCells,
        DetailRowWord lodWord)
    {
        var cellSize = game switch
        {
            BethesdaGame.Morrowind => 8192f,
            BethesdaGame.Starfield => 100f,
            _ => 4096f
        };
        var world = new DetailWorld(game, cellSize, ViewLimit);
        var settings = ViewerDetailPresets.Settings(preset);
        var drawChoice = preset == DetailPreset.Performance ? DetailChoice.GameLow : DetailChoice.GameBest;
        var lodChoice = preset == DetailPreset.Quality ? DetailChoice.Never : DetailChoice.Game;

        var drawDistance = DetailCard.DrawDistance(settings, world);
        var lodDistance = DetailCard.LodDistance(settings, world);

        Assert.Equal(Row("DrawDistance", drawChoice, drawCells, drawWord), drawDistance);
        Assert.Equal(Row("LodDistance", lodChoice, lodCells, lodWord), lodDistance);
        Assert.Null(DetailCard.ViewLimitKey(drawDistance, lodDistance));
    }

    /// <summary>
    ///     Each row's list, in the order the card's items stand. Near misses: Never offered for Draw distance, Game
    ///     best for LOD distance, a list in another order (the card maps the selected index through it), and a list for
    ///     Cell LODs, which has no row.
    /// </summary>
    [Fact]
    public void Choices_ListEachRowsChoicesInOrder()
    {
        Assert.Equal(_drawDistanceChoices, DetailCard.Choices("DrawDistance"));
        Assert.Equal(_lodDistanceChoices, DetailCard.Choices("LodDistance"));
        Assert.Throws<ArgumentOutOfRangeException>(() => DetailCard.Choices("CellLods"));
        Assert.Throws<ArgumentOutOfRangeException>(() => DetailCard.Choices("MergedModels"));
    }

    /// <summary>
    ///     ChoiceOf and ValueOf both ways for every choice; Custom rounds to whole cells, half away from zero, and
    ///     clamps to 1 to 200 cells (owner, review page, December 8: 250 is 200, 0.4 and 0.5 are 1, 3 is 3, 24.567 is
    ///     25, 24.5 is 25, and New Vegas's 30.517578125, where Custom starts from Game best, is 31); Unset and a Custom
    ///     without a finite number throw. Near misses: a Custom number saved unclamped (the store refuses 250 cells),
    ///     two decimals kept (24.57, the card's old Custom), rounding half to even (24.5 to 24), Best and Low swapped,
    ///     and a number kept as GameBest.
    /// </summary>
    [Fact]
    public void ChoiceOfAndValueOf_MapEachChoiceBothWays()
    {
        foreach (var (value, choice) in _valuesAndChoices)
        {
            Assert.Equal(choice, DetailCard.ChoiceOf(value));
            Assert.Equal(value, DetailCard.ValueOf(choice, 24d));
        }

        Assert.Equal(DetailValue.Of(200f), DetailCard.ValueOf(DetailChoice.Custom, 250d));
        Assert.Equal(DetailValue.Of(1f), DetailCard.ValueOf(DetailChoice.Custom, 0.5d));
        Assert.Equal(DetailValue.Of(1f), DetailCard.ValueOf(DetailChoice.Custom, 0.4d));
        Assert.Equal(DetailValue.Of(3f), DetailCard.ValueOf(DetailChoice.Custom, 3d));
        Assert.Equal(DetailValue.Of(25f), DetailCard.ValueOf(DetailChoice.Custom, 24.567d));
        Assert.Equal(DetailValue.Of(25f), DetailCard.ValueOf(DetailChoice.Custom, 24.5d));
        Assert.Equal(DetailValue.Of(31f), DetailCard.ValueOf(DetailChoice.Custom, 30.517578125d));
        Assert.Equal(DetailValue.Of(200f), DetailCard.ValueOf(DetailChoice.Custom, 199.6d));
        Assert.Throws<ArgumentOutOfRangeException>(() => DetailCard.ValueOf(DetailChoice.Custom, double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DetailCard.ValueOf(DetailChoice.Custom, double.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => DetailCard.ValueOf(DetailChoice.Unset, 16d));
        Assert.Throws<ArgumentOutOfRangeException>(() => DetailCard.ChoiceOf(default));
    }

    /// <summary>
    ///     The numbers line (addendum of November 15, S4-1): none open, a world the View rows do not apply to (Arena,
    ///     Unknown), and a world they apply to. Near miss: Unknown given "Numbers for the open world.".
    /// </summary>
    [Fact]
    public void NumbersKey_SaysWhetherTheOpenWorldHasNumbers()
    {
        Assert.Equal("Performance_NumbersNone", DetailCard.NumbersKey(null));
        Assert.Equal("Performance_NumbersNoRows",
            DetailCard.NumbersKey(new DetailWorld(BethesdaGame.Arena, 4096f, ViewLimit)));
        Assert.Equal("Performance_NumbersNoRows",
            DetailCard.NumbersKey(new DetailWorld(BethesdaGame.Unknown, 4096f, ViewLimit)));
        Assert.Equal("Performance_NumbersFor", DetailCard.NumbersKey(Fallout4World));
    }

    /// <summary>
    ///     No world open: no number unless Custom (its own number), the word Changed only for a changed row, never
    ///     past a limit. Quality's Never is its preset's value, so it shows no word. Near misses: a game's number with
    ///     no world, Changed for a row that follows its preset, and Custom's number dropped.
    /// </summary>
    [Fact]
    public void Rows_WithNoWorld_ShowOnlyCustomNumbersAndChangedWords()
    {
        var faithful = new ViewerDetailSettings();
        Assert.Equal(Row("DrawDistance", DetailChoice.GameBest, null, DetailRowWord.None),
            DetailCard.DrawDistance(faithful, null));
        Assert.Equal(Row("LodDistance", DetailChoice.Game, null, DetailRowWord.None),
            DetailCard.LodDistance(faithful, null));

        var custom = faithful with
        {
            DrawDistance = DetailValue.Of(40f),
            LodDistance = DetailValue.Never
        };
        Assert.Equal(Row("DrawDistance", DetailChoice.Custom, 40f, DetailRowWord.Changed),
            DetailCard.DrawDistance(custom, null));
        Assert.Equal(Row("LodDistance", DetailChoice.Never, null, DetailRowWord.Changed),
            DetailCard.LodDistance(custom, null));

        var quality = ViewerDetailPresets.Settings(DetailPreset.Quality);
        Assert.Equal(Row("LodDistance", DetailChoice.Never, null, DetailRowWord.None),
            DetailCard.LodDistance(quality, null));
    }

    /// <summary>
    ///     A world the View rows do not apply to (Arena): the saved choices and no word; no number but a Custom row's
    ///     own, as with no world open, so its enabled number box keeps the saved value (fix pass of November 15, B3);
    ///     the Custom row still has no help text (word None). Near misses: a classic world given our 16 cells or the
    ///     game's cells for a game word, and Custom's number dropped (an empty box that saves what is typed and then
    ///     loses it).
    /// </summary>
    [Fact]
    public void Rows_InAWorldTheRowsDoNotApplyTo_KeepOnlyTheCustomNumber()
    {
        var arena = new DetailWorld(BethesdaGame.Arena, 4096f, ViewLimit);
        var custom = new ViewerDetailSettings
        {
            DrawDistance = DetailValue.Of(40f),
            LodDistance = DetailValue.Of(24f)
        };
        var customDraw = DetailCard.DrawDistance(custom, arena);
        Assert.Equal(Row("DrawDistance", DetailChoice.Custom, 40f, DetailRowWord.None), customDraw);
        Assert.Equal(Row("LodDistance", DetailChoice.Custom, 24f, DetailRowWord.None),
            DetailCard.LodDistance(custom, arena));
        Assert.Null(DetailCard.HelpKey(customDraw.Row, customDraw.Choice, customDraw.Word, customDraw.Cells));

        var faithful = new ViewerDetailSettings();
        Assert.Equal(Row("DrawDistance", DetailChoice.GameBest, null, DetailRowWord.None),
            DetailCard.DrawDistance(faithful, arena));
        Assert.Equal(Row("LodDistance", DetailChoice.Game, null, DetailRowWord.None),
            DetailCard.LodDistance(faithful, arena));
        Assert.Equal(Row("LodDistance", DetailChoice.Never, null, DetailRowWord.None),
            DetailCard.LodDistance(faithful with { LodDistance = DetailValue.Never }, arena));
    }

    /// <summary>
    ///     Changed rows with Fallout 4 open. LOD distance 24 cells: Changed, 24 cells, and the Draw distance still
    ///     Not drawn (R 98,304 below D 250,000). Draw distance 40 cells under Faithful: Not drawn wins over Changed
    ///     (rule 1 first; R 65,536 below D 163,840). Draw distance 40 cells under Quality: R reaches D, so Changed,
    ///     not Full models (the number is not the game's). Near misses: Changed before Not drawn, and Full models for a
    ///     saved number.
    /// </summary>
    [Fact]
    public void Rows_InAnOpenWorld_SayChangedByTheRules()
    {
        var lod24 = new ViewerDetailSettings { LodDistance = DetailValue.Of(24f) };
        Assert.Equal(Row("LodDistance", DetailChoice.Custom, 24f, DetailRowWord.Changed),
            DetailCard.LodDistance(lod24, Fallout4World));
        Assert.Equal(Row("DrawDistance", DetailChoice.GameBest, 61.03515625f, DetailRowWord.NotDrawn),
            DetailCard.DrawDistance(lod24, Fallout4World));

        var draw40 = new ViewerDetailSettings { DrawDistance = DetailValue.Of(40f) };
        Assert.Equal(Row("DrawDistance", DetailChoice.Custom, 40f, DetailRowWord.NotDrawn),
            DetailCard.DrawDistance(draw40, Fallout4World));

        var qualityDraw40 =
            ViewerDetailPresets.Settings(DetailPreset.Quality) with { DrawDistance = DetailValue.Of(40f) };
        Assert.Equal(Row("DrawDistance", DetailChoice.Custom, 40f, DetailRowWord.Changed),
            DetailCard.DrawDistance(qualityDraw40, Fallout4World));
    }

    /// <summary>
    ///     The words' catalog keys, and None has none. Near miss: "Performance_LabelOurChoice" (the catalog's key is
    ///     Performance_LabelOurs).
    /// </summary>
    [Fact]
    public void WordKey_NamesEachWord()
    {
        Assert.Null(DetailCard.WordKey(DetailRowWord.None));
        Assert.Equal("Performance_LabelNotDrawn", DetailCard.WordKey(DetailRowWord.NotDrawn));
        Assert.Equal("Performance_LabelChanged", DetailCard.WordKey(DetailRowWord.Changed));
        Assert.Equal("Performance_LabelFullModels", DetailCard.WordKey(DetailRowWord.FullModels));
        Assert.Equal("Performance_LabelOurs", DetailCard.WordKey(DetailRowWord.OurChoice));
        Assert.Equal("Performance_LabelGameValue", DetailCard.WordKey(DetailRowWord.GameValue));
        Assert.Throws<ArgumentOutOfRangeException>(() => DetailCard.WordKey((DetailRowWord)99));
    }

    /// <summary>
    ///     The help text: Never whatever the word; no number (no world, not Custom) gives none; else by the word; None
    ///     with a number gives none (no "as the game" text); a choice the row does not offer, or a row the card does not
    ///     show, throws. Near misses: the Never text read from the word, a text with an empty {0}, and Game value's
    ///     text for Fallout 4's Full models.
    /// </summary>
    [Fact]
    public void HelpKey_FollowsTheChoiceTheNumberAndTheWord()
    {
        Assert.Equal("Performance_HelpNever",
            DetailCard.HelpKey("LodDistance", DetailChoice.Never, DetailRowWord.Changed, null));
        Assert.Equal("Performance_HelpNever",
            DetailCard.HelpKey("LodDistance", DetailChoice.Never, DetailRowWord.None, null));
        Assert.Null(DetailCard.HelpKey("DrawDistance", DetailChoice.GameBest, DetailRowWord.Changed, null));
        Assert.Equal("Performance_HelpFullModels",
            DetailCard.HelpKey("DrawDistance", DetailChoice.GameBest, DetailRowWord.FullModels, 61.04f));
        Assert.Equal("Performance_HelpGameValue",
            DetailCard.HelpKey("DrawDistance", DetailChoice.GameBest, DetailRowWord.GameValue, 61.04f));
        Assert.Equal("Performance_HelpNotDrawn",
            DetailCard.HelpKey("DrawDistance", DetailChoice.GameLow, DetailRowWord.NotDrawn, 24.41f));
        Assert.Equal("Performance_HelpChanged",
            DetailCard.HelpKey("DrawDistance", DetailChoice.Custom, DetailRowWord.Changed, 40f));
        Assert.Equal("Performance_HelpOurs",
            DetailCard.HelpKey("LodDistance", DetailChoice.Game, DetailRowWord.OurChoice, 16f));
        Assert.Null(DetailCard.HelpKey("DrawDistance", DetailChoice.GameBest, DetailRowWord.None, 16f));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DetailCard.HelpKey("DrawDistance", DetailChoice.Never, DetailRowWord.None, null));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DetailCard.HelpKey("CellLods", DetailChoice.Custom, DetailRowWord.Changed, 4f));
    }

    /// <summary>
    ///     The view's limit (its 800,000-unit clamp, never a memory limit). Morrowind (8,192-unit cells) with LOD
    ///     distance Never: Draw distance 200 cells (1,638,400) and 98 cells (802,816) pass it, 97 cells (794,624) does
    ///     not; Never itself never does. Fallout 4 (4,096-unit cells): LOD distance 196 cells (802,816) passes it while
    ///     Draw distance Best (250,000) does not; 195 cells (798,720) does not. Near misses: 97 cells past (a limit
    ///     in 4,096-unit cells), Never past (D used as its L), and the LOD distance row ignored.
    /// </summary>
    [Fact]
    public void PastViewLimit_IsTheViewsClampOnly()
    {
        var never = new ViewerDetailSettings { LodDistance = DetailValue.Never };
        var draw200 = never with { DrawDistance = DetailValue.Of(200f) };
        var draw200Row = DetailCard.DrawDistance(draw200, MorrowindWorld);
        var neverRow = DetailCard.LodDistance(draw200, MorrowindWorld);
        Assert.Equal(Row("DrawDistance", DetailChoice.Custom, 200f, DetailRowWord.Changed, true), draw200Row);
        Assert.Equal(Row("LodDistance", DetailChoice.Never, null, DetailRowWord.Changed), neverRow);
        Assert.Equal("Performance_ViewStops", DetailCard.ViewLimitKey(draw200Row, neverRow));

        var draw98 = never with { DrawDistance = DetailValue.Of(98f) };
        Assert.True(DetailCard.DrawDistance(draw98, MorrowindWorld).PastViewLimit);
        var draw97 = never with { DrawDistance = DetailValue.Of(97f) };
        var draw97Row = DetailCard.DrawDistance(draw97, MorrowindWorld);
        Assert.False(draw97Row.PastViewLimit);
        Assert.Null(DetailCard.ViewLimitKey(draw97Row, DetailCard.LodDistance(draw97, MorrowindWorld)));

        var lod196 = new ViewerDetailSettings { LodDistance = DetailValue.Of(196f) };
        var lod196Row = DetailCard.LodDistance(lod196, Fallout4World);
        var bestRow = DetailCard.DrawDistance(lod196, Fallout4World);
        Assert.True(lod196Row.PastViewLimit);
        Assert.False(bestRow.PastViewLimit);
        Assert.Equal("Performance_ViewStops", DetailCard.ViewLimitKey(bestRow, lod196Row));
        var lod195 = new ViewerDetailSettings { LodDistance = DetailValue.Of(195f) };
        Assert.False(DetailCard.LodDistance(lod195, Fallout4World).PastViewLimit);
    }

    /// <summary>The rows check the world as StatusKey does: a world the view could not have reported throws.</summary>
    [Fact]
    public void Rows_ThrowForAWorldWithoutAUsableCellSizeOrLimit()
    {
        var faithful = new ViewerDetailSettings();
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DetailCard.DrawDistance(faithful, new DetailWorld(BethesdaGame.Fallout4, 0f, ViewLimit)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DetailCard.LodDistance(faithful, new DetailWorld(BethesdaGame.Fallout4, 4096f, float.NaN)));
    }

    /// <summary>
    ///     The line under the Draw distance slider for each game's own value, with the preset's rows (owner, review
    ///     page, December 8: whole cells). A game's file value written in game units that is not a whole number of
    ///     cells shows the nearest whole cell and the game's units: Fallout 3 and New Vegas fBlockLoadDistance 125,000
    ///     (30.52 cells, about 31), Skyrim fBlockMaximumDistance 250,000 and 75,000 (61.04 and 18.31), Fallout 4 and
    ///     Fallout 76 250,000 and 100,000 (61.04 and 24.41). A value that is whole cells shows no units: Oblivion's 25
    ///     cells (uGridDistantCount), and our 16 cells where the game has no value (Morrowind, Starfield). The LOD
    ///     distance row's Game is our 16 cells in every game, and Quality's Never has no number. Near misses: 30.52
    ///     shown (the owner's question), 30 (rounded down), the units of the Low file under Best (Skyrim 75,000 under
    ///     Faithful), units for Oblivion's whole 25 cells, and a number for Never.
    /// </summary>
    [Fact]
    public void Amount_ShowsAGamesUnitsBesideTheNearestWholeCell()
    {
        (BethesdaGame Game, DetailPreset Preset, float DrawCells, float? DrawUnits)[] cases =
        [
            (BethesdaGame.Morrowind, DetailPreset.Faithful, 16f, null),
            (BethesdaGame.Oblivion, DetailPreset.Faithful, 25f, null),
            (BethesdaGame.Oblivion, DetailPreset.Performance, 25f, null),
            (BethesdaGame.Fallout3, DetailPreset.Faithful, 31f, 125_000f),
            (BethesdaGame.FalloutNewVegas, DetailPreset.Faithful, 31f, 125_000f),
            (BethesdaGame.FalloutNewVegas, DetailPreset.Performance, 31f, 125_000f),
            (BethesdaGame.FalloutNewVegas, DetailPreset.Quality, 31f, 125_000f),
            (BethesdaGame.Skyrim, DetailPreset.Faithful, 61f, 250_000f),
            (BethesdaGame.Skyrim, DetailPreset.Performance, 18f, 75_000f),
            (BethesdaGame.Fallout4, DetailPreset.Faithful, 61f, 250_000f),
            (BethesdaGame.Fallout4, DetailPreset.Performance, 24f, 100_000f),
            (BethesdaGame.Fallout76, DetailPreset.Faithful, 61f, 250_000f),
            (BethesdaGame.Fallout76, DetailPreset.Performance, 24f, 100_000f),
            (BethesdaGame.Starfield, DetailPreset.Faithful, 16f, null)
        ];
        foreach (var (game, preset, drawCells, drawUnits) in cases)
        {
            var world = WorldOf(game);
            var settings = ViewerDetailPresets.Settings(preset);

            Assert.Equal(new DetailRowAmount(drawCells, drawUnits, ApproximateCells: drawUnits.HasValue),
                DetailCard.Amount(DetailCard.DrawDistance(settings, world), world));
            var lodAmount = DetailCard.Amount(DetailCard.LodDistance(settings, world), world);
            if (preset == DetailPreset.Quality)
            {
                Assert.Null(lodAmount);
            }
            else
            {
                Assert.Equal(new DetailRowAmount(16f, null), lodAmount);
            }
        }

        var exactWorld = new DetailWorld(BethesdaGame.FalloutNewVegas, 62_500f, 800_000f);
        var faithful = ViewerDetailPresets.Settings(DetailPreset.Faithful);
        Assert.Equal(new DetailRowAmount(2f, 125_000f),
            DetailCard.Amount(DetailCard.DrawDistance(faithful, exactWorld), exactWorld));
    }

    /// <summary>
    ///     A Custom number is the user's, never the game's: whole cells show whole, and a number with decimals shows as
    ///     it is, in a world or with none. The card and Page Up and Page Down now save whole cells, so decimals come
    ///     only from a settings file saved before (the old Page Up's 31.25 and 39.06, the old card's Custom 30.52), and
    ///     the view draws them as saved. A row with no number (a game word with no world open, Never) shows none. Near
    ///     misses: a Custom 30.52 in New Vegas given the game's 125,000 units, an older number rounded on the line (the
    ///     view draws 31.25 cells, not 31), and a number for Never.
    /// </summary>
    [Fact]
    public void Amount_ShowsACustomNumberAsItIs()
    {
        var newVegas = WorldOf(BethesdaGame.FalloutNewVegas);
        var custom = new ViewerDetailSettings
        {
            DrawDistance = DetailValue.Of(40f),
            LodDistance = DetailValue.Of(31.25f)
        };
        Assert.Equal(new DetailRowAmount(40f, null),
            DetailCard.Amount(DetailCard.DrawDistance(custom, Fallout4World), Fallout4World));
        Assert.Equal(new DetailRowAmount(31.25f, null),
            DetailCard.Amount(DetailCard.LodDistance(custom, Fallout4World), Fallout4World));
        Assert.Equal(new DetailRowAmount(31.25f, null), DetailCard.Amount(DetailCard.LodDistance(custom, null), null));

        var lod3906 = new ViewerDetailSettings { LodDistance = DetailValue.Of(39.06f) };
        Assert.Equal(new DetailRowAmount(39.06f, null),
            DetailCard.Amount(DetailCard.LodDistance(lod3906, Fallout4World), Fallout4World));

        var draw3052 = new ViewerDetailSettings { DrawDistance = DetailValue.Of(30.52f) };
        Assert.Equal(new DetailRowAmount(30.52f, null),
            DetailCard.Amount(DetailCard.DrawDistance(draw3052, newVegas), newVegas));

        var faithful = new ViewerDetailSettings();
        Assert.Null(DetailCard.Amount(DetailCard.DrawDistance(faithful, null), null));
        var never = faithful with { LodDistance = DetailValue.Never };
        Assert.Null(DetailCard.Amount(DetailCard.LodDistance(never, newVegas), newVegas));
    }

    /// <summary>
    ///     The sliders' right end in whole cells (owner, review page, December 8): the view's 800,000-unit limit
    ///     rounded down, 195 cells of 4,096 units (195.31), 97 of Morrowind's 8,192 (97.66), 200 for Starfield's
    ///     100-unit cells (8,000, past the rows' 200); 3 for a limit of 3.5 cells and 1 for a limit of one cell; 200
    ///     with no world. A world the view could not have reported throws, as the rows do. Near misses: 195.31 (the
    ///     right end the owner saw), 196 (rounded up past the view's limit), and Morrowind given 4,096-unit cells
    ///     (195).
    /// </summary>
    [Fact]
    public void SliderMaximum_IsTheViewsLimitInWholeCells()
    {
        Assert.Equal(200d, DetailCard.SliderMaximum(null));
        Assert.Equal(195d, DetailCard.SliderMaximum(Fallout4World));
        Assert.Equal(97d, DetailCard.SliderMaximum(MorrowindWorld));
        Assert.Equal(200d, DetailCard.SliderMaximum(WorldOf(BethesdaGame.Starfield)));
        Assert.Equal(3d, DetailCard.SliderMaximum(new DetailWorld(BethesdaGame.Fallout4, 4096f, 14_336f)));
        Assert.Equal(1d, DetailCard.SliderMaximum(new DetailWorld(BethesdaGame.Fallout4, 4096f, 4096f)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DetailCard.SliderMaximum(new DetailWorld(BethesdaGame.Fallout4, 0f, ViewLimit)));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DetailCard.SliderMaximum(new DetailWorld(BethesdaGame.Fallout4, 4096f, float.NaN)));
    }

    /// <summary>The 3D view's world of a game: cells of 4,096 units (Morrowind 8,192, Starfield 100).</summary>
    private static DetailWorld WorldOf(BethesdaGame game)
    {
        var cellSize = game switch
        {
            BethesdaGame.Morrowind => 8192f,
            BethesdaGame.Starfield => 100f,
            _ => 4096f
        };
        return new DetailWorld(game, cellSize, ViewLimit);
    }

    /// <summary>One expected row.</summary>
    private static DetailCardRow Row(
        string row, DetailChoice choice, float? cells, DetailRowWord word, bool pastViewLimit = false)
    {
        return new DetailCardRow
        {
            Row = row,
            Choice = choice,
            Cells = cells,
            Word = word,
            PastViewLimit = pastViewLimit
        };
    }
}
