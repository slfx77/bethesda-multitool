using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     How a step was entered (the four entry points; Back and Forward restore a step, they do not enter one).
/// </summary>
internal enum DialogueStepEntry
{
    /// <summary>A click in the topic picker, the speaker node's GREETING path included.</summary>
    Picker,

    /// <summary>A record link (the Records tab, a condition line, a Dialogue Views sidecar).</summary>
    RecordLink,

    /// <summary>A reply button under a response (the player's choice, the parent topic's choices).</summary>
    Reply,

    /// <summary>
    ///     Another button that opens a topic: an unlocked topic, a topic-list (loop-back) choice, a Morrowind keyword
    ///     topic.
    /// </summary>
    TopicButton
}

/// <summary>
///     A place in the Dialogue tab a person can return to: the topic, the prompt the caller computed (as today), the
///     INFO it came from, the selected response, the filters and how it was entered. The navigation history holds it
///     for every step it records, so Back and Forward restore the player's line and the selection with the topic.
/// </summary>
/// <param name="TopicFormId">The topic's own FormID (a Morrowind Choice step's synthetic id included).</param>
/// <param name="Prompt">The text the entry point computed for the player's line (today's prompt), or null.</param>
/// <param name="PromptSourceInfoFormId">The INFO the prompt came from (the reply's INFO, else the first INFO).</param>
/// <param name="SelectedResponseFormId">The response selected in the step's list, or null.</param>
/// <param name="QuestFilter">The quest filter the step was entered with.</param>
/// <param name="SpeakerFilter">The speaker filter the step was entered with.</param>
/// <param name="Entry">How the step was entered.</param>
internal sealed record DialogueStep(
    uint TopicFormId,
    string? Prompt,
    uint? PromptSourceInfoFormId,
    uint? SelectedResponseFormId,
    uint? QuestFilter,
    uint? SpeakerFilter,
    DialogueStepEntry Entry)
{
    internal int SelectedPartOrdinal { get; init; }
    internal DialogueVoiceChoice? ChosenVoice { get; init; }
    internal uint? ChosenSpeakerFormId { get; init; }
}

/// <summary>The selected voice file in the opened source. Different archives may contain the same path.</summary>
internal sealed record DialogueVoiceChoice(string Plugin, string VoiceType, string Path, string Source)
{
    internal static DialogueVoiceChoice From(Core.Media.Audio.Dialogue.DialogueAudioCandidate candidate) =>
        new(candidate.Plugin, candidate.VoiceType, candidate.Audio.Path, candidate.Audio.Source);

    internal int? Find(IReadOnlyList<Core.Media.Audio.Dialogue.DialogueAudioCandidate> candidates)
    {
        int? found = null;
        for (var i = 0; i < candidates.Count; i++)
        {
            if (From(candidates[i]) != this) continue;
            if (found.HasValue) return null;
            found = i;
        }
        return found;
    }
}

internal static class DialogueParts
{
    /// <summary>The stored lookup number may repeat. An occurrence is selected by its zero-based ordinal.</summary>
    internal static byte StoredNumber(DialogueRecord info, int ordinal) =>
        ordinal < info.AudioSourceResponseNumbers.Count ? info.AudioSourceResponseNumbers[ordinal] : info.Responses[ordinal].ResponseNumber;
}

/// <summary>What the header draws for the player.</summary>
/// <param name="Text">The line.</param>
/// <param name="Authored">
///     Whether the text is the topic's authored player wording
///     (<see cref="DialogueViewerHelper.ResolvePlayerPromptText" /> gives the same text).
/// </param>
/// <param name="PlayerSpeaks">
///     <see cref="DialogueStepRules.PlayerSpeaks" /> for the topic: true for a kind the player picks, null where the
///     kind is not read. Skyrim's line is true: it exists only as authored wording.
/// </param>
internal sealed record PlayerLine(string Text, bool Authored, bool? PlayerSpeaks)
{
    /// <summary>
    ///     Whether the line is drawn as the player's words ("You:"): an authored prompt of a topic the player picks.
    ///     Otherwise it is drawn as the topic's label.
    /// </summary>
    internal bool SaidByPlayer => Authored && PlayerSpeaks == true;
}

