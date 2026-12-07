using System.Globalization;
using BethesdaMultitool.Core.Diagnostics;
using Slfx77.Multitool.Core.Settings;

namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     Persists <see cref="ViewerDetailSettings" /> in the application's <c>workflows.json</c> through Shared's
///     <see cref="WorkflowSettingsStore" /> (design PERF-SECTION 3.2), the file Explore > Assets keeps its layout and
///     view keys in.
///     <para>
///         The preset is one ASCII key (<see cref="PresetKey" />, absent for Faithful) and each row one more, each with
///         one value (design PERF-PRESETS 2.1). A row's value equal to the active preset's value is never written: saving
///         it removes the key, so a preset whose contents change later reaches everyone who did not change that row. An
///         absent row key reads as the active preset's value; a value the store does not know reads as the preset's
///         value (for the preset key: Faithful) and logs one line. A row change (<see cref="SaveAsync" />) writes only
///         the keys whose stored value changes; a preset pick (<see cref="SelectPresetAsync" />) writes every key. Every
///         write goes through <see cref="WorkflowSettingsStore.Set" />, one key at a time, which keeps the keys other
///         parts of the app own.
///     </para>
///     <para>
///         Keys, in the order they are written (only appended): <see cref="PresetKey" />,
///         <see cref="MergedModelsKey" />, then the View rows of design PERF-P3A 6.1, <see cref="DrawDistanceKey" />,
///         <see cref="LodDistanceKey" /> and <see cref="CellLodsKey" />, then
///         <see cref="GroundDetailKey" /> (FO76-CLIPMAP-DRAW r2 7.2). Words are compared exactly
///         (<see cref="StringComparison.Ordinal" />, no trimming); a number of cells is read with
///         <see cref="NumberStyles.AllowDecimalPoint" /> in the invariant culture and written with up to two decimals.
///     </para>
///     <para>
///         The Placed lighting values (<see cref="PlacedLightDetail" />) are kept under three more keys, written after
///         the rows' keys: <see cref="PlacedLightsKey" />, <see cref="PlacedLightDistanceKey" /> and
///         <see cref="PlacedLightLimitKey" />. They are not preset rows: a value equal to its default is never written
///         (saving it removes the key), an absent key reads as the default, a value the store does not know reads as
///         the default and logs one line, and a preset pick keeps them (<see cref="SelectPresetAsync" />).
///         <see cref="Encode(ViewerDetailSettings)" /> lists the preset and its rows only.
///     </para>
///     <para>
///         The load and the writes run off the calling thread, one after another in the order they were asked for (the
///         load first). Neither ever faults: a failed load gives the defaults and a failed write returns false, each with
///         one log line. A failed write reads the file back (the keys written before the failure stay in it) and puts
///         <see cref="Current" /> to what it holds unless a later save is queued. After a failed load or a failed
///         read-back what the file holds is not known, so the next save writes every key, as a preset pick does (an
///         unknown value under another key is then removed); a write that lands whole ends that. A
///         <see cref="Changed" /> subscriber that throws is logged and never stops a later write. One app process writes
///         the file; nothing watches it.
///     </para>
/// </summary>
internal sealed class ViewerDetailSettingsStore
{
    /// <summary>
    ///     The preset key. Stored values: <c>performance</c> and <c>quality</c>; absent means Faithful (<c>faithful</c> is
    ///     read too, never written).
    /// </summary>
    internal const string PresetKey = "Viewer.Detail.Preset";

    /// <summary>
    ///     The Merged models key (Fallout 4). Stored value: <c>on</c> or <c>off</c> where it differs from the active
    ///     preset's value; absent means the preset's value.
    /// </summary>
    internal const string MergedModelsKey = "Viewer.Detail.MergedModels";

    /// <summary>
    ///     The Draw distance key (design PERF-P3A 6.1). Stored value: <c>low</c>, <c>best</c>, or a number of cells
    ///     from 1 to 200 with up to two decimals (<c>40</c>, <c>22.5</c>), where it differs from the active preset's
    ///     value; absent means the preset's value.
    /// </summary>
    internal const string DrawDistanceKey = "Viewer.Detail.DrawDistance";

    /// <summary>
    ///     The LOD distance key. Stored value: <c>game</c>, <c>never</c>, or a number of cells from 1 to 200 with up to
    ///     two decimals, where it differs from the active preset's value; absent means the preset's value.
    /// </summary>
    internal const string LodDistanceKey = "Viewer.Detail.LodDistance";

