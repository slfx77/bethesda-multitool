using BethesdaMultitool.Core.EsmView.Dialogue.Rules;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue.Rules;

/// <summary>
///     NV-ORDER: <see cref="NewVegasWalkOrder" />, the order New Vegas walks a topic's responses (New Vegas rules 1
///     to 3 of DIALOGUE-SYSTEM-RE L1-NV/A-verify/VERIFY.md). Synthetic records only. Today the app shows every topic in
///     stored order (DialogueInfoOrder) and never reads INFC or INFX, so each test fails on today's code for the
///     reason it names (the members and the type do not exist); each also asserts against its near miss.
/// </summary>
public sealed class NewVegasWalkOrderTests
{
    private const uint Topic = 0x00100000;
    private const uint OtherTopic = 0x00100001;
    private const uint QuestA = 0x00200001;
    private const uint QuestB = 0x00200002;
    private const uint QuestC = 0x00200003;

    private static readonly int[] ZeroOneTwo = [0, 1, 2];
    private static readonly int[] ZeroToThree = [0, 1, 2, 3];
    private static readonly int[] RulesOneToThree = [1, 2, 3];

    /// <summary>
    ///     Rule 1: the priority is QUST DATA byte 1 UNSIGNED, highest first. Quest 100 comes first in QSTI order and
    ///     quest 200 second: 200 walks first. Near miss: the byte read as signed (200 is -56) walks 100 first. The
    ///     master cannot tell the two apart (436 QUST, the highest priority 100, none above 127), so the source is the
    ///     program: rule 1's sort part, read by both readers (VERIFY Q2-1 CONFIRMED: an unsigned byte load compared as
    ///     a signed word, a group without a quest at -1 so it sorts last). The code does the same: QuestRecord.Priority
    ///     is a byte widened to int, and a group without a quest is -1 (A_group_without_quest_counts_minus_one).
    /// </summary>
    [Fact]
    public void Priority_is_unsigned_so_200_walks_before_100()
    {
        var low = Info(0x10, QuestA);
        var high = Info(0x11, QuestB);
        var quests = Quests((QuestA, 100), (QuestB, 200));

        var walk = Walk(DialTopic([QuestA, QuestB]), [low, high], quests);

        Assert.Equal(new[] { high.FormId, low.FormId }, Ids(walk));
        // The near miss is a different order: a signed byte would put 200 (as -56) below 100.
        Assert.True((sbyte)quests[QuestB].Priority < (sbyte)quests[QuestA].Priority);
    }

    /// <summary>
    ///     Rule 1: equal priorities keep the DIAL's QSTI order (B before A here), then quests met only on an INFO, in
    ///     load order. Near misses: the INFOs' first-seen order (C, B, A), and a tie broken by FormID (A, B, C).
    /// </summary>
    [Fact]
    public void Equal_priorities_keep_the_QSTI_order_then_quests_met_only_on_INFOs()
    {
        var c = Info(0x20, QuestC);
        var b = Info(0x21, QuestB);
        var a = Info(0x22, QuestA);

        var walk = Walk(DialTopic([QuestB, QuestA]), [c, b, a], Quests((QuestA, 50), (QuestB, 50), (QuestC, 50)));

        Assert.Equal(new[] { b.FormId, a.FormId, c.FormId }, Ids(walk));
        Assert.Equal(ZeroOneTwo, walk.Entries.Select(entry => entry.Group));
    }

    /// <summary>
    ///     Rule 1: a group without quest counts -1, so it walks after a quest of priority 0 although its response is
    ///     stored first. Near miss: counted as 0, the stable sort would keep it first.
    /// </summary>
    [Fact]
    public void A_group_without_quest_counts_minus_one()
    {
        var none = Info(0x30, null);
        var zero = Info(0x31, QuestA);

        var walk = Walk(DialTopic([]), [none, zero], Quests((QuestA, 0)));

        Assert.Equal(new[] { zero.FormId, none.FormId }, Ids(walk));
        Assert.Null(walk.Entries[1].Quest);
    }

    /// <summary>
    ///     Rule 3: a linked response (an INFC of this DIAL, the INFO living in another topic) is inserted at its INFX
    ///     inside the group of the QSTI before it, and that GROUP's quest gates it (fix list S1), never its own QSTI.
    ///     Near misses: appended at the end; gated by its own quest B.
    /// </summary>
    [Fact]
    public void A_linked_response_goes_in_at_its_INFX_and_is_gated_by_its_group()
    {
        var a1 = Info(0x40, QuestA);
        var a2 = Info(0x41, QuestA);
        var linked = Info(0x42, QuestB, OtherTopic);
        var topic = DialTopic([QuestA], Link(QuestA, linked.FormId, 1));

        var walk = Walk(topic, [a1, a2], Quests((QuestA, 50), (QuestB, 90)), linked);

        Assert.Equal(new[] { a1.FormId, linked.FormId, a2.FormId }, Ids(walk));
        var entry = walk.Entries[1];
        Assert.Equal(1, entry.Index);
        Assert.Equal(QuestA, entry.Quest);
        Assert.Equal(OtherTopic, entry.LinkedFromTopic);
        Assert.Null(walk.Entries[0].LinkedFromTopic);
    }

