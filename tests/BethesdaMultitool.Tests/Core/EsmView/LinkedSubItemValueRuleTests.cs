using BethesdaMultitool.Core.EsmView;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

/// <summary>
///     The rules for a linked row's value and label. Each ShowsValue case is shaped like a record-panel producer's row
///     (Name, Value, LinkedFormId) as the panel receives it; the producer is named on each. LabelIsLink covers the
///     Dialogue tab's detail rows.
/// </summary>
public sealed class LinkedSubItemValueRuleTests
{
    /// <summary>
    ///     Values the link does not say: a Morrowind inventory count (Tes3ActorView, Caius Cosades), a Morrowind body
    ///     part id (Tes3ItemViews, the netch leather boots) and a faction rank (BuildNpc). Fails the panel's old
    ///     behavior (never a value) and any rule that hides a value.
    /// </summary>
    [Fact]
    public void Values_the_link_does_not_say_are_shown()
    {
        Assert.True(LinkedSubItemValueRule.ShowsValue("Common Belt (common_belt_01)", "1", 0x00012345));
        Assert.True(LinkedSubItemValueRule.ShowsValue("Left Foot (male)", "a_netch_m_boot_f", 0x00012346));
        Assert.True(LinkedSubItemValueRule.ShowsValue("NCR", "Rank 0", 0x00012347));
    }

    /// <summary>
    ///     A DIAL's INFO Records row (BuildTopicInfoSection): the link text is the INFO's own FormID, the value its
    ///     response (New Vegas "Firing weapons.", INFO 0x00070863). Fails a rule that hides a value whenever the link
    ///     text is the linked id.
    /// </summary>
    [Fact]
    public void A_response_beside_its_INFO_id_is_shown()
    {
        Assert.True(LinkedSubItemValueRule.ShowsValue("0x00070863", "Gary!", 0x00070863));
    }

    /// <summary>
    ///     RecordDetailHelpers.ListLinkItem (Head Parts, AI Packages, Spells, Related NPCs, Linked Cells) and the FACT
    ///     Members rows: a resolved name as the link, the linked record's own FormID as the value. The link opens that
    ///     record, so the value is hidden, as before. The first case fails the rule first staged (any value unequal to
    ///     the link text); the second, lower case, fails a case-sensitive comparison.
    /// </summary>
    [Fact]
    public void The_link_targets_own_id_is_not_shown()
    {
        Assert.False(LinkedSubItemValueRule.ShowsValue("Named Record", "0x0001ABCD", 0x0001ABCD));
        Assert.False(LinkedSubItemValueRule.ShowsValue("Named Record", "0x0001abcd", 0x0001ABCD));
    }

    /// <summary>
    ///     A decoded FormID leaf (DecodedTreePropertyAdapter) or a save field's reference child
    ///     (SaveBrowserTreeBuilder) whose name did not resolve: the field label as the link, the bare linked id as the
    ///     value. Hidden, as before. Fails a rule that compares the value with the link text only.
    /// </summary>
    [Fact]
    public void An_unresolved_field_value_that_is_the_id_is_not_shown()
    {
        Assert.False(LinkedSubItemValueRule.ShowsValue("Item [0]", "0x0001ABCD", 0x0001ABCD));
    }

    /// <summary>
    ///     The same rows when the name resolved: "Name (0x........)" beside the field label. Fails a rule that hides
    ///     a value containing the linked id.
    /// </summary>
    [Fact]
    public void A_name_with_the_id_beside_a_field_label_is_shown()
    {
        Assert.True(LinkedSubItemValueRule.ShowsValue("Item", "Iron Sword (0x0001ABCD)", 0x0001ABCD));
    }

    /// <summary>
    ///     A save's Visited Worldspaces row: the link "Name (0x........)", the value "Visited". Fails a rule that
    ///     hides a value whenever the link text holds the linked id.
    /// </summary>
    [Fact]
    public void A_value_beside_a_link_holding_the_id_is_shown()
    {
        Assert.True(LinkedSubItemValueRule.ShowsValue("Iron Sword (0x0001ABCD)", "Visited", 0x0001ABCD));
    }

