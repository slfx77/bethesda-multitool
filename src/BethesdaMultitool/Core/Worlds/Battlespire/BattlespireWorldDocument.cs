using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>What one catalog entry opens, or why it opens nothing.</summary>
/// <param name="EntryId">The entry identity.</param>
/// <param name="Level">The level the entry opens (its one document), or null for a listing.</param>
/// <param name="Row">The LEVELS.TXT line the entry stands for, or null.</param>
/// <param name="UnavailableReason">Why the entry opens nothing, or null.</param>
internal sealed record BattlespireWorldTarget(
    string EntryId,
    BattlespireWorldLevelSummary? Level,
    BattlespireLevelRow? Row,
    string? UnavailableReason);

/// <summary>A built Battlespire world catalog with what each entry opens.</summary>
/// <param name="Catalog">The catalog.</param>
/// <param name="Targets">Every entry's target, by entry identity.</param>
/// <param name="Levels">Every level, by document identity (also its frame's world identity and its model key).</param>
/// <param name="Table">The install's LEVELS.TXT as the catalog read it.</param>
internal sealed record BattlespireWorldCatalogResult(
    WorldCatalog Catalog,
    IReadOnlyDictionary<string, BattlespireWorldTarget> Targets,
    IReadOnlyDictionary<string, BattlespireWorldLevelSummary> Levels,
    BattlespireLevelTable Table);
