using System.Globalization;
using BethesdaMultitool.Core.WorldData.Detail;
using Slfx77.Multitool.Core.Settings;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Detail;

/// <summary>
///     The Performance settings file (design PERF-SECTION 3.2), step P1: the Merged models key in a temporary
///     <c>workflows.json</c>, read back through a second, independent <see cref="WorkflowSettingsStore" />. The key name
///     and the stored value are written here as literals: they are persisted forever, so a rename must fail a test.
///     Step P2 (design PERF-PRESETS 2 and 8): the preset key, rows encoded against the active preset, the preset pick
///     that writes every key and the row save that writes only the keys that changed. Step P3a (design PERF-P3A 4.7, 6
///     and 7.1): the three View keys after the Merged models key, their words and numbers (T28), P2's files (T29) and
///     the values a save refuses (T30c).
/// </summary>
public sealed class ViewerDetailSettingsStoreTests : IDisposable
{
    private const string MergedModelsKey = "Viewer.Detail.MergedModels";
    private const string PresetKey = "Viewer.Detail.Preset";
    private const string DrawDistanceKey = "Viewer.Detail.DrawDistance";
    private const string LodDistanceKey = "Viewer.Detail.LodDistance";
    private const string CellLodsKey = "Viewer.Detail.CellLods";
    private const string GroundDetailKey = "Viewer.Detail.GroundDetail";
    private const string ForeignKey = "Browser.Assets.Images.ViewMode";

    /// <summary>
    ///     A later build's table (T7): Performance turns Merged models off. Its View and Ground detail columns are the
    ///     production table's (design PERF-P3A 7.2): it models a later build that changes Merged models only.
    /// </summary>
    private static readonly ViewerDetailPresetTable LaterTable = new()
    {
        MergedModels = (Faithful: true, Performance: false, Quality: false),
        MergedModelsGameRead = true,
        DrawDistance = (Faithful: DetailValue.Best, Performance: DetailValue.Low, Quality: DetailValue.Best),
        LodDistance = (Faithful: DetailValue.Game, Performance: DetailValue.Game, Quality: DetailValue.Never),
        CellLods = (Faithful: true, Performance: true, Quality: false),
        GroundDetail = (Faithful: DetailValue.Game, Performance: DetailValue.Game, Quality: DetailValue.Of(64f))
    };

    /// <summary>The mechanism tests' table (<see cref="ViewerDetailPresetsTests.TestTable" />): never the owner's values.</summary>
    private static readonly ViewerDetailPresetTable TestTable = ViewerDetailPresetsTests.TestTable;

    private static readonly string[] _drawDistanceChangedRows = ["DrawDistance"];
    private static readonly string[] _lodDistanceChangedRows = ["LodDistance"];
    private static readonly string[] _cellLodsChangedRows = ["CellLods"];
    private static readonly string[] _mergedModelsChangedRows = ["MergedModels"];
    private static readonly string[] _outOfRangeWarnings =
    [
        "[Performance] Viewer.Detail.DrawDistance = '1000' is outside 1 to 200 cells; 200 applies",
        "[Performance] Viewer.Detail.LodDistance = '0.5' is outside 1 to 200 cells; 1 applies"
    ];

    /// <summary>The warnings of <see cref="GroundDetailNumbers_AreOnlyTheFourCellCounts" />, in order.</summary>
    private static readonly string[] _groundDetailWarnings =
    [
        "[Performance] Viewer.Detail.GroundDetail = '12' is not 'game' or 8, 16, 32 or 64 cells; the default 'game' " +
        "applies",
        "[Performance] Viewer.Detail.GroundDetail = '12' is not 'game' or 8, 16, 32 or 64 cells; the default '64' " +
        "applies",
        "[Performance] Viewer.Detail.GroundDetail = 'never' is not 'game' or 8, 16, 32 or 64 cells; the default " +
        "'game' applies",
        "[Performance] Viewer.Detail.GroundDetail = '1000' is outside 8 to 64 cells; 64 applies",
        "[Performance] Viewer.Detail.GroundDetail = '4' is outside 8 to 64 cells; 8 applies"
    ];

