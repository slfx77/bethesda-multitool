using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>What a topic of a Van Buren Dialogue view stands for (VB-SCRIPTS).</summary>
internal enum VanBurenTopicKind
{
    /// <summary>The start: the ways OnStartDialogue's link goes on. Listed first.</summary>
    Start,

    /// <summary>A node function: its lines. Listed in node number order.</summary>
    Node,

    /// <summary>A reply a node registers: the player's line, its button under every line of its node.</summary>
    Reply
}

/// <summary>
///     The Van Buren topic a Dialogue view topic stands for (<c>DialogTopicRecord.Classic</c>, VB-SCRIPTS): the start,
///     a node, or a reply. A reply is the player's chosen line (its text is RegisterReply's id, a <c>{c16711680}</c>
///     line on 1,474 of 1,676); what a click runs (its action) and where it leads (its link) are in its Details.
///     Public so the public record can hold it; its members are internal.
/// </summary>
public sealed class VanBurenDialogueTopic : ClassicDialogueTopic
{
    /// <summary>What the topic stands for.</summary>
    internal VanBurenTopicKind Kind { get; init; }

    /// <summary>The conversation the topic belongs to.</summary>
    internal VanBurenDialogueConversation Conversation { get; init; } = null!;

    /// <summary>A node topic's node; a reply topic's node, the one offering it; null for the start.</summary>
    internal VanBurenDialogueNode? Node { get; init; }

    /// <summary>A reply topic's reply; null for the other kinds.</summary>
    internal VanBurenDialogueReply? Reply { get; init; }

    /// <summary>A reply is the player's chosen line; the start and a node never draw a player line.</summary>
    internal override bool PlayerSpeaks => Kind == VanBurenTopicKind.Reply;

    /// <summary>The start's link functions, a node's function name; null for a reply.</summary>
    /// <returns>The detail, or null.</returns>
    internal override string? PickerDetail()
    {
        return Kind switch
        {
            VanBurenTopicKind.Start when Conversation.Dialogue.StartCalls.Count > 0 =>
                string.Join(", ", Conversation.Dialogue.StartCalls),
            VanBurenTopicKind.Node => Node?.Function,
            _ => null
        };
    }

    /// <inheritdoc />
    internal override List<DetailRow> StepDetails() => VanBurenDialogueWords.TopicRows(this);

    /// <summary>A reply's rows as a click reads it; a node offered as a way on, its own rows.</summary>
    /// <param name="source">The view row offering it (not read: a topic reads the same under every row).</param>
    /// <returns>The rows.</returns>
    internal override List<DetailRow> ChoiceDetails(ClassicDialogueLine? source) =>
        VanBurenDialogueWords.TopicRows(this);

    /// <summary>
    ///     A reply's conditions and where it leads when that is no single node; a node offered as a way on names its
    ///     function ("opens N5"), so its button never reads as the player's line.
    /// </summary>
    /// <param name="linked">The choice's topic (this one's node).</param>
    /// <param name="source">The row the button is under.</param>
    /// <param name="strings">The display catalog.</param>
    /// <returns>The words, or null.</returns>
    internal override string? ChoiceWords(TopicDialogueNode linked, InfoDialogueNode source, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return Kind switch
        {
            VanBurenTopicKind.Reply => VanBurenDialogueWords.ReplyWords(this, strings),
            VanBurenTopicKind.Node when Node is { } node =>
                strings.Format("Dialogue_VanBuren_Choice_Node", node.Function),
            _ => null
        };
    }
}
