using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     OB-INFO-SCRIPTS: an Oblivion INFO's result script (SCHR, SCDA, SCTX, SCRO and SCRV) read into the typed INFO
///     (<see cref="OblivionDialogueExtractor" />) and shown where Fallout 3's and New Vegas's are: the Dialogue tab's
///     Details rows (<see cref="DialogueRecordDetailBuilder" />), and in the Records panel the SCTX the schema decoder
///     keeps as raw bytes (<see cref="DecodedTreePropertyAdapter" />). Synthetic records in the shape Steam's
///     Oblivion.esm stores 0x0008587C
///     (TestOutput/matrix-plan-20261116/OB-INFO-SCRIPTS/measure/info-script-examples.txt); each fact names the wrong
///     reader it rules out. The Xbox 360 master's split pairs are ConsoleSplitInfoTests'.
/// </summary>
public sealed class OblivionInfoResultScriptTests
{
    private const uint Info = 0x0008587C;
    private const uint Topic = 0x000000C8;
    private const uint Quest = 0x00003961;

    // 0x0008587C's source as stored: two lines joined by CR LF, no trailing line end.
    private const string Source = "set MG14Plot.camillacombat to 1\r\nset MG14Plot.doonce to 2";

    // A source the way an author leaves one: a comment, a tab, trailing spaces and a final CR LF.
    private const string RaggedSource = "; give the key\r\n\tplayer.additem MS31CabinKey 1  \r\n";

    // 0x0008587C's 28 bytes of bytecode: two "set" statements on reference slot 1.
    private static readonly byte[] Bytecode =
        Convert.FromHexString("15000A007201007304000200203115000A0072010073010002002032");

    // Opcode 0x107B with no parameters: Oblivion's PayFine, Fallout 3's and New Vegas's IsGreetingPlayer
    // (QuestStageEntryReaderTests pins both names for these bytes).
    private static readonly byte[] PayFineBytecode = [0x7B, 0x10, 0x00, 0x00];

    private static readonly uint[] QuestReference = [Quest];
    private static readonly uint[] ReferenceThenLocal = [Quest, 0x80000002];

    /// <summary>
    ///     A whole INFO (Steam's record order: the responses, the condition, then SCHR, SCDA, SCTX, SCRO) gives one
    ///     result script holding the stored source exactly, the 28 bytes, the reference and a consistent header,
    ///     beside its response. Near misses: today's reader (no script), a reader that trims or rewraps the text (the
    ///     CR LF and the missing final line end are kept), and a header check that flags the bundle.
    /// </summary>
    [Fact]
    public void A_whole_info_reads_its_result_script()
    {
        var info = Read(
            Sub("DATA", [0, 0, 0]),
            Sub("QSTI", U32(Quest)),
            Sub("TRDT", Trdt(6, 90, 1)),
            Sub("NAM1", Z("What have we here? A visitor?")),
            Sub("NAM2", Z("")),
            Sub("SCHR", Schr(1, 28)),
            Sub("SCDA", Bytecode),
            Sub("SCTX", Z(Source)),
            Sub("SCRO", U32(Quest)));

        var script = Assert.Single(info.ResultScripts);
        Assert.Equal(Source, script.SourceText);
        Assert.Equal(Bytecode, script.CompiledData);
        Assert.Equal(QuestReference, script.ReferencedObjects);
        Assert.False(string.IsNullOrEmpty(script.DecompiledText));
        Assert.False(script.IsIncompleteExecutableBundle);
        Assert.False(script.IsBigEndianBytecode);
        Assert.Single(info.Responses);
        Assert.Equal(Quest, info.QuestFormId);
    }

    /// <summary>
    ///     The source is the stored text to its NUL, every byte kept: a comment, a tab, trailing spaces and the final
    ///     CR LF. Near miss: a reader that trims, splits into lines or turns CR LF into LF.
    /// </summary>
    [Fact]
    public void The_source_is_the_stored_text_verbatim()
    {
        var info = Read(Sub("SCHR", Schr(0, 0)), Sub("SCTX", Z(RaggedSource)));

        Assert.Equal(RaggedSource, Assert.Single(info.ResultScripts).SourceText);
    }

