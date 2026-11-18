using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspConversationFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Synthetic vectors for the Oblivion PSP conversation reader (<see cref="OblivionPspConversationReader" />), written by
///     <see cref="OblivionPspConversationFixtures" /> from the layout study's tables, never from the production layout:
///     three worked fixtures of the dumped retail shapes (whose lengths and record offsets are the dumps' own), 20
///     DESYNCHRONISED controls that must be refused, 14 SILENTLY MIS-VALUED controls that must be read with the values
///     written, the rule helpers, and the findings.
/// </summary>
public sealed class OblivionPspConversationReaderTests
{
    private const string Viska = "HU1_SQ2_Viska";

    // 2007-4-27 Quests R13 +0x2F0 (dumps/2007-4-27/Quests-R13-rwID_CONVERSATION.txt line 51; LAYOUT.md 3.2).
    private static readonly byte[] DyingManStatus = [0x04, 0x14, 0x00, 0x50, 0x00];

    // 2007-1-31 Quests R12 +0x23C (dumps/2007-1-31/Quests-R12-rwID_CONVERSATION.txt line 39).
    private static readonly byte[] Npc1Status = [0x04, 0x00];

    private static readonly byte[] StartOneStatus = [0x00, 0x01];
    private static readonly byte[] ChoiceOnStatus = [0x04, 0x04, 0x00];
    private static readonly byte[] ChoiceOffStatus = [0x04, 0x00, 0x00];
    private static readonly byte[] TaggedStatus = [0x04, 0x40];
    private static readonly byte[] TwiceStatus = [0x04, 0x04, 0x04];
    private static readonly byte[] NoStartStatus = [0x00, 0x04, 0x00];

    private static readonly byte[] Numbers0To3 = [0, 1, 2, 3];
    private static readonly byte[] DyingManNexts = [255, 1, 255, 3];
    private static readonly uint[] DyingManWords = [1, 0, 0, 0];
    private static readonly byte?[] DyingManStateElements = [1, 7, 10, 16];
    private static readonly byte?[] DyingManBlockElements = [2, 8, 11, 17];
    private static readonly byte?[] DyingManLineElements = [3, 9, 12, 18];
    private static readonly byte?[] DyingManChoiceElements = [5, 6, 14, 15];
    private static readonly byte?[] DyingManStateStatuses = [1, 0, 0, 0];
    private static readonly byte[] DyingManTargets = [1, 2, 3, 3];
    private static readonly int[] DyingManH24StateOffsets = [0x58, 0x70, 0x88, 0xA0];
    private static readonly int[] DyingManH24BlockOffsets = [0xB8, 0xC0, 0xC8, 0xD0];
    private static readonly int[] DyingManH24LineOffsets = [0xD8, 0x104, 0x130, 0x15C];
    private static readonly int[] DyingManH24ChoiceOffsets = [0x198, 0x1E8, 0x238, 0x288];
    private static readonly int[] DyingManH28StateOffsets = [0x54, 0x68, 0x7C, 0x90];
    private static readonly int[] DyingManH28LineOffsets = [0xA4, 0x130, 0x1BC, 0x248];
    private static readonly int[] DyingManH28ChoiceOffsets = [0x2E4, 0x378, 0x40C, 0x4A0];

    // Keys of dumps/2007-4-27/Quests-R13 (lines 71 to 78) and dumps/2006-11-21/RhaltaOb_4-R1 (lines 99 to 106).
    private static readonly uint[] DyingManLineKeys = [0x577DCD94, 0x577DCD95, 0x577DCD96, 0x577DCD97];
    private static readonly uint[] DyingManChoiceKeys = [0x6463C5FB, 0x6463C5FC, 0x6463C63D, 0x6463C63E];

    private static readonly string[] Npc1Order = ["Conversation", "State", "Group", "Choice", "Line"];
    /// <summary>
    ///     The other arrays reversed behind the Conversation array, which stays first: the family is the target of the
    ///     pair at block offset 0, the header's Conversation pointer, which retail always places right after the header
    ///     (LAYOUT.md 5: targets 0x24, 0x1C on every resource; 11.1: 0x28).
    /// </summary>
    private static readonly string[] ReversedOrder = ["Conversation", "Choice", "Group", "Line", "Block", "State"];

    private static readonly int[] IndexOne = [1];
    private static readonly int[] IndexZero = [0];
    private static readonly int[] IndexesZeroAndTwo = [0, 2];

    private static readonly (uint Field, uint Target)[] HeaderAt24 = [(0, 0x24)];
    private static readonly (uint Field, uint Target)[] HeaderAt20 = [(0, 0x20)];
    private static readonly (uint Field, uint Target)[] NullHeader = [(0, 0xFFFFFFFF)];
    private static readonly (uint Field, uint Target)[] NoPairs = [];

    /// <summary>A null pair at block offset 0xD8, DyingMan's Line 0 key field, which is no pointer field.</summary>
    private static readonly (uint Field, uint Target)[] ExtraKeyPair = [(0xD8, 0xFFFFFFFF)];

    private static readonly string[] ValueFindingChecks = ["C12", "C9", "C16", "C14"];

    private static readonly string[] ValueFindingTexts =
    [
        "The hash of conversation 0 (DyingMan) at block 0x28 is 0x20B143F6; the fold of its name is 0x20B143F7.",
        "The fill at State +0xD (block 0x65) is 00 CD CD; every measured fill byte is 0xCD.",
        "The word of State 2 of conversation 0 (block 0x98) is 2; every measured one is 0 or 1.",
        "The next of State 1 of conversation DyingMan is 9, neither 255 nor the number of one of its States."
    ];

    private static readonly string[] ContentNoteTexts =
    [
        "A stored start of 255: conversation Zurul_Intro holds 255 at +0x28.",
        "A State number stored more than once: 2 States of conversation Zurul_Intro are numbered 0 (stored indexes 0, 2).",
        "A choice target of 255: choice Choice_A of conversation Zurul_Intro."
    ];

    /// <summary>A 31-byte tag: with its 0x00 it fills the 32-byte buffer at +0x2D exactly, so the target at +0x4D follows it at once.</summary>
    private const string Tag31 = "CONV Demo3_GK_CH4_ABCDEFGHIJKLM";

