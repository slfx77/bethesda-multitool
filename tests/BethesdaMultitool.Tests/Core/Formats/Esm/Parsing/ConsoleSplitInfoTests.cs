using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.RecordModel;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     SPLIT-INFO-SCHEMA: the Skyrim and Oblivion Xbox 360 masters store most INFO records as two records with one
///     FormID, a base half in the topic's group and the complementary response half outside every group, and the
///     schema parser reads each such pair as one record (<see cref="ConsoleSplitInfo" />). Synthetic records in the
///     measured shapes (TestOutput/matrix-plan-20261116/SPLIT-INFO-SCHEMA/measure and tools: Skyrim 0x0001362F and
///     0x00015465, Oblivion 0x0008587C and 0x00002DAC; Oblivion's result scripts, OB-INFO-SCRIPTS/measure:
///     info-script-examples.txt for 0x0008587C's and 0x0000C1BD's stored script, x360-script-shapes.txt for the
///     halves' shapes); every fact has a near miss that must stay unmerged or read differently.
/// </summary>
public sealed class ConsoleSplitInfoTests
{
    private const uint SkyrimTopic = 0x0001360E;
    private const uint SkyrimLines = 0x0001362F;
    private const uint SkyrimAnamLine = 0x00015465;
    private const uint SkyrimNoLine = 0x00015466;
    private const uint SkyrimSpeaker = 0x0001334D;
    private const uint SkyrimAnamSpeaker = 0x0003BB85;
    private const uint OblivionTopic = 0x000000C8;
    private const uint OblivionLines = 0x0008587C;
    private const uint OblivionGreeting = 0x00002DAC;
    private const uint OblivionSpeaker = 0x000038B5;
    private const uint OblivionGreeter = 0x00030FDC;
    private const uint OblivionQuest = 0x00003961;
    private const ushort GetIsId = 72;
    private const ushort GetStage = 58;
    private const uint OblivionReferenceOrderInfo = 0x0000C1BD;

    // The two measured result scripts' sources (OB-INFO-SCRIPTS/measure/info-script-examples.txt): 0x0008587C's, in the
    // Xbox 360 base half, and 0x0000C1BD's five lines.
    private const string OblivionScriptSource = "set MG14Plot.camillacombat to 1\r\nset MG14Plot.doonce to 2";

    private const string OblivionReferenceOrderSource =
        "player.additem MS31RewardGoldLeveled 1\r\nplayer.removeitem MS31StorageRoomKey 1\r\n" +
        "player.removeitem MS31TopDeckKey 1\r\nplayer.removeitem MS31CabinKey 1\r\nsetstage MS31 100";

    // Skyrim 0x0001362F as the Xbox 360 master stores it (tools/skyrim-example-fields.txt), and the Steam record's
    // order less the NAM2 and NAM3 the console does not store.
    private static readonly string[] SkyrimStoredBase =
    [
        "VMAD", "ENAM", "CNAM", "CTDA", "CTDA", "CTDA", "CTDA", "CIS2", "CTDA", "CIS2", "CTDA", "CIS2", "CTDA", "CIS2"
    ];

    private static readonly string[] SkyrimStoredResponse = ["TRDT", "NAM1", "TRDT", "NAM1", "TRDT", "NAM1"];

    private static readonly string[] SkyrimPcOrder =
    [
        "VMAD", "ENAM", "CNAM", "TRDT", "NAM1", "TRDT", "NAM1", "TRDT", "NAM1", "CTDA", "CTDA", "CTDA", "CTDA", "CIS2",
        "CTDA", "CIS2", "CTDA", "CIS2", "CTDA", "CIS2"
    ];

    // Oblivion 0x0008587C as the Xbox 360 master stores it and as Steam stores it (tools/oblivion-example-fields.txt).
    private static readonly string[] OblivionStoredBase = ["DATA", "QSTI", "CTDA", "CTDA", "SCTX"];

    private static readonly string[] OblivionStoredResponse =
        ["TRDT", "NAM1", "NAM2", "TRDT", "NAM1", "NAM2", "TRDT", "NAM1", "NAM2", "SCHR", "SCDA", "SCRO"];

    private static readonly string[] OblivionPcOrder =
    [
        "DATA", "QSTI", "TRDT", "NAM1", "NAM2", "TRDT", "NAM1", "NAM2", "TRDT", "NAM1", "NAM2", "CTDA", "CTDA", "SCHR",
        "SCDA", "SCTX", "SCRO"
    ];

    // xEdit's TES4 wbINFO order for the members the retail pair above does not hold: NAME, CTDT, TCLT, TCLF, SCHD
    // and SCRV.
    private static readonly string[] OblivionFullBase =
        ["DATA", "QSTI", "NAME", "CTDT", "TCLT", "TCLF", "SCHD", "SCTX"];

    private static readonly string[] OblivionFullResponse = ["TRDT", "NAM1", "NAM2", "SCHR", "SCDA", "SCRV"];

    private static readonly string[] OblivionFullOrder =
    [
        "DATA", "QSTI", "NAME", "TRDT", "NAM1", "NAM2", "CTDT", "TCLT", "TCLF", "SCHR", "SCDA", "SCHD", "SCTX", "SCRV"
    ];

    private static readonly string[] SkyrimMergedLines =
        ["ENAM", "CNAM", "TRDT", "NAM1", "TRDT", "NAM1", "TRDT", "NAM1", "CTDA", "CTDA"];

    private static readonly string[] SkyrimMergedAnamLine = ["ENAM", "CNAM", "TRDT", "NAM1", "SNAM", "ANAM"];

    private static readonly string[] PcStoredOrder = ["ENAM", "CNAM", "TRDT", "NAM1", "CTDA"];

    private static readonly string[] OblivionMergedLines =
    [
        "DATA", "QSTI", "TRDT", "NAM1", "NAM2", "TRDT", "NAM1", "NAM2", "TRDT", "NAM1", "NAM2", "CTDA", "CTDA", "SCHR",
        "SCDA", "SCTX", "SCRO"
    ];

    private static readonly string[] OblivionTexts =
    [
        "What have we here? A visitor?",
        "I'm afraid you've missed the party. The guest of honor has already left.",
        "You won't be leaving, though. I'll see to that now."
    ];

    private static readonly int[] OneTwoThree = [1, 2, 3];
    private static readonly (uint, int)[] SkyrimEmotions = [(1, 75), (1, 50), (4, 50)];
    private static readonly uint[] SkyrimInfos = [SkyrimLines, SkyrimAnamLine, SkyrimNoLine];

