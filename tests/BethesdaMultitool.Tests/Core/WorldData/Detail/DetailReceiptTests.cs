using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData.Detail;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Detail;

/// <summary>
///     The detail receipt (design PERF-SECTION 6, PERF-PRESETS 4 and 8), step P2: the field names, their order and the
///     value words that render world prints and the window capture records, written by one function. Every expected
///     value is a literal written from the design, never read back from the code under test: the receipt is a format
///     other tools compare, so a rename or a reorder must fail here.
/// </summary>
public sealed class DetailReceiptTests
{
    private static readonly Func<string, string?> NoEnvironment = static _ => null;

    /// <summary>The command line's three host values: none recorded (PACKAGE.md section 7).</summary>
    private const string NoHostValues =
        "; detail.renderDistanceUnits=null; memory.decodedCacheBytes=null; memory.uploadRingBytes=null";

    /// <summary>
    ///     The fields are detail.mode, detail.preset, detail.changedRows, detail.mergedModels, then the host's
    ///     detail.renderDistanceUnits, memory.decodedCacheBytes and memory.uploadRingBytes (design PERF-SECTION 6), in
    ///     that order, and FieldNames lists the same. Near misses: a row field before the changed rows, a renamed field
    ///     ("detail.merged_models", "detail.fullDetail", "memory.decodedCacheBudget"), and FieldNames out of step with
    ///     Fields (the window capture's nulls would then name other fields).
    /// </summary>
    [Fact]
    public void Fields_NamesAndOrderAreLiteral()
    {
        string[] expected =
        [
            "detail.mode", "detail.preset", "detail.changedRows", "detail.mergedModels", "detail.renderDistanceUnits",
            "memory.decodedCacheBytes", "memory.uploadRingBytes"
        ];
        var resolved = Resolve(new ViewerDetailSettings(), DetailMode.Defaults, BethesdaGame.Fallout4);

        Assert.Equal(expected, ReceiptFields(resolved).Select(static field => field.Key).ToArray());
        Assert.Equal(expected, DetailReceipt.FieldNames.ToArray());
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
            "detail.mergedModels={value=false, source=changed, applies=true, gameRead=true}" + NoHostValues,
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
            "detail.mergedModels={value=false, source=preset, applies=true, gameRead=true}" + NoHostValues,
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
            "detail.mergedModels={value=true, source=preset, applies=false, gameRead=false}" + NoHostValues,
            ReceiptLine(Resolve(new ViewerDetailSettings(), DetailMode.Quality, BethesdaGame.Skyrim)));
        Assert.Equal(
            "detail.mode=saved; detail.preset=faithful; detail.changedRows=[]; " +
            "detail.mergedModels={value=true, source=preset, applies=false, gameRead=false}" + NoHostValues,
            ReceiptLine(Resolve(new ViewerDetailSettings { MergedModels = false }, DetailMode.Saved,
                BethesdaGame.Skyrim)));
    }

    /// <summary>
    ///     The words: each mode is its --detail value (Defaults is faithful), each preset its lower-case name, each source
    ///     preset or changed. Step P2 has no DetailSource.Environment (P3 appends it and its word "environment"), so an
    ///     unknown member of each enum is refused rather than written. Near misses: "defaults" for the default mode, the
    ///     enum names written as they are, and an unknown member written as a number.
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
            "memory.uploadRingBytes=67108864",
            DetailReceipt.Line(resolved, 81920.5f, 536870912L, 67108864L));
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