/// <summary>A step's ids resolved in the loaded dialogue.</summary>
/// <param name="Topic">The step's topic, or null when it does not resolve.</param>
/// <param name="Source">The prompt's INFO, or null when the step names none or it no longer resolves.</param>
/// <param name="Selected">The selected response's node in the topic's chain, or null.</param>
/// <param name="Ready">False when there is no dialogue index yet (a repopulate is running): nothing is decided.</param>
internal sealed record DialogueStepResolution(
    TopicDialogueNode? Topic,
    DialogueRecord? Source,
    InfoDialogueNode? Selected,
    bool Ready = true)
{
    /// <summary>
    ///     Whether the step's topic is gone from the loaded dialogue (the index is there and the id is missing): a
    ///     source replaced since. An index not built yet is not stale (<see cref="Ready" />).
    /// </summary>
    internal bool IsStale => Ready && Topic is null;

    /// <summary>
    ///     The topic the source INFO belongs to (the step's own topic, else the one the index files it under): a
    ///     reply's source topic decides whether the reply is a line the player picks (<see
    ///     cref="DialogueStepRules.Draw" />).
    /// </summary>
    internal TopicDialogueNode? SourceTopic { get; init; }
}

/// <summary>
///     The rules of a Dialogue tab step: the step each entry point builds (with today's prompt), the player's line
///     drawn for it per game, and its resolution when Back or Forward restores it.
/// </summary>
internal static class DialogueStepRules
{
    /// <summary>
    ///     A click on a topic in the picker: the prompt is the topic's display text
    ///     (<see cref="DialogueViewerHelper.ResolveTopicDisplayText" />) and its source the topic's first INFO, as
    ///     today.
    /// </summary>
    internal static DialogueStep Picker(TopicDialogueNode topic, uint? questFilter, uint? speakerFilter)
    {
        ArgumentNullException.ThrowIfNull(topic);
        return new DialogueStep(topic.TopicFormId, DialogueViewerHelper.ResolveTopicDisplayText(topic),
            topic.InfoChain.FirstOrDefault()?.Info.FormId, null, questFilter, speakerFilter,
            DialogueStepEntry.Picker);
    }

    /// <summary>
    ///     A click on a speaker node in the picker, which opens the speaker's GREETING topic: the prompt is the first
    ///     filtered INFO's prompt text, else the topic's display text, and the source that INFO, as today.
    /// </summary>
    internal static DialogueStep SpeakerGreeting(TopicDialogueNode greeting, uint speakerFormId,
        IReadOnlyList<InfoDialogueNode> filteredChain)
    {
        ArgumentNullException.ThrowIfNull(greeting);
        ArgumentNullException.ThrowIfNull(filteredChain);
        var first = filteredChain.Count > 0 ? filteredChain[0].Info : null;
        return new DialogueStep(greeting.TopicFormId,
            first?.PromptText ?? DialogueViewerHelper.ResolveTopicDisplayText(greeting), first?.FormId, null, null,
            speakerFormId, DialogueStepEntry.Picker);
    }

    /// <summary>
    ///     A record link to <paramref name="linkedFormId" />, which the dialogue index resolved to
    ///     <paramref name="topic" />: as a picker click with the filters cleared; when the id is one of the topic's
    ///     INFOs, that response is the selected one.
    /// </summary>
    internal static DialogueStep RecordLink(TopicDialogueNode topic, uint linkedFormId)
    {
        ArgumentNullException.ThrowIfNull(topic);
        uint? selected = linkedFormId != topic.TopicFormId &&
                         topic.InfoChain.Exists(node => node.Info.FormId == linkedFormId)
            ? linkedFormId
            : null;
        return new DialogueStep(topic.TopicFormId, DialogueViewerHelper.ResolveTopicDisplayText(topic),
            topic.InfoChain.FirstOrDefault()?.Info.FormId, selected, null, null, DialogueStepEntry.RecordLink);
    }

    /// <summary>
    ///     A reply button: <paramref name="prompt" /> is the button's text (today
    ///     <see cref="DialogueViewerHelper.ResolvePromptText" />, or the editor ID in the editor ID display) and the
    ///     source the reply's INFO.
    /// </summary>
    internal static DialogueStep Reply(TopicDialogueNode linkedTopic, string? prompt, DialogueRecord source,
        uint? questFilter, uint? speakerFilter)
    {
        ArgumentNullException.ThrowIfNull(linkedTopic);
        ArgumentNullException.ThrowIfNull(source);
        return new DialogueStep(linkedTopic.TopicFormId, prompt, source.FormId, null, questFilter, speakerFilter,
            DialogueStepEntry.Reply);
    }