    // 0x0008587C's result script as both masters store it: the source in the Xbox 360 base half, the 28 bytes of
    // bytecode (two "set" statements on reference slot 1) and the one SCRO in its response half.
    private static readonly byte[] OblivionScriptBytecode =
        Convert.FromHexString("15000A007201007304000200203115000A0072010073010002002032");

    private static readonly uint[] OblivionScriptReferences = [OblivionQuest];

    // 0x0000C1BD's result script: 86 bytes of bytecode calling AddItem, RemoveItem three times and SetStage on
    // reference slots 1 to 6, whose table the response half stores in this order (not FormID order).
    private static readonly byte[] OblivionReferenceOrderBytecode = Convert.FromHexString(
        "1C00010002100A0002007202006E010000001C00010052100A0002007203006E010000001C00010052100A0002007204006E01000000" +
        "1C00010052100A0002007205006E0100000039100A0002007206006E64000000");

    private static readonly uint[] OblivionReferenceOrder =
        [0x00000014, 0x0006B690, 0x0000C1FC, 0x0000C1FD, 0x0000C1FE, 0x0000C1B8];

    /// <summary>
    ///     The halves by each game's own response group: a response half holds a NAM1 and nothing outside the group, a
    ///     base half nothing in it. Near misses: the same response half with a CTDA (Skyrim) or a TCLT (Oblivion) is
    ///     whole, Oblivion's SCHR in a Skyrim half is whole (the group is per game), a TRDT without a NAM1 is whole,
    ///     and a PC INFO (both groups' subrecords in one record) is whole.
    /// </summary>
    [Fact]
    public void Classify_reads_each_games_own_response_group()
    {
        var skyrim = ConsoleSplitInfo.ResponseSignatures(BethesdaGame.Skyrim)!;
        var oblivion = ConsoleSplitInfo.ResponseSignatures(BethesdaGame.Oblivion)!;

        Assert.Equal(ConsoleSplitInfoHalf.Response, ConsoleSplitInfo.Classify(skyrim, Subs(SkyrimStoredResponse)));
        Assert.Equal(ConsoleSplitInfoHalf.Response, ConsoleSplitInfo.Classify(skyrim, Subs("TRDT", "NAM1", "SNAM")));
        Assert.Equal(ConsoleSplitInfoHalf.Base, ConsoleSplitInfo.Classify(skyrim, Subs(SkyrimStoredBase)));
        Assert.Equal(ConsoleSplitInfoHalf.Response, ConsoleSplitInfo.Classify(oblivion, Subs(OblivionStoredResponse)));
        Assert.Equal(ConsoleSplitInfoHalf.Base, ConsoleSplitInfo.Classify(oblivion, Subs(OblivionStoredBase)));

        Assert.Equal(ConsoleSplitInfoHalf.Whole, ConsoleSplitInfo.Classify(skyrim, Subs("TRDT", "NAM1", "CTDA")));
        Assert.Equal(ConsoleSplitInfoHalf.Whole,
            ConsoleSplitInfo.Classify(oblivion, Subs("TRDT", "NAM1", "NAM2", "TCLT")));
        Assert.Equal(ConsoleSplitInfoHalf.Whole, ConsoleSplitInfo.Classify(skyrim, Subs("TRDT", "NAM1", "SCHR")));
        Assert.Equal(ConsoleSplitInfoHalf.Whole, ConsoleSplitInfo.Classify(skyrim, Subs("TRDT")));
        Assert.Equal(ConsoleSplitInfoHalf.Whole, ConsoleSplitInfo.Classify(skyrim, Subs(SkyrimPcOrder)));
    }

    /// <summary>Only Skyrim and Oblivion have a response group (the game value, never a family).</summary>
    [Fact]
    public void Only_skyrim_and_oblivion_have_a_response_group()
    {
        foreach (var game in Enum.GetValues<BethesdaGame>())
        {
            Assert.Equal(game is BethesdaGame.Skyrim or BethesdaGame.Oblivion,
                ConsoleSplitInfo.ResponseSignatures(game) is not null);
        }
    }

    /// <summary>
    ///     A pair is a FormID with exactly two records, a base half and then, at a higher offset, a response half, in
    ///     whatever list order. Near misses: the response half first, a third record, two bases, two responses, and a
    ///     whole record beside a base half give no pair.
    /// </summary>
    [Fact]
    public void FindPairs_takes_exactly_a_base_half_then_a_response_half()
    {
        var pair = Assert.Single(ConsoleSplitInfo.FindPairs(
            [Candidate(0x10, 900, ConsoleSplitInfoHalf.Response), Candidate(0x11, 200, ConsoleSplitInfoHalf.Base),
                Candidate(0x10, 100, ConsoleSplitInfoHalf.Base)]));
        Assert.Equal(100L, pair.Base.Offset);
        Assert.Equal(900L, pair.Response.Offset);

        Assert.Empty(ConsoleSplitInfo.FindPairs(
            [Candidate(0x10, 100, ConsoleSplitInfoHalf.Response), Candidate(0x10, 900, ConsoleSplitInfoHalf.Base)]));
        Assert.Empty(ConsoleSplitInfo.FindPairs(
        [
            Candidate(0x10, 100, ConsoleSplitInfoHalf.Base), Candidate(0x10, 900, ConsoleSplitInfoHalf.Response),
            Candidate(0x10, 950, ConsoleSplitInfoHalf.Whole)
        ]));
        Assert.Empty(ConsoleSplitInfo.FindPairs(
            [Candidate(0x10, 100, ConsoleSplitInfoHalf.Base), Candidate(0x10, 900, ConsoleSplitInfoHalf.Base)]));
        Assert.Empty(ConsoleSplitInfo.FindPairs(
        [
            Candidate(0x10, 100, ConsoleSplitInfoHalf.Response), Candidate(0x10, 900, ConsoleSplitInfoHalf.Response)
        ]));
        Assert.Empty(ConsoleSplitInfo.FindPairs(
            [Candidate(0x10, 100, ConsoleSplitInfoHalf.Base), Candidate(0x10, 900, ConsoleSplitInfoHalf.Whole)]));
    }