    /// <summary>Faithful with Ground detail at 64 cells, encoded: every key but the last null.</summary>
    private static readonly KeyValuePair<string, string?>[] _groundDetailSixtyFourEncoding =
    [
        Entry(PresetKey, null),
        Entry(MergedModelsKey, null),
        Entry(DrawDistanceKey, null),
        Entry(LodDistanceKey, null),
        Entry(CellLodsKey, null),
        Entry(GroundDetailKey, "64")
    ];

    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), "bmt-viewer-detail-" + Guid.NewGuid().ToString("N"));

    private readonly List<string> _warnings = [];

    private string StoragePath => Path.Combine(_directory, "workflows.json");

    /// <summary>Deletes only this test instance's temporary directory.</summary>
    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, true);
        }
    }

    /// <summary>
    ///     Saving Merged models off writes exactly the value "off" under the key, and a new store reads it back as off.
    ///     Catches a renamed key, a stored "false" or "0", and a reader that does not read what the writer wrote.
    /// </summary>
    [Fact]
    public async Task MergedModelsOff_RoundTrips()
    {
        var store = CreateStore();
        Assert.True(await store.SaveAsync(new ViewerDetailSettings { MergedModels = false }));

        Assert.Equal("off", RawValues()[MergedModelsKey]);
        var reopened = CreateStore();
        var loaded = await reopened.LoadAsync();
        Assert.False(loaded.MergedModels);
        Assert.False(reopened.Current.MergedModels);
        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     Saving the default (on) removes the key instead of writing "on". Catches a store that writes every value,
    ///     which would pin users to today's default if it ever changes.
    /// </summary>
    [Fact]
    public async Task DefaultValue_RemovesItsKey()
    {
        new WorkflowSettingsStore(StoragePath).Set(MergedModelsKey, "off");
        var store = CreateStore();
        Assert.True(await store.SaveAsync(new ViewerDetailSettings { MergedModels = true }));

        Assert.False(RawValues().ContainsKey(MergedModelsKey));
        Assert.True((await CreateStore().LoadAsync()).MergedModels);
    }

    /// <summary>
    ///     No file at all, and a file without the key, both read as on with no log line. Catches a reader that treats
    ///     an absent key as off, or that warns about a key nobody saved.
    /// </summary>
    [Fact]
    public async Task AbsentValue_GivesTheDefaultSilently()
    {
        Assert.True((await CreateStore().LoadAsync()).MergedModels);
        new WorkflowSettingsStore(StoragePath).Set(ForeignKey, "Details");
        Assert.True((await CreateStore().LoadAsync()).MergedModels);
        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     An unknown value reads as the default (on) and logs one line naming the key, once however often the load is
    ///     asked for (the card and every pipeline build ask through Ready). Catches a reader that takes anything but "on"
    ///     as off, the silent fallback Shared's BrowserViewSettings uses, and a load that reads the file (and logs) again
    ///     on each call.
    /// </summary>
    [Fact]
    public async Task UnknownValue_GivesTheDefaultAndLogsOnce()
    {
        new WorkflowSettingsStore(StoragePath).Set(MergedModelsKey, "sometimes");
        var store = CreateStore();

        var load = store.LoadAsync();
        Assert.True((await load).MergedModels);
        Assert.Same(load, store.LoadAsync());
        Assert.Same(load, store.Ready);
        Assert.True((await store.Ready).MergedModels);
        Assert.True((await store.LoadAsync()).MergedModels);
        var warning = Assert.Single(_warnings);
        Assert.Contains(MergedModelsKey, warning, StringComparison.Ordinal);
        Assert.Contains("sometimes", warning, StringComparison.Ordinal);
    }

    /// <summary>
    ///     "on" is read as on without a warning, although P1 never writes it (a file written by a build whose default
    ///     differs stays meaningful). Catches a reader that knows only the one value it writes.
    /// </summary>
    [Fact]
    public async Task ExplicitOn_IsReadWithoutWarning()
    {
        new WorkflowSettingsStore(StoragePath).Set(MergedModelsKey, "on");

        Assert.True((await CreateStore().LoadAsync()).MergedModels);
        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     A write keeps a key another part of the app owns in the same file (Explore > Assets' view mode), both when
    ///     setting and when removing the Performance key. Catches a store that publishes its own snapshot of the file.
    /// </summary>
    [Fact]
    public async Task Writes_KeepForeignKeys()
    {
        new WorkflowSettingsStore(StoragePath).Set(ForeignKey, "Details");
        var store = CreateStore();

        Assert.True(await store.SaveAsync(new ViewerDetailSettings { MergedModels = false }));
        Assert.Equal("Details", RawValues()[ForeignKey]);
        Assert.True(await store.SaveAsync(new ViewerDetailSettings()));
        var values = RawValues();
        Assert.Equal("Details", values[ForeignKey]);
        Assert.False(values.ContainsKey(MergedModelsKey));
    }

    /// <summary>
    ///     T14 (design PERF-PRESETS 8; replaces P1's Defaults_RemovesEveryKeyIncludingAnUnknownValue, whose subject, the
    ///     Defaults button, is withdrawn): picking Faithful removes the row key even when it holds a value the store does
    ///     not know, which reads as Faithful's, and writes no preset key. Catches a preset pick that writes only the keys
    ///     whose encoding changed, which would leave the unknown value in the file forever.
    /// </summary>
    [Fact]
    public async Task SelectPreset_RemovesEveryKeyIncludingAnUnknownValue()
    {
        new WorkflowSettingsStore(StoragePath).Set(MergedModelsKey, "sometimes");
        var store = CreateStore();
        await store.LoadAsync();

        Assert.True(await store.SelectPresetAsync(DetailPreset.Faithful));
        var values = RawValues();
        Assert.False(values.ContainsKey(MergedModelsKey));
        Assert.False(values.ContainsKey(PresetKey));
    }

    /// <summary>
    ///     A file that is not valid JSON loads as the defaults with one log line and a completed, not faulted, load.
    ///     Catches a load that faults <see cref="ViewerDetailSettingsStore.Ready" /> (the 3D view would never build).
    /// </summary>
    [Fact]
    public async Task InvalidFile_LoadsTheDefaultsAndLogs()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(StoragePath, "{ not json", TestContext.Current.CancellationToken);
        var store = CreateStore();

        var loaded = await store.Ready;
        Assert.True(loaded.MergedModels);
        Assert.Single(_warnings);
    }

    /// <summary>
    ///     Changed is raised once, with the stored settings, by a write that changes the file, and not by a second write
    ///     of the same values. Catches an event raised for every save (each would reload the 3D view) or never raised.
    /// </summary>
    [Fact]
    public async Task Changed_IsRaisedOnlyWhenTheStoredSettingsChange()
    {
        var store = CreateStore();
        await store.LoadAsync();
        var raised = new List<ViewerDetailSettings>();
        store.Changed += (_, settings) => raised.Add(settings);

        Assert.True(await store.SaveAsync(new ViewerDetailSettings { MergedModels = false }));
        Assert.True(await store.SaveAsync(new ViewerDetailSettings { MergedModels = false }));

        var only = Assert.Single(raised);
        Assert.False(only.MergedModels);
    }

    /// <summary>
    ///     A save asked for before any load wins over the file's value (off) in the load's result and in
    ///     <see cref="ViewerDetailSettingsStore.Current" />, and raises Changed exactly once, with on: the write runs
    ///     after the load has recorded off as stored. Then sixteen alternating saves asked for without awaiting land in
    ///     order: each raises Changed with its own value, in the order asked, and the last (on) is what the file says (no
    ///     key). Catches a load that overwrites a pending request, deterministically. A write not chained after the load
    ///     is caught only probabilistically: it fails the first half only when it compares before the load records off
    ///     (then it finds the stored on of a fresh store and raises nothing). The second half catches writes not chained
    ///     after each other only probabilistically too: racing writes that happen to finish in call order pass it.
    /// </summary>
    [Fact]
    public async Task SaveBeforeTheLoad_WinsAndWritesLandInOrder()
    {
        new WorkflowSettingsStore(StoragePath).Set(MergedModelsKey, "off");
        var store = CreateStore();
        var raised = new List<bool>();
        store.Changed += (_, settings) =>
        {
            lock (raised)
            {
                raised.Add(settings.MergedModels);
            }
        };

        var early = store.SaveAsync(new ViewerDetailSettings { MergedModels = true });
        Assert.True((await store.Ready).MergedModels);
        Assert.True(await early);
        Assert.True(store.Current.MergedModels);
        Assert.False(RawValues().ContainsKey(MergedModelsKey));
        Assert.True(Assert.Single(raised));

        const int saveCount = 16;
        var saves = new List<Task<bool>>();
        for (var index = 0; index < saveCount; index++)
        {
            saves.Add(store.SaveAsync(new ViewerDetailSettings { MergedModels = index % 2 == 1 }));
        }

        Assert.DoesNotContain(false, await Task.WhenAll(saves));
        Assert.True(store.Current.MergedModels);
        Assert.False(RawValues().ContainsKey(MergedModelsKey));
        var expected = new List<bool> { true };
        expected.AddRange(Enumerable.Range(0, saveCount).Select(static index => index % 2 == 1));
        Assert.Equal(expected, raised);
    }

    /// <summary>
    ///     A DIRECTORY named workflows.json makes Shared's Load and Set throw (opening it as a file is refused; only a
    ///     missing file or folder reads as absent). The load completes with the defaults and one log line; a save returns
    ///     false, not a faulted task, logs one more line, raises no Changed, puts Current back to the stored value (on)
    ///     and raises Restored once, with on. Once the directory is gone, the next save is written ("off"), raises
    ///     Changed and becomes Current.
    ///     Catches a write with no try (a faulted task), a chain that stops after one failure (every later save faults or
    ///     never writes), Changed raised for a write that did not land, an unsaved request left in Current (a later
    ///     pipeline build would draw it while the card says it was not saved), and a restore no view is told about (a
    ///     build between the save and the failure keeps drawing the unsaved value).
    /// </summary>
    [Fact]
    public async Task FailedWrite_ReturnsFalseRestoresCurrentAndLaterWritesStillLand()
    {
        Directory.CreateDirectory(StoragePath);
        var store = CreateStore();
        var raised = new List<ViewerDetailSettings>();
        var restored = new List<ViewerDetailSettings>();
        store.Changed += (_, settings) => raised.Add(settings);
        store.Restored += (_, settings) => restored.Add(settings);

        Assert.True((await store.Ready).MergedModels);
        Assert.Single(_warnings);

        var failed = store.SaveAsync(new ViewerDetailSettings { MergedModels = false });
        Assert.False(await failed);
        Assert.False(failed.IsFaulted);
        Assert.Equal(2, _warnings.Count);
        Assert.Empty(raised);
        Assert.True(store.Current.MergedModels);
        Assert.True(Assert.Single(restored).MergedModels);

        Directory.Delete(StoragePath);
        Assert.True(await store.SaveAsync(new ViewerDetailSettings { MergedModels = false }));
        Assert.Equal("off", RawValues()[MergedModelsKey]);
        Assert.False(store.Current.MergedModels);
        Assert.False(Assert.Single(raised).MergedModels);
        Assert.Single(restored);
        Assert.Equal(2, _warnings.Count);
    }

    /// <summary>
    ///     A Changed subscriber that throws is logged; the write still returns true, a second subscriber still receives
    ///     the settings, and a later save is still written. Catches the exception escaping into the save task, which
    ///     would fault it and every save chained after it.
    /// </summary>
    [Fact]
    public async Task ThrowingSubscriber_IsLoggedAndLaterWritesStillLand()
    {
        var store = CreateStore();
        await store.LoadAsync();
        var raised = new List<ViewerDetailSettings>();
        store.Changed += (_, _) => throw new InvalidOperationException("subscriber failure");
        store.Changed += (_, settings) => raised.Add(settings);

        Assert.True(await store.SaveAsync(new ViewerDetailSettings { MergedModels = false }));
        Assert.Contains("subscriber failure", Assert.Single(_warnings), StringComparison.Ordinal);
        Assert.False(Assert.Single(raised).MergedModels);

        Assert.True(await store.SaveAsync(new ViewerDetailSettings()));
        Assert.False(RawValues().ContainsKey(MergedModelsKey));
        Assert.Equal(2, raised.Count);
        Assert.Equal(2, _warnings.Count);
    }

    /// <summary>
    ///     T7 (design PERF-PRESETS 8): a later build whose Performance preset turns Merged models off. A file holding only
    ///     the preset follows the new contents (off). A file that also holds the old explicit "off" reads off with no
    ///     changed row, and encodes the row as absent (a preset pick removes the stale key; a row save of another row
    ///     leaves it). Catches a model that stored every row on a preset pick (the first file would read on, frozen at
    ///     the old contents) and an encoding against P1's global default ("off" written back).
    /// </summary>
    [Fact]
    public void LaterPresetContents_AreFollowed()
    {
        var presetOnly = ViewerDetailSettingsStore.Parse(
            new Dictionary<string, string>(StringComparer.Ordinal) { [PresetKey] = "performance" }, _warnings.Add,
            LaterTable);
        Assert.Equal(DetailPreset.Performance, presetOnly.Preset);
        Assert.False(presetOnly.MergedModels);

        var withStaleRow = ViewerDetailSettingsStore.Parse(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [PresetKey] = "performance", [MergedModelsKey] = "off"
            },
            _warnings.Add, LaterTable);
        Assert.Equal(DetailPreset.Performance, withStaleRow.Preset);
        Assert.False(withStaleRow.MergedModels);
        Assert.Empty(ViewerDetailPresets.ChangedRows(withStaleRow, LaterTable));
        Assert.Equal(
            new[]
            {
                Entry(PresetKey, "performance"), Entry(MergedModelsKey, null), Entry(DrawDistanceKey, null),
                Entry(LodDistanceKey, null), Entry(CellLodsKey, null),
                Entry(GroundDetailKey, null)
            },
            ViewerDetailSettingsStore.Encode(withStaleRow, LaterTable));
        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     T8: encoding against the active preset, preset key first. Quality alone: "quality" and no row key. Quality with
    ///     Merged models on: "quality" and "on". Faithful with Merged models off: no preset key and "off" (P1's bytes).
    ///     Catches P1's encoding of Quality (MergedModels "off"), a preset key written for Faithful, and "on" never
    ///     written.
    /// </summary>
    [Fact]
    public void Encode_IsAgainstTheActivePreset()
    {
        Assert.Equal(
            new[]
            {
                Entry(PresetKey, "quality"), Entry(MergedModelsKey, null), Entry(DrawDistanceKey, null),
                Entry(LodDistanceKey, null), Entry(CellLodsKey, null),
                Entry(GroundDetailKey, null)
            },
            ViewerDetailSettingsStore.Encode(Preset(DetailPreset.Quality), TestTable));
        Assert.Equal(
            new[]
            {
                Entry(PresetKey, "quality"), Entry(MergedModelsKey, "on"), Entry(DrawDistanceKey, null),
                Entry(LodDistanceKey, null), Entry(CellLodsKey, null),
                Entry(GroundDetailKey, null)
            },
            ViewerDetailSettingsStore.Encode(Preset(DetailPreset.Quality) with { MergedModels = true }, TestTable));
        Assert.Equal(
            new[]
            {
                Entry(PresetKey, null), Entry(MergedModelsKey, "off"), Entry(DrawDistanceKey, null),
                Entry(LodDistanceKey, null), Entry(CellLodsKey, null),
                Entry(GroundDetailKey, null)
            },
            ViewerDetailSettingsStore.Encode(Preset(DetailPreset.Faithful) with { MergedModels = false }, TestTable));
        Assert.Equal(
            new[]
            {
                Entry(PresetKey, "performance"), Entry(MergedModelsKey, null), Entry(DrawDistanceKey, null),
                Entry(LodDistanceKey, null), Entry(CellLodsKey, null),
                Entry(GroundDetailKey, null)
            },
            ViewerDetailSettingsStore.Encode(Preset(DetailPreset.Performance), TestTable));
    }

    /// <summary>
    ///     T9: P1's files read the same. "off" alone is Faithful with one changed row; an empty snapshot is Faithful, on.
    ///     And a row save under Faithful writes exactly P1's one key and value, no preset key. Catches a reader that
    ///     takes a missing preset key for another preset, and a writer that adds "faithful" to every file.
    /// </summary>
    [Fact]
    public async Task P1Files_ReadAndWriteTheSame()
    {
        var p1 = ViewerDetailSettingsStore.Parse(
            new Dictionary<string, string>(StringComparer.Ordinal) { [MergedModelsKey] = "off" }, _warnings.Add);
        Assert.Equal(DetailPreset.Faithful, p1.Preset);
        Assert.False(p1.MergedModels);
        Assert.Equal(new[] { "MergedModels" }, ViewerDetailPresets.ChangedRows(p1));

        var empty = ViewerDetailSettingsStore.Parse(
            new Dictionary<string, string>(StringComparer.Ordinal), _warnings.Add);
        Assert.Equal(DetailPreset.Faithful, empty.Preset);
        Assert.True(empty.MergedModels);
        Assert.Empty(_warnings);

        var store = CreateStore();
        Assert.True(await store.SaveAsync(new ViewerDetailSettings { MergedModels = false }));
        var (key, value) = Assert.Single(RawValues());
        Assert.Equal(MergedModelsKey, key);
        Assert.Equal("off", value);
    }

    /// <summary>
    ///     T10: the preset key's values. "quality" and "performance" read their preset silently, "faithful" reads Faithful
    ///     silently, and "fast" reads Faithful with exactly one warning, the design's literal line. Catches a reader that
    ///     warns about "faithful" (never written, but valid), one that takes an unknown value for another preset, and a
    ///     changed warning text.
    /// </summary>
    [Fact]
    public void PresetKeyValues_AreReadOrWarnedOnce()
    {
        Assert.Equal(DetailPreset.Quality, ParsePreset("quality"));
        Assert.Equal(DetailPreset.Performance, ParsePreset("performance"));
        Assert.Equal(DetailPreset.Faithful, ParsePreset("faithful"));
        Assert.Empty(_warnings);

        Assert.Equal(DetailPreset.Faithful, ParsePreset("fast"));
        Assert.Equal(
            "[Performance] Viewer.Detail.Preset = 'fast' is not 'faithful', 'performance' or 'quality'; Faithful applies",
            Assert.Single(_warnings));
    }

    /// <summary>
    ///     A stored row value is laid over the stored preset: "on" under Quality reads on, a changed row. Catches a parser
    ///     that lays the rows over Faithful whatever the preset key says (it would read no change).
    /// </summary>
    [Fact]
    public void StoredRow_IsLaidOverTheStoredPreset()
    {
        var parsed = ViewerDetailSettingsStore.Parse(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [PresetKey] = "quality", [MergedModelsKey] = "on"
            },
            _warnings.Add, TestTable);

        Assert.Equal(DetailPreset.Quality, parsed.Preset);
        Assert.True(parsed.MergedModels);
        Assert.Equal(new[] { "MergedModels" }, ViewerDetailPresets.ChangedRows(parsed, TestTable));
        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     T11 (P1's obligation B4): an unknown preset value survives a row save. The file holds Preset "fast"; the load
    ///     gives Faithful (one warning); saving Merged models off writes "off" and leaves "fast". Catches a row save that
    ///     writes every key (it would remove the preset key).
    /// </summary>
    [Fact]
    public async Task RowSave_KeepsAnUnknownPresetValue()
    {
        new WorkflowSettingsStore(StoragePath).Set(PresetKey, "fast");
        var store = CreateStore();
        await store.LoadAsync();

        Assert.True(await store.SaveAsync(store.Current with { MergedModels = false }));
        var values = RawValues();
        Assert.Equal("fast", values[PresetKey]);
        Assert.Equal("off", values[MergedModelsKey]);
        Assert.Single(_warnings);
    }

    /// <summary>
    ///     T12: a preset pick writes every key. The file holds Quality with Merged models on and a foreign key; picking
    ///     Performance makes its settings Current at once, then the file holds "performance", no row key, and the foreign
    ///     key. Catches a pick that stores the preset's row values (MergedModels "on" kept or written), a pick that keeps
    ///     the old row key because its parsed value equals Performance's, and a write that drops another owner's key.
    /// </summary>
    [Fact]
    public async Task SelectPreset_WritesThePresetAndRemovesEveryRowKey()
    {
        var seed = new WorkflowSettingsStore(StoragePath);
        seed.Set(PresetKey, "quality");
        seed.Set(MergedModelsKey, "on");
        seed.Set(ForeignKey, "Details");
        var store = CreateStore();
        await store.LoadAsync();

        var pick = store.SelectPresetAsync(DetailPreset.Performance);
        Assert.Equal(DetailPreset.Performance, store.Current.Preset);
        Assert.Equal(ViewerDetailPresetsTests.OwnerTable.MergedModels.Performance, store.Current.MergedModels);
        Assert.True(await pick);

        var values = RawValues();
        Assert.Equal("performance", values[PresetKey]);
        Assert.False(values.ContainsKey(MergedModelsKey));
        Assert.Equal("Details", values[ForeignKey]);
        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     T15: a row revert keeps another key's unknown value. The file holds Preset "fast" and Merged models "off"; the
    ///     load gives Faithful with one changed row; turning Merged models back on removes its key and leaves "fast".
    ///     Catches the rejected rule "a save with no changed row writes every key" (review S1), which removes "fast".
    /// </summary>
    [Fact]
    public async Task RowRevert_KeepsAnUnknownPresetValue()
    {
        var seed = new WorkflowSettingsStore(StoragePath);
        seed.Set(PresetKey, "fast");
        seed.Set(MergedModelsKey, "off");
        var store = CreateStore();
        var loaded = await store.LoadAsync();
        Assert.Equal(DetailPreset.Faithful, loaded.Preset);
        Assert.False(loaded.MergedModels);

        Assert.True(await store.SaveAsync(store.Current with { MergedModels = true }));
        var values = RawValues();
        Assert.False(values.ContainsKey(MergedModelsKey));
        Assert.Equal("fast", values[PresetKey]);
    }

    /// <summary>
    ///     A row save compares with what the PREVIOUS queued write left, not with the settings stored when it was asked
    ///     for: two saves queued without awaiting, off then on, leave no key (the second removes the "off" the first
    ///     wrote). Catches a comparison taken when SaveAsync is called: both saves would then compare with the loaded on,
    ///     the second would find nothing to write and "off" would stay in the file while Current says on. That near miss
    ///     escapes only if the first write finishes before the second call returns.
    /// </summary>
    [Fact]
    public async Task QueuedRowSaves_CompareWithThePreviousWrite()
    {
        var store = CreateStore();
        await store.LoadAsync();

        var first = store.SaveAsync(new ViewerDetailSettings { MergedModels = false });
        var second = store.SaveAsync(new ViewerDetailSettings { MergedModels = true });

        Assert.DoesNotContain(false, await Task.WhenAll(first, second));
        Assert.False(RawValues().ContainsKey(MergedModelsKey));
        Assert.True((await CreateStore().LoadAsync()).MergedModels);
    }

    /// <summary>
    ///     A preset outside the enum is refused by both calls before anything is queued, and Current keeps its value.
    ///     Catches a store that writes or makes Current a preset no reader knows.
    /// </summary>
    [Fact]
    public async Task UnknownPreset_IsRefusedByBothCalls()
    {
        var store = CreateStore();
        await store.LoadAsync();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            store.SaveAsync(new ViewerDetailSettings { Preset = (DetailPreset)99 }));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => store.SelectPresetAsync((DetailPreset)99));
        Assert.Equal(new ViewerDetailSettings(), store.Current);
        Assert.False(File.Exists(StoragePath));
    }

    /// <summary>
    ///     Review STORE-3: a row save whose preset differs from the stored one writes the preset key too. From no file,
    ///     saving Quality with Merged models on stores "quality" and reads back as exactly what was saved; saving the
    ///     defaults then removes every key. Catches a row save that never writes or removes the preset key (a loop over
    ///     the row keys only, or an encoding against the stored preset): the file would hold no "quality" and read back
    ///     as Faithful, and the revert would leave "quality". The row key's own bytes are T8's subject; they are not
    ///     asserted here, so the owner's Quality value can change without touching this test. Step P3a (design PERF-P3A
    ///     7.2): the saved record is Quality's own settings with Merged models changed, so its View rows equal
    ///     Quality's and no View key is written. Catches a View key written for a value equal to the preset's.
    /// </summary>
    [Fact]
    public async Task RowSave_UnderAnotherPreset_WritesThePresetKey()
    {
        var store = CreateStore();
        await store.LoadAsync();

        Assert.True(await store.SaveAsync(
            ViewerDetailPresets.Settings(DetailPreset.Quality) with { MergedModels = true }));
        Assert.Equal("quality", RawValues()[PresetKey]);
        Assert.DoesNotContain(RawValues().Keys,
            static key => key is DrawDistanceKey or LodDistanceKey or CellLodsKey or GroundDetailKey);
        Assert.Equal(
            ViewerDetailPresets.Settings(DetailPreset.Quality) with { MergedModels = true },
            await CreateStore().LoadAsync());

        Assert.True(await store.SaveAsync(new ViewerDetailSettings()));
        Assert.Empty(RawValues());
        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     Review STORE-3: an unknown row value under Quality reads as Quality's value (off in this test's table), and the
    ///     warning names that default. Catches a parser that falls back to Faithful's value (on) whatever the stored
    ///     preset. The table is the test's own, so the owner's Quality value can change without touching this test.
    /// </summary>
    [Fact]
    public void UnknownRowValue_UnderQuality_GivesQualitysValue()
    {
        var table = new ViewerDetailPresetTable
        {
            MergedModels = (Faithful: true, Performance: true, Quality: false),
            MergedModelsGameRead = true,
            DrawDistance =
                (Faithful: DetailValue.Of(30f), Performance: DetailValue.Of(10f), Quality: DetailValue.Of(50f)),
            LodDistance = (Faithful: DetailValue.Of(8f), Performance: DetailValue.Never, Quality: DetailValue.Of(12f)),
            CellLods = (Faithful: false, Performance: true, Quality: false),
            GroundDetail = (Faithful: DetailValue.Of(8f), Performance: DetailValue.Of(16f), Quality: DetailValue.Of(32f))
        };
        var parsed = ViewerDetailSettingsStore.Parse(
            new Dictionary<string, string>(StringComparer.Ordinal)
            {
                [PresetKey] = "quality", [MergedModelsKey] = "sometimes"
            },
            _warnings.Add, table);

        Assert.Equal(DetailPreset.Quality, parsed.Preset);
        Assert.False(parsed.MergedModels);
        Assert.Equal(
            "[Performance] Viewer.Detail.MergedModels = 'sometimes' is not 'on' or 'off'; the default 'off' applies",
            Assert.Single(_warnings));
    }

    /// <summary>
    ///     Review STORE-2, a write that fails partway: the file holds Merged models "off" (Faithful, off); picking Quality
    ///     writes "quality" and then the row key's write fails. The store reads the file back: Current and Restored are
    ///     Quality with Merged models off, what the file now holds. Turning Merged models on then keeps "quality", and a
    ///     new store reads Quality, on. Catches a failed write that restores the settings from before
    ///     the pick (Current Faithful, off; the card's next on would encode as Faithful and remove only the row key,
    ///     leaving "quality" alone, which reads as Quality, off).
    /// </summary>
    [Fact]
    public async Task PartialWrite_ReadsTheFileBack()
    {
        new WorkflowSettingsStore(StoragePath).Set(MergedModelsKey, "off");
        var file = new WorkflowSettingsStore(StoragePath);
        var failRowKey = true;
        var store = new ViewerDetailSettingsStore(file, _warnings.Add, (key, value) =>
        {
            if (failRowKey && key == MergedModelsKey)
            {
                throw new IOException("row key refused");
            }

            file.Set(key, value);
        });
        var restored = new List<ViewerDetailSettings>();
        store.Restored += (_, settings) => restored.Add(settings);
        await store.LoadAsync();

        Assert.False(await store.SelectPresetAsync(DetailPreset.Quality));
        var values = RawValues();
        Assert.Equal("quality", values[PresetKey]);
        Assert.Equal("off", values[MergedModelsKey]);
        var expected = ViewerDetailPresets.Settings(DetailPreset.Quality) with { MergedModels = false };
        Assert.Equal(expected, store.Current);
        Assert.Equal(expected, Assert.Single(restored));
        var warning = Assert.Single(_warnings);
        Assert.StartsWith("[Performance] the settings could not be saved to ", warning, StringComparison.Ordinal);
        Assert.EndsWith(": row key refused", warning, StringComparison.Ordinal);

        failRowKey = false;
        Assert.True(await store.SaveAsync(store.Current with { MergedModels = true }));
        Assert.Equal("quality", RawValues()[PresetKey]);
        Assert.Equal(
            ViewerDetailPresets.Settings(DetailPreset.Quality) with { MergedModels = true },
            await CreateStore().LoadAsync());
    }

    /// <summary>
    ///     Review STORE-2, a failed load: a DIRECTORY named workflows.json fails the load (defaults, one warning); once it
    ///     is gone, another writer leaves Quality with Merged models on. The card's off, saved over the defaults, writes
    ///     every key: the file is exactly "off" (Faithful with one change), what the app showed. Then the mark is gone: an
    ///     unknown preset value another writer adds survives the next row save. Catches a row save compared with the
    ///     defaults after a failed load (it writes only "off" and leaves "quality": Quality with nothing changed) and a
    ///     mark that a whole write never clears (the second save would remove "fast").
    /// </summary>
    [Fact]
    public async Task FailedLoad_NextSaveWritesEveryKeyOnce()
    {
        Directory.CreateDirectory(StoragePath);
        var store = CreateStore();
        Assert.Equal(new ViewerDetailSettings(), await store.LoadAsync());
        Assert.Single(_warnings);
        Directory.Delete(StoragePath);
        var other = new WorkflowSettingsStore(StoragePath);
        other.Set(PresetKey, "quality");
        other.Set(MergedModelsKey, "on");

        Assert.True(await store.SaveAsync(store.Current with { MergedModels = false }));
        var (key, value) = Assert.Single(RawValues());
        Assert.Equal(MergedModelsKey, key);
        Assert.Equal("off", value);

        other.Set(PresetKey, "fast");
        Assert.True(await store.SaveAsync(store.Current with { MergedModels = true }));
        var (laterKey, laterValue) = Assert.Single(RawValues());
        Assert.Equal(PresetKey, laterKey);
        Assert.Equal("fast", laterValue);
        Assert.Single(_warnings);
    }

    /// <summary>
    ///     T28 (design PERF-P3A 4.7): a Draw distance number is read as cells, silently, and is a changed row under
    ///     Faithful. Catches a reader that knows only the words, and a number read as game units.
    /// </summary>
    [Fact]
    public void DrawDistanceNumber_IsReadAsCells()
    {
        var parsed = ParseStored((DrawDistanceKey, "40"));

        Assert.Equal(DetailValue.Of(40f), parsed.DrawDistance);
        Assert.Equal(_drawDistanceChangedRows, ViewerDetailPresets.ChangedRows(parsed));
        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     T28: numbers are read and written in the invariant culture whatever the current culture: under de-DE "22.5"
    ///     reads as 22.5 cells and is written back as "22.5". Catches the current culture in the parse (de-DE reads the
    ///     point as a group separator, which AllowDecimalPoint refuses, so the default would apply with a warning) or
    ///     in the format ("22,5").
    /// </summary>
    [Fact]
    public void Numbers_AreInvariantUnderACommaDecimalCulture()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            var parsed = ParseStored((DrawDistanceKey, "22.5"));

            Assert.Equal(DetailValue.Of(22.5f), parsed.DrawDistance);
            Assert.Equal(Entry(DrawDistanceKey, "22.5"), ViewerDetailSettingsStore.Encode(parsed)[2]);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     T28: a word Draw distance does not take ("never", LOD distance's) reads as the preset's value, Best, with
    ///     exactly the design's warning. Catches a word read for the wrong row and a changed warning text.
    /// </summary>
    [Fact]
    public void DrawDistanceNever_GivesTheDefaultWithTheDesignsWarning()
    {
        Assert.Equal(DetailValue.Best, ParseStored((DrawDistanceKey, "never")).DrawDistance);
        Assert.Equal(
            "[Performance] Viewer.Detail.DrawDistance = 'never' is not 'low', 'best' or a number of cells from 1 to " +
            "200; the default 'best' applies",
            Assert.Single(_warnings));
    }

    /// <summary>
    ///     T28: text that is not exactly a word or a plain number reads as the preset's value, Best, with one warning
    ///     quoting it: another case, a leading space, an exponent, a sign, letters, a preset word Draw distance has no
    ///     value for (medium), NaN and an infinity, white space before or after digits, and a group separator.
    ///     Catches words compared ignoring case or trimmed (a second rule in one store), an exponent or a sign accepted
    ///     (1e3 read as 200 cells, -5 as 1), NaN or an infinity stored, a number style with AllowLeadingWhite or
    ///     AllowTrailingWhite (' 40' and '40 ' read silently as 40 cells: numbers trimmed), and one with
    ///     AllowThousands ('1,000' read as 1000 and clamped to 200 with the 'outside' warning instead of this one).
    /// </summary>
    /// <param name="stored">The stored text.</param>
    [Theory]
    [InlineData("Best")]
    [InlineData(" best")]
    [InlineData("1e3")]
    [InlineData("-5")]
    [InlineData("abc")]
    [InlineData("medium")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData(" 40")]
    [InlineData("40 ")]
    [InlineData("1,000")]
    public void DrawDistanceText_ThatIsNotAWordOrANumber_GivesTheDefault(string stored)
    {
        Assert.Equal(DetailValue.Best, ParseStored((DrawDistanceKey, stored)).DrawDistance);
        Assert.Equal(
            "[Performance] Viewer.Detail.DrawDistance = '" + stored + "' is not 'low', 'best' or a number of cells " +
            "from 1 to 200; the default 'best' applies",
            Assert.Single(_warnings));
    }

    /// <summary>
    ///     T28: a number outside 1 to 200 cells is put to the nearer end with one warning (1000 gives 200, a LOD
    ///     distance of 0.5 gives 1), and the number is rounded to two decimals BEFORE the range is checked, so 200.004 is
    ///     200 with no warning. Catches a clamp before the rounding (200.004 would warn), an out-of-range number taken
    ///     as given, and an out-of-range number read as the default.
    /// </summary>
    [Fact]
    public void NumbersOutsideTheRange_AreClampedWithOneWarning()
    {
        Assert.Equal(DetailValue.Of(200f), ParseStored((DrawDistanceKey, "1000")).DrawDistance);
        Assert.Equal(DetailValue.Of(1f), ParseStored((LodDistanceKey, "0.5")).LodDistance);
        Assert.Equal(DetailValue.Of(2f), ParseStored((LodDistanceKey, "2")).LodDistance);
        Assert.Equal(DetailValue.Of(200f), ParseStored((DrawDistanceKey, "200.004")).DrawDistance);

        Assert.Equal(
            _outOfRangeWarnings,
            _warnings);
    }

    /// <summary>
    ///     T28: a word LOD distance does not take ("best", Draw distance's) reads as the preset's value, Game, with the
    ///     design's warning naming LOD distance's words. Catches one word list for both rows.
    /// </summary>
    [Fact]
    public void LodDistanceBest_GivesTheDefaultWithTheDesignsWarning()
    {
        Assert.Equal(DetailValue.Game, ParseStored((LodDistanceKey, "best")).LodDistance);
        Assert.Equal(
            "[Performance] Viewer.Detail.LodDistance = 'best' is not 'game', 'never' or a number of cells from 1 to " +
            "200; the default 'game' applies",
            Assert.Single(_warnings));
    }

    /// <summary>
    ///     T28: a word is read whichever is the preset's value. Under Quality, "never" is Quality's own value (no
    ///     changed row, and the encoding removes the key) and "game" is a changed row. Catches a word read only when it
    ///     differs from the default, and a key written for a value equal to the preset's.
    /// </summary>
    [Fact]
    public void Words_AreReadWhicheverIsThePresetsValue()
    {
        var never = ParseStored((PresetKey, "quality"), (LodDistanceKey, "never"));
        Assert.Equal(DetailValue.Never, never.LodDistance);
        Assert.Empty(ViewerDetailPresets.ChangedRows(never));
        Assert.Equal(
            new[]
            {
                Entry(PresetKey, "quality"), Entry(MergedModelsKey, null), Entry(DrawDistanceKey, null),
                Entry(LodDistanceKey, null), Entry(CellLodsKey, null),
                Entry(GroundDetailKey, null)
            },
            ViewerDetailSettingsStore.Encode(never));

        var game = ParseStored((PresetKey, "quality"), (LodDistanceKey, "game"));
        Assert.Equal(DetailValue.Game, game.LodDistance);
        Assert.Equal(_lodDistanceChangedRows, ViewerDetailPresets.ChangedRows(game));
        Assert.Equal(Entry(LodDistanceKey, "game"), ViewerDetailSettingsStore.Encode(game)[3]);
        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     T28 (review V-2): the Draw distance words are read as their own values. Under Faithful "low" is Low, a
    ///     changed row written back "low"; under Performance "best" is Best, a changed row written back "best", and
    ///     "low" is Performance's own value (no changed row, the key removed). Catches the two words swapped when read
    ///     (a Low saved under Faithful would read back as Faithful's Best and silently stop being a changed row).
    /// </summary>
    [Fact]
    public void DrawDistanceWords_AreReadAsTheirOwnValues()
    {
        var low = ParseStored((DrawDistanceKey, "low"));
        Assert.Equal(DetailValue.Low, low.DrawDistance);
        Assert.Equal(_drawDistanceChangedRows, ViewerDetailPresets.ChangedRows(low));
        Assert.Equal(Entry(DrawDistanceKey, "low"), ViewerDetailSettingsStore.Encode(low)[2]);

        var best = ParseStored((PresetKey, "performance"), (DrawDistanceKey, "best"));
        Assert.Equal(DetailValue.Best, best.DrawDistance);
        Assert.Equal(_drawDistanceChangedRows, ViewerDetailPresets.ChangedRows(best));
        Assert.Equal(Entry(DrawDistanceKey, "best"), ViewerDetailSettingsStore.Encode(best)[2]);

        var performanceLow = ParseStored((PresetKey, "performance"), (DrawDistanceKey, "low"));
        Assert.Equal(DetailValue.Low, performanceLow.DrawDistance);
        Assert.Empty(ViewerDetailPresets.ChangedRows(performanceLow));
        Assert.Equal(Entry(DrawDistanceKey, null), ViewerDetailSettingsStore.Encode(performanceLow)[2]);
        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     T28: Cell LODs is P2's toggle: "off" under Faithful is a changed row written back as "off"; "maybe" reads as
    ///     the preset's on with P2's toggle warning. Catches a second toggle codec with other words.
    /// </summary>
    [Fact]
    public void CellLods_IsAToggle()
    {
        var off = ParseStored((CellLodsKey, "off"));
        Assert.False(off.CellLods);
        Assert.Equal(_cellLodsChangedRows, ViewerDetailPresets.ChangedRows(off));
        Assert.Equal(Entry(CellLodsKey, "off"), ViewerDetailSettingsStore.Encode(off)[4]);
        Assert.Empty(_warnings);

        Assert.True(ParseStored((CellLodsKey, "maybe")).CellLods);
        Assert.Equal(
            "[Performance] Viewer.Detail.CellLods = 'maybe' is not 'on' or 'off'; the default 'on' applies",
            Assert.Single(_warnings));
    }

    /// <summary>
    ///     T28: three bad values in one file give three warnings in key order (Draw distance, LOD distance, Cell LODs),
    ///     whatever order the snapshot holds them in. Catches a parse that stops at the first bad value, and warnings
    ///     in the snapshot's order.
    /// </summary>
    [Fact]
    public void ThreeBadValues_GiveThreeWarningsInKeyOrder()
    {
        var parsed = ParseStored((CellLodsKey, "maybe"), (LodDistanceKey, "best"), (DrawDistanceKey, "never"));

        Assert.Equal(ViewerDetailPresets.Settings(DetailPreset.Faithful), parsed);
        Assert.Equal(
            new[]
            {
                "[Performance] Viewer.Detail.DrawDistance = 'never' is not 'low', 'best' or a number of cells from 1 " +
                "to 200; the default 'best' applies",
                "[Performance] Viewer.Detail.LodDistance = 'best' is not 'game', 'never' or a number of cells from 1 " +
                "to 200; the default 'game' applies",
                "[Performance] Viewer.Detail.CellLods = 'maybe' is not 'on' or 'off'; the default 'on' applies"
            },
            _warnings);
    }

    /// <summary>
    ///     T28 (design PERF-P3A 6.1): the production table's Quality encodes as the preset key alone, the three View
    ///     keys after Merged models and all null; a LOD distance of 24 cells under Faithful is written "24" and nothing
    ///     else. Catches a View key written for Quality's own values (Never, off), the new keys placed before Merged
    ///     models (a write that fails at Merged models would then have written them), and a number written with
    ///     decimals ("24.00").
    /// </summary>
    [Fact]
    public void Encode_WritesTheViewKeysAfterMergedModels()
    {
        Assert.Equal(
            new[]
            {
                Entry(PresetKey, "quality"), Entry(MergedModelsKey, null), Entry(DrawDistanceKey, null),
                Entry(LodDistanceKey, null), Entry(CellLodsKey, null),
                Entry(GroundDetailKey, null)
            },
            ViewerDetailSettingsStore.Encode(ViewerDetailPresets.Settings(DetailPreset.Quality)));
        Assert.Equal(
            new[]
            {
                Entry(PresetKey, null), Entry(MergedModelsKey, null), Entry(DrawDistanceKey, null),
                Entry(LodDistanceKey, "24"), Entry(CellLodsKey, null),
                Entry(GroundDetailKey, null)
            },
            ViewerDetailSettingsStore.Encode(
                ViewerDetailPresets.Settings(DetailPreset.Faithful) with { LodDistance = DetailValue.Of(24f) }));
    }

    /// <summary>
    ///     T28: a number round-trips through a real store as two decimals: saving 39.0625 cells writes "39.06", the
    ///     only key of ours in the file, and a new store reads 39.06 cells back with no warning. Catches a number
    ///     written with more decimals than the record holds (the read-back would be a changed row against the saved
    ///     one).
    /// </summary>
    [Fact]
    public async Task DrawDistanceNumber_RoundTripsWithTwoDecimals()
    {
        var store = CreateStore();
        Assert.True(await store.SaveAsync(
            ViewerDetailPresets.Settings(DetailPreset.Faithful) with { DrawDistance = DetailValue.Of(39.0625f) }));

        var (key, value) = Assert.Single(RawValues());
        Assert.Equal(DrawDistanceKey, key);
        Assert.Equal("39.06", value);
        Assert.Equal(DetailValue.Of(39.06f), (await CreateStore().LoadAsync()).DrawDistance);
        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     Reviews C1-2 and V-1, a preset pick over hand-written View keys (design PERF-P3A 6.2): a valid Draw distance
    ///     "40.0", a LOD distance "1000" (read as 200 cells with the design's warning) and Cell LODs "off"; picking
    ///     Quality leaves only the preset key "quality". Catches View entries written only when not null (the pick
    ///     would leave the three keys in the file, and a later load would read Draw distance 40 as a changed row) and
    ///     an every-key loop limited to the P2 keys.
    /// </summary>
    [Fact]
    public async Task SelectPreset_RemovesHandWrittenViewKeys()
    {
        var file = new WorkflowSettingsStore(StoragePath);
        file.Set(DrawDistanceKey, "40.0");
        file.Set(LodDistanceKey, "1000");
        file.Set(CellLodsKey, "off");
        var store = CreateStore();
        await store.LoadAsync();
        Assert.Equal(
            "[Performance] Viewer.Detail.LodDistance = '1000' is outside 1 to 200 cells; 200 applies",
            Assert.Single(_warnings));

        Assert.True(await store.SelectPresetAsync(DetailPreset.Quality));
        var (key, value) = Assert.Single(RawValues());
        Assert.Equal(PresetKey, key);
        Assert.Equal("quality", value);
    }

    /// <summary>
    ///     Reviews C1-2 and V-1, the first save after a failed read-back (design PERF-P3A 6.2): the file holds Draw
    ///     distance "40.0", read silently as 40 cells; a row save fails at Merged models and the read-back finds a file
    ///     that is not valid JSON, so Current stays the loaded record and the next save writes every key. That save
    ///     writes Draw distance from the record in the store's own form, "40", beside Merged models "off". Catches an
    ///     every-key loop limited to the P2 keys (Draw distance would not be written), a failed read-back that does not
    ///     make the next save write every key (the same), and a save that writes the stored text back ("40.0").
    /// </summary>
    [Fact]
    public async Task FailedReadBack_NextSaveWritesAValidViewValueInTheStoresForm()
    {
        new WorkflowSettingsStore(StoragePath).Set(DrawDistanceKey, "40.0");
        var file = new WorkflowSettingsStore(StoragePath);
        var failMergedModels = true;
        var store = new ViewerDetailSettingsStore(file, _warnings.Add, (key, value) =>
        {
            if (failMergedModels && key == MergedModelsKey)
            {
                // The read-back after this failure finds a file that is not valid JSON.
                File.WriteAllText(StoragePath, "{ not json");
                throw new IOException("row key refused");
            }

            file.Set(key, value);
        });
        Assert.Equal(DetailValue.Of(40f), (await store.LoadAsync()).DrawDistance);
        Assert.Empty(_warnings);

        Assert.False(await store.SaveAsync(store.Current with { MergedModels = false }));
        Assert.Equal(DetailValue.Of(40f), store.Current.DrawDistance);
        Assert.True(store.Current.MergedModels);
        Assert.EndsWith(", so the next save writes every key", Assert.Single(_warnings), StringComparison.Ordinal);

        File.Delete(StoragePath);
        failMergedModels = false;
        Assert.True(await store.SaveAsync(store.Current with { MergedModels = false }));
        var values = RawValues();
        Assert.Equal(2, values.Count);
        Assert.Equal("off", values[MergedModelsKey]);
        Assert.Equal("40", values[DrawDistanceKey]);
        Assert.Single(_warnings);
    }

    /// <summary>
    ///     T29 (design PERF-P3A 6.2): a file P2 wrote reads as before plus the preset's View values, with no warning.
    ///     Merged models "off" alone is Faithful (Best, Game, on) with only MergedModels changed; the Performance
    ///     preset alone is Performance's own values (Low, Game, on) with no row changed. Catches a View row that reads
    ///     as Unset or as Faithful's value under another preset when its key is absent.
    /// </summary>
    [Fact]
    public void P2Files_ReadTheSame()
    {
        var p2 = ParseStored((MergedModelsKey, "off"));
        Assert.Equal(DetailValue.Best, p2.DrawDistance);
        Assert.Equal(DetailValue.Game, p2.LodDistance);
        Assert.True(p2.CellLods);
        Assert.Equal(_mergedModelsChangedRows, ViewerDetailPresets.ChangedRows(p2));

        var performance = ParseStored((PresetKey, "performance"));
        Assert.Equal(DetailValue.Low, performance.DrawDistance);
        Assert.Equal(DetailValue.Game, performance.LodDistance);
        Assert.True(performance.CellLods);
        Assert.Empty(ViewerDetailPresets.ChangedRows(performance));
        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     T30c (design PERF-P3A 4.7): a save of a distance value its row does not take (Draw distance Unset, LOD
    ///     distance Low) throws an ArgumentException synchronously, naming the settings, before anything is queued: the
    ///     file is not created and Current keeps its value. Encode refuses an Unset Draw distance too. Catches an Unset
    ///     value written as a word or read as Low, and a refusal that happens inside the write chain (the save would
    ///     return a faulted task after Current had changed).
    /// </summary>
    [Fact]
    public async Task DistanceValuesTheRowDoesNotTake_AreRefusedBeforeAnyWrite()
    {
        var store = CreateStore();
        await store.LoadAsync();

        var unset = Assert.Throws<ArgumentException>(() =>
        {
            _ = store.SaveAsync(new ViewerDetailSettings { DrawDistance = default });
        });
        Assert.Equal("settings", unset.ParamName);
        Assert.Throws<ArgumentException>(() =>
        {
            _ = store.SaveAsync(new ViewerDetailSettings { LodDistance = DetailValue.Low });
        });
        Assert.Equal(new ViewerDetailSettings(), store.Current);
        Assert.False(File.Exists(StoragePath));
        Assert.Throws<ArgumentException>(() =>
            ViewerDetailSettingsStore.Encode(new ViewerDetailSettings { DrawDistance = default }));
    }

    /// <summary>
    ///     Ground detail (FO76-CLIPMAP-DRAW r2 7.2, addendum F1): 64 cells saved under Faithful writes exactly
    ///     "Viewer.Detail.GroundDetail" = "64", the only key of ours, and a new store reads 64 cells back silently;
    ///     Encode puts the key last and writes null at the preset's value (the game's width under Faithful, 64 cells
    ///     under Quality). Then the game's width saved under Quality writes "quality" and "game" and reads back as
    ///     saved. Near misses: the key renamed, written before the View keys, written as texels ("16384") or with
    ///     decimals ("64.00"), and a key written for the preset's own value.
    /// </summary>
    [Fact]
    public async Task GroundDetail_RoundTripsAsAWordOrCells()
    {
        var sixtyFour = ViewerDetailPresets.Settings(DetailPreset.Faithful) with { GroundDetail = DetailValue.Of(64f) };
        Assert.Equal(_groundDetailSixtyFourEncoding, ViewerDetailSettingsStore.Encode(sixtyFour));
        Assert.Null(ViewerDetailSettingsStore.Encode(ViewerDetailPresets.Settings(DetailPreset.Faithful))[5].Value);
        Assert.Null(ViewerDetailSettingsStore.Encode(ViewerDetailPresets.Settings(DetailPreset.Quality))[5].Value);

        var store = CreateStore();
        Assert.True(await store.SaveAsync(sixtyFour));
        var (key, value) = Assert.Single(RawValues());
        Assert.Equal(GroundDetailKey, key);
        Assert.Equal("64", value);
        Assert.Equal(DetailValue.Of(64f), (await CreateStore().LoadAsync()).GroundDetail);

        var qualityGame = ViewerDetailPresets.Settings(DetailPreset.Quality) with { GroundDetail = DetailValue.Game };
        Assert.True(await store.SaveAsync(qualityGame));
        var values = RawValues();
        Assert.Equal(2, values.Count);
        Assert.Equal("quality", values[PresetKey]);
        Assert.Equal("game", values[GroundDetailKey]);
        Assert.Equal(qualityGame, await CreateStore().LoadAsync());
        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     A file written before the Ground detail row (no key) reads as the active preset's value, silently: the
    ///     game's width with no preset key, 64 cells under "quality", and no changed row either way. Near misses: an
    ///     absent key read as Unset (the resolver would throw on every old file) or as Faithful's value under Quality.
    /// </summary>
    [Fact]
    public void FilesWrittenBeforeTheGroundDetailRow_ReadThePresetsValue()
    {
        var faithful = ParseStored((MergedModelsKey, "off"));
        Assert.Equal(DetailValue.Game, faithful.GroundDetail);
        Assert.Equal(_mergedModelsChangedRows, ViewerDetailPresets.ChangedRows(faithful));

        var quality = ParseStored((PresetKey, "quality"), (DrawDistanceKey, "best"));
        Assert.Equal(DetailValue.Of(64f), quality.GroundDetail);
        Assert.Empty(ViewerDetailPresets.ChangedRows(quality));
        Assert.Empty(_warnings);
    }

    /// <summary>
    ///     A Ground detail number is read only as 8, 16, 32 or 64 cells: "16.00" and "64.004" (rounded to two
    ///     decimals) read silently; "12" (inside 8 to 64, not one of the four) and the word "never" read as the
    ///     preset's value with one warning naming the four numbers (under Quality the default is 64); "1000" and "4"
    ///     are put to the nearer end with the distance rows' warning. Near misses: a number taken by the range alone
    ///     (12 cells would reach the resolver, which refuses it: every build of the view would fail), and a warning
    ///     that names a number of cells from 8 to 64 (12 is one).
    /// </summary>
    [Fact]
    public void GroundDetailNumbers_AreOnlyTheFourCellCounts()
    {
        Assert.Equal(DetailValue.Of(16f), ParseStored((GroundDetailKey, "16.00")).GroundDetail);
        Assert.Equal(DetailValue.Of(64f), ParseStored((GroundDetailKey, "64.004")).GroundDetail);
        Assert.Empty(_warnings);

        Assert.Equal(DetailValue.Game, ParseStored((GroundDetailKey, "12")).GroundDetail);
        Assert.Equal(DetailValue.Of(64f), ParseStored((PresetKey, "quality"), (GroundDetailKey, "12")).GroundDetail);
        Assert.Equal(DetailValue.Game, ParseStored((GroundDetailKey, "never")).GroundDetail);
        Assert.Equal(DetailValue.Of(64f), ParseStored((GroundDetailKey, "1000")).GroundDetail);
        Assert.Equal(DetailValue.Of(8f), ParseStored((GroundDetailKey, "4")).GroundDetail);
        Assert.Equal(_groundDetailWarnings, _warnings);
    }

    /// <summary>
    ///     A save of a Ground detail value its row does not take (12 cells, Never) throws an ArgumentException naming
    ///     the settings before anything is queued: no file, Current unchanged; Encode refuses 12 cells too. Near
    ///     misses: the check left out of SaveAsync (the chain would write "12" and every later load would warn), and
    ///     an Encode that writes any number.
    /// </summary>
    [Fact]
    public async Task GroundDetailValuesTheRowDoesNotTake_AreRefusedBeforeAnyWrite()
    {
        var store = CreateStore();
        await store.LoadAsync();

        var twelve = Assert.Throws<ArgumentException>(() =>
        {
            _ = store.SaveAsync(new ViewerDetailSettings { GroundDetail = DetailValue.Of(12f) });
        });
        Assert.Equal("settings", twelve.ParamName);
        Assert.Throws<ArgumentException>(() =>
        {
            _ = store.SaveAsync(new ViewerDetailSettings { GroundDetail = DetailValue.Never });
        });
        Assert.Equal(new ViewerDetailSettings(), store.Current);
        Assert.False(File.Exists(StoragePath));
        Assert.Throws<ArgumentException>(() =>
            ViewerDetailSettingsStore.Encode(new ViewerDetailSettings { GroundDetail = DetailValue.Of(12f) }));
    }

    private static KeyValuePair<string, string?> Entry(string key, string? value)
    {
        return new KeyValuePair<string, string?>(key, value);
    }

    /// <summary>A preset's settings with no row changed, from <see cref="TestTable" />.</summary>
    private static ViewerDetailSettings Preset(DetailPreset preset)
    {
        return ViewerDetailPresets.Settings(preset, TestTable);
    }

    /// <summary>
    ///     A snapshot holding exactly <paramref name="entries" />, parsed with the production table (the two-argument
    ///     Parse, as the app and <c>render world --detail saved</c> read the file); warnings go to the test's list.
    /// </summary>
    private ViewerDetailSettings ParseStored(params (string Key, string Value)[] entries)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in entries)
        {
            values[key] = value;
        }

        return ViewerDetailSettingsStore.Parse(values, _warnings.Add);
    }

    private DetailPreset ParsePreset(string stored)
    {
        return ViewerDetailSettingsStore.Parse(
            new Dictionary<string, string>(StringComparer.Ordinal) { [PresetKey] = stored }, _warnings.Add).Preset;
    }

    private ViewerDetailSettingsStore CreateStore()
    {
        return new ViewerDetailSettingsStore(new WorkflowSettingsStore(StoragePath), _warnings.Add);
    }

    private IReadOnlyDictionary<string, string> RawValues()
    {
        return new WorkflowSettingsStore(StoragePath).Load();
    }
}
