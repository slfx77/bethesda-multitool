using System.Buffers.Binary;
using System.IO.MemoryMappedFiles;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Games;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     QUEST-BROWSE: a QUST record's stages read as stored, one entry per log entry (QSDT starts one, CNAM is its
///     text, SCHR/SCDA/SCTX its result script), until QOBJ or QSTA. Every expected value is walked by hand from the
///     fixture; each test names the wrong reader it rules out.
/// </summary>
public sealed class QuestStageEntryReaderTests
{
    /// <summary>Opcode 0x0139 with an empty payload: New Vegas's ToggleGodMode (TGM), Fallout 3's Verbose.</summary>
    private static readonly byte[] ConsoleBytecode = [0x39, 0x01, 0x00, 0x00];

    /// <summary>
    ///     Opcode 0x107B with an empty payload: Oblivion's PayFine, Fallout 3's and New Vegas's IsGreetingPlayer.
    /// </summary>
    private static readonly byte[] PayFineBytecode = [0x7B, 0x10, 0x00, 0x00];

    private static readonly int[] ExpectedStageIndices = [10, 20, 30, 30];
    private static readonly int[] ExpectedOrdinals = [1, 0, 1, 2];
    private static readonly byte[] ExpectedFlags = [0x01, 0x00, 0x00, 0x02];
    private static readonly string?[] ExpectedLogTexts = ["Log A", null, "B1", "B2"];
    private static readonly int[] ExpectedScriptCounts = [1, 0, 0, 1];
    private static readonly int[] ExpectedConditionCounts = [1, 2];
    private static readonly string?[] ExpectedConditionLogTexts = ["first", "second"];

    [Fact]
    public void Each_log_entry_keeps_its_own_log_text_and_script()
    {
        var entries = QuestStageEntryReader.Read(NewVegasFixture(), false, BethesdaGame.FalloutNewVegas,
            "TestQuest", 0x800, _ => null);

        // Near misses: one row per INDX holding the last CNAM (today's QuestStage) gives 3 rows; not starting an entry
        // at QSDT gives B1 the script and B2 none; not stopping at QOBJ makes B2's text "stray".
        Assert.Equal(ExpectedStageIndices, entries.Select(entry => entry.StageIndex).ToArray());
        Assert.Equal(ExpectedOrdinals, entries.Select(entry => entry.EntryOrdinal).ToArray());
        Assert.Equal(ExpectedFlags, entries.Select(entry => entry.Flags).ToArray());
        Assert.Equal(ExpectedLogTexts, entries.Select(entry => entry.LogText).ToArray());
        Assert.Equal(ExpectedScriptCounts, entries.Select(entry => entry.ResultScripts.Count).ToArray());

        var first = Assert.Single(entries[0].ResultScripts);
        Assert.Equal("set x to 1", first.SourceText);
        Assert.Equal("TGM", first.DecompiledText?.Trim());
        Assert.Equal(ConsoleBytecode, first.CompiledData);
        // SCHR declares 4 bytes, 0 references and 0 locals, all matching.
        Assert.False(first.IsIncompleteExecutableBundle);

        var last = Assert.Single(entries[3].ResultScripts);
        Assert.Equal("StartQuest Foo", last.SourceText);
        Assert.Null(last.CompiledData);
    }

    [Fact]
    public void Stage_index_is_little_endian_in_a_big_endian_record()
    {
        RawSubrecord[] subrecords =
        [
            Sub("INDX", [0x0A, 0x00]),
            Sub("QSDT", [0x00]),
            Sub("CNAM", Z("x"))
        ];

        var entry = Assert.Single(QuestStageEntryReader.Read(subrecords, true, BethesdaGame.FalloutNewVegas,
            "TestQuest", 0x800, _ => null));

        // Near miss: a big-endian read gives 2560.
        Assert.Equal(10, entry.StageIndex);
        Assert.Equal("x", entry.LogText);
    }

