using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData.Detail;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Detail;

/// <summary>
///     The detail receipt (design PERF-SECTION 6, PERF-PRESETS 4 and 8), step P2: the field names, their order and the
///     value words that render world prints and the window capture records, written by one function. Every expected
///     value is a literal written from the design, never read back from the code under test: the receipt is a format
///     other tools compare, so a rename or a reorder must fail here. Step P3b (design PERF-P3B 4.2, 7.1 T33 and T34):
///     the three View fields appended after the host's values, their distance values the chosen word as a string.
/// </summary>
public sealed class DetailReceiptTests
{
    private static readonly Func<string, string?> NoEnvironment = static _ => null;

    /// <summary>
    ///     The receipt's eleven field names in order (design PERF-SECTION 6, PERF-P3B 4.2; FO76-CLIPMAP-DRAW addendum
    ///     C1: detail.groundDetail last).
    /// </summary>
    private static readonly string[] _fieldNames =
    [
        "detail.mode",
        "detail.preset",
        "detail.changedRows",
        "detail.mergedModels",
        "detail.renderDistanceUnits",
        "memory.decodedCacheBytes",
        "memory.uploadRingBytes",
        "detail.drawDistance",
        "detail.lodDistance",
        "detail.cellLods",
        "detail.groundDetail"
    ];

    private static readonly string[] _groundDetailChangedRows = ["GroundDetail"];

    /// <summary>Ground detail in a production-table receipt where it does not apply (every game but Fallout 76).</summary>
    private const string GroundDetailNotApplying =
        "; detail.groundDetail={value=game, source=preset, applies=false, gameRead=false}";

    /// <summary>A row's keys in order.</summary>
    private static readonly string[] _rowKeys =
    [
        "value",
        "source",
        "applies",
        "gameRead"
    ];

    private static readonly string[] _lodDistanceChangedRows = ["LodDistance"];

    /// <summary>The command line's three host values: none recorded (PACKAGE.md section 7).</summary>
    private const string NoHostValues =
        "; detail.renderDistanceUnits=null; memory.decodedCacheBytes=null; memory.uploadRingBytes=null";

    /// <summary>
    ///     The three View fields under <see cref="DetailView.Unset" /> (design PERF-P3B 7.2): no View row applies, so
    ///     each keeps Faithful's value of <see cref="ViewerDetailPresetsTests.TestTable" /> (30 cells, 8 cells, off)
    ///     from the preset, with applies and gameRead false; so does Ground detail (8 cells in that table).
    /// </summary>
    private const string UnsetViewRows =
        "; detail.drawDistance={value=30, source=preset, applies=false, gameRead=false}; " +
        "detail.lodDistance={value=8, source=preset, applies=false, gameRead=false}; " +
        "detail.cellLods={value=false, source=preset, applies=false, gameRead=false}; " +
        "detail.groundDetail={value=8, source=preset, applies=false, gameRead=false}";

    /// <summary>
    ///     The fields are detail.mode, detail.preset, detail.changedRows, detail.mergedModels, then the host's
    ///     detail.renderDistanceUnits, memory.decodedCacheBytes and memory.uploadRingBytes (design PERF-SECTION 6),
    ///     then the View rows' detail.drawDistance, detail.lodDistance and detail.cellLods (design PERF-P3B 4.2, T33),
    ///     in that order, and FieldNames lists the same. Near misses: a row field before the changed rows, a renamed
    ///     field ("detail.merged_models", "detail.fullDetail", "memory.decodedCacheBudget", "detail.lodDistanceCells"),
    ///     the View fields written before the host's values (the window capture's index reads would move), and
    ///     FieldNames out of step with Fields (the window capture's nulls would then name other fields).
    /// </summary>
    [Fact]
    public void Fields_NamesAndOrderAreLiteral()
    {
        var resolved = Resolve(new ViewerDetailSettings(), DetailMode.Defaults, BethesdaGame.Fallout4);

        Assert.Equal(_fieldNames, ReceiptFields(resolved).Select(static field => field.Key).ToArray());
        Assert.Equal(_fieldNames, DetailReceipt.FieldNames.ToArray());
    }

