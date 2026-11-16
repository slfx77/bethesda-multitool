// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Core.WorldData.Detail;

namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>Detached native terrain pixels and the source/draw evidence captured before resource retirement.</summary>
/// <param name="Image">RGBA pixels with an opaque neutral background.</param>
/// <param name="TerrainCells">Selected visible cells verified against completed native cell draws.</param>
/// <param name="TerrainQuadrants">Visible source quadrants; the renderer draws contiguous ranges, not one call per quadrant.</param>
/// <param name="TextureCount">Distinct resident diffuse/normal entries actually required by the selected cells.</param>
/// <param name="TextureReads">Original asset reads observed by the native texture resolver.</param>
/// <param name="IsSoftwareAdapter">Whether the existing native device selected WARP.</param>
/// <param name="ImageSpace">Actual display parameters and the source selected at the projection focus.</param>
internal sealed record WorldTerrainCaptureResult(SpriteResult Image, int TerrainCells, int TerrainQuadrants,
    int TextureCount, IReadOnlyList<AssetSelectionReceipt> TextureReads, bool IsSoftwareAdapter, WorldTerrainImageSpace ImageSpace)
{
    /// <summary>Present only when the command also requested native placed geometry.</summary>
    internal WorldReferenceCaptureResult? References { get; init; }

    /// <summary>Present only for explicitly requested CELL water; describes the orthographic export path.</summary>
    internal WorldWaterCaptureResult? Water { get; init; }

    /// <summary>
    ///     The Performance values the run resolved from <c>--detail</c> (design PERF-PRESETS 4), printed as its detail
    ///     receipt line (<see cref="DetailReceipt.Line" />); set by the command, null only before it is.
    /// </summary>
    internal ResolvedViewerDetail? Detail { get; init; }

    /// <summary>
    ///     Present only for <c>--view perspective</c> (FO76-GROUND-CLI design D6): the ground grids' figures. In that
    ///     variant <see cref="TerrainCells" /> and <see cref="TerrainQuadrants" /> are 0 (no near cell is drawn) and
    ///     <see cref="TextureCount" /> is 0, since the shared texture resolver exposes no resident count; its reads are
    ///     in <see cref="TextureReads" />.
    /// </summary>
    internal WorldTerrainGridsCaptureResult? Grids { get; init; }
}
