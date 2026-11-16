using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData.Detail;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Detail;

/// <summary>
///     T35 (design PERF-P3B 4.3, 7.1): the log's lists name the View rows. Every case resolves with the production
///     table (<see cref="ViewerDetailPresetTable.Current" />, pinned as
///     <see cref="ViewerDetailPresetsTests.OwnerTable" />), saved settings, for a perspective view
///     (<see cref="DetailView.Perspective" />), where Draw distance and LOD distance apply in Morrowind to Starfield
///     and Cell LODs in no game. Draw distance's game value is read in Fallout 4 alone (its Ultra.ini value, Read), so
///     only Fallout 4 lists it as unlike the game; LOD distance's Game value is ours, so it is "not read from the game
///     yet" in every game. Under <see cref="DetailView.Orthographic" /> no View row is in any list. Every expected
///     value is a literal written from the design, never read back from the code under test.
/// </summary>
public sealed class ViewerDetailViewRowListsTests
{
    private static readonly Func<string, string?> NoEnvironment = static _ => null;

    private static readonly string[] _drawDistanceRows = ["DrawDistance"];
    private static readonly string[] _lodDistanceRows = ["LodDistance"];
    private static readonly string[] _mergedModelsRows = ["MergedModels"];

    private static readonly string[] _drawAndLodDistanceRows =
    [
        "DrawDistance",
        "LodDistance"
    ];

    /// <summary>The View rows and Ground detail: none applies under an orthographic view.</summary>
    private static readonly string[] _viewRows =
    [
        "DrawDistance",
        "LodDistance",
        "CellLods",
        "GroundDetail"
    ];

    private static readonly string[] _groundDetailRows = ["GroundDetail"];

    private static readonly BethesdaGame[] _games =
    [
        BethesdaGame.Morrowind,
        BethesdaGame.Oblivion,
        BethesdaGame.Fallout3,
        BethesdaGame.FalloutNewVegas,
        BethesdaGame.Skyrim,
        BethesdaGame.Fallout4,
        BethesdaGame.Fallout76,
        BethesdaGame.Starfield
    ];

    private static readonly DetailPreset[] _presets =
    [
        DetailPreset.Faithful,
        DetailPreset.Performance,
        DetailPreset.Quality
    ];

    /// <summary>
    ///     Fallout 4 under Faithful: Draw distance is Best, read, as the game; LOD distance is not read. Unlike the
    ///     game: none; not read: LodDistance; the line names it with its bracket. Near misses: a Read row listed as
    ///     not read (DrawDistance in the not-read list), a list that ignores GameRead (LodDistance unlike the game),
    ///     Cell LODs listed though it applies to no game, and LodDistance without its "(our choice)".
    /// </summary>
    [Fact]
    public void Fallout4Faithful_ListsLodDistanceAsNotRead()
    {
        var resolved = Perspective(ViewerDetailPresets.Settings(DetailPreset.Faithful), BethesdaGame.Fallout4);

        Assert.Empty(ViewerDetailPresets.ChangedRows(resolved));
        Assert.Empty(ViewerDetailPresets.UnlikeTheGame(resolved));
        Assert.Equal(_lodDistanceRows, ViewerDetailPresets.NotReadFromTheGame(resolved));
        Assert.Equal(
            "[Performance] Fallout4: preset Faithful; rows changed: none; unlike the game: none; " +
            "not read from the game yet: LodDistance (our choice)",
            ViewerDetailPresets.FirstResolveLine(resolved));
    }

    /// <summary>
    ///     Fallout 4 under Performance: Draw distance Low, from the preset, is unlike the game's Best (read), so it is
    ///     listed unlike the game though no row is changed. Near misses: an unlike list built from the changed rows
    ///     (empty here), and a comparison with the active preset's value instead of Faithful's (Low equals Low).
    /// </summary>
    [Fact]
    public void Fallout4Performance_ListsDrawDistanceUnlikeTheGame()
    {
        var resolved = Perspective(ViewerDetailPresets.Settings(DetailPreset.Performance), BethesdaGame.Fallout4);

        Assert.Empty(ViewerDetailPresets.ChangedRows(resolved));
        Assert.Equal(_drawDistanceRows, ViewerDetailPresets.UnlikeTheGame(resolved));
        Assert.Equal(_lodDistanceRows, ViewerDetailPresets.NotReadFromTheGame(resolved));
        Assert.Equal(
            "[Performance] Fallout4: preset Performance; rows changed: none; unlike the game: DrawDistance; " +
            "not read from the game yet: LodDistance (our choice)",
            ViewerDetailPresets.FirstResolveLine(resolved));
    }

