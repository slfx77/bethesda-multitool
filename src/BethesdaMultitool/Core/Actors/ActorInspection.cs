namespace BethesdaMultitool.Core.Actors;

/// <summary>Actor statistics and inventory declarations, with an optional explicitly seeded preview.</summary>
internal sealed record ActorInspection(uint FormId, string Name, string Kind,
    IReadOnlyList<ActorStatistic> Statistics, IReadOnlyList<ActorInventoryEntry> Inventory,
    string? InventoryNotice)
{
    /// <summary>The exact optional generated preview; null retains authored/candidate inspection.</summary>
    internal ActorInventoryGeneration? Generation { get; init; }
}
