using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.WorldData;

/// <summary>
///     The engines' exterior has-water rule for Fallout 3, New Vegas, Skyrim and Oblivion
///     (docs/formats/exterior-cell-water-20261027.md; read and emulated, binding verifier). CELL Load forces has-water
///     on for every exterior cell (New Vegas X360 0x8238894C, Skyrim 0x005122B4, Oblivion 0x004CD6F5; a cell created
///     for a CELL-less grid too; the Fallout 3 and New Vegas PC CELL Load Inferred the same), so the stored DATA bit
///     decides nothing. After LoadVertices the loaders keep it iff the minimum of the WHOLE LAND the cell loaded,
///     culled quadrants included, is strictly below GetWaterHeight(); equality and NaN are dry, and GetWaterHeight is
///     -FLT_MAX once the bit is clear (Fallout 3 0x005CD64D..0x005CD6B9, New Vegas 0x005286D0..0x00528763, Skyrim
///     0x0044B5CF..0x0044B62B and 1.9.32 0x004B4456..0x004B44C1, Oblivion 0x004442A9..0x004442DC). The land cull never
///     reads or writes the water and the engine keeps one has-water bit a cell, so a kept cell's hidden quadrants show
///     water: Skyrim's one surface covers the cell (measured), Oblivion's grid-slot water is Inferred to, and Fallout 3
///     and New Vegas draw auto-water polygons over the land below the plane, which BMT draws as one quad.
/// </summary>
internal static class EngineCellWater
{
    /// <summary>
    ///     TESWorldSpace::InitializeData's default land height without a DNAM, and Oblivion's always (0x004C474E).
    /// </summary>
    internal const float DefaultLandHeightWithoutDnam = -2048f;

    /// <summary>2^31: Skyrim's XCLW load and GetWaterHeight bound (1.9.32 0x01087AB0, TESV.map 0x0139D284).</summary>
    private const float SkyrimCellWaterBound = 2147483648f;

    /// <summary>TESWorldSpace::GetParentWorld(PU_LAND)'s flag: WRLD PNAM bit 0.</summary>
    private const ushort ParentUseLandFlag = 0x0001;

    /// <summary>Whether <paramref name="game" /> decides its exterior water by this rule.</summary>
    internal static bool AppliesTo(BethesdaGame game)
    {
        return game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas or BethesdaGame.Skyrim or
            BethesdaGame.Oblivion;
    }

    /// <summary>
    ///     The cell's water height as the engine holds it after CELL Load, or null when GetWaterHeight takes the world
    ///     default. From <see cref="CellRecord.StoredWaterHeight" />: Fallout 3 and New Vegas use XCLW unless it is
    ///     exactly FLT_MAX (NaN kept: dry); Skyrim rounds a value below 2^31 (<see cref="SkyrimStoredHeight" />) and
    ///     defaults anything else, NaN included (TESV.map 0x00516631..0x00516641, 1.9.32 0x004C0710..0x004C0743);
    ///     Oblivion uses XCLW as stored (0x004CACE0). A cell without the raw float (a runtime-only dump cell, a
    ///     synthetic record) falls back to the normalized <see cref="CellRecord.WaterHeight" />, whose sentinel means
    ///     none.
    /// </summary>
    internal static float? CellHeight(CellRecord cell, BethesdaGame game)
    {
        if (cell.StoredWaterHeight is not { } stored)
        {
            return cell.WaterHeight is { } normalized && !WorldHeightNormalizer.IsNoWaterSentinel(normalized)
                ? normalized
                : null;
        }

        return game switch
        {
            // The comparison is false for NaN, which then takes the world default.
            BethesdaGame.Skyrim => stored < SkyrimCellWaterBound ? SkyrimStoredHeight(stored) : null,
            BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas =>
                BitConverter.SingleToUInt32Bits(stored) == WorldHeightNormalizer.NoWaterSentinelBits ? null : stored,
            _ => stored
        };
    }

    /// <summary>
    ///     Skyrim 1.9.32's XCLW load conversion (0x004C4A9C..0x004C4AD2 -> 0x00455920, emulated on 17 inputs under both
    ///     x87 control words): t = the truncation cvttsd2si gives (int.MinValue outside int), plus 1 when value - t is
    ///     at least 0.5, stored as a float. So 10623.6 -> 10624, -5050.7 -> -5050, 0.5 -> 1, and -FLT_MAX and -2^31 ->
    ///     -2147483648 (below every land: dry). Only for a value below 2^31; the subtraction is exact in double.
    /// </summary>
    internal static float SkyrimStoredHeight(float value)
    {
        double exact = value;
        var truncated = exact >= int.MinValue ? (long)Math.Truncate(exact) : int.MinValue;
        return exact - truncated >= 0.5 ? truncated + 1 : truncated;
    }

