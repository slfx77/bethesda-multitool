using System.Text.Json;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.WorldData.Detail;
using Slfx77.Multitool.Core.Settings;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     Persists the Viewer background setting (<see cref="ViewerBackdrop" />) in the application's
///     <c>workflows.json</c> through Shared's <see cref="WorkflowSettingsStore" />, the file the Performance card
///     and Explore > Assets keep their keys in; not in <c>preferences.json</c>, which Shared keeps for theme and
///     language only.
///     <para>
///         Four keys, each written through <see cref="WorkflowSettingsStore.Set" />, which keeps every other key:
///         <see cref="KindKey" /> (absent for the navy, else <c>color</c> or <c>image</c>), <see cref="ColorKey" />
///         (<c>#RRGGBB</c>, absent for the navy's color), <see cref="ImageKey" /> (the copy's file name) and
///         <see cref="ImageNameKey" /> (the chosen file's name, shown on the card). Words are compared exactly. A value
///         the store does not take reads as absent and logs one line; a kind whose color or image is not usable reads
///         as the navy. A hand-edited file therefore never shows anything but a usable setting or the navy.
///     </para>
/// </summary>
internal sealed class ViewerBackdropSettingsStore
{
    /// <summary>The state: absent (navy), <c>color</c> or <c>image</c>.</summary>
    internal const string KindKey = "Viewer.Backdrop.Kind";

    /// <summary>The chosen color, <c>#RRGGBB</c>.</summary>
    internal const string ColorKey = "Viewer.Backdrop.Color";

    /// <summary>The copy's file name in <see cref="ImageFolder" />.</summary>
    internal const string ImageKey = "Viewer.Backdrop.Image";

    /// <summary>The name of the file the person chose.</summary>
    internal const string ImageNameKey = "Viewer.Backdrop.ImageName";

    /// <summary>The longest chosen-file name kept.</summary>
    internal const int MaxImageNameLength = 260;

    private const string ColorValue = "color";
    private const string ImageValue = "image";
    private const int LoggedValueLength = 40;

    private readonly Lock _gate = new();
    private readonly WorkflowSettingsStore _store;
    private readonly Action<string> _warn;
    private ViewerBackdrop _current = ViewerBackdrop.DefaultColor;
    private Task<ViewerBackdrop>? _load;
    private bool _saveRequested;
    private Task<bool> _work = Task.FromResult(true);

    /// <summary>Wraps a workflow store; reads nothing until <see cref="LoadAsync" />.</summary>
    /// <param name="store">The workflow store (tests: one over a temporary file).</param>
    /// <param name="warn">Receives each log line; null writes to <see cref="Logger.Warn(string)" />.</param>
    internal ViewerBackdropSettingsStore(WorkflowSettingsStore store, Action<string>? warn = null)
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
    ///     Raised when <see cref="Current" /> changes: on the saving thread for a save (before its write), on a worker
    ///     thread when the load brings a stored setting. A subscriber on the UI thread marshals through its dispatcher.
    /// </summary>
    internal event EventHandler<ViewerBackdrop>? Changed;

    /// <summary>The setting the app runs with: the navy until the load completes; a save replaces it at once.</summary>
    internal ViewerBackdrop Current
    {
        get
        {
            lock (_gate)
            {
                return _current;
            }
        }
    }

    /// <summary>The load (<see cref="LoadAsync" />).</summary>
    internal Task<ViewerBackdrop> Ready => LoadAsync();

    /// <summary>
    ///     The application's store: <c>workflows.json</c> beside
    ///     <c>SettingsLocation.ForApplication("BethesdaMultitool")</c>
    ///     (<see cref="ViewerDetailSettingsStore.ApplicationStoragePath" />). Creates no file or directory.
    /// </summary>
    /// <returns>A new store; the app holds one for its whole life.</returns>
    internal static ViewerBackdropSettingsStore ForApplication() =>
        new(new WorkflowSettingsStore(ViewerDetailSettingsStore.ApplicationStoragePath()));

