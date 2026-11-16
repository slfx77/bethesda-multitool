using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData.Detail;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Detail;

/// <summary>
///     The Performance presets (design PERF-PRESETS 2, 3 and 7), step P2: the preset table with its one row, Merged
///     models, the changed rows measured against the active preset, and the two log lines P2 writes. Every expected value
///     is a literal written from the design, never read back from the code under test: a change of a preset's contents
///     must fail <see cref="Table_IsPinnedLiterally" /> until someone writes the new value in <see cref="OwnerTable" />
///     (design 2.4).
///     <para>
///         The owner's values are written as literals ONCE, in <see cref="OwnerTable" />. The tests of a mechanism (the
///         layers, the lists, the lines, the encoding) pass <see cref="TestTable" /> through the overloads that take a
///         table, so they do not move when the owner changes a value; the tests that can only go through the production
///         table (the command line, the store's preset pick, the file source) build their expectation from
///         <see cref="OwnerTable" />. A change of a Performance or a Quality value is then two edits: the production
///         table and <see cref="OwnerTable" />.
///     </para>
/// </summary>
public sealed class ViewerDetailPresetsTests
{
    /// <summary>
    ///     The owner's preset table as shown on the review page on November 12 (design PERF-PRESETS 3), written by hand:
    ///     Merged models On under Faithful and Performance, Off under Quality, its game value read. The View rows are
    ///     the owner's answer of November 13 (design PERF-P3A 5.1): Draw distance Best, Low, Best; LOD distance Game,
    ///     Game, Never; Cell LODs On, On, Off. Ground detail (FO76-CLIPMAP-DRAW r2 7.2, the owner's card answer of
    ///     November 13): As the game, As the game, 64 cells. Change it here and in <c>ViewerDetailPresetTable.Current</c>,
    ///     nowhere else.
    /// </summary>
    internal static readonly ViewerDetailPresetTable OwnerTable = new()
    {
        MergedModels = (Faithful: true, Performance: true, Quality: false),
        MergedModelsGameRead = true,
        DrawDistance = (Faithful: DetailValue.Best, Performance: DetailValue.Low, Quality: DetailValue.Best),
        LodDistance = (Faithful: DetailValue.Game, Performance: DetailValue.Game, Quality: DetailValue.Never),
        CellLods = (Faithful: true, Performance: true, Quality: false),
        GroundDetail = (Faithful: DetailValue.Game, Performance: DetailValue.Game, Quality: DetailValue.Of(64f))
    };

    /// <summary>
    ///     The mechanism tests' own table. Its values never follow the owner's: Faithful on (P1's value), Performance
    ///     on, Quality off, game value read, so Quality differs from Faithful and Performance does not. Its View
    ///     columns differ from the owner's; its Merged models column equals it (design PERF-P3A 7.2): Draw distance 30,
    ///     10 and 50 cells, LOD distance 8 cells, Never and 12 cells, Cell LODs off, on, off. Ground detail differs from
    ///     the owner's in every column: 8, 16 and 32 cells.
    /// </summary>
    internal static readonly ViewerDetailPresetTable TestTable = new()
    {
        MergedModels = (Faithful: true, Performance: true, Quality: false),
        MergedModelsGameRead = true,
        DrawDistance = (Faithful: DetailValue.Of(30f), Performance: DetailValue.Of(10f), Quality: DetailValue.Of(50f)),
        LodDistance = (Faithful: DetailValue.Of(8f), Performance: DetailValue.Never, Quality: DetailValue.Of(12f)),
        CellLods = (Faithful: false, Performance: true, Quality: false),
        GroundDetail = (Faithful: DetailValue.Of(8f), Performance: DetailValue.Of(16f), Quality: DetailValue.Of(32f))
    };

    private static readonly string[] _allChangedRows =
        ["MergedModels", "DrawDistance", "LodDistance", "CellLods", "GroundDetail"];
    private static readonly string[] _lodDistanceChangedRows = ["LodDistance"];
    private static readonly string[] _groundDetailChangedRows = ["GroundDetail"];

    private static readonly Func<string, string?> NoEnvironment = static _ => null;

