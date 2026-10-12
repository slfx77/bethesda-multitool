using System.Diagnostics;
using System.Globalization;
using BethesdaMultitool;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;

namespace BethesdaRendererProfiler;

/// <summary>
///     The headless export-tile route (<c>--capture-export-tile</c>, R1 instrument C0.3b). The World tab's 3D export
///     is otherwise reachable only from its Export tab. After the live loop has settled the scene at the requested
///     pose, this runs that tab's own pipeline (<c>WorldView3DControl.Profiler_RunProjectionExportAsync</c>: the
///     tab's inputs, settle loop, content broadphase, transparent-tile skip, tile saves and manifest) over the
///     exterior cells around the camera, then records every PNG it wrote with its SHA-256.
/// </summary>
internal sealed class ExportTileCapture(WorldView3DControl worldView, RendererProfilerOptions options)
{
    /// <summary>The most tiles one route run may plan; a wider window or a higher scale is refused before rendering.</summary>
    internal const int MaxTiles = 64;

    private static readonly Logger Log = Logger.Instance;

    /// <summary>
    ///     Runs the route on the UI thread and returns the process exit code: 0 when the export wrote at least one PNG
    ///     and every one was hashed, 1 otherwise. Emits one <c>capture-export-tile</c> event per PNG and one
    ///     <c>capture-export-tiles</c> summary.
    /// </summary>
    internal async Task<int> RunAsync()
    {
        var path = options.CaptureExportTilePath!;
        var manifestPath = ManifestPathFor(path);
        var pose = worldView.Profiler_CameraPose;
        var stopwatch = Stopwatch.StartNew();
        ExportCellWindow? window = null;
        try
        {
            // Hash only what this run writes: a leftover PNG or manifest at these paths would pass for new output.
            if (File.Exists(path) || File.Exists(manifestPath))
            {
                throw new InvalidOperationException(
                    $"'{path}' or its manifest '{manifestPath}' already exists; give every run a fresh output path.");
            }

            window = ExportCellWindow.CenteredOn(
                pose.Position.X, pose.Position.Y, worldView.Profiler_CellWorldSize, options.CaptureExportCells);
            var directory = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(directory);
            var inputs = await worldView.Profiler_RunProjectionExportAsync(
                options.CaptureExportProjection,
                options.CaptureExportDirection,
                options.CaptureExportScale,
                window.Value,
                MaxTiles,
                path,
                CancellationToken.None);

            // A tiled run lists what it saved in its manifest (a tile that drew only the clear is not saved); a
            // one-tile run writes the single PNG the tab writes.
            IReadOnlyList<ExportTileManifestEntry> tiles = inputs.TiledOutput
                ? ExportTileManifestReader.ReadTiles(await File.ReadAllTextAsync(manifestPath))
                : [new ExportTileManifestEntry(
                    0, 0, Path.GetFileName(path), inputs.Plan.ImageWidth, inputs.Plan.ImageHeight)];
            foreach (var tile in tiles)
            {
                await RecordTileAsync(Path.Combine(directory, tile.FileName), tile, inputs.TiledOutput);
            }

            var summary = SummaryFields(pose, window.Value, path);
            summary["success"] = tiles.Count > 0;
            summary["error"] = tiles.Count > 0
                ? null
                : "The export saved no tile: every tile drew only the transparent clear.";
            summary["manifestPath"] = inputs.TiledOutput ? manifestPath : null;
            AddInputs(summary, inputs);
            summary["tilesWritten"] = tiles.Count;
            summary["elapsedMilliseconds"] = stopwatch.ElapsedMilliseconds;
            RendererProfilerTrace.Event("capture-export-tiles", summary);

            var message = string.Format(
                CultureInfo.InvariantCulture,
                "[ExportTile] {0} PNG(s) of a {1} x {2} {3} plan over grid x {4}..{5}, y {6}..{7} in {8} ms -> {9}",
                tiles.Count,
                inputs.Plan.Cols,
                inputs.Plan.Rows,
                options.CaptureExportProjection,
                window.Value.MinGridX,
                window.Value.MaxGridX,
                window.Value.MinGridY,
                window.Value.MaxGridY,
                stopwatch.ElapsedMilliseconds,
                path);
            Log.Info(message);
            Console.WriteLine(message);
            return tiles.Count > 0 ? 0 : 1;
        }
        catch (Exception ex)
        {
            Log.Error("Export-tile route failed: {0}", ex);
            Console.Error.WriteLine($"[ExportTile] FAILED: {ex.GetType().Name}: {ex.Message}");
            try
            {
                var failure = window is { } failedWindow
                    ? SummaryFields(pose, failedWindow, path)
                    : RendererProfilerTrace.CameraPoseFields(pose);
                failure["success"] = false;
                failure["path"] = path;
                failure["phase"] = "plan-or-export";
                failure["errorType"] = ex.GetType().FullName;
                failure["error"] = ex.Message;
                failure["elapsedMilliseconds"] = stopwatch.ElapsedMilliseconds;
                RendererProfilerTrace.Event("capture-export-tiles", failure);
            }
            catch (Exception diagnosticException)
            {
                Console.Error.WriteLine($"[ExportTile] failure trace failed: {diagnosticException.Message}");
            }

            return 1;
        }
    }