    /// <summary>
    ///     Rule 3: an INFX that is negative, missing, or past the end puts the linked response last. Near miss: index
    ///     0 (or -1 taken as the front).
    /// </summary>
    [Theory]
    [InlineData(-1)]
    [InlineData(null)]
    [InlineData(3)]
    public void An_INFX_negative_missing_or_past_the_end_puts_the_response_last(int? index)
    {
        var a1 = Info(0x50, QuestA);
        var a2 = Info(0x51, QuestA);
        var linked = Info(0x52, QuestA, OtherTopic);

        var walk = Walk(DialTopic([QuestA], Link(QuestA, linked.FormId, index)), [a1, a2], Quests((QuestA, 50)),
            linked);

        Assert.Equal(new[] { a1.FormId, a2.FormId, linked.FormId }, Ids(walk));
    }

    /// <summary>
    ///     Rule 3: an INFC naming no loaded INFO, or an INFO already in the group, is dropped (no second row). Near
    ///     miss: four entries.
    /// </summary>
    [Fact]
    public void An_INFC_naming_no_INFO_or_one_already_in_the_group_is_dropped()
    {
        var a1 = Info(0x60, QuestA);
        var a2 = Info(0x61, QuestA);
        var topic = DialTopic([QuestA], Link(QuestA, 0x00DEAD00, 0), Link(QuestA, a2.FormId, 0));

        var walk = Walk(topic, [a1, a2], Quests((QuestA, 50)));

        Assert.Equal(new[] { a1.FormId, a2.FormId }, Ids(walk));
    }

    /// <summary>
    ///     An INFC before any QSTI has no group and is dropped (ours: all 18 such INFC of FalloutNV.esm name no INFO,
    ///     NV-ORDER/measure/out/census.txt). Near miss: walked in a group without quest.
    /// </summary>
    [Fact]
    public void An_INFC_before_any_QSTI_is_dropped()
    {
        var a1 = Info(0x68, QuestA);
        var linked = Info(0x69, QuestA, OtherTopic);

        var walk = Walk(DialTopic([QuestA], Link(null, linked.FormId, 0)), [a1], Quests((QuestA, 50)), linked);

        Assert.Equal(new[] { a1.FormId }, Ids(walk));
    }

    /// <summary>
    ///     VERIFY "New readings": a repeated INFC id moves the later index onto the earlier entry and drops the
    ///     duplicate. Links L (index 0), M (index 0), L again (index 2) over own [a, b]: L goes in at 2 first, then M
    ///     at 0. Near misses: L twice; or L at its first index 0, giving [M, L, a, b].
    /// </summary>
    [Fact]
    public void A_repeated_INFC_takes_the_later_index_on_the_earlier_entry()
    {
        var a = Info(0x70, QuestA);
        var b = Info(0x71, QuestA);
        var l = Info(0x72, QuestB, OtherTopic);
        var m = Info(0x73, QuestB, OtherTopic);
        var topic = DialTopic([QuestA], Link(QuestA, l.FormId, 0), Link(QuestA, m.FormId, 0),
            Link(QuestA, l.FormId, 2));

        var walk = Walk(topic, [a, b], Quests((QuestA, 50), (QuestB, 50)), l, m);

        Assert.Equal(new[] { m.FormId, a.FormId, b.FormId, l.FormId }, Ids(walk));
    }

    /// <summary>
    ///     One INFO linked into two groups is walked twice, as two entries told apart by Index and gated by each
    ///     group's quest (design A.2: an entry is identified by Index, never by FormID). Near miss: one entry.
    /// </summary>
    [Fact]
    public void One_INFO_linked_into_two_groups_is_two_entries()
    {
        var a = Info(0x80, QuestA);
        var b = Info(0x81, QuestB);
        var linked = Info(0x82, QuestC, OtherTopic);
        var topic = DialTopic([QuestA, QuestB], Link(QuestA, linked.FormId, 0), Link(QuestB, linked.FormId, 0));

        var walk = Walk(topic, [a, b], Quests((QuestA, 60), (QuestB, 50), (QuestC, 0)), linked);

        Assert.Equal(new[] { linked.FormId, a.FormId, linked.FormId, b.FormId }, Ids(walk));
        Assert.Equal(ZeroToThree, walk.Entries.Select(entry => entry.Index));
        Assert.Equal(QuestA, walk.Entries[0].Quest);
        Assert.Equal(QuestB, walk.Entries[2].Quest);
    }