    /// <summary>
    ///     T1: the production table equals <see cref="OwnerTable" />, field by field, and each preset's settings carry
    ///     their own column of it. A Pick that swaps two columns is caught with a table whose Performance and Quality
    ///     differ (<see cref="TestTable" />), whatever the owner's values. Catches any silent change of a preset's
    ///     contents and a GameRead turned false.
    ///     T20 (design PERF-P3A 7.1): the three View rows too. Each preset's settings carry their own column of Draw
    ///     distance, LOD distance and Cell LODs, every distance value of the production table is one its row takes,
    ///     and the Draw distance column of <see cref="TestTable" /> (30, 10 and 50 cells) is picked per preset.
    ///     Catches Quality's LOD distance written Game, Quality's Cell LODs on, a Pick that swaps two View columns, and
    ///     a table value the store or the resolver would refuse.
    /// </summary>
    [Fact]
    public void Table_IsPinnedLiterally()
    {
        var table = ViewerDetailPresetTable.Current;
        Assert.Equal(OwnerTable.MergedModels, table.MergedModels);
        Assert.Equal(OwnerTable.MergedModelsGameRead, table.MergedModelsGameRead);
        Assert.Equal(OwnerTable, table);

        Assert.Equal(OwnerTable.MergedModels.Faithful, ViewerDetailPresets.Settings(DetailPreset.Faithful).MergedModels);
        Assert.Equal(OwnerTable.MergedModels.Performance,
            ViewerDetailPresets.Settings(DetailPreset.Performance).MergedModels);
        Assert.Equal(OwnerTable.MergedModels.Quality, ViewerDetailPresets.Settings(DetailPreset.Quality).MergedModels);

        Assert.True(ViewerDetailPresets.Settings(DetailPreset.Performance, TestTable).MergedModels);
        Assert.False(ViewerDetailPresets.Settings(DetailPreset.Quality, TestTable).MergedModels);

        // T20: the View rows of the production table, one column per preset.
        Assert.Equal(OwnerTable.DrawDistance, table.DrawDistance);
        Assert.Equal(OwnerTable.LodDistance, table.LodDistance);
        Assert.Equal(OwnerTable.CellLods, table.CellLods);
        var faithful = ViewerDetailPresets.Settings(DetailPreset.Faithful);
        var performance = ViewerDetailPresets.Settings(DetailPreset.Performance);
        var quality = ViewerDetailPresets.Settings(DetailPreset.Quality);
        Assert.Equal(OwnerTable.DrawDistance.Faithful, faithful.DrawDistance);
        Assert.Equal(OwnerTable.DrawDistance.Performance, performance.DrawDistance);
        Assert.Equal(OwnerTable.DrawDistance.Quality, quality.DrawDistance);
        Assert.Equal(OwnerTable.LodDistance.Faithful, faithful.LodDistance);
        Assert.Equal(OwnerTable.LodDistance.Performance, performance.LodDistance);
        Assert.Equal(OwnerTable.LodDistance.Quality, quality.LodDistance);
        Assert.Equal(OwnerTable.CellLods.Faithful, faithful.CellLods);
        Assert.Equal(OwnerTable.CellLods.Performance, performance.CellLods);
        Assert.Equal(OwnerTable.CellLods.Quality, quality.CellLods);

        // Ground detail (FO76-CLIPMAP-DRAW r2 7.2): the owner's As the game, As the game, 64 cells, written here as
        // literals once more so a swap of the two tables' columns cannot pass.
        Assert.Equal(OwnerTable.GroundDetail, table.GroundDetail);
        Assert.Equal(DetailValue.Game, faithful.GroundDetail);
        Assert.Equal(DetailValue.Game, performance.GroundDetail);
        Assert.Equal(DetailValue.Of(64f), quality.GroundDetail);
        var (groundFaithful, groundPerformance, groundQuality) = table.GroundDetail;
        foreach (var value in new[] { groundFaithful, groundPerformance, groundQuality })
        {
            Assert.True(DetailRowSpec.GroundDetail.Accepts(value), value.ToString());
        }

        var (drawFaithful, drawPerformance, drawQuality) = table.DrawDistance;
        foreach (var value in new[] { drawFaithful, drawPerformance, drawQuality })
        {
            Assert.True(DetailRowSpec.DrawDistance.Accepts(value), value.ToString());
        }

        var (lodFaithful, lodPerformance, lodQuality) = table.LodDistance;
        foreach (var value in new[] { lodFaithful, lodPerformance, lodQuality })
        {
            Assert.True(DetailRowSpec.LodDistance.Accepts(value), value.ToString());
        }

        var testPerformance = ViewerDetailPresets.Settings(DetailPreset.Performance, TestTable);
        Assert.Equal(DetailValue.Of(30f), ViewerDetailPresets.Settings(DetailPreset.Faithful, TestTable).DrawDistance);
        Assert.Equal(DetailValue.Of(10f), testPerformance.DrawDistance);
        Assert.Equal(DetailValue.Of(50f), ViewerDetailPresets.Settings(DetailPreset.Quality, TestTable).DrawDistance);
        Assert.Equal(DetailValue.Never, testPerformance.LodDistance);
        Assert.True(testPerformance.CellLods);
        Assert.Equal(DetailValue.Of(8f), ViewerDetailPresets.Settings(DetailPreset.Faithful, TestTable).GroundDetail);
        Assert.Equal(DetailValue.Of(16f), testPerformance.GroundDetail);
        Assert.Equal(DetailValue.Of(32f), ViewerDetailPresets.Settings(DetailPreset.Quality, TestTable).GroundDetail);
    }

