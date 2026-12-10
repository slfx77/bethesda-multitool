using System.Text.Json;
using BethesdaAudioTranscriber.Models;
using BethesdaMultitool.Core.Utils;

namespace BethesdaAudioTranscriber.Services;

/// <summary>
///     Reads and writes the transcriber's settings file, settings.json in its folder under the user's local
///     application data. A missing or unreadable file reads as the defaults; a save replaces the file in one step.
/// </summary>
public sealed class TranscriberSettingsStore
{
    private readonly string _path;

    /// <summary>The store at settings.json in the transcriber's local application data folder.</summary>
    public TranscriberSettingsStore()
        : this(Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BethesdaAudioTranscriber",
            "settings.json"))
    {
    }

    /// <summary>A store at <paramref name="path" />.</summary>
    internal TranscriberSettingsStore(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = Path.GetFullPath(path);
    }

    /// <summary>The saved settings, or the defaults when the file is missing or cannot be read.</summary>
    public TranscriberSettings Load()
    {
        try
        {
            if (!File.Exists(_path))
            {
                return new TranscriberSettings();
            }

            var json = File.ReadAllText(_path);
            return JsonSerializer.Deserialize(json, TranscriptionJsonContext.Default.TranscriberSettings)
                   ?? new TranscriberSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new TranscriberSettings();
        }
    }

    /// <summary>Write <paramref name="settings" />, replacing the previous file only once the new one is complete.</summary>
    public async Task SaveAsync(TranscriberSettings settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var json = JsonSerializer.Serialize(settings, TranscriptionJsonContext.Default.TranscriberSettings);
        await AtomicFileWriter.WriteAsync(
            _path,
            (temporaryPath, token) => File.WriteAllTextAsync(temporaryPath, json, token),
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }
}
