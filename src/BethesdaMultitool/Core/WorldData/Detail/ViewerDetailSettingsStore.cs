using BethesdaMultitool.Core.Diagnostics;
using Slfx77.Multitool.Core.Settings;

namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     Persists <see cref="ViewerDetailSettings" /> in the application's <c>workflows.json</c> through Shared's
///     <see cref="WorkflowSettingsStore" /> (design PERF-SECTION 3.2), the file Explore > Assets keeps its layout and
///     view keys in.
///     <para>
///         Each row is one ASCII key with one value. A value equal to its default is never written: saving it removes the
///         key, so a default that changes later reaches everyone who did not choose otherwise. An absent key reads as the
///         default; a value the row does not know reads as the default and logs one line. Every write goes through
///         <see cref="WorkflowSettingsStore.Set" />, one key at a time, which keeps the keys other parts of the app own.
///     </para>
///     <para>
///         The load and the writes run off the calling thread, one after another in the order they were asked for (the
///         load first). Neither ever faults: a failed load gives the defaults and a failed write returns false, each with
///         one log line, and a failed write puts <see cref="Current" /> back to the stored settings unless a later save
///         is queued. A <see cref="Changed" /> subscriber that throws is logged and never stops a later write. One app
///         process writes the file; nothing watches it.
///     </para>
/// </summary>
internal sealed class ViewerDetailSettingsStore
{
    /// <summary>The Merged models key (Fallout 4). Stored value: <c>off</c>; absent means on.</summary>
    internal const string MergedModelsKey = "Viewer.Detail.MergedModels";

    /// <summary>The file name beside the application's <c>preferences.json</c>, as Explore > Assets builds it.</summary>
    internal const string WorkflowFileName = "workflows.json";

    private const string ApplicationId = "BethesdaMultitool";
    private const string OnValue = "on";
    private const string OffValue = "off";
    private const int LoggedValueLength = 40;

    private readonly Lock _gate = new();
    private readonly WorkflowSettingsStore _store;
    private readonly Action<string> _warn;
    private ViewerDetailSettings _committed = new();
    private ViewerDetailSettings _current = new();
    private Task<ViewerDetailSettings>? _load;
    private bool _saveRequested;
    private long _saveCount;
    private Task _work = Task.CompletedTask;

    /// <summary>Wraps a workflow store; reads nothing until <see cref="LoadAsync" />.</summary>
    /// <param name="store">The workflow store (tests: one over a temporary file).</param>
    /// <param name="warn">Receives each log line; null writes to <see cref="Logger.Warn(string)" />.</param>
    internal ViewerDetailSettingsStore(WorkflowSettingsStore store, Action<string>? warn = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
        if (warn is null)
        {
            _warn = static message => Logger.Instance.Warn(message);
        }
        else
        {
            _warn = warn;
        }
    }

    /// <summary>
    ///     Raised after a write that changed the stored settings, on the thread that wrote them (never the UI thread),
    ///     with the settings now stored. Not raised by the load, by a failed write, or by a write of the values already
    ///     stored. A subscriber on the UI thread marshals through its dispatcher. A subscriber that throws is logged; the
    ///     other subscribers still run and the write still returns true.
    /// </summary>
    internal event EventHandler<ViewerDetailSettings>? Changed;

    /// <summary>
    ///     Raised after a failed write put <see cref="Current" /> back to the stored settings (passed), on the writing
    ///     thread: a pipeline build between the save and the failure resolved the unsaved value, so a view re-resolves.
    ///     Subscribers are called as for <see cref="Changed" />.
    /// </summary>
    internal event EventHandler<ViewerDetailSettings>? Restored;

    /// <summary>
    ///     The settings the app runs with: the defaults until the load completes, then the loaded ones; a save replaces
    ///     them at once, before its write; a failed write puts back the stored settings unless a later save is queued
    ///     (so a later pipeline build never draws a value that is not saved and that no view was told about).
    /// </summary>
    internal ViewerDetailSettings Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    /// <summary>The load (<see cref="LoadAsync" />), started by the first caller of either member.</summary>
    internal Task<ViewerDetailSettings> Ready => LoadAsync();