    /// <summary>
    ///     DyingMan as 2007-4-27 Quests R13 stores it (LAYOUT.md 3.2; dump lines 7 to 51): 4 States, 4 Blocks, 4 Lines, 2
    ///     groups, 4 Choices, numbers 0 to 3, next 255, 1, 255, 3, targets 1, 2, 3, 3, status <c>04 14 00 50 00</c>.
    ///     Every value read back, and the container's L 1049, B 733 and N 35 and every record offset equal the dump's (K3
    ///     2007-4-27 line 15), which anchors the fixture's own tables to the data. Catches number and next swapped, the
    ///     status packing reversed (the set elements would be 2, 5, 6, 12, 13), an element number read from the wrong
    ///     byte, a key not read from +0x00, and any size or offset off.
    /// </summary>
    [Fact]
    public void H24_DyingManShape_ReadsEveryStoredValue()
    {
        var built = Build(H24, [DyingMan(true)]);

        var resource = Read(built);

        Assert.Equal(OblivionPspConversationFamily.H24, resource.Family);
        Assert.Equal(1049, resource.Container.DeclaredLength);
        Assert.Equal(733, resource.Container.BlockLength);
        Assert.Equal(35, resource.Container.Fixups.Count);
        Assert.Empty(resource.Findings);
        var conversation = Assert.Single(resource.Conversations);
        Assert.Equal(0x24, conversation.BlockOffset);
        Assert.Equal("DyingMan", conversation.Name);
        Assert.True(conversation.NameTerminated);
        Assert.Equal(0x20B143F7u, conversation.StoredHash);
        Assert.Equal(0, conversation.StoredStart);
        Assert.Equal(4, conversation.StateCount);
        Assert.Equal((byte?)19, conversation.ElementCount);
        Assert.Equal(DyingManStatus, conversation.StatusBytes?.ToArray());
        Assert.Equal(0x2D8, built.Offsets["status 0"]);

        var states = conversation.States;
        Assert.Equal(DyingManH24StateOffsets, states.Select(static state => state.BlockOffset));
        Assert.Equal(Numbers0To3, states.Select(static state => state.Number));
        Assert.Equal(DyingManNexts, states.Select(static state => state.Next));
        Assert.Equal(DyingManWords, states.Select(static state => state.StoredWord));
        Assert.Equal(DyingManStateElements, states.Select(static state => state.ElementNumber));
        Assert.Equal(DyingManStateStatuses, states.Select(static state => state.Status));
        Assert.All(states, static state => Assert.Equal((byte?)0xFF, state.ByteAt0A));
        Assert.All(states, static state => Assert.Empty(state.Unknown));

        var blocks = states.SelectMany(static state => state.Blocks).ToArray();
        Assert.Equal(DyingManH24BlockOffsets, blocks.Select(static block => block.BlockOffset));
        Assert.Equal(DyingManBlockElements, blocks.Select(static block => (byte?)block.ElementNumber));
        Assert.All(blocks, static block => Assert.Equal((0, 1, 0, (byte?)0), (block.FirstLine, block.LineCount, (int)block.ByteAt04, block.Status)));

        var lines = states.SelectMany(static state => state.Lines).ToArray();
        Assert.Equal(DyingManH24LineOffsets, lines.Select(static line => line.BlockOffset));
        Assert.Equal(DyingManLineKeys, lines.Select(static line => line.Key));
        Assert.Equal("Text_RhaltaOb_4_3", lines[2].IdName);
        Assert.Equal(DyingManLineElements, lines.Select(static line => line.ElementNumber));
        Assert.All(lines, static line => Assert.Equal((byte?)255, line.Target));
        Assert.All(lines, static line => Assert.Equal((byte?)0, line.Status));
        Assert.All(lines, static line => Assert.Null(line.InlineText));
        Assert.All(lines, static line => Assert.Empty(line.Actions));

        Assert.Equal(0x188, states[0].Groups[0].BlockOffset);
        Assert.Equal((byte?)4, states[0].Groups[0].ElementNumber);
        Assert.Equal((byte?)13, states[2].Groups[0].ElementNumber);
        Assert.Empty(states[1].Groups);

        var choices = states.SelectMany(static state => state.Groups).SelectMany(static group => group.Choices).ToArray();
        Assert.Equal(DyingManH24ChoiceOffsets, choices.Select(static choice => choice.BlockOffset));
        Assert.Equal(DyingManChoiceKeys, choices.Select(static choice => choice.Key));
        Assert.Equal("Choice_RhaltaOb_4_1b", choices[1].IdName);
        Assert.Equal(DyingManTargets, choices.Select(static choice => choice.Target));
        Assert.Equal(DyingManChoiceElements, choices.Select(static choice => choice.ElementNumber));
        Assert.All(choices, static choice => Assert.Equal((byte?)1, choice.Status));
        Assert.All(choices, static choice => Assert.Equal(string.Empty, choice.Tag));
        Assert.All(choices, static choice => Assert.Null(choice.FiledTag));
        Assert.All(choices, static choice => Assert.Equal((int?)0, choice.OwnerConversationIndex));
        Assert.All(choices, static choice => Assert.Null(choice.WordAt90));
        Assert.Equal(2, resource.StateUsedByChoice(conversation, choices[1]));
        Assert.False(resource.ChoiceTargetIsIndex);
    }

    /// <summary>
    ///     An H24 Line with two Action records and a target, and a group with a tagged Choice of status 0 and an untagged
    ///     one with an Action: the Action records in order, the rule 10 and 11 splits, the tag and its filed text, the
    ///     owner, the statuses. Catches Actions taken from another run, the tag read at another offset, the H24 Action
    ///     count read from the target byte.
    /// </summary>
    [Fact]
    public void H24_TaggedChoiceAndTwoActions_ReadEveryStoredValue()
    {
        FixtureState[] states =
        [
            new(0, 0xFF,
                [Line("Demo3_AC1_GK_CH2_S2", 3, new FixtureAction("CONV Demo3_GK_CH4 ON"), new FixtureAction("Demo3_AC1_PQ_T2Done"))],
                Word: 1),
            new(3, 0xFF, [],
                [Choice("Demo3_AC1_GK_CH4", 0, "CONV Demo3_GK_CH4"), Choice("Demo3_AC1_GK_CH2", 0, string.Empty, new FixtureAction("Q2_on"))])
        ];
        var built = Build(H24, [new FixtureConversation("D3_AC1_GK_Conv", 0, states, TaggedStatus)]);

        var resource = Read(built);

        Assert.Empty(resource.Findings);
        Assert.Equal(20, resource.Container.Fixups.Count);
        var conversation = Assert.Single(resource.Conversations);
        var line = Assert.Single(conversation.States[0].Lines);
        Assert.Equal((byte?)3, line.Target);
        Assert.Equal(1, resource.StateUsedByLine(conversation, line));
        Assert.Equal(2, line.Actions.Count);
        var conv = line.Actions[0];
        Assert.Equal(built.Offsets["action 0"], conv.BlockOffset);
        Assert.Equal("CONV Demo3_GK_CH4 ON", conv.Text);
        Assert.Equal(string.Empty, conv.SecondText);
        Assert.False(conv.Inline);
        Assert.Equal("CONV", conv.MessageName);
        Assert.Equal("Demo3_GK_CH4 ON", conv.Parameter);
        Assert.Equal(new OblivionPspConvCommand("Demo3_GK_CH4", "ON"), conv.ConvCommand);
        Assert.True(conv.ConvCommand?.IsOn);
        Assert.Equal("Demo3_AC1_PQ_T2Done", line.Actions[1].MessageName);
        Assert.Null(line.Actions[1].Parameter);
        Assert.Null(line.Actions[1].ConvCommand);

        Assert.Empty(conversation.States[1].Blocks);
        var choices = Assert.Single(conversation.States[1].Groups).Choices;
        Assert.Equal("CONV Demo3_GK_CH4", choices[0].Tag);
        Assert.Equal("Demo3_GK_CH4", choices[0].FiledTag);
        Assert.Equal((byte?)0, choices[0].Status);
        Assert.Equal((byte?)6, choices[0].ElementNumber);
        Assert.Equal((int?)0, choices[0].OwnerConversationIndex);
        Assert.Empty(choices[0].Actions);
        Assert.Equal(string.Empty, choices[1].Tag);
        Assert.Null(choices[1].FiledTag);
        Assert.Equal((byte?)1, choices[1].Status);
        Assert.Equal((byte?)7, choices[1].ElementNumber);
        var picked = Assert.Single(choices[1].Actions);
        Assert.Equal(built.Offsets["action 2"], picked.BlockOffset);
        Assert.Equal("Q2_on", picked.Text);
        Assert.Equal(0, resource.StateUsedByChoice(conversation, choices[1]));
    }

