using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Spectre.Console;
using Spectre.Console.Rendering;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     DIALOGUE-CLI-MARKUP: the dialogue commands print a record's own text through Spectre.Console, which reads a cell
///     as markup. On November 20, 2026 `dialogue topic` on New Vegas topics 0x000BE414 and 0x00129A25 ended with
///     "Encountered malformed markup tag at position 15" on the Flags cell's " [TopLevel]". Each case builds the cell,
///     constructs it as Spectre markup and renders it on a console without ANSI; the near miss is the text as HEAD
///     passed it (unescaped), which throws or renders differently, so every case can fail.
/// </summary>
public sealed class DialogueCliMarkupTests
{
    private const uint GsRingo = 0x00104C7C;
    private const uint Goodsprings = 0x00104C66;

    [Theory]
    [InlineData("[")]
    [InlineData("]")]
    [InlineData("[/]")]
    [InlineData("[[")]
    [InlineData("]]")]
    [InlineData("[TopLevel]")]
    [InlineData("A lone bracket at the end [")]
    [InlineData("[Speech 30] I could help you with that.")]
    public void A_literal_cell_renders_its_text_where_the_raw_text_does_not(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var cell = DialogueCliMarkup.Literal(text);

        Assert.Equal(text, Render(new Markup(cell)));
        // Near miss: HEAD's cell, the text itself.
        Assert.True(RawFailsOrDiffers(text), text);
    }

    [Fact]
    public void Text_without_brackets_is_returned_unchanged()
    {
        // The words of New Vegas topic 0x00105CFE, which HEAD printed, and every other printable ASCII character: the
        // literal cell is the same string, so a cell without brackets prints byte for byte as before.
        var everyOther = string.Concat(Enumerable.Range(32, 95).Select(code => (char)code)
            .Where(character => character is not ('[' or ']')));
        string[] texts = ["You need a hired gun. I'm available.", everyOther];

        foreach (var text in texts)
        {
            Assert.Equal(text, DialogueCliMarkup.Literal(text));
            Assert.Equal(text, Render(new Markup(text)));
        }
    }

    [Fact]
    public void Null_and_empty_text_give_an_empty_cell()
    {
        Assert.Equal("", DialogueCliMarkup.Literal(null));
        Assert.Equal("", DialogueCliMarkup.Literal(""));
        Assert.Equal("", Render(new Markup(DialogueCliMarkup.Literal(null))));
    }

    [Theory]
    [InlineData(0x00, "0x00")]
    [InlineData(0x01, "0x01 [Rumors]")]
    [InlineData(0x02, "0x02 [TopLevel]")]
    [InlineData(0x03, "0x03 [Rumors] [TopLevel]")]
    [InlineData(0x06, "0x06 [TopLevel]")]
    public void The_topic_Flags_cell_prints_the_stored_byte_and_its_marks(int flags, string expected)
    {
        ArgumentNullException.ThrowIfNull(expected);

        var cell = DialogueCliMarkup.TopicFlags(new DialogTopicRecord { Flags = (byte)flags });

        Assert.Equal(expected, Render(new Markup(cell)));
        // Near miss: HEAD built this same text and passed it as markup; with a mark set it throws (0x00 is the
        // control: no mark, the same text as before).
        Assert.Equal((flags & 0x03) != 0, RawFailsOrDiffers(expected));
    }

    [Fact]
    public void The_topic_table_of_a_topic_without_brackets_prints_as_before()
    {
        // New Vegas topic 0x00105CFE as the November 20 look printed it; the expected table is built the way HEAD
        // built it, cell for cell.
        var topic = new DialogTopicRecord
        {
            FormId = 0x00105CFE,
            EditorId = "VFreeformGoodspringsGSRingoTopic006",
            FullName = "You need a hired gun. I'm available.",
            QuestFormId = Goodsprings,
            Priority = 50f,
            ResponseCount = 1,
            Offset = 0xE01FB5F
        };
        var names = new Dictionary<uint, string> { [Goodsprings] = "VFreeformGoodsprings" };
        var head = TwoColumns(TableBorder.Rounded);
        head.AddRow("FormID", "0x00105CFE");
        head.AddRow("EditorID", "VFreeformGoodspringsGSRingoTopic006");
        head.AddRow("Display Name", "You need a hired gun. I'm available.");
        head.AddRow("Type", "Topic");
        head.AddRow("Flags", "0x00");
        head.AddRow("Speaker", "(none)");
        head.AddRow("Quest", "0x00104C66 (VFreeformGoodsprings)");
        head.AddRow("Priority", $"{50f:F1}");
        head.AddRow("Response Count", "1");
        head.AddRow("Offset", "0xE01FB5F");
        head.AddRow("Endianness", "Little-Endian (PC)");

        Assert.Equal(Render(head), Render(DialogueCommand.BuildTopicTable(topic, names)));
    }