    /// <summary>
    ///     The bytecode decodes with Oblivion's own command table, as a quest stage's does: 0x107B is PayFine. Near
    ///     miss: the INFO route of Fallout 3 and New Vegas (DialogueResultScriptParser.InlineScriptGame) decodes every
    ///     other game with New Vegas's table, which names the same bytes IsGreetingPlayer.
    /// </summary>
    [Fact]
    public void The_bytecode_decodes_with_oblivions_table()
    {
        var info = Read(Sub("SCHR", Schr(0, 4)), Sub("SCDA", PayFineBytecode));

        var script = Assert.Single(info.ResultScripts);
        Assert.Equal("PayFine", script.DecompiledText?.Trim());
        Assert.Null(script.SourceText);
    }

    /// <summary>
    ///     An SCHR that declares nothing, as 13,516 of Steam's 19,278 INFO store it alone, gives no script; an SCHD (an
    ///     older header 47 INFO store) is not read, so an SCHD beside a source gives that source alone.
    ///     HasResultScript stays false on every Oblivion INFO, a script or none (OblivionDialogueExtractor: the
    ///     Dialogue tab's end line reads it). Near misses: one script an SCHR (New Vegas's HasResultScript rule marks
    ///     19,231 INFO), and SCHD read as a header (its declared size 4 with no SCDA would mark the source's bundle
    ///     incomplete).
    /// </summary>
    [Fact]
    public void An_empty_header_gives_no_script_and_the_flag_stays_off()
    {
        var empty = Read(Sub("DATA", [0, 0, 0]), Sub("SCHR", Schr(0, 0)));
        var schd = Read(Sub("SCHD", Schr(0, 4)), Sub("SCTX", Z("StartCombat player")));
        var scripted = Read(Sub("SCHR", Schr(1, 28)), Sub("SCDA", Bytecode), Sub("SCTX", Z(Source)),
            Sub("SCRO", U32(Quest)));

        Assert.Empty(empty.ResultScripts);
        var source = Assert.Single(schd.ResultScripts);
        Assert.Equal("StartCombat player", source.SourceText);
        Assert.False(source.IsIncompleteExecutableBundle);
        Assert.Single(scripted.ResultScripts);
        Assert.False(empty.HasResultScript);
        Assert.False(schd.HasResultScript);
        Assert.False(scripted.HasResultScript);
    }

    /// <summary>
    ///     The reference table keeps the stored order, an SCRV (a local variable's index) with the high-bit marker the
    ///     other result-script readers set. Near misses: an SCRV read as a FormID (no marker), or SCRO and SCRV kept in
    ///     two lists (the bytecode addresses one table by slot).
    /// </summary>
    [Fact]
    public void An_scrv_keeps_its_slot_and_its_local_marker()
    {
        var info = Read(Sub("SCHR", Schr(2, 28)), Sub("SCDA", Bytecode), Sub("SCTX", Z(Source)),
            Sub("SCRO", U32(Quest)), Sub("SCRV", U32(2)));

        var script = Assert.Single(info.ResultScripts);
        Assert.Equal(ReferenceThenLocal, script.ReferencedObjects);
        Assert.False(script.IsIncompleteExecutableBundle);
    }