    /// <summary>
    ///     The splice gives the PC record's order for the measured shapes (Skyrim 0x0001362F, Oblivion 0x0008587C) and
    ///     for xEdit's Oblivion members the retail pair lacks. Near misses: plain concatenation differs on both retail
    ///     shapes, and a game without a response group is refused.
    /// </summary>
    [Fact]
    public void Splice_gives_the_pc_records_order()
    {
        Assert.Equal(SkyrimPcOrder, Signatures(ConsoleSplitInfo.Splice(BethesdaGame.Skyrim, Subs(SkyrimStoredBase),
            Subs(SkyrimStoredResponse))));
        Assert.Equal(OblivionPcOrder, Signatures(ConsoleSplitInfo.Splice(BethesdaGame.Oblivion,
            Subs(OblivionStoredBase), Subs(OblivionStoredResponse))));
        Assert.Equal(OblivionFullOrder, Signatures(ConsoleSplitInfo.Splice(BethesdaGame.Oblivion,
            Subs(OblivionFullBase), Subs(OblivionFullResponse))));

        Assert.NotEqual(SkyrimPcOrder, SkyrimStoredBase.Concat(SkyrimStoredResponse).ToArray());
        Assert.NotEqual(OblivionPcOrder, OblivionStoredBase.Concat(OblivionStoredResponse).ToArray());
        Assert.Throws<ArgumentOutOfRangeException>(() => ConsoleSplitInfo.Splice(BethesdaGame.Fallout4,
            Subs(SkyrimStoredBase), Subs(SkyrimStoredResponse)));
    }

    /// <summary>
    ///     The typed INFO of a Skyrim pair (big-endian, 0x0001362F's shape) is what the extractor reads from the
    ///     spliced records, field by field. Controls: the response half alone has no speaker and no conditions, the
    ///     base half alone no line, so the comparison can fail.
    /// </summary>
    [Fact]
    public void Merge_is_what_the_skyrim_extractor_reads_from_the_spliced_records()
    {
        var context = new RecordParserContext(new EsmRecordScanResult { Game = BethesdaGame.Skyrim });
        var baseHalf = SkyrimLinesBase();
        var responseHalf = SkyrimLinesResponse();

        DialogueRecord Read(IReadOnlyList<RawSubrecord> subrecords) => SkyrimDialogueExtractor.Instance.BuildInfo(
            SkyrimLines, null, SkyrimTopic, 4, subrecords, true, context);

        var merged = ConsoleSplitInfo.Merge(Read(baseHalf), Read(responseHalf));
        var spliced = Read(ConsoleSplitInfo.Splice(BethesdaGame.Skyrim, baseHalf, responseHalf));

        AssertSameInfo(spliced, merged);
        Assert.Equal(SkyrimSpeaker, merged.SpeakerFormId);
        Assert.Equal(2, merged.Conditions.Count);
        Assert.Equal(OneTwoThree, merged.Responses.Select(response => (int)response.ResponseNumber));
        Assert.Equal(SkyrimEmotions,
            merged.Responses.Select(response => (response.EmotionType, response.EmotionValue)));
        Assert.Null(Read(responseHalf).SpeakerFormId);
        Assert.Empty(Read(responseHalf).Conditions);
        Assert.Empty(Read(baseHalf).Responses);
    }

    /// <summary>
    ///     The typed INFO of an Oblivion pair (little-endian, 0x0008587C's shape: QSTI, the flags and the script's
    ///     source in the base half, the text and the compiled script in the response half) is what the extractor reads
    ///     from the spliced records, its result script included: ONE script, the stored source with the response half's
    ///     bytecode and reference. Controls: the response half alone has no quest, no speaker, no flags and a script
    ///     without source; the base half alone no line and a script without bytecode. Near miss: the lines-only merge
    ///     before OB-INFO-SCRIPTS kept the base half's source-only script.
    /// </summary>
    [Fact]
    public void Merge_is_what_the_oblivion_extractor_reads_from_the_spliced_records()
    {
        var context = new RecordParserContext(new EsmRecordScanResult { Game = BethesdaGame.Oblivion });
        var baseHalf = OblivionLinesBase();
        var responseHalf = OblivionLinesResponse();

        DialogueRecord Read(IReadOnlyList<RawSubrecord> subrecords) => OblivionDialogueExtractor.Instance.BuildInfo(
            OblivionLines, null, OblivionTopic, 0, subrecords, false, context);

        var merged = ConsoleSplitInfo.Merge(Read(baseHalf), Read(responseHalf));
        var spliced = Read(ConsoleSplitInfo.Splice(BethesdaGame.Oblivion, baseHalf, responseHalf));

        AssertSameInfo(spliced, merged);
        Assert.Equal(OblivionQuest, merged.QuestFormId);
        Assert.Equal(OblivionSpeaker, merged.SpeakerFormId);
        Assert.True(merged.IsGoodbye);
        Assert.Equal(OblivionTexts, merged.Responses.Select(response => response.Text));
        var script = Assert.Single(merged.ResultScripts);
        Assert.Equal(OblivionScriptSource, script.SourceText);
        Assert.Equal(OblivionScriptBytecode, script.CompiledData);
        Assert.Equal(OblivionScriptReferences, script.ReferencedObjects);
        Assert.False(script.IsIncompleteExecutableBundle);
        Assert.Null(Read(responseHalf).QuestFormId);
        Assert.Null(Read(responseHalf).SpeakerFormId);
        Assert.False(Read(responseHalf).IsGoodbye);
        Assert.Null(Assert.Single(Read(responseHalf).ResultScripts).SourceText);
        Assert.Empty(Read(baseHalf).Responses);
        Assert.Null(Assert.Single(Read(baseHalf).ResultScripts).CompiledData);
    }

