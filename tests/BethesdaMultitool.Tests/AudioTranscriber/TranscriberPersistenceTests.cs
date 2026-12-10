using System.Text.Json;
using BethesdaAudioTranscriber.Models;
using BethesdaAudioTranscriber.Services;
using Xunit;

namespace BethesdaMultitool.Tests.AudioTranscriber;

/// <summary>
///     What the transcriber keeps on disk: transcripts carry the model's identity without a local path, transcripts
///     written by earlier versions (whose identity also held "path") still read, and the chosen model file is kept
///     in the transcriber's settings file across runs. JSON goes through the app's own source-generated context.
/// </summary>
public sealed class TranscriberPersistenceTests : IDisposable
{
    private const string LargeV3Sha256 = "64d182b440b98d5203c4f9bd541544d84c605196c4f7b845dfa11fb23594d1e2";

    // A transcript as versions before 2026-12-09 saved it: the model identity also names the file's location.
    private const string TranscriptWithModelPath = """
        {
          "gameName": "FalloutNV",
          "entries": {
            "maleadult01|00137139_1": {
              "text": "Save the talk.",
              "source": "whisper",
              "whisperModel": {
                "name": "ggml-large-v3.bin",
                "path": "C:\\models\\ggml-large-v3.bin",
                "sha256": "64d182b440b98d5203c4f9bd541544d84c605196c4f7b845dfa11fb23594d1e2",
                "bytes": 3095033483
              }
            }
          }
        }
        """;

    private static readonly string[] IdentityProperties = ["Bytes", "Name", "Sha256"];

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-transcriber-persistence-").FullName;

    public void Dispose()
    {
        Directory.Delete(_directory, true);
    }

    [Fact]
    public void WhisperModelIdentity_HoldsNameHashAndSizeAndNoLocation()
    {
        var properties = typeof(WhisperModelIdentity).GetProperties()
            .Select(static property => property.Name)
            .Order(StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(IdentityProperties, properties);
    }

    [Fact]
    public void ATranscriptWhoseModelIdentityHoldsAPath_ReadsAndIsSavedWithoutIt()
    {
        var project = JsonSerializer.Deserialize(
            TranscriptWithModelPath, TranscriptionJsonContext.Default.TranscriptionProject);

        Assert.NotNull(project);
        var entry = Assert.Single(project.Entries).Value;
        Assert.Equal("Save the talk.", entry.Text);
        Assert.Equal(new WhisperModelIdentity("ggml-large-v3.bin", LargeV3Sha256, 3_095_033_483), entry.WhisperModel);

        var saved = JsonSerializer.Serialize(project, TranscriptionJsonContext.Default.TranscriptionProject);

        Assert.Contains("\"sha256\": \"" + LargeV3Sha256 + "\"", saved, StringComparison.Ordinal);
        Assert.DoesNotContain("\"path\"", saved, StringComparison.Ordinal);
        Assert.DoesNotContain("models", saved, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SettingsStore_KeepsTheChosenModelFileForTheNextRun()
    {
        var path = Path.Combine(_directory, "BethesdaAudioTranscriber", "settings.json");
        Assert.Null(new TranscriberSettingsStore(path).Load().WhisperModelPath);

        await new TranscriberSettingsStore(path).SaveAsync(
            new TranscriberSettings { WhisperModelPath = @"D:\Models\ggml-large-v3.bin" },
            TestContext.Current.CancellationToken);

        Assert.Equal(@"D:\Models\ggml-large-v3.bin", new TranscriberSettingsStore(path).Load().WhisperModelPath);
    }

    [Fact]
    public async Task SettingsStore_AFileThatIsNotSettingsJson_ReadsAsTheDefaults()
    {
        var path = Path.Combine(_directory, "settings.json");
        await File.WriteAllTextAsync(path, "{ \"whisperModelPath\": ", TestContext.Current.CancellationToken);

        Assert.Null(new TranscriberSettingsStore(path).Load().WhisperModelPath);
    }
}