    /// <summary>
    ///     The Dialogue tab's Details: the stored source under "Result Script" as a code block, and its reference as a
    ///     link, as for a New Vegas response. Control: a script stored compiled only shows its decompiled text there
    ///     (PayFine), so the row shows the source because there is one.
    /// </summary>
    [Fact]
    public void The_dialogue_details_show_the_stored_source()
    {
        var info = Read(Sub("SCHR", Schr(1, 28)), Sub("SCDA", Bytecode), Sub("SCTX", Z(Source)),
            Sub("SCRO", U32(Quest)));
        var compiledOnly = Read(Sub("SCHR", Schr(0, 4)), Sub("SCDA", PayFineBytecode));

        var rows = Rows(info);
        var script = Assert.Single(rows, row => row.Label == "Result Script");
        Assert.Equal(Source, script.Value);
        Assert.Equal(CodeRole.Block, script.Code);
        var reference = Assert.Single(rows, row => row.Label == "Result Script Ref");
        Assert.Equal(Quest, reference.LinkFormId);
        Assert.Equal("PayFine", Assert.Single(Rows(compiledOnly), row => row.Label == "Result Script").Value?.Trim());
    }

    /// <summary>
    ///     The Records panel reads an Oblivion INFO through its schema tree, where the decoder keeps SCTX as raw bytes
    ///     (the generated schema has no arm for xEdit's wbStringScript): that row shows the stored text, verbatim, as
    ///     inline code under xEdit's name "Result script source". The former panel showed "&lt;58 bytes&gt;".
    /// </summary>
    [Fact]
    public void The_records_panel_shows_an_infos_raw_source_as_its_text()
    {
        var stored = Z(Source);
        var definition = Assert.Single(EsmSchemas.ForGame(BethesdaGame.Oblivion)!, def => def.Signature == "INFO");
        var tree = SchemaRecordDecoder.Decode(definition,
        [
            Sub("DATA", [0, 0, 0]),
            Sub("QSTI", U32(Quest)),
            Sub("SCHR", Schr(1, 28)),
            Sub("SCDA", Bytecode),
            Sub("SCTX", stored),
            Sub("SCRO", U32(Quest))
        ], false, game: BethesdaGame.Oblivion);
        Assert.Contains(Flatten(tree), node => node is { Signature: "SCTX", IsRaw: true });

        var info = new GenericEsmRecord
        {
            FormId = Info,
            RecordType = "INFO"
        };
        var rows = AllRows(DecodedTreePropertyAdapter.Convert(info, tree, null));

        var source = Assert.Single(rows, row => row.Name == "Result script source");
        Assert.Equal(Source, source.Value);
        Assert.True(source.IsCode);
        Assert.Equal(CodeBlockKind.Inline, source.CodeKind);
        Assert.DoesNotContain(rows, row => row.Value == $"<{stored.Length} bytes>");

        Assert.Null(DecodedTreePropertyAdapter.CodeKindOf("INFO", "SCTX", true));
    }

    [Fact]
    public void The_records_panel_shows_a_standalone_scripts_complete_source()
    {
        // Windows-1252 smart quote, indentation and trailing spaces, followed by a NUL and unrelated bytes.
        byte[] stored = [.. "; say "u8, 0x93, .. "hi\r\n\tend  \r\n"u8, 0, 0x41];
        var definition = Assert.Single(EsmSchemas.ForGame(BethesdaGame.Oblivion)!, def => def.Signature == "SCPT");
        var tree = SchemaRecordDecoder.Decode(definition,
        [
            Sub("EDID", Z("TrimTest")),
            Sub("SCHR", Schr(0, (uint)stored.Length)),
            Sub("SCDA", stored),
            Sub("SCTX", stored)
        ], false, game: BethesdaGame.Oblivion);
        var scpt = new GenericEsmRecord
        {
            FormId = 0x00012345,
            RecordType = "SCPT"
        };
        var rows = AllRows(DecodedTreePropertyAdapter.Convert(scpt, tree, null));
        var script = Assert.Single(rows, row => row.IsCode);

        Assert.Equal("; say \u201Chi\r\n\tend  \r\n", script.Value);
        Assert.Equal(CodeBlockKind.RecordSource, script.CodeKind);
        Assert.Equal("Script Source", script.Name);
        Assert.Contains(rows, row => row.Name == "Compiled Script" && !row.IsCode);
    }

