using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool;

/// <summary>
///     Runtime evidence emitted when the profiler replaces only the water visibility set with a
///     single retail-authored CELL. The underlying terrain remains the ordinary selected-worldspace
///     renderer input, so its height range proves that the opaque scene has geometry below the plane.
/// </summary>
internal sealed record WorldView3DProfilerSyntheticWaterFixture(
    uint SourceCellFormId,
    int GridX,
    int GridY,
    uint WaterFormId,
    string? WaterEditorId,
    float PlaneHeight,
    float TerrainMinimumHeight,
    float TerrainMaximumHeight,
    int TerrainSamplesBelowPlane);

public sealed partial class WorldView3DControl
{
    /// <summary>Actual device sample count used by live and offscreen scene targets.</summary>
    internal int Profiler_SceneSampleCount => _gpu12?.SceneSampleCount ?? 1;

    /// <summary>
    ///     Installs the bounded positive WATER001 fixture without replacing the retail scene. The
    ///     terrain/reference renderers keep their normal WastelandNV data; only WaterRenderer12 gets
    ///     a one-cell dictionary and no broad spatial index. Every source invariant is checked before
    ///     mutation so a changed master fails the profiler scenario instead of silently weakening it.
    /// </summary>
    internal WorldView3DProfilerSyntheticWaterFixture? Profiler_ApplyFnvWater001SyntheticFixture(
        string worldspaceEditorId,
        uint sourceCellFormId,
        int gridX,
        int gridY,
        uint waterFormId,
        float planeHeight)
    {
        if (_data?.Game != BethesdaGame.FalloutNewVegas ||
            _water is null ||
            _selectedInterior is not null ||
            !float.IsFinite(planeHeight))
        {
            return null;
        }

        var worldspace = _data.Worldspaces.FirstOrDefault(candidate =>
            string.Equals(candidate.EditorId, worldspaceEditorId, StringComparison.OrdinalIgnoreCase));
        var sourceCell = worldspace?.Cells.FirstOrDefault(candidate => candidate.FormId == sourceCellFormId);
        if (worldspace is null ||
            sourceCell is null ||
            sourceCell.GridX != gridX ||
            sourceCell.GridY != gridY ||
            sourceCell.WaterFormId != waterFormId ||
            sourceCell.WaterHeight is not { } authoredPlaneHeight ||
            !float.IsFinite(authoredPlaneHeight) ||
            MathF.Abs(authoredPlaneHeight - planeHeight) > 0.001f ||
            sourceCell.Heightmap is null ||
            !_data.WatersByFormId.TryGetValue(waterFormId, out var water))
        {
            return null;
        }

        var appearance = WaterAppearance.FromWaterRecord(water);
        if (appearance is null ||
            appearance.IsLava ||
            !appearance.Surface.HasAuthoredClassicRefractionInputs)
        {
            return null;
        }

        var terrainMinimum = float.PositiveInfinity;
        var terrainMaximum = float.NegativeInfinity;
        var terrainSamplesBelowPlane = 0;
        foreach (var height in sourceCell.Heightmap.CalculateHeights())
        {
            if (!float.IsFinite(height))
            {
                continue;
            }

            terrainMinimum = MathF.Min(terrainMinimum, height);
            terrainMaximum = MathF.Max(terrainMaximum, height);
            if (height < planeHeight)
            {
                terrainSamplesBelowPlane++;
            }
        }

        if (!float.IsFinite(terrainMinimum) ||
            !float.IsFinite(terrainMaximum) ||
            terrainSamplesBelowPlane == 0)
        {
            return null;
        }

        var selection = WaterAppearanceSelectionResolver.Resolve(
            sourceCell,
            worldspace,
            _data.WatersByFormId, _data.Game, worldWaterCatalog: _data.WaterCatalog);
        if (selection.WaterFormId != waterFormId || selection.Water is null)
        {
            return null;
        }

        // Do not replace _cellGridLookup or _spatialIndex: terrain and references must still render
        // the ordinary opaque retail scene. Passing a null water spatial index is intentional; it
        // makes WaterRenderer12 build exactly one generated packet from this dictionary.
        var syntheticCell = sourceCell with
        {
            WaterHeight = planeHeight,
            WaterFormId = waterFormId
        };
        var syntheticWaterCells = new Dictionary<(int gx, int gy), CellRecord>
        {
            [(gridX, gridY)] = syntheticCell
        };
        _water.LoadData(
            syntheticWaterCells,
            worldspaceDefaultWaterHeight: null,
            spatialIndex: null,
            appearance: appearance,
            normalMapBindlessIndices: ResolveWaterNormalIndices(appearance));
        _water.SetFnvWater001WaterTypeContext(waterFormId, selection.WorldWater?.WaterFormId);

        // Profiler_CaptureSceneAsync refreshes the camera CELL material before rendering. Pinning the
        // same retained selection lets that refresh take its no-change path and preserve this one-cell
        // geometry fixture while keeping the capture's WATR/CELL telemetry fully retail-authored.
        _waterAppearanceSelection = selection;
        _boundWaterAppearanceFormId = selection.WaterFormId;
        _hasBoundWaterAppearance = true;

        return new WorldView3DProfilerSyntheticWaterFixture(
            sourceCell.FormId,
            gridX,
            gridY,
            waterFormId,
            water.EditorId,
            planeHeight,
            terrainMinimum,
            terrainMaximum,
            terrainSamplesBelowPlane);
    }

