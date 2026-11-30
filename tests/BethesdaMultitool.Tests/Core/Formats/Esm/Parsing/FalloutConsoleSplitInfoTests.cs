using System.Buffers.Binary;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using Xunit;
using static BethesdaMultitool.Tests.Helpers.EsmTestRecordBuilder;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     CONSOLE-DIAL-SELECTION: the Fallout 3 Xbox 360 and the New Vegas Xbox 360 and PS3 masters store every INFO as
///     two big-endian records with one FormID, the INFO without its responses in its topic's group and its responses
///     at a higher offset (at the top level or in TOFT data; TestOutput/matrix-plan-20261116/CONSOLE-DIAL-SELECTION/
///     measure), and the typed parse merges them by FormID (DialogueConditionParser.MergeSplitInfoRecords), starting
///     from the record with the lines, whose Offset the merged INFO keeps. The merge now names every other record
///     (DialogueRecord.MergedRecordOffsets) and the load-order selection view, which the Dialogue tab reads, leaves
///     those headers out of its index, as it does for the schema path's Skyrim and Oblivion pairs, so the version it
///     keeps is the header at the INFO's Offset (FalloutDialogueSpeakers compares the two). Before, both headers were
///     indexed, every console INFO was an ambiguous winner and left the view (look 110 on build 69: 0 of 6,381 and 0
///     of 18,215 topics with an INFO). A little-endian INFO stored twice, which no console master holds, names nothing
///     and stays an ambiguous winner. Synthetic records after New Vegas 0x0015A207, Morgan Blake's greeting (stored:
///     base half DATA, QSTI, PNAM, NAM3, two CTDA, two TCLT in the topic's group; response half TRDT, NAM1, NAM2, NEXT
///     at the top level), the base half reduced to DATA, QSTI, one CTDA and one TCLT; each fact has its near miss.
/// </summary>
public sealed class FalloutConsoleSplitInfoTests
{
    private const uint Greeting = 0x000000C8;
    private const uint Quest = 0x00159FA0;
    private const uint Speaker = 0x0015A245;
    private const uint Choice = 0x0015A205;
    private const uint Split = 0x0015A207;
    private const uint Whole = 0x0015A208;
    private const uint TwiceStoredTopic = 0x0015A300;
    private const ushort GetIsId = 72;
    private const string Line = "Oh, you here to work? I think I have an extra shovel around here somewhere.";
    private const string WholeLine = "Back to the fields with you.";
    private const string Query = "I think I have an extra shovel";

    private static readonly long[] TheBaseHalf = [0x100];
    private static readonly long[] BothOtherRecords = [0x100, 0x700];

    /// <summary>
    ///     The typed merge keeps the Offset of the record holding the line (the merge's "best" record) and, as before,
    ///     the lowest stored offset as RawRecordOffset, and names every other stored record of the FormID. The base
    ///     half comes first in the list and at the lowest offset, so a rule that kept the first-listed or the lowest
    ///     header fails. Near misses: an INFO stored once names nothing; three records of one FormID name both others;
    ///     merging the merged list again (a group of one) keeps what the record named; the same pair read little-endian
    ///     or with one record of each byte order merges as before but names nothing; a merged record without an offset
    ///     names nothing (no stored header is the one at its Offset, so naming the others would leave the view none).
    /// </summary>
    [Fact]
    public void The_typed_merge_names_every_record_but_its_own()
    {
        var responseHalf = new DialogueRecord
        {
            FormId = Split,
            Offset = 0x900,
            RawRecordOffset = 0x900,
            IsBigEndian = true,
            Responses = [new DialogueResponse { Text = Line, ResponseNumber = 1 }]
        };
        var baseHalf = new DialogueRecord
        {
            FormId = Split,
            Offset = 0x100,
            RawRecordOffset = 0x100,
            IsBigEndian = true,
            QuestFormId = Quest
        };
        var whole = new DialogueRecord
        {
            FormId = Whole,
            Offset = 0x500,
            RawRecordOffset = 0x500,
            IsBigEndian = true,
            Responses = [new DialogueResponse { Text = WholeLine, ResponseNumber = 1 }]
        };

        var merged = DialogueConditionParser.MergeSplitInfoRecords([baseHalf, whole, responseHalf]);

        var split = Assert.Single(merged, info => info.FormId == Split);
        Assert.Equal(0x900L, split.Offset);
        Assert.Equal(0x100L, split.RawRecordOffset);
        Assert.Equal(TheBaseHalf, split.MergedRecordOffsets);
        Assert.Equal(Quest, split.QuestFormId);
        Assert.Equal(Line, Assert.Single(split.Responses).Text);
        Assert.Empty(Assert.Single(merged, info => info.FormId == Whole).MergedRecordOffsets);

        var again = Assert.Single(DialogueConditionParser.MergeSplitInfoRecords(merged), info => info.FormId == Split);
        Assert.Equal(0x900L, again.Offset);
        Assert.Equal(TheBaseHalf, again.MergedRecordOffsets);

        var third = baseHalf with { Offset = 0x700, RawRecordOffset = 0x700 };
        var three = Assert.Single(DialogueConditionParser.MergeSplitInfoRecords([third, baseHalf, responseHalf]));
        Assert.Equal(0x900L, three.Offset);
        Assert.Equal(0x100L, three.RawRecordOffset);
        Assert.Equal(BothOtherRecords, three.MergedRecordOffsets);

        var littleEndian = Assert.Single(DialogueConditionParser.MergeSplitInfoRecords(
            [baseHalf with { IsBigEndian = false }, responseHalf with { IsBigEndian = false }]));
        Assert.Equal(Quest, littleEndian.QuestFormId);
        Assert.Equal(Line, Assert.Single(littleEndian.Responses).Text);
        Assert.Empty(littleEndian.MergedRecordOffsets);
        var mixed = Assert.Single(DialogueConditionParser.MergeSplitInfoRecords(
            [baseHalf, responseHalf with { IsBigEndian = false }]));
        Assert.Empty(mixed.MergedRecordOffsets);

        var unplaced = Assert.Single(DialogueConditionParser.MergeSplitInfoRecords(
            [baseHalf, responseHalf with { Offset = 0, RawRecordOffset = 0 }]));
        Assert.Empty(unplaced.MergedRecordOffsets);
    }