    /// <summary>
    ///     0x0000C1BD's shape: six SCRO in the response half, which the bytecode addresses by slot 1 to 6. The merged
    ///     script keeps the response half's reference table in its stored order, with the base half's five lines of
    ///     source, as the extractor reads the spliced records. Control: the stored order is not FormID order (sorted,
    ///     0x0000C1B8 moves from slot 6 to slot 2 and every call from slot 2 on would name another form).
    /// </summary>
    [Fact]
    public void Merge_keeps_the_compiled_halfs_reference_order()
    {
        var context = new RecordParserContext(new EsmRecordScanResult { Game = BethesdaGame.Oblivion });
        RawSubrecord[] baseHalf =
        [
            new("DATA", OblivionData(0)),
            new("QSTI", U32(OblivionQuest, false)),
            new("SCTX", Text(OblivionReferenceOrderSource))
        ];
        RawSubrecord[] responseHalf =
        [
            new("TRDT", OblivionTrdt(0, 50, 1)),
            new("NAM1", Text("Here's your reward.")),
            new("NAM2", Text("")),
            new("SCHR", OblivionSchr(6, 86)),
            new("SCDA", OblivionReferenceOrderBytecode),
            .. OblivionReferenceOrder.Select(reference => new RawSubrecord("SCRO", U32(reference, false)))
        ];

        DialogueRecord Read(IReadOnlyList<RawSubrecord> subrecords) => OblivionDialogueExtractor.Instance.BuildInfo(
            OblivionReferenceOrderInfo, null, OblivionTopic, 0, subrecords, false, context);

        var merged = ConsoleSplitInfo.Merge(Read(baseHalf), Read(responseHalf));
        var spliced = Read(ConsoleSplitInfo.Splice(BethesdaGame.Oblivion, baseHalf, responseHalf));

        AssertSameInfo(spliced, merged);
        var script = Assert.Single(merged.ResultScripts);
        Assert.Equal(OblivionReferenceOrder, script.ReferencedObjects);
        Assert.Equal(OblivionReferenceOrderSource, script.SourceText);
        Assert.Equal(OblivionReferenceOrderBytecode, script.CompiledData);
        Assert.False(script.IsIncompleteExecutableBundle);
        Assert.NotEqual(OblivionReferenceOrder.Order().ToArray(), OblivionReferenceOrder);
    }

    /// <summary>
    ///     The Xbox 360 master's other script shapes: a base half holding the source alone beside a response half with
    ///     no script (135 pairs) gives that source-only script; a base half holding an SCHD alone (44 pairs; SCHD is
    ///     not read) gives none; each as the extractor reads the spliced records. Near miss: a merge that needs a
    ///     script in both halves drops the 135 sources.
    /// </summary>
    [Fact]
    public void Merge_takes_the_one_half_that_holds_a_script()
    {
        var context = new RecordParserContext(new EsmRecordScanResult { Game = BethesdaGame.Oblivion });
        RawSubrecord[] sourceBase =
        [
            new("DATA", OblivionData(0)),
            new("QSTI", U32(OblivionQuest, false)),
            new("SCTX", Text("SetStage MS10 10"))
        ];
        RawSubrecord[] schdBase =
        [
            new("DATA", OblivionData(0)),
            new("QSTI", U32(OblivionQuest, false)),
            new("SCHD", new byte[28])
        ];
        RawSubrecord[] responseHalf =
        [
            new("TRDT", OblivionTrdt(0, 50, 1)),
            new("NAM1", Text("Go on, then.")),
            new("NAM2", Text(""))
        ];

        DialogueRecord Read(IReadOnlyList<RawSubrecord> subrecords) => OblivionDialogueExtractor.Instance.BuildInfo(
            OblivionLines, null, OblivionTopic, 0, subrecords, false, context);

        var withSource = ConsoleSplitInfo.Merge(Read(sourceBase), Read(responseHalf));
        AssertSameInfo(Read(ConsoleSplitInfo.Splice(BethesdaGame.Oblivion, sourceBase, responseHalf)), withSource);
        var script = Assert.Single(withSource.ResultScripts);
        Assert.Equal("SetStage MS10 10", script.SourceText);
        Assert.Null(script.CompiledData);
        Assert.False(script.IsIncompleteExecutableBundle);

        var withSchd = ConsoleSplitInfo.Merge(Read(schdBase), Read(responseHalf));
        AssertSameInfo(Read(ConsoleSplitInfo.Splice(BethesdaGame.Oblivion, schdBase, responseHalf)), withSchd);
        Assert.Empty(withSchd.ResultScripts);
        Assert.Single(withSchd.Responses);
    }

    /// <summary>
    ///     A shape no measured pair has: a response half whose script already holds its own source, beside a base half
    ///     holding a source alone. Merge keeps both scripts as each half read them, the response half's first (the
    ///     documented fallback; not claimed to be what the spliced records give). Control: the same pair without the
    ///     response half's SCTX (the measured shape) joins into one script with the base half's source. Near misses:
    ///     the base half's script first; one joined script whose source is either half's.
    /// </summary>
    [Fact]
    public void Merge_keeps_both_scripts_of_an_unmeasured_shape_the_response_halfs_first()
    {
        var context = new RecordParserContext(new EsmRecordScanResult { Game = BethesdaGame.Oblivion });
        RawSubrecord[] sourceBase =
        [
            new("DATA", OblivionData(0)),
            new("QSTI", U32(OblivionQuest, false)),
            new("SCTX", Text("SetStage MS10 10"))
        ];
        RawSubrecord[] responseWithSource =
        [
            new("TRDT", OblivionTrdt(0, 50, 1)),
            new("NAM1", Text("Go on, then.")),
            new("NAM2", Text("")),
            new("SCHR", OblivionSchr(1, 28)),
            new("SCDA", OblivionScriptBytecode),
            new("SCTX", Text(OblivionScriptSource)),
            new("SCRO", U32(OblivionQuest, false))
        ];
        var responseWithoutSource = responseWithSource.Where(subrecord => subrecord.Signature != "SCTX").ToArray();

        DialogueRecord Read(IReadOnlyList<RawSubrecord> subrecords) => OblivionDialogueExtractor.Instance.BuildInfo(
            OblivionLines, null, OblivionTopic, 0, subrecords, false, context);

        var merged = ConsoleSplitInfo.Merge(Read(sourceBase), Read(responseWithSource));

        Assert.Equal(2, merged.ResultScripts.Count);
        var compiled = merged.ResultScripts[0];
        Assert.Equal(OblivionScriptSource, compiled.SourceText);
        Assert.Equal(OblivionScriptBytecode, compiled.CompiledData);
        Assert.Equal(OblivionScriptReferences, compiled.ReferencedObjects);
        var source = merged.ResultScripts[1];
        Assert.Equal("SetStage MS10 10", source.SourceText);
        Assert.Null(source.CompiledData);
        Assert.Empty(source.ReferencedObjects);

        var joined = Assert.Single(ConsoleSplitInfo.Merge(Read(sourceBase), Read(responseWithoutSource)).ResultScripts);
        Assert.Equal("SetStage MS10 10", joined.SourceText);
        Assert.Equal(OblivionScriptBytecode, joined.CompiledData);
    }