    /// <summary>
    ///     Fallout 4 under Quality: Merged models off is unlike the game; Draw distance Best is as the game; LOD
    ///     distance Never differs from Faithful's Game but its game value is not read, so it is not unlike the game,
    ///     only not read. Near misses: LodDistance listed unlike the game (a list that ignores GameRead), and the
    ///     Quality suffix dropped once the View rows are listed.
    /// </summary>
    [Fact]
    public void Fallout4Quality_ListsMergedModelsUnlikeTheGameAndNotLodDistance()
    {
        var resolved = Perspective(ViewerDetailPresets.Settings(DetailPreset.Quality), BethesdaGame.Fallout4);

        Assert.Empty(ViewerDetailPresets.ChangedRows(resolved));
        Assert.Equal(_mergedModelsRows, ViewerDetailPresets.UnlikeTheGame(resolved));
        Assert.Equal(_lodDistanceRows, ViewerDetailPresets.NotReadFromTheGame(resolved));
        Assert.Equal(
            "[Performance] Fallout4: preset Quality; rows changed: none; unlike the game: MergedModels; " +
            "not read from the game yet: LodDistance (our choice); " +
            "not traced: NiLODNode children, Oblivion's grass fade",
            ViewerDetailPresets.FirstResolveLine(resolved));
    }

    /// <summary>
    ///     Fallout 4 under Faithful with Draw distance changed to 40 cells: a changed row, and unlike the game's Best.
    ///     Near misses: a changed row that is not listed unlike the game (an unlike list keyed to the preset's source),
    ///     and a changed list that ignores the View rows.
    /// </summary>
    [Fact]
    public void Fallout4ChangedDrawDistance_IsChangedAndUnlikeTheGame()
    {
        var resolved = Perspective(
            ViewerDetailPresets.Settings(DetailPreset.Faithful) with { DrawDistance = DetailValue.Of(40f) },
            BethesdaGame.Fallout4);

        Assert.Equal(_drawDistanceRows, ViewerDetailPresets.ChangedRows(resolved));
        Assert.Equal(_drawDistanceRows, ViewerDetailPresets.UnlikeTheGame(resolved));
        Assert.Equal(_lodDistanceRows, ViewerDetailPresets.NotReadFromTheGame(resolved));
        Assert.Equal(
            "[Performance] Fallout4: preset Faithful; rows changed: DrawDistance; unlike the game: DrawDistance; " +
            "not read from the game yet: LodDistance (our choice)",
            ViewerDetailPresets.FirstResolveLine(resolved));
    }

    /// <summary>
    ///     Skyrim under Faithful: its Draw distance value (VeryHigh.ini) is in the game's files but its use is not
    ///     read, so Draw distance is not read, with "(game value)"; Merged models does not apply. Near misses: Draw
    ///     distance listed unlike the game (a GameRead taken from the label's presence), "(our choice)" for a game that
    ///     has the value, and MergedModels listed for a game it does not apply to.
    /// </summary>
    [Fact]
    public void SkyrimFaithful_ListsDrawDistanceAsAGameValue()
    {
        var resolved = Perspective(ViewerDetailPresets.Settings(DetailPreset.Faithful), BethesdaGame.Skyrim);

        Assert.Empty(ViewerDetailPresets.UnlikeTheGame(resolved));
        Assert.Equal(_drawAndLodDistanceRows, ViewerDetailPresets.NotReadFromTheGame(resolved));
        Assert.Equal(
            "[Performance] Skyrim: preset Faithful; rows changed: none; unlike the game: none; " +
            "not read from the game yet: DrawDistance (game value), LodDistance (our choice)",
            ViewerDetailPresets.FirstResolveLine(resolved));
    }