    /// <summary>
    ///     The window's route end to end: the typed parse of a big-endian plugin, then the selection view from that
    ///     parse and its scan (LoadOrderSelectionView.FromParsedSources, as LoadOrder.GetSelectedViewAsync builds it
    ///     for the Dialogue tab). The split INFO is one version, the header at the INFO's own Offset (its response
    ///     half's: a rule keeping the lowest header fails, and FalloutDialogueSpeakers would then refuse the line), and
    ///     stays in the view with its speaker (base half) and its line (response half), under its topic and found by
    ///     the Quest picker's search, as look 110 searched it. Near misses: a topic stored twice, which no parse
    ///     merges, is still an ambiguous winner and leaves the view (a rule that collapsed every repeated FormID would
    ///     keep it), and the INFO stored once stays as it was.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void The_selection_view_keeps_a_console_info_once_with_its_line(BethesdaGame game)
    {
        var plugin = SplitInfoPlugin.Build(game, bigEndian: true);
        var records = plugin.Parse();

        var parsed = Assert.Single(records.Dialogues, info => info.FormId == Split);
        Assert.Equal(plugin.ResponseOffset, parsed.Offset);
        Assert.Equal(plugin.BaseOffset, parsed.RawRecordOffset);
        Assert.Equal(plugin.BaseOffset, Assert.Single(parsed.MergedRecordOffsets));
        Assert.Empty(Assert.Single(records.Dialogues, info => info.FormId == Whole).MergedRecordOffsets);
        Assert.Equal(plugin.BaseOffset, Assert.Single(ConsoleSplitInfo.MergedRecordOffsets(records)));

        var view = plugin.View(records);

        var identity = view.Index.Records[Split];
        var version = Assert.Single(identity.Versions);
        Assert.Equal(plugin.ResponseOffset, version.Offset);
        Assert.Equal("included-in-typed-view", view.Status(identity));
        var info = Assert.Single(view.Records.Dialogues, d => d.FormId == Split);
        Assert.Equal(info.Offset, version.Offset);
        Assert.Equal(info.Offset, identity.Winner.Offset);
        Assert.Equal(Speaker, info.SpeakerFormId);
        Assert.Equal(Quest, info.QuestFormId);
        Assert.Equal(Line, Assert.Single(info.Responses).Text);
        Assert.Contains(GreetingLines(view.Records), node => node.Info.FormId == Split);
        Assert.Contains(Search(view.Records, game), line => line.Info.FormId == Split);

        Assert.Single(view.Records.Dialogues, d => d.FormId == Whole);
        var twice = view.Index.Records[TwiceStoredTopic];
        Assert.Equal(2, twice.Versions.Count);
        Assert.Equal("excluded-ambiguous-winner", view.Status(twice));
        Assert.DoesNotContain(view.Records.DialogTopics, topic => topic.FormId == TwiceStoredTopic);
    }

