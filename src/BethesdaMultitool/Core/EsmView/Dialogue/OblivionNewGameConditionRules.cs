using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     Oblivion's new-game rules, by the names of OblivionScriptFunctionTable.Generated.cs.
///     <para>
///         The speaker judged: (1) Oblivion's INFO stores no speaker record (no ANAM in the TES4 INFO layout,
///         xEdit); (2) a condition group whose one member is GetIsID on the Subject, read positively, not in an OR
///         group (ConditionGroups.LoneSubjectGetIsId); (3) otherwise none, and every speaker function is Unknown.
///     </para>
///     <para>
///         The quest gate: the INFO's QSTI (as OblivionDialogueExtractor reads it) must run at a new game, which is
///         its QUST DATA flags bit 0x01 "Start game enabled" (xEdit's label). OURS: Oblivion's program is not read for
///         this; the rule is taken from the New Vegas read (QUEST-DIALOGUE-UI r1-second-read) and from what the
///         editor documents. A quest not in the load order is Unknown.
///     </para>
///     <para>
///         Decided from the plugins, for a quest in the load order only: GetStage (not stored: 0, ours), GetStageDone
///         (not stored: no stage done, ours), GetQuestRunning (DATA flags bit 0x01), GetQuestVariable only when a step
///         set it (no plugin stores a start value); GetGlobalValue (GLOB FLTV). For the established speaker, only
///         when the condition runs on the Subject: GetIsID (its FormID), GetIsCreature (CREA or NPC_), GetInFaction
///         (SNAM), GetFactionRank (SNAM rank; -1 outside the faction, the editor's documented value, ours), GetIsRace
///         and GetIsClass (RNAM, CNAM; 0 for a creature, which stores neither: ours), GetIsSex (NPC_ ACBS bit 0x01;
///         Unknown for a creature, whose bit is Biped), GetItemCount (CNTO; Unknown when the inventory holds a
///         leveled list). Oblivion has no GetIsVoiceType. Every other function is Unknown.
///     </para>
/// </summary>
internal sealed class OblivionNewGameConditionRules : NewGameConditionRules
{
    private OblivionNewGameConditionRules()
    {
    }

    internal static OblivionNewGameConditionRules Instance { get; } = new();

    internal override BethesdaGame Game => BethesdaGame.Oblivion;

    internal override uint? EstablishedSpeaker(DialogueRecord info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return ConditionGroups.LoneSubjectGetIsId(info.Conditions, Game);
    }

    internal override uint? ResponseQuest(DialogueRecord info)
    {
        ArgumentNullException.ThrowIfNull(info);
        return info.QuestFormId;
    }

    internal override bool? QuestRuns(uint quest, NewGameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return state.IsRunning(quest);
    }

    protected override float? ValueOf(string function, DialogueCondition condition, NewGameState state,
        uint? speaker)
    {
        var quest = condition.Parameter1;
        var questKnown = state.Facts.QuestFlags.ContainsKey(quest);
        switch (function)
        {
            case "GetStage":
                return questKnown ? state.StageOf(quest) : null;
            case "GetStageDone":
                return questKnown ? Flag(state.DoneStages.Contains((quest, (int)condition.Parameter2))) : null;
            case "GetQuestRunning":
                return state.IsRunning(quest) is { } running ? Flag(running) : null;
            case "GetQuestVariable":
                return questKnown ? state.VariableOf(quest, condition.Parameter2) : null;
            case "GetGlobalValue":
                return state.Facts.Globals.TryGetValue(condition.Parameter1, out var stored) ? stored : null;
        }

        if (ConditionRunOn.Of(condition, Game) != ConditionRunOn.Subject || speaker is not { } id)
        {
            return null;
        }

        if (function == "GetIsID")
        {
            return condition.Parameter1 == id ? 1 : 0;
        }

        if (!state.Facts.Actors.TryGetValue(id, out var actor))
        {
            return null;
        }

        var parameter = condition.Parameter1;
        return function switch
        {
            "GetIsCreature" => (float?)Flag(actor.IsCreature),
            "GetInFaction" => Flag(actor.Factions.ContainsKey(parameter)),
            "GetFactionRank" => actor.Factions.TryGetValue(parameter, out var rank) ? rank : -1,
            "GetIsRace" => actor.IsCreature ? 0 : Match(actor.Race, parameter),
            "GetIsClass" => actor.IsCreature ? 0 : Match(actor.Class, parameter),
            "GetIsSex" => Sex(actor, parameter),
            "GetItemCount" => actor.Items.Keys.Any(state.Facts.LeveledLists.Contains)
                ? null
                : actor.Items.GetValueOrDefault(parameter),
            _ => null
        };
    }

    /// <summary>1 for true, 0 for false: a yes-or-no function's value.</summary>
    private static float Flag(bool value) => value ? 1 : 0;

    /// <summary>1 or 0 against a stored FormID; null when the record stores none.</summary>
    private static float? Match(uint? stored, uint parameter) => stored is { } own ? Flag(own == parameter) : null;

    /// <summary>GetIsSex: null for a creature (its ACBS bit 0x01 is Biped), else 1 when the parameter (0 male,
    ///     1 female) is the stored sex.</summary>
    private static float? Sex(ActorStartFacts actor, uint parameter)
    {
        if (actor.IsCreature)
        {
            return null;
        }

        var stored = actor.IsFemale ? 1u : 0u;
        return Flag(stored == parameter);
    }
}
