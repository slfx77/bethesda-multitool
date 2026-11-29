using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Minidump;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;
using static BethesdaMultitool.Tests.Helpers.SyntheticDialogueDump;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     DUMP-PROVENANCE-GUI: what the Dialogue tab's "Where this came from in the dump" says, read from a session's
///     view of a dump (DumpMemoryView: no parser context) as <c>dialogue provenance</c> reads it, in plain words. One
///     synthetic dump (SyntheticDialogueDump: file offset f is at virtual address 0x40000000 + f): INFO 0x0012ABCD's
///     record bytes at 0x1000, also the plugin file's bytes for its offset 0x200 (so the calibrated segment's base is
///     0x40000000 + 0x1000 - 0x200 = 0x40000E00 and the mapped address 0x40000E00 + 0x200 = 0x40001000), its runtime
///     struct at 0x3000 pointing at TESConversationData 0x40003400 (dump offset 0x3400), and DIAL 0x00147493's record
///     bytes at 0x2000, runtime struct at 0x3800 and name string "Goodbye." at 0x3C00 (0x40003C00). Every expected
///     value below is computed here from those constants, never read back from the code under test.
/// </summary>
public sealed class DialogueProvenanceTests
{
    private const uint FileSize = 0x5000;
    private const uint InfoId = 0x0012ABCD;
    private const uint OtherInfoId = 0x0000CAFE;
    private const uint RecordOffset = 0x1000;
    private const uint PluginOffset = 0x200;
    private const uint RuntimeOffset = 0x3000;
    private const uint ConversationOffset = 0x3400;
    private const uint TopicId = 0x00147493;
    private const uint TopicRecordOffset = 0x2000;
    private const uint TopicRuntimeOffset = 0x3800;
    private const uint NameOffset = 0x3C00;
    private const string Script = "ShowBarterMenu";
    private const string Name = "Goodbye.";
    private const string ScriptSource = "Result script from the plugin's bytes";
    private const string Recovered = "Recovered from the plugin's bytes in the dump";
    private const string NotRead = "Not among the records read from this dump";

    private static readonly IStringCatalog English = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
    private static readonly IStringCatalog Keys = new KeyEchoCatalog();

    private static readonly (string Label, string? Value)[] RecoveredRows =
    [
        ("Record bytes in the dump", "0x1000"),
        ("Runtime struct in the dump", "0x3000"),
        ("Conversation data", "pointer 0x40003400, in the dump at 0x3400"),
        ("Offset in the plugin file", "0x00000200"),
        (ScriptSource, Recovered),
        ("Plugin bytes mapped at", "0x40001000"),
        ("Mapped bytes in the dump", "0x1000"),
        ("Mapped record header", "INFO, FormID 0x0012ABCD"),
        ("Recovered result script 1", Script),
        ("Plugin file segments", "1")
    ];

    private static readonly (string Label, string? Value)[] TopicRows =
    [
        ("Record bytes in the dump", "0x2000"),
        ("Runtime struct in the dump", "0x3800"),
        ("Name from the runtime string", Name),
        ("Name string pointer", "0x40003C00"),
        ("Name string length", "8"),
        ("Name string in the dump", "0x3C00")
    ];

