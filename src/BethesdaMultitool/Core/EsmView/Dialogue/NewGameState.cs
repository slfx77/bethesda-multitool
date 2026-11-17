using System.Collections.Immutable;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     The state of one load order that dialogue conditions are judged against. As made by <see cref="For" /> it is
///     a new game (ours): the plugins as stored, before any script runs: every quest at stage 0 with no stage done and
///     not completed, the start-enabled quests running, every global at its stored value. A quest variable's start
///     value is not stored in any plugin (SCVR and SLSD name a variable, they hold no value), so it is unknown. A later
///     step (stepping forward and back) changes this state with <c>with</c> on these members; nothing else needs to
///     change.
/// </summary>
internal sealed record NewGameState
{
    public required BethesdaGame Game { get; init; }

    public required LoadOrderStartFacts Facts { get; init; }

    public ImmutableDictionary<uint, int> QuestStages { get; init; } = ImmutableDictionary<uint, int>.Empty;

    public ImmutableHashSet<(uint Quest, int Stage)> DoneStages { get; init; } = [];

    public ImmutableHashSet<uint> CompletedQuests { get; init; } = [];

    public ImmutableHashSet<uint> StartedQuests { get; init; } = [];

    public ImmutableHashSet<uint> StoppedQuests { get; init; } = [];

    public ImmutableDictionary<(uint Quest, uint Variable), float> QuestVariables { get; init; } =
        ImmutableDictionary<(uint Quest, uint Variable), float>.Empty;

    /// <summary>A speaker chosen by the user; null: each response's own speaker.</summary>
    public uint? Speaker { get; init; }

    /// <summary>True while no member above was changed from what <see cref="For" /> made.</summary>
    public bool IsNewGame => QuestStages.IsEmpty && DoneStages.IsEmpty && CompletedQuests.IsEmpty &&
                             StartedQuests.IsEmpty && StoppedQuests.IsEmpty && QuestVariables.IsEmpty &&
                             Speaker is null;

    /// <summary>A quest's stage: a step's, else 0 (not stored in any plugin; ours, R3 of QUEST-DIALOGUE-UI).</summary>
    public int StageOf(uint quest) => QuestStages.GetValueOrDefault(quest);

    /// <summary>A quest variable's value: a step's, else null (no plugin stores a start value).</summary>
    public float? VariableOf(uint quest, uint variable) =>
        QuestVariables.TryGetValue((quest, variable), out var value) ? value : null;

    /// <summary>
    ///     Running: started by a step, else start-enabled (QUST DATA flags bit 0x01, xEdit's "Start game enabled" in
    ///     TES4, FO3 and FNV) and not stopped by a step. Null when the quest is not in the load order's facts.
    /// </summary>
    public bool? IsRunning(uint quest)
    {
        if (StartedQuests.Contains(quest))
        {
            return true;
        }

        if (StoppedQuests.Contains(quest))
        {
            return false;
        }

        return Facts.QuestFlags.TryGetValue(quest, out var flags) ? (flags & 0x01) != 0 : null;
    }

    /// <summary>
    ///     The new-game state of a load order for the games with rules (Oblivion, Fallout 3, New Vegas); null for
    ///     every other game. Oblivion's facts are read from the stored records: call it while the plugin is open.
    /// </summary>
    public static NewGameState? For(RecordCollection records)
    {
        ArgumentNullException.ThrowIfNull(records);
        return records.Game switch
        {
            BethesdaGame.Oblivion => new NewGameState
            {
                Game = records.Game,
                Facts = LoadOrderStartFactsReader.FromOblivion(records)
            },
            BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas => new NewGameState
            {
                Game = records.Game,
                Facts = LoadOrderStartFactsReader.FromTyped(records)
            },
            _ => null
        };
    }
}
