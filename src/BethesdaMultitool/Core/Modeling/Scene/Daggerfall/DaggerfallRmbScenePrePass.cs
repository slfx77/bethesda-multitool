namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     What the RMB scene's memory pre-pass counts (<see cref="DaggerfallRmbSceneMemory.Count" />): the totals Shared's gate
///     admits the item against, and the TEXTURE files each of the scene's two flat stores may read, from which the read
///     sizes the stores' allowances.
/// </summary>
/// <param name="Totals">The counts <see cref="DaggerfallSceneMemory.Estimate" /> takes.</param>
/// <param name="BlockFlatArchives">
///     Distinct TEXTURE files the drawn block-level flats (after the nature remap) and the scenery flats name.
/// </param>
/// <param name="SubBlockFlatArchives">Distinct TEXTURE files the drawn sub-block flats name.</param>
/// <param name="HasGround">Whether any placed block has a drawable ground tile, so the scene reads its ground set.</param>
internal sealed record DaggerfallRmbScenePrePass(
    DaggerfallScenePrePass Totals,
    int BlockFlatArchives,
    int SubBlockFlatArchives,
    bool HasGround);