    /// <summary>
    ///     The session's view reads the dump as the parse's context does: the same calibration, status, mapped address
    ///     and dump offset, script text, runtime struct bytes and conversation data offset. Control (agreement alone
    ///     would hold for a view that ignored its inputs): the same segments over a view whose one region lies
    ///     elsewhere (0x50000000) must find the mapped page missing.
    /// </summary>
    [Fact]
    public void The_sessions_view_reads_the_dump_as_the_parse_context_does()
    {
        var dump = Build();
        var context = new RecordParserContext(MakeScanResult(), null, dump.Accessor, FileSize, dump.Minidump);
        var byContext = new DialogueProvenanceInspector(context, dump.Records.Dialogues).InspectInfo(dump.Info);
        var view = new DumpMemoryView(dump.Accessor, FileSize, dump.Minidump, static _ => null);
        var byView = new DialogueProvenanceInspector(view, dump.Records.Dialogues).InspectInfo(dump.Info);

        Assert.Equal(DialogueTesFileScriptRecoveryStatus.Recovered, byContext.ResultScriptRecovery.Status);
        Assert.Equal(byContext.TesFileSegments, byView.TesFileSegments);
        Assert.Equal(byContext.ResultScriptRecovery.Status, byView.ResultScriptRecovery.Status);
        Assert.Equal(byContext.ResultScriptRecovery.TargetVirtualAddress,
            byView.ResultScriptRecovery.TargetVirtualAddress);
        Assert.Equal(0x40001000L, byView.ResultScriptRecovery.TargetVirtualAddress);
        Assert.Equal(byContext.ResultScriptRecovery.MappedDumpOffset, byView.ResultScriptRecovery.MappedDumpOffset);
        Assert.Equal(0x1000L, byView.ResultScriptRecovery.MappedDumpOffset);
        Assert.Equal(Script, Assert.Single(byContext.ResultScriptRecovery.Scripts).SourceText);
        Assert.Equal(Script, Assert.Single(byView.ResultScriptRecovery.Scripts).SourceText);
        Assert.Equal(byContext.RuntimeStructBytes, byView.RuntimeStructBytes);
        Assert.Equal(byContext.ConversationDataOffset, byView.ConversationDataOffset);
        Assert.Equal(0x3400L, byView.ConversationDataOffset);

        var elsewhere = new MinidumpInfo
        {
            IsValid = true,
            MemoryRegions = [new MinidumpMemoryRegion { VirtualAddress = 0x50000000, Size = FileSize, FileOffset = 0 }]
        };
        var blind = DialogueTesFileScriptRecovery.TryRecover(
            new DumpMemoryView(dump.Accessor, FileSize, elsewhere, static _ => null), byView.TesFileSegments,
            PluginOffset, InfoId, "InfoTest");
        Assert.Equal(DialogueTesFileScriptRecoveryStatus.MappedPageMissing, blind.Status);
    }

    /// <summary>
    ///     A response recovered from the plugin's bytes: the status line names both sources, the section is titled by
    ///     its FormID, and its rows are the CLI's values in plain words, in order, the recovered script a code block
    ///     and no row a link. Near miss: the CLI's labels or status words ("Mapped TES-file page missing"), an offset
    ///     padded like an address, or the stored rows Details already shows (EditorID, prompt, quest, topic).
    /// </summary>
    [Fact]
    public void A_recovered_response_reads_as_the_cli_prints_it_in_plain_words()
    {
        var plan = Source(Build()).Inspect(InfoId, null, English, TestContext.Current.CancellationToken);

        Assert.Equal("Read from its record bytes left in the dump and from the game's runtime struct", plan.ReadFrom);
        var section = Assert.Single(plan.Sections);
        Assert.Equal("This response (INFO 0x0012ABCD)", section.Title);
        Assert.Null(section.Note);
        Assert.Equal(RecoveredRows, section.Rows.Select(static row => (row.Label, row.Value)));
        Assert.Equal(CodeRole.Block, Row(section, "Recovered result script 1").Code);
        Assert.Single(section.Rows, static row => row.Code != CodeRole.None);
        Assert.All(section.Rows, static row => Assert.Null(row.LinkFormId));
    }

