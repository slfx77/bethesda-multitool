// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Assets;

namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>Settled placed-object coverage, including explicit failures rather than a false completeness claim.</summary>
/// <param name="Drawn">References submitted by the native renderer.</param>
/// <param name="MissingModels">Unresolvable model paths after streaming settled.</param>
/// <param name="Reads">Observed mesh and texture reads before source retirement.</param>
/// <param name="OmittedWaterMeshes">Placements with water geometry assigned to the separate, uncaptured water pass.</param>
internal sealed record WorldReferenceCaptureResult(int Drawn, IReadOnlyList<string> MissingModels,
    IReadOnlyList<AssetSelectionReceipt> Reads, int OmittedWaterMeshes);
