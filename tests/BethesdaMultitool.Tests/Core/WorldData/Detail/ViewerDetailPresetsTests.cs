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
    ///     Merged models On under Faithful and Performance, Off under Quality, its game value read. Change it here and in
    ///     <c>ViewerDetailPresetTable.Current</c>, nowhere else.
    /// </summary>
    internal static readonly ViewerDetailPresetTable OwnerTable = new()
    {
        MergedModels = (Faithful: true, Performance: true, Quality: false),
        MergedModelsGameRead = true
    };

    /// <summary>
    ///     The mechanism tests' own table. Its values never follow the owner's: Faithful on (P1's value), Performance
    ///     on, Quality off, game value read, so Quality differs from Faithful and Performance does not.
    /// </summary>
    internal static readonly ViewerDetailPresetTable TestTable = new()
    {
        MergedModels = (Faithful: true, Performance: true, Quality: false),
        MergedModelsGameRead = true
    };

    private static readonly Func<string, string?> NoEnvironment = static _ => null;

    /// <summary>
    ///     T1: the production table equals <see cref="OwnerTable" />, field by field, and each preset's settings carry
    ///     their own column of it. A Pick that swaps two columns is caught with a table whose Performance and Quality
    ///     differ (<see cref="TestTable" />), whatever the owner's values. Catches any silent change of a preset's
    ///     contents and a GameRead turned false.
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
