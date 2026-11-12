using BethesdaMultitool.Core.WorldData.Detail;
using Slfx77.Multitool.Core.Settings;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Detail;

/// <summary>
///     The Performance settings file (design PERF-SECTION 3.2), step P1: the Merged models key in a temporary
///     <c>workflows.json</c>, read back through a second, independent <see cref="WorkflowSettingsStore" />. The key name
///     and the stored value are written here as literals: they are persisted forever, so a rename must fail a test.
///     Step P2 (design PERF-PRESETS 2 and 8): the preset key, rows encoded against the active preset, the preset pick
///     that writes every key and the row save that writes only the keys that changed.
/// </summary>
public sealed class ViewerDetailSettingsStoreTests : IDisposable
{
    private const string MergedModelsKey = "Viewer.Detail.MergedModels";
    private const string PresetKey = "Viewer.Detail.Preset";
    private const string ForeignKey = "Browser.Assets.Images.ViewMode";

    /// <summary>A later build's table (T7): Performance turns Merged models off.</summary>
    private static readonly ViewerDetailPresetTable LaterTable = new()
    {
        MergedModels = (Faithful: true, Performance: false, Quality: false),
        MergedModelsGameRead = true
    };

    /// <summary>The mechanism tests' table (<see cref="ViewerDetailPresetsTests.TestTable" />): never the owner's values.</summary>
    private static readonly ViewerDetailPresetTable TestTable = ViewerDetailPresetsTests.TestTable;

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
            new[] { Entry(PresetKey, "performance"), Entry(MergedModelsKey, null) },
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
            new[] { Entry(PresetKey, "quality"), Entry(MergedModelsKey, null) },
            ViewerDetailSettingsStore.Encode(Preset(DetailPreset.Quality), TestTable));
        Assert.Equal(
            new[] { Entry(PresetKey, "quality"), Entry(MergedModelsKey, "on") },
            ViewerDetailSettingsStore.Encode(Preset(DetailPreset.Quality) with { MergedModels = true }, TestTable));
        Assert.Equal(
            new[] { Entry(PresetKey, null), Entry(MergedModelsKey, "off") },
            ViewerDetailSettingsStore.Encode(Preset(DetailPreset.Faithful) with { MergedModels = false }, TestTable));
        Assert.Equal(
            new[] { Entry(PresetKey, "performance"), Entry(MergedModelsKey, null) },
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
    ///     asserted here, so the owner's Quality value can change without touching this test.
    /// </summary>
    [Fact]
    public async Task RowSave_UnderAnotherPreset_WritesThePresetKey()
    {
        var store = CreateStore();
        await store.LoadAsync();

        Assert.True(await store.SaveAsync(
            new ViewerDetailSettings { Preset = DetailPreset.Quality, MergedModels = true }));
        Assert.Equal("quality", RawValues()[PresetKey]);
        Assert.Equal(
            new ViewerDetailSettings { Preset = DetailPreset.Quality, MergedModels = true },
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
            MergedModelsGameRead = true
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
        var expected = new ViewerDetailSettings { Preset = DetailPreset.Quality, MergedModels = false };
        Assert.Equal(expected, store.Current);
        Assert.Equal(expected, Assert.Single(restored));
        var warning = Assert.Single(_warnings);
        Assert.StartsWith("[Performance] the settings could not be saved to ", warning, StringComparison.Ordinal);
        Assert.EndsWith(": row key refused", warning, StringComparison.Ordinal);

        failRowKey = false;
        Assert.True(await store.SaveAsync(store.Current with { MergedModels = true }));
        Assert.Equal("quality", RawValues()[PresetKey]);
        Assert.Equal(
            new ViewerDetailSettings { Preset = DetailPreset.Quality, MergedModels = true },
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

    private static KeyValuePair<string, string?> Entry(string key, string? value)
    {
        return new KeyValuePair<string, string?>(key, value);
    }

    /// <summary>A preset's settings with no row changed, from <see cref="TestTable" />.</summary>
    private static ViewerDetailSettings Preset(DetailPreset preset)
    {
        return ViewerDetailPresets.Settings(preset, TestTable);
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
