using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Core.Formats.Travels;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspBlockFixtures;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspConversationFixtures;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspQuestFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The Oblivion PSP conversation (<c>OPCV</c>) and quest (<c>OPQU</c>) records and their OPAK fields
///     (<see cref="OblivionPspTalkRecords" />) on synthetic packs written by the committed fixture writers
///     (<see cref="OblivionPspConversationFixtures" />, <see cref="OblivionPspQuestFixtures" />,
///     <see cref="OblivionPspBlockFixtures" />, <see cref="OblivionPspStringFixtures" />); nothing reads game data. The
///     build label is passed to the internal Build, as a fixture pack matches no row of the stream table. Every literal
///     FormID is measured (<c>TestOutput/mobile-20261111/PSP-CONV/measure/p4-index.txt</c>, the I lines named at each
///     use); every expected text is written out here from the design's forms
///     (<c>TestOutput/mobile-20261111/PSP-CONV/design/DESIGN-P4.md</c> sections 2 and 3) and the fixture's own values.
/// </summary>
public sealed class OblivionPspTalkRecordsTests
{
    private const string Us = "English__United_States_.sdb";
    private const string ConversationType = OblivionPspBlockResourceScan.ConversationType;
    private const string QuestsType = OblivionPspBlockResourceScan.QuestsType;

    private const string AprilHowToRead =
        "State, Line, target and next are BMT's words for stored numbers; choice is the data's own word. What this record says the game does was read in the 2007-4-27 program; Rules quotes each rule with its mark, and Basis names the stored values behind the lines above. Lines lists each State's lines and then its choices in stored order; a line target or next of 255 is not printed there, and StatesDetail lists every stored value.";

    private const string LayoutSentence =
        "Its conversations have the layout of the 2007-1-31 build, whose program was read; that the two programs agree is not read.";

    /// <summary>DyingMan's measured status bytes (TestOutput/mobile-20261111/PSP-CONV/design/DESIGN-P4.md section 2.4, from the dump Quests-R13 of 2007-4-27).</summary>
    private static readonly byte[] DyingManStatus = [0x04, 0x14, 0x00, 0x50, 0x00];

    /// <summary>One status byte: element 1 holds 1 (Quest_test_1's measured byte, DESIGN-P4.md section 2.5).</summary>
    private static readonly byte[] FirstElementSet = [0x04];

    private static readonly string[] PopulateTail =
        [OblivionPspRecordSource.ConversationRecordType, OblivionPspRecordSource.QuestRecordType];

    private static readonly string[] LaneWords =
        ["TestOutput", "READ.md", "VERIFY", "LAYOUT", "K3", "C13T", "package", "later version"];

    /// <summary>
    ///     Rule | 2006-11-21 | 2007-1-31 | 2007-4-27 | read for. "both" = read by both readers, "one" = read by one reader,
    ///     "-" = not read for that build (the review's table B; VERIFY.md section 5 rules 1 to 19, lines 128 to 200, and for
    ///     rule 12 on 2006-11-21 VERIFY.md section 3 lines 77 to 81).
    /// </summary>
    private static readonly string[] ExpectedMarks =
    [
        "1|-|both|both|2007-1-31 and 2007-4-27",
        "2|both|both|both|2006-11-21, 2007-1-31 and 2007-4-27",
        "3|-|both|both|2007-1-31 and 2007-4-27",
        "4|both|both|both|2006-11-21, 2007-1-31 and 2007-4-27",
        "5|both|-|-|2006-11-21",
        "6|-|both|-|2007-1-31",
        "7|-|both|one|2007-1-31 and 2007-4-27",
        "8|-|one|one|2007-1-31 and 2007-4-27",
        "9|-|both|both|2007-1-31 and 2007-4-27",
        "10|-|both|both|2007-1-31 and 2007-4-27",
        "11|-|-|both|2007-4-27",
        "12|one|both|one|2006-11-21, 2007-1-31 and 2007-4-27",
        "13|-|both|-|2007-1-31",
        "14|-|both|one|2007-1-31 and 2007-4-27",
        "15|-|both|-|2007-1-31",
        "16|both|both|both|2006-11-21, 2007-1-31 and 2007-4-27",
        "17|-|both|-|2007-1-31",
        "18|-|-|both|2007-4-27",
        "19|-|both|-|2007-1-31"
    ];

    private static readonly (string Identity, uint Index)[] SameIndex = [("A", 5u), ("B", 5u)];
    private static readonly (string Identity, uint Index)[] OtherIndex = [("A", 5u), ("B", 6u)];
    private static readonly HashSet<string> NoTaken = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> TalkTaken = new(StringComparer.OrdinalIgnoreCase) { "talk" };

    [Fact]
    public void DialogueView_FollowsDyingManChoices_AndIndexesReplyHistory()
    {
        using var temp = WritePack(("Quests", ConversationMember(H24, DyingManShape())), (Us, DyingManDatabase()));
        using var pack = OblivionPspPackSource.OpenFile(temp.Path);
        var token = TestContext.Current.CancellationToken;
        var scan = OblivionPspBlockResourceScan.Scan(pack, token);
        var database = OblivionPspStringDatabases.Load(pack, token);
        var talk = OblivionPspTalkResources.Load(scan, database, token);
        var strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        var view = OblivionPspDialogueView.Build(talk.Conversations, talk.Texts, OblivionPspTalkRules.April27Label,
            strings, token);

        var states = Assert.Single(view.Tree.QuestTrees).Value.Topics;
        Assert.Equal(4, states.Count);
        var opening = Assert.Single(states[0].InfoChain);
        Assert.Null(opening.Info.SpeakerFormId);
        Assert.Equal("Line A", Assert.Single(opening.Info.Responses).Text);
        Assert.Collection(opening.ChoiceTopics,
            first => Assert.Equal("Line B", Assert.Single(Assert.Single(first.InfoChain).Info.Responses).Text),
            second => Assert.Equal("Line C", Assert.Single(Assert.Single(second.InfoChain).Info.Responses).Text));

        var secondReply = opening.ChoiceTopics[1];
        var secondReplyRow = Assert.Single(secondReply.InfoChain);
        Assert.Equal(2, secondReplyRow.ChoiceTopics.Count);
        Assert.All(secondReplyRow.ChoiceTopics, reply =>
            Assert.Equal("Line D", Assert.Single(Assert.Single(reply.InfoChain).Info.Responses).Text));
        Assert.Equal(secondReply.TopicFormId, secondReplyRow.Info.TopicFormId);
        Assert.NotEqual(states[2].InfoChain[0].Info.FormId, secondReplyRow.Info.FormId);
        Assert.False(DialogueStepRules.PlayerSpeaks(secondReply, BethesdaMultitool.Core.Games.BethesdaGame.OblivionPsp));
        var index = new Dictionary<uint, TopicDialogueNode>();
        view.AddTo(index);
        Assert.Same(secondReply, index[secondReply.TopicFormId]);
        Assert.Same(secondReply, index[secondReplyRow.Info.FormId]);
    }

