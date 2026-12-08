using System.Collections.Frozen;
using System.Collections.Immutable;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>A snapshot of the selected WRLD water component; stored records remain unchanged.</summary>
internal sealed record WorldWaterSelection(uint? ContextFormId, uint? SourceFormId,
    float? Height, uint? WaterFormId, bool RequiresCellHasWater, string Status, ImmutableArray<uint> Path)
{
    /// <summary>
    ///     True when the catalog's game decides an exterior cell's water by the engines' has-water rule
    ///     (<see cref="EngineCellWater" />: Fallout 3, New Vegas, Skyrim and Oblivion); then the stored has-water bit
    ///     decides nothing. <see cref="Height" />, <see cref="RequiresCellHasWater" />, <see cref="Status" />,
    ///     <see cref="Path" />, <see cref="SourceFormId" /> and <see cref="WaterFormId" /> keep describing BMT's water
    ///     route (reports, the water type, Oblivion's grass gate, Fallout 3 and New Vegas's drawn height); the rule
    ///     reads <see cref="EngineDefaultHeight" /> and <see cref="DefaultLandHeight" />.
    /// </summary>
    internal bool UsesHasWaterRule { get; init; }

    /// <summary>
    ///     GetWaterHeight's world default for a cell of this world without an XCLW of its own: Fallout 3 and New Vegas
    ///     the world's own DNAM water, else 0.0 (PNAM bit 3 inherits only the water type); Skyrim the DNAM water at the
    ///     end of the PNAM bit 0 chain, else 0.0; Oblivion 0.0 in every world. The FLT_MAX sentinel where BMT's parse
    ///     folded that DNAM (outside +-100,000): no water (stated). Null unless <see cref="UsesHasWaterRule" />.
    /// </summary>
    internal float? EngineDefaultHeight { get; init; }

    /// <summary>
    ///     The default world height a cell BMT holds no heights in loads (CreateLandscape's grid): Fallout 3 and New
    ///     Vegas the world's own finite DNAM land height, Skyrim the PNAM bit 0 chain's, else -2048; Oblivion -2048.
    /// </summary>
    internal float DefaultLandHeight { get; init; } = EngineCellWater.DefaultLandHeightWithoutDnam;

    /// <summary>
    ///     The height of a sea that lies under the whole world whatever its cells hold: Morrowind's exterior sea, which
    ///     0x51ba20 places at Z -1 around the player's cell and which reads no CELL or LAND record (morrowind-engine.md,
    ///     "Morrowind exterior sea"). Each exterior cell reports this height (<see cref="WorldWaterCatalog.ResolveHeight" />)
    ///     but draws no water of its own: <see cref="WorldSpatialIndex" /> adds no per-cell quad under a sea. Null in every
    ///     other game.
    /// </summary>
    internal float? SeaHeight { get; init; }

    internal static WorldWaterSelection Unavailable(uint? context = null) =>
        new(context, null, null, null, false, "unavailable", context is { } id ? [id] : []);
}

/// <summary>
///     Immutable per-load-order water routes, shared by reports, maps and lazy cell caches. For Fallout 3, New Vegas,
///     Skyrim and Oblivion it decides every exterior cell's water by the engines' has-water rule
///     (<see cref="EngineCellWater" />), so the 3D quads, the 2D masks and the CLI preview follow it.
/// </summary>
internal sealed class WorldWaterCatalog
{
    private readonly BethesdaGame _game;
    private readonly FrozenDictionary<uint, WorldWaterSelection> _worlds;

    private WorldWaterCatalog(Dictionary<uint, WorldWaterSelection> worlds, BethesdaGame game)
    {
        _worlds = worlds.ToFrozenDictionary();
        _game = game;
    }