    /// <summary>
    ///     The tab names the manifest <c>{name}_manifest.json</c> beside <c>{name}.png</c>
    ///     (<c>WorldView3DControl.RunProjectionExportAsync</c>); keep this in step with it.
    /// </summary>
    private static string ManifestPathFor(string path)
    {
        return Path.Combine(
            Path.GetDirectoryName(path) ?? "",
            Path.GetFileNameWithoutExtension(path) + "_manifest.json");
    }

    private static async Task RecordTileAsync(string tilePath, ExportTileManifestEntry tile, bool tiledOutput)
    {
        string pngSha256;
        long fileBytes;
        await using (var stream = File.OpenRead(tilePath))
        {
            fileBytes = stream.Length;
            pngSha256 = CaptureImageFingerprint.Compute(stream);
        }

        RendererProfilerTrace.Event("capture-export-tile", new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["success"] = true,
            ["source"] = "export-tab-pipeline",
            ["path"] = tilePath,
            ["row"] = tile.Row,
            ["column"] = tile.Column,
            ["pixelWidth"] = tile.Width,
            ["pixelHeight"] = tile.Height,
            ["pngSha256"] = pngSha256,
            ["fileBytes"] = fileBytes,
            ["tiledOutput"] = tiledOutput
        });
        Console.WriteLine(string.Format(
            CultureInfo.InvariantCulture,
            "[ExportTile] r{0} c{1} {2}x{3} pngSha256={4} {5}",
            tile.Row,
            tile.Column,
            tile.Width,
            tile.Height,
            pngSha256,
            tilePath));
    }

    private Dictionary<string, object?> SummaryFields(
        RendererProfilerCameraPose pose,
        ExportCellWindow window,
        string path)
    {
        var fields = RendererProfilerTrace.CameraPoseFields(pose);
        fields["path"] = path;
        fields["worldspace"] = worldView.Profiler_SelectedWorldspaceEditorId;
        fields["projection"] = options.CaptureExportProjection.ToString();
        fields["directionQuadrant"] = options.CaptureExportDirection;
        fields["scale"] = options.CaptureExportScale;
        fields["cells"] = options.CaptureExportCells;
        fields["windowMinGridX"] = window.MinGridX;
        fields["windowMaxGridX"] = window.MaxGridX;
        fields["windowMinGridY"] = window.MinGridY;
        fields["windowMaxGridY"] = window.MaxGridY;
        return fields;
    }

    private static void AddInputs(Dictionary<string, object?> fields, ProjectionExportInputs inputs)
    {
        var plan = inputs.Plan;
        fields["azimuthDeg"] = plan.Azimuth;
        fields["elevationDeg"] = plan.Elevation;
        fields["focusX"] = plan.Focus.X;
        fields["focusY"] = plan.Focus.Y;
        fields["focusZ"] = plan.Focus.Z;
        fields["orthoHalfHeight"] = plan.OrthoHalfHeight;
        fields["aspect"] = plan.Aspect;
        fields["tilesWide"] = plan.Cols;
        fields["tilesTall"] = plan.Rows;
        fields["tileWidth"] = plan.TileWidth;
        fields["tileHeight"] = plan.TileHeight;
        fields["imageWidth"] = plan.ImageWidth;
        fields["imageHeight"] = plan.ImageHeight;
        fields["tilesPlanned"] = plan.Cols * plan.Rows;
        fields["tiledOutput"] = inputs.TiledOutput;
        fields["zSpan"] = inputs.ZSpan;
        fields["windowCellCount"] = inputs.ContentCellCenters.Count;

        var exportOptions = inputs.Options;
        fields["showTerrain"] = exportOptions.ShowTerrain;
        fields["showReferences"] = exportOptions.ShowReferences;
        fields["showGrass"] = exportOptions.ShowGrass;
        fields["showWater"] = exportOptions.ShowWater;
        fields["showNavMesh"] = exportOptions.ShowNavMesh;
        fields["showCollision"] = exportOptions.ShowCollision;
        fields["showGrid"] = exportOptions.ShowGrid;
        fields["showDisabled"] = exportOptions.ShowDisabled;
        fields["showMarkers"] = exportOptions.ShowMarkers;
        fields["enableLighting"] = exportOptions.EnableLighting;
        fields["enableFog"] = exportOptions.EnableFog;
        fields["hiddenCategories"] = exportOptions.HiddenCategories
            .Select(static category => category.ToString())
            .Order(StringComparer.Ordinal)
            .ToArray();
    }
}
