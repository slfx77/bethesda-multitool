using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Concurrency;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Settings;

namespace BethesdaMultitool;

/// <summary>
///     The Destination folder row at the top of the extraction settings page: it shows the kept folder, or that none is
///     chosen yet, and Change… picks another. The folder is kept in the workflow settings
///     (<see cref="AssetExtractionDestination" />), so a later extraction, in this session or the next, writes there
///     without asking; the folder picker opens only while none is kept or the kept one no longer exists.
///     <para>
///         A collaborator of <see cref="AssetBrowserTab" />, which creates it with its two named controls once the markup
///         is loaded. The gallery's settings initialization connects it to the workflow store before its first wait
///         (<see cref="Connect" />), so a folder chosen meanwhile is written and wins, and then restores the kept folder
///         (<see cref="RestoreAsync" />). Writes go through a <see cref="LatestValueWriter{T}" />: an older choice is
///         never written after a newer one, and closing the tab waits for them (<see cref="Tail" />). A failed read or
///         write is reported as a view-setting failure. Use on the UI thread.
///     </para>
/// </summary>
internal sealed class AssetExtractionDestinationRow
{
    private const string NoneKey = "AssetExtract_DestinationNone";

    private readonly Func<Task<string?>> _pickFolder;
    private readonly Func<bool> _closed;
    private readonly Action<Exception> _settingsFailed;
    private LatestValueWriter<string?>? _writes;
    private string? _folder;
    private long _revision;

    /// <summary>Shows nothing until <see cref="ShowKept" />; reads and writes nothing until it is connected.</summary>
    /// <param name="pickFolder">The pane's folder picker; null when it was dismissed.</param>
    /// <param name="closed">Whether the tab has closed, after which a picked folder is not kept.</param>
    /// <param name="settingsFailed">Told of a failed read or write of the kept folder; must not throw.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    internal AssetExtractionDestinationRow(Func<Task<string?>> pickFolder, Func<bool> closed,
        Action<Exception> settingsFailed)
    {
        ArgumentNullException.ThrowIfNull(pickFolder);
        ArgumentNullException.ThrowIfNull(closed);
        ArgumentNullException.ThrowIfNull(settingsFailed);
        _pickFolder = pickFolder;
        _closed = closed;
        _settingsFailed = settingsFailed;
    }

    // The pane's named controls, each under its name in AssetBrowserTab.xaml and required at creation.
    internal required TextBlock ExtractionDestinationText { get; init; }
    internal required Button ChangeDestinationButton { get; init; }

    /// <summary>Completes when every queued write of the folder has ended; never faults.</summary>
    internal Task Tail => _writes?.Tail ?? Task.CompletedTask;

    /// <summary>Starts writing each kept folder to the workflow store; called once, before the store is read.</summary>
    /// <param name="store">The gallery's workflow store.</param>
    internal void Connect(WorkflowSettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        _writes = new LatestValueWriter<string?>(folder => WriteAsync(store, folder), _settingsFailed,
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Reads the kept folder off the UI thread and shows it, unless a folder was chosen since the read began: that
    ///     choice is newer, and its write is already queued. A read failure propagates to the caller.
    /// </summary>
    /// <param name="store">The gallery's workflow store.</param>
    /// <returns>Completion after the folder is shown or dropped.</returns>
    internal async Task RestoreAsync(WorkflowSettingsStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        var revision = _revision;
        var (stored, folder) = await Task.Run(() =>
        {
            var values = store.Load();
            return (values.GetValueOrDefault(AssetExtractionDestination.SettingsKey),
                AssetExtractionDestination.Parse(values));
        });
        _writes?.SetStored(stored);
        if (_closed() || revision != _revision)
        {
            return;
        }

        Show(folder);
    }

    /// <summary>Shows the folder kept now, or that none is chosen yet.</summary>
    internal void ShowKept() => Show(_folder);

    /// <summary>
    ///     The folder an extraction writes to without asking: the kept one while it still exists. One that no longer
    ///     exists is shown as none, so the picker opens.
    /// </summary>
    /// <returns>The folder, or null.</returns>
    internal string? KeptFolder()
    {
        if (_folder is { } folder && AssetExtractionDestination.Usable(folder) is null)
        {
            Show(null);
        }

        return _folder;
    }

    /// <summary>Keeps a chosen folder: it is shown and written to the workflow store.</summary>
    /// <param name="folder">The folder the picker returned.</param>
    internal void Keep(string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        _revision++;
        Show(folder);
        _writes?.Queue(folder);
    }

    /// <summary>Change…: opens the folder picker and keeps its answer; dismissing it keeps the folder as it was.</summary>
    /// <returns>Completion after the picker closed; a picker failure propagates to the caller.</returns>
    internal async Task ChangeAsync()
    {
        ChangeDestinationButton.IsEnabled = false;
        try
        {
            var folder = await _pickFolder();
            if (folder is not null && !_closed())
            {
                Keep(folder);
            }
        }
        finally
        {
            ChangeDestinationButton.IsEnabled = true;
        }
    }

    /// <summary>Shows a folder, its full path also as the tooltip of the trimmed line, or that none is chosen.</summary>
    /// <param name="folder">The folder, or null.</param>
    private void Show(string? folder)
    {
        _folder = folder;
        if (folder is null)
        {
            RuntimeLocalization.SetText(ExtractionDestinationText, NoneKey);
            ToolTipService.SetToolTip(ExtractionDestinationText, null);
            return;
        }

        RuntimeLocalization.SetRaw(ExtractionDestinationText, TextBlock.TextProperty, folder);
        ToolTipService.SetToolTip(ExtractionDestinationText, folder);
    }

    /// <summary>Writes one kept folder off the UI thread; LatestValueWriter orders and reports.</summary>
    /// <param name="store">The workflow store.</param>
    /// <param name="folder">The folder captured when the write was queued.</param>
    /// <returns>Completion of the write.</returns>
    private static Task<bool> WriteAsync(WorkflowSettingsStore store, string? folder)
    {
        var setting = AssetExtractionDestination.ToSetting(folder);
        return Task.Run(() => store.Set(setting.Key, setting.Value));
    }
}