    [Theory]
    [InlineData(BethesdaGame.Oblivion, "PayFine")]
    [InlineData(BethesdaGame.FalloutNewVegas, "IsGreetingPlayer")]
    [InlineData(BethesdaGame.Fallout3, "IsGreetingPlayer")]
    [InlineData(BethesdaGame.Unknown, "IsGreetingPlayer")]
    public void A_stage_script_decodes_with_its_games_own_table(BethesdaGame game, string expected)
    {
        RawSubrecord[] subrecords =
        [
            Sub("INDX", [0x0A, 0x00]),
            Sub("QSDT", [0x00]),
            Sub("SCHR", Schr(4)),
            Sub("SCDA", PayFineBytecode)
        ];

        var entry = Assert.Single(QuestStageEntryReader.Read(subrecords, false, game, "TestQuest", 0x800, _ => null));

        // Near misses: the INFO route (DialogueResultScriptParser.InlineScriptGame) gives Oblivion New Vegas's table,
        // which prints IsGreetingPlayer for PayFine; an unknown game mapped to no table reads no entry (Assert.Single
        // fails), and mapped to Oblivion's prints PayFine.
        Assert.Equal(expected, Assert.Single(entry.ResultScripts).DecompiledText?.Trim());
    }

    [Theory]
    [InlineData(BethesdaGame.Skyrim)]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    [InlineData(BethesdaGame.Starfield)]
    [InlineData(BethesdaGame.Morrowind)]
    public void Games_with_papyrus_stage_fragments_read_no_entries(BethesdaGame game)
    {
        // Near miss: a reader without the ScriptGame gate returns 4 entries and decodes these games' bytes with an
        // empty table.
        Assert.Null(QuestStageEntryReader.ScriptGame(game));
        Assert.Empty(QuestStageEntryReader.Read(NewVegasFixture(), false, game, "TestQuest", 0x800, _ => null));
    }

    [Fact]
    public void The_typed_parse_stores_stage_entries_with_the_games_table()
    {
        var bytes = BuildRecordBytes(0x800, "QUST", false,
            ("EDID", Z("TestQuest")),
            ("INDX", [10, 0]),
            ("QSDT", [1]),
            ("CNAM", Z("Done.")),
            ("SCHR", Schr(4)),
            ("SCDA", ConsoleBytecode));
        using var memory = MemoryMappedFile.CreateNew(null, bytes.Length);
        using var accessor = memory.CreateViewAccessor(0, bytes.Length);
        accessor.WriteArray(0, bytes, 0, bytes.Length);
        var scan = MakeScanResult([new DetectedMainRecord("QUST", (uint)(bytes.Length - 24), 0, 0x800, 0, false)]);
        scan.Game = BethesdaGame.Fallout3;

        var quest = Assert.Single(new RecordParser(scan, accessor: accessor, fileSize: bytes.Length).ParseQuests());

        var entry = Assert.Single(quest.StageEntries);
        Assert.Equal(10, entry.StageIndex);
        Assert.Equal(1, entry.EntryOrdinal);
        Assert.Equal((byte)1, entry.Flags);
        Assert.Equal("Done.", entry.LogText);
        // Near miss: the New Vegas table names the same bytes TGM.
        Assert.Equal("VERBOSE", Assert.Single(entry.ResultScripts).DecompiledText?.Trim());

        // The stage list every other consumer reads is unchanged.
        var stage = Assert.Single(quest.Stages);
        Assert.Equal(10, stage.Index);
        Assert.Equal((byte)1, stage.Flags);
        Assert.Equal("Done.", stage.LogEntry);
    }