    /// <summary>
    ///     End to end through <see cref="SchemaDrivenRecordParser.ParseAll" /> over a big-endian Skyrim plugin: a topic
    ///     with two split INFO records (0x0001362F by GetIsID, 0x00015465 by ANAM with an SNAM) and one whole INFO
    ///     without a line. Each FormID is one typed INFO and one generic record; the merged record's stored subrecords
    ///     and tree are both halves in the PC order (Responses before Conditions), its Identity names the two stored
    ///     records, the topic lists three INFO, and `stats` still counts the six stored records. Near miss: the whole
    ///     INFO is left as stored, with no Identity row.
    /// </summary>
    [Fact]
    public void A_skyrim_plugin_reads_each_split_info_as_one_record()
    {
        var plugin = SkyrimPlugin(extraConditionOnSecondResponse: false);

        var records = plugin.Parse(SkyrimTopic, SkyrimInfos);

        Assert.Equal(SkyrimInfos, records.Dialogues.Select(info => info.FormId));
        var lines = records.Dialogues[0];
        Assert.Equal(SkyrimSpeaker, lines.SpeakerFormId);
        Assert.Equal(SkyrimTopic, lines.TopicFormId);
        Assert.Equal(OneTwoThree, lines.Responses.Select(response => (int)response.ResponseNumber));
        Assert.Equal(2, lines.Conditions.Count);
        Assert.Equal(SkyrimAnamSpeaker, records.Dialogues[1].SpeakerFormId);
        Assert.Single(records.Dialogues[1].Responses);
        Assert.Empty(records.Dialogues[2].Responses);

        var infos = records.GenericRecords.Where(record => record.RecordType == "INFO").ToList();
        Assert.Equal(SkyrimInfos, infos.Select(info => info.FormId));
        var merged = infos[0];
        Assert.Equal(plugin.Offset(SkyrimLines, 0), merged.Offset);
        Assert.Equal(plugin.Offset(SkyrimLines, 1), merged.SplitResponseDescriptor?.Offset);
        Assert.Equal(SkyrimMergedLines, Signatures(merged.ReadSubrecords()!));
        Assert.Equal(SkyrimMergedAnamLine, Signatures(infos[1].ReadSubrecords()!));
        var tree = merged.DecodedTree!;
        var responsesAt = IndexOfLabel(tree, "Responses");
        Assert.True(responsesAt >= 0 && responsesAt < IndexOfLabel(tree, "Conditions"));
        Assert.Equal("3 item(s)", tree[responsesAt].Value);
        Assert.Null(infos[2].SplitResponseDescriptor);

        var stored = Assert.Single(DecodedTreePropertyAdapter.Convert(merged, tree, null),
            row => row.Name == DecodedTreePropertyAdapter.StoredAsLabel);
        Assert.Equal("Identity", stored.Category);
        Assert.Equal(StoredAs(plugin.Offset(SkyrimLines, 0), plugin.Offset(SkyrimLines, 1)), stored.Value);
        Assert.DoesNotContain(DecodedTreePropertyAdapter.Convert(infos[2], infos[2].DecodedTree!, null),
            row => row.Name == DecodedTreePropertyAdapter.StoredAsLabel);

        Assert.Equal(3, Topic(records, SkyrimTopic).InfoChain.Count);
        Assert.Equal(6, records.TotalRecordsProcessed);
    }

    /// <summary>
    ///     The same Skyrim plugin with one CTDA more in 0x00015465's second record: that record is no response half, so
    ///     the FormID keeps its two typed INFO and its two generic records as stored, while 0x0001362F still merges.
    /// </summary>
    [Fact]
    public void A_second_record_holding_anything_outside_the_response_group_is_not_merged()
    {
        var records = SkyrimPlugin(extraConditionOnSecondResponse: true).Parse(SkyrimTopic, SkyrimInfos);

        Assert.Equal(2, records.Dialogues.Count(info => info.FormId == SkyrimAnamLine));
        var kept = records.GenericRecords.Where(record => record.FormId == SkyrimAnamLine).ToList();
        Assert.Equal(2, kept.Count);
        Assert.All(kept, record => Assert.Null(record.SplitResponseDescriptor));
        Assert.Single(records.Dialogues, info => info.FormId == SkyrimLines);
        Assert.NotNull(Assert.Single(records.GenericRecords, record => record.FormId == SkyrimLines)
            .SplitResponseDescriptor);
    }

    /// <summary>
    ///     End to end over a little-endian Oblivion plugin with 20-byte headers: 0x0008587C (quest, speaker, a Goodbye
    ///     flag and the script source in the base half; three lines and the compiled script in the response half) and
    ///     0x00002DAC are one typed INFO and one generic record each, in the PC order, 0x0008587C with one result
    ///     script whose source is the base half's and whose bytecode and reference are the response half's. Controls:
    ///     the response half's quest-less, speaker-less record is gone from the typed list; 0x00002DAC stores no
    ///     script.
    /// </summary>
    [Fact]
    public void An_oblivion_plugin_reads_each_split_info_as_one_record()
    {
        var plugin = new Plugin(BethesdaGame.Oblivion, bigEndian: false, headerSize: 20, formVersion: null);
        plugin.Add("DIAL", OblivionTopic, ("EDID", Text("GREETING")));
        plugin.Add("INFO", OblivionLines, OblivionLinesBase());
        plugin.Add("INFO", OblivionGreeting, ("DATA", OblivionData(0)), ("QSTI", U32(OblivionQuest, false)),
            ("CTDA", OblivionCtda(GetIsId, OblivionGreeter)));
        plugin.Add("INFO", OblivionLines, OblivionLinesResponse());
        plugin.Add("INFO", OblivionGreeting, ("TRDT", OblivionTrdt(6, 30, 1)), ("NAM1", Text("Oh! Hello, there.")),
            ("NAM2", Text("")), ("TRDT", OblivionTrdt(5, 20, 2)),
            ("NAM1", Text("Now, is there something I can help you with?")), ("NAM2", Text("")));

        var records = plugin.Parse(OblivionTopic, [OblivionLines, OblivionGreeting]);

        var lines = Assert.Single(records.Dialogues, info => info.FormId == OblivionLines);
        Assert.Equal(OblivionQuest, lines.QuestFormId);
        Assert.Equal(OblivionSpeaker, lines.SpeakerFormId);
        Assert.True(lines.IsGoodbye);
        Assert.Equal(OblivionTexts, lines.Responses.Select(response => response.Text));
        var script = Assert.Single(lines.ResultScripts);
        Assert.Equal(OblivionScriptSource, script.SourceText);
        Assert.Equal(OblivionScriptBytecode, script.CompiledData);
        Assert.Equal(OblivionScriptReferences, script.ReferencedObjects);
        var greeting = Assert.Single(records.Dialogues, info => info.FormId == OblivionGreeting);
        Assert.Equal(OblivionGreeter, greeting.SpeakerFormId);
        Assert.Equal(2, greeting.Responses.Count);
        Assert.Empty(greeting.ResultScripts);
        Assert.Equal(2, records.Dialogues.Count);

        var merged = Assert.Single(records.GenericRecords, record => record.FormId == OblivionLines);
        Assert.Equal(plugin.Offset(OblivionLines, 1), merged.SplitResponseDescriptor?.Offset);
        Assert.Equal(OblivionMergedLines, Signatures(merged.ReadSubrecords()!));
        var tree = merged.DecodedTree!;
        var responsesAt = IndexOfLabel(tree, "Responses");
        Assert.True(responsesAt >= 0 && responsesAt < IndexOfLabel(tree, "Conditions"));
        Assert.Equal(2, records.GenericRecords.Count(record => record.RecordType == "INFO"));
        Assert.Equal(5, records.TotalRecordsProcessed);
    }