    /// <summary>
    ///     Faithful by default on Fallout 4: mode faithful, preset faithful, no changed row, Merged models on from the
    ///     preset, applying, its game value read; the row's keys are value, source, applies, gameRead in that order.
    ///     Near misses: the mode written "defaults" (the enum member's name, withdrawn as a word), the source written
    ///     "default", and a row whose keys come in another order.
    /// </summary>
    [Fact]
    public void Fields_FaithfulOnFallout4()
    {
        var fields = ReceiptFields(Resolve(new ViewerDetailSettings(), DetailMode.Defaults, BethesdaGame.Fallout4));

        Assert.Equal("faithful", Assert.IsType<string>(fields[0].Value));
        Assert.Equal("faithful", Assert.IsType<string>(fields[1].Value));
        Assert.Empty(Assert.IsType<string[]>(fields[2].Value));
        var row = Assert.IsType<Dictionary<string, object?>>(fields[3].Value);
        Assert.Equal(["value", "source", "applies", "gameRead"], row.Keys.ToArray());
        Assert.True(Assert.IsType<bool>(row["value"]));
        Assert.Equal("preset", Assert.IsType<string>(row["source"]));
        Assert.True(Assert.IsType<bool>(row["applies"]));
        Assert.True(Assert.IsType<bool>(row["gameRead"]));
    }

    /// <summary>
    ///     A row changed from its preset (Faithful with Merged models off, saved): mode saved, preset faithful, the row
    ///     listed as changed, its source "changed". Near misses: the source written "saved" (the enum member's name), no
    ///     changed row listed, and the preset written as the mode.
    /// </summary>
    [Fact]
    public void Fields_ChangedRowIsWrittenChanged()
    {
        var settings = new ViewerDetailSettings { MergedModels = false };
        var resolved = Resolve(settings, DetailMode.Saved, BethesdaGame.Fallout4);

        Assert.Equal(
            "detail.mode=saved; detail.preset=faithful; detail.changedRows=[MergedModels]; " +
            "detail.mergedModels={value=false, source=changed, applies=true, gameRead=true}" + NoHostValues +
            UnsetViewRows,
            ReceiptLine(resolved));
        var fields = ReceiptFields(resolved);
        Assert.Equal(["MergedModels"], Assert.IsType<string[]>(fields[2].Value));
        Assert.Equal("changed", Assert.IsType<string>(Assert.IsType<Dictionary<string, object?>>(fields[3].Value)["source"]));
    }

    /// <summary>
    ///     Quality on Fallout 4: Merged models off from the preset, not a changed row, its game value still read (GameRead
    ///     does not depend on the preset). Near misses: Quality's off listed as a changed row (P1's global default as the
    ///     baseline), and gameRead false under Quality (review M2).
    /// </summary>
    [Fact]
    public void Line_QualityOnFallout4()
    {
        var resolved = Resolve(new ViewerDetailSettings(), DetailMode.Quality, BethesdaGame.Fallout4);

        Assert.Equal(
            "detail.mode=quality; detail.preset=quality; detail.changedRows=[]; " +
            "detail.mergedModels={value=false, source=preset, applies=true, gameRead=true}" + NoHostValues +
            UnsetViewRows,
            ReceiptLine(resolved));
    }

    /// <summary>
    ///     A game the row does not touch: under Quality, and with a saved change of the row, Skyrim's receipt lists no
    ///     changed row and keeps Faithful's value with applies and gameRead false, so the receipt of such a game changes
    ///     only in its mode and preset words. Near misses: a preset value on a row that does not apply (value false), and
    ///     a changed row listed for a game it does not apply to.
    /// </summary>
    [Fact]
    public void Line_RowThatDoesNotApplyKeepsFaithfulsValue()
    {
        Assert.Equal(
            "detail.mode=quality; detail.preset=quality; detail.changedRows=[]; " +
            "detail.mergedModels={value=true, source=preset, applies=false, gameRead=false}" + NoHostValues +
            UnsetViewRows,
            ReceiptLine(Resolve(new ViewerDetailSettings(), DetailMode.Quality, BethesdaGame.Skyrim)));
        Assert.Equal(
            "detail.mode=saved; detail.preset=faithful; detail.changedRows=[]; " +
            "detail.mergedModels={value=true, source=preset, applies=false, gameRead=false}" + NoHostValues +
            UnsetViewRows,
            ReceiptLine(Resolve(new ViewerDetailSettings { MergedModels = false }, DetailMode.Saved,
                BethesdaGame.Skyrim)));
    }