    /// <summary>
    ///     Another topic button (an unlocked topic, a topic-list or keyword choice): <paramref name="prompt" /> is the
    ///     button's text (the topic's display text, or its editor ID) and the source the target's first (filtered)
    ///     INFO.
    /// </summary>
    internal static DialogueStep TopicButton(TopicDialogueNode target, string? prompt, DialogueRecord? source,
        uint? questFilter, uint? speakerFilter)
    {
        ArgumentNullException.ThrowIfNull(target);
        return new DialogueStep(target.TopicFormId, prompt, source?.FormId, null, questFilter, speakerFilter,
            DialogueStepEntry.TopicButton);
    }

    /// <summary>
    ///     The player's line to draw, or null. Skyrim, every entry:
    ///     <see cref="DialogueViewerHelper.ResolvePlayerPromptText" /> (authored wording only), as today. Other games:
    ///     a step entered through a REPLY whose source response's topic is player-side (kind 0, or a greeting) is the
    ///     player's line whatever the target's kind, and a Morrowind Choice step always is; a reply from any other
    ///     source, and every other entry (the picker, a record link, a topic button, a speaker's greeting), follow the
    ///     kind table for the target (<see cref="PlayerSpeaks" />): no line where it says the player does not pick
    ///     the topic. Measured from the masters' reply links (the review's census: player-side sources lead only into
    ///     kinds 0 and 1; Combat, Detection and Radio replies come from topics of the same kind), not read from a
    ///     program. No line without a prompt; else the step's prompt, Authored when it equals
    ///     ResolvePlayerPromptText's result.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <param name="topic">The step's topic, resolved.</param>
    /// <param name="source">The prompt's INFO, resolved, or null.</param>
    /// <param name="visible">The responses shown under the step's filters.</param>
    /// <param name="game">The dialogue's game.</param>
    /// <param name="sourceTopic">
    ///     The source INFO's topic (<see cref="DialogueStepResolution.SourceTopic" />), or null.
    /// </param>
    internal static PlayerLine? Draw(DialogueStep step, TopicDialogueNode topic, DialogueRecord? source,
        IReadOnlyList<InfoDialogueNode> visible, BethesdaGame game, TopicDialogueNode? sourceTopic = null)
    {
        ArgumentNullException.ThrowIfNull(step);
        ArgumentNullException.ThrowIfNull(topic);
        var authored = DialogueViewerHelper.ResolvePlayerPromptText(topic, source, visible);
        if (game == BethesdaGame.Skyrim)
        {
            return authored is null ? null : new PlayerLine(authored, true, true);
        }

        var speaks = step.Entry == DialogueStepEntry.Reply && IsPlayerSide(sourceTopic, game)
            ? true
            : PlayerSpeaks(topic, game);
        if (speaks == false || string.IsNullOrEmpty(step.Prompt))
        {
            return null;
        }

        return new PlayerLine(step.Prompt, string.Equals(step.Prompt, authored, StringComparison.Ordinal), speaks);
    }

    /// <summary>
    ///     Whether the player says the topic's prompt, by the kind field each game's reader fills; null where it is
    ///     not read. Morrowind: a Choice step, else the DIAL type (a Regular Topic only). Oblivion, Fallout 3, New
    ///     Vegas: DATA byte 0 (0 Topic: yes; 2, 4, 5, 6, 7: no; 1 Conversation and 3 Persuasion not read; a GREETING
    ///     topic never). Skyrim: not by kind (Draw keeps its authored-wording rule). Fallout, Fallout 2, Battlespire,
    ///     Fallout Tactics, Daggerfall, Van Buren, Arena and Redguard: the view topic says it
    ///     (ClassicDialogueTopic.PlayerSpeaks): a Fallout option, a Battlespire reply and a Van Buren reply are the
    ///     player's chosen line; a step, a start list, a run-time candidate, a Van Buren node, every Tactics topic,
    ///     every Daggerfall quest step, every Arena shop or informant situation and every Redguard menu caption never
    ///     draw a player line (F12-DIALOGUE-GUI section 3, BS-TALK-VIEW-2, TAC-SPEECH, DF-QUEST-DIALOGUE-VIEW,
    ///     VB-SCRIPTS, AR-HAGGLE-TALK, RG-CONVERSATIONS). Fallout 4, Fallout 76, Starfield and the others: not read.
    /// </summary>
    internal static bool? PlayerSpeaks(TopicDialogueNode topic, BethesdaGame game)
    {
        ArgumentNullException.ThrowIfNull(topic);
        return game switch
        {
            BethesdaGame.Morrowind => Tes3PlayerSpeaks(topic),
            BethesdaGame.Oblivion or BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas =>
                Tes4PlayerSpeaks(topic.Topic),
            BethesdaGame.Fallout1 or BethesdaGame.Fallout2 or BethesdaGame.Battlespire
                or BethesdaGame.FalloutTactics or BethesdaGame.Daggerfall
                or BethesdaGame.VanBuren or BethesdaGame.Arena
                or BethesdaGame.Redguard => topic.Topic?.Classic?.PlayerSpeaks == true,
            _ => null
        };
    }