    /// <summary>
    ///     PC control: a little-endian Skyrim plugin whose INFO are whole records, one a FormID, reads as before (each
    ///     record its own typed INFO, no response header, its stored order). And Fallout 4, which has no response
    ///     group, keeps two records of one FormID in the console's shape as two.
    /// </summary>
    [Fact]
    public void Whole_records_and_other_games_are_read_as_stored()
    {
        var pc = new Plugin(BethesdaGame.Skyrim, bigEndian: false, headerSize: 24, formVersion: 40);
        pc.Add("DIAL", SkyrimTopic, ("EDID", Text("TestTopic")));
        pc.Add("INFO", SkyrimLines, ("ENAM", new byte[4]), ("CNAM", new byte[1]), ("TRDT", SkyrimTrdt(1, 75, 1, false)),
            ("NAM1", Text("Line one.")), ("CTDA", SkyrimCtda(GetIsId, SkyrimSpeaker, false)));
        pc.Add("INFO", SkyrimNoLine, ("ENAM", new byte[4]), ("CNAM", new byte[1]));
        var pcRecords = pc.Parse(SkyrimTopic, [SkyrimLines, SkyrimNoLine]);

        Assert.Equal(2, pcRecords.Dialogues.Count);
        Assert.Equal(SkyrimSpeaker, pcRecords.Dialogues[0].SpeakerFormId);
        Assert.Single(pcRecords.Dialogues[0].Responses);
        Assert.All(pcRecords.GenericRecords, record => Assert.Null(record.SplitResponseDescriptor));
        var stored = Assert.Single(pcRecords.GenericRecords, record => record.FormId == SkyrimLines);
        Assert.Equal(PcStoredOrder, Signatures(stored.ReadSubrecords()!));

        var fallout4 = new Plugin(BethesdaGame.Fallout4, bigEndian: false, headerSize: 24, formVersion: 131);
        fallout4.Add("DIAL", SkyrimTopic, ("EDID", Text("TestTopic")));
        fallout4.Add("INFO", SkyrimLines, ("ENAM", new byte[4]), ("CTDA", SkyrimCtda(GetIsId, SkyrimSpeaker, false)));
        fallout4.Add("INFO", SkyrimLines, ("TRDT", SkyrimTrdt(1, 75, 1, false)), ("NAM1", Text("Line one.")));
        var fallout4Records = fallout4.Parse(SkyrimTopic, [SkyrimLines]);

        Assert.Equal(2, fallout4Records.Dialogues.Count);
        Assert.Equal(2, fallout4Records.GenericRecords.Count(record => record.RecordType == "INFO"));
        Assert.All(fallout4Records.GenericRecords, record => Assert.Null(record.SplitResponseDescriptor));
    }

