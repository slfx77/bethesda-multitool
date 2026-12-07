using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData.Detail;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Detail;

/// <summary>
///     The Performance resolver (design PERF-SECTION 3.3), step P1: Merged models. Every expected value is a literal
///     written from the design (Fallout 4 only; default on, the game's bUseCombinedObjects; saved off wins only in
///     <see cref="DetailMode.Saved" />), never read back from the code under test. Step P2 (design PERF-PRESETS 2 and
///     8): the preset as each applying row's baseline, Faithful's value where a row does not apply, and the preset modes.
///     Step P3a (design PERF-P3A 4.6 and 7.1): the View rows, which the two signatures without a view never apply
///     (T31), and the values the resolver refuses (T30b).
/// </summary>
public sealed class ViewerDetailResolverTests
{
    private const string DrawDistanceKey = "Viewer.Detail.DrawDistance";
    private const string LodDistanceKey = "Viewer.Detail.LodDistance";
    private const string CellLodsKey = "Viewer.Detail.CellLods";

    /// <summary>P2's first-resolve line for Fallout 4, saved Faithful, nothing changed (T31).</summary>
    private const string Fallout4FaithfulLine =
        "[Performance] Fallout4: preset Faithful; rows changed: none; unlike the game: none; " +
        "not read from the game yet: none";

    /// <summary>
    ///     The receipt line for Fallout 4, saved Faithful, nothing changed, no host value (T31): P2's fields, then the
    ///     three View fields at Faithful's production value (best, game, on), not applying (design PERF-P3B 7.2, T34),
    ///     and Ground detail at Faithful's game, not applying (FO76-CLIPMAP-DRAW r2 7.2).
    /// </summary>
    private const string Fallout4FaithfulReceipt =
        "detail.mode=saved; detail.preset=faithful; detail.changedRows=[]; " +
        "detail.mergedModels={value=true, source=preset, applies=true, gameRead=true}; " +
        "detail.renderDistanceUnits=null; memory.decodedCacheBytes=null; memory.uploadRingBytes=null; " +
        "detail.drawDistance={value=best, source=preset, applies=false, gameRead=false}; " +
        "detail.lodDistance={value=game, source=preset, applies=false, gameRead=false}; " +
        "detail.cellLods={value=true, source=preset, applies=false, gameRead=false}; " +
        "detail.groundDetail={value=game, source=preset, applies=false, gameRead=false}";

    private static readonly string[] _viewChangedRows = ["DrawDistance", "LodDistance", "CellLods"];
    private static readonly string[] _groundDetailChangedRows = ["GroundDetail"];

    /// <summary>Ground detail values its row refuses: 12 and 4 cells, Never, Low and Unset.</summary>
    private static readonly DetailValue[] _groundDetailValuesTheRowDoesNotTake =
    [
        DetailValue.Of(12f),
        DetailValue.Of(4f),
        DetailValue.Never,
        DetailValue.Low,
        default
    ];

    // Unknown and every plugin-era game but Fallout 76 (no classic game: the name says what it holds).
    private static readonly BethesdaGame[] _unknownAndOtherPluginEraGames =
    [
        BethesdaGame.Unknown,
        BethesdaGame.Morrowind,
        BethesdaGame.Oblivion,
        BethesdaGame.Fallout3,
        BethesdaGame.FalloutNewVegas,
        BethesdaGame.Skyrim,
        BethesdaGame.Fallout4,
        BethesdaGame.Starfield
    ];
    private static readonly string[] _viewDistanceChangedRows = ["DrawDistance", "LodDistance"];
    private static readonly string[] _drawDistanceChangedRows = ["DrawDistance"];

    private static readonly Func<string, string?> NoEnvironment = static _ => null;

    /// <summary>The P2 tests' table (<see cref="ViewerDetailPresetsTests.TestTable" />): never the owner's values.</summary>
    private static readonly ViewerDetailPresetTable TestTable = ViewerDetailPresetsTests.TestTable;

    /// <summary>
    ///     Fallout 4 with nothing saved: on, from the default, applying, the game's value. Catches a GameRead of false (the
    ///     default called BMT's choice), a Source of Saved for an unchanged value, or Applies keyed to the wrong game.
    /// </summary>
    [Fact]
    public void Fallout4Defaults_AreOnFromTheGame()
    {
        var resolved = ViewerDetailResolver.Resolve(
            new ViewerDetailSettings(), DetailMode.Saved, BethesdaGame.Fallout4, NoEnvironment);

        Assert.Equal(BethesdaGame.Fallout4, resolved.Game);
        Assert.Equal(DetailMode.Saved, resolved.Mode);
        Assert.True(resolved.MergedModels.Value);
        Assert.Equal(DetailSource.Default, resolved.MergedModels.Source);
        Assert.True(resolved.MergedModels.Applies);
        Assert.True(resolved.MergedModels.GameRead);
    }