    /// <summary>
    ///     Build 69's reading, the near miss of the fact above: the same parse with the merge's report taken away. Both
    ///     headers are indexed, the FormID is an ambiguous winner and the INFO leaves the view, its topic holds no line
    ///     and the search finds nothing ("No topics match"); the INFO stored once stays.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void Without_the_merge_report_a_console_info_leaves_the_view(BethesdaGame game)
    {
        var plugin = SplitInfoPlugin.Build(game, bigEndian: true);
        var records = plugin.Parse();
        var unreported = records with
        {
            Dialogues = [.. records.Dialogues.Select(info => info with { MergedRecordOffsets = [] })]
        };

        var view = plugin.View(unreported);

        var identity = view.Index.Records[Split];
        Assert.Equal(2, identity.Versions.Count);
        Assert.Equal("excluded-ambiguous-winner", view.Status(identity));
        Assert.DoesNotContain(view.Records.Dialogues, d => d.FormId == Split);
        Assert.DoesNotContain(GreetingLines(view.Records), node => node.Info.FormId == Split);
        Assert.Empty(Search(view.Records, game));
        Assert.Single(view.Records.Dialogues, d => d.FormId == Whole);
    }

    /// <summary>
    ///     The same plugin little-endian, as a PC plugin that stores one INFO FormID twice (the duplicate xEdit
    ///     reports): the parse still reads the two records as one INFO, but names nothing, so the view keeps the FormID
    ///     an ambiguous winner and leaves it out, as before this package; no read of such a plugin gives the
    ///     field-by-field merge. The near miss of a rule that named the other records whatever the byte order (this
    ///     package as first staged), which would show that merge as the plugin's INFO. The INFO stored once stays.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void A_little_endian_info_stored_twice_stays_an_ambiguous_winner(BethesdaGame game)
    {
        var plugin = SplitInfoPlugin.Build(game, bigEndian: false);
        var records = plugin.Parse();

        var parsed = Assert.Single(records.Dialogues, info => info.FormId == Split);
        Assert.Equal(Quest, parsed.QuestFormId);
        Assert.Equal(Line, Assert.Single(parsed.Responses).Text);
        Assert.Empty(parsed.MergedRecordOffsets);
        Assert.Empty(ConsoleSplitInfo.MergedRecordOffsets(records));

        var view = plugin.View(records);

        var identity = view.Index.Records[Split];
        Assert.Equal(2, identity.Versions.Count);
        Assert.Equal("excluded-ambiguous-winner", view.Status(identity));
        Assert.DoesNotContain(view.Records.Dialogues, d => d.FormId == Split);
        Assert.Single(view.Records.Dialogues, d => d.FormId == Whole);
    }

    /// <summary>The lines the view's tree files under the GREETING topic, wherever the tree places it.</summary>
    private static List<InfoDialogueNode> GreetingLines(RecordCollection records)
    {
        var tree = Assert.IsType<DialogueTreeResult>(records.DialogueTree);
        return
        [
            .. tree.QuestTrees.Values.SelectMany(quest => quest.Topics).Concat(tree.OrphanTopics)
                .Where(topic => topic.TopicFormId == Greeting)
                .SelectMany(topic => topic.InfoChain)
        ];
    }

    /// <summary>The lines of every topic the Quest picker's search finds for the query, under any quest.</summary>
    private static List<InfoDialogueNode> Search(RecordCollection records, BethesdaGame game)
    {
        var tree = Assert.IsType<DialogueTreeResult>(records.DialogueTree);
        return
        [
            .. DialogueQuestTopicIndex.Build(tree, game).Groups
                .SelectMany(group => DialogueQuestTopicIndex.FilterTopics(group.Topics, Query))
                .SelectMany(topic => topic.Lines)
        ];
    }

    private static byte[] U32(uint value, bool bigEndian)
    {
        var data = new byte[4];
        if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(data, value);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(data, value);
        }