    /// <summary>
    ///     NPC1 as 2007-1-31 Quests R12 stores it (its array order: Conversation, State, group, Choice, Line; dump lines 4 to
    ///     46), with a target of 0 and the inline action <c>HU1_SQ1_Start</c> on its last Line (the same 140 bytes): L 682,
    ///     B 550, N 12 and every record offset equal the dump's. The inline text gives one inline Action at the record
    ///     + 0x48; the 36-byte zero run is kept by place. Catches a Line target read from +0x89 (the element), an inline
    ///     Action made from an empty text, the H1C Choice target read at the H28 +0x8C.
    /// </summary>
    [Fact]
    public void H1C_InlineActionAndLineTarget_ReadEveryStoredValue()
    {
        var built = Build(H1C, [Npc1()], new FixtureOptions(ArrayOrder: Npc1Order));

        var resource = Read(built);

        Assert.Equal(OblivionPspConversationFamily.H1C, resource.Family);
        Assert.Equal((682, 550, 12), (resource.Container.DeclaredLength, resource.Container.BlockLength, resource.Container.Fixups.Count));
        Assert.Empty(resource.Findings);
        var conversation = Assert.Single(resource.Conversations);
        Assert.Equal(0x1C, conversation.BlockOffset);
        Assert.Equal(0x002C22B2u, conversation.StoredHash);
        Assert.Equal((byte?)7, conversation.ElementCount);
        Assert.Equal(Npc1Status, conversation.StatusBytes?.ToArray());
        Assert.Equal(0x224, built.Offsets["status 0"]);

        var first = conversation.States[0];
        Assert.Equal(0x50, first.BlockOffset);
        Assert.Equal((0, 255, 1u), ((int)first.Number, (int)first.Next, first.StoredWord));
        Assert.Equal((byte?)1, first.ElementNumber);
        Assert.Equal((byte?)1, first.Status);
        Assert.Null(first.ByteAt0A);
        Assert.Empty(first.Lines);
        Assert.Equal(2, first.Unknown.Count);
        Assert.Equal(("State", 0x10, 1), (first.Unknown[0].Record, first.Unknown[0].Offset, first.Unknown[0].Bytes.Length));

        var group = Assert.Single(first.Groups);
        Assert.Equal(0x78, group.BlockOffset);
        Assert.Equal((byte?)2, group.ElementNumber);
        var choice = Assert.Single(group.Choices);
        Assert.Equal(0x80, choice.BlockOffset);
        Assert.Equal(0x6462AD39u, choice.Key);
        Assert.Equal("Choice_RhaltaOb_2_1a", choice.IdName);
        Assert.Equal(1, choice.Target);
        Assert.Equal((byte?)3, choice.ElementNumber);
        Assert.Equal((byte?)0, choice.Status);
        Assert.Null(choice.Tag);
        Assert.Null(choice.OwnerConversationIndex);
        Assert.Null(choice.WordAt90);
        Assert.Equal(string.Empty, choice.InlineText);
        Assert.Empty(choice.Actions);
        Assert.Equal(("Choice", 0x24, 36), (choice.Unknown[0].Record, choice.Unknown[0].Offset, choice.Unknown[0].Bytes.Length));

        var second = conversation.States[1];
        Assert.Equal(0x64, second.BlockOffset);
        Assert.Equal((1, 1, 0u), ((int)second.Number, (int)second.Next, second.StoredWord));
        Assert.Equal((byte?)4, second.ElementNumber);
        Assert.Equal((byte?)0, second.Status);
        Assert.Equal(0x10C, second.Lines[0].BlockOffset);
        Assert.Equal(0x577DC512u, second.Lines[0].Key);
        Assert.Equal((byte?)5, second.Lines[0].ElementNumber);
        Assert.Equal((byte?)255, second.Lines[0].Target);
        Assert.Empty(second.Lines[0].Actions);
        var last = second.Lines[1];
        Assert.Equal(0x198, last.BlockOffset);
        Assert.Equal(0x473667B4u, last.Key);
        Assert.Equal("Text_RhaltaOb_2_1b", last.IdName);
        Assert.Equal((byte?)6, last.ElementNumber);
        Assert.Equal((byte?)0, last.Target);
        Assert.Equal("HU1_SQ1_Start", last.InlineText);
        Assert.Equal(string.Empty, last.InlineSecondText);
        var action = Assert.Single(last.Actions);
        Assert.Equal((0x198 + 0x48, "HU1_SQ1_Start", true), (action.BlockOffset, action.Text, action.Inline));
        Assert.Null(action.Parameter);
        Assert.Equal(0, resource.StateUsedByLine(conversation, last));
        Assert.Equal(IndexZero, resource.StatesNamedByLine(conversation, last));
        Assert.Equal(1, resource.StateUsedByNext(conversation, conversation.States[1]));
    }

    /// <summary>
    ///     DyingMan as 2006-11-21 RhaltaOb_4 R1 stores it (L 11.2; dump lines 4 to 97): u32 header counts, no element
    ///     numbers, no status bytes, no Line target, Choice word +0x90 of 1. L 1496, B 1332, N 16 and every offset equal the
    ///     dump's (K3 2006-11-21 line 18). Catches count bytes read where words are stored (the counts would read 1, 0,
    ///     0, 0, 4), number and next read at the H1C +0x08 and +0x09 (they would read 1 and 1), a Line target invented
    ///     from +0x88.
    /// </summary>
    [Fact]
    public void H28_WordCountsAndNoElementNumbers_ReadEveryStoredValue()
    {
        var built = Build(H28, [DyingMan(false)]);

        var resource = Read(built);

        Assert.Equal(OblivionPspConversationFamily.H28, resource.Family);
        Assert.Equal((1496, 1332, 16), (resource.Container.DeclaredLength, resource.Container.BlockLength, resource.Container.Fixups.Count));
        Assert.Empty(resource.Findings);
        Assert.True(resource.ChoiceTargetIsIndex);
        var conversation = Assert.Single(resource.Conversations);
        Assert.Equal(0x28, conversation.BlockOffset);
        Assert.Equal(0x20B143F7u, conversation.StoredHash);
        Assert.Null(conversation.ElementCount);
        Assert.Null(conversation.StatusBytes);

        var states = conversation.States;
        Assert.Equal(DyingManH28StateOffsets, states.Select(static state => state.BlockOffset));
        Assert.Equal(Numbers0To3, states.Select(static state => state.Number));
        Assert.Equal(DyingManNexts, states.Select(static state => state.Next));
        Assert.Equal(DyingManWords, states.Select(static state => state.StoredWord));
        Assert.All(states, static state => Assert.Null(state.ElementNumber));
        Assert.All(states, static state => Assert.Null(state.Status));
        Assert.All(states, static state => Assert.Null(state.ByteAt0A));
        Assert.All(states, static state => Assert.Empty(state.Blocks));
        Assert.All(states, static state => Assert.Equal(2, state.Unknown.Count));

        var lines = states.SelectMany(static state => state.Lines).ToArray();
        Assert.Equal(DyingManH28LineOffsets, lines.Select(static line => line.BlockOffset));
        Assert.Equal(DyingManLineKeys, lines.Select(static line => line.Key));
        Assert.All(lines, static line => Assert.Null(line.Target));
        Assert.All(lines, static line => Assert.Null(line.ElementNumber));
        Assert.All(lines, static line => Assert.Equal(string.Empty, line.InlineText));
        Assert.All(lines, static line => Assert.Equal(string.Empty, line.InlineSecondText));
        Assert.All(lines, static line => Assert.Empty(line.Actions));
        Assert.All(lines, static line => Assert.Equal(2, line.Unknown.Count));
        Assert.Equal(-1, resource.StateUsedByLine(conversation, lines[0]));

        Assert.Equal(0x2D4, states[0].Groups[0].BlockOffset);
        Assert.Null(states[0].Groups[0].ElementNumber);
        var choices = states.SelectMany(static state => state.Groups).SelectMany(static group => group.Choices).ToArray();
        Assert.Equal(DyingManH28ChoiceOffsets, choices.Select(static choice => choice.BlockOffset));
        Assert.Equal(DyingManChoiceKeys, choices.Select(static choice => choice.Key));
        Assert.Equal(DyingManTargets, choices.Select(static choice => choice.Target));
        Assert.All(choices, static choice => Assert.Equal((uint?)1, choice.WordAt90));
        Assert.All(choices, static choice => Assert.Null(choice.Tag));
        Assert.All(choices, static choice => Assert.Null(choice.ElementNumber));
        Assert.All(choices, static choice => Assert.Null(choice.Status));
        Assert.Equal(2, resource.StateUsedByChoice(conversation, choices[1]));
    }

