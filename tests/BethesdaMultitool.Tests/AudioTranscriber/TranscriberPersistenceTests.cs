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
    public async Task SameVoiceAndResponseInTheSameArchive_ReloadsOnlyTheExactRecording()
    {
        const string firstFile = "vms47_juliefarkasjerry_0014c473_1.ogg";
        const string otherFile = "vfreeformf_juliefarkasjerr_0014c473_1.ogg";
        const string sharedKey = "femaleadult11|0014C473_1";
        var project = new TranscriptionProject();
        project.Entries[sharedKey] = new TranscriptionEntry { Text = "Earlier ambiguous text", Source = "manual" };
        var first = Voice(firstFile, "original");
        var other = Voice(otherFile, "original");

        TranscriptionFileService.ApplyToEntries(project, [first, other]);

        Assert.Null(first.SubtitleText);
        Assert.Null(other.SubtitleText);
        Assert.NotEqual(first.ProjectKey, other.ProjectKey);
        var model = new WhisperModelIdentity("ggml-large-v3.bin", LargeV3Sha256, 3_095_033_483);
        project.Entries[first.ProjectKey] = new TranscriptionEntry
        {
            Text = "Only this original recording",
            Source = "whisper",
            VoiceType = first.VoiceType,
            WhisperModel = model
        };

        var serialized = JsonSerializer.Serialize(project, TranscriptionJsonContext.Default.TranscriptionProject);
        var reopened = JsonSerializer.Deserialize(serialized, TranscriptionJsonContext.Default.TranscriptionProject);
        Assert.NotNull(reopened);
        first = Voice(firstFile, "moved");
        other = Voice(otherFile, "moved");
        TranscriptionFileService.ApplyToEntries(reopened, [other, first]);

        Assert.Equal("Only this original recording", first.SubtitleText);
        Assert.Null(other.SubtitleText);
        Assert.Equal("Earlier ambiguous text", reopened.Entries[sharedKey].Text);
        Assert.Equal(model, reopened.Entries[first.ProjectKey].WhisperModel);
        Assert.DoesNotContain("original", first.ProjectKey, StringComparison.OrdinalIgnoreCase);

        var csv = Path.Combine(_directory, "transcripts.csv");
        await TranscriptionFileService.ExportCsvAsync(csv, reopened, [first, other],
            ct: TestContext.Current.CancellationToken);
        var rows = await File.ReadAllLinesAsync(csv, TestContext.Current.CancellationToken);
        Assert.Contains(rows, row => row.StartsWith(first.BsaPath + ",0014C473,", StringComparison.Ordinal) &&
                                     row.Contains("Only this original recording", StringComparison.Ordinal));
        Assert.DoesNotContain(rows, row => row.StartsWith(other.BsaPath, StringComparison.Ordinal));
        Assert.Contains(rows, row => row.StartsWith(",0014C473,", StringComparison.Ordinal) &&
                                     row.Contains("Earlier ambiguous text", StringComparison.Ordinal));

        static VoiceFileEntry Voice(string name, string folder) => new()
        {
            FormId = 0x0014C473,
            ResponseIndex = 1,
            VoiceType = "femaleadult11",
            BsaFilePath = Path.Combine(folder, "Fallout - Voices1.bsa"),
            BsaPath = $@"sound\voice\falloutnv.esm\femaleadult11\{name}"
        };
    }

    [Fact]
    public void AUniqueLegacyResponse_KeepsItsTranscriptAndMigratesToTheVoiceKey()
    {
        const string legacyKey = "0017511D_1";
        var project = new TranscriptionProject();
        project.Entries[legacyKey] = new TranscriptionEntry { Text = "Saved before voice keys", Source = "manual" };
        var voice = new VoiceFileEntry
        {
            FormId = 0x0017511D,
            ResponseIndex = 1,
            VoiceType = "maleadult07",
            BsaFilePath = "Fallout - Voices1.bsa",
            BsaPath = @"sound\voice\falloutnv.esm\maleadult07\genericadult_barterexit_0017511d_1.ogg"
        };

        TranscriptionFileService.ApplyToEntries(project, [voice]);

        Assert.Equal("Saved before voice keys", voice.SubtitleText);
        Assert.Equal("maleadult07|0017511D_1", voice.ProjectKey);
        Assert.Equal(voice.ProjectKey, Assert.Single(project.Entries).Key);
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