    /// <summary>
    ///     T20 (design PERF-P3A 4.5): the changed rows of a settings record are listed in row order, MergedModels,
    ///     DrawDistance, LodDistance, CellLods, each compared with the active preset's value (kind and number), and a
    ///     View row equal to its preset's value is not listed. Catches a View row appended before MergedModels (P2's
    ///     lists would move), a View row compared with Faithful's value under another preset, and a comparison of the
    ///     number alone (Never and a word both hold 0). Ground detail (FO76-CLIPMAP-DRAW r2 7.2) is listed last; near
    ///     misses: the row never listed (ChangedRows not extended), listed before CellLods, and compared with
    ///     Faithful's value whatever the preset (Quality's own 32 cells would then be a change against Faithful's 8).
    /// </summary>
    [Fact]
    public void ChangedRows_ListTheViewRowsInRowOrder()
    {
        Assert.Equal(
            _allChangedRows,
            ViewerDetailPresets.ChangedRows(
                Preset(DetailPreset.Faithful) with
                {
                    MergedModels = false,
                    DrawDistance = DetailValue.Of(40f),
                    LodDistance = DetailValue.Never,
                    CellLods = true,
                    GroundDetail = DetailValue.Of(64f)
                },
                TestTable));
        Assert.Empty(ViewerDetailPresets.ChangedRows(
            Preset(DetailPreset.Quality) with { DrawDistance = DetailValue.Of(50f) }, TestTable));
        Assert.Equal(
            _lodDistanceChangedRows,
            ViewerDetailPresets.ChangedRows(
                Preset(DetailPreset.Performance) with { LodDistance = DetailValue.Game }, TestTable));
        // Ground detail (FO76-CLIPMAP-DRAW r2 7.2) comes last; the game's width against Performance's 16 cells is a
        // change, and Quality's own 32 cells is none.
        Assert.Equal(
            _groundDetailChangedRows,
            ViewerDetailPresets.ChangedRows(
                Preset(DetailPreset.Performance) with { GroundDetail = DetailValue.Game }, TestTable));
        Assert.Empty(ViewerDetailPresets.ChangedRows(
            Preset(DetailPreset.Quality) with { GroundDetail = DetailValue.Of(32f) }, TestTable));
    }