    /// <summary>
    ///     The Cell LODs key. Stored value: <c>on</c> or <c>off</c> where it differs from the active preset's value;
    ///     absent means the preset's value.
    /// </summary>
    internal const string CellLodsKey = "Viewer.Detail.CellLods";

    /// <summary>
    ///     The Ground detail key (Fallout 76; FO76-CLIPMAP-DRAW r2 7.2). Stored value: <c>game</c>, or <c>8</c>,
    ///     <c>16</c>, <c>32</c> or <c>64</c> cells, where it differs from the active preset's value; absent means the
    ///     preset's value. A number in 8 to 64 that is not one of the four reads as the preset's value with one log
    ///     line; a number outside 8 to 64 is put to the nearer end, as a distance row's is.
    /// </summary>
    internal const string GroundDetailKey = "Viewer.Detail.GroundDetail";

    /// <summary>
    ///     The Placed lights key. Stored value: <c>off</c> (<c>on</c> is read too, never written); absent means on
    ///     (<see cref="PlacedLightDetail.DefaultEnabled" />).
    /// </summary>
    internal const string PlacedLightsKey = "Viewer.Detail.PlacedLights";

    /// <summary>
    ///     The Light draw distance key. Stored value: a number of cells from 1 to 256 with up to two decimals where
    ///     it differs from 16 (<see cref="PlacedLightDetail.DefaultDistanceCells" />); absent means 16. A number
    ///     outside 1 to 256 is put to the nearer end, as a distance row's is.
    /// </summary>
    internal const string PlacedLightDistanceKey = "Viewer.Detail.PlacedLightDistance";

    /// <summary>
    ///     The Maximum placed lights key. Stored value: a whole number from 1 to 65536; absent means 0, every light
    ///     in range (<see cref="PlacedLightDetail.DefaultLimit" />). A whole number above 65536 is put to 65536.
    /// </summary>
    internal const string PlacedLightLimitKey = "Viewer.Detail.PlacedLightLimit";

    /// <summary>The file name beside the application's <c>preferences.json</c>, as Explore > Assets builds it.</summary>
    internal const string WorkflowFileName = "workflows.json";

    private const string ApplicationId = "BethesdaMultitool";
    private const string OnValue = "on";
    private const string OffValue = "off";
    private const string FaithfulValue = "faithful";
    private const string PerformanceValue = "performance";
    private const string QualityValue = "quality";
    private const int LoggedValueLength = 40;

    private readonly Lock _gate = new();
    private readonly WorkflowSettingsStore _store;
    private readonly Action<string> _warn;
    private readonly Action<string, string?> _write;
    private ViewerDetailSettings _committed = new();
    private ViewerDetailSettings _current = new();
    private Task<ViewerDetailSettings>? _load;
    private bool _saveRequested;
    private long _saveCount;
    private bool _storedUnknown;
    private Task _work = Task.CompletedTask;

