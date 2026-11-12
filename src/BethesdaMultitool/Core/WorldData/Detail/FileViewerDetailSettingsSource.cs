using System.Text.Json;
using Slfx77.Multitool.Core.Settings;

namespace BethesdaMultitool.Core.WorldData.Detail;

/// <summary>
///     The file-backed <see cref="IViewerDetailSettingsSource" />: reads the app's <c>workflows.json</c> through Shared's
///     <see cref="WorkflowSettingsStore" /> without a legacy importer, so a read never creates or writes a file or a
///     directory, and parses it with <see cref="ViewerDetailSettingsStore.Parse(IReadOnlyDictionary{string, string}, Action{string})" />,
///     the reader the app's store uses. Constructing it touches nothing; the path is located at <see cref="Read" />.
///     <para>
///         <c>--detail saved</c> asks for the app's choices, so a missing file is said once (design PERF-SECTION 6: "a
///         missing or bad file means defaults plus one stderr warning"): the receipt alone could not tell it from a
///         saved Faithful.
///     </para>
/// </summary>
internal sealed class FileViewerDetailSettingsSource : IViewerDetailSettingsSource
{
    private readonly string? _path;

    /// <summary>
    ///     The app's file, by the app store's own path rule (<see cref="ViewerDetailSettingsStore.ApplicationStoragePath" />).
    /// </summary>
    internal FileViewerDetailSettingsSource()
    {
    }

    /// <summary>A given file (tests: one in a temporary folder).</summary>
    /// <param name="path">The workflow settings file.</param>
    internal FileViewerDetailSettingsSource(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
    }

    /// <summary>The absolute path <see cref="Read" /> reads. Touches no file or directory.</summary>
    internal string StoragePath => Path.GetFullPath(_path ?? ViewerDetailSettingsStore.ApplicationStoragePath());

    /// <inheritdoc />
    public ViewerDetailSettings Read(Action<string> warn)
    {
        ArgumentNullException.ThrowIfNull(warn);
        string? shown = _path;
        try
        {
            var store = new WorkflowSettingsStore(StoragePath);
            shown = store.StoragePath;
            // Shared's Load reads a missing file or folder as an empty snapshot; a directory of that name throws below.
            if (!File.Exists(shown) && !Directory.Exists(shown))
            {
                warn($"[Performance] {shown} does not exist; Faithful applies");
                return new ViewerDetailSettings();
            }

            return ViewerDetailSettingsStore.Parse(store.Load(), warn);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or JsonException
                                            or InvalidOperationException)
        {
            warn($"[Performance] {shown ?? ViewerDetailSettingsStore.WorkflowFileName} could not be read " +
                 $"({failure.Message}); the defaults apply");
            return new ViewerDetailSettings();
        }
    }
}
