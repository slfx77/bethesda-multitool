using System.Globalization;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.CLI.Commands.Esm;
using BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Starfield's voice files carry no INFO in their names: <c>00f24821.wem</c> is the low 24 bits of the media number
///     its response's TRDA holds, in the voice folder of the plugin the number's high byte names.
/// </summary>
[Collection(GlobalAnsiConsoleGroup.Name)]
public sealed class StarfieldVoiceLineTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-starfield-voice-").FullName;

    public void Dispose()
    {
        Directory.Delete(_folder, recursive: true);
    }

    /// <summary>
    ///     A media number finds its file by the 24 bits the name holds, in one plugin's folder and in every voice that
    ///     speaks it, and the candidates take the INFO and response the caller read. An INFO of zero finds nothing.
    /// </summary>
    [Fact]
    public void AMediaNumberFindsItsVoiceFiles()
    {
        var index = DialogueAudioIndex.Create([
            Entry("starfield.esm", "femaleeventoned", "005f6e59.wem"),
            Entry("starfield.esm", "maleold", "005F6E59.WEM"),
            Entry("shatteredspace.esm", "maleold", "005f6e59.wem"), Entry("starfield.esm", "maleold", "005f6e5a.wem"),
            Entry("starfield.esm", "maleold", "client_added_line_01.wem"),
            Entry("starfield.esm", "maleold", "5f6e59.wem")], TestContext.Current.CancellationToken);
        var identity = new DialogueAudioIdentity("Starfield.esm", 0x22B3FA, 1) { MediaId = 0x005F6E59 };

        var found = index.Resolve(identity);

        Assert.Empty(index.Entries);
        Assert.Equal(4, index.MediaEntries.Count());
        Assert.Equal(["shatteredspace.esm", "starfield.esm"], index.Plugins);
        Assert.Equal(["femaleeventoned", "maleold"], found.Candidates.Select(static voice => voice.VoiceType));
        Assert.All(found.Candidates, static voice => Assert.Equal((0x22B3FAu, (byte)1, 0x5F6E59u),
            (voice.OriginalInfoFormId, voice.ResponseNumber, voice.MediaId)));
        Assert.Equal(DialogueAudioMatchState.Resolved, index.Resolve(identity with { VoiceType = "MaleOld" }).State);
        var addOn = identity with { Plugin = "ShatteredSpace.esm", MediaId = 0x015F6E59 };
        Assert.Equal("shatteredspace.esm", Assert.Single(index.Resolve(addOn).Candidates).Plugin);
        Assert.Equal(DialogueAudioMatchState.Missing, index.Resolve(identity with { MediaId = null }).State);
        Assert.Equal(DialogueAudioMatchState.Missing, index.Resolve(new("Starfield.esm", 0, 0)).State);
    }

    /// <summary>
    ///     The number's high byte is a master slot: zero is the first master, the next is the plugin itself, and so is
    ///     every slot past the list, where a medium (0xFD) and a small (0xFE) plugin number their own.
    /// </summary>
    /// <param name="media">The media number.</param>
    /// <param name="expected">The plugin whose folder holds the file.</param>
    [Theory]
    [InlineData(0x00F24821u, "Starfield.esm")]
    [InlineData(0x01F24821u, "SFBGS003.esm")]
    [InlineData(0xFD5B0FE7u, "SFBGS003.esm")]
    [InlineData(0xFE60F139u, "SFBGS003.esm")]
    public void TheHighByteNamesThePlugin(uint media, string expected)
    {
        Assert.Equal(expected, DialogueAudioIndex.MediaOwner(media, ["Starfield.esm", "SFBGS003.esm"]));
    }

    /// <summary>
    ///     The catalog joins each file to the responses that name it: one response gives its INFO and text, two leave
    ///     it ambiguous, none is an orphan of a supplied plugin or a file of a plugin that was not given. A record
    ///     whose slot the header does not list is left out unless the plugin is medium or small.
    /// </summary>
    [Fact]
    public void TheCatalogJoinsFilesToLines()
    {
        var token = TestContext.Current.CancellationToken;
        var records = DialogueAudioCatalog.Records("Starfield.esm", ["Starfield.esm"],
        [
            Info(0x22B3FA, 100, (0x5F6E59, "Thank you for listening."), (0x5F6E5A, "Goodbye.")),
            Info(0x22B3FB, 200, (0x5F6E5B, "First.")), Info(0x22B3FC, 300, (0x5F6E5B, "Second.")),
            Info(0x0522B3FD, 400, (0x5F6E5C, "Another plugin's slot."))
        ]).Concat(DialogueAudioCatalog.Records("SFBGS003.esm", ["Starfield.esm", "SFBGS003.esm"],
            [Info(0xFD00F551, 500, (0xFD5B0FE7, "A medium plugin's line."))])).ToArray();

        var rows = DialogueAudioCatalog.Build([
            Entry("starfield.esm", "maleold", "005f6e59.wem"), Entry("starfield.esm", "maleold", "005f6e5b.wem"),
            Entry("starfield.esm", "maleold", "005f6e5c.wem"), Entry("sfbgs003.esm", "maleold", "005b0fe7.wem"),
            Entry("sfbgs00d.esm", "maleold", "005f6e59.wem"), Entry("starfield.esm", "maleold", "greeting.wem")],
            records, ["Starfield.esm", "SFBGS003.esm"], token);

        Assert.Equal(
        [
            ("005b0fe7.wem", "matched", 0xFD00F551u, 0x5B0FE7u, "A medium plugin's line."),
            ("005f6e59.wem", "unavailable-plugin", null, 0x5F6E59u, ""),
            ("005f6e59.wem", "matched", 0x22B3FAu, 0x5F6E59u, "Thank you for listening."),
            ("005f6e5b.wem", "ambiguous", null, 0x5F6E5Bu, "First.|Second."),
            ("005f6e5c.wem", "unmatched-media", null, 0x5F6E5Cu, ""),
            ("greeting.wem", "unparsed-name", null, null, "")
        ], rows.Select(static row => (Path.GetFileName(row.Path), row.State, row.OriginalInfoFormId, row.MediaId,
            string.Join('|', row.Matches.Select(static match => match.Text)))));
        Assert.All(rows, static row => Assert.Null(row.ResponseNumber));
        Assert.All(rows, static row => Assert.False(row.AmbiguousAudio));
        Assert.Equal(4, records.Length);
    }

    /// <summary>
    ///     <c>dialogue audio --media</c> finds and copies the file; the number replaces the INFO and the response, so
    ///     both at once, half of one or none is refused, as is a number that is not hexadecimal.
    /// </summary>
    /// <param name="line">The identity's options, as typed.</param>
    /// <param name="expected">The exit code.</param>
    /// <param name="text">What the command says.</param>
    [Theory]
    [InlineData("--media 0x005F6E59", 0, "resolved")]
    [InlineData("--media 5f6e5a", 3, "missing")]
    [InlineData("--media 0x005F6E59 --info 0x22B3FA --response 1", 1, "takes the place")]
    [InlineData("--info 0x22B3FA", 1, "Give --info and --response")]
    [InlineData("", 1, "Give --info and --response")]
    [InlineData("--media greeting", 1, "--media must be")]
    [InlineData("--info zz --response 1", 1, "--info must be")]
    public async Task TheCommandTakesAMediaNumber(string line, int expected, string text)
    {
        ArgumentNullException.ThrowIfNull(line);
        var token = TestContext.Current.CancellationToken;
        var voices = Directory.CreateDirectory(
            Path.Combine(_folder, "Data", "sound", "voice", "starfield.esm", "maleold"));
        await File.WriteAllBytesAsync(Path.Combine(voices.FullName, "005f6e59.wem"), [1, 2, 3], token);
        var output = Path.Combine(_folder, "out");

        var (exitCode, said) = await SayAsync([Path.Combine(_folder, "Data"), "--plugin", "Starfield.esm",
            "-o", output, .. line.Split(' ', StringSplitOptions.RemoveEmptyEntries)], token);

        Assert.True(expected == exitCode, said);
        Assert.Contains(text, said, StringComparison.Ordinal);
        var written = Directory.Exists(output)
            ? Directory.GetFiles(output, "*.wem", SearchOption.AllDirectories)
            : [];
        Assert.Equal(expected == 0 ? 1 : 0, written.Length);
    }

    /// <summary>The JSON catalog names a Starfield row's media number and writes none for another game's row.</summary>
    [Fact]
    public async Task TheJsonCatalogNamesTheMediaNumber()
    {
        var token = TestContext.Current.CancellationToken;
        var path = Path.Combine(_folder, "catalog.json");
        var row = new AudioCatalogRow("a.wem", "voices.ba2", "Starfield.esm", "maleold", 0x22B3FA, null, "matched",
            false, [], [])
        {
            MediaId = 0x5F6E59
        };

        await DialogueAudioCatalogCommand.PublishFileAsync(path, "json", [row, row with { MediaId = null }],
            static _ => { }, token);

        using var json = JsonDocument.Parse(await File.ReadAllBytesAsync(path, token));
        var entries = json.RootElement.GetProperty("entries");
        Assert.Equal("005F6E59", entries[0].GetProperty("mediaId").GetString());
        Assert.False(entries[1].TryGetProperty("mediaId", out _));
    }

    /// <summary>Runs <c>dialogue audio</c> and returns its exit code and what it wrote to either stream.</summary>
    private static async Task<(int ExitCode, string Said)> SayAsync(string[] arguments, CancellationToken token)
    {
        await using var text = new StringWriter(CultureInfo.InvariantCulture);
        var (previousOut, previousError) = (Console.Out, Console.Error);
        try
        {
            Console.SetOut(text);
            Console.SetError(text);
            var (exitCode, _) = await SemanticTes3CommandInvoker.InvokeAsync(DialogueAudioCommand.Create(), arguments,
                token);
            return (exitCode, text.ToString());
        }
        finally
        {
            Console.SetOut(previousOut);
            Console.SetError(previousError);
        }
    }

    private static GameFileEntry Entry(string plugin, string voice, string file) =>
        new($"sound/voice/{plugin}/{voice}/{file}", 64, "voices.ba2");

    private static DialogueRecord Info(uint formId, long offset, params (uint Media, string Text)[] lines) => new()
    {
        FormId = formId,
        Offset = offset,
        Responses =
        [
            .. lines.Select(static line => new DialogueResponse
            {
                Text = line.Text, Starfield = new StarfieldResponseData(0, line.Media, 0f)
            })
        ]
    };
}