    /// <summary>Wraps a workflow store; reads nothing until <see cref="LoadAsync" />.</summary>
    /// <param name="store">The workflow store (tests: one over a temporary file).</param>
    /// <param name="warn">Receives each log line; null writes to <see cref="Logger.Warn(string)" />.</param>
    internal ViewerDetailSettingsStore(WorkflowSettingsStore store, Action<string>? warn = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
        _write = (key, value) => store.Set(key, value);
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
    ///     Tests only: as the other constructor, but each key is written through <paramref name="write" /> instead of
    ///     <see cref="WorkflowSettingsStore.Set" /> (a test makes one key's write fail after another landed); the load
    ///     and the read-back after a failed write still read <paramref name="store" />.
    /// </summary>
    /// <param name="store">The workflow store the load and the read-back read.</param>
    /// <param name="warn">Receives each log line; null writes to <see cref="Logger.Warn(string)" />.</param>
    /// <param name="write">Writes one key (null removes it); may throw.</param>
    internal ViewerDetailSettingsStore(
        WorkflowSettingsStore store, Action<string>? warn, Action<string, string?> write)
        : this(store, warn)
    {
        ArgumentNullException.ThrowIfNull(write);
        _write = write;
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
    ///     them at once, before its write; a failed write puts back the stored settings (as read back from the file, which
    ///     keeps any key written before the failure) unless a later save is queued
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
        return new ViewerDetailSettingsStore(new WorkflowSettingsStore(ApplicationStoragePath()));
    }

    /// <summary>
    ///     The application's file, the one path rule of the app's store and of <c>render world --detail saved</c>
    ///     (<see cref="FileViewerDetailSettingsSource" />): <c>workflows.json</c> beside
    ///     <c>SettingsLocation.ForApplication("BethesdaMultitool")</c>. Touches no file or directory.
    /// </summary>
    /// <returns>The path.</returns>
    internal static string ApplicationStoragePath()
    {
        var preferences = SettingsLocation.ForApplication(ApplicationId);
        return Path.Combine(Path.GetDirectoryName(preferences)!, WorkflowFileName);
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
    ///     A row change: makes <paramref name="settings" /> <see cref="Current" /> at once, then, after the load and the
    ///     writes asked for before it, off the calling thread, writes only the keys whose stored value differs from that
    ///     of the stored settings the previous write left (a row equal to the active preset's value is removed). A key
    ///     whose stored value does not change is never touched, so another key's unknown value, or a value another BMT
    ///     instance saved under another key, stays (P1's review obligation B4). After a failed load or a failed read-back
    ///     every key is written instead (the stored settings are not known). A preset pick is
    ///     <see cref="SelectPresetAsync" />.
    /// </summary>
    /// <param name="settings">The settings to store.</param>
    /// <returns>
    ///     True once written; false when the write failed (logged; <see cref="Current" /> goes back to the stored
    ///     settings unless a later save is queued).
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException">
    ///     The settings' <see cref="ViewerDetailSettings.Preset" /> is not a member of <see cref="DetailPreset" />.
    /// </exception>
    /// <exception cref="ArgumentException">
    ///     The settings' Draw distance, LOD distance or Ground detail is not a value its row takes
    ///     (<see cref="DetailRowSpec" />, Unset included), or the light draw distance or the largest number of placed
    ///     lights is outside its range (<see cref="PlacedLightDetail" />); checked here, so a bad save never enters
    ///     the write chain.
    /// </exception>
    internal Task<bool> SaveAsync(ViewerDetailSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (!Enum.IsDefined(settings.Preset))
        {
            throw new ArgumentOutOfRangeException(nameof(settings), settings.Preset, "Unknown detail preset.");
        }

        if (!DetailRowSpec.DrawDistance.Accepts(settings.DrawDistance))
        {
            throw new ArgumentException(NotAcceptedMessage(settings.DrawDistance), nameof(settings));
        }

        if (!DetailRowSpec.LodDistance.Accepts(settings.LodDistance))
        {
            throw new ArgumentException(NotAcceptedMessage(settings.LodDistance), nameof(settings));
        }

        if (!DetailRowSpec.GroundDetail.Accepts(settings.GroundDetail))
        {
            throw new ArgumentException(NotAcceptedMessage(settings.GroundDetail), nameof(settings));
        }

        if (!PlacedLightDetail.AcceptsDistance(settings.PlacedLightDistance) ||
            !PlacedLightDetail.AcceptsLimit(settings.PlacedLightLimit))
        {
            throw new ArgumentException(PlacedLightingNotAcceptedMessage(settings), nameof(settings));
        }

        return Enqueue(settings, writeEveryKey: false, keepPlacedLighting: false);
    }

    /// <summary>
    ///     A preset pick, and Use preset values with the current preset: makes
    ///     <see cref="ViewerDetailPresets.Settings(DetailPreset)" /> of <paramref name="preset" /> <see cref="Current" />
    ///     at once, then writes EVERY key in the order <see cref="SaveAsync" /> writes: the preset key (removed for
    ///     Faithful) and every row key removed, an unknown value included. Keys this class does not own stay. The
    ///     Placed lighting values are not a preset's: the pick keeps the ones <see cref="Current" /> holds and writes
    ///     them again under their keys.
    /// </summary>
    /// <param name="preset">The preset picked.</param>
    /// <returns>As <see cref="SaveAsync" />.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="preset" /> is not a member of <see cref="DetailPreset" />.</exception>
    internal Task<bool> SelectPresetAsync(DetailPreset preset)
    {
        return Enqueue(ViewerDetailPresets.Settings(preset), writeEveryKey: true, keepPlacedLighting: true);
    }

    /// <summary>
    ///     The keys and values <paramref name="settings" /> is stored as, with <see cref="ViewerDetailPresetTable.Current" />:
    ///     the preset key first (null for Faithful), then one key per row in row order, null where the row's value equals
    ///     the active preset's value (the key is removed).
    /// </summary>
    /// <param name="settings">The settings.</param>
    /// <returns>One entry per persisted key.</returns>
    /// <exception cref="ArgumentException">
    ///     A distance row's value is not one its row takes (Unset included).
    /// </exception>
    internal static IReadOnlyList<KeyValuePair<string, string?>> Encode(ViewerDetailSettings settings)
    {
        return Encode(settings, ViewerDetailPresetTable.Current);
    }

    /// <summary>The keys and values <paramref name="settings" /> is stored as, against <paramref name="table" />.</summary>
    /// <param name="settings">The settings.</param>
    /// <param name="table">The preset table (production: <see cref="ViewerDetailPresetTable.Current" />).</param>
    /// <returns>One entry per persisted key.</returns>
    /// <exception cref="ArgumentException">
    ///     A distance row's value is not one its row takes (Unset included).
    /// </exception>
    internal static IReadOnlyList<KeyValuePair<string, string?>> Encode(
        ViewerDetailSettings settings, ViewerDetailPresetTable table)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(table);
        var preset = ViewerDetailPresets.Settings(settings.Preset, table);
        // The View rows' keys come after MergedModelsKey, so a write that fails at an earlier key leaves them
        // unattempted (design PERF-P3A 6.2).
        return
        [
            new KeyValuePair<string, string?>(PresetKey, EncodePreset(settings.Preset)),
            new KeyValuePair<string, string?>(MergedModelsKey,
                EncodeToggle(settings.MergedModels, preset.MergedModels)),
            new KeyValuePair<string, string?>(DrawDistanceKey,
                EncodeValue(settings.DrawDistance, preset.DrawDistance, DetailRowSpec.DrawDistance)),
            new KeyValuePair<string, string?>(LodDistanceKey,
                EncodeValue(settings.LodDistance, preset.LodDistance, DetailRowSpec.LodDistance)),
            new KeyValuePair<string, string?>(CellLodsKey, EncodeToggle(settings.CellLods, preset.CellLods)),
            new KeyValuePair<string, string?>(GroundDetailKey,
                EncodeValue(settings.GroundDetail, preset.GroundDetail, DetailRowSpec.GroundDetail))
        ];
    }

    /// <summary>
    ///     Reads the settings from a workflow snapshot with <see cref="ViewerDetailPresetTable.Current" />: the preset key
    ///     first, then the stored row keys laid over that preset's values. An absent row key gives the preset's value; a
    ///     value the store does not know gives the preset's value (for the preset key: Faithful) and one line to
    ///     <paramref name="warn" />; a distance row's number outside 1 to 200 cells gives the nearer end and one line.
    ///     Keys this class does not own are ignored.
    /// </summary>
    /// <param name="values">The snapshot (<see cref="WorkflowSettingsStore.Load" />).</param>
    /// <param name="warn">Receives one line per unknown value.</param>
    /// <returns>The settings.</returns>
    internal static ViewerDetailSettings Parse(IReadOnlyDictionary<string, string> values, Action<string> warn)
    {
        return Parse(values, warn, ViewerDetailPresetTable.Current);
    }

    /// <summary>Reads the settings from a workflow snapshot against <paramref name="table" />.</summary>
    /// <param name="values">The snapshot (<see cref="WorkflowSettingsStore.Load" />).</param>
    /// <param name="warn">Receives one line per unknown value.</param>
    /// <param name="table">The preset table (production: <see cref="ViewerDetailPresetTable.Current" />).</param>
    /// <returns>The settings.</returns>
    internal static ViewerDetailSettings Parse(
        IReadOnlyDictionary<string, string> values, Action<string> warn, ViewerDetailPresetTable table)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(warn);
        ArgumentNullException.ThrowIfNull(table);
        var preset = ViewerDetailPresets.Settings(ParsePreset(values, warn), table);
        return preset with
        {
            MergedModels = ParseToggle(values, MergedModelsKey, preset.MergedModels, warn),
            DrawDistance = ParseValue(values, DrawDistanceKey, preset.DrawDistance, DetailRowSpec.DrawDistance, warn),
            LodDistance = ParseValue(values, LodDistanceKey, preset.LodDistance, DetailRowSpec.LodDistance, warn),
            CellLods = ParseToggle(values, CellLodsKey, preset.CellLods, warn),
            GroundDetail = ParseValue(values, GroundDetailKey, preset.GroundDetail, DetailRowSpec.GroundDetail, warn),
            PlacedLights = ParseToggle(values, PlacedLightsKey, PlacedLightDetail.DefaultEnabled, warn),
            PlacedLightDistance = ParsePlacedLightDistance(values, warn),
            PlacedLightLimit = ParsePlacedLightLimit(values, warn)
        };
    }