    /// <summary>
    ///     The 2007-4-27 DyingMan shape in H24 (four States numbered 0 to 3, next 255, 1, 255, 3, choice targets 1, 2, 3,
    ///     3, the measured status bytes): Opens, Lines, HowToRead, StatesDetail and Status character for character, the
    ///     rules 1, 2, 3, 4 and 8 cited, rule 8 marked read by one reader; the measured FormID of DyingMan
    ///     (p4-index.txt line 4, 0x71B54C4B). Catches number and next swapped (State 1 would print "next 1" on State 0's
    ///     line), a choice target looked up as an index, the status bits read in the other order (other elements), a
    ///     rule 9 sentence where no choice has status 0, a mark of "read by both readers" on rule 8.
    /// </summary>
    [Fact]
    public void April27_H24_UpFront_CharacterForCharacter()
    {
        var result = Records(OblivionPspTalkRules.April27Label,
            ("Quests", ConversationMember(H24, DyingManShape())),
            (Us, DyingManDatabase()));

        var record = Assert.Single(result.Records);
        Assert.Equal(0x71B54C4Bu, record.FormId);
        Assert.Equal("DyingMan", record.EditorId);
        Assert.Equal("Line A", record.FullName);
        Assert.Equal("State 0.", Field(record, "Opens"));
        Assert.Equal(
            "State 0\n  \"Line A\"\n  choice \"Choice A1\" target 1\n  choice \"Choice A2\" target 2\nState 1, next 1\n  \"Line B\"\nState 2\n  \"Line C\"\n  choice \"Choice C1\" target 3\n  choice \"Choice C2\" target 3\nState 3, next 3\n  \"Line D\"",
            Field(record, "Lines"));
        Assert.Equal(AprilHowToRead, Field(record, "HowToRead"));
        Assert.StartsWith(
            "State 0 (index 0): number 0, next 255, byte at +0x0A 255, word 1, element 1 status 1; 1 Block (element 2) of 1 line; 1 choice group (element 4) of 2 choices\nState 1 (index 1): number 1, next 1, byte at +0x0A 255, word 0, element 7 status 0; 1 Block (element 8) of 1 line; no choice group",
            Field(record, "StatesDetail"));
        Assert.Equal(
            "04 14 00 50 00: 19 elements; status 1 on elements 1, 5, 6, 14 and 15, 0 on the others. Every move and every talk start rewrites the State status bits (2 on the States of the old number, 1 on those of the new); a talk opens by the stored number, not by these bits (conversation rule 8).",
            Field(record, "Status"));
        var rules = Field(record, "Rules").Split('\n');
        Assert.Equal(5, rules.Length);
        Assert.StartsWith("conversation rule 1 (read by both readers in the 2007-4-27 program; read for 2007-1-31 and 2007-4-27): ", rules[0]);
        Assert.StartsWith("conversation rule 2 (read by both readers in the 2007-4-27 program; read for 2006-11-21, 2007-1-31 and 2007-4-27): ", rules[1]);
        Assert.StartsWith("conversation rule 3 (read by both readers in the 2007-4-27 program; read for 2007-1-31 and 2007-4-27): ", rules[2]);
        Assert.StartsWith("conversation rule 4 (read by both readers in the 2007-4-27 program; read for 2006-11-21, 2007-1-31 and 2007-4-27): ", rules[3]);
        Assert.Equal(
            "conversation rule 8 (read by one reader in the 2007-4-27 program; read for 2007-1-31 and 2007-4-27): every move and every talk start rewrites the State status bits (2 on the States of the old number, 1 on those of the new); a talk opens by the stored number, not by these bits.",
            rules[4]);
        // Four Blocks' and two choice groups' byte at +0x04, all 0 (the fixture writes 0 there).
        Assert.Equal("All other unknown fields hold only 0 bytes (6 fields).", Field(record, "UnknownFields"));
        AssertProductText(result.Records);
        AssertFieldOrder(record);
    }

    /// <summary>
    ///     2007-4-27 H24 with a line target, two Actions and a tagged choice of status 0: the choice alone says "not
    ///     offered at first", rule 9's Basis sentence is there, the Actions and Tags are the rule 10 and rule 11 forms, a
    ///     CONV with the word ON offers and any other word (OFF, on) withdraws. Catches tags up front, a line target
    ///     hidden, ON matched ignoring case, a CONV sentence without the record that holds the filed choice.
    /// </summary>
    /// <param name="word">The word after the tag.</param>
    /// <param name="verb">The words the Actions line holds.</param>
    [Theory]
    [InlineData("ON", "; it offers the choices filed under \"Demo_CH1\": record Talk (conversation rule 11)")]
    [InlineData("OFF", "; it withdraws the choices filed under \"Demo_CH1\": record Talk (conversation rule 11)")]
    [InlineData("on", "; it withdraws the choices filed under \"Demo_CH1\": record Talk (conversation rule 11)")]
    public void April27_ActionsTagsAndNotOffered(string word, string verb)
    {
        ArgumentNullException.ThrowIfNull(word);
        ArgumentNullException.ThrowIfNull(verb);
        var command = "CONV Demo_CH1 " + word;
        FixtureState[] states =
        [
            new(0, 0xFF, [new FixtureLine("Text_A", 1, [new FixtureAction("Give_Item_1"), new FixtureAction(command)])],
                [new FixtureChoice("Choice_A", 1, "CONV Demo_CH1")]),
            new(1, 0xFF, [new FixtureLine("Text_B")])
        ];
        var result = Records(OblivionPspTalkRules.April27Label,
            ("Quests", ConversationMember(H24, new FixtureConversation("Talk", 0, states))),
            (Us, TwoLineDatabase()));

        var record = Assert.Single(result.Records);
        Assert.Equal(
            "State 0\n  \"Line A\" target 1\n    action \"Give_Item_1\"\n    action \"" + command +
            "\"\n  choice \"Choice A\" target 1, not offered at first\nState 1\n  \"Line B\"",
            Field(record, "Lines"));
        Assert.Contains(
            " A choice marked not offered at first has status 0, and a choice is offered while its status is not 0 (conversation rule 9).",
            Field(record, "Basis"));
        var actions = Field(record, "Actions").Split('\n');
        Assert.Equal(
            "State 0, line 1: \"Give_Item_1\": the message Give_Item_1 with no parameter, sent when the line is confirmed, before its target (conversation rule 10).",
            actions[0]);
        Assert.Equal(
            "State 0, line 1: \"" + command + "\": the message CONV with the parameter \"Demo_CH1 " + word +
            "\", sent when the line is confirmed, before its target (conversation rule 10)" + verb + ".",
            actions[1]);
        Assert.Equal(
            "State 0, choice 1: tag \"CONV Demo_CH1\", filed under \"Demo_CH1\": the message CONV with \"Demo_CH1 ON\" offers it and any other word withdraws it (conversation rule 11)",
            Field(record, "Tags"));
        Assert.Contains(Field(record, "Rules").Split('\n'), static line =>
            line.StartsWith("conversation rule 9 (read by both readers in the 2007-4-27 program; read for 2007-1-31 and 2007-4-27): a choice is offered while its status is not 0", StringComparison.Ordinal));
        AssertProductText(result.Records);
        AssertFieldOrder(record);
    }