    /// <summary>
    ///     P3-4 QUEST-VIEW: each log entry keeps its own CTDA (xEdit's wbConditions between the entry's QSDT and its
    ///     CNAM: wbDefinitionsTES4.pas:3248-3250, wbDefinitionsFNV.pas:7448-7453), in stored order, with a CIS2 bound
    ///     to the condition right before it. The quest's own condition before the first INDX and a target's condition
    ///     after QSTA reach no entry. Oblivion stores 24-byte bodies, New Vegas 28. Near misses: one condition list per
    ///     stage (entry 1 would hold all three), the quest's condition put on the first entry (entry 1 would hold two),
    ///     the target's condition put on the last entry (entry 2 would hold three), a CIS2 dropped or bound to the
    ///     first condition of the entry.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Oblivion, 24)]
    [InlineData(BethesdaGame.FalloutNewVegas, 28)]
    public void Each_log_entry_keeps_its_own_conditions(BethesdaGame game, int width)
    {
        RawSubrecord[] subrecords =
        [
            Sub("CTDA", Ctda(width, 0x00, 5, 0x3A, 0x100)),
            Sub("INDX", [0x0A, 0x00]),
            Sub("QSDT", [0x00]),
            Sub("CTDA", Ctda(width, 0x00, 1, 0x3A, 0x200)),
            Sub("CNAM", Z("first")),
            Sub("QSDT", [0x00]),
            Sub("CTDA", Ctda(width, 0x01, 1, 0x48, 0x300)),
            Sub("CTDA", Ctda(width, 0x60, 2, 0x3A, 0x400)),
            Sub("CIS2", Z("Variable")),
            Sub("CNAM", Z("second")),
            Sub("QSTA", [0x00, 0x05, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00]),
            Sub("CTDA", Ctda(width, 0x00, 1, 0x3A, 0x500))
        ];

        var entries = QuestStageEntryReader.Read(subrecords, false, game, "TestQuest", 0x800, _ => null);

        Assert.Equal(ExpectedConditionCounts, entries.Select(entry => entry.Conditions.Count).ToArray());
        Assert.Equal(ExpectedConditionLogTexts, entries.Select(entry => entry.LogText).ToArray());
        var first = Assert.Single(entries[0].Conditions);
        Assert.Equal((ushort)0x3A, first.FunctionIndex);
        Assert.Equal(0x200u, first.Parameter1);
        Assert.Equal(1f, first.ComparisonValue);
        Assert.Null(first.Parameter2String);
        Assert.True(entries[1].Conditions[0].IsOr);
        Assert.Equal(0x300u, entries[1].Conditions[0].Parameter1);
        Assert.Null(entries[1].Conditions[0].Parameter2String);
        Assert.Equal(0x400u, entries[1].Conditions[1].Parameter1);
        Assert.Equal(">=", entries[1].Conditions[1].ComparisonOperator);
        Assert.Equal("Variable", entries[1].Conditions[1].Parameter2String);
    }

    /// <summary>
    ///     Stage 10 with one scripted entry, stage 20 with none, stage 30 with two entries (the second scripted by
    ///     source alone), then an objective whose CNAM must not reach a stage.
    /// </summary>
    private static RawSubrecord[] NewVegasFixture() =>
    [
        Sub("EDID", Z("TestQuest")),
        Sub("INDX", [0x0A, 0x00]),
        Sub("QSDT", [0x01]),
        Sub("CNAM", Z("Log A")),
        Sub("SCHR", Schr(4)),
        Sub("SCDA", ConsoleBytecode),
        Sub("SCTX", Z("set x to 1")),
        Sub("INDX", [0x14, 0x00]),
        Sub("INDX", [0x1E, 0x00]),
        Sub("QSDT", [0x00]),
        Sub("CNAM", Z("B1")),
        Sub("QSDT", [0x02]),
        Sub("CNAM", Z("B2")),
        Sub("SCTX", Z("StartQuest Foo")),
        Sub("QOBJ", [0x01, 0x00, 0x00, 0x00]),
        Sub("NNAM", Z("obj")),
        Sub("CNAM", Z("stray"))
    ];

    private static RawSubrecord Sub(string signature, byte[] data) => new(signature, data);

    private static byte[] Z(string text) => [.. Encoding.ASCII.GetBytes(text), 0];

    /// <summary>
    ///     A little-endian CTDA body of the given width: type at 0, the comparison value at 4, the function at 8 and
    ///     parameter 1 at 12 (CtdaParser's layout); every other byte 0.
    /// </summary>
    private static byte[] Ctda(int width, byte type, float value, ushort function, uint parameter1)
    {
        var body = new byte[width];
        body[0] = type;
        BinaryPrimitives.WriteSingleLittleEndian(body.AsSpan(4), value);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(8), function);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(12), parameter1);
        return body;
    }

    /// <summary>A 20-byte SCHR: reference count 0 at 4, the compiled size at 8, variable count 0 at 12.</summary>
    private static byte[] Schr(uint compiledSize)
    {
        var header = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(8), compiledSize);
        return header;
    }
}