    /// <summary>
    ///     Every key the store owns with the value <paramref name="settings" /> is stored as, in the order they are
    ///     written: the preset and its rows (<see cref="Encode(ViewerDetailSettings)" />), then the Placed lighting
    ///     keys. The same keys in the same order for any settings.
    /// </summary>
    private static IReadOnlyList<KeyValuePair<string, string?>> EncodeEveryKey(ViewerDetailSettings settings)
    {
        return [.. Encode(settings), .. EncodePlacedLighting(settings)];
    }

    /// <summary>
    ///     The Placed lighting keys and the values <paramref name="settings" /> is stored as: null (the key is
    ///     removed) where a value is its default (<see cref="PlacedLightDetail" />), else <c>off</c>, the cells with up
    ///     to two decimals, and the whole number, all in the invariant culture.
    /// </summary>
    /// <exception cref="ArgumentException">The distance or the limit is outside its range.</exception>
    private static IReadOnlyList<KeyValuePair<string, string?>> EncodePlacedLighting(ViewerDetailSettings settings)
    {
        if (!PlacedLightDetail.AcceptsDistance(settings.PlacedLightDistance) ||
            !PlacedLightDetail.AcceptsLimit(settings.PlacedLightLimit))
        {
            throw new ArgumentException(PlacedLightingNotAcceptedMessage(settings), nameof(settings));
        }

        var cells = DetailValueWords.Cells(settings.PlacedLightDistance);
        var defaultCells = DetailValueWords.Cells(PlacedLightDetail.DefaultDistanceCells);
        return
        [
            new KeyValuePair<string, string?>(PlacedLightsKey,
                EncodeToggle(settings.PlacedLights, PlacedLightDetail.DefaultEnabled)),
            new KeyValuePair<string, string?>(PlacedLightDistanceKey,
                string.Equals(cells, defaultCells, StringComparison.Ordinal) ? null : cells),
            new KeyValuePair<string, string?>(PlacedLightLimitKey,
                settings.PlacedLightLimit == PlacedLightDetail.DefaultLimit
                    ? null
                    : settings.PlacedLightLimit.ToString(CultureInfo.InvariantCulture))
        ];
    }