    /// <summary>
    ///     The same H24 fixture under the 2007-1-31 label (a read build of another family): every sentence says "not read
    ///     for this layout" and no Rules field exists. Catches the label alone deciding (2007-1-31 rules printed on an H24
    ///     conversation).
    /// </summary>
    [Fact]
    public void ReadLabel_OtherFamily_IsNotReadForThisLayout()
    {
        var result = Records(OblivionPspTalkRules.January31Label,
            ("Quests", ConversationMember(H24, DyingManShape())),
            (Us, DyingManDatabase()));

        var record = Assert.Single(result.Records);
        Assert.Equal("State 0 (not read for this layout).", Field(record, "Opens"));
        Assert.False(record.Fields.ContainsKey("Rules"));
        Assert.Contains(
            "This build's program was read for another layout of conversations: the record states stored values only.",
            Field(record, "HowToRead"));
        Assert.EndsWith("How the game finds a conversation is not read for this layout.", Field(record, "NameHash"));
    }

    /// <summary>
    ///     2007-1-31 H1C, the Quest_test_1 shape: next 0 shown, the inline action up front, the rule 8 and rule 13 Status
    ///     sentences of 2007-1-31, the action linked to the quest's start name with rule 14; rule 9's "every choice is
    ///     shown" only on the conversation that has a choice; the quest's Names line names the conversation. Catches
    ///     2007-4-27 sentences on 2007-1-31 (rule 8's other clause), rule 9 cited without a choice.
    /// </summary>
    [Fact]
    public void January31_H1C_UpFront()
    {
        FixtureState[] testStates =
            [new(0, 0, [new FixtureLine("gimme_quest_1", 0xFF, [new FixtureAction("HU1_SQ1_Start")])], null, 1)];
        FixtureState[] otherStates =
            [new(0, 0xFF, [new FixtureLine("Text_B")], [new FixtureChoice("Choice_B", 0)])];
        var conversations = Member(Wrapped(ConversationType, Build(H1C,
        [
            new FixtureConversation("Quest_test_1", 0, testStates, FirstElementSet),
            new FixtureConversation("Other", 0, otherStates)
        ]).Payload));
        var result = Records(OblivionPspTalkRules.January31Label,
            ("Quests", conversations),
            ("QuestList", QuestMember(OblivionPspQuestFamily.H10Quest248, Hu1Sq1(OblivionPspQuestFamily.H10Quest248))),
            (Us, OblivionPspStringFixtures.Database((Fold("gimme_quest_1"), "Take the test quest"),
                (Fold("Text_B"), "Line B"))));

        var test = Single(result.Records, "Quest_test_1");
        Assert.Equal(0x718D103Bu, test.FormId);
        Assert.Equal("State 0.", Field(test, "Opens"));
        Assert.Equal("State 0, next 0\n  \"Take the test quest\"\n    action \"HU1_SQ1_Start\"", Field(test, "Lines"));
        Assert.DoesNotContain("conversation rule 9", Field(test, "Basis"), StringComparison.Ordinal);
        Assert.Equal(
            "04: 3 elements; status 1 on element 1, 0 on the others. Only applying next, and a set-state from outside, rewrite the State status bits; a target move does not; a talk opens by the stored number, not by these bits (conversation rule 8). The status bytes are saved with the game and the stored number is not (conversation rule 13).",
            Field(test, "Status"));
        Assert.Equal(
            "State 0, line 1: \"HU1_SQ1_Start\": the message HU1_SQ1_Start with no parameter, sent when the line is confirmed, before its target (conversation rule 10); equal text: the start name of quest record HU1_SQ1 (a quest of status 0 starts when it hears it, conversation rule 14).",
            Field(test, "Actions"));
        var other = Single(result.Records, "Other");
        Assert.Contains(" Every choice of a group is shown, whatever its status (conversation rule 9).",
            Field(other, "Basis"));
        var quest = Single(result.Records, "HU1_SQ1");
        Assert.Equal(
            "+0xC8 \"HU1_SQ1_Start\": the start name (see Start); equal text: the action of a line of conversation record Quest_test_1",
            Field(quest, "Names").Split('\n')[2]);
        AssertProductText(result.Records);
    }

    /// <summary>
    ///     2006-11-21 H28: States numbered 5 and 6 and a choice of target 1 is the State at index 1 (rule 5); NameHash is
    ///     not read for this build; rules 2, 4 and 5 are cited and rule 3 is not. Catches a number lookup (it would print
    ///     "no State holds this number"), a 2007 rule printed on 2006-11-21.
    /// </summary>
    [Fact]
    public void November21_H28_TargetIsAnIndex()
    {
        var result = Records(OblivionPspTalkRules.November21Label,
            ("Quests", ConversationMember(H28, IndexShape())),
            (Us, TwoLineDatabase()));

        var record = Assert.Single(result.Records);
        Assert.Equal("State 5.", Field(record, "Opens"));
        Assert.Equal(
            "State 5\n  \"Line A\"\n  choice \"Choice A\" target 1 (the State at index 1, numbered 6)\nState 6\n  \"Line B\"",
            Field(record, "Lines"));
        Assert.EndsWith(" How the game finds a conversation is not read for this build.", Field(record, "NameHash"));
        var rules = Field(record, "Rules").Split('\n');
        Assert.Equal(3, rules.Length);
        Assert.StartsWith("conversation rule 2 (read by both readers in the 2006-11-21 program;", rules[0]);
        Assert.StartsWith("conversation rule 4 (read by both readers in the 2006-11-21 program;", rules[1]);
        Assert.StartsWith("conversation rule 5 (read by both readers in the 2006-11-21 program; read for 2006-11-21): ", rules[2]);
        Assert.Equal("not stored in this layout", Field(record, "Status"));
        Assert.Contains(
            "Lines: a choice target is the index of a State in stored order: picking the choice stores the target as the current number and takes the State at that index (conversation rule 5); when a State has no line and no choice left its next becomes the current State, 255 silencing the conversation, but a choice of target 255 closes the talk without it (conversation rule 4).",
            Field(record, "Basis"), StringComparison.Ordinal);
        AssertFieldOrder(record);
    }

    /// <summary>
    ///     The same H28 fixture under 2007-4-27: no index note (rule 5 is not read there), "not read for this layout".
    ///     Catches the index note printed for any label.
    /// </summary>
    [Fact]
    public void November21Shape_UnderApril27_HasNoIndexNote()
    {
        var result = Records(OblivionPspTalkRules.April27Label,
            ("Quests", ConversationMember(H28, IndexShape())),
            (Us, TwoLineDatabase()));

        var record = Assert.Single(result.Records);
        Assert.Equal("State 5 (not read for this layout).", Field(record, "Opens"));
        Assert.Contains("\n  choice \"Choice A\" target 1\n", Field(record, "Lines"), StringComparison.Ordinal);
        Assert.False(record.Fields.ContainsKey("Rules"));
    }