    // Profiler export-tile route (BethesdaRendererProfiler --capture-export-tile) ---------------------------------

    /// <summary>
    ///     Profiler hook: runs the Export tab's own export, <see cref="RunProjectionExportAsync" /> with its settle loop,
    ///     content broadphase, transparent-tile skip, tile saves and manifest, over the active worldspace's cells inside
    ///     <paramref name="window" />. The inputs come from <see cref="PrepareProjectionExport" /> with the panel's
    ///     include options and the tab's default tiled output, and the live loop is detached and the GPU drained first,
    ///     exactly as <see cref="ExportRun_Click" /> does. UI thread only. Throws <see cref="InvalidOperationException" />
    ///     where the tab could not export either, or when the plan exceeds <paramref name="maxTiles" />.
    /// </summary>
    internal async Task<ProjectionExportInputs> Profiler_RunProjectionExportAsync(
        ProjectionMode mode,
        int directionQuadrant,
        float scale,
        ExportCellWindow window,
        int maxTiles,
        string basePath,
        CancellationToken ct)
    {
        if (_data is null)
        {
            throw new InvalidOperationException("No data is loaded.");
        }

        if (!CanRenderProjectionExport)
        {
            throw new InvalidOperationException("The D3D12 export renderer is not ready.");
        }

        if (_selectedInterior is not null)
        {
            throw new InvalidOperationException("3D export covers exterior worldspaces; an interior is selected.");
        }

        if (mode == ProjectionMode.None)
        {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, "The perspective view has no export route.");
        }

        var cells = GetSelectedWorldspaceCells(_data).Cells
            .Where(c => c.GridX is int gridX && c.GridY is int gridY && window.Contains(gridX, gridY))
            .ToList();
        if (cells.Count == 0)
        {
            throw new InvalidOperationException(
                "No exterior cell of the active worldspace lies inside the export window.");
        }

        // The Export tab's default output: its "Tiled" box starts checked (WorldView3DExportPanel.xaml).
        var inputs = PrepareProjectionExport(cells, mode, directionQuadrant, scale, tiledRequested: true);
        var plannedTiles = (long)inputs.Plan.Cols * inputs.Plan.Rows;
        if (plannedTiles > maxTiles)
        {
            throw new InvalidOperationException(string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "The export plan has {0} tiles ({1} x {2}); the route renders at most {3}. Narrow the window or " +
                "lower the scale.",
                plannedTiles,
                inputs.Plan.Cols,
                inputs.Plan.Rows,
                maxTiles));
        }

        // As ExportRun_Click: the export records on the shared command recorder, so detach the live loop and drain
        // the GPU before the first tile. The progress controller is the tab's own; it is never shown.
        var progress = new ExportProgressController(XamlRoot);
        DetachRenderLoop();
        try
        {
            _commandRecorder12?.WaitForGpuIdle();
            await RunProjectionExportAsync(
                inputs.Plan, inputs.Options, basePath, inputs.ZSpan, inputs.TiledOutput,
                inputs.ContentCellCenters, progress, ct);
        }
        finally
        {
            AttachRenderLoop();
        }

        return inputs;
    }
}