    /// <summary>
    ///     The light draw distance: absent gives 16 cells; a number is read as a distance row's is
    ///     (<see cref="NumberStyles.AllowDecimalPoint" />, invariant culture, rounded to two decimals) and, outside 1
    ///     to 256 cells, put to the nearer end with one log line; anything else gives 16 cells and logs.
    /// </summary>
    private static float ParsePlacedLightDistance(IReadOnlyDictionary<string, string> values, Action<string> warn)
    {
        if (!values.TryGetValue(PlacedLightDistanceKey, out var stored))
        {
            return PlacedLightDetail.DefaultDistanceCells;
        }

        var minimum = DetailValueWords.Cells(PlacedLightDetail.MinDistanceCells);
        var maximum = DetailValueWords.Cells(PlacedLightDetail.MaxDistanceCells);
        if (float.TryParse(stored, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) &&
            float.IsFinite(number))
        {
            var cells = MathF.Round(number, 2, MidpointRounding.AwayFromZero);
            if (PlacedLightDetail.AcceptsDistance(cells))
            {
                return cells;
            }

            var clamped = Math.Clamp(cells, PlacedLightDetail.MinDistanceCells, PlacedLightDetail.MaxDistanceCells);
            warn($"[Performance] {PlacedLightDistanceKey} = '{Shown(stored)}' is outside {minimum} to {maximum} " +
                 $"cells; {DetailValueWords.Cells(clamped)} applies");
            return clamped;
        }

        warn($"[Performance] {PlacedLightDistanceKey} = '{Shown(stored)}' is not a number of cells from {minimum} " +
             $"to {maximum}; the default '{DetailValueWords.Cells(PlacedLightDetail.DefaultDistanceCells)}' applies");
        return PlacedLightDetail.DefaultDistanceCells;
    }

    /// <summary>
    ///     The largest number of placed lights: absent gives 0 (every light in range); digits alone are read in the
    ///     invariant culture and, above 65536, put to 65536 with one log line; anything else (a sign, a decimal point,
    ///     a space, a word) gives 0 and logs.
    /// </summary>
    private static int ParsePlacedLightLimit(IReadOnlyDictionary<string, string> values, Action<string> warn)
    {
        if (!values.TryGetValue(PlacedLightLimitKey, out var stored))
        {
            return PlacedLightDetail.DefaultLimit;
        }

        var maximum = PlacedLightDetail.MaxLimit.ToString(CultureInfo.InvariantCulture);
        if (stored.Length > 0 && stored.All(char.IsAsciiDigit))
        {
            if (int.TryParse(stored, NumberStyles.None, CultureInfo.InvariantCulture, out var limit) &&
                PlacedLightDetail.AcceptsLimit(limit))
            {
                return limit;
            }

            // Digits alone above the range, or too many to hold: the highest limit.
            warn($"[Performance] {PlacedLightLimitKey} = '{Shown(stored)}' is outside 0 to {maximum}; {maximum} " +
                 "applies");
            return PlacedLightDetail.MaxLimit;
        }

        warn($"[Performance] {PlacedLightLimitKey} = '{Shown(stored)}' is not a whole number from 0 to {maximum}; " +
             "the default '0' applies");
        return PlacedLightDetail.DefaultLimit;
    }