    [Fact]
    public void The_topic_table_prints_stored_brackets_and_the_Flags_marks()
    {
        var topic = new DialogTopicRecord
        {
            FormId = 0x000BE414,
            EditorId = "[Draft]Topic",
            FullName = "[Speech 30] I could help.",
            Flags = 0x03,
            QuestFormId = Goodsprings
        };
        var names = new Dictionary<uint, string> { [Goodsprings] = "[Q]Goodsprings" };

        var printed = Render(DialogueCommand.BuildTopicTable(topic, names));

        Assert.Contains("[Draft]Topic", printed, StringComparison.Ordinal);
        Assert.Contains("[Speech 30] I could help.", printed, StringComparison.Ordinal);
        Assert.Contains("0x03 [Rumors] [TopLevel]", printed, StringComparison.Ordinal);
        Assert.Contains("0x00104C66 ([Q]Goodsprings)", printed, StringComparison.Ordinal);
        // Near miss: HEAD's Flags cell, which ended the command (the look's exception).
        var headTable = TwoColumns(TableBorder.Rounded);
        Assert.NotNull(Record.Exception(() => headTable.AddRow("Flags", "0x03 [Rumors] [TopLevel]")));
    }

    [Fact]
    public void An_INFO_without_brackets_prints_its_rows_as_before()
    {
        // INFO 0x00105D05 of topic 0x00105CFE as the look printed it, rows built the way HEAD built them.
        var info = new DialogueRecord
        {
            FormId = 0x00105D05,
            SpeakerFormId = GsRingo,
            Responses = [new DialogueResponse { ResponseNumber = 1, Text = "All I've got left on me are a handful." }]
        };
        var names = new Dictionary<uint, string> { [GsRingo] = "GSRingo" };
        var head = TwoColumns(TableBorder.Simple);
        head.AddRow("FormID", "0x00105D05");
        head.AddRow("EditorID", "(none)");
        head.AddRow("Speaker", "0x00104C7C (GSRingo)");
        head.AddRow("Response #1", "All I've got left on me are a handful.");

        var table = TwoColumns(TableBorder.Simple);
        DialogueCommand.AddInfoRecordRows(table, info, BethesdaGame.FalloutNewVegas, names);

        Assert.Equal(Render(head), Render(table));
    }

    [Fact]
    public void An_INFO_prints_a_bracketed_prompt_response_and_names_with_their_brackets()
    {
        var info = new DialogueRecord
        {
            FormId = 0x00105D05,
            EditorId = "[Cut]Info",
            SpeakerFormId = GsRingo,
            PromptText = "[Speech 30] You owe me.",
            Responses =
            [
                new DialogueResponse { ResponseNumber = 1, Text = "[SUCCEEDED] Fine, fine." },
                new DialogueResponse
                {
                    ResponseNumber = 2, Text = "Plain words.", EmotionType = 1, EmotionValue = 50, SoundFormId = 0x10
                }
            ]
        };
        var names = new Dictionary<uint, string> { [GsRingo] = "[GS]Ringo", [0x10] = "[Snd]" };
        var table = TwoColumns(TableBorder.Simple);

        DialogueCommand.AddInfoRecordRows(table, info, BethesdaGame.FalloutNewVegas, names);
        var printed = Render(table);

        Assert.Contains("[Cut]Info", printed, StringComparison.Ordinal);
        Assert.Contains("0x00104C7C ([GS]Ringo)", printed, StringComparison.Ordinal);
        Assert.Contains("[Speech 30] You owe me.", printed, StringComparison.Ordinal);
        Assert.Contains("[SUCCEEDED] Fine, fine.", printed, StringComparison.Ordinal);
        // The code's own styling stays markup: the emotion and sound notes print without their [dim] tags.
        Assert.Contains("Plain words. (Emotion: Anger, Value: 50) (Sound: 0x00000010 [Snd])", printed,
            StringComparison.Ordinal);
        Assert.DoesNotContain("[dim]", printed, StringComparison.Ordinal);
        // Near miss: HEAD's prompt cell, the text itself.
        Assert.True(RawFailsOrDiffers("[Speech 30] You owe me."));
    }

    /// <summary>
    ///     What the user typed reaches MarkupLine's format arguments, which Spectre does not escape. `dialogue
    ///     provenance` checks the FormID and then the path before it reads anything, so the shipped CLI reaches both
    ///     lines with no file at all. Near miss: HEAD passed the text as markup and ended with an unhandled exception.
    /// </summary>
    [Theory]
    [InlineData("[x]", "missing.dmp", "Invalid FormID: [x]")]
    [InlineData("0x10", "[missing].dmp", "File not found: [missing].dmp")]
    public async Task Dialogue_provenance_prints_a_typed_FormID_and_path_with_their_brackets(string formId,
        string input, string expected)
    {
        ArgumentNullException.ThrowIfNull(formId);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(expected);
        using var directory = CliExeRunner.CreateTempDirectory();

        var result = await CliExeRunner.RunAsync(["dialogue", "provenance", input, formId],
            TestContext.Current.CancellationToken, workingDirectory: directory.Path);

        Assert.True(result.ExitCode == 0, result.Describe());
        Assert.Contains(expected, result.StandardOutput + result.StandardError, StringComparison.Ordinal);
        Assert.DoesNotContain("Unhandled exception", result.StandardError, StringComparison.Ordinal);
    }

