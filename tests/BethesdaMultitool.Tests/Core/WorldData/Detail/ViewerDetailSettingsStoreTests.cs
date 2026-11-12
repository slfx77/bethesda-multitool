using BethesdaMultitool.Core.WorldData.Detail;
using Slfx77.Multitool.Core.Settings;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Detail;

/// <summary>
///     The Performance settings file (design PERF-SECTION 3.2), step P1: the Merged models key in a temporary
///     <c>workflows.json</c>, read back through a second, independent <see cref="WorkflowSettingsStore" />. The key name
///     and the stored value are written here as literals: they are persisted forever, so a rename must fail a test.
/// </summary>
public sealed class ViewerDetailSettingsStoreTests : IDisposable
{
    private const string MergedModelsKey = "Viewer.Detail.MergedModels";
    private const string ForeignKey = "Browser.Assets.Images.ViewMode";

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
    ///     The Defaults button (saving <c>new ViewerDetailSettings()</c>) removes the key even when it holds a value the
    ///     store does not know, which reads as the default. Catches a store that writes only keys whose parsed value
    ///     changed, which would leave the unknown value in the file forever.
    /// </summary>
    [Fact]
    public async Task Defaults_RemovesEveryKeyIncludingAnUnknownValue()
    {
        new WorkflowSettingsStore(StoragePath).Set(MergedModelsKey, "sometimes");
        var store = CreateStore();
        await store.LoadAsync();

        Assert.True(await store.SaveAsync(new ViewerDetailSettings()));
        Assert.False(RawValues().ContainsKey(MergedModelsKey));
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

    private ViewerDetailSettingsStore CreateStore()
    {
        return new ViewerDetailSettingsStore(new WorkflowSettingsStore(StoragePath), _warnings.Add);
    }

    private IReadOnlyDictionary<string, string> RawValues()
    {
        return new WorkflowSettingsStore(StoragePath).Load();
    }
}
