namespace BethesdaMultitool.Core.WorldData.ObjectLod;

/// <summary>
///     The object LOD distance settings (FO76-OBJLOD claim E2, Read). Fallout 4 1.10.155's TerrainManager Setting objects
///     hold these defaults (fBlockLevel0Distance 0x1437498B0, fBlockLevel1Distance 0x1437498C8, fBlockLevel2Distance
///     0x1437498E0, fBlockMaximumDistance 0x1437498F8, fTreeLoadDistance 0x143749910, fSplitDistanceMult 0x143749898), and
///     Fallout76.exe's <c>.data</c> file bytes hold the same six values (its Setting layout, value at name - 0x10, is
///     Inferred). <c>BGSTerrainNode::RefreshSettings</c> (0x1407C7060) caches the four distances SQUARED in float32
///     (mulss at 0x1407C708A, 0x1407C708E, 0x1407C70B6 and 0x1407C70C0 into 0x145A54550..0x145A5455C) and the split
///     multiplier unsquared (0x145A54564, the verifier's correction K3). No INI is read: the defaults stand (SA-5,
///     Assumed).
/// </summary>
/// <param name="Level0Distance">fBlockLevel0Distance:TerrainManager, the level 8 split distance.</param>
/// <param name="Level1Distance">fBlockLevel1Distance:TerrainManager, the level 16 split distance.</param>
/// <param name="Level2Distance">fBlockLevel2Distance:TerrainManager, the level 32 split distance.</param>
/// <param name="MaximumDistance">fBlockMaximumDistance:TerrainManager, the load distance.</param>
/// <param name="TreeLoadDistance">fTreeLoadDistance:TerrainManager; cached, its role Open, not used by BMT.</param>
/// <param name="SplitDistanceMultiplier">
///     fSplitDistanceMult:TerrainManager; read only by ShouldSplitTerrain and GetSplitDistanceSq (terrain), not by the
///     object split, so not used by BMT's object selection.
/// </param>
internal sealed record ObjectLodDistanceSettings(
    float Level0Distance,
    float Level1Distance,
    float Level2Distance,
    float MaximumDistance,
    float TreeLoadDistance,
    float SplitDistanceMultiplier)
{
    /// <summary>The six defaults Fallout 4 1.10.155 and Fallout76.exe both store.</summary>
    public static ObjectLodDistanceSettings Default { get; } = new(14336f, 27876f, 83232f, 161232f, 25000f, 0.75f);

    /// <summary>The level 8 threshold squared in float32 (205,520,896, exact).</summary>
    public float Level0Squared => SquareFloat32(Level0Distance);

    /// <summary>The level 16 threshold squared in float32 (777,071,360; the exact square is 777,071,376).</summary>
    public float Level1Squared => SquareFloat32(Level1Distance);

    /// <summary>The level 32 threshold squared in float32 (6,927,565,824, exact).</summary>
    public float Level2Squared => SquareFloat32(Level2Distance);

    /// <summary>The load distance squared in float32 (25,995,757,568; the exact square is 25,995,757,824).</summary>
    public float MaximumSquared => SquareFloat32(MaximumDistance);

    /// <summary>
    ///     The squared split threshold of a level, as <c>BGSTerrainNode::ShouldSplitObjects</c> (0x1407C72E0) loads it:
    ///     L0² for 8 (0x1407C73A7), L1² for 16 (0x1407C739D), L2² for 32 (0x1407C7393), and none for any other level (the
    ///     function returns false: "false otherwise", claim E3).
    /// </summary>
    /// <param name="level">A node level in cells.</param>
    /// <returns>The float32 squared threshold, or null.</returns>
    public float? ThresholdSquaredFor(int level)
    {
        return level switch
        {
            8 => Level0Squared,
            16 => Level1Squared,
            32 => Level2Squared,
            _ => null
        };
    }

    /// <summary>A float32 product, as the mulss in RefreshSettings computes it (never a double square).</summary>
    private static float SquareFloat32(float value)
    {
        var product = value * value;
        return product;
    }
}
