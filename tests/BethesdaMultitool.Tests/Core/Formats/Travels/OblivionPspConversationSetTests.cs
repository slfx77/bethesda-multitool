using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspBlockFixtures;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspConversationFixtures;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspQuestFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     The conversation and quest sets of an Oblivion PSP pack (<see cref="OblivionPspTalkResources" />): the content key
///     (<see cref="OblivionPspContentKey" />), the entries with their places and variants, the text lookup and the equal
///     texts, on synthetic payloads written by <see cref="OblivionPspConversationFixtures" /> and
///     <see cref="OblivionPspQuestFixtures" /> inside temporary packs (<see cref="OblivionPspBlockFixtures.WritePack" />).
/// </summary>
/// <remarks>
///     The equality rule is the layout study's census
///     (<c>TestOutput/mobile-20261111/PSP-CONV/layout/psp_con_checks.py</c>): the family name and a 0x00 (line 2428); each
///     record's bytes at its size with every pair-listed word set to 0 (lines 2403 to 2408); one mark per pointer field
///     in field order, 0x00 null, 0x01 set, 0x02 + the string + 0x00 for a pool string (lines 2409 to 2420); the records
///     in walking order, H24 Actions right after their Line or Choice (lines 2429 to 2434, the walk at lines 917 to 953);
///     the status bytes last (lines 2435 to 2438). The pointer fields and record sizes of the expected keys below are the
///     census's layout tables (lines 61 to 164), typed here, never taken from the production layout.
/// </remarks>
public sealed class OblivionPspConversationSetTests
{
    private const string ConversationTypeName = OblivionPspBlockResourceScan.ConversationType;
    private const string QuestsTypeName = OblivionPspBlockResourceScan.QuestsType;
    private const string UnitedStates = "English__United_States_.sdb";

    /// <summary>The container header before the block (LAYOUT.md 1.2): a block offset plus this is a payload offset.</summary>
    private const int PayloadBase = 0x18;

    private static readonly byte[] Terminator = [0x00];
    private static readonly byte[] StringMarkByte = [0x02];
    private static readonly byte[] Set = [0x01];
    private static readonly byte[] SetSet = [0x01, 0x01];
    private static readonly byte[] SetNull = [0x01, 0x00];
    private static readonly byte[] SetNullNullNullNullNull = [0x01, 0x00, 0x00, 0x00, 0x00, 0x00];

    // The census's pointer fields (psp_con_checks.py lines 61 to 77, 99 to 118).
    private static readonly int[] ConversationFieldsH24 = [0x00, 0x2C];
    private static readonly int[] StateFieldsH24 = [0x00, 0x04];
    private static readonly int[] FirstFieldOnly = [0x00];
    private static readonly int[] LineFieldsH24 = [0x24];
    private static readonly int[] NoFields = [];
    private static readonly int[] QuestFieldsH14 = [0xB4, 0xC0, 0xC4, 0xC8, 0xF0];
    private static readonly int[] ListFields = [0x00, 0x04];
    private static readonly int[] StageFields = [0x00, 0x04, 0x0C];
    private static readonly int[] ObjectiveFields = [0x00, 0x04, 0x08, 0x0C, 0x10, 0x14];

    // psp_con_checks.py lines 61 to 64 and 79 to 97 (H1C), 133 to 152 (H28), 115 to 130 and 154 to 164 (the two H10
    // quest families).
    private static readonly int[] ConversationFieldsH28 = [0x00];
    private static readonly int[] QuestFieldsH10Quest248 = [0x48, 0xC0, 0xC4, 0xC8, 0xF0];
    private static readonly int[] QuestFieldsH10Quest236 = [0x48, 0xC0, 0xC4, 0xC8, 0xE4];
    private static readonly string[] CaseNames = ["Talk", "talk"];
    private static readonly string[] CaseQuestNames = ["HU1_SQ1", "hu1_sq1"];

    private static readonly string[] ConversationOnly = [ConversationTypeName];
    private static readonly string[] CopyNames = ["Talk", "Other"];
    private static readonly string[] CopyPlaces = ["MemberA/R0[0]", "MemberB/R0[1]"];
    private static readonly string[] QuestNames = ["HU1_SQ1", "QUEST2", "HU1_SQ1"];
    private static readonly int[] QuestVariants = [1, 1, 2];
    private static readonly string[] Hu1Sq1Places = ["MemberA/R0[0]", "MemberB/R0[0]"];

    private static readonly OblivionPspTextRole[] DoneRoles =
        [OblivionPspTextRole.QuestNameAtC0, OblivionPspTextRole.ObjectiveAt0C];

