// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>Resolved terrain display grade and its retained source identity.</summary>
/// <param name="Settings">Existing native display-pass parameters.</param>
/// <param name="FormId">Selected IMGS identity, if one resolved.</param>
/// <param name="EditorId">Retained IMGS editor name.</param>
/// <param name="Source">Neutral, explicit, CELL, WRLD, inherited WRLD or game-default route.</param>
/// <param name="FocusCellFormId">CELL at the projection focus, if retained.</param>
/// <param name="UsesBuiltInDefault">Whether the selected route uses built-in family values instead of an IMGS record.</param>
internal sealed record WorldTerrainImageSpace(GpuTonemapSettings Settings, uint? FormId, string? EditorId,
    string Source, uint? FocusCellFormId, bool UsesBuiltInDefault);
