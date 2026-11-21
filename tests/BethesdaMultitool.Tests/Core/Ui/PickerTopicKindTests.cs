using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>
///     The Dialogue picker's topic-type WORD (look 27's L2, HEAD's rule), pinned when R2-4 took the type's glyph off
///     the rows, so the glyph's removal cannot take the word with it: under a quest row every type but 0 is drawn by
///     its name, type 0 ("Topic") is only said, and under a speaker's kind row nothing (that row's name says it).
/// </summary>
public sealed class PickerTopicKindTests
{
    /// <summary>
    ///     Types 1 to 7 under a quest row draw their name ("Conversation", "Combat", ..., "Radio") and say nothing
    ///     more. Near miss: a rule that drew no word (the kind gone with its glyph), or one that drew "Topic" too.
    /// </summary>
    [Theory]
    [InlineData(1, "Conversation")]
    [InlineData(2, "Combat")]
    [InlineData(3, "Persuasion")]
    [InlineData(4, "Detection")]
    [InlineData(5, "Service")]
    [InlineData(6, "Miscellaneous")]
    [InlineData(7, "Radio")]
    public void Every_type_but_zero_draws_its_name_under_a_quest(int type, string name)
    {
        var topic = new DialogTopicRecord { FormId = 1, TopicType = (byte)type };

        var kind = PickerTopicKind.For(topic, underSpeaker: false);

        Assert.Equal(name, kind.Detail);
        Assert.Null(kind.Spoken);
    }

    /// <summary>
    ///     Type 0 draws nothing and is only said ("Topic", the row's accessible name keeps it). Near miss: "Topic"
    ///     drawn beside every plain topic (the room look 27's L2 gave back to the name).
    /// </summary>
    [Fact]
    public void Type_zero_is_only_said()
    {
        var kind = PickerTopicKind.For(new DialogTopicRecord { FormId = 1, TopicType = 0 }, underSpeaker: false);

        Assert.Null(kind.Detail);
        Assert.Equal("Topic", kind.Spoken);
    }

    /// <summary>
    ///     Under a speaker's kind row (browse by NPC) and for a row without a topic record nothing is drawn or said.
    ///     Near miss: "Combat" repeated under the speaker's "Combat" row.
    /// </summary>
    [Fact]
    public void Nothing_under_a_speaker_or_without_a_topic()
    {
        Assert.Equal(default(PickerTopicKind), PickerTopicKind.For(new DialogTopicRecord { TopicType = 2 }, true));
        Assert.Equal(default(PickerTopicKind), PickerTopicKind.For(new DialogTopicRecord { TopicType = 0 }, true));
        Assert.Equal(default(PickerTopicKind), PickerTopicKind.For(null, false));
    }
}