    /// <summary>
    ///     A bare FormID that is NOT the link's target (synthetic). Fails a rule that hides every bare hex value.
    /// </summary>
    [Fact]
    public void Another_records_id_is_shown()
    {
        Assert.True(LinkedSubItemValueRule.ShowsValue("Named Record", "0x00000002", 0x00000001));
    }

    /// <summary>
    ///     A ListLinkItem whose name did not resolve: the label falls back to the same "0x........" as the value. Not
    ///     drawn twice. The second case (another case, padded, and another record's id so that only the comparison
    ///     with the link text can hide it) fails an exact ordinal comparison and a comparison without Trim.
    /// </summary>
    [Fact]
    public void A_value_repeating_the_link_is_not_shown()
    {
        Assert.False(LinkedSubItemValueRule.ShowsValue("0x0001ABCD", "0x0001ABCD", 0x0001ABCD));
        Assert.False(LinkedSubItemValueRule.ShowsValue("0x0002abcd", " 0x0002ABCD ", 0x00000001));
    }

    /// <summary>
    ///     A Morrowind inventory row (Tes3ViewEntries.ListTarget: "name (id)" and the count) whose id ends in "_1"
    ///     with a count of 1 (synthetic, shaped like that producer). The count is a word of the link text but not
    ///     said by it. Fails a whole-word containment rule.
    /// </summary>
    [Fact]
    public void A_word_of_the_link_text_is_still_shown()
    {
        Assert.True(LinkedSubItemValueRule.ShowsValue("Ring (ring_1)", "1", 0x00012348));
    }

    /// <summary>
    ///     Morrowind INFO Keywords and found Added Topics and the actor's Spells carry an empty value: the link alone,
    ///     as before. White space is empty too. Fails a rule that shows every value unequal to the link (the first
    ///     case) and one that tests only IsNullOrEmpty (the second).
    /// </summary>
    [Fact]
    public void Empty_values_are_not_shown()
    {
        Assert.False(LinkedSubItemValueRule.ShowsValue("Balmora", "", 0x00012349));
        Assert.False(LinkedSubItemValueRule.ShowsValue("Balmora", "   ", 0x00012349));
        Assert.False(LinkedSubItemValueRule.ShowsValue("Balmora", null, 0x00012349));
    }

    /// <summary>A link without text still shows its value. Fails a rule that dereferences the link text.</summary>
    [Fact]
    public void A_missing_link_text_keeps_the_value()
    {
        Assert.True(LinkedSubItemValueRule.ShowsValue(null, "5", 0x0001234A));
    }

    /// <summary>
    ///     The Dialogue tab's detail rows (Tes3DialogueRecordViews.Flatten: Keywords, found Added Topics): a link and
    ///     an empty value draw the label as the link; white space counts as empty. Fails IsNullOrEmpty (the second
    ///     case) and a rule that ignores the value (the third).
    /// </summary>
    [Fact]
    public void A_linked_row_without_a_value_draws_its_label_as_the_link()
    {
        Assert.True(LinkedSubItemValueRule.LabelIsLink("", 0x0001ABCD));
        Assert.True(LinkedSubItemValueRule.LabelIsLink("   ", 0x0001ABCD));
        Assert.False(LinkedSubItemValueRule.LabelIsLink("Balmora (0x0001ABCD)", 0x0001ABCD));
    }

    /// <summary>
    ///     A row with no link (null or FormID 0) never draws its label as a link. Fails a rule that tests the value
    ///     only, and one that treats FormID 0 as a link.
    /// </summary>
    [Fact]
    public void A_row_without_a_link_never_draws_a_label_link()
    {
        Assert.False(LinkedSubItemValueRule.LabelIsLink("", null));
        Assert.False(LinkedSubItemValueRule.LabelIsLink(null, 0));
    }
}
