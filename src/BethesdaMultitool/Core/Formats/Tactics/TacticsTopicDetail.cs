using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.Formats.Tactics;

/// <summary>What a topic of a Fallout Tactics Dialogue view stands for (TAC-SPEECH).</summary>
internal enum TacticsTopicKind
{
    /// <summary>The mission's briefing. Listed first when the mission has one.</summary>
    Briefing,

    /// <summary>A speech node, its rows the lines the game picks one of. Listed in stored order.</summary>
    Node,

    /// <summary>The mission's <c>Display World Text</c> texts, in trigger order. Listed after the nodes.</summary>
    WorldTexts,

    /// <summary>The mission's debrief texts, in trigger order. Listed last.</summary>
    Debrief
}

/// <summary>
///     The Fallout Tactics topic a Dialogue view topic stands for (<c>DialogTopicRecord.Classic</c>, TAC-SPEECH): the
///     briefing, a speech node, the world texts or the debrief texts. The player never speaks and never chooses: no
///     topic is a reply. How a node is reached (a unit's Click or Random Speech, a trigger's Force Speech, a trigger's
///     Set Click or Set Random Speech after its Speech Occured events) is in its Details, as data. Public so the public
///     record can hold it; its members are internal.
/// </summary>
public sealed class TacticsTopicDetail : ClassicDialogueTopic
{
    /// <summary>What the topic stands for.</summary>
    internal TacticsTopicKind Kind { get; init; }

    /// <summary>The mission the topic belongs to.</summary>
    internal TacticsDialogueMission Mission { get; init; } = null!;

    /// <summary>A node topic's node; null for the other kinds.</summary>
    internal TacticsSpeechPlay? Play { get; init; }

    /// <summary>
    ///     Never: no Tactics conversation draws a player line (the speech window offers DONE and services only).
    /// </summary>
    internal override bool PlayerSpeaks => false;

    /// <summary>A node's mode ("Windowed", "Floating"); the briefing's key; nothing for the text lists.</summary>
    /// <returns>The detail, or null.</returns>
    internal override string? PickerDetail()
    {
        return Kind switch
        {
            TacticsTopicKind.Node when Play is { } play => TacticsDialoguePane.ModeWord(play.Node, Mission.Strings),
            TacticsTopicKind.Briefing => Mission.Speech.Briefing?.Key,
            _ => null
        };
    }

    /// <inheritdoc />
    internal override string? PickerDetailBeside(string? title)
    {
        var detail = PickerDetail();
        return title is not null && detail is not null && Play is { Node.Name.Length: > 0 } play && title != play.Node.Name
            ? Mission.Strings.Format("Tree_Detail_Join", play.Node.Name, detail)
            : detail;
    }

    /// <inheritdoc />
    internal override List<DetailRow> StepDetails() => TacticsDialogueDetails.Topic(this);

    /// <summary>The topic's own rows: no Tactics topic is offered as a choice.</summary>
    /// <param name="source">Not read.</param>
    /// <returns>The rows.</returns>
    internal override List<DetailRow> ChoiceDetails(ClassicDialogueLine? source) => TacticsDialogueDetails.Topic(this);

    /// <summary>None: no Tactics topic is a choice button.</summary>
    /// <param name="linked">Not read.</param>
    /// <param name="source">Not read.</param>
    /// <param name="strings">Not read.</param>
    /// <returns>Null.</returns>
    internal override string? ChoiceWords(TopicDialogueNode linked, InfoDialogueNode source, IStringCatalog strings) =>
        null;
}