    /// <summary>
    ///     An H24 conversation of one State with one Line and one Action record: the key is the census's bytes exactly
    ///     (family name, Conversation, State, Block, Line, then the Action record right after its Line, then the status
    ///     byte), every pair-listed word 0, the marks 1 1, 1 0, 1, 1. Catches a key that keeps the stored addresses (the
    ///     Conversation's State pointer holds a nonzero fake address, asserted), one without marks, one that puts the
    ///     Actions after all Lines or leaves them out, one without the family name or the status bytes.
    /// </summary>
    [Fact]
    public void ContentKey_H24_IsTheCensusBytes()
    {
        FixtureState[] states = [new(0, 0xFF, [Line("Text_A", new FixtureAction("HU1_SQ1_Start"))], null, 1)];
        var built = Build(H24, [new FixtureConversation("Talk", 0, states)]);
        var resource = ReadConversations(built.Payload);
        var conversation = Assert.Single(resource.Conversations);

        var key = OblivionPspContentKey.TryOf(resource, conversation, out var error);

        Assert.Null(error);
        Assert.NotNull(key);
        var payload = built.Payload;
        var offsets = built.Offsets;

        // The status bytes: ceil(n / 4) for the n elements the fixture stores at Conversation +0x30 (LAYOUT.md 1.6).
        var statusLength = (payload[PayloadBase + offsets["conversation 0"] + 0x30] + 3) / 4;
        var expected = OblivionPspFixtures.Concat(
            Encoding.ASCII.GetBytes("CONV_H24"), Terminator,
            Zeroed(payload, offsets["conversation 0"], H24.ConversationLength, ConversationFieldsH24), SetSet,
            Zeroed(payload, offsets["state 0.0"], H24.StateLength, StateFieldsH24), SetNull,
            Zeroed(payload, offsets["block 0.0"], H24.BlockLength, FirstFieldOnly), Set,
            Zeroed(payload, offsets["line 0.0.0"], H24.LineLength, LineFieldsH24), Set,
            Zeroed(payload, offsets["action 0"], H24.ActionLength, NoFields),
            Zeroed(payload, offsets["status 0"], statusLength, NoFields));
        Assert.Equal(expected, key.Bytes.ToArray());
        Assert.NotEqual(0u,
            BinaryPrimitives.ReadUInt32LittleEndian(payload.AsSpan(PayloadBase + offsets["conversation 0"])));
    }

    /// <summary>
    ///     An H28 and an H1C conversation of one State with one Line and one Choice: the key is the census's bytes exactly
    ///     (psp_con_checks.py lines 61 to 64, 79 to 97 and 133 to 152): the family name; the Conversation (H28 44 bytes,
    ///     field 0x00 only; H1C 52 bytes, fields 0x00 and 0x2C); the State (20 bytes, fields 0x00 and 0x04); the Line
    ///     (140 bytes, no field); the Choice group (8 bytes, field 0x00); the Choice (H28 148, H1C 140 bytes, no field);
    ///     the status bytes last in H1C, none in H28. Catches a key that drops a mark or zeroes too much in the families
    ///     whose retail names equal their classes, where no class count can show it.
    /// </summary>
    /// <param name="family">The family: H28 or H1C.</param>
    [Theory]
    [InlineData("H28")]
    [InlineData("H1C")]
    public void ContentKey_H28AndH1C_AreTheCensusBytes(string family)
    {
        var h28 = string.Equals(family, "H28", StringComparison.Ordinal);
        var tables = TablesOf(family);
        FixtureState[] states = [new(0, 0xFF, [Line("Text_A")], [new FixtureChoice("Choice_A", 0)], 1)];
        var built = Build(tables, [new FixtureConversation("Talk", 0, states)]);
        var resource = ReadConversations(built.Payload);
        var conversation = Assert.Single(resource.Conversations);

        var key = OblivionPspContentKey.TryOf(resource, conversation, out var error);

        Assert.Null(error);
        Assert.NotNull(key);
        var payload = built.Payload;
        var offsets = built.Offsets;

        // H1C: ceil(n / 4) status bytes for the n elements at Conversation +0x30 (LAYOUT.md 1.6); H28 stores none.
        var status = h28
            ? Array.Empty<byte>()
            : Zeroed(payload, offsets["status 0"],
                (payload[PayloadBase + offsets["conversation 0"] + 0x30] + 3) / 4, NoFields);
        var expected = OblivionPspFixtures.Concat(
            Encoding.ASCII.GetBytes("CONV_" + family), Terminator,
            Zeroed(payload, offsets["conversation 0"], tables.ConversationLength,
                h28 ? ConversationFieldsH28 : ConversationFieldsH24), h28 ? Set : SetSet,
            Zeroed(payload, offsets["state 0.0"], tables.StateLength, StateFieldsH24), SetSet,
            Zeroed(payload, offsets["line 0.0.0"], tables.LineLength, NoFields),
            Zeroed(payload, offsets["group 0.0"], tables.GroupLength, FirstFieldOnly), Set,
            Zeroed(payload, offsets["choice 0.0.0"], tables.ChoiceLength, NoFields),
            status);
        Assert.Equal(expected, key.Bytes.ToArray());
    }

