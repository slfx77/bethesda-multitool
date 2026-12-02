using BethesdaMultitool.Core.Formats.Tactics;
using Slfx77.Multitool.Core.Localization;
using DetailRow = BethesdaMultitool.Core.EsmView.Dialogue.DialogueRecordDetailBuilder.DetailRow;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     The folded Details rows of a Fallout Tactics row and topic (TAC-SPEECH), in the catalog the mission's words were
///     built in: everything BOS.exe reads that the rows do not say up front. The mission, linked to its TMIS record;
///     the speech file; a node's name, mode, default event, rows, and every way the mission reaches it as data (a
///     unit's Click or Random Speech, a trigger's Force Speech, a trigger's Set Click or Set Random Speech with the
///     Speech Occured events it waits for and the classes of its other conditions), each trigger linked to its TTRG
///     record; a row's slot, key, the file that defined its line, its voice file (or why the game plays none), the
///     language filter's file, the event it posts (slot j's rule said where it posts another slot's event) and the
///     triggers answering that event with their speech actions and other conditions; a fixed text's key, title,
///     position, voice and trigger. Nothing is repaired or stepped: no edge is a choice.
/// </summary>
internal static class TacticsDialogueDetails
{
    /// <summary>The rows of one row ("This response").</summary>
    /// <param name="line">The row.</param>
    /// <returns>The rows.</returns>
    internal static List<DetailRow> Row(TacticsLineDetail line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var mission = line.Mission;
        var rows = new List<DetailRow> { MissionRow(mission), SpeechFileRow(mission) };
        if (line.Play is { } play)
        {
            AddNodeName(rows, mission, play);
            if (line.Row is { } row)
            {
                AddRow(rows, mission, play, row);
            }
        }
        else if (line.Text is { } text)
        {
            AddText(rows, mission, text);
        }

        return rows;
    }