    [Fact]
    public void StarfieldTopicAndInfo_RenderNativeFieldsAndSharedText()
    {
        var topic = new DialogTopicRecord
        {
            TopicType = 2,
            CategoryGame = BethesdaGame.Starfield,
            StarfieldSubtype = 42,
            Subtype4CC = "SCEN",
            TopicFlags = 3
        };
        var rendered = Render(DialogueCommand.BuildTopicTable(topic, []));
        Assert.Contains("Scene", rendered, StringComparison.Ordinal);
        Assert.Contains("SCEN", rendered, StringComparison.Ordinal);
        Assert.Contains("0x03", rendered, StringComparison.Ordinal);
        Assert.DoesNotContain("Rumors", rendered, StringComparison.Ordinal);

        var owner = new DialogueRecord { FormId = 101, SharedInfoFormId = 202 };
        var source = new DialogueRecord
        {
            FormId = 202,
            Responses = [new DialogueResponse { Text = "A [stored] line", Starfield = new(0x44, 0xB000, 0.5f) }]
        };
        var records = new RecordCollection { Game = BethesdaGame.Starfield, Dialogues = [source, owner] };
        var targets = StarfieldSharedResponses.Index(records, [owner]);
        var table = TwoColumns(TableBorder.Simple);
        DialogueCommand.AddInfoRecordRows(table, owner, records.Game, new() { [0x44] = "[Emotion]" }, targets);
        rendered = Render(table);
        Assert.Contains("Shared INFO (DNAM)", rendered, StringComparison.Ordinal);
        Assert.Contains("0x000000CA", rendered, StringComparison.Ordinal);
        Assert.Contains("Response #1", rendered, StringComparison.Ordinal);
        Assert.Contains("A [stored] line", rendered, StringComparison.Ordinal);
        Assert.Contains("[Emotion] (0x00000044)", rendered, StringComparison.Ordinal);
        Assert.Contains("0x0000B000", rendered, StringComparison.Ordinal);
        Assert.Empty(owner.Responses);

        var rows = DialogueRecordDetailBuilder.BuildRecordDetailRows(source, null, id => "emotion", id => "speaker",
            game: BethesdaGame.Starfield);
        Assert.Contains(rows, row => row.Label == "Response Emotion Keyword" && row.LinkFormId == 0x44);
        Assert.Contains(rows, row => row.Label == "Response WEM File ID" && row.LinkFormId is null);
        Assert.DoesNotContain(rows, row => row.Label is "Response Emotion" or "Response Number");
    }

    [Fact]
    public void StarfieldNpc_FindsLocalizedNameAndEditorId()
    {
        var records = new RecordCollection
        {
            Game = BethesdaGame.Starfield,
            FormIdToEditorId = new() { [2] = "CF_HuanDaiyu", [3] = "FallbackNpc" },
            FormIdToDisplayName = new() { [2] = "Huan Daiyu", [3] = "" }
        };
        var names = DialogueCommand.DialogueNames(records, new() { [2] = "CF_HuanDaiyu" });
        Assert.Equal("Huan Daiyu", names[2]);
        Assert.Equal("FallbackNpc", names[3]);
        Assert.True(DialogueTreeCommand.SpeakerMatches(2, "n dai", names, records));
        Assert.True(DialogueTreeCommand.SpeakerMatches(2, "cf_huan", names, records));
        Assert.False(DialogueTreeCommand.SpeakerMatches(4, "Huan", names, records));
    }

    private static Table TwoColumns(TableBorder border)
    {
        var table = new Table().Border(border).HideHeaders();
        table.AddColumn("Property");
        table.AddColumn("Value");
        return table;
    }

    /// <summary>True when <paramref name="raw" /> passed as markup throws or renders other text than itself.</summary>
    private static bool RawFailsOrDiffers(string raw)
    {
        string? rendered = null;
        var error = Record.Exception(() => rendered = Render(new Markup(raw)));
        return error is not null || !string.Equals(rendered, raw, StringComparison.Ordinal);
    }

    private static string Render(IRenderable renderable)
    {
        using var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Out = new AnsiConsoleOutput(writer),
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No
        });
        console.Profile.Width = 240;
        console.Write(renderable);
        return writer.ToString();
    }
}
