// SPDX-License-Identifier: 0BSD
namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>Actual bounded CELL-water draws and material readiness, without a perspective or game-parity claim.</summary>
/// <param name="AdmittedCells">Surfaces kept by the production catalogue and spatial index inside the requested region.</param>
/// <param name="DrawnCells">Surfaces actually submitted by the completed native water pass.</param>
/// <param name="TextureCount">Distinct authored textures whose successful residency was required before readback.</param>
/// <param name="Pipeline">Actual water renderer pipeline telemetry.</param>
/// <param name="Technique">Actual water technique, including its orthographic fallback.</param>
/// <param name="Limitation">Renderer-reported limitations of the selected technique.</param>
internal sealed record WorldWaterCaptureResult(int AdmittedCells, int DrawnCells, int TextureCount,
    string? Pipeline, string? Technique, string? Limitation);