    /// <summary>
    ///     Repainting a selected response keeps its media. Moving to another response starts at its first part.
    /// </summary>
    internal static DialogueStep WithSelection(DialogueStep step, uint? response)
    {
        ArgumentNullException.ThrowIfNull(step);
        return step.SelectedResponseFormId == response ? step : step with
        {
            SelectedResponseFormId = response, SelectedPartOrdinal = 0, ChosenVoice = null, ChosenSpeakerFormId = null
        };
    }

    internal static DialogueStep WithPart(DialogueStep step, int ordinal)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ordinal);
        return step.SelectedPartOrdinal == ordinal ? step : step with
        {
            SelectedPartOrdinal = ordinal, ChosenVoice = null, ChosenSpeakerFormId = null
        };
    }

    internal static DialogueStep WithVoice(DialogueStep step, DialogueVoiceChoice? voice) =>
        step.ChosenVoice == voice ? step : step with { ChosenVoice = voice, ChosenSpeakerFormId = null };

    internal static DialogueStep WithSpeaker(DialogueStep step, uint? speaker) =>
        step.ChosenSpeakerFormId == speaker ? step : step with { ChosenSpeakerFormId = speaker };

    /// <summary>
    ///     Resolves the step. A <paramref name="known" /> topic (the node an entry point clicked or linked, or the
    ///     node a history entry carried while its dialogue tree is the loaded one) is used as it is: a memory dump's
    ///     synthetic "(Unlinked Responses)" topics all have id 0, so an id names one of them only. Else the topic id
    ///     is looked up in the dialogue index (topic and INFO FormIDs to their topic): stale when the index is there
    ///     and the id no longer resolves to a topic with that id; not ready when there is no index. A missing source
    ///     or selected id only drops that part.
    /// </summary>
    internal static DialogueStepResolution Resolve(DialogueStep step,
        IReadOnlyDictionary<uint, TopicDialogueNode>? topics, TopicDialogueNode? known = null)
    {
        ArgumentNullException.ThrowIfNull(step);
        TopicDialogueNode topic;
        if (known is not null && known.TopicFormId == step.TopicFormId)
        {
            topic = known;
        }
        else if (topics is null)
        {
            return new DialogueStepResolution(null, null, null, Ready: false);
        }
        else if (!topics.TryGetValue(step.TopicFormId, out var found) || found.TopicFormId != step.TopicFormId)
        {
            return new DialogueStepResolution(null, null, null);
        }
        else
        {
            topic = found;
        }

        var selected = step.SelectedResponseFormId is { } selectedId
            ? topic.InfoChain.Find(node => node.Info.FormId == selectedId)
            : null;
        var (source, sourceTopic) = FindSource(step.PromptSourceInfoFormId, topic, topics);
        return new DialogueStepResolution(topic, source, selected) { SourceTopic = sourceTopic };
    }

    /// <summary>
    ///     The INFO whose rows are the step's record ("This step" in Details, the footer's records of a topic with no
    ///     shown response), or null for the topic's own DIAL rows. The step's source counts when it is another
    ///     topic's INFO (a reply's prompting line) or one of the responses <paramref name="shown" /> under the step's
    ///     filters. A source of the step's own topic that the filters hide does not: the picker's source is the
    ///     topic's first INFO before any filter, which for a topic several quests or speakers share is another
    ///     quest's line (look 42: New Vegas's GREETING under Hard Luck Blues showed INFO 0x000A471E of Chris
    ///     Haversam's Dialog, the first of GREETING's 5,300). The player's line keeps the same rule
    ///     (<see cref="DialogueViewerHelper.ResolvePlayerPromptText" />). A classic view topic (Fallout, Fallout 2,
    ///     Battlespire) has none: its "This step" is the step or choice itself, never its first row or the row that
    ///     offered it.
    /// </summary>
    /// <param name="source">The step's source INFO, resolved (<see cref="DialogueStepResolution.Source" />).</param>
    /// <param name="sourceTopic">The source's topic (<see cref="DialogueStepResolution.SourceTopic" />).</param>
    /// <param name="topic">The step's topic, resolved.</param>
    /// <param name="shown">The responses shown under the step's filters, in the source's order.</param>
    internal static DialogueRecord? StepRecord(DialogueRecord? source, TopicDialogueNode? sourceTopic,
        TopicDialogueNode? topic, IReadOnlyList<InfoDialogueNode> shown)
    {
        ArgumentNullException.ThrowIfNull(shown);
        if (source is null || topic?.Topic?.Classic is not null)
        {
            return null;
        }

        // By reference: the nodes and records are records, and value equality must not match another response.
        if (sourceTopic is null || !ReferenceEquals(sourceTopic, topic))
        {
            return source;
        }

        return DialogueViewerHelper.EnumerateInfoAndFollowUps(shown).Any(node => ReferenceEquals(node.Info, source))
            ? source
            : null;
    }

    /// <summary>
    ///     Whether a reply's source topic is one the player speaks from: Oblivion, Fallout 3, New Vegas: kind 0 or a
    ///     greeting (measured: such sources lead only into kinds 0 and 1); Morrowind: a regular topic or a Greeting
    ///     (its replies are Choice steps, true anyway). Other games, or no source topic: no.
    /// </summary>
    private static bool IsPlayerSide(TopicDialogueNode? sourceTopic, BethesdaGame game)
    {
        if (sourceTopic?.Topic is not { } record)
        {
            return false;
        }

        return game switch
        {
            BethesdaGame.Oblivion or BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas =>
                DialogueTopicLabels.IsGreeting(record.EditorId) || record.TopicType == 0,
            BethesdaGame.Morrowind => record.Tes3DialogType is Tes3DialogType.RegularTopic or Tes3DialogType.Greeting,
            _ => false
        };
    }

    /// <summary>
    ///     The source INFO and its topic: in the step's own topic first, else in the topic the index files it under.
    /// </summary>
    private static (DialogueRecord? Source, TopicDialogueNode? Topic) FindSource(uint? sourceId,
        TopicDialogueNode topic, IReadOnlyDictionary<uint, TopicDialogueNode>? topics)
    {
        if (sourceId is not { } id)
        {
            return (null, null);
        }

        if (FindInfo(topic, id) is { } own)
        {
            return (own, topic);
        }

        if (topics is not null && topics.TryGetValue(id, out var owner) && FindInfo(owner, id) is { } found)
        {
            return (found, owner);
        }

        return (null, null);
    }

    private static DialogueRecord? FindInfo(TopicDialogueNode topic, uint id) =>
        DialogueViewerHelper.EnumerateInfoAndFollowUps(topic.InfoChain)
            .FirstOrDefault(node => node.Info.FormId == id)?.Info;

    /// <summary>
    ///     Morrowind: a Choice step is the player's chosen line whatever its parent's type (the builder copies the
    ///     parent's DIAL type onto the step, and 63 Greeting INFOs of Morrowind.esm offer a Choice, measured by the
    ///     review); else the DIAL type: a Regular Topic only.
    /// </summary>
    private static bool? Tes3PlayerSpeaks(TopicDialogueNode topic)
    {
        if (topic.TopicFormId >= Tes3DialogueTreeBuilder.FirstChoiceStepFormId)
        {
            return true;
        }

        return topic.Topic?.Tes3DialogType switch
        {
            Tes3DialogType.RegularTopic => true,
            Tes3DialogType.Voice or Tes3DialogType.Greeting or Tes3DialogType.Persuasion or Tes3DialogType.Journal =>
                false,
            _ => null
        };
    }

    private static bool? Tes4PlayerSpeaks(DialogTopicRecord? topic)
    {
        if (topic is null)
        {
            return null;
        }

        if (DialogueTopicLabels.IsGreeting(topic.EditorId))
        {
            return false;
        }

        // Measured from the masters' topic names and reply links (the review's census), not read from a program:
        // kind 1 holds INFOGENERAL and GOODBYE, which the player picks ("Goodbye."), so it is not read either.
        return topic.TopicType switch
        {
            0 => true,
            2 or 4 or 5 or 6 or 7 => false,
            _ => null
        };
    }
}