    internal static WorldWaterCatalog Create(IReadOnlyList<WorldspaceRecord> worlds, BethesdaGame game)
    {
        var selections = new Dictionary<uint, WorldWaterSelection>();
        // The worlds a Skyrim default walk may step through: an ambiguous FormID is left out, so a walk stops below it.
        var unique = new Dictionary<uint, WorldspaceRecord>();
        foreach (var group in worlds.GroupBy(w => w.FormId))
        {
            if (group.Skip(1).Any())
            {
                selections[group.Key] = WorldWaterSelection.Unavailable(group.Key) with { Status = "ambiguous-world" };
                continue;
            }
            unique[group.Key] = group.First();
        }
        var usesRule = EngineCellWater.AppliesTo(game);
        foreach (var world in unique.Values)
        {
            var route = game switch
            {
                BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas =>
                    WorldspaceInheritanceResolver.Resolve(world, worlds, WorldspaceComponent.Water),
                // TES4 0x4EF7C0 follows every WNAM, then reads NAM2 on the root.
                BethesdaGame.Oblivion =>
                    WorldspaceInheritanceResolver.Resolve(world, worlds, WorldspaceComponent.Water, useParentFlags: false),
                _ => new WorldspaceComponentRoute(world, [world.FormId],
                    world.WaterFromParentWorldspace ? "parser-derived" : "direct")
            };
            var selection = new WorldWaterSelection(world.FormId,
                route.Status == "parser-derived" ? null : route.Source?.FormId,
                game == BethesdaGame.Oblivion ? world.DefaultWaterHeight : route.Source?.DefaultWaterHeight,
                route.Source?.WaterFormId,
                game == BethesdaGame.Oblivion && world.WaterFromParentWorldspace,
                route.Status, [.. route.Path]);
            if (game == BethesdaGame.Morrowind)
            {
                selection = selection with { SeaHeight = Tes3RecordParser.MorrowindExteriorSeaHeight };
            }

            selections[world.FormId] = usesRule ? WithHasWaterRule(selection, world, unique, game) : selection;
        }
        return new(selections, game);
    }

    internal WorldWaterSelection Get(uint? worldFormId) => worldFormId is { } id && _worlds.TryGetValue(id, out var found)
        ? found : WorldWaterSelection.Unavailable(worldFormId);

    /// <summary>
    ///     The water height a cell draws, or null for none. An exterior cell of Fallout 3, New Vegas, Skyrim or
    ///     Oblivion linked to a world takes the engines' has-water rule (<see cref="EngineCellWater" />): its water
    ///     exactly when the lowest height it holds (none: <see cref="WorldWaterSelection.DefaultLandHeight" />) lies
    ///     strictly below GetWaterHeight. A Morrowind exterior cell reports its world's sea
    ///     (<see cref="WorldWaterSelection.SeaHeight" />), the only exterior water, which the views draw once rather than
    ///     per cell. Interiors, unlinked cells and other games resolve as before.
    /// </summary>
    internal float? ResolveHeight(CellRecord cell, float? unlinkedDefault = null, bool unlinkedRequiresWater = false)
    {
        if (cell.IsInterior)
        {
            return _game == BethesdaGame.Morrowind
                ? Tes3CellWater.InteriorLevel(cell)
                : WorldRenderCache.ResolveEffectiveWaterHeight(cell, null);
        }

        // Morrowind.exe never reads an exterior cell's level (0x51ba20 replaces the sea's -1 only for a loaded
        // interior, 0x51ba6f): every exterior cell lies over the world's sea, so its water height is the sea's. The
        // views draw that sea once, not per cell (WorldSpatialIndex skips per-cell quads under a SeaHeight).
        if (_game == BethesdaGame.Morrowind)
        {
            return Get(cell.WorldspaceFormId).SeaHeight;
        }

        if (cell.WorldspaceFormId is { } id)
        {
            var selected = Get(id);
            return selected.UsesHasWaterRule
                ? ApplyHasWaterRule(cell, selected).Height
                : WorldRenderCache.ResolveEffectiveWaterHeight(cell, selected.Height, selected.RequiresCellHasWater);
        }
        return WorldRenderCache.ResolveEffectiveWaterHeight(cell, unlinkedDefault, unlinkedRequiresWater);
    }