    /// <summary>
    ///     The 14 record sizes of the layout study's wrong-layout controls (LAYOUT.md 7, C20; K3 2007-4-27 lines 112 to 116,
    ///     2006-11-21 lines 64 to 68): a payload whose records have that size is REFUSED by the reader of the true tables.
    ///     The container itself reads (the refusal is the conversation reader's). Near misses: the true sizes read (the
    ///     worked fixtures). Catches a reader that drops the record-start, tiling or pointer-set check.
    /// </summary>
    /// <param name="family">The family.</param>
    /// <param name="record">The record whose size is changed.</param>
    /// <param name="size">The size written.</param>
    [Theory]
    [InlineData("H24", "Line", 48)]
    [InlineData("H24", "State", 20)]
    [InlineData("H24", "Choice", 76)]
    [InlineData("H24", "Block", 12)]
    [InlineData("H24", "Conversation", 56)]
    [InlineData("H1C", "Line", 144)]
    [InlineData("H1C", "State", 24)]
    [InlineData("H1C", "Choice", 136)]
    [InlineData("H1C", "Conversation", 56)]
    [InlineData("H28", "Line", 144)]
    [InlineData("H28", "State", 24)]
    [InlineData("H28", "Choice", 140)]
    [InlineData("H28", "Conversation", 52)]
    [InlineData("H28", "Group", 12)]
    public void DesynchronisedSize_IsRefused(string family, string record, int size)
    {
        var built = BaseShape(family, WithSize(TablesOf(family), record, size));

        AssertRefusedByTheReader(built.Payload);
    }

    /// <summary>
    ///     Each family's records under each other family's type header (the study's "the tables of" controls, K3 2007-4-27
    ///     lines 110 and 111, 2006-11-21 lines 62 and 63, and the pairs round 2 predicted): REFUSED. Catches a reader
    ///     that picks the family by anything but the header length, or reads one family's records with another's tables
    ///     without noticing.
    /// </summary>
    /// <param name="records">The family the records are written in.</param>
    /// <param name="header">The family whose header form is written over them.</param>
    [Theory]
    [InlineData("H24", "H1C")]
    [InlineData("H24", "H28")]
    [InlineData("H1C", "H24")]
    [InlineData("H1C", "H28")]
    [InlineData("H28", "H24")]
    [InlineData("H28", "H1C")]
    public void DesynchronisedCrossFamily_IsRefused(string records, string header)
    {
        var tables = TablesOf(records);
        var built = BaseShape(records, tables, TablesOf(header));

        AssertRefusedByTheReader(built.Payload);
    }