    /// <summary>
    ///     The folder that holds the image copy, beside <c>workflows.json</c> (on Windows
    ///     <c>%LOCALAPPDATA%\BethesdaMultitool\ViewerBackground</c>). Creates nothing.
    /// </summary>
    /// <returns>The folder's path.</returns>
    internal static string ImageFolder() =>
        Path.Combine(
            Path.GetDirectoryName(ViewerDetailSettingsStore.ApplicationStoragePath())!,
            ViewerBackdropImageRules.FolderName);

    /// <summary>
    ///     Reads the file once, off the calling thread; every later call returns the same task. Never faults: an
    ///     unreadable or invalid file gives the navy and one log line.
    /// </summary>
    /// <returns>The setting the app runs with once the load is done (a save asked for meanwhile wins).</returns>
    internal Task<ViewerBackdrop> LoadAsync()
    {
        lock (_gate)
        {
            return _load ??= Task.Run(ReadOnce);
        }
    }

    /// <summary>
    ///     Makes <paramref name="value" /> <see cref="Current" /> at once, then, after the load and every earlier save,
    ///     off the calling thread, writes its four keys.
    /// </summary>
    /// <param name="value">The setting to store.</param>
    /// <returns>True once written; false when the write failed (logged; Current keeps the value).</returns>
    /// <exception cref="ArgumentException">
    ///     The kind is not a member, an image name is not a copy's name, the image kind has no image, or the chosen
    ///     name is longer than <see cref="MaxImageNameLength" />; checked here, so a bad save never reaches the file.
    /// </exception>
    internal Task<bool> SaveAsync(ViewerBackdrop value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!IsSavable(value))
        {
            throw new ArgumentException("Not a Viewer background setting the store takes.", nameof(value));
        }

        Task<bool> write;
        bool changed;
        lock (_gate)
        {
            changed = value != _current;
            _current = value;
            _saveRequested = true;
            _load ??= Task.Run(ReadOnce);
            write = WriteAfterAsync(_load, _work, value);
            _work = write;
        }

        if (changed)
        {
            RaiseChanged(value);
        }