    /// <summary>
    ///     The world whose DNAM Skyrim's GetDefaultWaterHeight and GetDefaultLandHeight read: GetParentWorld(PU_LAND)
    ///     walked while a world has PNAM bit 0 and a resolved parent (TESV.map 0x00554530 / 0x005544F0, 1.9.32
    ///     0x004F0930), the walk CellLinkageHandler.FindParentLandSource makes for the land. A WNAM cycle, which the
    ///     engine never leaves, gives <paramref name="world" /> itself (stated).
    /// </summary>
    internal static WorldspaceRecord SkyrimDefaultSource(WorldspaceRecord world,
        IReadOnlyDictionary<uint, WorldspaceRecord> byFormId)
    {
        var visited = new HashSet<uint> { world.FormId };
        var current = world;
        while ((current.ParentUseFlags.GetValueOrDefault() & ParentUseLandFlag) != 0 &&
               current.ParentWorldspaceFormId is { } parentId &&
               byFormId.TryGetValue(parentId, out var parent))
        {
            if (!visited.Add(parent.FormId))
            {
                return world;
            }

            current = parent;
        }

        return current;
    }

    /// <summary>
    ///     GetWaterHeight's world default and CreateLandscape's default land height for a cell of
    ///     <paramref name="world" />, as the has-water rule reads them: Fallout 3 and New Vegas the world's own DNAM,
    ///     Skyrim the DNAM at the end of the PNAM bit 0 chain (<see cref="SkyrimDefaultSource" />); a missing water
    ///     0.0, a missing or non-finite land height <see cref="DefaultLandHeightWithoutDnam" />. Not for Oblivion.
    /// </summary>
    internal static (float Water, float Land) WorldDefaults(WorldspaceRecord world,
        IReadOnlyDictionary<uint, WorldspaceRecord> byFormId, BethesdaGame game)
    {
        var owner = game == BethesdaGame.Skyrim ? SkyrimDefaultSource(world, byFormId) : world;
        return (owner.DefaultWaterHeight ?? 0f,
            owner.DefaultLandHeight is { } land && float.IsFinite(land) ? land : DefaultLandHeightWithoutDnam);
    }

    /// <summary>
    ///     Whether the engine keeps <paramref name="cell" />'s water: GetWaterHeight (<see cref="CellHeight" />, else
    ///     <paramref name="defaultWater" />; the FLT_MAX sentinel is none) strictly above the lowest height it holds
    ///     (<see cref="LandMinimum" />, else <paramref name="defaultLandHeight" />). The decision
    ///     WorldWaterCatalog.ApplyHasWaterRule makes, for callers without a catalog (the land cull).
    /// </summary>
    internal static bool KeepsWater(CellRecord cell, float defaultWater, float defaultLandHeight, BethesdaGame game)
    {
        var water = CellHeight(cell, game) ?? defaultWater;
        return !WorldHeightNormalizer.IsNoWaterSentinel(water) &&
               Keeps(LandMinimum(cell) ?? defaultLandHeight, water);
    }

    /// <summary>
    ///     The lowest height the cell holds: its <see cref="CellRecord.Heightmap" /> (CreateLandscape's plane
    ///     included), else its runtime mesh's reconstructed grid, the heights DecodedTerrainCell draws
    ///     (ToLandHeightmap stores them unchanged as ExactHeights); null when it holds none or the mesh does not
    ///     reconstruct. NegativeInfinity for a non-finite height: unknown, so the water is kept (stated; the engine's
    ///     behavior with a NaN height is not read).
    /// </summary>
    internal static float? LandMinimum(CellRecord cell)
    {
        return cell.Heightmap is { } heights
            ? heights.CalculateMinimumHeight()
            : MinimumOf(cell.RuntimeTerrainMesh?.TryReconstructHeightGrid()?.Heights);
    }

    /// <summary>
    ///     The loaders' test: strictly below, NaN dry (Fallout 3 PC comiss; New Vegas PC and TESV.map fcompp; Skyrim
    ///     1.9.32 and Oblivion fcomp; emulated).
    /// </summary>
    internal static bool Keeps(float landMinimum, float waterHeight)
    {
        return landMinimum < waterHeight;
    }

    private static float? MinimumOf(float[,]? heights)
    {
        if (heights is null || heights.Length == 0)
        {
            return null;
        }

        var lowest = float.PositiveInfinity;
        foreach (var height in heights)
        {
            if (!float.IsFinite(height))
            {
                return float.NegativeInfinity;
            }

            if (height < lowest)
            {
                lowest = height;
            }
        }

        return lowest;
    }
}
