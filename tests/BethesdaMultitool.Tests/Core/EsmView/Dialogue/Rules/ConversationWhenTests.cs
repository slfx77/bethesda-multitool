using BethesdaMultitool.Core.EsmView.Dialogue;
using Xunit;
using F = BethesdaMultitool.Tests.Core.EsmView.Dialogue.Rules.NewVegasAnswerFixtures;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue.Rules;

/// <summary>
///     NV-ANSWER (DIALOGUE-SYSTEM-RE DESIGN-WALK-R3 2.6): inside a conversation a response's When lines are judged in
///     the SAME state as the chooser (the speaker talked to, the clock not known, the gate of the group it is walked
///     in) and carry no mark; a reading list is unchanged. The duty NV-CHOOSE-CORE left to the showing package ("must
///     make the two agree"). On the base it fails to compile (Describe takes no conversation).
/// </summary>
public sealed class ConversationWhenTests
{
    /// <summary>
    ///     A clock line ("GameHour above 6"): the reading list decides it from the stored global (12: holds) and marks
    ///     the response; the conversation leaves it to play and draws no mark. Near miss: "holds" beside a walk line
    ///     that depends on play (the two disagreeing), or a mark inside the conversation.
    /// </summary>
    [Fact]
    public void A_clock_line_is_play_decides_inside_a_conversation()
    {
        var info = F.Info(0x10, [F.Make("GetGlobalValue", ">", 6, F.GameHour)]);
        var records = F.Records([info]);
        var (_, state) = F.Setup([info]);
        var words = F.Words(records);

        var reading = DialogueResponseWhen.Describe(info, words);
        var talking = DialogueResponseWhen.Describe(info, words, state, F.QuestHigh);

        Assert.Equal(ConditionTruth.True, ClockLine(reading).Truth);
        Assert.Equal(NewGameMark.Said, reading.Mark);
        Assert.Equal(ConditionTruth.Unknown, ClockLine(talking).Truth);
        Assert.Null(talking.Mark);
        Assert.Null(talking.MarkText);
    }

    /// <summary>
    ///     The gate inside a conversation is the quest of the group the response is walked in, not its own QSTI: a
    ///     response of the stopped quest walked in a running group passes its gate there. Near miss: today's gate (its
    ///     own quest, which does not run).
    /// </summary>
    [Fact]
    public void The_gate_is_the_walk_groups_quest_inside_a_conversation()
    {
        var info = F.Info(0x20, quest: F.StoppedQuest);
        var records = F.Records([info]);
        var (_, state) = F.Setup([info]);
        var words = F.Words(records);

        var reading = DialogueResponseWhen.Describe(info, words);
        var talking = DialogueResponseWhen.Describe(info, words, state, F.QuestHigh);

        Assert.Equal(ConditionTruth.False, reading.QuestBlock[0].Truth);
        Assert.Equal("Stopped Quest is running", reading.QuestBlock[0].Text);
        Assert.Equal(ConditionTruth.True, talking.QuestBlock[0].Truth);
        Assert.Equal("High Quest is running", talking.QuestBlock[0].Text);
    }

    /// <summary>The response's own last line: its gate line comes first, its own-speaker line is hidden.</summary>
    private static ConditionLine ClockLine(ResponseWhen when)
    {
        Assert.Equal(2, when.Lines.Count);
        return when.Lines[^1];
    }
}