    /// <summary>
    ///     Skyrim under Faithful with Draw distance changed to 40 cells: a changed row, not unlike the game (its game
    ///     value is not read), and still "(game value)", because the bracket names where FAITHFUL's value comes from,
    ///     not the value the row now holds. Near misses: a bracket keyed on the row's current value
    ///     (resolved.DrawDistance.Value.Kind, here Number, would print "(our choice)"), and an unlike list that lists
    ///     a changed row whose game value is not read.
    /// </summary>
    [Fact]
    public void SkyrimChangedDrawDistance_KeepsTheGameValueBracket()
    {
        var resolved = Perspective(
            ViewerDetailPresets.Settings(DetailPreset.Faithful) with { DrawDistance = DetailValue.Of(40f) },
            BethesdaGame.Skyrim);

        Assert.Equal(_drawDistanceRows, ViewerDetailPresets.ChangedRows(resolved));
        Assert.Empty(ViewerDetailPresets.UnlikeTheGame(resolved));
        Assert.Equal(_drawAndLodDistanceRows, ViewerDetailPresets.NotReadFromTheGame(resolved));
        Assert.Equal(
            "[Performance] Skyrim: preset Faithful; rows changed: DrawDistance; unlike the game: none; " +
            "not read from the game yet: DrawDistance (game value), LodDistance (our choice)",
            ViewerDetailPresets.FirstResolveLine(resolved));
    }

    /// <summary>
    ///     Morrowind under Faithful: the game has no draw distance value, so Draw distance is the app's choice. Near
    ///     miss: "(game value)" for a game with no file value (a bracket that reads only Faithful's word).
    /// </summary>
    [Fact]
    public void MorrowindFaithful_ListsDrawDistanceAsOurChoice()
    {
        var resolved = Perspective(ViewerDetailPresets.Settings(DetailPreset.Faithful), BethesdaGame.Morrowind);

        Assert.Empty(ViewerDetailPresets.UnlikeTheGame(resolved));
        Assert.Equal(_drawAndLodDistanceRows, ViewerDetailPresets.NotReadFromTheGame(resolved));
        Assert.Equal(
            "[Performance] Morrowind: preset Faithful; rows changed: none; unlike the game: none; " +
            "not read from the game yet: DrawDistance (our choice), LodDistance (our choice)",
            ViewerDetailPresets.FirstResolveLine(resolved));
    }

    /// <summary>
    ///     Every game Morrowind to Starfield, every preset, with and without every View row changed (40 cells, Never,
    ///     off): under <see cref="DetailView.Orthographic" /> no View row is in the changed, unlike or not-read list,
    ///     nor in the first-resolve line; under <see cref="DetailView.Perspective" /> LodDistance is in every game's
    ///     not-read list (the control: the same settings do list a View row when the view lets it apply), and CellLods
    ///     is in no list under either view. Near misses: lists that ignore Applies (an orthographic capture's log would
    ///     name the View rows), and Cell LODs listed although the app draws no game's far models.
    /// </summary>
    [Fact]
    public void ViewRows_AreListedOnlyWhereTheyApply()
    {
        foreach (var game in _games)
        {
            foreach (var preset in _presets)
            {
                var settings = ViewerDetailPresets.Settings(preset);
                foreach (var candidate in new[]
                         {
                             settings,
                             EveryViewRowChanged(settings)
                         })
                {
                    var orthographic = ViewerDetailResolver.Resolve(
                        candidate, DetailMode.Saved, game, NoEnvironment, DetailView.Orthographic);
                    var line = ViewerDetailPresets.FirstResolveLine(orthographic);
                    foreach (var row in _viewRows)
                    {
                        Assert.DoesNotContain(row, ViewerDetailPresets.ChangedRows(orthographic));
                        Assert.DoesNotContain(row, ViewerDetailPresets.UnlikeTheGame(orthographic));
                        Assert.DoesNotContain(row, ViewerDetailPresets.NotReadFromTheGame(orthographic));
                        Assert.DoesNotContain(row, line, StringComparison.Ordinal);
                    }

                    var perspective = Perspective(candidate, game);
                    Assert.Contains("LodDistance", ViewerDetailPresets.NotReadFromTheGame(perspective));
                    Assert.DoesNotContain("CellLods", ViewerDetailPresets.ChangedRows(perspective));
                    Assert.DoesNotContain("CellLods", ViewerDetailPresets.UnlikeTheGame(perspective));
                    Assert.DoesNotContain("CellLods", ViewerDetailPresets.NotReadFromTheGame(perspective));
                    Assert.DoesNotContain("CellLods", ViewerDetailPresets.FirstResolveLine(perspective),
                        StringComparison.Ordinal);

                    // Ground detail: unlike the game only for Fallout 76 under Quality (64 cells against the game's
                    // width), never not read, never changed (these settings keep the preset's value).
                    var groundUnlike = game == BethesdaGame.Fallout76 && preset == DetailPreset.Quality;
                    Assert.Equal(groundUnlike, ViewerDetailPresets.UnlikeTheGame(perspective).Contains("GroundDetail"));
                    Assert.DoesNotContain("GroundDetail", ViewerDetailPresets.NotReadFromTheGame(perspective));
                    Assert.DoesNotContain("GroundDetail", ViewerDetailPresets.ChangedRows(perspective));
                }
            }
        }
    }