    /// <summary>
    ///     The 14 silently mis-valued controls of the design (DESIGN-R2 7.3): in each, two neighboring places hold different
    ///     values, and the reader must READ the payload and give each value where it was written. A reader that swaps or
    ///     shifts the two fields reads the other value and fails.
    /// </summary>
    /// <param name="control">The control.</param>
    [Theory]
    [InlineData("H28 State number +0x12 against next +0x13")]
    [InlineData("H1C State number +0x08 against next +0x09")]
    [InlineData("H24 State number +0x08 against next +0x09")]
    [InlineData("Conversation start +0x28 against State count +0x29")]
    [InlineData("H1C Line target +0x88 against element +0x89")]
    [InlineData("H24 Line target +0x29 against element +0x2A")]
    [InlineData("H24 Line Action count +0x28 against target +0x29")]
    [InlineData("H24 Choice target +0x4D against element +0x4E")]
    [InlineData("H24 tag +0x2D against target +0x4D")]
    [InlineData("H28 Choice target +0x8C against the word at +0x90")]
    [InlineData("Inline first text against second text")]
    [InlineData("H24 State word +0x10 against element +0x14")]
    [InlineData("H1C Line count +0x0A against group count +0x0B")]
    [InlineData("Status packing")]
    public void MisValued_IsReadAsWritten(string control)
    {
        switch (control)
        {
            case "H28 State number +0x12 against next +0x13":
                AssertNumberAndNext(H28);
                break;
            case "H1C State number +0x08 against next +0x09":
                AssertNumberAndNext(H1C);
                break;
            case "H24 State number +0x08 against next +0x09":
                AssertNumberAndNext(H24);
                break;
            case "Conversation start +0x28 against State count +0x29":
                AssertStartAndCount();
                break;
            case "H1C Line target +0x88 against element +0x89":
                AssertLineTarget(H1C, 2);
                break;
            case "H24 Line target +0x29 against element +0x2A":
                AssertLineTarget(H24, 3);
                break;
            case "H24 Line Action count +0x28 against target +0x29":
                AssertActionCountAndTarget();
                break;
            case "H24 Choice target +0x4D against element +0x4E":
                AssertChoiceTargetAndElement();
                break;
            case "H24 tag +0x2D against target +0x4D":
                AssertTagAndTarget();
                break;
            case "H28 Choice target +0x8C against the word at +0x90":
                AssertH28TargetAndWord();
                break;
            case "Inline first text against second text":
                AssertInlineTexts();
                break;
            case "H24 State word +0x10 against element +0x14":
                AssertStateWordAndElement();
                break;
            case "H1C Line count +0x0A against group count +0x0B":
                AssertLineAndGroupCounts();
                break;
            case "Status packing":
                AssertStatusPacking();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(control), control, "No such control.");
        }
    }

    /// <summary>
    ///     Rule 10 (VERIFY.md section 5, Read by both): the message name is the text before the first space and the
    ///     parameter everything after it, leading spaces kept; a text without a space has no parameter. Rule 11: CONV with a
    ///     parameter splits into tag and word. Catches a split at the last space, a trimmed parameter, a CONV command made
    ///     from another name.
    /// </summary>
    [Fact]
    public void Action_SplitsAtTheFirstSpace()
    {
        var conv = new OblivionPspConversationAction(0, "CONV Demo3_GK_CH4 ON", string.Empty, false);
        var bare = new OblivionPspConversationAction(0, "StartBobby", string.Empty, false);
        var spaced = new OblivionPspConversationAction(0, "A  B", string.Empty, false);
        var other = new OblivionPspConversationAction(0, "CONVX Demo3_GK_CH4 ON", string.Empty, false);
        var noWord = new OblivionPspConversationAction(0, "CONV Demo3_GK_CH4", string.Empty, false);

        Assert.Equal("CONV", conv.MessageName);
        Assert.Equal("Demo3_GK_CH4 ON", conv.Parameter);
        Assert.Equal(new OblivionPspConvCommand("Demo3_GK_CH4", "ON"), conv.ConvCommand);
        Assert.Equal("StartBobby", bare.MessageName);
        Assert.Null(bare.Parameter);
        Assert.Null(bare.ConvCommand);
        Assert.Equal("A", spaced.MessageName);
        Assert.Equal(" B", spaced.Parameter);
        Assert.Null(other.ConvCommand);
        Assert.Equal(new OblivionPspConvCommand("Demo3_GK_CH4", null), noWord.ConvCommand);
        Assert.False(noWord.ConvCommand?.IsOn);
    }

    /// <summary>
    ///     Rule 11: only the word exactly <c>ON</c> offers (ordinal; <c>On</c>, <c>ON </c> and <c>OFF</c> do not). Catches
    ///     a case-insensitive or trimmed comparison.
    /// </summary>
    /// <param name="word">The word after the tag.</param>
    /// <param name="on">Whether it offers.</param>
    [Theory]
    [InlineData("ON", true)]
    [InlineData("On", false)]
    [InlineData("ON ", false)]
    [InlineData("OFF", false)]
    public void ConvCommand_IsOnOnlyForExactlyOn(string word, bool on)
    {
        var action = new OblivionPspConversationAction(0, "CONV Demo3_GK_CH4 " + word, string.Empty, false);

        Assert.True(action.ConvCommand.HasValue);
        var command = action.ConvCommand.GetValueOrDefault();
        Assert.Equal("Demo3_GK_CH4", command.Tag);
        Assert.Equal(word, command.Word);
        Assert.Equal(on, command.IsOn);
    }

    /// <summary>
    ///     Rule 11: a tag is filed under the text after its first space, the spaces and tabs right after it skipped; a tag
    ///     without a space and a Choice without a tag are filed under nothing. Catches a filed text that keeps the tab, one
    ///     cut at the last space, and an empty string for no space.
    /// </summary>
    [Fact]
    public void FiledTag_SkipsSpacesAndTabsAfterTheFirstSpace()
    {
        Assert.Equal("X", ChoiceWithTag("CONV \tX").FiledTag);
        Assert.Equal("Demo3_GK_CH2", ChoiceWithTag("CONV Demo3_GK_CH2").FiledTag);
        Assert.Equal("A B", ChoiceWithTag("CONV A B").FiledTag);
        Assert.Null(ChoiceWithTag("CONVX").FiledTag);
        Assert.Null(ChoiceWithTag(string.Empty).FiledTag);
        Assert.Null(ChoiceWithTag(null).FiledTag);
    }

    /// <summary>
    ///     Rule 5 (2006-11-21, Read by both): an H28 Choice target is a State INDEX. States numbered 5 and 6; target 1 names
    ///     index 1 (numbered 6), with a content note. The near miss, the same conversation as H1C, reads target 1 as a
    ///     NUMBER: no State has it, a value finding. Catches the index rule applied to every family or to none.
    /// </summary>
    [Fact]
    public void H28_ChoiceTargetIsAnIndex()
    {
        var h28 = Read(Build(H28, [IndexConversation()]));
        var h1c = Read(Build(H1C, [IndexConversation()]));

        var conversation = h28.Conversations[0];
        var choice = conversation.States[0].Groups[0].Choices[0];
        Assert.True(h28.ChoiceTargetIsIndex);
        Assert.Equal(IndexOne, h28.StatesNamedByChoice(conversation, choice));
        Assert.Equal(1, h28.StateUsedByChoice(conversation, choice));
        Assert.Equal(6, conversation.States[1].Number);
        var note = Assert.Single(h28.Findings);
        Assert.Equal((OblivionPspFindingClass.ContentNote, "C14"), (note.Class, note.Check));
        Assert.Equal(
            "A choice target whose State holds another number: choice Choice_A of conversation RO7_q2 has the target 1; the State at index 1 is numbered 6.",
            note.Text);

        var numbered = h1c.Conversations[0];
        var sameChoice = numbered.States[0].Groups[0].Choices[0];
        Assert.False(h1c.ChoiceTargetIsIndex);
        Assert.Empty(h1c.StatesNamedByChoice(numbered, sameChoice));
        Assert.Equal(-1, h1c.StateUsedByChoice(numbered, sameChoice));
        var finding = Assert.Single(h1c.Findings);
        Assert.Equal((OblivionPspFindingClass.ValueFinding, "C14"), (finding.Class, finding.Check));
        Assert.Equal(
            "The target of choice Choice_A of conversation RO7_q2 is 1, neither 255 nor the number of one of its States.",
            finding.Text);
    }

    /// <summary>
    ///     Rule 2 (Read by both): a number names the FIRST State in stored order that holds it. Numbers 0, 1, 0: a Choice
    ///     target 0, a Line target 0 and a next 0 all use index 0 and name indexes 0 and 2; 255 names none. Catches a lookup
    ///     by index, the last State of a number, and a target of 255 taken as a number.
    /// </summary>
    [Fact]
    public void H24_TargetNamesTheFirstStateOfItsNumber()
    {
        var resource = Read(Build(H24, [TwiceConversation(Viska, 0, 0, TwiceStatus)]));

        var conversation = resource.Conversations[0];
        var choice = conversation.States[0].Groups[0].Choices[0];
        var line = conversation.States[1].Lines[0];
        Assert.Equal(0, resource.StateUsedByChoice(conversation, choice));
        Assert.Equal(IndexesZeroAndTwo, resource.StatesNamedByChoice(conversation, choice));
        Assert.Equal(0, resource.StateUsedByLine(conversation, line));
        Assert.Equal(IndexesZeroAndTwo, resource.StatesNamedByLine(conversation, line));
        Assert.Equal(0, resource.StateUsedByNext(conversation, conversation.States[1]));
        Assert.Equal(IndexesZeroAndTwo, resource.StatesNamedByNext(conversation, conversation.States[1]));
        Assert.Equal(-1, resource.StateUsedByNext(conversation, conversation.States[0]));
        Assert.Empty(resource.StatesNamedByNext(conversation, conversation.States[0]));
        Assert.Equal(-1, resource.StateUsedByLine(conversation, conversation.States[0].Lines[0]));
        Assert.Equal(0, conversation.FirstStateIndexWithNumber(0));
        Assert.Equal(-1, conversation.FirstStateIndexWithNumber(255));
        Assert.Equal(
            "A State number stored more than once: 2 States of conversation HU1_SQ2_Viska are numbered 0 (stored indexes 0, 2).",
            Assert.Single(resource.Findings).Text);
    }

    /// <summary>
    ///     The same H24 content with its other arrays in the reverse order behind the Conversation array (and the empty
    ///     Action array, a null header pointer, in both) gives the same model apart from the block offsets. Catches a
    ///     reader that finds arrays by position.
    /// </summary>
    [Fact]
    public void Read_ArraysPermutedAndANullArray_GiveTheSameModel()
    {
        var stored = Build(H24, [DyingMan(true)]);
        var permuted = Build(H24, [DyingMan(true)], new FixtureOptions(ArrayOrder: ReversedOrder));

        var first = Read(stored);
        var second = Read(permuted);

        Assert.NotEqual(stored.Offsets["state 0.0"], permuted.Offsets["state 0.0"]);
        Assert.NotEqual(stored.Offsets["choice 0.0.0"], permuted.Offsets["choice 0.0.0"]);
        Assert.True(first.Container.TryGetFixup(0x18, out var storedAction));
        Assert.Null(storedAction.TargetOffset);
        Assert.True(second.Container.TryGetFixup(0x18, out var permutedAction));
        Assert.Null(permutedAction.TargetOffset);
        Assert.Equal(Describe(first, false), Describe(second, false));
        Assert.NotEqual(Describe(first, true), Describe(second, true));
    }

    /// <summary>The same H1C payload with its pairs in reverse order gives the same model, offsets included. Catches a reader that depends on the pair order.</summary>
    [Fact]
    public void Read_PairsReversed_GiveTheSameModel()
    {
        var first = Read(Build(H1C, [Npc1()], new FixtureOptions(ArrayOrder: Npc1Order)));
        var second = Read(Build(H1C, [Npc1()], new FixtureOptions(ArrayOrder: Npc1Order, ReversePairs: true)));

        Assert.NotEqual(first.Container.Fixups[0].FieldOffset, second.Container.Fixups[0].FieldOffset);
        Assert.Equal(Describe(first, true), Describe(second, true));
    }

    /// <summary>
    ///     The three authored oddities of C14T are content notes, in walking order, and the stored values are kept: a
    ///     stored start of 255, a number stored twice, a Choice target of 255. Catches a reader that refuses them,
    ///     substitutes State 0 for 255, or counts them as value findings.
    /// </summary>
    [Fact]
    public void ContentNotes_AreListedAndTheModelIsKept()
    {
        var resource = Read(Build(H24, [TwiceConversation("Zurul_Intro", 0xFF, 0xFF, NoStartStatus)]));

        var conversation = resource.Conversations[0];
        Assert.Equal(255, conversation.StoredStart);
        Assert.Equal(-1, conversation.FirstStateIndexWithNumber(conversation.StoredStart));
        Assert.Equal(255, conversation.States[0].Groups[0].Choices[0].Target);
        Assert.All(resource.Findings, static finding => Assert.Equal(
            (OblivionPspFindingClass.ContentNote, "C14"), (finding.Class, finding.Check)));
        Assert.Equal(ContentNoteTexts, resource.Findings.Select(static finding => finding.Text));
    }

    /// <summary>
    ///     DyingMan with four stored values changed: the conversation hash (C12), a State fill byte (C9), a State word of 2
    ///     (C16) and a next of 9 (C14). Each is a value finding with its text, in walking order, and the changed values are
    ///     read as stored. Catches a reader that refuses a value finding or misses one of the checks.
    /// </summary>
    [Fact]
    public void ValueFindings_AreListedAndTheModelIsKept()
    {
        var built = Build(H24, [DyingMan(true)]);
        var payload = built.Payload;
        payload[0x18 + built.Offsets["conversation 0"] + 0x04] ^= 0x01;
        payload[0x18 + built.Offsets["state 0.0"] + 0x0D] = 0x00;
        payload[0x18 + built.Offsets["state 0.2"] + 0x10] = 0x02;
        payload[0x18 + built.Offsets["state 0.1"] + 0x09] = 0x09;

        var resource = Read(built);

        var conversation = resource.Conversations[0];
        Assert.Equal(0x20B143F6u, conversation.StoredHash);
        Assert.Equal(2u, conversation.States[2].StoredWord);
        Assert.Equal(9, conversation.States[1].Next);
        Assert.All(resource.Findings, static finding => Assert.Equal(OblivionPspFindingClass.ValueFinding, finding.Class));
        Assert.Equal(ValueFindingChecks, resource.Findings.Select(static finding => finding.Check));
        Assert.Equal(ValueFindingTexts, resource.Findings.Select(static finding => finding.Text));
    }

    /// <summary>
    ///     The reader's own refusals before the walk: a type word other than 0x1100 (here 0x1108, the quests' word), a
    ///     first pointer naming 0x20 (no family), no pair at block offset 0, a null pair there. The worked fixtures are the
    ///     near misses. Catches a reader that takes another type's resource or guesses a family.
    /// </summary>
    [Fact]
    public void Read_RefusesAnotherTypeWordAndAHeaderOfNoFamily()
    {
        Assert.Null(OblivionPspConversationReader.TryRead(
            OblivionPspBlockFixtures.Container(0x1108, new byte[0x40], HeaderAt24), out var typeError));
        Assert.Equal("The type word is 0x1108; a conversation resource holds 0x1100.", typeError);
        Assert.Null(OblivionPspConversationReader.TryRead(
            OblivionPspBlockFixtures.Container(ConversationWord, new byte[0x40], HeaderAt20), out var familyError));
        Assert.Equal(
            "The first pointer names block offset 0x20, which is no conversation type header length (0x28, 0x1C or 0x24).",
            familyError);
        Assert.Null(OblivionPspConversationReader.TryRead(
            OblivionPspBlockFixtures.Container(ConversationWord, new byte[0x40], NoPairs), out var missingError));
        Assert.Equal(
            "The block has no fixup pair at block offset 0, where a conversation type header holds its first pointer.",
            missingError);
        Assert.Null(OblivionPspConversationReader.TryRead(
            OblivionPspBlockFixtures.Container(ConversationWord, new byte[0x40], NullHeader), out var nullError));
        Assert.Equal(
            "The fixup pair at block offset 0 is null; a conversation type header's first pointer names the Conversation array.",
            nullError);
    }

    /// <summary>
    ///     Each of the six target helpers refuses a conversation of another resource (its family decides the rule) and
    ///     answers its own. Catches a helper whose ownership check was dropped.
    /// </summary>
    /// <param name="helper">The helper's name.</param>
    [Theory]
    [InlineData("StatesNamedByChoice")]
    [InlineData("StateUsedByChoice")]
    [InlineData("StatesNamedByLine")]
    [InlineData("StateUsedByLine")]
    [InlineData("StatesNamedByNext")]
    [InlineData("StateUsedByNext")]
    public void Helpers_RefuseAConversationOfAnotherResource(string helper)
    {
        var first = Read(Build(H24, [DyingMan(true)]));
        var second = Read(Build(H24, [DyingMan(true)]));
        var foreign = second.Conversations[0];
        Func<OblivionPspConversationResource, OblivionPspConversation, object> call = helper switch
        {
            "StatesNamedByChoice" => static (resource, conversation) =>
                resource.StatesNamedByChoice(conversation, conversation.States[0].Groups[0].Choices[0]),
            "StateUsedByChoice" => static (resource, conversation) =>
                resource.StateUsedByChoice(conversation, conversation.States[0].Groups[0].Choices[0]),
            "StatesNamedByLine" => static (resource, conversation) =>
                resource.StatesNamedByLine(conversation, conversation.States[0].Lines[0]),
            "StateUsedByLine" => static (resource, conversation) =>
                resource.StateUsedByLine(conversation, conversation.States[0].Lines[0]),
            "StatesNamedByNext" => static (resource, conversation) =>
                resource.StatesNamedByNext(conversation, conversation.States[1]),
            "StateUsedByNext" => static (resource, conversation) =>
                resource.StateUsedByNext(conversation, conversation.States[1]),
            _ => throw new ArgumentOutOfRangeException(nameof(helper), helper, "No such helper.")
        };

        Assert.Throws<ArgumentException>(() => call(first, foreign));
        Assert.NotNull(call(first, first.Conversations[0]));
    }

    /// <summary>
    ///     DyingMan as stored (H24; B 733, N 35, the fixup pairs from payload 0x2F9, pair i at 0x2F9 + 8i in the fixture's
    ///     write order) with one place patched, so that exactly one check of the walk, the header or the claims refuses
    ///     it. The refusal text is asserted whole, so a reader that dropped that one check and refused later, at another
    ///     check, fails too. The container reads every case. Patches (payload offset, old, new): two runs, pair 11 (State
    ///     1's Block pointer, field 0x70) target at 0x355, 0xC0 to 0xB8 (State 0's Block); no run, State 1's Block count at
    ///     0x93, 1 to 0; null with a count, pair 11's target at 0x355, 0xC0 to 0xFFFFFFFF; an extra pair (0xD8, null) at
    ///     Line 0's key; owner, pair 27 (Choice 0's owner, field 0x198) target at 0x3D5, 0x24 to 0x28; header pointer
    ///     without a pair, pair 6 (the Action pointer) field at 0x329, 0x18 to 0xD8; a pair among the counts, pair 21 (Line
    ///     0's Action pointer) field at 0x3A1, 0xFC to 0x1C.
    /// </summary>
    /// <param name="patch">The patch.</param>
    /// <param name="expected">The refusal.</param>
    [Theory]
    [InlineData("two runs", "Record 0 of the Block array is named by two runs; the second is the Blocks of State 1 of conversation 0.")]
    [InlineData("no run", "Record 1 of the Block array (block offset 0xC0) is in no run of its parents.")]
    [InlineData("null with a count", "The pointer at block offset 0x70 (the Blocks of State 1 of conversation 0) is null and its count is 1.")]
    [InlineData("extra pair", "The fixup pair at field 0xD8 names no pointer field of the layout.")]
    [InlineData("owner", "The Choice's conversation pointer at block offset 0x198 names block offset 0x28, which is no record start of the Conversation array.")]
    [InlineData("header pointer without a pair", "The type header's pointer at block offset 0x18 has no fixup pair.")]
    [InlineData("pair among the counts", "The fixup pair at field 0x1C lies among the type header's counts, 0x1C to 0x23.")]
    public void PatchedDyingMan_IsRefusedByTheCheckItBreaks(string patch, string expected)
    {
        var payload = patch == "extra pair"
            ? Build(H24, [DyingMan(true)], new FixtureOptions(ExtraPairs: ExtraKeyPair)).Payload
            : Build(H24, [DyingMan(true)]).Payload;
        switch (patch)
        {
            case "two runs":
                PatchWord(payload, 0x355, 0xC0, 0xB8);
                break;
            case "no run":
                Assert.Equal(0x01, payload[0x93]);
                payload[0x93] = 0x00;
                break;
            case "null with a count":
                PatchWord(payload, 0x355, 0xC0, 0xFFFFFFFF);
                break;
            case "extra pair":
                break;
            case "owner":
                PatchWord(payload, 0x3D5, 0x24, 0x28);
                break;
            case "header pointer without a pair":
                PatchWord(payload, 0x329, 0x18, 0xD8);
                break;
            case "pair among the counts":
                PatchWord(payload, 0x3A1, 0xFC, 0x1C);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(patch), patch, "No such patch.");
        }

        Assert.NotNull(OblivionPspBlockResource.TryRead(payload, out var containerError));
        Assert.Null(containerError);
        Assert.Null(OblivionPspConversationReader.TryRead(payload, out var error));
        Assert.Equal(expected, error);
    }

    /// <summary>Rewrites a u32 of a payload after checking the old value (the hand arithmetic of the offsets).</summary>
    private static void PatchWord(byte[] payload, int offset, uint old, uint value)
    {
        Assert.Equal(old, BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(offset)));
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(offset), value);
    }

    private static void AssertNumberAndNext(Tables tables)
    {
        FixtureState[] states =
        [
            new(0, 1, [Line("Text_A")], Word: 1),
            new(1, 0xFF, [Line("Text_B")])
        ];
        var conversation = ReadOne(tables, new FixtureConversation("NPC1", 0, states, Npc1Status));

        Assert.Equal(0, conversation.States[0].Number);
        Assert.Equal(1, conversation.States[0].Next);
        Assert.Equal(1, conversation.States[1].Number);
        Assert.Equal(255, conversation.States[1].Next);
    }

    private static void AssertStartAndCount()
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [Line("Text_A")]),
            new(1, 0xFF, [Line("Text_B")], Word: 1)
        ];
        var conversation = ReadOne(H24, new FixtureConversation("AI_TALK", 1, states, StartOneStatus));

        Assert.Equal(1, conversation.StoredStart);
        Assert.Equal(2, conversation.StateCount);
        Assert.Equal(1, conversation.FirstStateIndexWithNumber(conversation.StoredStart));
        Assert.Equal((byte?)1, conversation.States[1].Status);
    }

    private static void AssertLineTarget(Tables tables, byte element)
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [Line("Text_A", 1)], Word: 1),
            new(1, 0xFF, [Line("Text_B")])
        ];
        var line = ReadOne(tables, new FixtureConversation("Serullo", 0, states, Npc1Status)).States[0].Lines[0];

        Assert.Equal((byte?)1, line.Target);
        Assert.Equal((byte?)element, line.ElementNumber);
    }

    private static void AssertActionCountAndTarget()
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [Line("Text_A", 5, new FixtureAction("StartBobby"), new FixtureAction("Q2_on"))], Word: 1),
            new(5, 0xFF, [Line("Text_B")])
        ];
        var line = ReadOne(H24, new FixtureConversation("Brion", 0, states, Npc1Status)).States[0].Lines[0];

        Assert.Equal(2, line.Actions.Count);
        Assert.Equal((byte?)5, line.Target);
        Assert.Equal("StartBobby", line.Actions[0].Text);
        Assert.Equal("Q2_on", line.Actions[1].Text);
    }

    private static void AssertChoiceTargetAndElement()
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [Line("Text_A")], [Choice("Choice_A", 1)], 1),
            new(1, 0xFF, [Line("Text_B")])
        ];
        var choice = ReadOne(H24, new FixtureConversation("NPC1", 0, states, ChoiceOnStatus))
            .States[0].Groups[0].Choices[0];

        Assert.Equal(1, choice.Target);
        Assert.Equal((byte?)5, choice.ElementNumber);
    }

    private static void AssertTagAndTarget()
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [Line("Text_A")], [Choice("Choice_A", 3, Tag31)], 1),
            new(3, 0xFF, [Line("Text_B")])
        ];
        var choice = ReadOne(H24, new FixtureConversation("D3_AC1_TW_Conv", 0, states, ChoiceOffStatus))
            .States[0].Groups[0].Choices[0];

        Assert.Equal(31, Tag31.Length);
        Assert.Equal(Tag31, choice.Tag);
        Assert.Equal(3, choice.Target);
        Assert.Equal("Demo3_GK_CH4_ABCDEFGHIJKLM", choice.FiledTag);
    }

    private static void AssertH28TargetAndWord()
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [Line("Text_A")], [Choice("Choice_A", 0)], 1),
            new(1, 0xFF, [Line("Text_B")])
        ];
        var choice = ReadOne(H28, new FixtureConversation("NPC1", 0, states)).States[0].Groups[0].Choices[0];

        Assert.Equal(0, choice.Target);
        Assert.Equal((uint?)1, choice.WordAt90);
    }

    private static void AssertInlineTexts()
    {
        FixtureState[] states = [new(0, 0xFF, [Line("Text_A", 0xFF, new FixtureAction(string.Empty, "B"))], Word: 1)];
        var line = ReadOne(H28, new FixtureConversation("RO5_q1", 0, states)).States[0].Lines[0];

        Assert.Equal(string.Empty, line.InlineText);
        Assert.Equal("B", line.InlineSecondText);
        Assert.Empty(line.Actions);
    }

    private static void AssertStateWordAndElement()
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [Line("Text_A")]),
            new(1, 0xFF, [Line("Text_B")], Word: 1)
        ];
        var conversation = ReadOne(H24, new FixtureConversation("NPC1", 0, states, Npc1Status));

        Assert.Equal(0u, conversation.States[0].StoredWord);
        Assert.Equal((byte?)1, conversation.States[0].ElementNumber);
        Assert.Equal(1u, conversation.States[1].StoredWord);
        Assert.Equal((byte?)4, conversation.States[1].ElementNumber);
    }

    private static void AssertLineAndGroupCounts()
    {
        FixtureState[] states = [new(0, 0xFF, [Line("Text_A"), Line("Text_B")], [Choice("Choice_A", 0)], 1)];
        var state = ReadOne(H1C, new FixtureConversation("NPC1", 0, states, Npc1Status)).States[0];

        Assert.Equal(2, state.Lines.Count);
        Assert.Single(state.Groups);
        Assert.Single(state.Groups[0].Choices);
        Assert.Equal((byte?)4, state.Groups[0].ElementNumber);
    }

    private static void AssertStatusPacking()
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [Line("Text_A")], Word: 1),
            new(1, 0xFF, [Line("Text_B")])
        ];
        var conversation = ReadOne(H1C, new FixtureConversation("NPC1", 0, states, Npc1Status));

        Assert.Equal(Npc1Status, conversation.StatusBytes?.ToArray());
        Assert.Equal((byte?)1, conversation.States[0].Status);
        Assert.Equal((byte?)0, conversation.States[0].Lines[0].Status);
        Assert.Equal((byte?)0, conversation.States[1].Status);
        Assert.Equal((byte?)0, conversation.States[1].Lines[0].Status);
    }

    /// <summary>DyingMan: 2007-4-27 Quests R13 (<paramref name="h24" />) or 2006-11-21 RhaltaOb_4 R1, as LAYOUT.md 3.2 and 11.2 give it.</summary>
    private static FixtureConversation DyingMan(bool h24)
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [Line("Text_RhaltaOb_4_1")],
                [Choice("Choice_RhaltaOb_4_1a", 1), Choice("Choice_RhaltaOb_4_1b", 2)], 1),
            new(1, 1, [Line("Text_RhaltaOb_4_2")]),
            new(2, 0xFF, [Line("Text_RhaltaOb_4_3")],
                [Choice("Choice_RhaltaOb_4_3a", 3), Choice("Choice_RhaltaOb_4_3b", 3)]),
            new(3, 3, [Line("Text_RhaltaOb_4_4")])
        ];
        return new FixtureConversation("DyingMan", 0, states, h24 ? DyingManStatus : null);
    }

    /// <summary>NPC1 as 2007-1-31 Quests R12 stores it, with a target 0 and an inline action on the last Line.</summary>
    private static FixtureConversation Npc1()
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [], [Choice("Choice_RhaltaOb_2_1a", 1)], 1),
            new(1, 1, [Line("Text_RhaltaOb_2_1"), Line("Text_RhaltaOb_2_1b", 0, new FixtureAction("HU1_SQ1_Start"))])
        ];
        return new FixtureConversation("NPC1", 0, states, Npc1Status);
    }

    /// <summary>States numbered 5 and 6, start 5, a Choice of target 1 (an index in H28, a missing number elsewhere).</summary>
    private static FixtureConversation IndexConversation()
    {
        FixtureState[] states =
        [
            new(5, 0xFF, [Line("Text_A")], [Choice("Choice_A", 1)], 1),
            new(6, 6, [Line("Text_B")])
        ];
        return new FixtureConversation("RO7_q2", 5, states, Npc1Status);
    }

    /// <summary>States numbered 0, 1, 0: a Choice on the first, a Line target 0 and a next 0 on the second.</summary>
    private static FixtureConversation TwiceConversation(string name, byte start, byte choiceTarget,
        IReadOnlyList<byte> status)
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [Line("Text_A")], [Choice("Choice_A", choiceTarget)], 1),
            new(1, 0, [Line("Text_B", 0)]),
            new(0, 0xFF, [Line("Text_C")])
        ];
        return new FixtureConversation(name, start, states, status);
    }

    /// <summary>The worked shape of a family, with given record tables and header tables (the desynchronised controls).</summary>
    private static Built BaseShape(string family, Tables records, Tables? header = null)
    {
        return family switch
        {
            "H1C" => Build(records, [Npc1()], new FixtureOptions(header, Npc1Order)),
            "H24" => Build(records, [DyingMan(true)], new FixtureOptions(header)),
            _ => Build(records, [DyingMan(false)], new FixtureOptions(header))
        };
    }

    private static void AssertRefusedByTheReader(byte[] payload)
    {
        Assert.NotNull(OblivionPspBlockResource.TryRead(payload, out var containerError));
        Assert.Null(containerError);

        var resource = OblivionPspConversationReader.TryRead(payload, out var error);

        Assert.Null(resource);
        Assert.False(string.IsNullOrEmpty(error));
        TestContext.Current.TestOutputHelper?.WriteLine(error ?? string.Empty);
    }

    private static OblivionPspConversationResource Read(Built built)
    {
        var resource = OblivionPspConversationReader.TryRead(built.Payload, out var error);
        Assert.True(error is null, error);
        Assert.NotNull(resource);
        return resource;
    }

    private static OblivionPspConversation ReadOne(Tables tables, FixtureConversation conversation)
    {
        return Assert.Single(Read(Build(tables, [conversation])).Conversations);
    }

    private static FixtureLine Line(string idName, byte target = 0xFF, params FixtureAction[] actions)
    {
        return new FixtureLine(idName, target, actions);
    }

    private static FixtureChoice Choice(string idName, byte target, string tag = "", params FixtureAction[] actions)
    {
        return new FixtureChoice(idName, target, tag, actions);
    }

    private static OblivionPspConversationChoice ChoiceWithTag(string? tag)
    {
        return new OblivionPspConversationChoice(0, 0, 0, "Choice_A", 1, tag, 0, 5, 1, null, null, null, [], []);
    }

    /// <summary>Every model value of a resource as text, block offsets and finding texts only when asked.</summary>
    private static string Describe(OblivionPspConversationResource resource, bool offsets)
    {
        var builder = new StringBuilder();
        void Put(string text, int offset)
        {
            builder.Append(text);
            if (offsets)
            {
                builder.Append(CultureInfo.InvariantCulture, $" @{offset:X}");
            }

            builder.AppendLine();
        }

        string Hex(ReadOnlyMemory<byte> bytes) => Convert.ToHexString(bytes.Span);
        string Raw(IReadOnlyList<OblivionPspRawField> fields) =>
            string.Join(",", fields.Select(field => string.Create(CultureInfo.InvariantCulture,
                $"{field.Record}+{field.Offset:X}={Hex(field.Bytes)}")));

        Put(string.Create(CultureInfo.InvariantCulture, $"{resource.Family} {resource.Conversations.Count}"), 0);
        foreach (var conversation in resource.Conversations)
        {
            var status = conversation.StatusBytes is { } bytes ? Hex(bytes) : "-";
            Put(string.Create(CultureInfo.InvariantCulture,
                $"C {conversation.Index} {conversation.Name} {conversation.NameTerminated} {conversation.StoredHash:X8} {conversation.StoredStart} {conversation.StateCount} {conversation.ElementCount} {status}"),
                conversation.BlockOffset);
            foreach (var state in conversation.States)
            {
                Put(string.Create(CultureInfo.InvariantCulture,
                    $" S {state.Index} {state.Number} {state.Next} {state.StoredWord} {state.ElementNumber} {state.Status} {state.ByteAt0A} {Raw(state.Unknown)}"),
                    state.BlockOffset);
                foreach (var block in state.Blocks)
                {
                    Put(string.Create(CultureInfo.InvariantCulture,
                        $"  B {block.ElementNumber} {block.Status} {block.ByteAt04} {block.FirstLine} {block.LineCount}"),
                        block.BlockOffset);
                }

                foreach (var line in state.Lines)
                {
                    Put(string.Create(CultureInfo.InvariantCulture,
                        $"  L {line.IndexInState} {line.Key:X8} {line.IdName} {line.Target} {line.ElementNumber} {line.Status} [{line.InlineText}] [{line.InlineSecondText}] {Raw(line.Unknown)}"),
                        line.BlockOffset);
                    foreach (var action in line.Actions)
                    {
                        Put("   A " + action.Text + " [" + action.SecondText + "] " + action.Inline, action.BlockOffset);
                    }
                }

                foreach (var group in state.Groups)
                {
                    Put(string.Create(CultureInfo.InvariantCulture,
                        $"  G {group.ByteAt04} {group.ElementNumber} {group.Status} {group.Choices.Count}"),
                        group.BlockOffset);
                    foreach (var choice in group.Choices)
                    {
                        Put(string.Create(CultureInfo.InvariantCulture,
                            $"   H {choice.IndexInGroup} {choice.Key:X8} {choice.IdName} {choice.Target} [{choice.Tag}] {choice.OwnerConversationIndex} {choice.ElementNumber} {choice.Status} [{choice.InlineText}] [{choice.InlineSecondText}] {choice.WordAt90} {Raw(choice.Unknown)}"),
                            choice.BlockOffset);
                        foreach (var action in choice.Actions)
                        {
                            Put("    A " + action.Text + " [" + action.SecondText + "] " + action.Inline, action.BlockOffset);
                        }
                    }
                }
            }
        }

        foreach (var finding in resource.Findings)
        {
            Put(finding.Class + " " + finding.Check + (offsets ? " " + finding.Text : string.Empty), finding.BlockOffset);
        }

        return builder.ToString();
    }
}