    /// <summary>
    ///     Rule 2, console: a response is placed by its PNAM: 0 at the front, a named response of the group after it.
    ///     Stored x (no PNAM), y (PNAM 0), z (PNAM x): y, x, z. Near miss: the stored order x, y, z.
    /// </summary>
    [Fact]
    public void A_console_PNAM_places_a_response_after_the_one_it_names()
    {
        var x = Info(0x90, QuestA);
        var y = Info(0x91, QuestA) with { PreviousInfo = 0 };
        var z = Info(0x92, QuestA) with { PreviousInfo = 0x90 };

        var walk = Walk(DialTopic([QuestA]), [x, y, z], Quests((QuestA, 50)));

        Assert.Equal(new[] { y.FormId, x.FormId, z.FormId }, Ids(walk));
    }

    /// <summary>
    ///     A group whose quest is not loaded has no known priority: no walk is laid out (null), so the caller keeps the
    ///     stored order (a DLC opened without its master). Near miss: the quest taken as priority 0.
    /// </summary>
    [Fact]
    public void A_group_whose_quest_is_not_loaded_gives_no_walk()
    {
        var order = NewVegasWalkOrder.For(BethesdaGame.FalloutNewVegas, DialTopic([QuestA, QuestB]),
            [Info(0xA0, QuestA)], Quests((QuestA, 50)),
            new Dictionary<uint, DialogueRecord>());

        Assert.Null(order);
    }

    /// <summary>
    ///     These are New Vegas's rules: Fallout 3 (whose DIALs also store QuestOrder and InfoLinks, as data) and every
    ///     other game get no walk (fix list N5). Near miss: New Vegas's order laid on Fallout 3's records.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Skyrim)]
    internal void Only_New_Vegas_is_walked(BethesdaGame game)
    {
        var a = Info(0xC0, QuestA);
        var b = Info(0xC1, QuestB);
        var quests = Quests((QuestA, 10), (QuestB, 20));
        var infos = new Dictionary<uint, DialogueRecord> { [a.FormId] = a, [b.FormId] = b };

        Assert.Null(NewVegasWalkOrder.For(game, DialTopic([QuestA, QuestB]), [a, b], quests, infos));
        Assert.NotNull(NewVegasWalkOrder.For(BethesdaGame.FalloutNewVegas, DialTopic([QuestA, QuestB]), [a, b], quests,
            infos));
    }

    /// <summary>The walk names the rules that laid it out: New Vegas rules 1, 2 and 3. Near miss: none.</summary>
    [Fact]
    public void The_walk_names_New_Vegas_rules_1_to_3()
    {
        var walk = Walk(DialTopic([QuestA]), [Info(0xB0, QuestA)], Quests((QuestA, 50)));

        Assert.Equal(RulesOneToThree, walk.Rules.Select(rule => rule.Number));
        Assert.Equal(Topic, walk.TopicFormId);
    }

    internal static WalkOrder Walk(DialogTopicRecord topic, List<DialogueRecord> stored,
        Dictionary<uint, QuestRecord> quests, params DialogueRecord[] elsewhere)
    {
        var infos = stored.Concat(elsewhere).ToDictionary(info => info.FormId);
        var order = NewVegasWalkOrder.For(BethesdaGame.FalloutNewVegas, topic, stored, quests, infos);
        Assert.NotNull(order);
        return order;
    }

    internal static List<uint> Ids(WalkOrder walk) => walk.Entries.Select(entry => entry.Info.FormId).ToList();

    internal static DialogueRecord Info(uint formId, uint? quest, uint topic = Topic) =>
        new() { FormId = formId, TopicFormId = topic, QuestFormId = quest };

    internal static DialogTopicRecord DialTopic(List<uint> questOrder, params DialogueInfoLink[] links) =>
        new() { FormId = Topic, EditorId = "SyntheticTopic", QuestOrder = questOrder, InfoLinks = [.. links] };

    internal static DialogueInfoLink Link(uint? quest, uint info, int? index) =>
        new() { QuestFormId = quest, InfoFormId = info, Index = index };

    internal static Dictionary<uint, QuestRecord> Quests(params (uint FormId, byte Priority)[] quests) =>
        quests.ToDictionary(quest => quest.FormId,
            quest => new QuestRecord { FormId = quest.FormId, Priority = quest.Priority });
}