        return data;
    }

    // A Fallout 3 / New Vegas CTDA, 28 bytes in the record's byte order: Type 0 (==, no global), Comparison 1.0,
    // Function, Parameter #1, Parameter #2 0, Run On 0 (Subject), Reference 0.
    private static byte[] GetIsIdCondition(uint actor, bool bigEndian)
    {
        var data = new byte[28];
        if (bigEndian)
        {
            BinaryPrimitives.WriteSingleBigEndian(data.AsSpan(4), 1.0f);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(8), GetIsId);
            BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(12), actor);
        }
        else
        {
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(4), 1.0f);
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(8), GetIsId);
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(12), actor);
        }

        return data;
    }

    // A Fallout 3 / New Vegas TRDT, 24 bytes: Emotion Type 0, Emotion Value 0, 4 unused, Response Number, 3 unused,
    // Sound 0, Use Emotion Animation 0, 3 unused (every nonzero field a byte, so either byte order).
    private static byte[] Trdt(byte responseNumber)
    {
        var data = new byte[24];
        data[12] = responseNumber;
        return data;
    }

    /// <summary>
    ///     A plugin laid out record after record, as the scan lists it: the GREETING topic, the split INFO's base half,
    ///     an INFO stored once, a topic stored twice, then the split INFO's response half (the console masters keep it
    ///     at the top level or in TOFT data, after every group). Big-endian, the console masters' byte order, or
    ///     little-endian for the near miss of a PC plugin storing the INFO twice.
    /// </summary>
    private sealed class SplitInfoPlugin
    {
        private readonly bool _bigEndian;
        private readonly List<byte> _bytes = [];
        private readonly BethesdaGame _game;
        private readonly List<DetectedMainRecord> _headers = [];

        private SplitInfoPlugin(BethesdaGame game, bool bigEndian)
        {
            _game = game;
            _bigEndian = bigEndian;
        }

        internal long BaseOffset { get; private set; }
        internal long ResponseOffset { get; private set; }

        /// <summary>The scan the parse and the view read: every stored header, and the topic's INFO list.</summary>
        internal EsmRecordScanResult Scan { get; private set; } = new();

        internal static SplitInfoPlugin Build(BethesdaGame game, bool bigEndian)
        {
            var plugin = new SplitInfoPlugin(game, bigEndian);
            plugin.Add("DIAL", Greeting, ("EDID", NullTermString("GREETING")));
            plugin.BaseOffset = plugin.Add("INFO", Split, ("DATA", new byte[4]), ("QSTI", U32(Quest, bigEndian)),
                ("CTDA", GetIsIdCondition(Speaker, bigEndian)), ("TCLT", U32(Choice, bigEndian)));
            plugin.Add("INFO", Whole, ("DATA", new byte[4]), ("QSTI", U32(Quest, bigEndian)), ("TRDT", Trdt(1)),
                ("NAM1", NullTermString(WholeLine)));
            plugin.Add("DIAL", TwiceStoredTopic, ("EDID", NullTermString("VES34VaultTwiceStored")));
            plugin.Add("DIAL", TwiceStoredTopic, ("EDID", NullTermString("VES34VaultTwiceStored")));
            plugin.ResponseOffset = plugin.Add("INFO", Split, ("TRDT", Trdt(1)), ("NAM1", NullTermString(Line)),
                ("NAM2", NullTermString(string.Empty)), ("NEXT", Array.Empty<byte>()));
            plugin.Scan = new EsmRecordScanResult
            {
                Game = game,
                MainRecords = [.. plugin._headers],
                TopicToInfoMap = new Dictionary<uint, List<uint>> { [Greeting] = [Split, Whole] }
            };
            return plugin;
        }

        /// <summary>The typed parse (RecordParser.ParseAll), as SemanticFileLoader runs it on Fallout.</summary>
        internal RecordCollection Parse()
        {
            var file = _bytes.ToArray();
            return new RecordParser(Scan, null, new ByteArrayMemoryAccessor(file), file.Length, null).ParseAll();
        }

        /// <summary>The selection view of this plugin opened alone, from a parse and the scan it read.</summary>
        internal LoadOrderSelectionView View(RecordCollection records)
        {
            var order = PrimaryPluginOrder.Create(
                _game == BethesdaGame.Fallout3 ? "Fallout3.esm" : "FalloutNV.esm", [], _ => []);
            return LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], records, Scan)]);
        }

        private long Add(string recordType, uint formId, params (string Signature, byte[] Data)[] subrecords)
        {
            var record = BuildRecordBytes(formId, recordType, _bigEndian, subrecords);
            long offset = _bytes.Count;
            _bytes.AddRange(record);
            _headers.Add(new DetectedMainRecord(recordType, checked((uint)(record.Length - 24)), 0, formId, offset,
                _bigEndian));
            return offset;
        }
    }
}