    /// <summary>
    ///     The rows of a topic ("This step"): the mission and speech file; a node's name, mode, default event, rows and
    ///     every way it is reached; the briefing's own rows; a text list's count.
    /// </summary>
    /// <param name="topic">The topic.</param>
    /// <returns>The rows.</returns>
    internal static List<DetailRow> Topic(TacticsTopicDetail topic)
    {
        ArgumentNullException.ThrowIfNull(topic);
        var mission = topic.Mission;
        var s = mission.Strings;
        var rows = new List<DetailRow> { MissionRow(mission), SpeechFileRow(mission) };
        switch (topic.Kind)
        {
            case TacticsTopicKind.Node when topic.Play is { } play:
                AddNodeName(rows, mission, play);
                var node = play.Node;
                rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_DefaultEvent"),
                    node.DefaultEvent.Length > 0 ? node.DefaultEvent : s.GetString("Dialogue_Tactics_None")));
                rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_Rows"), s.Format(
                    "Dialogue_Tactics_RowsValue", play.Lines.Count.ToString(s.Culture),
                    play.Candidates.ToString(s.Culture), (play.Lines.Count - play.Candidates).ToString(s.Culture))));
                AddReaches(rows, mission, play);
                break;
            case TacticsTopicKind.Briefing when mission.Speech.Briefing is { } briefing:
                AddText(rows, mission, briefing);
                break;
            case TacticsTopicKind.WorldTexts:
                rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_Count"),
                    mission.Speech.WorldTexts.Count.ToString(s.Culture)));
                break;
            case TacticsTopicKind.Debrief:
                rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_Count"),
                    mission.Speech.Debriefs.Count.ToString(s.Culture)));
                break;
            default:
                break;
        }

        return rows;
    }

    /// <summary>
    ///     How a node is reached, in words: "Click Speech of Octavius (entity slot 12): played when the player talks to
    ///     it", "Force Speech by trigger 5 "Start": unit Leader: played for the first of its units that speaks", "Set
    ///     as the Click Speech of Octavius by trigger 7 "Talk 2", when Speech Occured: Octavius_A00_W", followed, when
    ///     that trigger holds other conditions, by their classes ("; the trigger also tests: Variable Check"). A
    ///     Random Speech or Set Random Speech naming a node that is not Floating says the game never plays it.
    /// </summary>
    /// <param name="reach">The reach.</param>
    /// <param name="node">The node it reaches.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The words.</returns>
    internal static string ReachWords(TacticsSpeechReach reach, TacticsSpeechNode node, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(reach);
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(strings);
        var slot = reach.Slot.ToString(strings.Culture);
        var trigger = reach.Trigger is { } owner ? TacticsDialoguePane.TriggerName(owner, strings) : string.Empty;
        var waits = reach.Trigger is { SpeechEvents.Count: > 0 } ? reach.Trigger : null;
        switch (reach.Kind)
        {
            case TacticsSpeechReachKind.ClickSpeech:
                return strings.Format("Dialogue_Tactics_Reach_Click", reach.Unit, slot);
            case TacticsSpeechReachKind.RandomSpeech:
                return strings.Format(node.Mode == TacticsSpeechMode.Floating
                    ? "Dialogue_Tactics_Reach_Random"
                    : "Dialogue_Tactics_Reach_RandomWindowed", reach.Unit, slot);
            case TacticsSpeechReachKind.ForceSpeech:
                var forced = strings.Format(node.Mode switch
                {
                    TacticsSpeechMode.Windowed => "Dialogue_Tactics_Reach_ForceWindowed",
                    TacticsSpeechMode.Floating => "Dialogue_Tactics_Reach_ForceFloating",
                    _ => "Dialogue_Tactics_Reach_Force"
                }, trigger, reach.Unit);
                return reach.Blocking ? strings.Format("Dialogue_Tactics_Reach_Blocking", forced) : forced;
            case TacticsSpeechReachKind.SetClickSpeech:
                return SetWords(waits is null
                    ? strings.Format("Dialogue_Tactics_Reach_SetClick", trigger, reach.Unit)
                    : strings.Format("Dialogue_Tactics_Reach_SetClickWhen", trigger, reach.Unit, Events(waits)),
                    waits, strings);
            default:
                var setRandom = waits is null
                    ? strings.Format("Dialogue_Tactics_Reach_SetRandom", trigger, reach.Unit)
                    : strings.Format("Dialogue_Tactics_Reach_SetRandomWhen", trigger, reach.Unit, Events(waits));
                // An idle unit barks Floating nodes only (0x4faf3a): a Random Speech set to another node never plays.
                return SetWords(node.Mode == TacticsSpeechMode.Floating
                    ? setRandom
                    : strings.Format("Dialogue_Tactics_Reach_NeverBarked", setRandom), waits, strings);
        }
    }

    /// <summary>
    ///     A trigger answering an event, with its speech actions and, when it holds conditions other than Speech
    ///     Occured, their classes: trigger 1 "Boss answers": Set Click Speech of Guard to Guard_A00_F; 1 other action;
    ///     the trigger also tests: Variable Check.
    /// </summary>
    /// <param name="trigger">The trigger.</param>
    /// <param name="strings">The catalog.</param>
    /// <returns>The words.</returns>
    internal static string AnswerWords(TacticsSpeechTrigger trigger, IStringCatalog strings)
    {
        ArgumentNullException.ThrowIfNull(trigger);
        ArgumentNullException.ThrowIfNull(strings);
        var deeds = trigger.Actions.Select(action => ActionWords(action, strings)).ToList();
        if (trigger.OtherActions == 1)
        {
            deeds.Add(strings.GetString("Dialogue_Tactics_Action_Other"));
        }
        else if (trigger.OtherActions > 1)
        {
            deeds.Add(strings.Format("Dialogue_Tactics_Action_Others", trigger.OtherActions.ToString(strings.Culture)));
        }

        var name = TacticsDialoguePane.TriggerName(trigger, strings);
        return AlsoTests(deeds.Count == 0
            ? name
            : strings.Format("Dialogue_Tactics_TriggerValue", name, string.Join("; ", deeds)), trigger, strings);
    }

    /// <summary>The Speech Occured events a trigger waits for, joined.</summary>
    private static string Events(TacticsSpeechTrigger waits) => string.Join(", ", waits.SpeechEvents);

    /// <summary>
    ///     A Set Click or Set Random Speech in words; when its trigger waits for Speech Occured, followed by the
    ///     trigger's other conditions (<see cref="AlsoTests" />).
    /// </summary>
    private static string SetWords(string words, TacticsSpeechTrigger? waits, IStringCatalog strings)
    {
        return waits is null ? words : AlsoTests(words, waits, strings);
    }

    /// <summary>
    ///     <paramref name="words" /> about a trigger, followed by the classes of its conditions other than Speech
    ///     Occured, in stored order, when it holds any ("; the trigger also tests: Variable Check"): the event alone
    ///     may not fire it. How the game combines a trigger's conditions is not claimed.
    /// </summary>
    private static string AlsoTests(string words, TacticsSpeechTrigger trigger, IStringCatalog strings)
    {
        return trigger.OtherConditions.Count == 0
            ? words
            : strings.Format("Dialogue_Tactics_AlsoTests", words, string.Join(", ", trigger.OtherConditions));
    }

    /// <summary>
    ///     A speech action in words: "Set Click Speech of Guard to Guard_A00_F", "Force Speech of Boss: Boss_A00_W".
    /// </summary>
    private static string ActionWords(TacticsSpeechAction action, IStringCatalog strings)
    {
        var cleared = action.Node.Length == 0;
        return action.Kind switch
        {
            TacticsSpeechReachKind.ForceSpeech => strings.Format("Dialogue_Tactics_Action_Force", action.Unit,
                action.Node),
            TacticsSpeechReachKind.SetClickSpeech when cleared => strings.Format("Dialogue_Tactics_Action_ClearClick",
                action.Unit),
            TacticsSpeechReachKind.SetClickSpeech => strings.Format("Dialogue_Tactics_Action_SetClick", action.Unit,
                action.Node),
            _ when cleared => strings.Format("Dialogue_Tactics_Action_ClearRandom", action.Unit),
            _ => strings.Format("Dialogue_Tactics_Action_SetRandom", action.Unit, action.Node)
        };
    }

    /// <summary>The mission row, linked to its TMIS record when known.</summary>
    private static DetailRow MissionRow(TacticsDialogueMission mission)
    {
        var formId = mission.MissionFormId;
        return new DetailRow(mission.Strings.GetString("Dialogue_Tactics_Detail_Mission"), mission.Speech.Path,
            formId != 0 ? formId : null);
    }

    /// <summary>The speech file row: as the world names it, said missing when the mount holds no such file.</summary>
    private static DetailRow SpeechFileRow(TacticsDialogueMission mission)
    {
        var s = mission.Strings;
        var speech = mission.Speech;
        string value;
        if (speech.SpeechFile.Length == 0)
        {
            value = s.GetString("Dialogue_Tactics_None");
        }
        else if (speech.SpeechFileRead)
        {
            value = speech.SpeechFile;
        }
        else
        {
            value = s.Format("Dialogue_Tactics_SpeechFile_Missing", speech.SpeechFile);
        }

        return new DetailRow(s.GetString("Dialogue_Tactics_Detail_SpeechFile"), value);
    }

    /// <summary>The node's name and mode.</summary>
    private static void AddNodeName(List<DetailRow> rows, TacticsDialogueMission mission, TacticsSpeechPlay play)
    {
        var s = mission.Strings;
        rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_Node"), play.Node.Name));
        rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_Mode"),
            TacticsDialoguePane.ModeWord(play.Node, s)));
    }

    /// <summary>Every way the mission reaches the node, one row each, a trigger's linked to its TTRG record.</summary>
    private static void AddReaches(List<DetailRow> rows, TacticsDialogueMission mission, TacticsSpeechPlay play)
    {
        var s = mission.Strings;
        var label = s.GetString("Dialogue_Tactics_Detail_Reached");
        if (play.Reaches.Count == 0)
        {
            rows.Add(new DetailRow(label, s.GetString("Dialogue_Tactics_Reach_None")));
            return;
        }

        foreach (var reach in play.Reaches)
        {
            var id = reach.Trigger is { } trigger ? mission.TriggerFormId(trigger) : 0u;
            rows.Add(new DetailRow(label, ReachWords(reach, play.Node, s), id != 0 ? id : null));
        }
    }

    /// <summary>
    ///     A node row's rows: its slot, key and the file that defined its line; when the game may choose it, its voice
    ///     (or why none plays), the language filter's file, the event it posts and each trigger answering that event.
    /// </summary>
    private static void AddRow(List<DetailRow> rows, TacticsDialogueMission mission, TacticsSpeechPlay play,
        TacticsSpeechLine row)
    {
        var s = mission.Strings;
        rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_Slot"),
            s.Format("Dialogue_Tactics_SlotValue", (row.Slot + 1).ToString(s.Culture))));
        rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_Key"), row.Key));
        rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_Source"),
            row.Source ?? s.GetString("Dialogue_Tactics_Source_None")));
        if (!row.IsChosen)
        {
            return;
        }

        var voice = play.Node.Mode switch
        {
            TacticsSpeechMode.Windowed => row.Voice ?? s.Format("Dialogue_Tactics_Voice_Missing",
                TacticsMissionSpeech.VoiceFile(mission.Speech.SpeechFile, row.Key)),
            TacticsSpeechMode.Floating => row.UnplayedVoice is { } beside
                ? s.Format("Dialogue_Tactics_Voice_Unplayed", beside)
                : s.GetString("Dialogue_Tactics_Voice_Floating"),
            _ => null
        };
        if (voice is not null)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_Voice"), voice));
        }

        if (row.CleanVoice is { } clean)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_CleanVoice"), clean));
        }

        var posted = play.PostedEvent(row);
        var none = s.GetString("Dialogue_Tactics_None");
        var value = posted.Length > 0 ? posted : none;
        if (row.Position != row.Slot &&
            !string.Equals(posted, play.Node.OwnEvent(row.Slot), StringComparison.Ordinal))
        {
            // {3} is the row's own stored event, never the default its empty slot falls back to.
            var stored = play.Node.Rows[row.Slot].Event;
            value = s.Format("Dialogue_Tactics_Event_Shifted", value, (row.Position + 1).ToString(s.Culture),
                (row.Slot + 1).ToString(s.Culture), stored.Length > 0 ? stored : none);
        }

        rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_Event"), value));
        foreach (var trigger in mission.Speech.AnswersTo(posted))
        {
            var id = mission.TriggerFormId(trigger);
            rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_AnsweredBy"), AnswerWords(trigger, s),
                id != 0 ? id : null));
        }
    }

    /// <summary>
    ///     A fixed text's rows: its key and source, its title (world text), position (debrief), voice and trigger.
    /// </summary>
    private static void AddText(List<DetailRow> rows, TacticsDialogueMission mission, TacticsSpeechText text)
    {
        var s = mission.Strings;
        var speechFile = mission.Speech.SpeechFile;
        rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_Key"), text.Key));
        rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_Source"),
            text.Source ?? s.GetString("Dialogue_Tactics_Source_None")));
        switch (text.Kind)
        {
            case TacticsSpeechTextKind.Briefing:
                rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_Voice"), text.Voice ?? s.Format(
                    "Dialogue_Tactics_Voice_Missing", TacticsMissionSpeech.VoiceFile(speechFile,
                        TacticsMissionSpeech.FileStem(speechFile) + TacticsMissionSpeech.BriefingSuffix))));
                break;
            case TacticsSpeechTextKind.WorldText:
                rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_Title"), text.Title ?? s.Format(
                    "Dialogue_Tactics_Title_None", TacticsMissionSpeech.TitlePrefix + text.Key)));
                rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_Voice"), text.Voice ?? s.Format(
                    "Dialogue_Tactics_Voice_Missing", TacticsMissionSpeech.VoiceFile(speechFile, text.Key))));
                break;
            default:
                if (text.Position is { } position)
                {
                    rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_Position"),
                        position.ToString(s.Culture)));
                }

                rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_Voice"),
                    s.GetString("Dialogue_Tactics_Voice_Debrief")));
                break;
        }

        if (text.CleanVoice is { } clean)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_CleanVoice"), clean));
        }

        if (text.Trigger is { } trigger)
        {
            var id = mission.TriggerFormId(trigger);
            rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_Trigger"),
                TacticsDialoguePane.TriggerName(trigger, s), id != 0 ? id : null));
        }

        if (text.Blocking)
        {
            rows.Add(new DetailRow(s.GetString("Dialogue_Tactics_Detail_Blocking"),
                s.GetString("Dialogue_Tactics_Yes")));
        }
    }
}