    /// <summary>
    ///     Each preset's settings carry that preset. Catches a Settings that returns the right rows under Faithful's
    ///     preset (the store would then write no preset key and every load would fall back to Faithful).
    /// </summary>
    [Fact]
    public void Settings_CarryTheirPreset()
    {
        Assert.Equal(DetailPreset.Faithful, ViewerDetailPresets.Settings(DetailPreset.Faithful).Preset);
        Assert.Equal(DetailPreset.Performance, ViewerDetailPresets.Settings(DetailPreset.Performance).Preset);
        Assert.Equal(DetailPreset.Quality, ViewerDetailPresets.Settings(DetailPreset.Quality).Preset);
    }

    /// <summary>
    ///     T2: <c>new ViewerDetailSettings()</c> is Faithful with no row changed: preset Faithful, Merged models on, and
    ///     equal to Faithful's settings. Catches defaults that are Faithful with Merged models off, or a default preset
    ///     other than Faithful (the command line's DetailMode.Defaults would then draw another preset).
    /// </summary>
    [Fact]
    public void Defaults_AreFaithful()
    {
        var defaults = new ViewerDetailSettings();

        Assert.Equal(DetailPreset.Faithful, defaults.Preset);
        Assert.True(defaults.MergedModels);
        Assert.Equal(defaults, ViewerDetailPresets.Settings(DetailPreset.Faithful));
        Assert.Empty(ViewerDetailPresets.ChangedRows(defaults));
    }

    /// <summary>
    ///     T3: a row is changed when it differs from the ACTIVE preset's value. Merged models off is a change under
    ///     Faithful and none under Quality; on is a change under Quality. Catches P1's global default as the baseline,
    ///     which lists MergedModels for Quality with off and nothing for Quality with on.
    /// </summary>
    [Fact]
    public void ChangedRows_AreMeasuredAgainstThePreset()
    {
        Assert.Equal(
            new[] { "MergedModels" },
            ViewerDetailPresets.ChangedRows(
                Preset(DetailPreset.Faithful) with { MergedModels = false }, TestTable));
        Assert.Empty(ViewerDetailPresets.ChangedRows(
            Preset(DetailPreset.Quality) with { MergedModels = false }, TestTable));
        Assert.Equal(
            new[] { "MergedModels" },
            ViewerDetailPresets.ChangedRows(
                Preset(DetailPreset.Quality) with { MergedModels = true }, TestTable));
        Assert.Empty(ViewerDetailPresets.ChangedRows(Preset(DetailPreset.Performance), TestTable));
    }

