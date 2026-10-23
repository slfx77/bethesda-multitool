using System.Collections;
using System.CommandLine;
using System.Text;
using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Operations;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Discriminates catalog byte compatibility, destination races and source-last failed publication with tiny inputs.</summary>
public sealed class DialogueAudioCatalogPublicationTests
{
    private static readonly AudioCatalogRow Row = new("voice.wav", "voices.bsa", "A.esm", "Male", 0x1234, 1,
        "matched", false, [new("A.esm", 42, "Hello")], []);

    /// <summary>The new publisher keeps the existing literal UTF-8 format, order and listening-review state.</summary>
    /// <param name="format">Each existing report format.</param>
    [Theory]
    [InlineData("json")]
    [InlineData("csv")]
    public async Task CompleteOutputPreservesLiteralBytes(string format)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var path = Path.Combine(directory.Path, "catalog." + format);
        await DialogueAudioCatalogCommand.PublishFileAsync(path, format, [Row], static _ => { },
            TestContext.Current.CancellationToken);
        const string json = """
            {
              "schemaVersion": 1,
              "entries": [
                {
                  "path": "voice.wav",
                  "source": "voices.bsa",
                  "plugin": "A.esm",
                  "voiceType": "Male",
                  "originalInfoFormId": "00001234",
                  "responseNumber": 1,
                  "state": "matched",
                  "ambiguousAudio": false,
                  "listeningReview": "Pending",
                  "matches": [
                    {
                      "source": "A.esm",
                      "offset": 42,
                      "text": "Hello"
                    }
                  ],
                  "lipPaths": []
                }
              ]
            }
            """;
        const string header = "Path,Source,Plugin,VoiceType,OriginalInfoFormID,ResponseNumber,State,AmbiguousAudio,RecordSource,RecordOffset,Text,LipPaths,ListeningReview\n";
        var csv = header + "voice.wav,voices.bsa,A.esm,Male,00001234,1,matched,false,A.esm,42,Hello,,Pending" + Environment.NewLine;
        var expected = Encoding.UTF8.GetBytes(format == "json" ? json.ReplaceLineEndings(Environment.NewLine) : csv);
        Assert.Equal(expected, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.Empty(Directory.GetFiles(directory.Path, "*.tmp"));
    }

    /// <summary>Strict CSV UTF-8 rejects malformed authored text without publishing a replacement character.</summary>
    [Fact]
    public async Task CsvInvalidSurrogateNeverPublishesFinalFile()
    {
        using var directory = new CliExeRunner.TempDirectory();
        var path = Path.Combine(directory.Path, "catalog.csv");
        await Assert.ThrowsAsync<EncoderFallbackException>(() => DialogueAudioCatalogCommand.PublishFileAsync(
            path, "csv", [Row with { Path = "\uD800" }], static _ => { }, TestContext.Current.CancellationToken));
        Assert.Empty(Directory.GetFiles(directory.Path));
    }

    /// <summary>The actual command graph preserves settled file, stdout, existing-file and cancellation outcomes.</summary>
    /// <param name="format">Each existing report format.</param>
    [Theory]
    [InlineData("json")]
    [InlineData("csv")]
    public async Task ActualCommandPublishesEmptyCatalogAndPreservesSettledOutcomes(string format)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var source = Path.Combine(directory.Path, "source");
        Directory.CreateDirectory(Path.Combine(source, "sound", "voice"));
        var path = Path.Combine(directory.Path, "catalog." + format);
        var command = DialogueAudioCatalogCommand.Create();
        var parsed = command.Parse([source, "--format", format, "--output", path]);
        Assert.Empty(parsed.Errors);
        var configuration = new InvocationConfiguration { Output = TextWriter.Null, Error = TextWriter.Null };
        Assert.True(configuration.EnableDefaultExceptionHandler);
        Assert.Equal(0, await parsed.InvokeAsync(configuration, TestContext.Current.CancellationToken));
        var expected = Encoding.UTF8.GetBytes(format == "json"
            ? "{\n  \"schemaVersion\": 1,\n  \"entries\": []\n}".ReplaceLineEndings(Environment.NewLine)
            : "Path,Source,Plugin,VoiceType,OriginalInfoFormID,ResponseNumber,State,AmbiguousAudio,RecordSource,RecordOffset,Text,LipPaths,ListeningReview\n");
        Assert.Equal(expected, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.Equal(1, await parsed.InvokeAsync(configuration, TestContext.Current.CancellationToken));
        Assert.Equal(expected, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        var stdout = command.Parse([source, "--format", format]);
        Assert.Empty(stdout.Errors);
        Assert.Equal(0, await stdout.InvokeAsync(configuration, TestContext.Current.CancellationToken));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();
        var canceled = command.Parse([source, "--format", format, "--output", path + ".canceled"]);
        Assert.Empty(canceled.Errors);
        Assert.Equal(130, await canceled.InvokeAsync(configuration, cancellation.Token));
        Assert.Equal(path, Assert.Single(Directory.GetFiles(directory.Path)));
    }

    /// <summary>A late independent destination survives no-overwrite publication; the owned stage is removed.</summary>
    /// <param name="format">Each existing report format.</param>
    [Theory]
    [InlineData("json")]
    [InlineData("csv")]
    public async Task LateDestinationWinsWithoutReplacement(string format)
    {
        using var directory = new CliExeRunner.TempDirectory();
        var path = Path.Combine(directory.Path, "catalog." + format);
        byte[] original = [11, 17, 23];
        var rows = new TriggerRows(() => WriteWinner(path, original));
        await Assert.ThrowsAsync<IOException>(() => DialogueAudioCatalogCommand.PublishFileAsync(path, format, rows,
            static _ => { }, TestContext.Current.CancellationToken));
        Assert.Equal(original, await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken));
        Assert.Equal(path, Assert.Single(Directory.GetFiles(directory.Path)));
    }