    /// <summary>
    ///     The words: each mode is its --detail value (Defaults is faithful), each preset its lower-case name, each source
    ///     preset or changed. No row has a DetailSource.Environment yet (a later step (Trees) may add it and its word
    ///     "environment"), so an unknown member of each enum is refused rather than written. Near misses: "defaults"
    ///     for the default mode, the enum names written as they are, and an unknown member written as a number.
    /// </summary>
    [Fact]
    public void Words_AreLiteralAndUnknownMembersAreRefused()
    {
        Assert.Equal("saved", DetailReceipt.ModeName(DetailMode.Saved));
        Assert.Equal("faithful", DetailReceipt.ModeName(DetailMode.Defaults));
        Assert.Equal("performance", DetailReceipt.ModeName(DetailMode.Performance));
        Assert.Equal("quality", DetailReceipt.ModeName(DetailMode.Quality));
        Assert.Equal("faithful", DetailReceipt.PresetName(DetailPreset.Faithful));
        Assert.Equal("performance", DetailReceipt.PresetName(DetailPreset.Performance));
        Assert.Equal("quality", DetailReceipt.PresetName(DetailPreset.Quality));
        Assert.Equal("preset", DetailReceipt.SourceName(DetailSource.Default));
        Assert.Equal("changed", DetailReceipt.SourceName(DetailSource.Saved));

        Assert.Throws<ArgumentOutOfRangeException>(() => DetailReceipt.ModeName((DetailMode)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => DetailReceipt.PresetName((DetailPreset)99));
        Assert.Throws<ArgumentOutOfRangeException>(() => DetailReceipt.SourceName((DetailSource)99));
        Assert.Throws<ArgumentNullException>(() => ReceiptFields(null!));
    }

    /// <summary>
    ///     The host's three values (review CL-5, design PERF-SECTION 6) are written as given, after the rows: a draw
    ///     distance of 81,920.5 units, a decoded-mesh budget of 512 MiB and an upload ring of 64 MiB per frame. Near
    ///     misses: a value written into another field (the two byte counts swapped), a float rounded to a whole number,
    ///     and a float written in the current culture (that one shows only under a comma-decimal culture, where it gives
    ///     "81920,5"; final verification V-TEST-3).
    /// </summary>
    [Fact]
    public void HostValues_AreWrittenAfterTheRows()
    {
        var resolved = Resolve(new ViewerDetailSettings(), DetailMode.Defaults, BethesdaGame.Fallout4);

        var fields = DetailReceipt.Fields(resolved, 81920.5f, 536870912L, 67108864L);
        Assert.Equal(81920.5f, Assert.IsType<float>(fields[4].Value));
        Assert.Equal(536870912L, Assert.IsType<long>(fields[5].Value));
        Assert.Equal(67108864L, Assert.IsType<long>(fields[6].Value));
        Assert.Equal(
            "detail.mode=faithful; detail.preset=faithful; detail.changedRows=[]; " +
            "detail.mergedModels={value=true, source=preset, applies=true, gameRead=true}; " +
            "detail.renderDistanceUnits=81920.5; memory.decodedCacheBytes=536870912; " +
            "memory.uploadRingBytes=67108864" + UnsetViewRows,
            DetailReceipt.Line(resolved, 81920.5f, 536870912L, 67108864L));
    }

    /// <summary>
    ///     T33 (design PERF-P3B 7.1): Fallout 4 under Faithful, resolved with the production table for a perspective
    ///     view (<see cref="DetailView.Perspective" />). detail.drawDistance is (best, preset, applies, read: Fallout
    ///     4's Ultra.ini value is Read), detail.lodDistance (game, preset, applies, not read: its Game value is ours)
    ///     and detail.cellLods (on, preset, not applying: the app draws no game's far models); the two distance values
    ///     are strings, the Cell LODs value a boolean, and the line prints them after the host's values. Near misses:
    ///     a <see cref="DetailValue" /> struct as a field value (the window's trace writer would throw), units in place
    ///     of the word ("250000"), the enum's name ("GameBest"), the View fields before the host's values, GameRead
    ///     true for LOD distance, and Cell LODs applying.
    /// </summary>
    [Fact]
    public void ViewFields_Fallout4FaithfulUnderPerspectiveAreWords()
    {
        var resolved = ViewerDetailResolver.Resolve(
            new ViewerDetailSettings(), DetailMode.Saved, BethesdaGame.Fallout4, NoEnvironment, DetailView.Perspective);
        var fields = ReceiptFields(resolved);

        Assert.Equal("detail.drawDistance", fields[7].Key);
        var drawDistance = Assert.IsType<Dictionary<string, object?>>(fields[7].Value);
        Assert.Equal(_rowKeys, drawDistance.Keys.ToArray());
        Assert.Equal("best", Assert.IsType<string>(drawDistance["value"]));
        Assert.Equal("preset", Assert.IsType<string>(drawDistance["source"]));
        Assert.True(Assert.IsType<bool>(drawDistance["applies"]));
        Assert.True(Assert.IsType<bool>(drawDistance["gameRead"]));

        Assert.Equal("detail.lodDistance", fields[8].Key);
        var lodDistance = Assert.IsType<Dictionary<string, object?>>(fields[8].Value);
        Assert.Equal(_rowKeys, lodDistance.Keys.ToArray());
        Assert.Equal("game", Assert.IsType<string>(lodDistance["value"]));
        Assert.Equal("preset", Assert.IsType<string>(lodDistance["source"]));
        Assert.True(Assert.IsType<bool>(lodDistance["applies"]));
        Assert.False(Assert.IsType<bool>(lodDistance["gameRead"]));

        Assert.Equal("detail.cellLods", fields[9].Key);
        var cellLods = Assert.IsType<Dictionary<string, object?>>(fields[9].Value);
        Assert.Equal(_rowKeys, cellLods.Keys.ToArray());
        Assert.True(Assert.IsType<bool>(cellLods["value"]));
        Assert.Equal("preset", Assert.IsType<string>(cellLods["source"]));
        Assert.False(Assert.IsType<bool>(cellLods["applies"]));
        Assert.False(Assert.IsType<bool>(cellLods["gameRead"]));

        Assert.Equal(
            "detail.mode=saved; detail.preset=faithful; detail.changedRows=[]; " +
            "detail.mergedModels={value=true, source=preset, applies=true, gameRead=true}" + NoHostValues +
            "; detail.drawDistance={value=best, source=preset, applies=true, gameRead=true}; " +
            "detail.lodDistance={value=game, source=preset, applies=true, gameRead=false}; " +
            "detail.cellLods={value=true, source=preset, applies=false, gameRead=false}" + GroundDetailNotApplying,
            ReceiptLine(resolved));
    }

    /// <summary>
    ///     T33: Fallout 4 under Faithful with LOD distance saved at 24 cells, perspective, production table: the row is
    ///     changed (detail.changedRows=[LodDistance]) and detail.lodDistance is (24, changed, applies, not read), its
    ///     value the string "24"; Draw distance stays Best from the preset. Near misses: the cells written "24.00" or
    ///     as units ("98304"), the source written "saved" (the enum member's name), and a changed row that is not
    ///     listed.
    /// </summary>
    [Fact]
    public void ViewFields_ChangedLodDistanceIsWrittenChanged()
    {
        var resolved = ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { LodDistance = DetailValue.Of(24f) }, DetailMode.Saved, BethesdaGame.Fallout4,
            NoEnvironment, DetailView.Perspective);
        var fields = ReceiptFields(resolved);

        Assert.Equal(_lodDistanceChangedRows, Assert.IsType<string[]>(fields[2].Value));
        var lodDistance = Assert.IsType<Dictionary<string, object?>>(fields[8].Value);
        Assert.Equal("24", Assert.IsType<string>(lodDistance["value"]));
        Assert.Equal("changed", Assert.IsType<string>(lodDistance["source"]));
        Assert.True(Assert.IsType<bool>(lodDistance["applies"]));
        Assert.False(Assert.IsType<bool>(lodDistance["gameRead"]));
        Assert.Equal(
            "detail.mode=saved; detail.preset=faithful; detail.changedRows=[LodDistance]; " +
            "detail.mergedModels={value=true, source=preset, applies=true, gameRead=true}" + NoHostValues +
            "; detail.drawDistance={value=best, source=preset, applies=true, gameRead=true}; " +
            "detail.lodDistance={value=24, source=changed, applies=true, gameRead=false}; " +
            "detail.cellLods={value=true, source=preset, applies=false, gameRead=false}" + GroundDetailNotApplying,
            ReceiptLine(resolved));
    }

