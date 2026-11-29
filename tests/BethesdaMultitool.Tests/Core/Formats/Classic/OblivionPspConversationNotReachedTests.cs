using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Tests.Core.Formats.Travels;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspBlockFixtures;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspConversationFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The <c>NotReached</c> field of the Oblivion PSP conversation records (<see cref="OblivionPspConversationRecords" />,
///     built on <see cref="OblivionPspConversationGraph" />) on synthetic packs written by the committed fixture writers;
///     nothing reads game data. Every expected text is written out here, character for character, from the forms of
///     <c>TestOutput/mobile-20261111/PSP-CONV/design/DESIGN-P5.md</c> section 3.2 and the fixture's own values (section
///     5.2 works N6 and N7 by hand). The build label is passed to the records' Build, as a fixture pack matches no row
///     of the stream table. Text_C and Text_D are keys the database lacks; nothing asserted here prints them.
/// </summary>
public sealed class OblivionPspConversationNotReachedTests
{
    private const string Us = "English__United_States_.sdb";
    private const string ConversationType = OblivionPspBlockResourceScan.ConversationType;

    private const string LaterTail =
        " a talk opens in State 0 (conversation rule 2), and no line target, choice target or next leads from there to them (conversation rules 3 and 4). A message from outside can make a State current by its number (conversation rule 12).";

    private const string Outside = "A message from outside can make a State current by its number (conversation rule 12).";

    private const string NothingOutside = "Nothing outside a talk sets the current State in this build (conversation rule 12).";

    private const string SecondZero = "The second State numbered 0 is never taken by number (conversation rule 2).";

    /// <summary>DyingMan's measured status bytes (TestOutput/mobile-20261111/PSP-CONV/design/DESIGN-P4.md section 2.4), as P4's tests write them.</summary>
    private static readonly byte[] DyingManStatus = [0x04, 0x14, 0x00, 0x50, 0x00];

    private static readonly string[] LaneWords =
    [
        "TestOutput", "READ.md", "VERIFY", "LAYOUT", "K3", "C13T", "C17", "package", "later version", "unreachable",
        "dead"
    ];

    private static readonly HashSet<string> NoTaken = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    ///     N1, 2007-4-27 H24: a line target of 1 reaches State 1, so State 2 alone is listed, and rule 12 is quoted with
    ///     the 2007-4-27 mark (one reader); with the line target 255, States 1 and 2. Catches line targets left out, rule
    ///     12 marked both on 2007-4-27.
    /// </summary>
    [Fact]
    public void April27_LineTarget()
    {
        var record = Record(OblivionPspTalkRules.April27Label, H24, ThreeStates(1, 0xFF));
        var control = Record(OblivionPspTalkRules.April27Label, H24, ThreeStates(0xFF, 0xFF));

        Assert.Equal(
            "State 2: a talk opens in State 0 (conversation rule 2), and no line target, choice target or next leads from there to it (conversation rules 3 and 4). " +
            Outside, Field(record, "NotReached"));
        Assert.Contains(
            "conversation rule 12 (read by one reader in the 2007-4-27 program; read for 2006-11-21, 2007-1-31 and 2007-4-27): a character listens to up to 8 names; when one arrives, the number its message carries becomes the current State of its conversation, unchecked.",
            Field(record, "Rules").Split('\n'));
        Assert.Equal("States 1 and 2:" + LaterTail, Field(control, "NotReached"));
        AssertProductText(record);
        AssertFieldOrder(record);
    }

    /// <summary>
    ///     N2, 2007-1-31 H1C: a next of 1 reaches State 1, so State 2 alone is listed, and rule 12 is quoted with the
    ///     2007-1-31 mark (both readers). Catches next left out, the 2007-4-27 mark on 2007-1-31.
    /// </summary>
    [Fact]
    public void January31_Next()
    {
        var record = Record(OblivionPspTalkRules.January31Label, H1C, ThreeStates(0xFF, 1));

        Assert.Equal(
            "State 2: a talk opens in State 0 (conversation rule 2), and no line target, choice target or next leads from there to it (conversation rules 3 and 4). " +
            Outside, Field(record, "NotReached"));
        Assert.Contains(Field(record, "Rules").Split('\n'), static line => line.StartsWith(
            "conversation rule 12 (read by both readers in the 2007-1-31 program; read for 2006-11-21, 2007-1-31 and 2007-4-27): a character listens",
            StringComparison.Ordinal));
        AssertProductText(record);
        AssertFieldOrder(record);
    }

    /// <summary>
    ///     N3, 2006-11-21 H28, States numbered 5, 6 and 7, a choice of target 1 on the first: the target is the State at
    ///     index 1, so State 7 alone is listed with the 2006-11-21 sentences, rule 12's negative clause and no rule 3.
    ///     Catches a number reading (it would list States 6 and 7), 2007 sentences on 2006-11-21.
    /// </summary>
    [Fact]
    public void November21_Index()
    {
        var record = Record(OblivionPspTalkRules.November21Label, H28, FiveSixSeven());

        Assert.Equal(
            "State 7: a talk opens in State 5 (conversation rule 2), and no choice target, as the index of a State or as the number it makes current, and no next leads from there to it (conversation rules 4 and 5). " +
            NothingOutside, Field(record, "NotReached"));
        var rules = Field(record, "Rules").Split('\n');
        Assert.Contains(
            "conversation rule 12 (read by one reader in the 2006-11-21 program; read for 2006-11-21, 2007-1-31 and 2007-4-27): nothing outside a talk sets a conversation's current State.",
            rules);
        Assert.DoesNotContain(rules, static line => line.StartsWith("conversation rule 3 (", StringComparison.Ordinal));
        AssertProductText(record);
        AssertFieldOrder(record);
    }

    /// <summary>
    ///     N4, the same States in H24 under 2007-4-27: the target is the number 1, which no State holds, so States 6 and 7
    ///     are listed. Catches the index reading chosen by date or label instead of by layout.
    /// </summary>
    [Fact]
    public void April27_SameTargetsAsNumbers()
    {
        var record = Record(OblivionPspTalkRules.April27Label, H24, FiveSixSeven());

        Assert.Equal(
            "States 6 and 7: a talk opens in State 5 (conversation rule 2), and no line target, choice target or next leads from there to them (conversation rules 3 and 4). " +
            Outside, Field(record, "NotReached"));
        AssertProductText(record);
    }

    /// <summary>
    ///     N5, 2006-11-21 H28, States numbered 0, 5 and 1, a choice of target 1: the index end is index 1 and the number
    ///     end index 2, so every State is reached and the record has no NotReached. Catches an index-only graph (it would
    ///     list State 1).
    /// </summary>
    [Fact]
    public void November21_NumberEndReaches()
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [new FixtureLine("Text_A")], [new FixtureChoice("Choice_A", 1)]),
            new(5, 0xFF, [new FixtureLine("Text_B")]),
            new(1, 0xFF, [new FixtureLine("Text_C")])
        ];
        var record = Record(OblivionPspTalkRules.November21Label, H28, new FixtureConversation("Talk", 0, states));

        Assert.False(record.Fields.ContainsKey("NotReached"));
    }

    /// <summary>
    ///     N6, 2007-4-27 H24, States numbered 0, 1, 0 and 2, a choice of target 1 on the first: State 2 is listed by its
    ///     number and the second State numbered 0 in a sentence of its own. Catches repeated numbers left out, or listed by
    ///     index.
    /// </summary>
    [Fact]
    public void April27_SecondStateOfANumber()
    {
        var record = Record(OblivionPspTalkRules.April27Label, H24, ZeroOneZeroTwo(1));

        Assert.Equal(
            "State 2: a talk opens in State 0 (conversation rule 2), and no line target, choice target or next leads from there to it (conversation rules 3 and 4). " +
            SecondZero + " " + Outside, Field(record, "NotReached"));
        AssertProductText(record);
        AssertFieldOrder(record);
    }

    /// <summary>
    ///     N7, N6's States with the choice's target 2: in H28 under 2006-11-21 the index end is the second State numbered
    ///     0 and the number end the State numbered 2, so State 1 alone is listed; in H24 under 2007-4-27 the number end is
    ///     the State numbered 2, so State 1 and the second State numbered 0 are listed. Catches the H24 rule applied to H28
    ///     (a repeated-number sentence in the first) and the H28 index applied to H24 (none in the second).
    /// </summary>
    /// <param name="label">The build label.</param>
    /// <param name="family">The layout family's name.</param>
    /// <param name="expected">The NotReached text.</param>
    [Theory]
    [InlineData("2006-11-21", "H28",
        "State 1: a talk opens in State 0 (conversation rule 2), and no choice target, as the index of a State or as the number it makes current, and no next leads from there to it (conversation rules 4 and 5). Nothing outside a talk sets the current State in this build (conversation rule 12).")]
    [InlineData("2007-4-27", "H24",
        "State 1: a talk opens in State 0 (conversation rule 2), and no line target, choice target or next leads from there to it (conversation rules 3 and 4). The second State numbered 0 is never taken by number (conversation rule 2). A message from outside can make a State current by its number (conversation rule 12).")]
    public void SecondStateOfANumber_ByFamily(string label, string family, string expected)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(family);
        ArgumentNullException.ThrowIfNull(expected);
        var record = Record(label, TablesOf(family), ZeroOneZeroTwo(2));

        Assert.Equal(expected, Field(record, "NotReached"));
        AssertProductText(record);
    }

    /// <summary>
    ///     N8, 2007-4-27, a number stored twice and a choice of target 255: only the repeated-number sentence, and no
    ///     sentence about a message from outside (it sets a number, which never names the second State of that number).
    ///     Catches rule 12 claimed for a State no number names.
    /// </summary>
    [Fact]
    public void OnlyTheRepeatedNumber()
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [new FixtureLine("Text_A")], [new FixtureChoice("Choice_A", 0xFF)]),
            new(0, 0xFF, [new FixtureLine("Text_B")])
        ];
        var record = Record(OblivionPspTalkRules.April27Label, H24, new FixtureConversation("Twice", 0, states));

        Assert.Equal(SecondZero, Field(record, "NotReached"));
        AssertProductText(record);
    }

    /// <summary>
    ///     N8b, the repeated-number forms no other test prints: (a) 2006-11-21 in H28 with N8's States (the choice of
    ///     target 255 has no end and no number end, the next is 255): the 2006-11-21 sentence for one repeated State and
    ///     rule 12's negative clause, which 2006-11-21 always prints; (b) 2007-4-27 in H24 with four States numbered 0:
    ///     the plural, the third ordinal and "State number 4 of those numbered 0", and no sentence about a message from
    ///     outside. Catches a typo in the 2006-11-21 branch, a wrong plural or ordinal.
    /// </summary>
    /// <param name="label">The build label.</param>
    /// <param name="family">The layout family's name (H28: N8's States; H24: four States numbered 0).</param>
    /// <param name="expected">The NotReached text.</param>
    [Theory]
    [InlineData("2006-11-21", "H28",
        "The second State numbered 0 is never taken by number, and no choice target names its index from a State a talk reaches (conversation rules 2 and 5). Nothing outside a talk sets the current State in this build (conversation rule 12).")]
    [InlineData("2007-4-27", "H24",
        "The second State numbered 0, the third State numbered 0, and State number 4 of those numbered 0 are never taken by number (conversation rule 2).")]
    public void RepeatedNumbers_EveryForm(string label, string family, string expected)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(family);
        ArgumentNullException.ThrowIfNull(expected);
        FixtureState[] twice =
        [
            new(0, 0xFF, [new FixtureLine("Text_A")], [new FixtureChoice("Choice_A", 0xFF)]),
            new(0, 0xFF, [new FixtureLine("Text_B")])
        ];
        FixtureState[] fourZeros =
        [
            new(0, 0xFF, [new FixtureLine("Text_A")]),
            new(0, 0xFF, [new FixtureLine("Text_A")]),
            new(0, 0xFF, [new FixtureLine("Text_A")]),
            new(0, 0xFF, [new FixtureLine("Text_A")])
        ];
        var states = family == "H28" ? twice : fourZeros;
        var record = Record(label, TablesOf(family), new FixtureConversation("Twice", 0, states));

        Assert.Equal(expected, Field(record, "NotReached"));
        AssertProductText(record);
    }

    /// <summary>
    ///     N10b, 2007-4-27 H24, States numbered 1 and 0, start 0: a talk opens in the State at index 1, so the State at
    ///     index 0 (numbered 1) is listed. Catches the start taken as an index (it would list State 0) or a walk from
    ///     index 0.
    /// </summary>
    [Fact]
    public void StartNamesALaterIndex()
    {
        FixtureState[] states =
        [
            new(1, 0xFF, [new FixtureLine("Text_A")]),
            new(0, 0xFF, [new FixtureLine("Text_B")])
        ];
        var record = Record(OblivionPspTalkRules.April27Label, H24, new FixtureConversation("Talk", 0, states));

        Assert.Equal(
            "State 1: a talk opens in State 0 (conversation rule 2), and no line target, choice target or next leads from there to it (conversation rules 3 and 4). " +
            Outside, Field(record, "NotReached"));
        AssertProductText(record);
    }

    /// <summary>
    ///     N9, a stored start that names no State: 255 and 12 in 2007-4-27, 255 in 2006-11-21. Catches 255 read as State
    ///     255, the 2007 clause on 2006-11-21.
    /// </summary>
    /// <param name="label">The build label.</param>
    /// <param name="family">The layout family's name.</param>
    /// <param name="start">The stored start.</param>
    /// <param name="expected">The NotReached text.</param>
    [Theory]
    [InlineData("2007-4-27", "H24", 255,
        "State 0: no talk opens, as the stored number is 255 (conversation rule 2). A message from outside can make a State current by its number (conversation rule 12).")]
    [InlineData("2007-4-27", "H24", 12,
        "State 0: no talk opens, as no State is numbered 12 (conversation rule 2). A message from outside can make a State current by its number (conversation rule 12).")]
    [InlineData("2006-11-21", "H28", 255,
        "State 0: no talk opens, as the stored number is 255 (conversation rule 2). Nothing outside a talk sets the current State in this build (conversation rule 12).")]
    public void StartNamesNoState(string label, string family, int start, string expected)
    {
        ArgumentNullException.ThrowIfNull(label);
        ArgumentNullException.ThrowIfNull(family);
        ArgumentNullException.ThrowIfNull(expected);
        FixtureState[] one = [new(0, 0xFF, [new FixtureLine("Text_A")])];
        var record = Record(label, TablesOf(family), new FixtureConversation("Silent", (byte)start, one));

        Assert.Equal(expected, Field(record, "NotReached"));
        AssertProductText(record);
    }

    /// <summary>
    ///     N10, 2007-4-27 H24, 9, 10 and 13 States numbered 0 to n - 1 with no target and no next, start 0: 8 States are
    ///     all named, 9 and 12 are cut after 8 with the rest counted. Catches no cut, an off-by-one at 8.
    /// </summary>
    /// <param name="count">The State count.</param>
    /// <param name="head">The list before the colon.</param>
    [Theory]
    [InlineData(9, "States 1, 2, 3, 4, 5, 6, 7, and 8:")]
    [InlineData(10, "States 1, 2, 3, 4, 5, 6, 7, 8, and 1 more:")]
    [InlineData(13, "States 1, 2, 3, 4, 5, 6, 7, 8, and 4 more:")]
    public void ListCut(int count, string head)
    {
        ArgumentNullException.ThrowIfNull(head);
        var states = new FixtureState[count];
        for (var index = 0; index < count; index++)
        {
            states[index] = new FixtureState((byte)index, 0xFF, [new FixtureLine("Text_A")]);
        }

        var record = Record(OblivionPspTalkRules.April27Label, H24, new FixtureConversation("Talk", 0, states));

        Assert.Equal(head + LaterTail, Field(record, "NotReached"));
        AssertProductText(record);
    }

    /// <summary>
    ///     N11, conversations with a State not reached under builds nobody read, no label, the June 2006 label, and a read
    ///     label with another layout: no NotReached and no rule 12. Catches the field printed for an unread build or
    ///     another layout.
    /// </summary>
    /// <param name="label">The build label, or null.</param>
    /// <param name="family">The layout family's name (H1C: N2's fixture, H24: N1's).</param>
    [Theory]
    [InlineData("2007-1-11", "H1C")]
    [InlineData("2007-2-1", "H1C")]
    [InlineData(null, "H1C")]
    [InlineData("2006-6-9", "H1C")]
    [InlineData("2007-4-27", "H1C")]
    [InlineData("2007-1-31", "H24")]
    public void NoField_WhereNotRead(string? label, string family)
    {
        ArgumentNullException.ThrowIfNull(family);
        var conversation = family == "H1C" ? ThreeStates(0xFF, 1) : ThreeStates(1, 0xFF);
        var record = Record(label, TablesOf(family), conversation);

        Assert.False(record.Fields.ContainsKey("NotReached"));
        var rules = record.Fields.TryGetValue("Rules", out var value) ? Assert.IsType<string>(value) : string.Empty;
        Assert.DoesNotContain("conversation rule 12 (", rules, StringComparison.Ordinal);
    }

    /// <summary>
    ///     N12, the DyingMan shape under 2007-4-27 (every State reached): no NotReached, and Rules keeps its five lines
    ///     without rule 12. Catches a field on every record, rule 12 cited without a reason.
    /// </summary>
    [Fact]
    public void NoField_WhenEveryStateIsReached()
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [new FixtureLine("Text_A")], [new FixtureChoice("Choice_A1", 1), new FixtureChoice("Choice_A2", 2)], 1),
            new(1, 1, [new FixtureLine("Text_B")]),
            new(2, 0xFF, [new FixtureLine("Text_C")], [new FixtureChoice("Choice_C1", 3), new FixtureChoice("Choice_C2", 3)]),
            new(3, 3, [new FixtureLine("Text_D")])
        ];
        var record = Record(OblivionPspTalkRules.April27Label, H24,
            new FixtureConversation("DyingMan", 0, states, DyingManStatus));

        Assert.False(record.Fields.ContainsKey("NotReached"));
        var rules = Field(record, "Rules").Split('\n');
        Assert.Equal(5, rules.Length);
        Assert.DoesNotContain(rules, static line => line.StartsWith("conversation rule 12 (", StringComparison.Ordinal));
    }

    // ----- fixtures and helpers -----

    /// <summary>States numbered 0, 1 and 2, start 0: State 0's line target and next as given, the others 255.</summary>
    private static FixtureConversation ThreeStates(byte lineTarget, byte next)
    {
        FixtureState[] states =
        [
            new(0, next, [new FixtureLine("Text_A", lineTarget)]),
            new(1, 0xFF, [new FixtureLine("Text_B")]),
            new(2, 0xFF, [new FixtureLine("Text_C")])
        ];
        return new FixtureConversation("Talk", 0, states);
    }

    /// <summary>States numbered 5, 6 and 7, start 5, a choice of target 1 on the first.</summary>
    private static FixtureConversation FiveSixSeven()
    {
        FixtureState[] states =
        [
            new(5, 0xFF, [new FixtureLine("Text_A")], [new FixtureChoice("Choice_A", 1)]),
            new(6, 0xFF, [new FixtureLine("Text_B")]),
            new(7, 0xFF, [new FixtureLine("Text_C")])
        ];
        return new FixtureConversation("Talk", 5, states);
    }

    /// <summary>States numbered 0, 1, 0 and 2, start 0, a choice of the given target on the first.</summary>
    private static FixtureConversation ZeroOneZeroTwo(byte target)
    {
        FixtureState[] states =
        [
            new(0, 0xFF, [new FixtureLine("Text_A")], [new FixtureChoice("Choice_A", target)]),
            new(1, 0xFF, [new FixtureLine("Text_B")]),
            new(0, 0xFF, [new FixtureLine("Text_C")]),
            new(2, 0xFF, [new FixtureLine("Text_D")])
        ];
        return new FixtureConversation("Talk", 0, states);
    }

    private static byte[] TwoLineDatabase()
    {
        return OblivionPspStringFixtures.Database((Fold("Text_A"), "Line A"), (Fold("Text_B"), "Line B"),
            (Fold("Choice_A"), "Choice A"));
    }

    /// <summary>The one record of a pack holding one conversation resource with one conversation.</summary>
    private static GenericEsmRecord Record(string? label, Tables tables, FixtureConversation conversation)
    {
        var member = Member(Wrapped(ConversationType, Build(tables, [conversation]).Payload));
        using var temp = WritePack(("Quests", member), (Us, TwoLineDatabase()));
        using var pack = OblivionPspPackSource.OpenFile(temp.Path);
        var token = TestContext.Current.CancellationToken;
        var scan = OblivionPspBlockResourceScan.Scan(pack, token);
        var strings = OblivionPspStringDatabases.Load(pack, token);
        var talk = OblivionPspTalkResources.Load(scan, strings, token);
        var fields = new OblivionPspMemberFields();
        return Assert.Single(OblivionPspTalkRecords.Build(talk, label, NoTaken, fields));
    }

    private static string Field(GenericEsmRecord record, string name)
    {
        Assert.True(record.Fields.ContainsKey(name), "The record " + record.EditorId + " has no field " + name + ".");
        return Assert.IsType<string>(record.Fields[name]);
    }

    /// <summary>The NotReached text names no internal reading, check, package or later version, and none of the words the records never say.</summary>
    private static void AssertProductText(GenericEsmRecord record)
    {
        var text = Field(record, "NotReached");
        foreach (var word in LaneWords)
        {
            Assert.DoesNotContain(word, text, StringComparison.Ordinal);
        }
    }

    /// <summary>The record's field names are a subsequence of the declared order, with NotReached right after StatesDetail.</summary>
    private static void AssertFieldOrder(GenericEsmRecord record)
    {
        var order = OblivionPspConversationRecords.FieldOrder;
        Assert.Equal(order.ToList().IndexOf("StatesDetail") + 1, order.ToList().IndexOf("NotReached"));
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
}
