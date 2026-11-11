namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;

/// <summary>
///     Which cells of a collection may hold TESObjectLAND::CreateLandscape's flat plane
///     (<c>CellLinkageHandler.InheritTerrainFromParentWorldspaces</c>): what the collection can know about a cell's LAND.
///     Independent of the merged helper's <c>preserveEffectiveTerrain</c>, which keeps a dump preview's selected terrain
///     while the PNAM source-LAND rule and the cull still run (the cull reads <see cref="SourceLandComplete" /> for
///     Skyrim's after-loading-screen rule).
///     <list type="bullet">
///         <item><see cref="None" />: a memory dump. A LAND the capture lacks is not a LAND the cell lacks.</item>
///         <item>
///             <see cref="Plugin" />: one plugin parsed alone. A LAND without VHGT is known, so it always holds the plane
///             under its own layers; a cell without a LAND record holds one only when the plugin owns the CELL, since an
///             override CELL without a LAND says nothing about the master's LAND (owner call O-3). A world whose parent
///             does not resolve in the plugin holds none: whether it remaps is unknown.
///         </item>
///         <item>
///             <see cref="LoadOrder" />: a whole load order (merged records, the load-order view). Every candidate, minus
///             <see cref="CellsWithUnknownLand" />.
///         </item>
///     </list>
/// </summary>
internal sealed record EngineDefaultLandScope
{
    /// <summary>A memory dump: no plane anywhere.</summary>
    internal static EngineDefaultLandScope None { get; } = new() { Planes = false };

    /// <summary>A complete load order: every cell the rule reaches.</summary>
    internal static EngineDefaultLandScope LoadOrder { get; } = new();

    /// <summary>Whether any cell may hold a plane.</summary>
    internal bool Planes { get; init; } = true;

    /// <summary>When set, a cell without a LAND record holds a plane only when its FormID's file index is the plugin's own.</summary>
    internal bool LandlessOnlyUnderOwnCells { get; init; }

    /// <summary>The plugin's own file index, its master count; null holds no plane under a cell without a LAND record.</summary>
    internal int? OwnFileIndex { get; init; }

    /// <summary>
    ///     False when a parent worldspace may be missing from the collection (a plugin alone, or the load-order view
    ///     missing a master): a world whose parent reference does not resolve then holds no plane, as it may remap in
    ///     game. A merge carries no master list and leaves it true (a stated approximation).
    /// </summary>
    internal bool ParentWorldsComplete { get; init; } = true;

    /// <summary>
    ///     Cells whose LAND the collection cannot determine (the load-order view: two surviving LAND identities, or a CELL
    ///     a missing master owns with no LAND known): no plane.
    /// </summary>
    internal IReadOnlySet<uint>? CellsWithUnknownLand { get; init; }

    /// <summary>
    ///     Whether every LAND a cell may load is in the collection: a complete load order with no cell of unknown
    ///     LAND. A plugin alone, a memory dump and a load order missing a master are not, so a PNAM bit 0 child cell
    ///     holding CreateLandscape's stand-in there may load a LAND the collection lacks
    ///     (<c>CellLinkageHandler.ApplySourceLand</c>).
    /// </summary>
    internal bool SourceLandComplete =>
        Planes && ParentWorldsComplete && !LandlessOnlyUnderOwnCells && CellsWithUnknownLand is not { Count: > 0 };

    /// <summary>One plugin parsed alone, whose master list holds <paramref name="masterCount" /> files (null: unread).</summary>
    internal static EngineDefaultLandScope Plugin(int? masterCount)
    {
        return new EngineDefaultLandScope
        {
            LandlessOnlyUnderOwnCells = true,
            OwnFileIndex = masterCount,
            ParentWorldsComplete = false
        };
    }
}