    /// <summary>The message of Placed lighting values outside their ranges (a programming error, never a file's).</summary>
    private static string PlacedLightingNotAcceptedMessage(ViewerDetailSettings settings)
    {
        return "The placed lighting values are outside their ranges: a light draw distance of " +
               settings.PlacedLightDistance.ToString(CultureInfo.InvariantCulture) + " cells and a limit of " +
               settings.PlacedLightLimit.ToString(CultureInfo.InvariantCulture) + " lights.";
    }

    /// <summary>The preset key's stored value: null for Faithful, else <c>performance</c> or <c>quality</c>.</summary>
    private static string? EncodePreset(DetailPreset preset)
    {
        return preset switch
        {
            DetailPreset.Faithful => null,
            DetailPreset.Performance => PerformanceValue,
            DetailPreset.Quality => QualityValue,
            _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, "Unknown detail preset.")
        };
    }

    /// <summary>
    ///     The preset key's value: absent gives Faithful; <c>faithful</c>, <c>performance</c> and <c>quality</c> are read
    ///     silently; anything else gives Faithful and logs.
    /// </summary>
    private static DetailPreset ParsePreset(IReadOnlyDictionary<string, string> values, Action<string> warn)
    {
        if (!values.TryGetValue(PresetKey, out var stored))
        {
            return DetailPreset.Faithful;
        }

        if (string.Equals(stored, FaithfulValue, StringComparison.Ordinal))
        {
            return DetailPreset.Faithful;
        }

        if (string.Equals(stored, PerformanceValue, StringComparison.Ordinal))
        {
            return DetailPreset.Performance;
        }

        if (string.Equals(stored, QualityValue, StringComparison.Ordinal))
        {
            return DetailPreset.Quality;
        }

        warn($"[Performance] {PresetKey} = '{Shown(stored)}' is not 'faithful', 'performance' or 'quality'; " +
             "Faithful applies");
        return DetailPreset.Faithful;
    }

    /// <summary>A stored value as a log line shows it: at most 40 characters, then "...".</summary>
    private static string Shown(string stored)
    {
        return stored.Length <= LoggedValueLength ? stored : stored[..LoggedValueLength] + "...";
    }

    /// <summary>A toggle's stored value: null at the active preset's value, else <c>on</c> or <c>off</c>.</summary>
    private static string? EncodeToggle(bool value, bool defaultValue)
    {
        if (value == defaultValue)
        {
            return null;
        }

        return value ? OnValue : OffValue;
    }

    /// <summary>
    ///     A toggle's value: absent gives the default (the active preset's value); <c>on</c> and <c>off</c> are read
    ///     whichever is the default (a file written under another preset, or by a build whose preset differs, stays
    ///     meaningful); anything else gives the default and logs.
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

        var defaultText = defaultValue ? OnValue : OffValue;
        warn($"[Performance] {key} = '{Shown(stored)}' is not 'on' or 'off'; the default '{defaultText}' applies");
        return defaultValue;
    }

    /// <summary>
    ///     A distance row's stored value (design PERF-P3A 4.7): null at the active preset's value, else its word
    ///     (<c>low</c>, <c>best</c>, <c>game</c>, <c>never</c>) or its number of cells with up to two decimals in the
    ///     invariant culture (<c>40</c>, <c>22.5</c>, <c>39.06</c>).
    /// </summary>
    /// <exception cref="ArgumentException">
    ///     <paramref name="value" /> is not one <paramref name="spec" /> takes.
    /// </exception>
    private static string? EncodeValue(DetailValue value, DetailValue presetValue, DetailRowSpec spec)
    {
        if (!spec.Accepts(value))
        {
            throw new ArgumentException(NotAcceptedMessage(value), nameof(value));
        }

        return value == presetValue ? null : DetailValueWords.Text(value);
    }

    /// <summary>
    ///     A distance row's value (design PERF-P3A 4.7): absent gives the default (the active preset's value); a word
    ///     the row takes is read exactly (<see cref="StringComparison.Ordinal" />, no trimming) whichever is the
    ///     default; a number is read with <see cref="NumberStyles.AllowDecimalPoint" /> in the invariant culture,
    ///     rounded to two decimals and then, outside the row's range, put to its nearer end with one log line; anything
    ///     else (a word the row does not take, another case, a space, a sign, an exponent, NaN, an infinity, and for a
    ///     row with exact numbers (<see cref="DetailRowSpec.Numbers" />) a number in its range that is not one of them)
    ///     gives the default and logs.
    /// </summary>
    private static DetailValue ParseValue(
        IReadOnlyDictionary<string, string> values, string key, DetailValue defaultValue, DetailRowSpec spec,
        Action<string> warn)
    {
        if (!values.TryGetValue(key, out var stored))
        {
            return defaultValue;
        }

        if (WordValue(stored) is { } word && spec.Kinds.Contains(word.Kind))
        {
            return word;
        }

        if (spec.Kinds.Contains(DetailValueKind.Number) &&
            float.TryParse(stored, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number) &&
            float.IsFinite(number))
        {
            // Rounded first, then clamped: 200.004 is 200 and logs nothing.
            var value = DetailValue.Of(number);
            if (value.Number >= spec.MinCells && value.Number <= spec.MaxCells)
            {
                // A row with exact numbers (Ground detail) takes only those; any other number in its range is
                // unknown text, below. The range's ends are among them, so a clamped number always is.
                if (spec.Accepts(value))
                {
                    return value;
                }
            }
            else
            {
                var clamped = DetailValue.Of(Math.Clamp(value.Number, spec.MinCells, spec.MaxCells));
                warn($"[Performance] {key} = '{Shown(stored)}' is outside {DetailValueWords.Cells(spec.MinCells)} " +
                     $"to {DetailValueWords.Cells(spec.MaxCells)} cells; {DetailValueWords.Cells(clamped.Number)} " +
                     "applies");
                return clamped;
            }
        }

        warn($"[Performance] {key} = '{Shown(stored)}' is not {Words(spec)} or {CellsPhrase(spec)}; " +
             $"the default '{DetailValueWords.Text(defaultValue)}' applies");
        return defaultValue;
    }

    /// <summary>
    ///     The numbers a row takes, as a warning names them: <c>a number of cells from 1 to 200</c>, or for a row with
    ///     exact numbers <c>8, 16, 32 or 64 cells</c>.
    /// </summary>
    private static string CellsPhrase(DetailRowSpec spec)
    {
        if (spec.Numbers is not { Count: > 0 } numbers)
        {
            return $"a number of cells from {DetailValueWords.Cells(spec.MinCells)} to " +
                   DetailValueWords.Cells(spec.MaxCells);
        }

        var words = numbers.Select(static number => DetailValueWords.Cells(number)).ToList();
        return words.Count == 1
            ? words[0] + " cells"
            : string.Join(", ", words.Take(words.Count - 1)) + " or " + words[^1] + " cells";
    }

    /// <summary>
    ///     The value a stored word names, compared exactly (<see cref="StringComparison.Ordinal" />); null for any
    ///     other text.
    /// </summary>
    private static DetailValue? WordValue(string stored)
    {
        if (string.Equals(stored, DetailValueWords.Low, StringComparison.Ordinal))
        {
            return DetailValue.Low;
        }

        if (string.Equals(stored, DetailValueWords.Best, StringComparison.Ordinal))
        {
            return DetailValue.Best;
        }

        if (string.Equals(stored, DetailValueWords.Game, StringComparison.Ordinal))
        {
            return DetailValue.Game;
        }

        if (string.Equals(stored, DetailValueWords.Never, StringComparison.Ordinal))
        {
            return DetailValue.Never;
        }

        return null;
    }

    /// <summary>The row's words in <see cref="DetailRowSpec.Kinds" /> order, quoted: <c>'low', 'best'</c>.</summary>
    private static string Words(DetailRowSpec spec)
    {
        return string.Join(", ", spec.Kinds
            .Where(static kind => kind != DetailValueKind.Number)
            .Select(static kind => "'" + DetailValueWords.KindWord(kind) + "'"));
    }

    /// <summary>The message of a distance value its row does not take (a programming error, never a file's).</summary>
    private static string NotAcceptedMessage(DetailValue value)
    {
        return $"A distance row does not take the value {value.Kind} ({DetailValueWords.Cells(value.Number)} cells).";
    }

    /// <summary>
    ///     Makes <paramref name="settings" /> <see cref="Current" /> at once and queues its write after the load and the
    ///     writes asked for before it. With <paramref name="keepPlacedLighting" /> (a preset pick, whose settings hold
    ///     no Placed lighting value of their own) the three Placed lighting values of <see cref="Current" /> are kept.
    ///     Before the load is done those are the defaults; the card and the 3D view's keys pick a preset only after it.
    /// </summary>
    private Task<bool> Enqueue(ViewerDetailSettings settings, bool writeEveryKey, bool keepPlacedLighting)
    {
        lock (_gate)
        {
            if (keepPlacedLighting)
            {
                settings = settings with
                {
                    PlacedLights = _current.PlacedLights,
                    PlacedLightDistance = _current.PlacedLightDistance,
                    PlacedLightLimit = _current.PlacedLightLimit
                };
            }

            // Marked before the load can start, so a load still running never replaces this request.
            _saveRequested = true;
            _current = settings;
            var sequence = ++_saveCount;
            _ = StartLoadLocked();
            var previous = _work;
            // Task.Run: nothing of the write runs on the caller's thread or inside this lock.
            var write = Task.Run(() => WriteAfterAsync(previous, settings, writeEveryKey, sequence));
            _work = write;
            return write;
        }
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
        var unknown = false;
        try
        {
            loaded = Parse(_store.Load(), _warn);
        }
        catch (Exception failure)
        {
            _warn($"[Performance] {_store.StoragePath} could not be read ({failure.Message}); the defaults apply");
            loaded = new ViewerDetailSettings();
            // What the file holds is not known: the next save writes every key (review STORE-2).
            unknown = true;
        }

        lock (_gate)
        {
            _committed = loaded;
            _storedUnknown = unknown;
            if (!_saveRequested)
            {
                _current = loaded;
            }

            return _current;
        }
    }

    /// <summary>
    ///     One write on a thread-pool thread, after <paramref name="previous" />; never throws, so the chain of writes
    ///     always goes on. With <paramref name="writeEveryKey" /> false (a row change) it writes only the keys whose
    ///     encoding differs from that of the stored settings, read here, after <paramref name="previous" /> finished, so
    ///     the comparison is with what the previous write left, never with a value taken when the save was asked for;
    ///     every key when the stored settings are not known. On a failure the file is read back into the stored
    ///     settings (not known when that read fails too), and <see cref="Current" /> becomes them when this is the last
    ///     save asked for (<paramref name="sequence" />); a later save's request stays.
    /// </summary>
    private async Task<bool> WriteAfterAsync(
        Task previous, ViewerDetailSettings settings, bool writeEveryKey, long sequence)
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
            ViewerDetailSettings committed;
            bool everyKey;
            lock (_gate)
            {
                committed = _committed;
                // After a failed load or a failed read-back, _committed is not what the file holds (review STORE-2).
                everyKey = writeEveryKey || _storedUnknown;
            }

            var encoded = EncodeEveryKey(settings);
            // EncodeEveryKey lists the same keys in the same order for any settings, so entry i of both is one key.
            var stored = everyKey ? null : EncodeEveryKey(committed);
            for (var index = 0; index < encoded.Count; index++)
            {
                var (key, value) = encoded[index];
                if (stored is null || !string.Equals(stored[index].Value, value, StringComparison.Ordinal))
                {
                    _write(key, value);
                }
            }
        }
        catch (Exception failure)
        {
            // The keys written before the failure stay in the file: read it back, so that the next row save compares
            // with what the file holds and Current shows it (review STORE-2).
            ViewerDetailSettings? reread = null;
            string? rereadFailure = null;
            try
            {
                // Silent: the load already logged the file's unknown values, and the failed write keeps one line (V-1).
                reread = Parse(_store.Load(), static _ => { });
            }
            catch (Exception readFailure)
            {
                rereadFailure = readFailure.Message;
            }

            _warn(rereadFailure is null
                ? $"[Performance] the settings could not be saved to {_store.StoragePath}: {failure.Message}"
                : $"[Performance] the settings could not be saved to {_store.StoragePath}: {failure.Message}; " +
                  $"reading the file back failed too ({rereadFailure}), so the next save writes every key");
            ViewerDetailSettings? restored = null;
            lock (_gate)
            {
                if (reread is null)
                {
                    _storedUnknown = true;
                }
                else
                {
                    _committed = reread;
                    _storedUnknown = false;
                }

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
            _storedUnknown = false;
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
