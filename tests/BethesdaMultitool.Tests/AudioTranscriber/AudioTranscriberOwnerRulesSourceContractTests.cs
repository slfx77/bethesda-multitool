using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.AudioTranscriber;

/// <summary>
///     Owner rules that only the source text can show for the WinUI transcriber, which this test project cannot run:
///     the app downloads nothing, neither it nor the transcript store reads an environment switch, the model check
///     runs before the model loads, and the exports name no model path. The tree is walked without its bin and obj
///     folders, and each scan first proves it read the transcriber's own files.
/// </summary>
public sealed class AudioTranscriberOwnerRulesSourceContractTests
{
    private static readonly string[] DownloadNames =
        ["WhisperGgmlDownloader", "GetGgmlModelAsync", "HttpClient", "WebClient", "System.Net.Http"];

    private static readonly string[] EnvironmentReads =
        ["BMT_WHISPER_MODEL_PATH", "BETHESDA_TRANSCRIPT_STORE", "GetEnvironmentVariable"];

    private static readonly string[] SourceExtensions = [".cs", ".xaml", ".csproj"];

    private static readonly string[] ExpectedSources =
    [
        "Services/WhisperTranscriptionService.cs",
        "Services/WhisperModelCheck.cs",
        "Views/PlaylistView.xaml",
        "Views/PlaylistView.xaml.cs",
        "BethesdaAudioTranscriber.csproj"
    ];

    [Fact]
    public void NoTranscriberSourceMentionsADownloaderOrAnHttpClient()
    {
        var sources = TranscriberSources();

        AssertReadsTheTranscriber(sources);
        Assert.Empty(Mentions(sources, DownloadNames));
    }

    [Fact]
    public void NeitherTheTranscriberNorTheTranscriptStoreReadsAnEnvironmentSwitch()
    {
        var sources = TranscriberSources();
        sources["BethesdaMultitool/Core/Utils/TranscriptSidecarStore.cs"] = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Utils", "TranscriptSidecarStore.cs");

        AssertReadsTheTranscriber(sources);
        Assert.Contains("TranscriptFileName", sources["BethesdaMultitool/Core/Utils/TranscriptSidecarStore.cs"],
            StringComparison.Ordinal);
        Assert.Empty(Mentions(sources, EnvironmentReads));
    }

    [Fact]
    public void TheServiceChecksTheModelBeforeItLoadsIt()
    {
        var service = SourceContract.ReadSource(
            "src", "BethesdaAudioTranscriber", "Services", "WhisperTranscriptionService.cs");

        SourceContract.AssertOrder(service, "WhisperModelCheck.IdentifyAsync(modelFile, ModelName, ct)",
            "WhisperFactory.FromPath(_modelPath)", "ModelIdentity = identity;");
    }

    [Fact]
    public void TranscriptExportsOmitLocalModelAndDataPaths()
    {
        var exports = SourceContract.ReadSource(
            "src", "BethesdaAudioTranscriber", "Services", "TranscriptionFileService.cs");

        Assert.Contains("ModelName,ModelSha256,ModelBytes", exports, StringComparison.Ordinal);
        Assert.DoesNotContain("ModelPath", exports, StringComparison.Ordinal);
        Assert.DoesNotContain("path: {", exports, StringComparison.Ordinal);
        var textExport = SourceContract.Extract(exports, "public static async Task ExportTextAsync(", "\n    }\n");
        Assert.DoesNotContain("project.DataDirectory", textExport, StringComparison.Ordinal);
    }

    private static void AssertReadsTheTranscriber(Dictionary<string, string> sources)
    {
        foreach (var expected in ExpectedSources)
        {
            Assert.True(sources.ContainsKey(expected), $"The scan did not read {expected}.");
        }

        Assert.DoesNotContain(sources.Keys, static path =>
            path.StartsWith("bin/", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("obj/", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Each "file: name" pair in which a source mentions one of <paramref name="names" />.</summary>
    private static List<string> Mentions(Dictionary<string, string> sources, string[] names)
    {
        var mentions = new List<string>();
        foreach (var (path, text) in sources)
        {
            foreach (var name in names)
            {
                if (text.Contains(name, StringComparison.Ordinal))
                {
                    mentions.Add($"{path}: {name}");
                }
            }
        }

        return mentions;
    }

    /// <summary>
    ///     The transcriber's sources keyed by their path below src/BethesdaAudioTranscriber, with '/' separators.
    ///     The bin and obj folders hold build output only and are not entered.
    /// </summary>
    private static Dictionary<string, string> TranscriberSources()
    {
        var root = Path.Combine(SourceContract.RepoRoot, "src", "BethesdaAudioTranscriber");
        var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            foreach (var child in Directory.EnumerateDirectories(directory))
            {
                var name = Path.GetFileName(child);
                if (!name.Equals("bin", StringComparison.OrdinalIgnoreCase) &&
                    !name.Equals("obj", StringComparison.OrdinalIgnoreCase))
                {
                    pending.Push(child);
                }
            }

            foreach (var file in Directory.EnumerateFiles(directory))
            {
                if (SourceExtensions.Contains(Path.GetExtension(file), StringComparer.OrdinalIgnoreCase))
                {
                    var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                    sources[relative] = SourceContract.ReadSourceFile(file);
                }
            }
        }

        return sources;
    }
}