    /// <summary>
    ///     A quest stage's result script through the QUST schema tree, as Other Records reads it: the raw SCTX row is
    ///     xEdit's "Result script source" (wbResultScript in a stage's log entry) and shows the stored text as inline
    ///     code. Near misses: the signature as its name (the former "SCTX") and a SCPT's "Script Source".
    /// </summary>
    [Fact]
    public void The_records_panel_names_a_quest_stages_raw_source()
    {
        var definition = Assert.Single(EsmSchemas.ForGame(BethesdaGame.Oblivion)!, def => def.Signature == "QUST");
        var tree = SchemaRecordDecoder.Decode(definition,
        [
            Sub("EDID", Z("TestQuest")),
            Sub("INDX", [10, 0]),
            Sub("QSDT", [0]),
            Sub("CNAM", Z("Log text.")),
            Sub("SCHR", Schr(1, 28)),
            Sub("SCDA", Bytecode),
            Sub("SCTX", Z(Source)),
            Sub("SCRO", U32(Quest))
        ], false, game: BethesdaGame.Oblivion);
        Assert.Contains(Flatten(tree), node => node is { Signature: "SCTX", IsRaw: true });

        var quest = new GenericEsmRecord
        {
            FormId = Quest,
            RecordType = "QUST"
        };
        var rows = AllRows(DecodedTreePropertyAdapter.Convert(quest, tree, null));

        var source = Assert.Single(rows, row => row.IsCode);
        Assert.Equal("Result script source", source.Name);
        Assert.Equal(Source, source.Value);
        Assert.Equal(CodeBlockKind.Inline, source.CodeKind);
    }

    [Fact]
    public void An_empty_source_has_no_byte_placeholder_or_code_block()
    {
        var quest = new GenericEsmRecord
        {
            FormId = Quest,
            RecordType = "QUST"
        };
        var source = new DecodedNode
        {
            Label = "SCTX",
            Value = "<1 bytes>",
            RawValue = new byte[1],
            Signature = "SCTX",
            IsRaw = true
        };
        var row = Assert.Single(DecodedTreePropertyAdapter.Convert(quest, [source], null),
            item => item.Name == "Result script source");
        Assert.Equal("", row.Value);
        Assert.False(row.IsCode);
    }

    private static DialogueRecord Read(params RawSubrecord[] subrecords)
    {
        var context = new RecordParserContext(new EsmRecordScanResult { Game = BethesdaGame.Oblivion });
        return OblivionDialogueExtractor.Instance.BuildInfo(Info, null, Topic, 0, subrecords, false, context);
    }

    private static List<DialogueRecordDetailBuilder.DetailRow> Rows(DialogueRecord info) =>
        DialogueRecordDetailBuilder.BuildRecordDetailRows(info, null, id => $"Form{id:X8}", _ => "Speaker",
            game: BethesdaGame.Oblivion);

    private static IEnumerable<DecodedNode> Flatten(IEnumerable<DecodedNode> nodes) =>
        nodes.SelectMany(node => Flatten(node.Children).Prepend(node));

    private static List<EsmPropertyEntry> AllRows(IEnumerable<EsmPropertyEntry> rows) =>
        [.. rows.SelectMany(row => AllRows(row.SubItems ?? []).Prepend(row))];

    private static RawSubrecord Sub(string signature, byte[] data) => new(signature, data);

    private static byte[] Z(string text) => [.. Encoding.ASCII.GetBytes(text), 0];

    private static byte[] U32(uint value)
    {
        var data = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(data, value);
        return data;
    }

    // Oblivion SCHR, 20 bytes little-endian: 4 unused, the reference count, the compiled size, 0 variables, type 0.
    private static byte[] Schr(uint references, uint compiledSize)
    {
        var data = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), references);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(8), compiledSize);
        return data;
    }

    // Oblivion TRDT, 16 bytes little-endian: Emotion Type, Emotion Value, 4 unused, Response Number, 3 unused.
    private static byte[] Trdt(uint emotion, int value, byte number)
    {
        var data = new byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(data, emotion);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), value);
        data[12] = number;
        return data;
    }
}