    /// <summary>
    ///     A preset outside the enum is refused rather than read as Faithful. Catches a Pick whose fallback silently
    ///     returns one of the three.
    /// </summary>
    [Fact]
    public void UnknownPreset_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ViewerDetailPresets.Settings((DetailPreset)99));
    }

    /// <summary>
    ///     The first-resolve log line (design 7) for Fallout 4 under Quality, nothing changed: Merged models off is
    ///     unlike the game, nothing is unread, and Quality adds the not-traced list. Catches a "not read" list built from
    ///     a preset-dependent GameRead (it would name MergedModels, review M2), an "unlike the game" list built from the
    ///     changed rows (none), and a missing Quality suffix.
    /// </summary>
    [Fact]
    public void FirstResolveLine_Fallout4UnderQuality()
    {
        var resolved = Resolve(Preset(DetailPreset.Quality), BethesdaGame.Fallout4);

        Assert.Equal(
            "[Performance] Fallout4: preset Quality; rows changed: none; unlike the game: MergedModels; " +
            "not read from the game yet: none; not traced: NiLODNode children, Oblivion's grass fade",
            ViewerDetailPresets.FirstResolveLine(resolved, TestTable));
    }

    /// <summary>
    ///     The first-resolve line for Fallout 4 under Faithful with Merged models turned off: one changed row, unlike
    ///     the game, and no Quality suffix. Catches a suffix written for every preset and a changed list that stays empty.
    /// </summary>
    [Fact]
    public void FirstResolveLine_Fallout4FaithfulWithOneRowChanged()
    {
        var resolved = Resolve(Preset(DetailPreset.Faithful) with { MergedModels = false }, BethesdaGame.Fallout4);

        Assert.Equal(
            "[Performance] Fallout4: preset Faithful; rows changed: MergedModels; unlike the game: MergedModels; " +
            "not read from the game yet: none",
            ViewerDetailPresets.FirstResolveLine(resolved, TestTable));
    }

    /// <summary>
    ///     The first-resolve line for Skyrim under Quality with Merged models changed to on: the row does not apply, so
    ///     no list names it. Catches lists that ignore Applies (a Skyrim log would name a Fallout 4 row).
    /// </summary>
    [Fact]
    public void FirstResolveLine_SkyrimListsNoFallout4Row()
    {
        var resolved = Resolve(Preset(DetailPreset.Quality) with { MergedModels = true }, BethesdaGame.Skyrim);

        Assert.Equal(
            "[Performance] Skyrim: preset Quality; rows changed: none; unlike the game: none; " +
            "not read from the game yet: none; not traced: NiLODNode children, Oblivion's grass fade",
            ViewerDetailPresets.FirstResolveLine(resolved, TestTable));
    }

    /// <summary>
    ///     The window's "unlike render world" line (design 4) fires for Fallout 4 under Quality, where Merged models is
    ///     off from the preset (Source Default), and names the preset. Catches P1's condition (fires only on a Saved
    ///     source), which stays silent here (review S4).
    /// </summary>
    [Fact]
    public void UnlikeRenderWorldLine_FiresUnderQuality()
    {
        var resolved = Resolve(Preset(DetailPreset.Quality), BethesdaGame.Fallout4);

        Assert.Equal(
            "WorldView3DControl: Merged models off (Quality); Fallout 4 references draw from their own models, " +
            "unlike render world.",
            ViewerDetailPresets.UnlikeRenderWorldLine(resolved, TestTable));
    }

    /// <summary>
    ///     The line fires for a changed row too (Faithful with Merged models off) and names Faithful. Catches a line
    ///     keyed to the preset alone.
    /// </summary>
    [Fact]
    public void UnlikeRenderWorldLine_FiresForAChangedRow()
    {
        var resolved = Resolve(Preset(DetailPreset.Faithful) with { MergedModels = false }, BethesdaGame.Fallout4);

        Assert.Equal(
            "WorldView3DControl: Merged models off (Faithful); Fallout 4 references draw from their own models, " +
            "unlike render world.",
            ViewerDetailPresets.UnlikeRenderWorldLine(resolved, TestTable));
    }

    /// <summary>
    ///     No line where the references draw as <c>render world</c> draws them: Fallout 4 under Faithful and Performance,
    ///     Fallout 4 under Quality with the row changed back on, and Skyrim under Quality (the row does not apply).
    ///     Catches a line written for every preset other than Faithful, and one that ignores Applies.
    /// </summary>
    [Fact]
    public void UnlikeRenderWorldLine_SilentWhereTheDrawMatches()
    {
        Assert.Null(ViewerDetailPresets.UnlikeRenderWorldLine(
            Resolve(Preset(DetailPreset.Faithful), BethesdaGame.Fallout4), TestTable));
        Assert.Null(ViewerDetailPresets.UnlikeRenderWorldLine(
            Resolve(Preset(DetailPreset.Performance), BethesdaGame.Fallout4), TestTable));
        Assert.Null(ViewerDetailPresets.UnlikeRenderWorldLine(
            Resolve(Preset(DetailPreset.Quality) with { MergedModels = true }, BethesdaGame.Fallout4), TestTable));
        Assert.Null(ViewerDetailPresets.UnlikeRenderWorldLine(
            Resolve(Preset(DetailPreset.Quality), BethesdaGame.Skyrim), TestTable));
    }

    /// <summary>A preset's settings with no row changed, from <see cref="TestTable" />.</summary>
    private static ViewerDetailSettings Preset(DetailPreset preset)
    {
        return ViewerDetailPresets.Settings(preset, TestTable);
    }

    /// <summary>The saved settings resolved for one game against <see cref="TestTable" />.</summary>
    private static ResolvedViewerDetail Resolve(ViewerDetailSettings settings, BethesdaGame game)
    {
        return ViewerDetailResolver.Resolve(settings, DetailMode.Saved, game, NoEnvironment, TestTable);
    }
}