    /// <summary>
    ///     The water height grass gates against. Fallout 3, New Vegas and Skyrim read GetWaterHeight off the loader's
    ///     path (New Vegas X360 TESTerrainLODManager::UpdateGrassForCell; Skyrim BGSGrassManager::AddCellGrass from
    ///     TES::UpdateCurrentGridCell and AddCellGrassTask::Run), so, as the binding verifier leans, after the
    ///     recompute: a kept cell's GetWaterHeight (in Fallout 3 and New Vegas the own world's DNAM water the rule
    ///     decided by, never BMT's drawn PNAM bit 3 route height, which owner call O-1 keeps for the drawn surface
    ///     alone), a dropped cell's -FLT_MAX (<see cref="float.MinValue" />, which the grass gate compares; never
    ///     null, which would plant every grass). Which value the engines' grass code reads is not
    ///     established (docs/formats/exterior-cell-water-20261027.md, SA-9). Oblivion's CreateGrass gates against
    ///     0x004CACE0, which the investigator reads as XCLW when CELL DATA bit 1 is set, else -FLT_MAX (not
    ///     independently verified: OB-GRASS X2, Open O-2), and BMT keeps its own route for it, as before (stated
    ///     approximation SA-7). Every other cell resolves as
    ///     <see cref="ResolveHeight" />.
    /// </summary>
    internal float? ResolveGrassWaterHeight(CellRecord cell, float? unlinkedDefault = null,
        bool unlinkedRequiresWater = false)
    {
        if (!cell.IsInterior && cell.WorldspaceFormId is { } id && Get(id) is { UsesHasWaterRule: true } selected)
        {
            if (_game == BethesdaGame.Oblivion)
            {
                return WorldRenderCache.ResolveEffectiveWaterHeight(cell, selected.Height,
                    selected.RequiresCellHasWater);
            }

            var decision = ApplyHasWaterRule(cell, selected);
            return decision.Dropped ? float.MinValue : decision.EngineHeight;
        }
        return ResolveHeight(cell, unlinkedDefault, unlinkedRequiresWater);
    }

    private static WorldWaterSelection WithHasWaterRule(WorldWaterSelection selection, WorldspaceRecord world,
        IReadOnlyDictionary<uint, WorldspaceRecord> worlds, BethesdaGame game)
    {
        if (game == BethesdaGame.Oblivion)
        {
            // GetWaterHeight: XCLW, else 0.0 in every world (0x004CACE0 -> 0x0041F870); no DNAM: the land at -2048.
            return selection with { UsesHasWaterRule = true, EngineDefaultHeight = 0f };
        }

        // Skyrim reads the end of the PNAM bit 0 chain; Fallout 3 and New Vegas the cell's own world (R6, R7).
        var (water, land) = EngineCellWater.WorldDefaults(world, worlds, game);
        return selection with { UsesHasWaterRule = true, EngineDefaultHeight = water, DefaultLandHeight = land };
    }

    /// <summary>
    ///     The has-water rule for one linked exterior cell. The decision compares GetWaterHeight as the engine computes
    ///     it; a kept cell draws its own XCLW as the engine holds it, else the world default: GetWaterHeight's in
    ///     Skyrim and Oblivion, and BMT's PNAM bit 3 route height in Fallout 3 and New Vegas (owner call O-1: 0
    ///     retail cells of the masters draw differently; stated).
    /// </summary>
    private HasWaterDecision ApplyHasWaterRule(CellRecord cell, WorldWaterSelection selected)
    {
        var cellWater = EngineCellWater.CellHeight(cell, _game);
        if ((cellWater ?? selected.EngineDefaultHeight) is not { } water ||
            WorldHeightNormalizer.IsNoWaterSentinel(water))
        {
            return default;
        }

        var landMinimum = EngineCellWater.LandMinimum(cell) ?? selected.DefaultLandHeight;
        if (!EngineCellWater.Keeps(landMinimum, water))
        {
            return new(null, true, null);
        }

        var drawn = cellWater ??
                    (_game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas ? selected.Height : water);
        return new(drawn is { } height && !WorldHeightNormalizer.IsNoWaterSentinel(height) ? height : null, false,
            water);
    }

    /// <summary>
    ///     A rule decision: the drawn height (null for none), whether the engine drops the water, and the
    ///     GetWaterHeight the rule compared (null when no rule applied), which the grass gate reads.
    /// </summary>
    private readonly record struct HasWaterDecision(float? Height, bool Dropped, float? EngineHeight);
}