    /// <summary>
    ///     Every recovery status has its own words: authored (not the key), distinct, without an em or en dash, and
    ///     each its own key; a status the switch does not know throws rather than showing its enum name. Near miss: a
    ///     new status added without words, or two statuses sharing one sentence.
    /// </summary>
    [Fact]
    public void Every_recovery_status_has_its_own_words()
    {
        var statuses = Enum.GetValues<DialogueTesFileScriptRecoveryStatus>();
        var texts = statuses.Select(status => DialogueProvenanceRows.StatusText(status, English)).ToList();

        Assert.Equal(11, statuses.Length);
        Assert.All(texts, static text =>
        {
            Assert.False(string.IsNullOrWhiteSpace(text));
            Assert.DoesNotContain("Dialogue_Provenance", text, StringComparison.Ordinal);
            Assert.DoesNotContain((char)0x2014, text);
            Assert.DoesNotContain((char)0x2013, text);
        });
        Assert.Equal(texts.Count, texts.Distinct(StringComparer.Ordinal).Count());
        Assert.All(statuses, static status => Assert.Equal("Dialogue_Provenance_Status_" + status.ToString(),
            DialogueProvenanceRows.StatusText(status, Keys)));
        Assert.Equal("That part of the plugin file is not in the dump",
            DialogueProvenanceRows.StatusText(DialogueTesFileScriptRecoveryStatus.MappedPageMissing, English));
        Assert.Equal("The mapped record is larger than the 64 KB this reads",
            DialogueProvenanceRows.StatusText(DialogueTesFileScriptRecoveryStatus.RecordTooLarge, English));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            DialogueProvenanceRows.StatusText((DialogueTesFileScriptRecoveryStatus)99, English));
    }

    /// <summary>
    ///     A row only where there is a value: without a runtime struct the runtime and conversation rows go and the
    ///     status line says only the record bytes were found; without a plugin offset the status says so and no mapped
    ///     row is drawn (the segment count, 0, stays). The two other status lines read as written. Near miss: every row
    ///     drawn with "(none)", as the CLI's table does.
    /// </summary>
    [Fact]
    public void Without_a_runtime_struct_or_a_plugin_offset_only_what_was_found_is_said()
    {
        var token = TestContext.Current.CancellationToken;
        var plan = Source(Build(runtimeOffset: 0)).Inspect(InfoId, null, English, token);

        Assert.Equal("Read from its record bytes left in the dump; no runtime struct was found", plan.ReadFrom);
        var section = Assert.Single(plan.Sections);
        Assert.DoesNotContain(section.Rows,
            static row => row.Label is "Runtime struct in the dump" or "Conversation data");
        Assert.Equal(Recovered, Value(section, ScriptSource));

        var unplaced = Assert.Single(Source(Build(pluginOffset: 0)).Inspect(InfoId, null, English, token).Sections);
        Assert.Equal("No offset in the plugin file is known for this response", Value(unplaced, ScriptSource));
        Assert.DoesNotContain(unplaced.Rows, static row => row.Label is "Offset in the plugin file" or
            "Plugin bytes mapped at" or "Mapped bytes in the dump" or "Mapped record header");
        Assert.Equal("0", Value(unplaced, "Plugin file segments"));
        Assert.Equal("0x3000", Value(unplaced, "Runtime struct in the dump"));

        Assert.Equal("Read from the game's runtime struct; its record bytes are not in the dump",
            DialogueProvenanceRows.ReadFrom(0, RuntimeOffset, English));
        Assert.Equal("Neither its record bytes nor a runtime struct was found in the dump",
            DialogueProvenanceRows.ReadFrom(0, 0, English));
    }

    /// <summary>
    ///     A recovered script the response already holds (the parse fills a dump INFO's scripts from this recovery) is
    ///     said once: the status says it is the same text and no code row repeats it; a different stored script leaves
    ///     the recovered one as a code block. Near miss: the script drawn twice in one Details, or hidden when it
    ///     differs.
    /// </summary>
    [Fact]
    public void A_recovered_script_the_response_already_holds_is_said_once()
    {
        var token = TestContext.Current.CancellationToken;
        var same = Assert.Single(Source(Build(stored: [new DialogueResultScript { SourceText = Script }]))
            .Inspect(InfoId, null, English, token).Sections);

        Assert.Equal(Recovered + "; the same text as its stored result script", Value(same, ScriptSource));
        Assert.DoesNotContain(same.Rows, static row => row.Code == CodeRole.Block);
        Assert.DoesNotContain(same.Rows,
            static row => row.Label.StartsWith("Recovered result script", StringComparison.Ordinal));

        var other = Assert.Single(Source(Build(stored: [new DialogueResultScript { SourceText = "SetStage Q 10" }]))
            .Inspect(InfoId, null, English, token).Sections);
        Assert.Equal(Recovered, Value(other, ScriptSource));
        var code = Row(other, "Recovered result script 1");
        Assert.Equal(CodeRole.Block, code.Code);
        Assert.Equal(Script, code.Value);
    }

    /// <summary>
    ///     The plugin's bytes at the calibrated place hold another INFO: the status says so and the mapped header row
    ///     links that other FormID, the only link in the section. Control: the same row of a recovered response has no
    ///     link.
    /// </summary>
    [Fact]
    public void A_mapped_header_of_another_record_links_that_record_and_nothing_else()
    {
        var token = TestContext.Current.CancellationToken;
        var section = Assert.Single(Source(Build(headerFormId: OtherInfoId))
            .Inspect(InfoId, null, English, token).Sections);

        Assert.Equal("The INFO record at that place has another FormID", Value(section, ScriptSource));
        var header = Row(section, "Mapped record header");
        Assert.Equal("INFO, FormID 0x0000CAFE", header.Value);
        Assert.Equal(OtherInfoId, header.LinkFormId);
        Assert.Single(section.Rows, static row => row.LinkFormId is not null);

        var recovered = Assert.Single(Source(Build()).Inspect(InfoId, null, English, token).Sections);
        Assert.Null(Row(recovered, "Mapped record header").LinkFormId);
    }

    /// <summary>
    ///     A topic's rows: its record bytes and runtime struct, the name decoded from its runtime string's bytes (not
    ///     its stored full name), and the string's pointer, length and dump offset. Control: a report whose string was
    ///     not read draws no runtime name, even though its decoded text falls back to the stored name.
    /// </summary>
    [Fact]
    public void A_topic_reads_its_name_from_its_runtime_string()
    {
        var plan = Source(Build()).Inspect(null, TopicId, English, TestContext.Current.CancellationToken);

        Assert.Equal("Read from its record bytes left in the dump and from the game's runtime struct", plan.ReadFrom);
        var section = Assert.Single(plan.Sections);
        Assert.Equal("Its topic (DIAL 0x00147493)", section.Title);
        Assert.Equal(TopicRows, section.Rows.Select(static row => (row.Label, row.Value)));

        var unread = DialogueProvenanceRows.Topic(new DialogTopicProvenanceReport
        {
            Topic = new DialogTopicRecord { FormId = TopicId, FullName = "Stored name" },
            StringPointer = 0x60000000,
            StringLength = 8,
            DecodedText = "Stored name"
        }, English);
        Assert.DoesNotContain(unread, static row => row.Label == "Name from the runtime string");
        Assert.DoesNotContain(unread, static row => row.Value == "Stored name");
        Assert.Equal("0x60000000", Assert.Single(unread, static row => row.Label == "Name string pointer").Value);
    }

    /// <summary>
    ///     Rows from a report alone: a conversation data pointer outside the dump is "not captured", a recovered script
    ///     without text is "Compiled only", and a header signature's control characters show as dots. Near miss: a
    ///     blank script row, or a signature whose NUL hides the rest of the line.
    /// </summary>
    [Fact]
    public void Uncaptured_pointers_compiled_scripts_and_odd_signatures_read_plainly()
    {
        var rows = DialogueProvenanceRows.Info(new DialogueInfoProvenanceReport
        {
            Dialogue = new DialogueRecord { FormId = InfoId },
            ResultScriptRecovery = new DialogueTesFileScriptRecoveryResult
            {
                Status = DialogueTesFileScriptRecoveryStatus.Recovered,
                Signature = "\0IN\u0001",
                RecordFormId = InfoId,
                Scripts = [new DialogueResultScript { CompiledData = [1, 2, 3] }]
            },
            ConversationDataPointer = 0x40009000
        }, English);

        Assert.Equal("pointer 0x40009000, not captured",
            Assert.Single(rows, static row => row.Label == "Conversation data").Value);
        Assert.Equal("Compiled only",
            Assert.Single(rows, static row => row.Label == "Recovered result script 1").Value);
        Assert.Equal(".IN., FormID 0x0012ABCD",
            Assert.Single(rows, static row => row.Label == "Mapped record header").Value);
        Assert.DoesNotContain(rows, static row => row.Code == CodeRole.Block);
    }

    /// <summary>
    ///     A FormID the dump's records do not hold gives its section with the note and no rows, and the status line
    ///     says it (the topic asked with it is still read). Only a memory dump with bytes, a length, valid regions and
    ///     records makes a source; a cancelled read throws. Control: the same inputs as a dump make one.
    /// </summary>
    [Fact]
    public void A_record_the_dump_does_not_hold_is_said_so_and_only_a_dump_makes_a_source()
    {
        var token = TestContext.Current.CancellationToken;
        var dump = Build();
        var plan = Source(dump).Inspect(0x00ABCDEF, TopicId, English, token);

        Assert.Equal(NotRead, plan.ReadFrom);
        Assert.Equal(2, plan.Sections.Count);
        Assert.Equal("This response (INFO 0x00ABCDEF)", plan.Sections[0].Title);
        Assert.Empty(plan.Sections[0].Rows);
        Assert.Equal(NotRead, plan.Sections[0].Note);
        Assert.Null(plan.Sections[1].Note);
        Assert.NotEmpty(plan.Sections[1].Rows);

        var invalid = new MinidumpInfo { IsValid = false, MemoryRegions = dump.Minidump.MemoryRegions };
        Assert.Null(Create(AnalysisFileType.EsmFile, dump.Accessor, FileSize, dump.Minidump, dump.Records, token));
        Assert.Null(Create(AnalysisFileType.Minidump, null, FileSize, dump.Minidump, dump.Records, token));
        Assert.Null(Create(AnalysisFileType.Minidump, dump.Accessor, 0, dump.Minidump, dump.Records, token));
        Assert.Null(Create(AnalysisFileType.Minidump, dump.Accessor, FileSize, invalid, dump.Records, token));
        Assert.Null(Create(AnalysisFileType.Minidump, dump.Accessor, FileSize, null, dump.Records, token));
        Assert.Null(Create(AnalysisFileType.Minidump, dump.Accessor, FileSize, dump.Minidump, null, token));
        Assert.NotNull(Create(AnalysisFileType.Minidump, dump.Accessor, FileSize, dump.Minidump, dump.Records, token));

        var source = Source(dump);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
#pragma warning disable xUnit1051 // These calls must observe a token this test has cancelled.
        Assert.Throws<OperationCanceledException>(() => source.Inspect(InfoId, null, English, cancelled.Token));
        Assert.Throws<OperationCanceledException>(() => Create(AnalysisFileType.Minidump, dump.Accessor, FileSize,
            dump.Minidump, dump.Records, cancelled.Token));
#pragma warning restore xUnit1051
    }

    /// <summary>
    ///     The texts only the tab draws (the expander's header, the status while reading, a failure) are authored,
    ///     without an em or en dash, and take the arguments their callers pass; the header is the owner's plain words.
    ///     Near miss: a placeholder beyond the arguments (a FormatException at the first failure).
    /// </summary>
    /// <param name="key">The resource key.</param>
    /// <param name="arguments">How many format arguments the caller passes.</param>
    [Theory]
    [InlineData("Dialogue_Provenance", 0)]
    [InlineData("Dialogue_Provenance_Reading", 0)]
    [InlineData("Dialogue_Provenance_Failed", 1)]
    [InlineData("Dialogue_Provenance_NotRead", 0)]
    public void The_tabs_own_texts_are_authored_and_format(string key, int arguments)
    {
        Assert.True(EnglishResources.All.TryGetValue(key, out var text), key);
        Assert.False(string.IsNullOrWhiteSpace(text), key);
        Assert.DoesNotContain((char)0x2014, text);
        Assert.DoesNotContain((char)0x2013, text);
        var values = Enumerable.Range(1, arguments).Select(static value => (object)("arg" + value)).ToArray();
        var formatted = string.Format(CultureInfo.InvariantCulture, text, values);
        foreach (var value in values)
        {
            Assert.Contains((string)value, formatted, StringComparison.Ordinal);
        }

        Assert.Equal("Where this came from in the dump", EnglishResources.All["Dialogue_Provenance"]);
    }

    private static Dump Build(uint headerFormId = InfoId, uint runtimeOffset = RuntimeOffset,
        uint pluginOffset = PluginOffset, List<DialogueResultScript>? stored = null)
    {
        var accessor = new SparseMemoryAccessor();
        accessor.AddRange(RecordOffset, BuildMappedInfoRecordBytes(headerFormId,
            ("EDID", NullTermString("InfoTest")),
            ("SCHR", new byte[20]),
            ("SCTX", NullTermString(Script))));
        accessor.AddRange(RuntimeOffset, BuildRuntimeInfoStruct(InfoId, pluginOffset, HeapBaseVa + ConversationOffset));
        accessor.AddRange(ConversationOffset, new byte[24]);
        accessor.AddRange(TopicRuntimeOffset,
            BuildRuntimeDialStruct(TopicId, HeapBaseVa + NameOffset, (ushort)Name.Length));
        accessor.AddRange(NameOffset, Encoding.ASCII.GetBytes(Name));
        var info = new DialogueRecord
        {
            FormId = InfoId,
            EditorId = "InfoTest",
            RawRecordOffset = RecordOffset,
            RuntimeStructOffset = runtimeOffset,
            TesFileOffset = pluginOffset,
            IsBigEndian = true,
            ResultScripts = stored ?? []
        };
        var topic = new DialogTopicRecord
        {
            FormId = TopicId,
            EditorId = "GREETING",
            FullName = "Stored name",
            RawRecordOffset = TopicRecordOffset,
            RuntimeStructOffset = TopicRuntimeOffset,
            IsBigEndian = true
        };
        return new Dump(accessor, CreateMinidumpInfo(FileSize),
            new RecordCollection { Dialogues = [info], DialogTopics = [topic] });
    }

    private static DumpDialogueProvenanceSource? Create(AnalysisFileType fileType, SparseMemoryAccessor? accessor,
        long fileSize, MinidumpInfo? minidump, RecordCollection? records, CancellationToken token) =>
        DumpDialogueProvenanceSource.TryCreate(fileType, accessor, fileSize, minidump, records, static _ => null,
            token);

    private static DumpDialogueProvenanceSource Source(Dump dump)
    {
        var source = Create(AnalysisFileType.Minidump, dump.Accessor, FileSize, dump.Minidump, dump.Records,
            TestContext.Current.CancellationToken);
        Assert.NotNull(source);
        return source;
    }

    private static DialogueRecordDetailBuilder.DetailRow Row(DialogueProvenanceSection section, string label) =>
        Assert.Single(section.Rows, row => row.Label == label);

    private static string? Value(DialogueProvenanceSection section, string label) => Row(section, label).Value;

    /// <summary>The synthetic dump: its bytes, its one region and its records (one INFO, one DIAL).</summary>
    private sealed record Dump(SparseMemoryAccessor Accessor, MinidumpInfo Minidump, RecordCollection Records)
    {
        internal DialogueRecord Info => Records.Dialogues[0];
    }

    /// <summary>A catalog that resolves a message to its key and its arguments, separated by '|'.</summary>
    private sealed class KeyEchoCatalog : IStringCatalog
    {
        /// <inheritdoc />
        public CultureInfo Culture => CultureInfo.InvariantCulture;

        /// <inheritdoc />
        public string GetString(string key) => key;

        /// <inheritdoc />
        public string Format(string key, params object?[] arguments) =>
            key + "|" + string.Join("|",
                arguments.Select(static argument => Convert.ToString(argument, CultureInfo.InvariantCulture)));
    }
}
