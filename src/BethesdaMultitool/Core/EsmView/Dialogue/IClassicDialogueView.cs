using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     A classic install's conversations as the Dialogue tab shows them (BS-TALK-VIEW-2): a projection onto the tab's own
///     tree, its rows and topics holding <see cref="ClassicDialogueLine" /> and <see cref="ClassicDialogueTopic" />,
///     every id a view id (0xFF000000 up), no record made. FalloutDialogueView (Fallout, Fallout 2),
///     BattlespireDialogueView, TacticsDialogueView (Fallout Tactics, TAC-SPEECH), DaggerfallDialogueView,
///     VanBurenDialogueView (VB-SCRIPTS), ArenaDialogueView (AR-HAGGLE-TALK) and RedguardDialogueView
///     (RG-CONVERSATIONS) implement it; the tab keeps one (AnalysisSessionState.DialogueClassic) and asks it nothing
///     else.
/// </summary>
internal interface IClassicDialogueView
{
    /// <summary>The tree the tab reads: one quest node per script or talker, its listed topics in their order.</summary>
    DialogueTreeResult Tree { get; }

    /// <summary>The names of the view ids (quest nodes and speakers), editor ids and display names.</summary>
    FormIdResolver Names { get; }

    /// <summary>The second text of a speaker's picker row, or null.</summary>
    /// <param name="speakerFormId">A speaker's view id.</param>
    /// <returns>The text, or null.</returns>
    string? SpeakerDetail(uint speakerFormId);

    /// <summary>Adds the topics outside every list (and their own rows) to the tab's dialogue index; an id held is kept.</summary>
    /// <param name="index">The index of topic and row ids to their topics.</param>
    void AddTo(Dictionary<uint, TopicDialogueNode> index);
}