    /// <summary>The absolute path of the file, for log lines.</summary>
    internal string StoragePath => _store.StoragePath;

    /// <summary>
    ///     The application's store: <c>workflows.json</c> beside <c>SettingsLocation.ForApplication("BethesdaMultitool")</c>
    ///     (on Windows <c>%LOCALAPPDATA%\BethesdaMultitool\workflows.json</c>). Creates no file or directory.
    /// </summary>
    /// <returns>A new store; the app holds one for its whole life.</returns>
    internal static ViewerDetailSettingsStore ForApplication()
    {
        var preferences = SettingsLocation.ForApplication(ApplicationId);
        return new ViewerDetailSettingsStore(
            new WorkflowSettingsStore(Path.Combine(Path.GetDirectoryName(preferences)!, WorkflowFileName)));
    }

    /// <summary>
    ///     Reads the file once, off the calling thread. Every later call returns the same task. The task never faults: an
    ///     unreadable or invalid file gives the defaults and one log line.
    /// </summary>
    /// <returns>The settings the app runs with once the load is done (a save asked for meanwhile wins).</returns>
    internal Task<ViewerDetailSettings> LoadAsync()
    {
        lock (_gate)
        {
            return StartLoadLocked();
        }
    }

    /// <summary>
    ///     Makes <paramref name="settings" /> <see cref="Current" /> at once, then writes every key after the load and the
    ///     writes asked for before it, off the calling thread: a key whose value equals its default is removed, any other
    ///     is set. Saving <c>new ViewerDetailSettings()</c> is the Defaults button: it removes every key, an unknown value
    ///     included. With one row this is a per-row save; a step that adds a second row must first make it write only the
    ///     keys that changed (otherwise a save of one row rewrites the others and removes their unknown values).
    /// </summary>
    /// <param name="settings">The settings to store.</param>
    /// <returns>
    ///     True once written; false when the write failed (logged; <see cref="Current" /> goes back to the stored
    ///     settings unless a later save is queued).
    /// </returns>
    internal Task<bool> SaveAsync(ViewerDetailSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        lock (_gate)
        {
            // Marked before the load can start, so a load still running never replaces this request.
            _saveRequested = true;
            _current = settings;
            var sequence = ++_saveCount;
            _ = StartLoadLocked();
            var previous = _work;
            // Task.Run: nothing of the write runs on the caller's thread or inside this lock.
            var write = Task.Run(() => WriteAfterAsync(previous, settings, sequence));
            _work = write;
            return write;
        }
    }

    /// <summary>
    ///     The keys and values <paramref name="settings" /> is stored as, in row order: null where the value equals its
    ///     default (the key is removed).
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>One entry per persisted key.</returns>
    internal static IReadOnlyList<KeyValuePair<string, string?>> Encode(ViewerDetailSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var defaults = new ViewerDetailSettings();
        return
        [
            new KeyValuePair<string, string?>(MergedModelsKey, EncodeToggle(settings.MergedModels, defaults.MergedModels))
        ];
    }

