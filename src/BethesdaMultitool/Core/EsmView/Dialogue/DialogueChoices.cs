using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     What the Choices rows read: the loaded game (the flags a response stores), whether editor IDs show, and the
///     display strings.
/// </summary>
/// <param name="Game">The loaded game, which says where a response's flags are stored (StoredInfoFlags).</param>
/// <param name="ShowEditorIds">Whether the tab's Show Editor ID is on: a choice is named by its editor ID.</param>
/// <param name="Strings">The display strings.</param>
internal sealed record DialogueChoiceInputs(BethesdaGame Game, bool ShowEditorIds, IStringCatalog Strings);

/// <summary>
///     One choice the player can pick: the topic it opens, the response that offers it, and what its row shows in
///     display order (the challenge outcome, the speech check, the text, a classic choice's words). Its accessible name
///     (ToString, the name a list row takes from its item) is the words it shows, in the order it shows them.
/// </summary>
/// <param name="Target">The topic the choice opens.</param>
/// <param name="Source">The response that offers it: the shown row, or one of its follow-ups.</param>
/// <param name="Text">
///     The row's text and the prompt of the step it opens: the prompt (DialogueViewerHelper.ResolvePromptText) with the
///     challenge outcome taken off, or the topic's editor ID under Show Editor ID.
/// </param>
/// <param name="Outcome">The challenge outcome the prompt began with ("SUCCEEDED", "FAILED"), or null.</param>
/// <param name="SpeechDifficulty">
///     The difficulty name of the target's first response that stores the speech check flag, or null.
/// </param>
/// <param name="Speech">The speech check's words ("Dialogue_Flag_Speech" with the difficulty), or null.</param>
/// <param name="Words">A classic choice's words after its text (ClassicDialogueTopic.ChoiceWordsOf), or null.</param>
internal sealed record DialogueChoice(
    TopicDialogueNode Target,
    InfoDialogueNode Source,
    string Text,
    string? Outcome,
    string? SpeechDifficulty,
    string? Speech,
    string? Words)
{
    /// <summary>The words the row shows, in display order (the row's UI Automation name).</summary>
    public override string ToString() => RowAccessibleName.Columns(Outcome, Speech, Text, Words);
}

/// <summary>
///     What the Choices region shows for a step: its choices in the game's order, and the end text of a response that
///     offers none (none of either: the region collapses).
/// </summary>
/// <param name="Choices">The choices, in the order the response stores them.</param>
/// <param name="EndText">The end text of a response that offers no choice, or null.</param>
internal sealed record DialogueChoiceList(IReadOnlyList<DialogueChoice> Choices, string? EndText)
{
    /// <summary>No choice and no end text: the region collapses.</summary>
    internal static DialogueChoiceList Empty { get; } = new([], null);

    /// <summary>Whether there is neither a choice nor an end text (the region collapses).</summary>
    internal bool IsEmpty => Choices.Count == 0 && EndText is null;
}

/// <summary>
///     The Choices region's rules: what a response offers as its game stores it, and the row to focus
///     (CHOICES-STEPPER, M1 and M2). Every game with reply data holds it in InfoDialogueNode.ChoiceTopics: the
///     DialogueTreeBuilder for the plugin games from Oblivion on, the Morrowind builder for its Choice answers, and
///     each classic view for its own. Nothing is sorted, nothing is added from another response, and no mark the
///     game's menus do not read (visited, no INFO, ends the conversation) is drawn on a choice.
/// </summary>
internal static class DialogueChoices
{
    /// <summary>
    ///     The topics <paramref name="row" /> offers, in stored order (M1): its ChoiceTopics, then its follow-ups' (in
    ///     the order DialogueViewerHelper.EnumerateInfoAndFollowUps gives them), each topic once with the first
    ///     response that offers it. None for a Goodbye response. On a game other than Morrowind, a topic a plugin
    ///     response's LinkToTopics (TCLT) does not name is left out: the DialogueTreeBuilder inferred it from another
    ///     response's TCLF (ReverseLinkFromTclf), and New Vegas builds its choices from the link-to list only and uses
    ///     TCLF to filter responses (DIALOGUE-SYSTEM-RE L1-NV, READ.md Q8 and VERIFY.md rule 7). A Morrowind Choice
    ///     answer and a classic view's row store no TCLT and keep every topic. A link to the row's own topic is kept
    ///     (no read rule drops one), and the order is the stored one (New Vegas: "its choices, unsorted"; Skyrim:
    ///     stored order).
    /// </summary>
    /// <param name="row">The response.</param>
    /// <param name="game">The loaded game.</param>
    /// <returns>The topics with the response that offers each, in stored order.</returns>
    internal static IReadOnlyList<(TopicDialogueNode Target, InfoDialogueNode Source)> Replies(InfoDialogueNode row,
        BethesdaGame game)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (StoredInfoFlags.For(row.Info, game).IsGoodbye)
        {
            return [];
        }

