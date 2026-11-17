using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;

namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     What the plugins of a load order store that a dialogue condition reads at a new game: each quest's DATA flags
///     byte, each quest's own condition list (the QUST record's top-level CTDAs), each global's stored value (GLOB
///     FLTV), each actor's base facts, and the leveled lists (an inventory that holds a leveled list makes every count
///     unknown). A record that could not be read is absent, never defaulted.
/// </summary>
internal sealed record LoadOrderStartFacts(
    IReadOnlyDictionary<uint, byte> QuestFlags,
    IReadOnlyDictionary<uint, IReadOnlyList<DialogueCondition>> QuestConditions,
    IReadOnlyDictionary<uint, float> Globals,
    IReadOnlyDictionary<uint, ActorStartFacts> Actors,
    IReadOnlySet<uint> LeveledLists)
{
    internal static LoadOrderStartFacts Empty { get; } = new(
        new Dictionary<uint, byte>(),
        new Dictionary<uint, IReadOnlyList<DialogueCondition>>(),
        new Dictionary<uint, float>(),
        new Dictionary<uint, ActorStartFacts>(),
        new HashSet<uint>());
}