        return write;
    }

    /// <summary>The keys and values <paramref name="value" /> is stored as, null where a key is removed.</summary>
    /// <param name="value">The setting.</param>
    /// <returns>The four keys in order.</returns>
    internal static KeyValuePair<string, string?>[] Encode(ViewerBackdrop value)
    {
        ArgumentNullException.ThrowIfNull(value);
        string? kind = value.Kind switch
        {
            ViewerBackdropKind.Color => ColorValue,
            ViewerBackdropKind.Image => ImageValue,
            _ => null
        };
        string? color = value.Rgb == ViewerBackdrop.NavyRgb ? null : ViewerBackdrop.ToHex(value.Rgb);
        return
        [
            new(KindKey, kind),
            new(ColorKey, color),
            new(ImageKey, value.ImageFileName),
            new(ImageNameKey, value.ImageFileName is null ? null : value.ImageName)
        ];
    }

    /// <summary>
    ///     Reads a snapshot (<see cref="WorkflowSettingsStore.Load" />). A value not taken reads as absent with one log
    ///     line; the color kind without a usable color and the image kind without a usable copy name read as the navy.
    /// </summary>
    /// <param name="values">The snapshot.</param>
    /// <param name="warn">Receives each log line.</param>
    /// <returns>The setting.</returns>
    internal static ViewerBackdrop Parse(IReadOnlyDictionary<string, string> values, Action<string> warn)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(warn);
        var rgb = ReadColor(values, warn, out var colorUsable);
        var image = ReadImage(values, warn);
        var kind = ReadKind(values, warn);
        if (kind == ViewerBackdropKind.Color && !colorUsable)
        {
            warn("[Settings] Viewer background: the color kind has no usable color; showing the navy.");
            kind = ViewerBackdropKind.Navy;
        }

        if (kind == ViewerBackdropKind.Image && image is null)
        {
            warn("[Settings] Viewer background: the image kind has no usable image name; showing the navy.");
            kind = ViewerBackdropKind.Navy;
        }

        var name = image is null ? null : ReadImageName(values);
        return new ViewerBackdrop(kind, rgb, image, name);
    }

    private static ViewerBackdropKind ReadKind(IReadOnlyDictionary<string, string> values, Action<string> warn)
    {
        if (!values.TryGetValue(KindKey, out var text))
        {
            // The old Navy option cleared Kind but retained a previous custom color and image for later.
            return values.ContainsKey(ColorKey) || values.ContainsKey(ImageKey)
                ? ViewerBackdropKind.Navy
                : ViewerBackdropKind.Color;
        }

        switch (text)
        {
            case ColorValue:
                return ViewerBackdropKind.Color;
            case ImageValue:
                return ViewerBackdropKind.Image;
            default:
                warn(NotTakenMessage(KindKey, text));
                return ViewerBackdropKind.Navy;
        }
    }

    private static uint ReadColor(IReadOnlyDictionary<string, string> values, Action<string> warn, out bool usable)
    {
        usable = true;
        if (!values.TryGetValue(ColorKey, out var text))
        {
            return ViewerBackdrop.NavyRgb;
        }

        if (ViewerBackdrop.TryParseHex(text, out var rgb))
        {
            return rgb;
        }

        warn(NotTakenMessage(ColorKey, text));
        usable = false;
        return ViewerBackdrop.NavyRgb;
    }

    private static string? ReadImage(IReadOnlyDictionary<string, string> values, Action<string> warn)
    {
        if (!values.TryGetValue(ImageKey, out var text))
        {
            return null;
        }

        if (ViewerBackdropImageRules.IsStoredFileName(text))
        {
            return text;
        }

        warn(NotTakenMessage(ImageKey, text));
        return null;
    }

    private static string? ReadImageName(IReadOnlyDictionary<string, string> values)
    {
        if (!values.TryGetValue(ImageNameKey, out var text) || text.Length > MaxImageNameLength)
        {
            return null;
        }

        return text.Length == 0 ? null : text;
    }

    private static bool IsSavable(ViewerBackdrop value)
    {
        if (!Enum.IsDefined(value.Kind) || value.Rgb > 0xFFFFFFu)
        {
            return false;
        }

        if (value.ImageFileName is not null && !ViewerBackdropImageRules.IsStoredFileName(value.ImageFileName))
        {
            return false;
        }

        if (value.Kind == ViewerBackdropKind.Image && value.ImageFileName is null)
        {
            return false;
        }

        return value.ImageName is null || value.ImageName.Length <= MaxImageNameLength;
    }

    private static string NotTakenMessage(string key, string value)
    {
        var shown = value.Length > LoggedValueLength ? value[..LoggedValueLength] + "..." : value;
        return "[Settings] Viewer background: " + key + " = '" + shown + "' is not a value it takes; ignored.";
    }

    private ViewerBackdrop ReadOnce()
    {
        ViewerBackdrop loaded;
        try
        {
            loaded = Parse(_store.Load(), _warn);
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            _warn("[Settings] Viewer background: " + _store.StoragePath + " could not be read (" + error.Message +
                  "); showing the navy.");
            loaded = ViewerBackdrop.Navy;
        }

        bool raise;
        ViewerBackdrop current;
        lock (_gate)
        {
            raise = !_saveRequested && loaded != _current;
            if (!_saveRequested)
            {
                _current = loaded;
            }

            current = _current;
        }

        if (raise)
        {
            RaiseChanged(current);
        }

        return current;
    }

    private async Task<bool> WriteAfterAsync(Task<ViewerBackdrop> load, Task<bool> previous, ViewerBackdrop value)
    {
        await load.ConfigureAwait(false);
        await previous.ConfigureAwait(false);
        return await Task.Run(() => Write(value)).ConfigureAwait(false);
    }

    private bool Write(ViewerBackdrop value)
    {
        try
        {
            foreach (var (key, text) in Encode(value))
            {
                _store.Set(key, text);
            }

            return true;
        }
        catch (Exception error) when (error is IOException or JsonException or UnauthorizedAccessException)
        {
            _warn("[Settings] Viewer background: not saved to " + _store.StoragePath + ": " + error.Message);
            return false;
        }
    }

    private void RaiseChanged(ViewerBackdrop value)
    {
        var handlers = Changed;
        if (handlers is null)
        {
            return;
        }

        foreach (var handler in handlers.GetInvocationList().Cast<EventHandler<ViewerBackdrop>>())
        {
            try
            {
                handler(this, value);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                _warn("[Settings] Viewer background: a change subscriber failed: " + error.Message);
            }
        }
    }
}