    /// <summary>
    ///     HU1_SQ1 in the H14 family: the Quest, its Stage list BEFORE its Stages, each Stage before its Objective, then
    ///     the status bytes; each pool string marked 0x02, its bytes and 0x00, each null pointer 0x00. Catches strings
    ///     compared by their place instead of their value, lists after the Stages, a null string marked as set.
    /// </summary>
    [Fact]
    public void ContentKey_H14_IsTheCensusBytes()
    {
        var fixture = Write(OblivionPspQuestFamily.H14, Hu1Sq1(OblivionPspQuestFamily.H14));
        var resource = ReadQuests(fixture.Payload());
        var quest = Assert.Single(resource.Quests);

        var key = OblivionPspContentKey.TryOf(resource, quest, out var error);

        Assert.Null(error);
        Assert.NotNull(key);
        var block = fixture.Block;

        // LAYOUT.md 4.1 to 4.4 (psp_con_checks.py lines 99 to 118): Quest 248 with its element count at +0xF4, Stage
        // list 20, Stage 56, Objective 88.
        var elements = block[fixture.QuestOffsets[0] + 0xF4];
        var expected = OblivionPspFixtures.Concat(
            Encoding.ASCII.GetBytes("QUEST_H14"), Terminator,
            ZeroedBlock(block, fixture.QuestOffsets[0], 248, QuestFieldsH14), Set, StringMark("HU1_SQ1_Done"),
            Terminator, StringMark("HU1_SQ1_Start"), Set,
            ZeroedBlock(block, fixture.ListOffsets[0], 20, ListFields), SetSet,
            ZeroedBlock(block, fixture.StageOffsets[0], 56, StageFields), SetSet, StringMark("HU1_SQ1_TASK1"),
            ZeroedBlock(block, fixture.ObjectiveOffsets[0], 88, ObjectiveFields), SetNull,
            StringMark("HU1_SQ1_Achieved"), StringMark("HU1_SQ1_Done"), Terminator, Terminator,
            ZeroedBlock(block, fixture.StageOffsets[1], 56, StageFields), SetSet, StringMark("HU1_SQ1_COMPLETELOG"),
            ZeroedBlock(block, fixture.ObjectiveOffsets[1], 88, ObjectiveFields), SetNullNullNullNullNull,
            block.AsSpan(fixture.StatusOffsets[0], (elements + 3) / 4).ToArray());
        Assert.Equal(expected, key.Bytes.ToArray());
    }

    /// <summary>
    ///     HU1_SQ1 in the two H10 families, which have no Stage list (psp_con_checks.py lines 115 to 130 and 154 to 164):
    ///     H10Quest236, Quest 236 bytes with fields 0x48, 0xC0, 0xC4, 0xC8, 0xE4 and its element count at +0xE8, Objective
    ///     68; H10Quest248, Quest 248 bytes with fields 0x48, 0xC0, 0xC4, 0xC8, 0xF0 and its element count at +0xF4,
    ///     Objective 88; Stage 56 in both. Catches a key that drops a mark or zeroes too much in families whose retail
    ///     names equal their classes.
    /// </summary>
    /// <param name="family">The family: H10Quest236 or H10Quest248.</param>
    [Theory]
    [InlineData("H10Quest236")]
    [InlineData("H10Quest248")]
    public void ContentKey_H10_IsTheCensusBytes(string family)
    {
        var is236 = string.Equals(family, "H10Quest236", StringComparison.Ordinal);
        var questFamily = is236 ? OblivionPspQuestFamily.H10Quest236 : OblivionPspQuestFamily.H10Quest248;
        var questSize = is236 ? 236 : 248;
        var elementCountAt = is236 ? 0xE8 : 0xF4;
        var objectiveSize = is236 ? 68 : 88;
        var fixture = Write(questFamily, Hu1Sq1(questFamily));
        var resource = ReadQuests(fixture.Payload());
        var quest = Assert.Single(resource.Quests);

        var key = OblivionPspContentKey.TryOf(resource, quest, out var error);

        Assert.Null(error);
        Assert.NotNull(key);
        var block = fixture.Block;
        var elements = block[fixture.QuestOffsets[0] + elementCountAt];
        var expected = OblivionPspFixtures.Concat(
            Encoding.ASCII.GetBytes(is236 ? "QUEST_H10_236" : "QUEST_H10"), Terminator,
            ZeroedBlock(block, fixture.QuestOffsets[0], questSize, is236 ? QuestFieldsH10Quest236 : QuestFieldsH10Quest248),
            Set, StringMark("HU1_SQ1_Done"), Terminator, StringMark("HU1_SQ1_Start"), Set,
            ZeroedBlock(block, fixture.StageOffsets[0], 56, StageFields), SetSet, StringMark("HU1_SQ1_TASK1"),
            ZeroedBlock(block, fixture.ObjectiveOffsets[0], objectiveSize, ObjectiveFields), SetNull,
            StringMark("HU1_SQ1_Achieved"), StringMark("HU1_SQ1_Done"), Terminator, Terminator,
            ZeroedBlock(block, fixture.StageOffsets[1], 56, StageFields), SetSet, StringMark("HU1_SQ1_COMPLETELOG"),
            ZeroedBlock(block, fixture.ObjectiveOffsets[1], objectiveSize, ObjectiveFields), SetNullNullNullNullNull,
            block.AsSpan(fixture.StatusOffsets[0], (elements + 3) / 4).ToArray());
        Assert.Equal(expected, key.Bytes.ToArray());
    }

