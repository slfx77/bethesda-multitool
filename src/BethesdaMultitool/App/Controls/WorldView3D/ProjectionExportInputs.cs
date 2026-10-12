using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

namespace BethesdaMultitool;

/// <summary>
///     Everything one World-tab 3D export runs from besides its output path: the plan, the Export tab's include options,
///     the vertical span the per-tile cull covers, whether the run writes tiles plus a manifest or one stitched PNG, and
///     the centres of the cells the tile loop may find content in. <c>WorldView3DControl.PrepareProjectionExport</c>
///     builds it for both the Export tab and the profiler's export-tile route, so the two cannot export from
///     different inputs.
/// </summary>
/// <param name="Plan">Framing and tile grid.</param>
/// <param name="Options">The include and atmosphere choices read from the Export tab.</param>
/// <param name="ZSpan">Placed-object Z extent of the exported cells, with its margin.</param>
/// <param name="TiledOutput">True when the run writes per-tile PNGs plus a manifest instead of one PNG.</param>
/// <param name="ContentCellCenters">World-space centres of the exported cells.</param>
internal sealed record ProjectionExportInputs(
    Export3DPlan Plan,
    Export3DOptions Options,
    float ZSpan,
    bool TiledOutput,
    List<(float X, float Y)> ContentCellCenters);
