using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     The topic of a classic install's Dialogue view that a Dialogue view topic stands for
///     (<c>DialogTopicRecord.Classic</c>, BS-TALK-VIEW-2): a step, a start list, a choice. The seam's topic half (see
///     <see cref="ClassicDialogueLine" />): Fallout and Fallout 2 answer it with FalloutTopicDetail, Battlespire with
///     BattlespireTopicDetail, Fallout Tactics with TacticsTopicDetail (TAC-SPEECH). Public so the public record can
///     hold it; its members are internal.
/// </summary>
public abstract class ClassicDialogueTopic
{
    /// <summary>Only this assembly's views derive a topic.</summary>
    private protected ClassicDialogueTopic()
    {
    }

    /// <summary>
    ///     A listed topic's place among its quest node's topics, the picker's order after Priority
    ///     (DialogueQuestTopicIndex.InPickerOrder): a Fallout script's Start steps, then its nodes in procedure order,
    ///     then its Choice steps; a Battlespire talker's starts, then its steps in walk order; a Fallout Tactics
    ///     mission's briefing, then its speech nodes in stored order, then its world texts and its debrief texts. 0 for
    ///     a topic outside every list.
    /// </summary>
    internal int Order { get; init; }

    /// <summary>
    ///     The resource key of the end line of a step of this topic that holds no row (DialogueEmptyStepLine), or null
    ///     for the shared sentence: the November 1995 Daggerfall demo's guild topics, which its program answers with no
    ///     reply (DaggerfallDialogueView.Read).
    /// </summary>
    internal string? EmptyStepKey { get; init; }

    /// <summary>Whether the player says the topic's prompt when it is entered (DialogueStepRules.PlayerSpeaks).</summary>
    internal abstract bool PlayerSpeaks { get; }

    /// <summary>The picker row's detail beside the title, or null (PickerTopicKind).</summary>
    /// <returns>The detail, or null.</returns>
    internal abstract string? PickerDetail();

    /// <summary>The secondary text beside a readable title, or beside the Editor ID when the title is null.</summary>
    internal virtual string? PickerDetailBeside(string? title) => PickerDetail();

    /// <summary>The topic's rows shown as a step ("This step"; DialogueRecordDetailBuilder.BuildDialTopicDetailRows).</summary>
    /// <returns>The rows.</returns>
    internal abstract List<DetailRow> StepDetails();

    /// <summary>
    ///     The topic's rows as a choice under a row ("Reply: ..."; DialogueRecordDetailBuilder.BuildTopicDetailRows).
    /// </summary>
    /// <param name="source">The view row offering it, or null.</param>
    /// <returns>The rows.</returns>
    internal abstract List<DetailRow> ChoiceDetails(ClassicDialogueLine? source);

    /// <summary>The words a choice button draws after its text, or null for none.</summary>
    /// <param name="linked">The choice's topic (this one's node).</param>
    /// <param name="source">The row the button is under.</param>
    /// <param name="strings">The display catalog.</param>
    /// <returns>The words, or null.</returns>
    internal abstract string? ChoiceWords(TopicDialogueNode linked, InfoDialogueNode source, IStringCatalog strings);

    /// <summary>
    ///     The words a choice button draws after its text (the App's reply buttons): the classic topic's own, or null
    ///     for a topic of any other game.
    /// </summary>
    /// <param name="linked">The choice's topic.</param>
    /// <param name="source">The row the button is under.</param>
    /// <param name="strings">The display catalog.</param>
    /// <returns>The words, or null.</returns>
    internal static string? ChoiceWordsOf(TopicDialogueNode linked, InfoDialogueNode source, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(linked);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(strings);
        return linked.Topic?.Classic?.ChoiceWords(linked, source, strings);
    }

    /// <summary>
    ///     The browse mode's first word for the shown game: "Table" for Arena (a quest node is one shop or informant
    ///     table, AR-HAGGLE-TALK), "Talker" for Battlespire (a quest node is one talker's conversation) and Redguard
    ///     (a quest node holds one talker's conversations, RG-CONVERSATIONS), "Mission" for Fallout Tactics (a quest
    ///     node is one mission's speech), "Conversation" for Van Buren (a quest node is one conversation script,
    ///     VB-SCRIPTS), else FalloutDialoguePane.BrowseWord's ("Script" for Fallout and Fallout 2, "Quest" for every
    ///     other game).
    /// </summary>
    /// <param name="game">The shown records' game.</param>
    /// <param name="strings">The display catalog.</param>
    /// <returns>The word.</returns>
    internal static string BrowseWord(BethesdaGame game, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        return game switch
        {
            BethesdaGame.Arena => strings.GetString("Dialogue_Arena_Browse_Table"),
            BethesdaGame.Battlespire => strings.GetString("Dialogue_Battlespire_Browse_Talker"),
            BethesdaGame.Redguard => strings.GetString("Dialogue_Redguard_Browse_Talker"),
            BethesdaGame.FalloutTactics => strings.GetString("Dialogue_Tactics_Browse_Mission"),
            BethesdaGame.VanBuren => strings.GetString("Dialogue_VanBuren_Browse_Conversation"),
            _ => FalloutDialoguePane.BrowseWord(game, strings)
        };
    }
}