    /// <summary>
    ///     Fallout 4 with Merged models saved off: off, from the saved value. Catches a resolver that ignores the
    ///     settings, or one that reports the source as Default whatever it chose.
    /// </summary>
    [Fact]
    public void Fallout4SavedOff_IsOffFromTheSavedValue()
    {
        var resolved = ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { MergedModels = false }, DetailMode.Saved, BethesdaGame.Fallout4, NoEnvironment);

        Assert.False(resolved.MergedModels.Value);
        Assert.Equal(DetailSource.Saved, resolved.MergedModels.Source);
        Assert.True(resolved.MergedModels.Applies);
        Assert.True(resolved.MergedModels.GameRead);
    }

    /// <summary>
    ///     A saved value equal to the default (on) reports Default, not Saved: the store never writes it, so nothing
    ///     saved differs. Catches a resolver that marks every Saved-mode value as Saved.
    /// </summary>
    [Fact]
    public void Fallout4SavedOn_ReportsTheDefault()
    {
        var resolved = ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { MergedModels = true }, DetailMode.Saved, BethesdaGame.Fallout4, NoEnvironment);

        Assert.Equal(new ResolvedDetailValue<bool>(true, DetailSource.Default, true, true), resolved.MergedModels);
    }

    /// <summary>
    ///     <see cref="DetailMode.Defaults" /> (the command-line capture) ignores saved settings that say off. Catches a
    ///     Defaults mode that reads the caller's settings, which would make a capture follow what someone saved in the app.
    /// </summary>
    [Fact]
    public void DefaultsMode_IgnoresSavedSettings()
    {
        var resolved = ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { MergedModels = false }, DetailMode.Defaults, BethesdaGame.Fallout4,
            NoEnvironment);

        Assert.Equal(DetailMode.Defaults, resolved.Mode);
        Assert.Equal(new ResolvedDetailValue<bool>(true, DetailSource.Default, true, true), resolved.MergedModels);
    }

    /// <summary>
    ///     Every other game, even with off saved: Merged models does not apply, its value is the default (on, the value
    ///     WorldRenderCache ignores outside Fallout 4), from the default, and nothing was read from that game. Fallout 76
    ///     is listed on purpose: its merged-model data is not read, so the row must not apply there. Catches Applies
    ///     true for Fallout 76 or Skyrim, and a value that follows the saved off for a game without merged models.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout76)]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Starfield)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Morrowind)]
    [InlineData(BethesdaGame.Unknown)]
    public void OtherGames_MergedModelsDoesNotApply(BethesdaGame game)
    {
        var resolved = ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { MergedModels = false }, DetailMode.Saved, game, NoEnvironment);

        Assert.Equal(game, resolved.Game);
        Assert.Equal(new ResolvedDetailValue<bool>(true, DetailSource.Default, false, false), resolved.MergedModels);
    }

    /// <summary>
    ///     Merged models has no developer override: an environment that answers every name with "1" or "0" changes
    ///     nothing. Catches a resolver that reads an invented variable (for example one that turns "0" into off).
    /// </summary>
    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    public void Environment_DoesNotOverrideMergedModels(string answer)
    {
        var resolved = ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { MergedModels = false }, DetailMode.Saved, BethesdaGame.Fallout4, _ => answer);

        Assert.Equal(new ResolvedDetailValue<bool>(false, DetailSource.Saved, true, true), resolved.MergedModels);
    }

    /// <summary>
    ///     A mode outside the enum is refused rather than read as Saved or Defaults. Catches a switch whose fallback
    ///     silently picks one of them.
    /// </summary>
    [Fact]
    public void UnknownMode_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ViewerDetailResolver.Resolve(
            new ViewerDetailSettings(), (DetailMode)99, BethesdaGame.Fallout4, NoEnvironment));
    }

    /// <summary>
    ///     The two inputs every caller must supply are checked. Catches a resolver that accepts a null environment and
    ///     would only fail once a later row reads it.
    /// </summary>
    [Fact]
    public void NullInputs_AreRefused()
    {
        Assert.Throws<ArgumentNullException>(() => ViewerDetailResolver.Resolve(
            null!, DetailMode.Saved, BethesdaGame.Fallout4, NoEnvironment));
        Assert.Throws<ArgumentNullException>(() => ViewerDetailResolver.Resolve(
            new ViewerDetailSettings(), DetailMode.Saved, BethesdaGame.Fallout4, null!));
    }

    /// <summary>
    ///     T4 (design PERF-PRESETS 8): the saved Quality preset with no row changed. Fallout 4: off, from the preset
    ///     (Default), applying, the game's value read. Skyrim: Faithful's on with Applies false, whatever the preset.
    ///     Catches P1's baseline (Fallout 4 on), a preset-dependent GameRead (false under Quality, review M2), and the
    ///     preset's value given to a row that does not apply (Skyrim off, review N2).
    /// </summary>
    [Fact]
    public void QualityPreset_ExpandsPerGame()
    {
        var quality = Preset(DetailPreset.Quality);

        var fallout4 = Resolve(quality, DetailMode.Saved, BethesdaGame.Fallout4);
        Assert.Equal(DetailPreset.Quality, fallout4.Preset);
        Assert.Equal(new ResolvedDetailValue<bool>(false, DetailSource.Default, true, true), fallout4.MergedModels);

        var skyrim = Resolve(quality, DetailMode.Saved, BethesdaGame.Skyrim);
        Assert.Equal(DetailPreset.Quality, skyrim.Preset);
        Assert.Equal(new ResolvedDetailValue<bool>(true, DetailSource.Default, false, false), skyrim.MergedModels);
    }

    /// <summary>
    ///     The saved Performance preset: Fallout 4 on, from the preset, and the resolved preset is Performance. Catches a
    ///     resolver that reports every preset other than Quality as Faithful, or reads Performance's value from the
    ///     Quality column.
    /// </summary>
    [Fact]
    public void PerformancePreset_IsOnFromThePreset()
    {
        var resolved = Resolve(Preset(DetailPreset.Performance), DetailMode.Saved, BethesdaGame.Fallout4);

        Assert.Equal(DetailPreset.Performance, resolved.Preset);
        Assert.Equal(new ResolvedDetailValue<bool>(true, DetailSource.Default, true, true), resolved.MergedModels);
    }

    /// <summary>
    ///     T5: one row changed after a preset. Quality with Merged models turned back on: on, from the changed row
    ///     (Saved), the game's value read. Catches a changed-row layer that compares with P1's global default (on), which
    ///     reports Default and hides the change.
    /// </summary>
    [Fact]
    public void ChangedRowAfterAPreset_IsSaved()
    {
        var resolved = Resolve(
            Preset(DetailPreset.Quality) with { MergedModels = true }, DetailMode.Saved, BethesdaGame.Fallout4);

        Assert.Equal(DetailPreset.Quality, resolved.Preset);
        Assert.Equal(new ResolvedDetailValue<bool>(true, DetailSource.Saved, true, true), resolved.MergedModels);
    }

    /// <summary>
    ///     T6: the preset modes ignore the saved file. Quality mode with saved Faithful settings: Fallout 4 off from the
    ///     preset, preset Quality. Performance mode with saved Quality settings: on, preset Performance. Defaults mode
    ///     with saved Quality and a changed row: Faithful's on, from the preset, preset Faithful. Catches a mode that
    ///     reads the caller's settings (a capture would follow what someone saved in the app) and a Defaults mode that
    ///     keeps the saved preset.
    /// </summary>
    [Fact]
    public void PresetModes_IgnoreTheSavedSettings()
    {
        var quality = Resolve(Preset(DetailPreset.Faithful), DetailMode.Quality, BethesdaGame.Fallout4);
        Assert.Equal(DetailMode.Quality, quality.Mode);
        Assert.Equal(DetailPreset.Quality, quality.Preset);
        Assert.Equal(new ResolvedDetailValue<bool>(false, DetailSource.Default, true, true), quality.MergedModels);

        var performance = Resolve(Preset(DetailPreset.Quality), DetailMode.Performance, BethesdaGame.Fallout4);
        Assert.Equal(DetailMode.Performance, performance.Mode);
        Assert.Equal(DetailPreset.Performance, performance.Preset);
        Assert.Equal(new ResolvedDetailValue<bool>(true, DetailSource.Default, true, true), performance.MergedModels);

        var defaults = Resolve(
            Preset(DetailPreset.Quality) with { MergedModels = true }, DetailMode.Defaults, BethesdaGame.Fallout4);
        Assert.Equal(DetailMode.Defaults, defaults.Mode);
        Assert.Equal(DetailPreset.Faithful, defaults.Preset);
        Assert.Equal(new ResolvedDetailValue<bool>(true, DetailSource.Default, true, true), defaults.MergedModels);
    }

    /// <summary>
    ///     With nothing saved, the resolved preset is Faithful. Catches a Preset left at a value other than the input's.
    /// </summary>
    [Fact]
    public void NothingSaved_ResolvesFaithful()
    {
        var resolved = ViewerDetailResolver.Resolve(
            new ViewerDetailSettings(), DetailMode.Saved, BethesdaGame.Fallout4, NoEnvironment);

        Assert.Equal(DetailPreset.Faithful, resolved.Preset);
    }

    /// <summary>
    ///     A saved preset outside the enum is refused rather than read as Faithful. Catches a resolver that falls back
    ///     silently and draws a preset nobody chose.
    /// </summary>
    [Fact]
    public void UnknownSavedPreset_IsRefused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { Preset = (DetailPreset)99 }, DetailMode.Saved, BethesdaGame.Fallout4,
            NoEnvironment));
    }

    /// <summary>
    ///     T6b: the log's lists. Fallout 4 under Quality: unlike the game names MergedModels, nothing is unread (its game
    ///     value is read under every preset) and nothing is changed; under Faithful nothing is unlike the game. Quality
    ///     with the row turned back on: one changed row. Skyrim under Quality with the row changed: every list empty (the
    ///     row does not apply). Catches the review's M2 lie ("not read: MergedModels" under Quality) and lists that
    ///     ignore Applies.
    /// </summary>
    [Fact]
    public void LogLists_FollowGameReadAndApplies()
    {
        var quality = Preset(DetailPreset.Quality);
        var fallout4Quality = Resolve(quality, DetailMode.Saved, BethesdaGame.Fallout4);
        Assert.Equal(new[] { "MergedModels" }, ViewerDetailPresets.UnlikeTheGame(fallout4Quality, TestTable));
        Assert.Empty(ViewerDetailPresets.NotReadFromTheGame(fallout4Quality));
        Assert.Empty(ViewerDetailPresets.ChangedRows(fallout4Quality));

        var fallout4Faithful = Resolve(Preset(DetailPreset.Faithful), DetailMode.Saved, BethesdaGame.Fallout4);
        Assert.Empty(ViewerDetailPresets.UnlikeTheGame(fallout4Faithful, TestTable));
        Assert.Empty(ViewerDetailPresets.NotReadFromTheGame(fallout4Faithful));

        var changed = Resolve(quality with { MergedModels = true }, DetailMode.Saved, BethesdaGame.Fallout4);
        Assert.Equal(new[] { "MergedModels" }, ViewerDetailPresets.ChangedRows(changed));
        Assert.Empty(ViewerDetailPresets.UnlikeTheGame(changed, TestTable));

        var skyrim = Resolve(quality with { MergedModels = true }, DetailMode.Saved, BethesdaGame.Skyrim);
        Assert.Empty(ViewerDetailPresets.ChangedRows(skyrim));
        Assert.Empty(ViewerDetailPresets.UnlikeTheGame(skyrim, TestTable));
        Assert.Empty(ViewerDetailPresets.NotReadFromTheGame(skyrim));
    }

    /// <summary>
    ///     The production resolver reads <see cref="ViewerDetailPresetTable.Current" />: under DetailMode.Quality its
    ///     Fallout 4 Merged models is the owner's Quality value, from the preset, and its GameRead the owner's. Catches a
    ///     four-argument Resolve that passes another table (the seam's tests would not see it).
    /// </summary>
    [Fact]
    public void ProductionResolve_ReadsTheCurrentTable()
    {
        var owner = ViewerDetailPresetsTests.OwnerTable;
        foreach (var (mode, value) in new[]
                 {
                     (DetailMode.Defaults, owner.MergedModels.Faithful),
                     (DetailMode.Performance, owner.MergedModels.Performance),
                     (DetailMode.Quality, owner.MergedModels.Quality)
                 })
        {
            var resolved = ViewerDetailResolver.Resolve(
                new ViewerDetailSettings(), mode, BethesdaGame.Fallout4, NoEnvironment);
            Assert.Equal(
                new ResolvedDetailValue<bool>(value, DetailSource.Default, true, owner.MergedModelsGameRead),
                resolved.MergedModels);
        }
    }

    /// <summary>
    ///     Final verification V-TEST-1: the table overloads read the table they are given. A table unlike
    ///     <see cref="ViewerDetailPresetTable.Current" /> in every column and in GameRead (Faithful off, Performance off,
    ///     Quality on, game value not read): Performance with Merged models off on Fallout 4 is off from the preset, not
    ///     read; on Skyrim the row keeps that table's Faithful value, off; the unlike-render-world line stays silent
    ///     because that table's Faithful value is off too, while <see cref="TestTable" /> (Faithful on) fires for the same
    ///     values. Catches a table overload that falls back to the production table (Fallout 4 would read Saved and
    ///     GameRead true, Skyrim on, and the line would fire).
    /// </summary>
    [Fact]
    public void TableOverloads_ReadTheGivenTable()
    {
        // Unlike Current in every column, the View columns included (design PERF-P3A 7.2).
        var other = new ViewerDetailPresetTable
        {
            MergedModels = (Faithful: false, Performance: false, Quality: true),
            MergedModelsGameRead = false,
            DrawDistance = (Faithful: DetailValue.Low, Performance: DetailValue.Best, Quality: DetailValue.Low),
            LodDistance = (Faithful: DetailValue.Never, Performance: DetailValue.Of(8f), Quality: DetailValue.Game),
            CellLods = (Faithful: false, Performance: false, Quality: true),
            GroundDetail = (Faithful: DetailValue.Of(16f), Performance: DetailValue.Of(32f), Quality: DetailValue.Game)
        };
        var performanceOff = new ViewerDetailSettings { Preset = DetailPreset.Performance, MergedModels = false };

        var fallout4 = ViewerDetailResolver.Resolve(
            performanceOff, DetailMode.Saved, BethesdaGame.Fallout4, NoEnvironment, other);
        Assert.Equal(DetailPreset.Performance, fallout4.Preset);
        Assert.Equal(new ResolvedDetailValue<bool>(false, DetailSource.Default, true, false), fallout4.MergedModels);

        var skyrim = ViewerDetailResolver.Resolve(
            performanceOff, DetailMode.Saved, BethesdaGame.Skyrim, NoEnvironment, other);
        Assert.Equal(new ResolvedDetailValue<bool>(false, DetailSource.Default, false, false), skyrim.MergedModels);

        Assert.Null(ViewerDetailPresets.UnlikeRenderWorldLine(fallout4, other));
        Assert.NotNull(ViewerDetailPresets.UnlikeRenderWorldLine(fallout4, TestTable));
    }

    /// <summary>
    ///     T31 (design PERF-P3A 1.1 claim 1, 7.1): the two signatures without a view, the only ones the window and the
    ///     command line call, never apply the View rows. Saved Faithful with every View row changed (40 cells, Never,
    ///     off), for every game Morrowind to Starfield and every mode: Draw distance, LOD distance and Cell LODs keep
    ///     Faithful's values (Best, Game, on) from the default with Applies and GameRead false, no row is listed as
    ///     changed and there are no distances; through the table signature too. Fallout 4, saved, prints P2's
    ///     first-resolve line exactly, and a receipt line of P2's fields followed by the three View fields at
    ///     Faithful's value, not applying (design PERF-P3B 7.2): the saved 40 cells, Never and off never reach it.
    ///     Catches the old signatures defaulting to Perspective (the lists would name DrawDistance and LodDistance), a
    ///     View row listed without its Applies, a receipt that prints the saved View values (value=40, value=never,
    ///     value=false), and a receipt field added anywhere but after the host's values.
    /// </summary>
    [Fact]
    public void OldSignatures_NeverApplyTheViewRows()
    {
        var changed = EveryViewRowChanged();
        Assert.Equal(
            _viewChangedRows, ViewerDetailPresets.ChangedRows(changed));
        BethesdaGame[] games =
        [
            BethesdaGame.Morrowind, BethesdaGame.Oblivion, BethesdaGame.Fallout3, BethesdaGame.FalloutNewVegas,
            BethesdaGame.Skyrim, BethesdaGame.Fallout4, BethesdaGame.Fallout76, BethesdaGame.Starfield
        ];
        DetailMode[] modes = [DetailMode.Saved, DetailMode.Defaults, DetailMode.Performance, DetailMode.Quality];
        foreach (var game in games)
        {
            foreach (var mode in modes)
            {
                foreach (var resolved in new[]
                         {
                             ViewerDetailResolver.Resolve(changed, mode, game, NoEnvironment),
                             ViewerDetailResolver.Resolve(changed, mode, game, NoEnvironment,
                                 ViewerDetailPresetTable.Current)
                         })
                {
                    Assert.Equal(
                        new ResolvedDetailValue<DetailValue>(DetailValue.Best, DetailSource.Default, false, false),
                        resolved.DrawDistance);
                    Assert.Equal(
                        new ResolvedDetailValue<DetailValue>(DetailValue.Game, DetailSource.Default, false, false),
                        resolved.LodDistance);
                    Assert.Equal(new ResolvedDetailValue<bool>(true, DetailSource.Default, false, false),
                        resolved.CellLods);
                    Assert.Empty(ViewerDetailPresets.ChangedRows(resolved));
                    Assert.Null(DetailDistances.For(resolved, 4096f));
                }
            }
        }

        var fallout4 = ViewerDetailResolver.Resolve(changed, DetailMode.Saved, BethesdaGame.Fallout4, NoEnvironment);
        Assert.Equal(Fallout4FaithfulLine, ViewerDetailPresets.FirstResolveLine(fallout4));
        Assert.Equal(Fallout4FaithfulReceipt, DetailReceipt.Line(fallout4, null, null, null));
    }

    /// <summary>
    ///     T31: the same settings through the view overload. Perspective on Fallout 4 lists DrawDistance and
    ///     LodDistance as changed (Cell LODs applies to no game in step P3a); Orthographic lists nothing; a view
    ///     outside the enum is refused, naming the view. Catches a view overload that ignores its view (the T31 lists
    ///     above would then be empty for the wrong reason), Cell LODs applying, and an unknown view read as Unset.
    /// </summary>
    [Fact]
    public void ViewOverload_AppliesTheViewRowsUnderPerspectiveOnly()
    {
        var changed = EveryViewRowChanged();

        Assert.Equal(
            _viewDistanceChangedRows,
            ViewerDetailPresets.ChangedRows(ViewerDetailResolver.Resolve(
                changed, DetailMode.Saved, BethesdaGame.Fallout4, NoEnvironment, DetailView.Perspective)));
        Assert.Empty(ViewerDetailPresets.ChangedRows(ViewerDetailResolver.Resolve(
            changed, DetailMode.Saved, BethesdaGame.Fallout4, NoEnvironment, DetailView.Orthographic)));
        var refused = Assert.Throws<ArgumentOutOfRangeException>(() => ViewerDetailResolver.Resolve(
            changed, DetailMode.Saved, BethesdaGame.Fallout4, NoEnvironment, (DetailView)9));
        Assert.Equal("view", refused.ParamName);
    }

    /// <summary>
    ///     T31: a valid hand-written file with the three View keys (40, never, off) reads, with no warning, as the
    ///     settings above, and the signature without a view still prints P2's first-resolve line for Fallout 4, and a
    ///     receipt line of P2's fields followed by the three View fields at Faithful's value, not applying (design
    ///     PERF-P3B 7.2). Catches a valid hand-written value that warns, a parse whose record differs from the one the
    ///     card would save (it would be a changed row against itself), and a receipt that prints the hand-written
    ///     values.
    /// </summary>
    [Fact]
    public void HandWrittenViewKeys_ResolveAsP2()
    {
        var warnings = new List<string>();
        var parsed = ViewerDetailSettingsStore.Parse(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [DrawDistanceKey] = "40",
                [LodDistanceKey] = "never",
                [CellLodsKey] = "off"
            },
            warnings.Add);

        Assert.Equal(EveryViewRowChanged(), parsed);
        Assert.Empty(warnings);
        var resolved = ViewerDetailResolver.Resolve(parsed, DetailMode.Saved, BethesdaGame.Fallout4, NoEnvironment);
        Assert.Equal(Fallout4FaithfulLine, ViewerDetailPresets.FirstResolveLine(resolved));
        Assert.Equal(Fallout4FaithfulReceipt, DetailReceipt.Line(resolved, null, null, null));
    }

    /// <summary>
    ///     T30b (design PERF-P3A 4.6 rules 2 and 3): a View row value its row does not take is refused with an
    ///     ArgumentException, through the view overload and the old four-argument signature: Draw distance Unset (the
    ///     default of the value type), a Draw distance below 4 cells, and a LOD distance of Low. The Low Draw distance
    ///     the first record would be mistaken for resolves as a changed row. A record wrong twice (an unknown preset
    ///     and an Unset Draw distance) gives the preset's ArgumentOutOfRangeException, and an unknown mode is reported
    ///     before an unknown view. Catches an Unset value read as Low (a missed initializer silently becoming
    ///     Performance's), a check made only under Perspective, and a check order that makes one bad record fail two
    ///     ways.
    /// </summary>
    [Fact]
    public void ViewRowValuesTheRowDoesNotTake_AreRefused()
    {
        Assert.Throws<ArgumentException>(() => ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { DrawDistance = default }, DetailMode.Saved, BethesdaGame.Fallout4, NoEnvironment,
            DetailView.Perspective));
        Assert.Throws<ArgumentException>(() => ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { DrawDistance = default }, DetailMode.Saved, BethesdaGame.Fallout4,
            NoEnvironment));
        Assert.Throws<ArgumentException>(() => ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { DrawDistance = DetailValue.Of(0.99f) }, DetailMode.Saved, BethesdaGame.Fallout4,
            NoEnvironment, DetailView.Perspective));
        Assert.Throws<ArgumentException>(() => ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { LodDistance = DetailValue.Low }, DetailMode.Saved, BethesdaGame.Fallout4,
            NoEnvironment, DetailView.Perspective));

        var low = ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { DrawDistance = DetailValue.Low }, DetailMode.Saved, BethesdaGame.Fallout4,
            NoEnvironment, DetailView.Perspective);
        Assert.Equal(
            new ResolvedDetailValue<DetailValue>(DetailValue.Low, DetailSource.Saved, true, true), low.DrawDistance);

        Assert.Throws<ArgumentOutOfRangeException>(() => ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { Preset = (DetailPreset)99, DrawDistance = default }, DetailMode.Saved,
            BethesdaGame.Fallout4, NoEnvironment, DetailView.Perspective));
        var mode = Assert.Throws<ArgumentOutOfRangeException>(() => ViewerDetailResolver.Resolve(
            new ViewerDetailSettings(), (DetailMode)99, BethesdaGame.Fallout4, NoEnvironment, (DetailView)9));
        Assert.Equal("mode", mode.ParamName);
    }

    /// <summary>
    ///     T25, the resolver's half (design PERF-P3A 7.1): saved Faithful with Draw distance 40 cells on Fallout 76,
    ///     Perspective, is (40 cells, Saved, applying, not read: the Fallout 76 value is Inferred); the settings and
    ///     the resolved values both list DrawDistance, and the store writes "40". 61.03516 cells (Best's 250,000 units
    ///     at 4,096 units a cell) is held as 61.04 and is still a changed row under Faithful. Catches a GameRead taken
    ///     from the Fallout 76 value (Inferred, not Read), and a changed test that compares units instead of values.
    /// </summary>
    [Fact]
    public void NumberBetweenLowAndBest_IsAChangedRow()
    {
        var settings = ViewerDetailPresets.Settings(DetailPreset.Faithful) with { DrawDistance = DetailValue.Of(40f) };
        var resolved = ViewerDetailResolver.Resolve(
            settings, DetailMode.Saved, BethesdaGame.Fallout76, NoEnvironment, DetailView.Perspective);

        Assert.Equal(
            new ResolvedDetailValue<DetailValue>(DetailValue.Of(40f), DetailSource.Saved, true, false),
            resolved.DrawDistance);
        Assert.Equal(_drawDistanceChangedRows, ViewerDetailPresets.ChangedRows(settings));
        Assert.Equal(_drawDistanceChangedRows, ViewerDetailPresets.ChangedRows(resolved));
        Assert.Equal(
            new KeyValuePair<string, string?>(DrawDistanceKey, "40"), ViewerDetailSettingsStore.Encode(settings)[2]);

        var nearBest = settings with { DrawDistance = DetailValue.Of(61.03516f) };
        Assert.Equal(61.04f, nearBest.DrawDistance.Number);
        Assert.Equal(_drawDistanceChangedRows, ViewerDetailPresets.ChangedRows(nearBest));
    }

    /// <summary>
    ///     Ground detail (FO76-CLIPMAP-DRAW r2 7.2, addendum C1), production table, nothing saved: on Fallout 76 under a
    ///     perspective view it applies with its game value read, the game's width under Defaults and Performance and 64
    ///     cells under Quality, from the preset. With 64 cells saved under Faithful, every other game under a
    ///     perspective view, and Fallout 76 under an orthographic or an unnamed view, keep Faithful's game width with
    ///     Applies and GameRead false. Near misses: the row applied by the View rows' rule (every game Morrowind to
    ///     Starfield), applied to an orthographic capture (the command line's ground would change), GameRead false
    ///     (the game's 1,024 texels are Read), and the saved or preset value given to a frame the row does not apply
    ///     to.
    /// </summary>
    [Fact]
    public void GroundDetail_AppliesToFallout76PerspectiveOnly()
    {
        var game = new ResolvedDetailValue<DetailValue>(DetailValue.Game, DetailSource.Default, true, true);
        Assert.Equal(game, Fallout76Perspective(new ViewerDetailSettings(), DetailMode.Defaults).GroundDetail);
        Assert.Equal(game, Fallout76Perspective(new ViewerDetailSettings(), DetailMode.Performance).GroundDetail);
        Assert.Equal(
            new ResolvedDetailValue<DetailValue>(DetailValue.Of(64f), DetailSource.Default, true, true),
            Fallout76Perspective(new ViewerDetailSettings(), DetailMode.Quality).GroundDetail);

        var saved = new ViewerDetailSettings { GroundDetail = DetailValue.Of(64f) };
        var notApplying = new ResolvedDetailValue<DetailValue>(DetailValue.Game, DetailSource.Default, false, false);
        foreach (var other in _unknownAndOtherPluginEraGames)
        {
            Assert.False(ViewerDetailResolver.GroundDetailApplies(other, DetailView.Perspective));
            Assert.Equal(notApplying, ViewerDetailResolver.Resolve(
                saved, DetailMode.Saved, other, NoEnvironment, DetailView.Perspective).GroundDetail);
        }

        Assert.True(ViewerDetailResolver.GroundDetailApplies(BethesdaGame.Fallout76, DetailView.Perspective));
        Assert.False(ViewerDetailResolver.GroundDetailApplies(BethesdaGame.Fallout76, DetailView.Orthographic));
        Assert.False(ViewerDetailResolver.GroundDetailApplies(BethesdaGame.Fallout76, DetailView.Unset));
        Assert.Equal(notApplying, ViewerDetailResolver.Resolve(
            saved, DetailMode.Saved, BethesdaGame.Fallout76, NoEnvironment, DetailView.Orthographic).GroundDetail);
        Assert.Equal(notApplying, ViewerDetailResolver.Resolve(
            saved, DetailMode.Saved, BethesdaGame.Fallout76, NoEnvironment).GroundDetail);
    }

    /// <summary>
    ///     Ground detail saved at 16 cells under Faithful on Fallout 76, perspective, production table: (16 cells,
    ///     Saved, applying, read), the one changed row, unlike the game, and never "not read". Quality with its own 64
    ///     cells: from the preset, no changed row, still unlike the game. Through the table overload with
    ///     <see cref="TestTable" /> (8, 16, 32 cells), Performance's 16 cells is its preset's value and the game's
    ///     width a changed row. Near misses: a changed-row layer compared with Faithful's value under every preset
    ///     (Quality's 64 cells would be Saved), an unlike list keyed to the source (Quality would list nothing), and
    ///     Ground detail in the not-read list.
    /// </summary>
    [Fact]
    public void GroundDetail_SavedValueIsAChangedRowUnlikeTheGame()
    {
        var sixteen = Fallout76Perspective(
            new ViewerDetailSettings { GroundDetail = DetailValue.Of(16f) }, DetailMode.Saved);
        Assert.Equal(
            new ResolvedDetailValue<DetailValue>(DetailValue.Of(16f), DetailSource.Saved, true, true),
            sixteen.GroundDetail);
        Assert.Equal(_groundDetailChangedRows, ViewerDetailPresets.ChangedRows(sixteen));
        Assert.Equal(_groundDetailChangedRows, ViewerDetailPresets.UnlikeTheGame(sixteen));
        Assert.DoesNotContain("GroundDetail", ViewerDetailPresets.NotReadFromTheGame(sixteen));

        var quality = Fallout76Perspective(ViewerDetailPresets.Settings(DetailPreset.Quality), DetailMode.Saved);
        Assert.Equal(DetailSource.Default, quality.GroundDetail.Source);
        Assert.Empty(ViewerDetailPresets.ChangedRows(quality));
        Assert.Equal(_groundDetailChangedRows, ViewerDetailPresets.UnlikeTheGame(quality));

        var testPerformance = ViewerDetailResolver.Resolve(
            Preset(DetailPreset.Performance), DetailMode.Saved, BethesdaGame.Fallout76, NoEnvironment,
            DetailView.Perspective, TestTable);
        Assert.Equal(
            new ResolvedDetailValue<DetailValue>(DetailValue.Of(16f), DetailSource.Default, true, true),
            testPerformance.GroundDetail);
        var testGame = ViewerDetailResolver.Resolve(
            Preset(DetailPreset.Performance) with { GroundDetail = DetailValue.Game }, DetailMode.Saved,
            BethesdaGame.Fallout76, NoEnvironment, DetailView.Perspective, TestTable);
        Assert.Equal(
            new ResolvedDetailValue<DetailValue>(DetailValue.Game, DetailSource.Saved, true, true),
            testGame.GroundDetail);
    }

    /// <summary>
    ///     Ground detail values its row does not take are refused with an ArgumentException naming the settings, for
    ///     every game and view (a programming error, not a file's): 12 cells (inside 8 to 64 but not one of the
    ///     four), 4 cells (a distance row's smallest), Never, Low and Unset. A record with an unknown preset as well
    ///     gives the preset's ArgumentOutOfRangeException. Near misses: an Accepts by the range alone (12 cells would
    ///     resolve), the distance rows' range (4 cells would resolve), and a check made only where the row applies
    ///     (Skyrim would resolve the bad value).
    /// </summary>
    [Fact]
    public void GroundDetailValuesTheRowDoesNotTake_AreRefused()
    {
        foreach (var bad in _groundDetailValuesTheRowDoesNotTake)
        {
            var settings = new ViewerDetailSettings { GroundDetail = bad };
            var perspective = Assert.Throws<ArgumentException>(() => ViewerDetailResolver.Resolve(
                settings, DetailMode.Saved, BethesdaGame.Fallout76, NoEnvironment, DetailView.Perspective));
            Assert.Equal("settings", perspective.ParamName);
            Assert.Throws<ArgumentException>(() => ViewerDetailResolver.Resolve(
                settings, DetailMode.Saved, BethesdaGame.Skyrim, NoEnvironment));
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { Preset = (DetailPreset)99, GroundDetail = DetailValue.Of(12f) },
            DetailMode.Saved, BethesdaGame.Fallout76, NoEnvironment, DetailView.Perspective));
    }

    /// <summary>The settings resolved with the production table for a Fallout 76 perspective frame.</summary>
    private static ResolvedViewerDetail Fallout76Perspective(ViewerDetailSettings settings, DetailMode mode)
    {
        return ViewerDetailResolver.Resolve(
            settings, mode, BethesdaGame.Fallout76, NoEnvironment, DetailView.Perspective);
    }

    /// <summary>A preset's settings with no row changed, from the mechanism tests' table.</summary>
    private static ViewerDetailSettings Preset(DetailPreset preset)
    {
        return ViewerDetailPresets.Settings(preset, TestTable);
    }

    /// <summary>
    ///     Saved Faithful (the production table's) with every View row changed: Draw distance 40 cells, LOD distance
    ///     Never, Cell LODs off (T31).
    /// </summary>
    private static ViewerDetailSettings EveryViewRowChanged()
    {
        return ViewerDetailPresets.Settings(DetailPreset.Faithful) with
        {
            DrawDistance = DetailValue.Of(40f),
            LodDistance = DetailValue.Never,
            CellLods = false
        };
    }

    /// <summary>Resolves against the mechanism tests' table, so the owner's values never move these expectations.</summary>
    private static ResolvedViewerDetail Resolve(ViewerDetailSettings settings, DetailMode mode, BethesdaGame game)
    {
        return ViewerDetailResolver.Resolve(settings, mode, game, NoEnvironment, TestTable);
    }
}
