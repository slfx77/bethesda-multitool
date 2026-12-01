using BethesdaMultitool.Core.EsmView.Dialogue.Rules;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Presentation.Tes3;
using BethesdaMultitool.Core.Formats.Esm.Script.Conditions;
using Slfx77.Multitool.Core.Localization;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     When a response is said: its conditions as plain lines, one per condition group (ConditionGroups), and, for
///     Oblivion, Fallout 3 and New Vegas, a mark that says whether the response can be said at a new game: its quest
///     gate (the response's quest runs, and that quest's own conditions hold) and its own conditions, each an AND
///     group. The gate's lines come first. The mark never says which response the game picks: no game's order among
///     responses is applied. The rules judge only the speaker the data establishes (each game's
///     NewGameConditionRules.EstablishedSpeaker); a group that only says the speaker is the card's own speaker is
///     hidden when that established speaker is the header's, and still counts. Inside a conversation (NV-ANSWER) the
///     lines are judged in the conversation's state instead and carry no mark: the row's verdict stands for it.
/// </summary>
internal static class DialogueResponseWhen
{
    /// <summary>
    ///     The context of one load order (the rules and the state only for Oblivion, FO3 and FNV). The Dialogue tab
    ///     passes Morrowind's merged dialogue as <paramref name="tes3" />, so a Morrowind INFO describes what it
    ///     stores (Tes3ResponseWhen); the CLI passes nothing and its output is unchanged.
    /// </summary>
    /// <remarks>Oblivion's facts are read from the stored records: call it while the plugin is open.</remarks>
    internal static ResponseWhenContext CreateContext(RecordCollection records, FormIdResolver resolver,
        IStringCatalog strings, Tes3DialogueContext? tes3 = null)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(strings);
        var rules = NewGameConditionRules.For(records.Game);
        return new ResponseWhenContext(records.Game, resolver, ConditionDisplayContext.From(records, resolver),
            strings, rules is null ? null : NewGameState.For(records), rules,
            tes3 is null ? null : new Tes3WhenContext(tes3, strings));
    }

    /// <summary>
    ///     The lines and the mark of one INFO. A Morrowind INFO (Tes3 set) gets its stored filters and conditions as
    ///     lines without a state when the context carries Morrowind's merged dialogue (the Dialogue tab), else none. A
    ///     classic view row (Classic set: a Fallout or Fallout 2 row's guards, FalloutResponseWhen; a Battlespire row's
    ///     start condition or random range) gets its own lines, no state and no mark.
    ///     The mark's reason names the first group that is false, else the first group play decides, in the order
    ///     the lines show.
    /// </summary>
    internal static ResponseWhen Describe(DialogueRecord info, ResponseWhenContext context) =>
        Describe(info, context, null, null);

    /// <summary>
    ///     The lines of one INFO as <see cref="Describe(DialogueRecord, ResponseWhenContext)" /> gives them, or, with
    ///     a <paramref name="conversation" /> (NV-ANSWER, DIALOGUE-SYSTEM-RE DESIGN-WALK-R3 2.6), judged in the SAME
    ///     state as the chooser: the speaker talked to, the clock not known (the game's rules read for that state),
    ///     the gate of <paramref name="gate" />, the quest of the group the response is walked in (none: no gate
    ///     block), and no mark (the row's verdict stands for it). A reading list passes no conversation and is
    ///     unchanged.
    /// </summary>
    internal static ResponseWhen Describe(DialogueRecord info, ResponseWhenContext context,
        ConversationState? conversation, uint? gate)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(context);
        if (info.Classic is { } classic)
        {
            return classic.Conditions();
        }

        if (info.Tes3 is not null)
        {
            return context.Tes3 is { } tes3 ? Tes3ResponseWhen.Describe(info, tes3) : ResponseWhen.None;
        }

        var rules = context.Rules;
        var state = context.State;
        var judged = rules is not null && state is not null;
        var talking = judged && conversation is not null;
        uint? speaker = null;
        if (talking)
        {
            speaker = conversation!.Speaker;
        }
        else if (judged)
        {
            speaker = state!.Speaker ?? rules!.EstablishedSpeaker(info);
        }

        var lines = new List<ConditionLine>();
        var truths = new List<ConditionTruth>();
        ConditionLine? firstFalse = null;
        ConditionLine? firstUnknown = null;

        void Add(ConditionLine line, bool shown)
        {
            if (line.Truth is { } truth)
            {
                truths.Add(truth);
                if (truth == ConditionTruth.False)
                {
                    firstFalse ??= line;
                }
                else if (truth == ConditionTruth.Unknown)
                {
                    firstUnknown ??= line;
                }
            }

            if (shown)
            {
                lines.Add(line);
            }
        }

        var gateQuest = talking ? gate : rules?.ResponseQuest(info);
        if (judged && gateQuest is { } quest)
        {
            // The quest block: every line added here is shown, so its count is the block's.
            var running = rules!.QuestRuns(quest, state!) switch
            {
                true => ConditionTruth.True,
                false => ConditionTruth.False,
                null => ConditionTruth.Unknown
            };
            Add(new ConditionLine(ConditionPhrases.QuestRunning(quest, context), running), true);
            if (state!.Facts.QuestConditions.TryGetValue(quest, out var questConditions))
            {
                foreach (var line in GroupLines(questConditions, context, speaker, conversation))
                {
                    Add(line, true);
                }
            }
        }

        var questLineCount = lines.Count;
        var conditions = info.Conditions;
        foreach (var (start, count) in ConditionGroups.Split(conditions))
        {
            var members = conditions.GetRange(start, count);
            var line = GroupLine(members, context, speaker, conversation);
            var hidden = ConditionPhrases.IsOwnSpeaker(members, info.SpeakerFormId, context.Game) &&
                         (!judged || speaker == info.SpeakerFormId);
            Add(line, !hidden);
        }

        if (!judged)
        {
            return new ResponseWhen(lines, null, null, null, null, null);
        }

        if (talking)
        {
            // Inside a conversation the row's verdict ("How the game picks") stands for the mark.
            return new ResponseWhen(lines, null, null, null, null, null, questLineCount);
        }

        var s = context.Strings;
        var (mark, markKey, reason) = ConditionGroups.All(truths) switch
        {
            ConditionTruth.False => (NewGameMark.NotSaid, "Dialogue_NewGame_NotSaid",
                s.Format("Dialogue_NewGame_ReasonFalse", firstFalse!.Text)),
            ConditionTruth.Unknown => (NewGameMark.DependsOnPlay, "Dialogue_NewGame_Depends",
                s.Format("Dialogue_NewGame_ReasonUnknown", firstUnknown!.Text)),
            _ => (NewGameMark.Said, "Dialogue_NewGame_Said", s.GetString(truths.Count == 0
                ? "Dialogue_NewGame_ReasonNoConditions"
                : "Dialogue_NewGame_ReasonAllHold"))
        };
        return new ResponseWhen(lines, mark, s.GetString(markKey), reason,
            s.GetString("Dialogue_NewGame_Meaning"), s.GetString("Dialogue_NewGame_Assumption"), questLineCount);
    }

    private static IEnumerable<ConditionLine> GroupLines(IReadOnlyList<DialogueCondition> conditions,
        ResponseWhenContext context, uint? speaker, ConversationState? conversation)
    {
        foreach (var (start, count) in ConditionGroups.Split(conditions))
        {
            yield return GroupLine(conditions.Skip(start).Take(count).ToList(), context, speaker, conversation);
        }
    }

    /// <summary>
    ///     One group as a line; its truth only when the game has rules (OR of the members). An OR group keeps its
    ///     member count and its first stored member's phrase, the words of its short form (ConditionShortForm).
    /// </summary>
    private static ConditionLine GroupLine(IReadOnlyList<DialogueCondition> members, ResponseWhenContext context,
        uint? speaker, ConversationState? conversation)
    {
        ConditionTruth? truth = context.Rules is { } rules && context.State is { } state
            ? ConditionGroups.Any(members.Select(condition =>
                rules.Evaluate(condition, state, speaker, conversation).Outcome.Truth))
            : null;
        return new ConditionLine(ConditionPhrases.Group(members, context), truth)
        {
            Alternatives = members.Count,
            ShortParts = members.Count >= 2 ? ConditionPhrases.Group([members[0]], context) : null
        };
    }
}