    /// <summary>Interrupted serialization never leaves the final file and does not remove another producer's stale partial.</summary>
    /// <param name="format">Each existing report format.</param>
    /// <param name="cancel">Whether the primary serializer failure is cooperative cancellation.</param>
    [Theory]
    [InlineData("json", false)]
    [InlineData("csv", false)]
    [InlineData("json", true)]
    [InlineData("csv", true)]
    public async Task InterruptedSerializationPreservesOriginalFailureAndUnrelatedPartial(string format, bool cancel)
    {
        using var directory = new CliExeRunner.TempDirectory();
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var path = Path.Combine(directory.Path, "catalog." + format);
        var stale = path + ".partial";
        byte[] original = [31, 37, 41];
        await File.WriteAllBytesAsync(stale, original, TestContext.Current.CancellationToken);
        Exception primary = cancel ? new OperationCanceledException(cancellation.Token) : new IOException("catalog producer failed");
        var rows = new TriggerRows(() =>
        {
            if (cancel)
            {
                cancellation.Cancel();
            }
            throw primary;
        });
        var failure = await Record.ExceptionAsync(() => DialogueAudioCatalogCommand.PublishFileAsync(path, format, rows,
            static _ => { }, cancellation.Token));
        Assert.Same(primary, failure);
        Assert.False(File.Exists(path));
        Assert.Equal(original, await File.ReadAllBytesAsync(stale, TestContext.Current.CancellationToken));
        Assert.Equal(stale, Assert.Single(Directory.GetFiles(directory.Path)));
    }

    /// <summary>The actual catalog helper captures a declared failed output before its original browse source is released.</summary>
    /// <param name="format">Each existing report format.</param>
    [Theory]
    [InlineData("json")]
    [InlineData("csv")]
    public async Task PendingOutputRetiresBeforeOriginalBrowseSource(string format)
    {
        using var directory = new CliExeRunner.TempDirectory();
        List<string> events = [];
        var output = new Owner("output", events) { FailuresRemaining = 1 };
        var source = new Owner("source", events);
        var primary = new IOException("catalog producer with a declared pending output");
        primary.Data[StagedStreamExport.OutputRetirementDataKey] = output;
        var rows = new TriggerRows(() => throw primary);
        var failure = await Record.ExceptionAsync(() => AssetExportWorkflow.RunAsync(() => source, async capture =>
        {
            await DialogueAudioCatalogCommand.PublishFileAsync(Path.Combine(directory.Path, "catalog." + format),
                format, rows, capture, TestContext.Current.CancellationToken);
            return 0;
        }, TestContext.Current.CancellationToken));
        Assert.NotNull(failure);
        IEnumerable<Exception> causes = failure is AggregateException aggregate ? aggregate.Flatten().InnerExceptions : [failure];
        Assert.Contains(causes, cause => ReferenceEquals(cause, primary));
        Assert.False(source.Retired);
        var retirement = Assert.IsAssignableFrom<IAsyncDisposable>(failure.Data[AssetExportWorkflow.RetirementDataKey]);
        await retirement.DisposeAsync();
        Assert.True(output.Retired);
        Assert.True(source.Retired);
        Assert.Equal("source", events[^1]);
        Assert.Empty(Directory.GetFiles(directory.Path));
    }

    /// <summary>Runs synchronously inside the producer after Shared has admitted its unique stage.</summary>
    private static void WriteWinner(string path, byte[] bytes) => File.WriteAllBytes(path, bytes);

    private sealed class TriggerRows(Action action) : IReadOnlyList<AudioCatalogRow>
    {
        public int Count => 1;
        public AudioCatalogRow this[int index] => index == 0 ? Row : throw new ArgumentOutOfRangeException(nameof(index));
        public IEnumerator<AudioCatalogRow> GetEnumerator() { action(); yield return Row; }
        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private sealed class Owner(string name, List<string> events) : IAsyncDisposable
    {
        internal int FailuresRemaining { get; set; }
        internal bool Retired { get; private set; }
        public ValueTask DisposeAsync()
        {
            events.Add(name);
            if (FailuresRemaining-- > 0) return ValueTask.FromException(new IOException(name + " cleanup failed"));
            Retired = true;
            return ValueTask.CompletedTask;
        }
    }
}