    /// <summary>
    ///     Ground detail (FO76-CLIPMAP-DRAW r2 7.2, addendum C1): Fallout 76 under Quality, perspective, production
    ///     table: the last field, detail.groundDetail, is (64, preset, applies, read), its value the string "64" (the
    ///     cells, never the 16,384 texels); saved at 16 cells under Faithful it is (16, changed) and the one changed
    ///     row. Near misses: the field before detail.cellLods, a DetailValue as the field value, texels in place of
    ///     cells, gameRead false, and the changed row not listed.
    /// </summary>
    [Fact]
    public void GroundDetailField_Fallout76PerspectiveIsLastAndInCells()
    {
        var quality = ViewerDetailResolver.Resolve(
            new ViewerDetailSettings(), DetailMode.Quality, BethesdaGame.Fallout76, NoEnvironment,
            DetailView.Perspective);
        var fields = ReceiptFields(quality);
        Assert.Equal("detail.groundDetail", fields[10].Key);
        var ground = Assert.IsType<Dictionary<string, object?>>(fields[10].Value);
        Assert.Equal(_rowKeys, ground.Keys.ToArray());
        Assert.Equal("64", Assert.IsType<string>(ground["value"]));
        Assert.Equal("preset", Assert.IsType<string>(ground["source"]));
        Assert.True(Assert.IsType<bool>(ground["applies"]));
        Assert.True(Assert.IsType<bool>(ground["gameRead"]));
        Assert.EndsWith(
            "; detail.groundDetail={value=64, source=preset, applies=true, gameRead=true}", ReceiptLine(quality),
            StringComparison.Ordinal);

        var sixteen = ViewerDetailResolver.Resolve(
            new ViewerDetailSettings { GroundDetail = DetailValue.Of(16f) }, DetailMode.Saved, BethesdaGame.Fallout76,
            NoEnvironment, DetailView.Perspective);
        Assert.Equal(_groundDetailChangedRows, Assert.IsType<string[]>(ReceiptFields(sixteen)[2].Value));
        Assert.EndsWith(
            "; detail.groundDetail={value=16, source=changed, applies=true, gameRead=true}", ReceiptLine(sixteen),
            StringComparison.Ordinal);
    }

    /// <summary>Resolves against the mechanism tests' table, so the owner's values never move the receipt's literals.</summary>
    private static ResolvedViewerDetail Resolve(ViewerDetailSettings settings, DetailMode mode, BethesdaGame game)
    {
        return ViewerDetailResolver.Resolve(settings, mode, game, NoEnvironment, ViewerDetailPresetsTests.TestTable);
    }

    /// <summary>The receipt's fields as the command line writes them (no host value).</summary>
    private static IReadOnlyList<KeyValuePair<string, object?>> ReceiptFields(ResolvedViewerDetail resolved)
    {
        return DetailReceipt.Fields(resolved, renderDistanceUnits: null, decodedCacheBytes: null, uploadRingBytes: null);
    }

    /// <summary>The receipt line as the command line prints it (no host value).</summary>
    private static string ReceiptLine(ResolvedViewerDetail resolved)
    {
        return DetailReceipt.Line(resolved, renderDistanceUnits: null, decodedCacheBytes: null, uploadRingBytes: null);
    }
}