    /// <summary>
    ///     Builds nobody read, no label and the June 2006 label: Opens states the stored value, no Rules field, and the
    ///     third HowToRead sentence only for 2007-1-11 and 2007-2-1 (an H1C conversation). Catches rules printed for any
    ///     label, the third sentence on every unread build.
    /// </summary>
    /// <param name="label">The build label, or null.</param>
    /// <param name="third">Whether the layout sentence is expected.</param>
    [Theory]
    [InlineData("2007-1-11", true)]
    [InlineData("2007-2-1", true)]
    [InlineData(null, false)]
    [InlineData("2006-6-9", false)]
    public void UnreadBuilds_StateStoredValuesOnly(string? label, bool third)
    {
        var result = Records(label, ("Quests", ConversationMember(H1C, Talk("Talk"))), (Us, TwoLineDatabase()));

        var record = Assert.Single(result.Records);
        Assert.Equal("State 0 (not read for this build).", Field(record, "Opens"));
        Assert.False(record.Fields.ContainsKey("Rules"));
        Assert.Equal(third, Field(record, "HowToRead").Contains(LayoutSentence, StringComparison.Ordinal));
        Assert.Contains("Opens: the stored number 0 at Conversation +0x28; not read for this build.",
            Field(record, "Basis"), StringComparison.Ordinal);
        AssertProductText(result.Records);
        AssertFieldOrder(record);
    }