    /// <summary>
    ///     The window's route: the Skyrim records and Dialogue tabs read every plugin through the load-order selection
    ///     view, whose index is built from the scanned headers. The merged 0x0001362F is one version and stays in the
    ///     view with its lines; its clone keeps the response half on its origin, reads both records and names them in
    ///     Identity. Near miss: 0x00015465, left as two stored records (a CTDA in the second), is an ambiguous winner
    ///     and leaves the view, as every split FormID did before the merge.
    /// </summary>
    [Fact]
    public void The_selection_view_keeps_a_merged_info_and_drops_an_unmerged_pair()
    {
        var plugin = SkyrimPlugin(extraConditionOnSecondResponse: true);
        var records = plugin.Parse(SkyrimTopic, SkyrimInfos);
        var order = PrimaryPluginOrder.Create("Skyrim.esm", [], _ => []);

        var view = LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], records, plugin.Scan)]);

        Assert.Single(view.Index.Records[SkyrimLines].Versions);
        Assert.True(view.Index.Records[SkyrimAnamLine].HasAmbiguousWinningRecords);
        Assert.Equal("excluded-ambiguous-winner", view.Status(view.Index.Records[SkyrimAnamLine]));
        Assert.DoesNotContain(view.Records.Dialogues, info => info.FormId == SkyrimAnamLine);
        var lines = Assert.Single(view.Records.Dialogues, info => info.FormId == SkyrimLines);
        Assert.Equal(SkyrimSpeaker, lines.SpeakerFormId);
        Assert.Equal(3, lines.Responses.Count);
        Assert.Single(view.Records.Dialogues, info => info.FormId == SkyrimNoLine);

        var clone = Assert.Single(view.Records.GenericRecords, record => record.FormId == SkyrimLines);
        Assert.Null(clone.ReadSubrecords());
        Assert.Equal(plugin.Offset(SkyrimLines, 1), clone.RebasedOrigin?.SplitResponseDescriptor?.Offset);
        Assert.Equal(SkyrimMergedLines, Signatures(clone.RebasedOrigin!.ReadSubrecords()!));
        var row = Assert.Single(DecodedTreePropertyAdapter.Convert(clone, clone.DecodedTree!, null),
            entry => entry.Name == DecodedTreePropertyAdapter.StoredAsLabel);
        Assert.Equal(StoredAs(plugin.Offset(SkyrimLines, 0), plugin.Offset(SkyrimLines, 1)), row.Value);
    }

    private static Plugin SkyrimPlugin(bool extraConditionOnSecondResponse)
    {
        var plugin = new Plugin(BethesdaGame.Skyrim, bigEndian: true, headerSize: 24, formVersion: 40);
        plugin.Add("DIAL", SkyrimTopic, ("EDID", Text("TestTopic")));
        plugin.Add("INFO", SkyrimLines, SkyrimLinesBase());
        plugin.Add("INFO", SkyrimAnamLine, ("ENAM", new byte[4]), ("CNAM", new byte[1]),
            ("ANAM", U32(SkyrimAnamSpeaker, true)));
        plugin.Add("INFO", SkyrimNoLine, ("ENAM", new byte[4]), ("CNAM", new byte[1]),
            ("CTDA", SkyrimCtda(GetIsId, SkyrimSpeaker, true)));
        plugin.Add("INFO", SkyrimLines, SkyrimLinesResponse());
        var second = new List<RawSubrecord>
        {
            new("TRDT", SkyrimTrdt(0, 50, 1, true)),
            new("NAM1", Text("Oh, but I will speak. I will speak to you. For you are the one.")),
            new("SNAM", U32(0x00012345, true))
        };
        if (extraConditionOnSecondResponse)
        {
            second.Add(new RawSubrecord("CTDA", SkyrimCtda(GetStage, 0x00012345, true)));
        }

        plugin.Add("INFO", SkyrimAnamLine, second.ToArray());
        return plugin;
    }

    private static RawSubrecord[] SkyrimLinesBase() =>
    [
        new("ENAM", new byte[4]),
        new("CNAM", new byte[1]),
        new("CTDA", SkyrimCtda(GetIsId, SkyrimSpeaker, true)),
        new("CTDA", SkyrimCtda(GetStage, 0x00012345, true))
    ];

    private static RawSubrecord[] SkyrimLinesResponse() =>
    [
        new("TRDT", SkyrimTrdt(1, 75, 1, true)),
        new("NAM1", Text("I can't believe you did that. You people are monsters!")),
        new("TRDT", SkyrimTrdt(1, 50, 2, true)),
        new("NAM1", Text("You demand payment for protection and you can't even protect yourselves.")),
        new("TRDT", SkyrimTrdt(4, 50, 3, true)),
        new("NAM1", Text("Here, take your coin and tell Brynjolf to leave us alone."))
    ];

    private static RawSubrecord[] OblivionLinesBase() =>
    [
        new("DATA", OblivionData(0x01)),
        new("QSTI", U32(OblivionQuest, false)),
        new("CTDA", OblivionCtda(GetIsId, OblivionSpeaker)),
        new("CTDA", OblivionCtda(GetStage, 0x00012345)),
        new("SCTX", Text(OblivionScriptSource))
    ];

    private static RawSubrecord[] OblivionLinesResponse() =>
    [
        new("TRDT", OblivionTrdt(6, 90, 1)), new("NAM1", Text(OblivionTexts[0])), new("NAM2", Text("")),
        new("TRDT", OblivionTrdt(5, 50, 2)), new("NAM1", Text(OblivionTexts[1])), new("NAM2", Text("")),
        new("TRDT", OblivionTrdt(1, 90, 3)), new("NAM1", Text(OblivionTexts[2])), new("NAM2", Text("")),
        new("SCHR", OblivionSchr(1, 28)), new("SCDA", OblivionScriptBytecode), new("SCRO", U32(OblivionQuest, false))
    ];

    private static void AssertSameInfo(DialogueRecord expected, DialogueRecord actual)
    {
        Assert.Equal(expected.FormId, actual.FormId);
        Assert.Equal(expected.EditorId, actual.EditorId);
        Assert.Equal(expected.TopicFormId, actual.TopicFormId);
        Assert.Equal(expected.InfoIndex, actual.InfoIndex);
        Assert.Equal(expected.QuestFormId, actual.QuestFormId);
        Assert.Equal(expected.PreviousInfo, actual.PreviousInfo);
        Assert.Equal(expected.InfoFlags, actual.InfoFlags);
        Assert.Equal(expected.SpeakerFormId, actual.SpeakerFormId);
        Assert.Equal(expected.SpeakerFactionFormId, actual.SpeakerFactionFormId);
        Assert.Equal(expected.SpeakerRaceFormId, actual.SpeakerRaceFormId);
        Assert.Equal(expected.SpeakerVoiceTypeFormId, actual.SpeakerVoiceTypeFormId);
        Assert.Equal(expected.SharedInfoFormId, actual.SharedInfoFormId);
        Assert.Equal(expected.IsBigEndian, actual.IsBigEndian);
        Assert.Equal(expected.Responses, actual.Responses);
        Assert.Equal(expected.Conditions, actual.Conditions);
        Assert.Equal(expected.ConditionFunctions, actual.ConditionFunctions);
        Assert.Equal(expected.LinkToTopics, actual.LinkToTopics);
        Assert.Equal(expected.AddTopics, actual.AddTopics);
        Assert.Equal(expected.HasResultScript, actual.HasResultScript);
        Assert.Equal(expected.ResultScripts.Count, actual.ResultScripts.Count);
        for (var i = 0; i < expected.ResultScripts.Count; i++)
        {
            var want = expected.ResultScripts[i];
            var got = actual.ResultScripts[i];
            Assert.Equal(want.SourceText, got.SourceText);
            Assert.Equal(want.SourceTextOrigin, got.SourceTextOrigin);
            Assert.Equal(want.WithheldSourceReason, got.WithheldSourceReason);
            Assert.Equal(want.DecompiledText, got.DecompiledText);
            Assert.Equal(want.CompiledData, got.CompiledData);
            Assert.Equal(want.ReferencedObjects, got.ReferencedObjects);
            Assert.Equal(want.Variables.Count, got.Variables.Count);
            Assert.Equal(want.HasNextSeparator, got.HasNextSeparator);
            Assert.Equal(want.IsBigEndianBytecode, got.IsBigEndianBytecode);
            Assert.Equal(want.IsIncompleteExecutableBundle, got.IsIncompleteExecutableBundle);
            Assert.Equal(want.IsDmpDerived, got.IsDmpDerived);
        }
    }

    private static ConsoleSplitInfoCandidate Candidate(uint formId, long offset, ConsoleSplitInfoHalf half) =>
        new(formId, offset, half, 0, new DetectedMainRecord("INFO", 0, 0, formId, offset, true));

    private static TopicDialogueNode Topic(RecordCollection records, uint topicFormId) =>
        records.DialogueTree!.QuestTrees.Values.SelectMany(quest => quest.Topics)
            .Concat(records.DialogueTree.OrphanTopics)
            .Single(topic => topic.TopicFormId == topicFormId);

    private static int IndexOfLabel(IReadOnlyList<DecodedNode> tree, string label)
    {
        for (var i = 0; i < tree.Count; i++)
        {
            if (tree[i].Label == label)
            {
                return i;
            }
        }

        return -1;
    }

    // The Identity value written out here, not through DecodedTreePropertyAdapter.StoredAsText.
    private static string StoredAs(long baseOffset, long responseOffset) =>
        $"Two records, at file offsets 0x{baseOffset:X8} and 0x{responseOffset:X8} (the second holds the responses)";

    private static RawSubrecord[] Subs(params string[] signatures) =>
        [.. signatures.Select(signature => new RawSubrecord(signature, []))];

    private static string[] Signatures(IEnumerable<RawSubrecord> subrecords) =>
        [.. subrecords.Select(subrecord => subrecord.Signature)];

    private static byte[] Text(string text) => Encoding.ASCII.GetBytes(text + "\0");

    private static byte[] U32(uint value, bool bigEndian)
    {
        var data = new byte[4];
        WriteU32(data, 0, value, bigEndian);
        return data;
    }

    // Skyrim TRDT, 24 bytes: Emotion Type, Emotion Value, 4 unused, Response number, 3 unused, Sound (0), 4 more.
    private static byte[] SkyrimTrdt(uint emotion, int value, byte number, bool bigEndian)
    {
        var data = new byte[24];
        WriteU32(data, 0, emotion, bigEndian);
        WriteU32(data, 4, unchecked((uint)value), bigEndian);
        data[12] = number;
        return data;
    }

    // Skyrim CTDA, 32 bytes: Type 0 (==, no global), Comparison 1.0, Function, Parameter #1, Run On 0, Parameter #3 -1.
    private static byte[] SkyrimCtda(ushort function, uint parameter1, bool bigEndian)
    {
        var data = new byte[32];
        WriteU32(data, 4, BitConverter.SingleToUInt32Bits(1.0f), bigEndian);
        WriteU16(data, 8, function, bigEndian);
        WriteU32(data, 12, parameter1, bigEndian);
        WriteU32(data, 28, uint.MaxValue, bigEndian);
        return data;
    }

    // Oblivion DATA, 3 bytes: Type 0, Next Speaker 0, Flags (0x01 Goodbye).
    private static byte[] OblivionData(byte flags)
    {
        var data = new byte[3];
        data[2] = flags;
        return data;
    }

    // Oblivion TRDT, 16 bytes little-endian: Emotion Type, Emotion Value, 4 unused, Response Number, 3 unused.
    private static byte[] OblivionTrdt(uint emotion, int value, byte number)
    {
        var data = new byte[16];
        WriteU32(data, 0, emotion, false);
        WriteU32(data, 4, unchecked((uint)value), false);
        data[12] = number;
        return data;
    }

    // Oblivion SCHR, 20 bytes little-endian: 4 unused, the reference count, the compiled size, the variable count 0 and
    // the type 0.
    private static byte[] OblivionSchr(uint references, uint compiledSize)
    {
        var data = new byte[20];
        WriteU32(data, 4, references, false);
        WriteU32(data, 8, compiledSize, false);
        return data;
    }

    // Oblivion CTDA, 24 bytes little-endian (the patched layout every retail CTDA has): Type 0, Comparison 1.0,
    // Function, Parameter #1, Parameter #2 0, 4 unused.
    private static byte[] OblivionCtda(ushort function, uint parameter1)
    {
        var data = new byte[24];
        WriteU32(data, 4, BitConverter.SingleToUInt32Bits(1.0f), false);
        WriteU16(data, 8, function, false);
        WriteU32(data, 12, parameter1, false);
        return data;
    }

    private static void WriteU16(byte[] data, int offset, ushort value, bool bigEndian)
    {
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(offset), value);
        }
        else
        {
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(offset), value);
        }
    }

    private static void WriteU32(byte[] data, int offset, uint value, bool bigEndian)
    {
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(offset), value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset), value);
        }
    }

    /// <summary>
    ///     A plugin laid out record after record, each header left zero (the parser reads a record's data through its
    ///     scanned descriptor: offset, header size, data size, byte order and form version), and the scan that lists
    ///     the descriptors, as the schema parser gets them.
    /// </summary>
    private sealed class Plugin(BethesdaGame game, bool bigEndian, int headerSize, ushort? formVersion)
    {
        private readonly List<byte> _bytes = [];
        private readonly List<DetectedMainRecord> _records = [];

        /// <summary>The scan the last <see cref="Parse" /> handed the parser.</summary>
        public EsmRecordScanResult Scan { get; private set; } = new();

        public void Add(string recordType, uint formId, params (string Signature, byte[] Data)[] subrecords) =>
            Add(recordType, formId, [.. subrecords.Select(sub => new RawSubrecord(sub.Signature, sub.Data))]);

        public void Add(string recordType, uint formId, RawSubrecord[] subrecords)
        {
            var offset = _bytes.Count;
            _bytes.AddRange(new byte[headerSize]);
            var dataStart = _bytes.Count;
            foreach (var subrecord in subrecords)
            {
                var signature = Encoding.ASCII.GetBytes(subrecord.Signature);
                if (bigEndian)
                {
                    Array.Reverse(signature);
                }

                var size = new byte[2];
                WriteU16(size, 0, checked((ushort)subrecord.Data.Length), bigEndian);
                _bytes.AddRange(signature);
                _bytes.AddRange(size);
                _bytes.AddRange(subrecord.Data);
            }

            _records.Add(new DetectedMainRecord(recordType, checked((uint)(_bytes.Count - dataStart)), 0, formId,
                offset, bigEndian)
            {
                HeaderSize = headerSize,
                FormVersion = formVersion
            });
        }

        /// <summary>The file offset of record <paramref name="occurrence" /> (from 0) of a FormID.</summary>
        public long Offset(uint formId, int occurrence) =>
            _records.Where(record => record.FormId == formId).ElementAt(occurrence).Offset;

        public RecordCollection Parse(uint topicFormId, IEnumerable<uint> topicInfos)
        {
            var file = _bytes.ToArray();
            Scan = new EsmRecordScanResult
            {
                Game = game,
                MainRecords = [.. _records],
                TopicToInfoMap = new Dictionary<uint, List<uint>> { [topicFormId] = [.. topicInfos] }
            };
            var context = new RecordParserContext(Scan, null, new ByteArrayMemoryAccessor(file), file.Length, null);
            var records = new SchemaDrivenRecordParser(context, EsmSchemas.ForGame(game)!).ParseAll();
            return records with { Game = game };
        }
    }
}
