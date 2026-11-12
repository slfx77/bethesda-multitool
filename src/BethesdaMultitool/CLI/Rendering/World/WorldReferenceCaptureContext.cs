// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.SpeedTree;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Effects;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.Detail;

namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>Detached source metadata for the existing native placed-object pipeline.</summary>
/// <param name="Cache">Selected material, visibility and actor bindings; cells are baked lazily.</param>
/// <param name="PrimaryPath">Original plugin used to resolve the actor service's game context.</param>
/// <param name="Meshes">Ordered, exact-only mesh mounts.</param>
/// <param name="Textures">Ordered texture mounts shared with terrain.</param>
/// <param name="TreeLeaves">Authored TREE leaf bindings.</param>
/// <param name="TreeDimming">Authored TREE canopy dimming.</param>
/// <param name="FlameForms">Oblivion's FlameNode STAT table (design OB-FIRE2), or null in every other game.</param>
internal sealed record WorldReferenceCaptureContext(WorldRenderCache Cache, string PrimaryPath,
    AssetSourcePlan Meshes, AssetSourcePlan Textures, IReadOnlyDictionary<string, string> TreeLeaves,
    IReadOnlyDictionary<string, SpeedTreeDimming> TreeDimming, OblivionFlameForms? FlameForms = null)
{
    /// <summary>Bounded render buckets, including persistent placements routed by position.</summary>
    internal required Dictionary<(int X, int Y), CellRecord> Cells { get; init; }

    /// <summary>
    ///     The Performance values the command resolved once from <c>--detail</c> for this source's game (design
    ///     PERF-PRESETS 2.4) and prints as its receipt; the capture sets Merged models from them.
    /// </summary>
    internal required ResolvedViewerDetail Detail { get; init; }
}
