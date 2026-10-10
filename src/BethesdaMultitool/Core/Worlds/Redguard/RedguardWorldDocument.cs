using System.Globalization;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>One map document the Redguard world source builds: a map under one WORLD.INI world, or unregistered.</summary>
/// <param name="Id">The document identity (<see cref="RedguardWorldIds" />).</param>
/// <param name="Stem">The map's identity, which also names its frame and its model.</param>
/// <param name="WorldIndex">The WORLD.INI world the document shows the map under, or null for an unregistered map.</param>
/// <param name="Label">The display label.</param>
internal sealed record RedguardWorldDocument(string Id, string Stem, int? WorldIndex, string Label)
{
    /// <summary>
    ///     The model key of the document's composed geometry: the document's own identity, because the world view shades the
    ///     map's terrain under the document's WORLD.INI world (<see cref="RedguardWorldTerrainLight" />, B6), so two worlds of
    ///     one map draw two models. The plan document's key is the map's identity.
    /// </summary>
    public string ModelKey => Id;

    /// <summary>The map under its plan world (the first that registers it), or unregistered.</summary>
    /// <param name="map">The map.</param>
    /// <returns>The document.</returns>
    public static RedguardWorldDocument ForMap(RedguardWorldMapSummary map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return new RedguardWorldDocument(RedguardWorldIds.Map(map.Stem), map.Stem, map.PlanWorld, map.Stem);
    }

    /// <summary>The map under a world that registers it: the plan document for the plan world, its own otherwise.</summary>
    /// <param name="map">The map.</param>
    /// <param name="world">The world's index.</param>
    /// <returns>The document.</returns>
    public static RedguardWorldDocument ForWorld(RedguardWorldMapSummary map, int world)
    {
        ArgumentNullException.ThrowIfNull(map);
        return world == map.PlanWorld
            ? ForMap(map)
            : new RedguardWorldDocument(RedguardWorldIds.MapWorld(map.Stem, world), map.Stem, world,
                string.Create(CultureInfo.InvariantCulture, $"{map.Stem} (world {world})"));
    }
}

/// <summary>What one catalog entry opens, or why it opens nothing.</summary>
/// <param name="EntryId">The entry identity.</param>
/// <param name="Document">The document the entry opens, or null for a listing.</param>
/// <param name="UnavailableReason">Why the entry opens nothing, or null.</param>
internal sealed record RedguardWorldTarget(string EntryId, RedguardWorldDocument? Document, string? UnavailableReason);

/// <summary>A built Redguard world catalog with what each entry opens.</summary>
/// <param name="Catalog">The catalog.</param>
/// <param name="Targets">Every entry's target, by entry identity.</param>
/// <param name="Documents">Every document an entry opens, by document identity.</param>
/// <param name="Maps">Every map file, by identity (upper-case stem).</param>
/// <param name="Registry">The install's WORLD.INI as the catalog read it.</param>
internal sealed record RedguardWorldCatalogResult(
    WorldCatalog Catalog,
    IReadOnlyDictionary<string, RedguardWorldTarget> Targets,
    IReadOnlyDictionary<string, RedguardWorldDocument> Documents,
    IReadOnlyDictionary<string, RedguardWorldMapSummary> Maps,
    RedguardWorldRegistry Registry);
