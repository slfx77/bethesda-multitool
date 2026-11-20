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

    /// <summary>
    ///     The facts that answer one template group of <paramref name="actor" />: its own for a group it authors, the
    ///     template actor's for an inherited group, null when no record of the load order answers it (the chain ends
    ///     in a leveled list, a missing record, a cycle or missing flags, or the supplier is not among the actors).
    /// </summary>
    internal ActorStartFacts? Supplier(ActorStartFacts actor, ActorGroupSource group)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(group);
        if (group.IsOwn)
        {
            return actor;
        }

        return group.Actor is { } id && Actors.TryGetValue(id, out var supplier) ? supplier : null;
    }
}