    /// <summary>
    ///     Fallout 76 under Quality (FO76-CLIPMAP-DRAW addendum C1): Ground detail's 64 cells are unlike the game's
    ///     width, whose value is read, so the first-resolve line names GroundDetail under "unlike the game" and not
    ///     under "not read"; Draw distance (its Fallout 76 value Inferred) and LOD distance stay not read. Under
    ///     Faithful the line names no ground row. Near misses: Ground detail with GameRead false (it would move to
    ///     "not read"), compared with the active preset's value (Quality's own 64 cells would not be listed), and
    ///     listed before the View rows.
    /// </summary>
    [Fact]
    public void Fallout76Quality_ListsGroundDetailUnlikeTheGame()
    {
        var quality = Perspective(ViewerDetailPresets.Settings(DetailPreset.Quality), BethesdaGame.Fallout76);

        Assert.Empty(ViewerDetailPresets.ChangedRows(quality));
        Assert.Equal(_groundDetailRows, ViewerDetailPresets.UnlikeTheGame(quality));
        Assert.Equal(_drawAndLodDistanceRows, ViewerDetailPresets.NotReadFromTheGame(quality));
        Assert.Equal(
            "[Performance] Fallout76: preset Quality; rows changed: none; unlike the game: GroundDetail; " +
            "not read from the game yet: DrawDistance (game value), LodDistance (our choice); " +
            "not traced: NiLODNode children, Oblivion's grass fade",
            ViewerDetailPresets.FirstResolveLine(quality));

        var faithful = Perspective(ViewerDetailPresets.Settings(DetailPreset.Faithful), BethesdaGame.Fallout76);
        Assert.Equal(
            "[Performance] Fallout76: preset Faithful; rows changed: none; unlike the game: none; " +
            "not read from the game yet: DrawDistance (game value), LodDistance (our choice)",
            ViewerDetailPresets.FirstResolveLine(faithful));
    }

    /// <summary>The saved settings resolved with the production table for a perspective view.</summary>
    private static ResolvedViewerDetail Perspective(ViewerDetailSettings settings, BethesdaGame game)
    {
        return ViewerDetailResolver.Resolve(settings, DetailMode.Saved, game, NoEnvironment, DetailView.Perspective);
    }

    /// <summary>
    ///     The settings with every View row changed: Draw distance 40 cells, LOD distance Never, Cell LODs off.
    /// </summary>
    private static ViewerDetailSettings EveryViewRowChanged(ViewerDetailSettings settings)
    {
        return settings with
        {
            DrawDistance = DetailValue.Of(40f),
            LodDistance = DetailValue.Never,
            CellLods = false
        };
    }
}