    /// <summary>
    ///     Start 255, a start no State holds, a number stored twice, a choice of target 255 (2007-4-27), and start 255 in
    ///     2006-11-21 with rule 12's negative clause. Catches the first State taken by index, 255 hidden, rule 12's
    ///     2007 clause on 2006-11-21.
    /// </summary>
    [Fact]
    public void StartAndTargets_Edge()
    {
        FixtureState[] one = [new(0, 0xFF, [new FixtureLine("Text_A")])];
        FixtureState[] twice =
        [
            new(0, 0xFF, [new FixtureLine("Text_A")], [new FixtureChoice("Choice_A", 0xFF)]),
            new(0, 0xFF, [new FixtureLine("Text_B")])
        ];
        var april = Records(OblivionPspTalkRules.April27Label,
            ("Quests", ConversationMember(H24, new FixtureConversation("Silent", 0xFF, one),
                new FixtureConversation("Missing", 12, one), new FixtureConversation("Twice", 0, twice))),
            (Us, TwoLineDatabase()));
        var november = Records(OblivionPspTalkRules.November21Label,
            ("Quests", ConversationMember(H28, new FixtureConversation("Silent", 0xFF, one))),
            (Us, TwoLineDatabase()));

        var silent = Single(april.Records, "Silent");
        Assert.Equal("None: the stored number is 255, so no talk opens.", Field(silent, "Opens"));
        Assert.Contains(
            "Opens: the stored number 255 names no State, so no talk opens (conversation rule 2). A message from outside can make another State current (conversation rule 12).",
            Field(silent, "Basis"), StringComparison.Ordinal);
        Assert.Equal("None: no State is numbered 12, so no talk opens.", Field(Single(april.Records, "Missing"), "Opens"));
        var twiceRecord = Single(april.Records, "Twice");
        Assert.Equal("State 0, the first of 2 States numbered 0.", Field(twiceRecord, "Opens"));
        Assert.Contains("\nState 0 (second State numbered 0; never taken by number)\n", Field(twiceRecord, "Lines"),
            StringComparison.Ordinal);
        Assert.Contains("  choice \"Choice A\" target 255", Field(twiceRecord, "Lines"), StringComparison.Ordinal);
        Assert.Contains(" Nothing outside a talk sets it in this build (conversation rule 12).",
            Field(Assert.Single(november.Records), "Basis"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A line key the database lacks: [no text] up front, the Texts sentence with NO STRING for 2007-1-31 only (rule
    ///     19), FULL the id name in brackets; no database at all: [no string database]. Catches NO STRING on 2007-4-27, an
    ///     absent key shown as empty.
    /// </summary>
    [Fact]
    public void AbsentText_AndNoDatabase()
    {
        FixtureState[] one = [new(0, 0xFF, [new FixtureLine("Text_A")])];
        var otherKey = OblivionPspStringFixtures.Database((Fold("Other_Key"), "x"));
        var january = Assert.Single(Records(OblivionPspTalkRules.January31Label,
            ("Quests", ConversationMember(H1C, new FixtureConversation("Talk", 0, one))), (Us, otherKey)).Records);
        var april = Assert.Single(Records(OblivionPspTalkRules.April27Label,
            ("Quests", ConversationMember(H24, new FixtureConversation("Talk", 0, one))), (Us, otherKey)).Records);
        var none = Assert.Single(Records(OblivionPspTalkRules.January31Label,
            ("Quests", ConversationMember(H1C, new FixtureConversation("Talk", 0, one)))).Records);

        Assert.Equal("State 0\n  [no text]", Field(january, "Lines"));
        Assert.EndsWith(": no text in English__United_States_.sdb; the game shows NO STRING (conversation rule 19)",
            Field(january, "Texts"));
        Assert.Equal("[Text_A]", january.FullName);
        Assert.EndsWith(": no text in English__United_States_.sdb", Field(april, "Texts"));

        // One H24 State with one Block and no choice group: the Block's byte at +0x04 is the one unknown field (an H24
        // State and Line keep none), so the count is singular. Catches "(1 fields)".
        Assert.Equal("All other unknown fields hold only 0 bytes (1 field).", Field(april, "UnknownFields"));
        Assert.Equal("State 0\n  [no string database]", Field(none, "Lines"));
        Assert.EndsWith(": no string database was read", Field(none, "Texts"));
        Assert.Equal("[Text_A]", none.FullName);
    }

    /// <summary>A text with a quote, a backslash and a CR is quoted on one line. Catches unescaped quotes breaking Lines.</summary>
    [Fact]
    public void Escapes_QuoteBackslashCr()
    {
        FixtureState[] one = [new(0, 0xFF, [new FixtureLine("Text_A")])];
        var result = Records(OblivionPspTalkRules.April27Label,
            ("Quests", ConversationMember(H24, new FixtureConversation("Talk", 0, one))),
            (Us, OblivionPspStringFixtures.Database((Fold("Text_A"), "Say \"hi\"\\\r"))));

        Assert.Equal("State 0\n  \"Say \\\"hi\\\"\\\\\\r\"", Field(Assert.Single(result.Records), "Lines"));
    }

    /// <summary>
    ///     The measured FormIDs (p4-index.txt lines 24, 19 and 31): conversation Talk 0x71AD6922, quest HU1_SQ1
    ///     0x7258D721, a quest named Talk 0x72AD6922, which takes the fallback EditorID because the conversation holds
    ///     Talk. Catches one domain for both, an index taken from the stored hash, an EditorID not checked against the
    ///     other type.
    /// </summary>
    [Fact]
    public void FormIds_AreTheNameHashes()
    {
        var talkQuest = Hu1Sq1(OblivionPspQuestFamily.H14)[0];
        var talkName = talkQuest.Name with
        {
            Hash = Fold("Talk"),
            Text = "Talk"
        };
        talkQuest = talkQuest with
        {
            Name = talkName
        };
        var result = Records(OblivionPspTalkRules.April27Label,
            ("Talk", ConversationMember(H24, Talk("Talk"))),
            ("QuestA", QuestMember(OblivionPspQuestFamily.H14, Hu1Sq1(OblivionPspQuestFamily.H14))),
            ("QuestB", QuestMember(OblivionPspQuestFamily.H14, [talkQuest])));

        Assert.Equal(0x71AD6922u, Single(result.Records, "Talk").FormId);
        Assert.Equal(0x7258D721u, Single(result.Records, "HU1_SQ1").FormId);
        var quest = Single(result.Records, "Quest_AD6922");
        Assert.Equal(0x72AD6922u, quest.FormId);
        Assert.Equal("another record of this source has the EditorID Talk, ignoring case; the record index is used.",
            Field(quest, "EditorIdNote"));
    }

    /// <summary>
    ///     Two contents of Talk: EditorIDs Talk and Talk__2, the second content's FormID that of Talk#2 (p4-index.txt line
    ///     25, 0x71C79485), Variants first on both records naming the other; swapping the members swaps the places.
    ///     Catches Variants on the second record only, numbering by size or name, the identity Talk__2.
    /// </summary>
    /// <param name="swapped">Whether member B comes first.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SecondContent_IsNameHash2_AndBothRecordsSayVariants(bool swapped)
    {
        var a = ("MemberA", ConversationMember(H24, Talk("Talk")));
        var b = ("MemberB", ConversationMember(H24, Talk("Talk", nextOfSecond: 0xFF)));
        var result = swapped
            ? Records(OblivionPspTalkRules.April27Label, b, a)
            : Records(OblivionPspTalkRules.April27Label, a, b);

        var first = Single(result.Records, "Talk");
        var second = Single(result.Records, "Talk__2");
        Assert.Equal(0x71AD6922u, first.FormId);
        Assert.Equal(0x71C79485u, second.FormId);
        Assert.Equal("Variants", first.Fields.Keys.First());
        Assert.Equal("Variants", second.Fields.Keys.First());
        var firstPlace = swapped ? "MemberB/R0[0]" : "MemberA/R0[0]";
        var secondPlace = swapped ? "MemberA/R0[0]" : "MemberB/R0[0]";
        Assert.Equal(
            "One of 2 conversations named Talk with different contents; numbered by their order in this pack (another build may number them otherwise), this is number 1, at " +
            firstPlace + "; number 2 is record Talk__2.", Field(first, "Variants"));
        Assert.Equal(
            "One of 2 conversations named Talk with different contents; numbered by their order in this pack (another build may number them otherwise), this is number 2, at " +
            secondPlace + "; number 1 is record Talk.", Field(second, "Variants"));
    }

    /// <summary>Two identities of one index throw naming both; two indexes do not. Catches renumbering or dropping one.</summary>
    [Fact]
    public void EnsureUnique_ThrowsNamingBoth()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            OblivionPspTalkRecords.EnsureUnique("conversations", SameIndex));
        Assert.Contains("'A' and 'B'", error.Message, StringComparison.Ordinal);
        Assert.Contains("0x000005", error.Message, StringComparison.Ordinal);
        OblivionPspTalkRecords.EnsureUnique("conversations", OtherIndex);
    }

    /// <summary>Talk and talk in one pack share an index (the hash ignores case) and throw. Catches a case-sensitive hash assumed.</summary>
    [Fact]
    public void NamesDifferingInCaseOnly_Throw()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Records(OblivionPspTalkRules.April27Label,
            ("MemberA", ConversationMember(H24, Talk("Talk"))),
            ("MemberB", ConversationMember(H24, Talk("talk")))));
        Assert.Contains("'Talk' and 'talk'", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A taken EditorID (ignoring case) gives Conv_ and the measured index of Talk (p4-index.txt line 24, AD6922) with
    ///     its note. Catches an EditorID checked case-sensitively.
    /// </summary>
    [Fact]
    public void EditorId_Taken_FallsBackWithItsNote()
    {
        var result = Records(OblivionPspTalkRules.April27Label, OblivionPspTalkRecords.FieldBudget, TalkTaken,
            ("Talk", ConversationMember(H24, Talk("Talk"))));

        var record = Assert.Single(result.Records);
        Assert.Equal("Conv_AD6922", record.EditorId);
        Assert.Equal("another record of this source has the EditorID Talk, ignoring case; the record index is used.",
            Field(record, "EditorIdNote"));
    }

    /// <summary>
    ///     A stored X__2 beside a second content of X: the later record (X#2, p4-index.txt line 30, 4EF014) falls back,
    ///     X and X__2 keep their names (lines 28 and 29). Catches silent duplicate EditorIDs.
    /// </summary>
    [Fact]
    public void EditorId_StoredVariantName_MakesTheLaterRecordFallBack()
    {
        var result = Records(OblivionPspTalkRules.April27Label,
            ("MemberA", ConversationMember(H24, Talk("X"))),
            ("MemberB", ConversationMember(H24, Talk("X__2"))),
            ("MemberC", ConversationMember(H24, Talk("X", nextOfSecond: 0xFF))));

        Assert.Equal(0x710CC32Bu, Single(result.Records, "X").FormId);
        Assert.Equal(0x7131F454u, Single(result.Records, "X__2").FormId);
        var later = Single(result.Records, "Conv_4EF014");
        Assert.Equal(0x714EF014u, later.FormId);
        Assert.Equal("another record of this source has the EditorID X__2, ignoring case; the record index is used.",
            Field(later, "EditorIdNote"));
    }

    /// <summary>
    ///     An empty stored name takes Conv_ and its own index (checked against the record's FormID, no index computed
    ///     here). Catches an empty EditorID.
    /// </summary>
    [Fact]
    public void EditorId_EmptyName_FallsBack()
    {
        var result = Records(OblivionPspTalkRules.April27Label, ("Talk", ConversationMember(H24, Talk(string.Empty))));

        var record = Assert.Single(result.Records);
        Assert.Equal("Conv_" + (record.FormId & 0xFFFFFFu).ToString("X6", System.Globalization.CultureInfo.InvariantCulture),
            record.EditorId);
        Assert.Equal("the stored name is empty; the record index is used.", Field(record, "EditorIdNote"));
    }

    /// <summary>
    ///     One conversation in two members is one record with two places, and the second member's Conversations field
    ///     says it is a copy. Catches a record per place.
    /// </summary>
    [Fact]
    public void CopyInASecondMember_IsOneRecordWithTwoPlaces()
    {
        var result = Records(OblivionPspTalkRules.April27Label,
            ("MemberA", ConversationMember(H24, Talk("Talk"))),
            ("MemberB", ConversationMember(H24, Talk("Other", "EndConv_1"), Talk("Talk"))));

        Assert.Equal(2, result.Records.Count);
        Assert.Equal("MemberA/R0[0]\nMemberB/R0[1]", Field(Single(result.Records, "Talk"), "Places"));
        Assert.Equal("1 conversation resource, 1 conversation.\nR0: Talk.",
            MemberField(result.Fields, 0, OblivionPspTalkRecords.ConversationsField));
        Assert.Equal("1 conversation resource, 2 conversations.\nR0: Other, Talk (Talk is a copy of MemberA/R0[0]).",
            MemberField(result.Fields, 1, OblivionPspTalkRecords.ConversationsField));
    }

    /// <summary>
    ///     A conversation resource of type word 0x1101 is named on its member with the reader's refusal; the next member's
    ///     record exists. Catches a throw, or every record lost.
    /// </summary>
    [Fact]
    public void RefusedResource_IsNamedOnItsMember_OthersStay()
    {
        var refused = Build(H24, [Talk("Talk")]).Payload;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(refused, 0x1101);
        var result = Records(OblivionPspTalkRules.April27Label,
            ("Bad", Member(Wrapped(ConversationType, refused))),
            ("Good", ConversationMember(H24, Talk("Talk"))));

        Assert.Equal(
            "1 conversation resource, 0 conversations, 1 refused.\nR0: not read: The type word is 0x1101; a conversation resource holds 0x1100.",
            MemberField(result.Fields, 0, OblivionPspTalkRecords.ConversationsField));
        Assert.Equal("1 conversation resource, 1 conversation.\nR0: Talk.",
            MemberField(result.Fields, 1, OblivionPspTalkRecords.ConversationsField));
        Assert.Equal("Talk", Assert.Single(result.Records).EditorId);
    }

    /// <summary>
    ///     A Lines field of exactly 312 characters (7 for "State 0", 1 line feed, 2 spaces, a quote, 300 A, a quote) under
    ///     budgets 312 and 311: shown at 312; at 311 the budget sentence, and the member names the record and the field.
    ///     The label is null, so no Rules field reaches the budget. Catches no bound, or an off-by-one.
    /// </summary>
    /// <param name="budget">The field budget.</param>
    /// <param name="over">Whether Lines is expected over it.</param>
    [Theory]
    [InlineData(312, false)]
    [InlineData(311, true)]
    public void FieldOverBudget_HoldsTheSentence_AndTheMemberNamesIt(int budget, bool over)
    {
        FixtureState[] one = [new(0, 0xFF, [new FixtureLine("Text_A")])];
        var result = Records(null, budget, NoTaken,
            ("Quests", ConversationMember(H1C, new FixtureConversation("Talk", 0, one))),
            (Us, OblivionPspStringFixtures.Database((Fold("Text_A"), new string('A', 300)))));

        var lines = Field(Assert.Single(result.Records), "Lines");
        var member = MemberField(result.Fields, 0, OblivionPspTalkRecords.ConversationsField);
        if (over)
        {
            Assert.Equal("Lines: 312 characters in 2 entries, over this field's budget of 311; not shown", lines);
            Assert.EndsWith("\nThe record Talk holds fields over their budget of 311 characters: Lines.", member);
        }
        else
        {
            Assert.Equal(312, lines.Length);
            Assert.Equal("1 conversation resource, 1 conversation.\nR0: Talk.", member);
        }
    }

    /// <summary>
    ///     HU1_SQ1 in each quest family under its build's label (and 2007-1-11, read by nobody): the goal sentences of
    ///     rules 15 and 16 where read, the done name only for 2007-1-31, rule 14 marked one reader in 2007-4-27 and both in
    ///     2007-1-31, the stored Start only where rule 14 is not read. Catches a 2007-1-31 sentence on 2007-4-27 (rule 15),
    ///     type 5 met on 2006-11-21, the start name claimed on an unread build.
    /// </summary>
    /// <param name="label">The build label.</param>
    /// <param name="family">The quest family's name.</param>
    /// <param name="goal1">The first goal's line.</param>
    /// <param name="goal2">The second goal's line.</param>
    /// <param name="start">The Start field.</param>
    /// <param name="namesLine">The first Names line.</param>
    /// <param name="rule14">The rule 14 quote's beginning, or null when no rule 14 is cited.</param>
    [Theory]
    [InlineData("2006-11-21", "H10Quest236", "  goal 1 of 1: met on its trigger message",
        "  goal 1 of 1: type 5, never met in this build", "\"HU1_SQ1_Start\" (not read for this build).",
        "+0xC0 \"HU1_SQ1_Done\"", null)]
    [InlineData("2007-1-31", "H10Quest248", "  goal 1 of 1: met when it hears \"HU1_SQ1_Achieved\"",
        "  goal 1 of 1: met the moment it becomes active", "Starts when it hears \"HU1_SQ1_Start\".",
        "+0xC0 \"HU1_SQ1_Done\": the done name, sent when the last task completes (conversation rules 14 and 17)",
        "conversation rule 14 (read by both readers in the 2007-1-31 program;")]
    [InlineData("2007-4-27", "H14", "  goal 1 of 1: met on its trigger message",
        "  goal 1 of 1: met the moment it becomes active", "Starts when it hears \"HU1_SQ1_Start\".",
        "+0xC0 \"HU1_SQ1_Done\": prepared for sending when the quest starts (conversation rule 14); when it is sent was read for 2007-1-31 only",
        "conversation rule 14 (read by one reader in the 2007-4-27 program;")]
    [InlineData("2007-1-11", "H10Quest248", "  goal 1 of 1: type 0", "  goal 1 of 1: type 5",
        "\"HU1_SQ1_Start\" (not read for this build).", "+0xC0 \"HU1_SQ1_Done\"", null)]
    public void Quests_PerBuild(string label, string family, string goal1, string goal2, string start,
        string namesLine, string? rule14)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(family);
        ArgumentNullException.ThrowIfNull(goal1);
        ArgumentNullException.ThrowIfNull(goal2);
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(namesLine);
        var questFamily = Enum.Parse<OblivionPspQuestFamily>(family);
        var result = Records(label,
            ("Quests", QuestMember(questFamily, Hu1Sq1(questFamily))),
            (Us, OblivionPspStringFixtures.Database((0x3EF96EC3u, "A Hero's Delivery "), (0x079483AFu, "Task one"),
                (0x079483B0u, "Task two"))));

        var quest = Assert.Single(result.Records);
        Assert.Equal(0x7258D721u, quest.FormId);
        Assert.Equal("A Hero's Delivery", quest.FullName);
        Assert.Equal("A Hero's Delivery ", Field(quest, "Title"));
        Assert.Equal(start, Field(quest, "Start"));
        Assert.Equal("task 1 of 2: \"Task one\"\n" + goal1 + "\ntask 2 of 2: \"Task two\"\n" + goal2,
            Field(quest, "Tasks"));
        Assert.Equal(namesLine, Field(quest, "Names").Split('\n')[0]);
        var rules = quest.Fields.TryGetValue("Rules", out var value) ? (string?)value : null;
        if (rule14 is null)
        {
            Assert.True(rules is null || !rules.Contains("conversation rule 14 (", StringComparison.Ordinal));
        }
        else
        {
            Assert.NotNull(rules);
            string prefix = rule14;
            Assert.Contains(rules.Split('\n'), line => line.StartsWith(prefix, StringComparison.Ordinal));
        }

        AssertProductText(result.Records);
        AssertFieldOrder(quest);
    }

    /// <summary>
    ///     An action links the quest's start name only when the two texts are equal as whole texts, both ways. Catches a
    ///     prefix or case-folded link.
    /// </summary>
    /// <param name="action">The action text.</param>
    /// <param name="linked">Whether a link is expected.</param>
    [Theory]
    [InlineData("HU1_SQ1_Start", true)]
    [InlineData("HU1_SQ1_Star", false)]
    [InlineData("hu1_sq1_start", false)]
    public void EqualTexts_LinkBothWays_AndOnlyExactly(string action, bool linked)
    {
        ArgumentNullException.ThrowIfNull(action);
        var result = Records(OblivionPspTalkRules.April27Label,
            ("Talk", ConversationMember(H24, Talk("Talk", action))),
            ("Quests", QuestMember(OblivionPspQuestFamily.H14, Hu1Sq1(OblivionPspQuestFamily.H14))));

        Assert.Equal(linked, Field(Single(result.Records, "Talk"), "Actions")
            .Contains("; equal text: the start name of quest record HU1_SQ1", StringComparison.Ordinal));
        Assert.Equal(linked, Field(Single(result.Records, "HU1_SQ1"), "Names")
            .Contains("; equal text: the action of a line of conversation record Talk", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Through Populate: the record types end with OPCV then OPQU, after every OPAK and OPST record, and the member's
    ///     OPAK carries Conversations and Quests in that order. Catches talk records first, or member fields added after
    ///     the OPAK records were built.
    /// </summary>
    [Fact]
    public void Populate_OrdersOpakOpstAndThenOpcvOpqu()
    {
        using var temp = WritePack(
            ("Quests", Member(Wrapped(ConversationType, Build(H24, [Talk("Talk")]).Payload),
                Wrapped(QuestsType, Write(OblivionPspQuestFamily.H14, Hu1Sq1(OblivionPspQuestFamily.H14)).Payload()))),
            (Us, TwoLineDatabase()));
        var collection = new RecordCollection();

        OblivionPspRecordSource.Populate(temp.Path, collection, TestContext.Current.CancellationToken);

        var types = collection.GenericRecords.Select(static record => record.RecordType).ToList();
        Assert.Equal(PopulateTail, types.SkipWhile(static type => type != OblivionPspRecordSource.ConversationRecordType));
        Assert.Contains(OblivionPspRecordSource.StringRecordType, types);
        var entry = Assert.Single(collection.GenericRecords, static record =>
            record.RecordType == OblivionPspRecordSource.PackEntryRecordType && record.FullName == "Quests");
        Assert.Equal("1 conversation resource, 1 conversation.\nR0: Talk.",
            Assert.IsType<string>(entry.Fields[OblivionPspTalkRecords.ConversationsField]));
        Assert.Equal("1 quest resource, 1 quest.\nR1: HU1_SQ1.",
            Assert.IsType<string>(entry.Fields[OblivionPspTalkRecords.QuestsField]));
        var keys = entry.Fields.Keys.ToList();
        Assert.True(keys.IndexOf(OblivionPspTalkRecords.ConversationsField) <
                    keys.IndexOf(OblivionPspTalkRecords.QuestsField));
    }

    /// <summary>
    ///     A member without conversation or quest resources gains none of the three fields; an entry-shaped member the
    ///     strict entry reader refuses (its last byte cut) gains BlockResources only, with the scan's reason. Catches the
    ///     fields on every OPAK, the scan's notes dropped.
    /// </summary>
    [Fact]
    public void MembersWithoutSuchResources_GetNoField()
    {
        var whole = Member(Wrapped(ConversationType, Build(H24, [Talk("Talk")]).Payload));
        using var temp = WritePack(("Plain", Member()), ("Broken", whole[..^1]));
        var collection = new RecordCollection();

        OblivionPspRecordSource.Populate(temp.Path, collection, TestContext.Current.CancellationToken);

        var plain = Assert.Single(collection.GenericRecords, static record => record.FullName == "Plain");
        var broken = Assert.Single(collection.GenericRecords, static record => record.FullName == "Broken");
        Assert.False(plain.Fields.ContainsKey(OblivionPspTalkRecords.ConversationsField));
        Assert.False(plain.Fields.ContainsKey(OblivionPspTalkRecords.QuestsField));
        Assert.False(plain.Fields.ContainsKey(OblivionPspTalkRecords.BlockResourcesField));
        Assert.False(broken.Fields.ContainsKey(OblivionPspTalkRecords.ConversationsField));
        Assert.StartsWith("The member does not read strictly: ",
            Assert.IsType<string>(broken.Fields[OblivionPspTalkRecords.BlockResourcesField]));
        Assert.DoesNotContain(collection.GenericRecords,
            static record => record.RecordType == OblivionPspRecordSource.ConversationRecordType);
    }

    /// <summary>
    ///     A rule set refuses to cite a rule the reading does not read (rule 19 in 2007-4-27, rule 11 on an H1C
    ///     conversation in 2007-4-27) and cites one it reads. Catches a rule sentence printed for an unread build.
    /// </summary>
    [Fact]
    public void RuleSet_RefusesARuleNotReadForTheBuild()
    {
        var april = new OblivionPspTalkRuleSet(
            OblivionPspTalkReading.ForConversations(OblivionPspTalkRules.April27Label, OblivionPspConversationFamily.H24));
        var otherFamily = new OblivionPspTalkRuleSet(
            OblivionPspTalkReading.ForConversations(OblivionPspTalkRules.April27Label, OblivionPspConversationFamily.H1C));
        var january = new OblivionPspTalkRuleSet(
            OblivionPspTalkReading.ForConversations(OblivionPspTalkRules.January31Label, OblivionPspConversationFamily.H1C));

        Assert.Throws<InvalidOperationException>(() => april.Cite(OblivionPspTalkRule.Rule19));
        Assert.Throws<InvalidOperationException>(() => otherFamily.Cite(OblivionPspTalkRule.Rule11));
        Assert.Equal("conversation rule 11", april.Cite(OblivionPspTalkRule.Rule11));
        Assert.Equal("conversation rule 19", january.Cite(OblivionPspTalkRule.Rule19));
        Assert.Throws<ArgumentException>(() =>
            OblivionPspTalkRules.Quote(OblivionPspTalkRule.Rule5, OblivionPspTalkProgram.April27));
    }

    /// <summary>
    ///     The whole mark table, 19 rules by 2006-11-21, 2007-1-31 and 2007-4-27 (57 cells), and the 19 "read for" texts,
    ///     as literals (<see cref="ExpectedMarks" />, copied from the review's table B and checked against the second
    ///     reader's rules, VERIFY.md section 5 lines 122 to 200); the two rules with a part read by one reader carry it in
    ///     their sentence (rule 9 in 2007-1-31: the overrun; rule 16 in every build: the inversion of 1 and 2). Catches a
    ///     cell raised from one reader to both, a cell added for a build nobody read the rule for, a part mark lost.
    /// </summary>
    [Fact]
    public void RuleMarks_FollowTheTable()
    {
        OblivionPspTalkProgram[] programs =
        [
            OblivionPspTalkProgram.November21, OblivionPspTalkProgram.January31, OblivionPspTalkProgram.April27
        ];
        Assert.Equal(19, ExpectedMarks.Length);
        foreach (var row in ExpectedMarks)
        {
            var cells = row.Split('|');
            var rule = (OblivionPspTalkRule)int.Parse(cells[0], System.Globalization.CultureInfo.InvariantCulture);
            for (var column = 0; column < programs.Length; column++)
            {
                var expected = cells[column + 1] switch
                {
                    "both" => OblivionPspTalkRules.BothReaders,
                    "one" => OblivionPspTalkRules.OneReader,
                    _ => null
                };
                // The rule and the column ride in both tuples so that a failure names its cell.
                Assert.Equal((cells[0], column, expected), (cells[0], column, OblivionPspTalkRules.MarkOf(rule, programs[column])));
            }

            Assert.Equal(cells[4], OblivionPspTalkRules.ReadFor(rule));
        }

        Assert.Equal("read by one reader", OblivionPspTalkRules.OneReader);
        Assert.Equal("read by both readers", OblivionPspTalkRules.BothReaders);
        Assert.Contains("(also past the last line, the latter read by one reader)",
            OblivionPspTalkRules.Sentence(OblivionPspTalkRule.Rule9, OblivionPspTalkProgram.January31),
            StringComparison.Ordinal);
        foreach (var program in programs)
        {
            Assert.Contains("(this inversion read by one reader)",
                OblivionPspTalkRules.Sentence(OblivionPspTalkRule.Rule16, program), StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     2007-1-31 goals that name no trigger or no parameter: plain sentences that say so. Catches the form "which it
    ///     names none".
    /// </summary>
    [Fact]
    public void Goals_WithoutTriggerOrParameter_SaySo()
    {
        var quest = Hu1Sq1(OblivionPspQuestFamily.H10Quest248)[0];
        quest = quest with
        {
            Stages = [new FixtureStage("HU1_SQ1_TASK1", 0x079483AF, "HU1_SQ1_QL1", [new FixtureObjective(0), new FixtureObjective(1, At08: "Trigger_T")])]
        };
        var result = Records(OblivionPspTalkRules.January31Label,
            ("Quests", QuestMember(OblivionPspQuestFamily.H10Quest248, [quest])),
            (Us, OblivionPspStringFixtures.Database((0x079483AFu, "Task one"))));

        Assert.Equal(
            "task 1 of 1: \"Task one\"\n  goal 1 of 2: met on its trigger; it names no trigger\n  goal 2 of 2: met when it hears \"Trigger_T\" carrying a number other than its parameter; it names no parameter",
            Field(Assert.Single(result.Records), "Tasks"));
    }

    // ----- fixtures and helpers -----

    /// <summary>The DyingMan shape: four H24 States, their lines and choices, the measured status bytes.</summary>
    private static FixtureConversation DyingManShape()
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [new FixtureLine("Text_A")], [new FixtureChoice("Choice_A1", 1), new FixtureChoice("Choice_A2", 2)], 1),
            new(1, 1, [new FixtureLine("Text_B")]),
            new(2, 0xFF, [new FixtureLine("Text_C")], [new FixtureChoice("Choice_C1", 3), new FixtureChoice("Choice_C2", 3)]),
            new(3, 3, [new FixtureLine("Text_D")])
        ];
        return new FixtureConversation("DyingMan", 0, states, DyingManStatus);
    }

    /// <summary>Two H28 States numbered 5 and 6, a choice of target 1 on the first, stored start 5.</summary>
    private static FixtureConversation IndexShape()
    {
        FixtureState[] states =
        [
            new(5, 0xFF, [new FixtureLine("Text_A")], [new FixtureChoice("Choice_A", 1)]),
            new(6, 0xFF, [new FixtureLine("Text_B")])
        ];
        return new FixtureConversation("Talk", 5, states);
    }

    /// <summary>An H24 conversation of two States: State 0 one line with one action and one choice of target 1, State 1 one line.</summary>
    private static FixtureConversation Talk(string name, string action = "HU1_SQ1_Start", byte nextOfSecond = 1)
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [new FixtureLine("Text_A", 0xFF, [new FixtureAction(action)])], [new FixtureChoice("Choice_A", 1)], 1),
            new(1, nextOfSecond, [new FixtureLine("Text_B")])
        ];
        return new FixtureConversation(name, 0, states);
    }

    private static byte[] DyingManDatabase()
    {
        return OblivionPspStringFixtures.Database((Fold("Text_A"), "Line A"), (Fold("Text_B"), "Line B"),
            (Fold("Text_C"), "Line C"), (Fold("Text_D"), "Line D"), (Fold("Choice_A1"), "Choice A1"),
            (Fold("Choice_A2"), "Choice A2"), (Fold("Choice_C1"), "Choice C1"), (Fold("Choice_C2"), "Choice C2"));
    }

    private static byte[] TwoLineDatabase()
    {
        return OblivionPspStringFixtures.Database((Fold("Text_A"), "Line A"), (Fold("Text_B"), "Line B"),
            (Fold("Choice_A"), "Choice A"));
    }

    private static byte[] ConversationMember(Tables tables, params FixtureConversation[] conversations)
    {
        return Member(Wrapped(ConversationType, Build(tables, conversations).Payload));
    }

    private static byte[] QuestMember(OblivionPspQuestFamily family, FixtureQuest[] quests)
    {
        return Member(Wrapped(QuestsType, Write(family, quests).Payload()));
    }

    private static Result Records(string? label, params (string Name, byte[] Data)[] members)
    {
        return Records(label, OblivionPspTalkRecords.FieldBudget, NoTaken, members);
    }

    private static Result Records(string? label, int budget, HashSet<string> taken,
        params (string Name, byte[] Data)[] members)
    {
        using var temp = WritePack(members);
        using var pack = OblivionPspPackSource.OpenFile(temp.Path);
        var token = TestContext.Current.CancellationToken;
        var scan = OblivionPspBlockResourceScan.Scan(pack, token);
        var strings = OblivionPspStringDatabases.Load(pack, token);
        var talk = OblivionPspTalkResources.Load(scan, strings, token);
        var fields = new OblivionPspMemberFields();
        return new Result(OblivionPspTalkRecords.Build(talk, label, taken, fields, budget), fields);
    }

    private static GenericEsmRecord Single(IReadOnlyList<GenericEsmRecord> records, string editorId)
    {
        return Assert.Single(records, record => record.EditorId == editorId);
    }

    private static string Field(GenericEsmRecord record, string name)
    {
        Assert.True(record.Fields.ContainsKey(name), "The record " + record.EditorId + " has no field " + name + ".");
        return Assert.IsType<string>(record.Fields[name]);
    }

    private static string MemberField(OblivionPspMemberFields fields, int member, string name)
    {
        var pair = Assert.Single(fields.For(member), pair => pair.Key == name);
        return Assert.IsType<string>(pair.Value);
    }

    /// <summary>No field value of the records names an internal reading, a check id, a package or a later version.</summary>
    private static void AssertProductText(IReadOnlyList<GenericEsmRecord> records)
    {
        foreach (var record in records)
        {
            foreach (var value in record.Fields.Values.OfType<string>())
            {
                foreach (var word in LaneWords)
                {
                    Assert.DoesNotContain(word, value, StringComparison.Ordinal);
                }
            }
        }
    }

    /// <summary>The record's field names are a subsequence of the declared order of its type.</summary>
    private static void AssertFieldOrder(GenericEsmRecord record)
    {
        var order = record.RecordType == OblivionPspRecordSource.ConversationRecordType
            ? OblivionPspConversationRecords.FieldOrder
            : OblivionPspQuestRecords.FieldOrder;
        var position = -1;
        foreach (var name in record.Fields.Keys)
        {
            var next = -1;
            for (var index = position + 1; index < order.Count; index++)
            {
                if (order[index] == name)
                {
                    next = index;
                    break;
                }
            }

            Assert.True(next > position, "The field " + name + " is out of the declared order.");
            position = next;
        }
    }

    private sealed record Result(IReadOnlyList<GenericEsmRecord> Records, OblivionPspMemberFields Fields);
}