    /// <summary>
    ///     A key is made at exactly its own length as the bound and refused one byte under it, with the reason. Catches a
    ///     key builder without its bound, or off by one at its edge.
    /// </summary>
    [Fact]
    public void ContentKey_RefusesOneByteOverItsBound()
    {
        var resource = ReadConversations(Build(H24, [Talk("Talk")]).Payload);
        var conversation = Assert.Single(resource.Conversations);
        var whole = OblivionPspContentKey.TryOf(resource, conversation, out _);
        Assert.NotNull(whole);

        var atBound = OblivionPspContentKey.TryOf(resource, conversation, whole.Length, out var atBoundError);
        var overBound = OblivionPspContentKey.TryOf(resource, conversation, whole.Length - 1, out var overBoundError);

        Assert.NotNull(atBound);
        Assert.Null(atBoundError);
        Assert.True(atBound.SameBytes(whole));
        Assert.Null(overBound);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture,
                $"The content of conversation Talk would take more than {whole.Length - 1} bytes; it is not compared."),
            overBoundError);
    }

    /// <summary>
    ///     One conversation stored at index 0 of one resource and at index 1 of another is ONE entry with two places, in
    ///     pack order; the other conversation is its own entry. Catches no merge (three entries), a key that holds the
    ///     resource-relative owner index or the record's offset (two Talk entries), places out of pack order.
    /// </summary>
    [Fact]
    public void ACopyInAnotherResource_IsOneEntryWithTwoPlaces()
    {
        var talk = LoadPack(null,
            ("MemberA", ConversationMember(Talk("Talk"))),
            ("MemberB", ConversationMember(Talk("Other", "EndConv_1"), Talk("Talk"))));

        var set = talk.Conversations;
        Assert.Empty(set.Refusals);
        Assert.Equal(2, set.Resources.Count);
        Assert.Equal(3, set.PlaceCount);
        Assert.Equal(CopyNames, set.Entries.Select(static entry => entry.Name));
        var entry = set.Entries[0];
        Assert.Equal(CopyPlaces, entry.Places.Select(static place => place.Label));
        Assert.Equal((1, 1), (entry.Variant, entry.VariantCount));
        Assert.Same(set.Resources[0].Resource, entry.Resource);
        Assert.Same(set.Resources[0].Resource.Conversations[0], entry.Conversation);
        Assert.Equal("MemberA/R0[0]", entry.FirstPlace.Label);
    }

    /// <summary>
    ///     Two copies of one conversation that differ in one stored byte: a stored address only (the Conversation's State
    ///     pointer word) leaves one entry; a status byte or a 0xCD fill byte (Conversation +0x2A) splits them into two
    ///     variants. Catches a key that keeps stored addresses (address: two), and one that skips the status bytes or the
    ///     fill as the census does not (status, fill: one).
    /// </summary>
    /// <param name="change">The byte changed in the second copy.</param>
    /// <param name="entries">The entries expected.</param>
    [Theory]
    [InlineData("address", 1)]
    [InlineData("status", 2)]
    [InlineData("fill", 2)]
    public void OneChangedByte_SplitsTheEntryOnlyWhenItIsContent(string change, int entries)
    {
        var first = Build(H24, [Talk("Talk")]);
        var second = (byte[])first.Payload.Clone();
        var conversation = PayloadBase + first.Offsets["conversation 0"];
        switch (change)
        {
            case "address":
                BinaryPrimitives.WriteUInt32LittleEndian(second.AsSpan(conversation), 0x00DEAD00);
                break;
            case "status":
                second[PayloadBase + first.Offsets["status 0"]] ^= 0x01;
                break;
            default:
                Assert.Equal(FillByte, second[conversation + 0x2A]);
                second[conversation + 0x2A] = 0x00;
                break;
        }

        Assert.NotEqual(first.Payload, second);

        var talk = LoadPack(null,
            ("MemberA", Member(Wrapped(ConversationTypeName, first.Payload))),
            ("MemberB", Member(Wrapped(ConversationTypeName, second))));

        var set = talk.Conversations;
        Assert.Empty(set.Refusals);
        Assert.Equal(2, set.PlaceCount);
        Assert.Equal(entries, set.Entries.Count);
        Assert.Equal(entries, set.VariantsOf("Talk").Count);
        Assert.All(set.Entries, entry => Assert.Equal(entries, entry.VariantCount));
    }

    /// <summary>
    ///     Two contents of one name are two entries numbered by position in the pack, and swapping the members swaps the
    ///     numbers. Catches a merge by name alone (one entry), a numbering by content, size or member name instead of pack
    ///     position (the swap keeps the numbers).
    /// </summary>
    /// <param name="swapped">Whether the member holding the second content comes first.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoContentsOfOneName_AreVariantsInPackOrder(bool swapped)
    {
        var x = ConversationMember(Talk("Talk"));
        var y = ConversationMember(Talk("Talk", nextOfSecond: 0xFF));
        var talk = swapped
            ? LoadPack(null, ("MemberB", y), ("MemberA", x))
            : LoadPack(null, ("MemberA", x), ("MemberB", y));

        var variants = talk.Conversations.VariantsOf("Talk");

        Assert.Equal(2, variants.Count);
        Assert.Equal(talk.Conversations.Entries, variants);
        Assert.Equal((1, 2), (variants[0].Variant, variants[0].VariantCount));
        Assert.Equal((2, 2), (variants[1].Variant, variants[1].VariantCount));
        Assert.Equal(swapped ? "MemberB/R0[0]" : "MemberA/R0[0]", Assert.Single(variants[0].Places).Label);
        Assert.Equal(swapped ? "MemberA/R0[0]" : "MemberB/R0[0]", Assert.Single(variants[1].Places).Label);
        Assert.Equal(swapped ? (byte)0xFF : (byte)1, variants[0].Conversation.States[1].Next);
        Assert.Empty(talk.Conversations.VariantsOf("Nobody"));
        Assert.Empty(talk.Conversations.VariantsOf("talk"));
    }

    /// <summary>
    ///     Names that differ in case only are two entries, each variant 1 of 1, for conversations (Talk and talk) and for
    ///     quests (HU1_SQ1 and hu1_sq1): names are compared ordinally (RULINGS). Catches a grouping that ignores case
    ///     (it would number the second as variant 2 of 2); retail cannot, as no two retail names differ in case only.
    /// </summary>
    [Fact]
    public void NamesThatDifferInCaseOnly_AreTwoEntries()
    {
        var lower = Hu1Sq1(OblivionPspQuestFamily.H14)[0];
        var lowerName = lower.Name with
        {
            Hash = Fold("hu1_sq1"),
            Text = "hu1_sq1",
        };
        lower = lower with { Name = lowerName };

        var talk = LoadPack(null,
            ("MemberA", ConversationMember(Talk("Talk"))),
            ("MemberB", ConversationMember(Talk("talk"))),
            ("MemberC", QuestMember(Hu1Sq1(OblivionPspQuestFamily.H14))),
            ("MemberD", QuestMember([lower])));

        Assert.Equal(CaseNames, talk.Conversations.Entries.Select(static entry => entry.Name));
        Assert.All(talk.Conversations.Entries, static entry => Assert.Equal((1, 1), (entry.Variant, entry.VariantCount)));
        Assert.Single(talk.Conversations.VariantsOf("Talk"));
        Assert.Single(talk.Conversations.VariantsOf("talk"));
        Assert.Equal(CaseQuestNames, talk.Quests.Entries.Select(static entry => entry.Name));
        Assert.All(talk.Quests.Entries, static entry => Assert.Equal((1, 1), (entry.Variant, entry.VariantCount)));
        Assert.Single(talk.Quests.VariantsOf("HU1_SQ1"));
        Assert.Single(talk.Quests.VariantsOf("hu1_sq1"));
    }

    /// <summary>
    ///     The bound on the key bytes of a set (<see cref="OblivionPspContentKey.MaximumSetBytes" />), at its edge: with a
    ///     bound equal to the set's total every resource is read; one byte less refuses the last resource whole, with its
    ///     reason, and adds none of its places. Checked for conversations and for quests. Catches a set without the bound,
    ///     one off by one at its edge, and one that keeps part of a refused resource.
    /// </summary>
    [Fact]
    public void KeyBytesOfASet_AreBoundedAtTheEdge()
    {
        var scan = ScanPack(
            ("MemberA", ConversationMember(Talk("Talk"))),
            ("MemberB", ConversationMember(Talk("Other", "EndConv_1"))),
            ("MemberC", QuestMember(Hu1Sq1(OblivionPspQuestFamily.H14))),
            ("MemberD", QuestMember(TwoGoals())));
        var conversationPayloads = scan.Of(ConversationTypeName);
        var questPayloads = scan.Of(QuestsTypeName);
        var whole = OblivionPspConversationSet.Build(conversationPayloads, TestContext.Current.CancellationToken);
        var wholeQuests = OblivionPspQuestSet.Build(questPayloads, TestContext.Current.CancellationToken);
        long total = 0;
        foreach (var (_, resource) in whole.Resources)
        {
            foreach (var conversation in resource.Conversations)
            {
                total += OblivionPspContentKey.TryOf(resource, conversation, out _)!.Length;
            }
        }

        long questTotal = 0;
        foreach (var (_, resource) in wholeQuests.Resources)
        {
            foreach (var quest in resource.Quests)
            {
                questTotal += OblivionPspContentKey.TryOf(resource, quest, out _)!.Length;
            }
        }

        var atBound = OblivionPspConversationSet.Build(conversationPayloads, total, TestContext.Current.CancellationToken);
        var overBound = OblivionPspConversationSet.Build(conversationPayloads, total - 1,
            TestContext.Current.CancellationToken);
        var questsAtBound = OblivionPspQuestSet.Build(questPayloads, questTotal, TestContext.Current.CancellationToken);
        var questsOverBound = OblivionPspQuestSet.Build(questPayloads, questTotal - 1,
            TestContext.Current.CancellationToken);

        Assert.Equal(2, whole.Resources.Count);
        Assert.Equal(2, atBound.Resources.Count);
        Assert.Empty(atBound.Refusals);
        Assert.Single(overBound.Resources);
        var refusal = Assert.Single(overBound.Refusals);
        Assert.Equal("MemberB", refusal.Payload.MemberName);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture,
                $"The content keys of this resource would take the set past {total - 1} bytes; it is not compared."),
            refusal.Reason);
        Assert.Equal(1, overBound.PlaceCount);
        Assert.Equal(2, wholeQuests.Resources.Count);
        Assert.Equal(2, questsAtBound.Resources.Count);
        Assert.Empty(questsAtBound.Refusals);
        var questRefusal = Assert.Single(questsOverBound.Refusals);
        Assert.Equal("MemberD", questRefusal.Payload.MemberName);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture,
                $"The content keys of this resource would take the set past {questTotal - 1} bytes; it is not compared."),
            questRefusal.Reason);
        Assert.Equal(1, questsOverBound.PlaceCount);
    }

    /// <summary>
    ///     Quests: HU1_SQ1 written twice with its pool in another order (the status bytes before the strings: every string
    ///     pointer names another offset) is ONE entry with two places; QUEST2 is its own entry; HU1_SQ1 with one more
    ///     string (a type 5 goal's +0x08) is variant 2. Catches strings compared by place (two HU1_SQ1 entries for the
    ///     first pair) and a key without marks for pool pointers (one entry for the third); strings compared by mark only
    ///     are caught by ContentKey_H14_IsTheCensusBytes.
    /// </summary>
    [Fact]
    public void Quests_AreGroupedByNameAndContent()
    {
        var a = Write(OblivionPspQuestFamily.H14, Hu1Sq1(OblivionPspQuestFamily.H14)).Payload();
        var b = Write(OblivionPspQuestFamily.H14, Hu1Sq1(OblivionPspQuestFamily.H14), statusAfterStrings: 0).Payload();
        var c = Write(OblivionPspQuestFamily.H14, TwoGoals()).Payload();
        var d = Write(OblivionPspQuestFamily.H14, Hu1Sq1(OblivionPspQuestFamily.H14, "HU1_SQ1_Extra")).Payload();
        Assert.NotEqual(a, b);

        var talk = LoadPack(null,
            ("MemberA", Member(Wrapped(QuestsTypeName, a))),
            ("MemberB", Member(Wrapped(QuestsTypeName, b), Wrapped(QuestsTypeName, c))),
            ("MemberC", Member(Wrapped(QuestsTypeName, d))));

        var set = talk.Quests;
        Assert.Empty(set.Refusals);
        Assert.Equal(4, set.PlaceCount);
        Assert.Equal(QuestNames, set.Entries.Select(static entry => entry.Name));
        Assert.Equal(QuestVariants, set.Entries.Select(static entry => entry.Variant));
        Assert.Equal(Hu1Sq1Places, set.Entries[0].Places.Select(static place => place.Label));
        Assert.Equal("MemberB/R1[0]", Assert.Single(set.Entries[1].Places).Label);
        Assert.Equal("MemberC/R0[0]", Assert.Single(set.Entries[2].Places).Label);
        Assert.Equal(2, set.Entries[0].VariantCount);
        Assert.Empty(talk.Conversations.Entries);
    }

    /// <summary>
    ///     A resource the reader refuses (type word 0x1101) is listed with the reader's reason and adds no place; the
    ///     resource after it is read. Catches a set that stops at a refusal or drops it silently.
    /// </summary>
    [Fact]
    public void ARefusedResource_IsListed_AndTheOthersAreRead()
    {
        var refused = Build(H24, [Talk("Talk")]).Payload;
        BinaryPrimitives.WriteUInt32LittleEndian(refused, 0x1101);

        var talk = LoadPack(null,
            ("Bad", Member(Wrapped(ConversationTypeName, refused))),
            ("Good", ConversationMember(Talk("Talk"))));

        var refusal = Assert.Single(talk.Conversations.Refusals);
        Assert.Equal(("Bad", 0, 0),
            (refusal.Payload.MemberName, refusal.Payload.MemberIndex, refusal.Payload.ResourceOrdinal));
        Assert.Equal("The type word is 0x1101; a conversation resource holds 0x1100.", refusal.Reason);
        Assert.Single(talk.Conversations.Resources);
        var entry = Assert.Single(talk.Conversations.Entries);
        Assert.Equal("Good/R0[0]", Assert.Single(entry.Places).Label);
        Assert.Equal(1, talk.Conversations.PlaceCount);
    }

    /// <summary>
    ///     The lookup's four states: a key the database holds is Present with its text, another key Absent, key 0 looked
    ///     up as any key, a hashed name of hash 0 NotStored even where the database holds key 0, and every lookup without a
    ///     database NoDatabase. Catches a lookup that maps a missing key to an empty text, or a hash 0 to key 0.
    /// </summary>
    [Fact]
    public void TextLookup_GivesEachState()
    {
        var database = OblivionPspStringDatabase.Parse(
            OblivionPspStringFixtures.Database((0u, "Zero"), (0x11u, "Hello")), UnitedStates);
        var lookup = new OblivionPspTextLookup(database);
        var none = new OblivionPspTextLookup(null);

        Assert.Equal(new OblivionPspText(OblivionPspTextState.Present, 0x11, "Hello"), lookup.Find(0x11));
        Assert.Equal(new OblivionPspText(OblivionPspTextState.Absent, 0x12, null), lookup.Find(0x12));
        Assert.Equal(new OblivionPspText(OblivionPspTextState.Present, 0, "Zero"), lookup.Find(0));
        Assert.Equal(new OblivionPspText(OblivionPspTextState.NotStored, 0, null), lookup.FindHashed(Hashed(0)));
        Assert.Equal(new OblivionPspText(OblivionPspTextState.Present, 0x11, "Hello"), lookup.FindHashed(Hashed(0x11)));
        Assert.Equal(new OblivionPspText(OblivionPspTextState.NoDatabase, 0x11, null), none.Find(0x11));
        Assert.Equal(OblivionPspTextState.NotStored, none.FindHashed(Hashed(0)).State);
        Assert.Same(database, lookup.Database);
        Assert.Null(none.Database);
    }

    /// <summary>
    ///     Through the public <see cref="OblivionPspTalkResources.Load" />: the pack's United States database is the one
    ///     looked in; a Line whose key it holds is Present, another Absent. Catches a lookup in no database or by another
    ///     key than the Line's.
    /// </summary>
    [Fact]
    public void Load_LooksInThePacksReadDatabase()
    {
        var sdb = OblivionPspStringFixtures.Database((Fold("Text_A"), "Hello"));
        using var temp = WritePack(("Quests", ConversationMember(Talk("Talk"))), (UnitedStates, sdb));
        using var pack = OblivionPspPackSource.OpenFile(temp.Path);
        var scan = OblivionPspBlockResourceScan.Scan(pack, TestContext.Current.CancellationToken);
        var strings = OblivionPspStringDatabases.Load(pack, new OblivionPspStringNameCache(),
            OblivionPspStringDatabase.MaximumMemberBytes, TestContext.Current.CancellationToken);

        var talk = OblivionPspTalkResources.Load(scan, strings, TestContext.Current.CancellationToken);

        var conversation = Assert.Single(talk.Conversations.Entries).Conversation;
        Assert.Equal(UnitedStates, talk.Texts.Database?.Name);
        Assert.Equal(new OblivionPspText(OblivionPspTextState.Present, Fold("Text_A"), "Hello"),
            talk.Texts.Find(conversation.States[0].Lines[0].Key));
        Assert.Equal(OblivionPspTextState.Absent, talk.Texts.Find(conversation.States[1].Lines[0].Key).State);
        Assert.Empty(talk.MemberNotes);
    }

    /// <summary>A pack without a string database: every lookup is NoDatabase. Catches a lookup that answers Absent there.</summary>
    [Fact]
    public void Load_WithoutAStringDatabase_LooksInNone()
    {
        using var temp = WritePack(("Quests", ConversationMember(Talk("Talk"))));
        using var pack = OblivionPspPackSource.OpenFile(temp.Path);
        var scan = OblivionPspBlockResourceScan.Scan(pack, TestContext.Current.CancellationToken);
        var strings = OblivionPspStringDatabases.Load(pack, new OblivionPspStringNameCache(),
            OblivionPspStringDatabase.MaximumMemberBytes, TestContext.Current.CancellationToken);

        var talk = OblivionPspTalkResources.Load(scan, strings, TestContext.Current.CancellationToken);

        var conversation = Assert.Single(talk.Conversations.Entries).Conversation;
        Assert.Null(talk.Texts.Database);
        Assert.Equal(OblivionPspTextState.NoDatabase, talk.Texts.Find(conversation.States[0].Lines[0].Key).State);
    }

    /// <summary>
    ///     An Action text links the quest string at +0xC8 only when the two are equal as whole texts: a prefix, a longer
    ///     text, another case or one character changed links nothing, both ways. Catches a comparison of the 32-byte buffers
    ///     (the fill after the 0x00 differs: no link at all), a prefix match, a case-insensitive match.
    /// </summary>
    /// <param name="action">The Action text.</param>
    /// <param name="links">The links expected.</param>
    [Theory]
    [InlineData("HU1_SQ1_Start", 1)]
    [InlineData("HU1_SQ1_Star", 0)]
    [InlineData("HU1_SQ1_Starts", 0)]
    [InlineData("hu1_sq1_start", 0)]
    [InlineData("HU1_SQ1_Stars", 0)]
    public void ActionText_LinksOnlyAnEqualQuestText(string action, int links)
    {
        var talk = LoadPack(null,
            ("Talk", ConversationMember(Talk("Talk", action))),
            ("Quests", QuestMember(Hu1Sq1(OblivionPspQuestFamily.H14))));

        var occurrence = Assert.Single(talk.Links.Occurrences,
            static occurrence => occurrence.Role == OblivionPspTextRole.Action);
        var start = Assert.Single(talk.Links.Occurrences,
            static occurrence => occurrence.Role == OblivionPspTextRole.QuestNameAtC8);

        Assert.Equal(action, occurrence.Text);
        Assert.Equal("Talk/R0[0]", occurrence.Place.Label);
        Assert.Equal("HU1_SQ1_Start", start.Text);
        var linked = talk.Links.EqualTexts(occurrence);
        Assert.Equal(links, linked.Count);
        Assert.All(linked, static other => Assert.Equal(OblivionPspTextRole.QuestNameAtC8, other.Role));
        Assert.Equal(links, talk.Links.EqualTexts(start).Count);
    }

    /// <summary>
    ///     An Action text equal to two quest strings (+0xC0 and an Objective's +0x0C) links both, in pack order; the two
    ///     quest strings are not linked to each other. Catches links between two quest strings, and a link to the first
    ///     equal text only.
    /// </summary>
    [Fact]
    public void ActionText_LinksEveryEqualQuestString()
    {
        var talk = LoadPack(null,
            ("Talk", ConversationMember(Talk("Talk", "HU1_SQ1_Done"))),
            ("Quests", QuestMember(Hu1Sq1(OblivionPspQuestFamily.H14))));

        var action = Assert.Single(talk.Links.Occurrences,
            static occurrence => occurrence.Role == OblivionPspTextRole.Action);
        var done = Assert.Single(talk.Links.Occurrences,
            static occurrence => occurrence.Role == OblivionPspTextRole.QuestNameAtC0);

        Assert.Equal(DoneRoles, talk.Links.EqualTexts(action).Select(static other => other.Role));
        Assert.Equal(3, talk.Links.WithText("HU1_SQ1_Done").Count);
        var back = Assert.Single(talk.Links.EqualTexts(done));
        Assert.Same(action, back);
    }

    /// <summary>
    ///     A CONV Action links the Choice tags filed under its tag (rule 11's filing: the text after the tag's first space,
    ///     the spaces after it skipped), compared exactly. Catches a prefix match (CH10), a case-insensitive match, a tag
    ///     without a space filed under its whole text, a filed text that keeps a second space.
    /// </summary>
    /// <param name="tag">The Choice's tag.</param>
    /// <param name="choices">The Choices expected under the command.</param>
    [Theory]
    [InlineData("CONV Demo_CH1", 1)]
    [InlineData("CONV  Demo_CH1", 1)]
    [InlineData("CONV Demo_CH10", 0)]
    [InlineData("CONV demo_ch1", 0)]
    [InlineData("CONVDemo_CH1", 0)]
    public void ConvCommand_LinksTheChoicesFiledUnderItsTag(string tag, int choices)
    {
        var talk = LoadPack(null, ("Talk", ConversationMember(Talk("Talk", "CONV Demo_CH1 ON", tag))));

        var link = Assert.Single(talk.Links.ConvLinks);

        Assert.Equal("CONV Demo_CH1 ON", link.Command.Text);
        Assert.Equal(new OblivionPspConvCommand("Demo_CH1", "ON"), link.Parsed);
        Assert.Equal(choices, link.FiledChoices.Count);
        Assert.All(link.FiledChoices, filed => Assert.Equal(tag, filed.Text));
        Assert.Single(talk.Links.Occurrences, static occurrence => occurrence.Role == OblivionPspTextRole.ChoiceTag);
        Assert.Empty(talk.Links.EqualTexts(link.Command));
    }

    /// <summary>A cancelled token stops the load. Catches a load that never checks it.</summary>
    [Fact]
    public void Load_ChecksTheToken()
    {
        var scan = ScanPack(("Talk", ConversationMember(Talk("Talk"))));
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            OblivionPspTalkResources.LoadFromDatabase(scan, null, source.Token));
    }

    /// <summary>
    ///     A scan that was not given the quest type name is refused with <see cref="ArgumentException" />, never read as a
    ///     pack without quests. Catches a load that swallows the scan's refusal.
    /// </summary>
    [Fact]
    public void Load_RefusesAScanWithoutBothTypeNames()
    {
        using var temp = WritePack(("Talk", ConversationMember(Talk("Talk"))));
        using var pack = OblivionPspPackSource.OpenFile(temp.Path);
        var scan = OblivionPspBlockResourceScan.Scan(pack, ConversationOnly, OblivionPspBlockResourceScan.MaximumEntryBytes,
            OblivionPspBlockResourceScan.MaximumKeptPayloadBytes, TestContext.Current.CancellationToken);

        Assert.Throws<ArgumentException>(() =>
            OblivionPspTalkResources.LoadFromDatabase(scan, null, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     An H24 conversation of two States: State 0 with one Line (one Action, <paramref name="action" />) and one Choice
    ///     (target 1, <paramref name="tag" />), State 1 with one Line and the next <paramref name="nextOfSecond" />.
    /// </summary>
    private static FixtureConversation Talk(string name, string action = "HU1_SQ1_Start", string tag = "",
        byte nextOfSecond = 1)
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [Line("Text_A", new FixtureAction(action))], [new FixtureChoice("Choice_A", 1, tag)], 1),
            new(1, nextOfSecond, [Line("Text_B")])
        ];
        return new FixtureConversation(name, 0, states);
    }

    private static FixtureLine Line(string idName, params FixtureAction[] actions)
    {
        return new FixtureLine(idName, 0xFF, actions);
    }

    /// <summary>A member holding one H24 conversation resource of the conversations.</summary>
    private static byte[] ConversationMember(params FixtureConversation[] conversations)
    {
        return Member(Wrapped(ConversationTypeName, Build(H24, conversations).Payload));
    }

    /// <summary>A member holding one H14 quest resource of the quests.</summary>
    private static byte[] QuestMember(FixtureQuest[] quests)
    {
        return Member(Wrapped(QuestsTypeName, Write(OblivionPspQuestFamily.H14, quests).Payload()));
    }

    private static OblivionPspConversationResource ReadConversations(byte[] payload)
    {
        var resource = OblivionPspConversationReader.TryRead(payload, out var error);
        Assert.True(error is null, error);
        Assert.NotNull(resource);
        return resource;
    }

    private static OblivionPspQuestResource ReadQuests(byte[] payload)
    {
        var resource = OblivionPspQuestReader.TryRead(payload, out var error);
        Assert.True(error is null, error);
        Assert.NotNull(resource);
        return resource;
    }

    /// <summary>A record's bytes from a payload (block offset plus 0x18) with the four bytes at each field set to 0.</summary>
    private static byte[] Zeroed(byte[] payload, int blockOffset, int size, int[] pointerFields)
    {
        return ZeroedBlock(payload.AsSpan(PayloadBase).ToArray(), blockOffset, size, pointerFields);
    }

    /// <summary>A record's bytes from a block with the four bytes at each field set to 0.</summary>
    private static byte[] ZeroedBlock(byte[] block, int blockOffset, int size, int[] pointerFields)
    {
        var bytes = block.AsSpan(blockOffset, size).ToArray();
        foreach (var field in pointerFields)
        {
            bytes.AsSpan(field, sizeof(uint)).Clear();
        }

        return bytes;
    }

    /// <summary>The census's mark of a pool string: 0x02, its Latin-1 bytes, 0x00.</summary>
    private static byte[] StringMark(string text)
    {
        return OblivionPspFixtures.Concat(StringMarkByte, Encoding.Latin1.GetBytes(text), Terminator);
    }

    private static OblivionPspHashedName Hashed(uint hash)
    {
        return new OblivionPspHashedName(hash, "Q1_TEST_DESC", true, new byte[32]);
    }

    private static OblivionPspBlockResourceSet ScanPack(params (string Name, byte[] Data)[] members)
    {
        using var temp = WritePack(members);
        using var pack = OblivionPspPackSource.OpenFile(temp.Path);
        return OblivionPspBlockResourceScan.Scan(pack, TestContext.Current.CancellationToken);
    }

    private static OblivionPspTalkResources LoadPack(OblivionPspStringDatabase? database,
        params (string Name, byte[] Data)[] members)
    {
        return OblivionPspTalkResources.LoadFromDatabase(ScanPack(members), database,
            TestContext.Current.CancellationToken);
    }
}