        var seen = new HashSet<uint>();
        var replies = new List<(TopicDialogueNode Target, InfoDialogueNode Source)>();
        foreach (var node in DialogueViewerHelper.EnumerateInfoAndFollowUps([row]))
        {
            var storedLinksOnly = node.Info.Classic is null && game != BethesdaGame.Morrowind;
            foreach (var topic in node.ChoiceTopics)
            {
                if (storedLinksOnly && !node.Info.LinkToTopics.Contains(topic.TopicFormId))
                {
                    continue;
                }

                if (seen.Add(topic.TopicFormId))
                {
                    replies.Add((topic, node));
                }
            }
        }

        return replies;
    }

    /// <summary>
    ///     The region for the shown rows (M2): the replies of the opened row, else of the only row; several rows and
    ///     none opened give nothing (no game lists a union of its responses' replies). A row without replies shows its
    ///     end text: a classic view row's own end line (ClassicDialogueLine.EndLine), "Ends the conversation" for a
    ///     Goodbye response, else nothing, and the region collapses. A choice is named as a reply button names it
    ///     (DialogueConversationBuilder.CreatePlayerChoiceButton, DialogueFooterList's unlocked rows).
    /// </summary>
    /// <param name="rows">The responses shown under the step's filters.</param>
    /// <param name="opened">The opened (selected) response, or null.</param>
    /// <param name="inputs">What the rows read.</param>
    /// <returns>The choices and end text, or <see cref="DialogueChoiceList.Empty" />.</returns>
    internal static DialogueChoiceList For(IReadOnlyList<InfoDialogueNode> rows, InfoDialogueNode? opened,
        DialogueChoiceInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(inputs);
        var row = opened;
        if (row is null && rows.Count == 1)
        {
            row = rows[0];
        }

        if (row is null)
        {
            return DialogueChoiceList.Empty;
        }

        var replies = Replies(row, inputs.Game);
        if (replies.Count > 0)
        {
            return new DialogueChoiceList([.. replies.Select(reply => Choice(reply.Target, reply.Source, inputs))],
                null);
        }

        return EndText(row, inputs) is { } end ? new DialogueChoiceList([], end) : DialogueChoiceList.Empty;
    }

    /// <summary>The row to focus: the choice that opens taken, else the first; -1 when there is none.</summary>
    /// <param name="choices">The region's choices.</param>
    /// <param name="taken">The topic of the choice taken from the stop shown (DialogueTrail.Taken), or null.</param>
    /// <returns>The index of the row to focus, or -1.</returns>
    internal static int FocusRow(IReadOnlyList<DialogueChoice> choices, uint? taken)
    {
        ArgumentNullException.ThrowIfNull(choices);
        if (choices.Count == 0)
        {
            return -1;
        }

        if (taken is { } topic)
        {
            for (var index = 0; index < choices.Count; index++)
            {
                if (choices[index].Target.TopicFormId == topic)
                {
                    return index;
                }
            }
        }

        return 0;
    }

    /// <summary>
    ///     One choice, made as a reply button makes it: its text (the prompt, or the editor ID under Show Editor ID),
    ///     the challenge outcome taken off the text, the difficulty of the target's first speech check response and
    ///     its words, and a classic choice's words.
    /// </summary>
    private static DialogueChoice Choice(TopicDialogueNode target, InfoDialogueNode source,
        DialogueChoiceInputs inputs)
    {
        var text = inputs.ShowEditorIds
            ? DialogueViewerHelper.ResolveEditorIdDisplay(target)
            : DialogueViewerHelper.ResolvePromptText(source, target);
        var outcome = DialogueMetadataBuilder.DetectChallengeOutcome(ref text);
        var difficulty = target.InfoChain
            .Find(node => StoredInfoFlags.For(node.Info, inputs.Game).IsSpeechChallenge)?.Info.DifficultyName;
        var speech = difficulty is null ? null : inputs.Strings.Format("Dialogue_Flag_Speech", difficulty);
        var words = ClassicDialogueTopic.ChoiceWordsOf(target, source, inputs.Strings);
        return new DialogueChoice(target, source, text, outcome, difficulty, speech, words);
    }

    /// <summary>
    ///     The end text of a row that offers no choice: a classic view row's own end line (null where its line says it
    ///     itself), else "Ends the conversation" for a Goodbye response, else null. A classic row's null is kept, with
    ///     no Goodbye text after it (ClassicDialogueLine.EndLine: null when the row says it itself), as the opened
    ///     row's end line was drawn before CHOICES-STEPPER.
    /// </summary>
    private static string? EndText(InfoDialogueNode row, DialogueChoiceInputs inputs)
    {
        if (row.Info.Classic is { } classic)
        {
            return classic.EndLine(inputs.Strings);
        }

        return StoredInfoFlags.For(row.Info, inputs.Game).IsGoodbye
            ? inputs.Strings.GetString("Dialogue_End_Goodbye")
            : null;
    }
}
