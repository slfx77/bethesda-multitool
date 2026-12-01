using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>What a topic of a Battlespire Dialogue view stands for (BS-TALK-VIEW-2).</summary>
internal enum BattlespireTopicKind
{
    /// <summary>The talker's start list: every way its conversation starts, in the game's order. Listed first.</summary>
    Start,

    /// <summary>A step the starts and GoTos reach, its NPC line its one row. Listed in walk order.</summary>
    Step,

    /// <summary>One reply line, the button of every step that offers it. Not listed.</summary>
    Reply
}

/// <summary>
///     The Battlespire topic a Dialogue view topic stands for (<c>DialogTopicRecord.Classic</c>, BS-TALK-VIEW-2): the
///     start list, a step, or a reply. A reply is the player's chosen line; what a click on it does (its checks, SET1,
///     action and GoTo) is in its Details, as GAME.EXE reads it. Public so the public record can hold it; its members
///     are internal.
/// </summary>
public sealed class BattlespireTopicDetail : ClassicDialogueTopic
{
    /// <summary>What the topic stands for.</summary>
    internal BattlespireTopicKind Kind { get; init; }

    /// <summary>The talker the topic belongs to.</summary>
    internal BattlespireDialogueTalker Talker { get; init; } = null!;

    /// <summary>A step topic's step; a reply's target when its GoTo names a Saycode (null for END and a random list).</summary>
    internal BattlespireTalkStep? Step { get; init; }

    /// <summary>A reply topic's reply; null for the other kinds.</summary>
    internal BattlespireTalkReply? Reply { get; init; }

    /// <summary>A reply is the player's chosen line; the start list and a step never draw a player line.</summary>
    internal override bool PlayerSpeaks => Kind == BattlespireTopicKind.Reply;

    /// <summary>The start list's talkcheck file, a step's Saycode (its code when no line holds it); null for a reply.</summary>
    /// <returns>The detail, or null.</returns>
    internal override string? PickerDetail()
    {
        return Kind switch
        {
            BattlespireTopicKind.Start => Talker.Conversation.CheckName,
            BattlespireTopicKind.Step when Step is { } step => step.Saycode.Length > 0 ? step.Saycode : step.Code,
            _ => null
        };
    }

    /// <inheritdoc />
    internal override List<DetailRow> StepDetails() => BattlespireDialogueDetails.Topic(this);

    /// <summary>A reply's rows as a click reads it (the step offering it reads the same reply); else its step rows.</summary>
    /// <param name="source">The view row offering it, or null (not read: a reply reads the same under every step).</param>
    /// <returns>The rows.</returns>
    internal override List<DetailRow> ChoiceDetails(ClassicDialogueLine? source)
    {
        return Kind == BattlespireTopicKind.Reply
            ? BattlespireDialogueDetails.Reply(this)
            : BattlespireDialogueDetails.Topic(this);
    }

    /// <inheritdoc />
    internal override string? ChoiceWords(TopicDialogueNode linked, InfoDialogueNode source, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return Kind == BattlespireTopicKind.Reply ? BattlespireDialoguePane.ReplyWords(this, strings) : null;
    }
}