    /// <summary>
    ///     Reads the settings from a workflow snapshot. An absent key gives its default; a value the row does not know
    ///     gives its default and one line to <paramref name="warn" />. Keys this class does not own are ignored.
    /// </summary>
    /// <param name="values">The snapshot (<see cref="WorkflowSettingsStore.Load" />).</param>
    /// <param name="warn">Receives one line per unknown value.</param>
    /// <returns>The settings.</returns>
    internal static ViewerDetailSettings Parse(IReadOnlyDictionary<string, string> values, Action<string> warn)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(warn);
        var defaults = new ViewerDetailSettings();
        return defaults with
        {
            MergedModels = ParseToggle(values, MergedModelsKey, defaults.MergedModels, warn)
        };
    }

    /// <summary>A toggle's stored value: null at its default, else <c>on</c> or <c>off</c>.</summary>
    private static string? EncodeToggle(bool value, bool defaultValue)
    {
        if (value == defaultValue)
        {
            return null;
        }

        return value ? OnValue : OffValue;
    }

    /// <summary>
    ///     A toggle's value: absent gives the default; <c>on</c> and <c>off</c> are read whichever is the default (a
    ///     file written by a build with another default stays meaningful); anything else gives the default and logs.
    /// </summary>
    private static bool ParseToggle(
        IReadOnlyDictionary<string, string> values, string key, bool defaultValue, Action<string> warn)
    {
        if (!values.TryGetValue(key, out var stored))
        {
            return defaultValue;
        }

        if (string.Equals(stored, OnValue, StringComparison.Ordinal))
        {
            return true;
        }

        if (string.Equals(stored, OffValue, StringComparison.Ordinal))
        {
            return false;
        }

        var shown = stored.Length <= LoggedValueLength ? stored : stored[..LoggedValueLength] + "...";
        var defaultText = defaultValue ? OnValue : OffValue;
        warn($"[Performance] {key} = '{shown}' is not 'on' or 'off'; the default '{defaultText}' applies");
        return defaultValue;
    }

    /// <summary>Starts the load once, as the head of the write chain; the caller holds the gate.</summary>
    private Task<ViewerDetailSettings> StartLoadLocked()
    {
        if (_load is null)
        {
            _load = Task.Run(ReadOnce);
            _work = _load;
        }

        return _load;
    }

    /// <summary>The load's body: never throws.</summary>
    private ViewerDetailSettings ReadOnce()
    {
        ViewerDetailSettings loaded;
        try
        {
            loaded = Parse(_store.Load(), _warn);
        }
        catch (Exception failure)
        {
            _warn($"[Performance] {_store.StoragePath} could not be read ({failure.Message}); the defaults apply");
            loaded = new ViewerDetailSettings();
        }

        lock (_gate)
        {
            _committed = loaded;
            if (!_saveRequested)
            {
                _current = loaded;
            }

            return _current;
        }
    }

    /// <summary>
    ///     One write on a thread-pool thread, after <paramref name="previous" />; never throws, so the chain of writes
    ///     always goes on. On a failure, <see cref="Current" /> goes back to the stored settings when this is the last
    ///     save asked for (<paramref name="sequence" />); a later save's request stays.
    /// </summary>
    private async Task<bool> WriteAfterAsync(Task previous, ViewerDetailSettings settings, long sequence)
    {
        try
        {
            await previous.ConfigureAwait(false);
        }
        catch (Exception failure)
        {
            // The load and the writes never fault; this keeps a later write going if one ever does.
            _warn($"[Performance] an earlier settings task failed ({failure.Message}); this save goes on");
        }

        try
        {
            foreach (var (key, value) in Encode(settings))
            {
                _store.Set(key, value);
            }
        }
        catch (Exception failure)
        {
            _warn($"[Performance] the settings could not be saved to {_store.StoragePath}: {failure.Message}");
            ViewerDetailSettings? restored = null;
            lock (_gate)
            {
                if (sequence == _saveCount)
                {
                    _current = _committed;
                    restored = _committed;
                }
            }

            if (restored is not null)
            {
                Raise(Restored, restored);
            }

            return false;
        }

        bool changed;
        lock (_gate)
        {
            changed = !_committed.Equals(settings);
            _committed = settings;
        }

        if (changed)
        {
            Raise(Changed, settings);
        }

        return true;
    }

    /// <summary>Calls each subscriber of an event; one that throws is logged and the others still run.</summary>
    private void Raise(EventHandler<ViewerDetailSettings>? handlers, ViewerDetailSettings settings)
    {
        if (handlers is null)
        {
            return;
        }

        foreach (var handler in handlers.GetInvocationList().Cast<EventHandler<ViewerDetailSettings>>())
        {
            try
            {
                handler(this, settings);
            }
            catch (Exception failure)
            {
                _warn($"[Performance] a settings subscriber failed: {failure.Message}");
            }
        }
    }
}
