using System.CommandLine;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using BethesdaMultitool.Core.Formats.Esm.Land;
using BethesdaMultitool.Core.Formats.Esm.Land.Btd;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.WorldData.ObjectLod;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;

namespace BethesdaMultitool.CLI.Commands.Analysis;

/// <summary>
///     <c>world lod</c>: a windowless census of one world's object LOD from its mesh archives alone (no plugin is loaded,
///     so it runs without the master): the <c>.lod</c> grid, the blocks per archive and level with the refused names and
///     the orphans, every instanced block decoded once (instances, transforms, distinct meshes, (mesh, binding) variants,
///     unresolved resource IDs and resolved paths whose hashes do not re-compute to their triple), and with --x and --y
///     the selection a camera at that cell's center makes. With --terrain (and --x and --y) it also prints the five
///     terrain grids Fallout 76 draws there, from the loose <c>Terrain\&lt;world&gt;.btd</c> and the <c>.lod</c> grid
///     (FO76-CLIPMAP-DRAW design r2 9.1, <see cref="TerrainGrids" />): per grid its center, window, texel origin, drawn
///     edges, patches, the patches wholly and partly past the file, the reach past each file edge and the blocks a full
///     fill reads, each grid's window read once through <see cref="BtdFile.ReadLevelWindow" />. No camera is applied
///     (the game's no-camera state: every row full, the level-4 clamp), so the view cut is not printed; the report says
///     so.
/// </summary>
internal static class WorldLodCommand
{
    /// <summary>The JSON schema written by --json and -o without --terrain (unchanged by the terrain grids).</summary>
    internal const string Schema = "bmt.world-lod/1";

    /// <summary>
    ///     The JSON schema of a document that carries the <c>terrain</c> object: /1 plus <c>terrain</c>, which holds
    ///     the five grids (/3; /2 held the November 11 terrain ring, which the grids replace).
    /// </summary>
    internal const string TerrainSchema = "bmt.world-lod/3";

    /// <summary>The line the terrain report prints, and its JSON states, for the camera it does not apply.</summary>
    internal const string NoCameraLine = "no camera applied: the view cut is not printed";

    private const float CellSize = 4096f;

    /// <summary>Creates the command.</summary>
    /// <returns>The <c>lod</c> subcommand of <c>world</c>.</returns>
    internal static Command Create()
    {
        var command = new Command("lod", CliText.Get("Cli_WorldLod_Help"));
        var input = new Argument<string>("input") { Description = CliText.Get("Cli_WorldLod_Input") };
        // ExactlyOne, stated (as the tree did for --radius-cells): a bare value option followed by another option is
        // a parse error, never a silent default, and the terrain options' parse test does not rest on a default.
        var world = new Option<string>("-w", "--worldspace")
        {
            Required = true,
            Description = CliText.Get("Cli_WorldLod_World"),
            Arity = ArgumentArity.ExactlyOne
        };
        var x = new Option<int?>("--x")
        {
            Description = CliText.Get("Cli_WorldLod_X"),
            Arity = ArgumentArity.ExactlyOne
        };
        var y = new Option<int?>("--y")
        {
            Description = CliText.Get("Cli_WorldLod_Y"),
            Arity = ArgumentArity.ExactlyOne
        };
        var json = new Option<bool>("--json") { Description = CliText.Get("Cli_WorldLod_Json") };
        var output = new Option<string?>("-o", "--output")
        {
            Description = CliText.Get("Cli_WorldLod_Output"),
            Arity = ArgumentArity.ExactlyOne
        };
        var terrain = new Option<bool>("--terrain") { Description = CliText.Get("Cli_WorldLod_Terrain") };
        command.Arguments.Add(input);
        foreach (var option in new Option[] { world, x, y, json, output, terrain })
        {
            command.Options.Add(option);
        }

        command.SetAction((parsed, token) => ExecuteAsync(parsed.GetValue(input)!, parsed.GetValue(world)!,
            parsed.GetValue(x), parsed.GetValue(y), parsed.GetValue(json), parsed.GetValue(output), Console.Out,
            Console.Error, token, parsed.GetValue(terrain)));
        return command;
    }

    /// <summary>Runs the census.</summary>
    /// <param name="input">A Data folder, or a file inside one (its folder is used).</param>
    /// <param name="worldEditorId">The world's exact EditorID (ASCII case ignored, never a substring).</param>
    /// <param name="cellX">The camera cell X, with <paramref name="cellY" />.</param>
    /// <param name="cellY">The camera cell Y, with <paramref name="cellX" />.</param>
    /// <param name="json">Write the JSON to standard output instead of the text report.</param>
    /// <param name="output">A new JSON file; an existing one is never overwritten.</param>
    /// <param name="stdout">Standard output.</param>
    /// <param name="stderr">Standard error.</param>
    /// <param name="token">Cancellation.</param>
    /// <param name="terrain">
    ///     Also print the five terrain grids at the cell's center (needs --x and --y and the loose terrain file).
    /// </param>
    /// <returns>
    ///     0; 1 for a bad argument, no <c>.lod</c>, no terrain file with --terrain, a Starfield-style terrain file, a
    ///     terrain block that fails to decode (nothing is printed then), or a read failure; 130 when canceled.
    /// </returns>
    internal static async Task<int> ExecuteAsync(string input, string worldEditorId, int? cellX, int? cellY, bool json,
        string? output, TextWriter stdout, TextWriter stderr, CancellationToken token, bool terrain = false)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(worldEditorId))
            {
                throw new ArgumentException("-w needs the world's exact EditorID.");
            }

            if (cellX.HasValue != cellY.HasValue)
            {
                throw new ArgumentException("--x and --y are given together or not at all.");
            }

            if (terrain && !cellX.HasValue)
            {
                throw new ArgumentException("--terrain needs --x and --y (the grids are placed at that cell).");
            }

            if (output is not null && (File.Exists(output) || Directory.Exists(output)))
            {
                throw new IOException("Output already exists: " + output);
            }

            string? directory = null;
            if (File.Exists(input))
            {
                directory = Path.GetDirectoryName(Path.GetFullPath(input));
            }
            else if (Directory.Exists(input))
            {
                directory = Path.GetFullPath(input);
            }

            if (directory is null)
            {
                throw new ArgumentException("No such file or folder: " + input);
            }

            var archives = BsaDiscovery.DiscoverInDirectory(directory).MeshesBsaPaths;
            using var index = ObjectLodArchiveIndex.Open(archives, worldEditorId, out var absence, token);
            if (index is null)
            {
                await stderr.WriteLineAsync("world lod: " + absence).ConfigureAwait(false);
                return 1;
            }

            // One camera point for the object selection and the terrain grids: the cell's center (the grids take it
            // through TerrainClipmapFrame.AtCellCenter, the same point in double).
            Vector2? camera = cellX is { } cameraCellX && cellY is { } cameraCellY
                ? CellCenter(cameraCellX, cameraCellY)
                : null;
            TerrainGrids? grids = null;
            if (terrain && cellX is { } tx && cellY is { } ty)
            {
                // The Data folder is the one the archives came from (BsaDiscovery falls through to an install root's
                // Data folder), and on a case-sensitive host the file is matched ignoring case, as the .lod is (review
                // CLI-1).
                var dataDirectory = Path.GetDirectoryName(index.SettingsArchivePath) ?? directory;
                var loosePath = BtdTerrainInjector.LooseBtdPath(dataDirectory, worldEditorId);
                var btdPath = HostPath.TryResolveExisting(dataDirectory, Path.GetRelativePath(dataDirectory, loosePath));
                if (btdPath is null || !File.Exists(btdPath))
                {
                    await stderr.WriteLineAsync("world lod: no terrain file " + loosePath +
                                                " (--terrain reads the loose Terrain\\<world>.btd of the Data folder that holds the archives)")
                        .ConfigureAwait(false);
                    return 1;
                }

                // Strict, as GetRequiredExactHeights: a block that fails to decode is never printed as ground at -700.
                grids = TerrainGrids.Read(btdPath, index.Settings, tx, ty, token);
                if (grids.FailedBlocks > 0)
                {
                    await stderr.WriteLineAsync("world lod: " + grids.FailureText()).ConfigureAwait(false);
                    return 1;
                }
            }

            var resources = ObjectLodResourceIndex.Build(archives, token);
            var census = Census.Read(index, resources, token);
            Selection? selection = null;
            if (cellX is { } cx && cellY is { } cy && camera is { } selectionCamera)
            {
                var result = ObjectLodSelection.Select(index.Settings, index.PresentKeys, selectionCamera,
                    ObjectLodDistanceSettings.Default, 1f, CellSize);
                selection = new Selection(cx, cy, selectionCamera, result, census.TransformsByBlock);
            }

            var document = WriteJson(index, resources, census, selection, grids);
            if (json)
            {
                await stdout.WriteLineAsync(document).ConfigureAwait(false);
            }
            else
            {
                await stdout.WriteAsync(WriteText(index, resources, census, selection, grids)).ConfigureAwait(false);
            }

            if (output is not null)
            {
                await PublishAsync(output, document, token).ConfigureAwait(false);
                if (!json)
                {
                    await stdout.WriteLineAsync("JSON: " + Path.GetFullPath(output)).ConfigureAwait(false);
                }
            }

            return census.FailedBlocks.Count == 0 ? 0 : 1;
        }
        catch (OperationCanceledException)
        {
            return 130;
        }
        catch (Exception failure) when (failure is not OutOfMemoryException and not StackOverflowException)
        {
            await stderr.WriteLineAsync("world lod: " + failure.Message).ConfigureAwait(false);
            return 1;
        }
    }

    /// <summary>
    ///     The camera point of a camera cell: its center, the one value the object selection takes (review RULE-4); the
    ///     terrain grids take the same point (<see cref="TerrainClipmapFrame.AtCellCenter" />).
    /// </summary>
    /// <param name="cellX">The camera cell X.</param>
    /// <param name="cellY">The camera cell Y.</param>
    /// <returns>The cell's center in world units.</returns>
    internal static Vector2 CellCenter(int cellX, int cellY)
    {
        return new Vector2((cellX + 0.5f) * CellSize, (cellY + 0.5f) * CellSize);
    }

    private static string WriteText(ObjectLodArchiveIndex index, ObjectLodResourceIndex resources, Census census,
        Selection? selection, TerrainGrids? grids)
    {
        var text = new StringBuilder();
        var s = index.Settings;
        var invariant = CultureInfo.InvariantCulture;
        Line(text, string.Create(invariant,
            $"World: {index.WorldEditorId}; settings {index.SettingsPath} in {Path.GetFileName(index.SettingsArchivePath)}"));
        Line(text, string.Create(invariant,
            $"Grid: SW cell ({s.SwX}, {s.SwY}), {s.GridCells} cells, levels {s.MinLevel} to {s.MaxLevel}"));
        foreach (var archive in census.LevelsByArchive)
        {
            var levels = string.Join(", ", archive.Value.OrderBy(pair => pair.Key)
                .Select(pair => string.Create(invariant, $"L{pair.Key} {pair.Value}")));
            Line(text, string.Create(invariant, $"Archive {Path.GetFileName(archive.Key)}: {levels}"));
        }

        var orphans = string.Join(", ", index.Orphans.Select(key => key.ToString()));
        Line(text, string.Create(invariant,
            $"Blocks: {index.Blocks.Count} aligned, {index.Refused.Count} refused, {index.ShadowedNames} shadowed, orphans {orphans}"));
        foreach (var refused in index.Refused)
        {
            Line(text, string.Create(invariant, $"  refused {refused.Path}: {refused.Reason}"));
        }

        var byLevel = string.Join(", ", census.TransformsByLevel.OrderBy(pair => pair.Key)
            .Select(pair => string.Create(invariant, $"L{pair.Key} {pair.Value}")));
        Line(text, string.Create(invariant,
            $"Instanced blocks: {census.InstancedBlocks}; instances {census.Instances}; transforms {census.Transforms} ({byLevel})"));
        Line(text, string.Create(invariant,
            $"Distinct meshes {census.Meshes.Count}; (mesh, binding) variants {census.Variants.Count}; unresolved resource IDs {census.Unresolved}; hash re-check failures {census.RehashFailures}; node warnings {census.Warnings}; resource triples indexed {resources.Count}"));
        foreach (var failed in census.FailedBlocks)
        {
            Line(text, string.Create(invariant, $"  block {failed.Key} not read: {failed.Value}"));
        }

        foreach (var skipped in index.SkippedArchives)
        {
            Line(text, "  archive skipped: " + skipped);
        }

        if (selection is { } chosen)
        {
            Line(text, string.Create(invariant,
                $"Selection at cell ({chosen.CellX}, {chosen.CellY}) center ({chosen.Camera.X:R}, {chosen.Camera.Y:R}), m = 1 (Assumed), Fallout 4 1.10.155's rule (Inferred for Fallout 76): {chosen.Result.Selected.Count} blocks, {chosen.Result.NodeVisits} nodes visited"));
            foreach (var level in Levels(index.Settings))
            {
                Line(text, string.Create(invariant,
                    $"  L{level}: {chosen.Result.CountAt(level)} blocks, {chosen.TransformsAt(level)} transforms"));
            }

            Line(text, string.Create(invariant, $"  total transforms {chosen.TotalTransforms}"));
        }

        if (grids is not null)
        {
            WriteTerrainText(text, grids);
        }

        return text.ToString();
    }

    /// <summary>
    ///     The terrain grids as text: a header, the no-camera line, then three lines a grid (where it is, its drawn
    ///     edges and patches, the file and the blocks) and a total line. Every distance is in world units unless it
    ///     says cells; a sample rect is inclusive, a window in cells half-open.
    /// </summary>
    private static void WriteTerrainText(StringBuilder text, TerrainGrids grids)
    {
        var invariant = CultureInfo.InvariantCulture;
        var frame = grids.Frame;
        var layout = frame.Layout;
        text.Append(invariant, $"Terrain grids {grids.BtdPath}: Fallout 76's five grids, ");
        text.Append(invariant, $"{layout.SampleResolutionX} x {layout.SampleResolutionY} file samples, ");
        text.Append(invariant, $"heights {grids.MinHeight:R} to {grids.MaxHeight:R}, camera at cell ");
        text.Append(invariant, $"({grids.CellX}, {grids.CellY}) center ({frame.CameraX:R}, {frame.CameraY:R})");
        text.Append('\n');
        Line(text, "  " + NoCameraLine);
        Line(text, "  every row full, less level 4's column 63 and row 63 (the game's state without a camera)");
        foreach (var grid in grids.Levels)
        {
            var level = grid.Level;
            var x = TerrainClipmapAxis.X;
            var y = TerrainClipmapAxis.Y;
            var cellsX = frame.WindowWorld(level, x);
            var cellsY = frame.WindowWorld(level, y);
            var samplesX = frame.WindowSamples(level, x);
            var samplesY = frame.WindowSamples(level, y);
            text.Append(invariant, $"  L{level}: center ({frame.Center(level, x)}, {frame.Center(level, y)}) x 512, ");
            text.Append(invariant, $"world ({frame.CenterWorld(level, x)}, {frame.CenterWorld(level, y)}); window x ");
            text.Append(invariant, $"[{Cells(cellsX.Start):R}, {Cells(cellsX.End):R}) y ");
            text.Append(invariant, $"[{Cells(cellsY.Start):R}, {Cells(cellsY.End):R}) cells; sample rect x ");
            text.Append(invariant, $"[{samplesX.Start}, {samplesX.Last}] y [{samplesY.Start}, {samplesY.Last}]; ");
            text.Append(invariant, $"texel origin ({frame.TexelOrigin(level, x)}, {frame.TexelOrigin(level, y)})");
            text.Append('\n');

            var edges = frame.DrawnEdgesFromCamera(level);
            text.Append(invariant, $"    drawn edges from the camera +x {edges.PlusX:R}, -x {edges.MinusX:R}, ");
            text.Append(invariant, $"+y {edges.PlusY:R}, -y {edges.MinusY:R}; patches drawn {grid.Census.Drawn}, ");
            text.Append(invariant, $"wholly past the file {grid.Census.WhollyPast}, partly {grid.Census.Partly}");
            text.Append('\n');

            var reach = frame.ReachPastFileCells(level);
            var fill = grid.Fill;
            text.Append(invariant, $"    reach past the file east {reach.PlusX:R}, west {reach.MinusX:R}, ");
            text.Append(invariant, $"north {reach.PlusY:R}, south {reach.MinusY:R} cells; blocks a full fill reads ");
            text.Append(invariant, $"{fill.Total} (height and land texture {fill.HeightBlocks}, color ");
            text.Append(invariant, $"{fill.ColorBlocks}, ground cover {fill.GroundCoverBlocks}); height blocks read ");
            text.Append(invariant, $"{grid.Read.BlocksRead}, failed {grid.Read.FailedBlockCount}");
            text.Append('\n');
        }

        text.Append(invariant, $"  All grids: {frame.TotalPatchesDrawn()} patches drawn, farthest drawn corner ");
        text.Append(invariant, $"{frame.Reach:R}, blocks a full fill reads {grids.FullFillBlocks}, ");
        text.Append(invariant, $"height blocks read {grids.HeightBlocksRead}");
        text.Append('\n');
    }

    /// <summary>A world coordinate in cells.</summary>
    private static double Cells(int world)
    {
        return world / (double)TerrainClipmapLayout.UnitsPerCell;
    }

    private static string WriteJson(ObjectLodArchiveIndex index, ObjectLodResourceIndex resources, Census census,
        Selection? selection, TerrainGrids? grids)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("schema", grids is null ? Schema : TerrainSchema);
            writer.WriteString("world", index.WorldEditorId);
            writer.WriteString("settingsPath", index.SettingsPath);
            writer.WriteString("settingsArchive", index.SettingsArchivePath);
            writer.WriteStartObject("grid");
            writer.WriteNumber("swX", index.Settings.SwX);
            writer.WriteNumber("swY", index.Settings.SwY);
            writer.WriteNumber("gridCells", index.Settings.GridCells);
            writer.WriteNumber("minLevel", index.Settings.MinLevel);
            writer.WriteNumber("maxLevel", index.Settings.MaxLevel);
            writer.WriteEndObject();
            writer.WriteStartArray("archives");
            foreach (var archive in census.LevelsByArchive)
            {
                writer.WriteStartObject();
                writer.WriteString("path", archive.Key);
                writer.WriteStartObject("blocksByLevel");
                foreach (var (level, count) in archive.Value.OrderBy(pair => pair.Key))
                {
                    writer.WriteNumber(level.ToString(CultureInfo.InvariantCulture), count);
                }

                writer.WriteEndObject();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteNumber("alignedBlocks", index.Blocks.Count);
            writer.WriteNumber("shadowedNames", index.ShadowedNames);
            writer.WriteStartArray("refused");
            foreach (var refused in index.Refused)
            {
                writer.WriteStartObject();
                writer.WriteString("path", refused.Path);
                writer.WriteString("archive", refused.ArchivePath);
                writer.WriteString("reason", refused.Reason);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteStartArray("orphans");
            foreach (var orphan in index.Orphans)
            {
                WriteKey(writer, orphan);
            }

            writer.WriteEndArray();
            writer.WriteStartObject("instanced");
            writer.WriteNumber("blocks", census.InstancedBlocks);
            writer.WriteNumber("instances", census.Instances);
            writer.WriteNumber("transforms", census.Transforms);
            writer.WriteStartObject("transformsByLevel");
            foreach (var (level, count) in census.TransformsByLevel.OrderBy(pair => pair.Key))
            {
                writer.WriteNumber(level.ToString(CultureInfo.InvariantCulture), count);
            }

            writer.WriteEndObject();
            writer.WriteNumber("distinctMeshes", census.Meshes.Count);
            writer.WriteNumber("meshBindingVariants", census.Variants.Count);
            writer.WriteNumber("unresolvedResourceIds", census.Unresolved);
            writer.WriteNumber("hashRecheckFailures", census.RehashFailures);
            writer.WriteNumber("nodeWarnings", census.Warnings);
            writer.WriteNumber("indexedResourceTriples", resources.Count);
            writer.WriteStartArray("failedBlocks");
            foreach (var failed in census.FailedBlocks)
            {
                writer.WriteStartObject();
                writer.WriteString("block", failed.Key.ToString());
                writer.WriteString("reason", failed.Value);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
            writer.WriteStartArray("skippedArchives");
            foreach (var skipped in index.SkippedArchives)
            {
                writer.WriteStringValue(skipped);
            }

            writer.WriteEndArray();
            if (selection is { } chosen)
            {
                writer.WriteStartObject("selection");
                writer.WriteNumber("cellX", chosen.CellX);
                writer.WriteNumber("cellY", chosen.CellY);
                writer.WriteNumber("cameraX", chosen.Camera.X);
                writer.WriteNumber("cameraY", chosen.Camera.Y);
                writer.WriteNumber("multiplier", 1);
                writer.WriteString("rule", "Fallout 4 1.10.155 BGSTerrainNode (Read); Inferred for Fallout 76; m Assumed");
                writer.WriteNumber("nodeVisits", chosen.Result.NodeVisits);
                writer.WriteNumber("totalTransforms", chosen.TotalTransforms);
                writer.WriteStartObject("byLevel");
                foreach (var level in Levels(index.Settings))
                {
                    writer.WriteStartObject(level.ToString(CultureInfo.InvariantCulture));
                    writer.WriteNumber("blocks", chosen.Result.CountAt(level));
                    writer.WriteNumber("transforms", chosen.TransformsAt(level));
                    writer.WriteEndObject();
                }

                writer.WriteEndObject();
                writer.WriteStartArray("blocks");
                foreach (var key in chosen.Result.Selected)
                {
                    WriteKey(writer, key);
                }

                writer.WriteEndArray();
                writer.WriteEndObject();
            }

            if (grids is not null)
            {
                WriteTerrainJson(writer, grids);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    /// <summary>
    ///     The <c>terrain</c> object of schema /3: the file, the camera point (none applied), the totals, and one
    ///     object a drawn grid in <c>levels</c>, finest first. Centers are in 512-unit snap units, sample rects
    ///     inclusive absolute file samples, windows in cells half-open, distances in world units.
    /// </summary>
    private static void WriteTerrainJson(Utf8JsonWriter writer, TerrainGrids grids)
    {
        var frame = grids.Frame;
        var layout = frame.Layout;
        var x = TerrainClipmapAxis.X;
        var y = TerrainClipmapAxis.Y;
        writer.WriteStartObject("terrain");
        writer.WriteString("btdPath", grids.BtdPath);
        writer.WriteNumber("sampleResolutionX", layout.SampleResolutionX);
        writer.WriteNumber("sampleResolutionY", layout.SampleResolutionY);
        writer.WriteNumber("minHeight", grids.MinHeight);
        writer.WriteNumber("maxHeight", grids.MaxHeight);
        writer.WriteNumber("cellX", grids.CellX);
        writer.WriteNumber("cellY", grids.CellY);
        writer.WriteNumber("cameraX", frame.CameraX);
        writer.WriteNumber("cameraY", frame.CameraY);
        writer.WriteString("camera", "none");
        writer.WriteString("viewCut", NoCameraLine);
        writer.WriteString("rule",
            "Fallout 76 BGSLODTerrain: five grids, nearest snap, rings, the level-4 clamp and the past-file classes " +
            "(Read; FO76-CLIPMAP and FO76-EDGE-READS verify); every row full (no camera)");
        writer.WriteNumber("level0Width", frame.Level0Width);
        writer.WriteNumber("patchesDrawn", frame.TotalPatchesDrawn());
        writer.WriteNumber("reach", frame.Reach);
        writer.WriteNumber("fullFillBlocks", grids.FullFillBlocks);
        writer.WriteNumber("heightBlocksRead", grids.HeightBlocksRead);
        writer.WriteStartArray("levels");
        foreach (var grid in grids.Levels)
        {
            var level = grid.Level;
            writer.WriteStartObject();
            writer.WriteNumber("level", level);
            writer.WriteNumber("centerX", frame.Center(level, x));
            writer.WriteNumber("centerY", frame.Center(level, y));
            writer.WriteNumber("centerWorldX", frame.CenterWorld(level, x));
            writer.WriteNumber("centerWorldY", frame.CenterWorld(level, y));
            var cellsX = frame.WindowWorld(level, x);
            var cellsY = frame.WindowWorld(level, y);
            writer.WriteStartObject("windowCells");
            writer.WriteNumber("startX", Cells(cellsX.Start));
            writer.WriteNumber("endX", Cells(cellsX.End));
            writer.WriteNumber("startY", Cells(cellsY.Start));
            writer.WriteNumber("endY", Cells(cellsY.End));
            writer.WriteEndObject();
            var samplesX = frame.WindowSamples(level, x);
            var samplesY = frame.WindowSamples(level, y);
            writer.WriteStartObject("sampleRect");
            writer.WriteNumber("minX", samplesX.Start);
            writer.WriteNumber("maxX", samplesX.Last);
            writer.WriteNumber("minY", samplesY.Start);
            writer.WriteNumber("maxY", samplesY.Last);
            writer.WriteEndObject();
            writer.WriteNumber("texelOriginX", frame.TexelOrigin(level, x));
            writer.WriteNumber("texelOriginY", frame.TexelOrigin(level, y));
            var edges = frame.DrawnEdgesFromCamera(level);
            writer.WriteStartObject("drawnEdges");
            writer.WriteNumber("plusX", edges.PlusX);
            writer.WriteNumber("minusX", edges.MinusX);
            writer.WriteNumber("plusY", edges.PlusY);
            writer.WriteNumber("minusY", edges.MinusY);
            writer.WriteEndObject();
            writer.WriteNumber("patchesDrawn", grid.Census.Drawn);
            writer.WriteNumber("whollyPastFile", grid.Census.WhollyPast);
            writer.WriteNumber("partlyPastFile", grid.Census.Partly);
            var reach = frame.ReachPastFileCells(level);
            writer.WriteStartObject("reachPastFileCells");
            writer.WriteNumber("east", reach.PlusX);
            writer.WriteNumber("west", reach.MinusX);
            writer.WriteNumber("north", reach.PlusY);
            writer.WriteNumber("south", reach.MinusY);
            writer.WriteEndObject();
            writer.WriteNumber("fullFillBlocks", grid.Fill.Total);
            writer.WriteNumber("heightBlocks", grid.Fill.HeightBlocks);
            writer.WriteNumber("colorBlocks", grid.Fill.ColorBlocks);
            writer.WriteNumber("groundCoverBlocks", grid.Fill.GroundCoverBlocks);
            writer.WriteNumber("heightBlocksRead", grid.Read.BlocksRead);
            writer.WriteNumber("failedBlocks", grid.Read.FailedBlockCount);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    private static void WriteKey(Utf8JsonWriter writer, ObjectLodBlockKey key)
    {
        writer.WriteStartObject();
        writer.WriteNumber("level", key.Level);
        writer.WriteNumber("x", key.X);
        writer.WriteNumber("y", key.Y);
        writer.WriteEndObject();
    }

    private static IEnumerable<int> Levels(ObjectLodSettings settings)
    {
        for (var level = settings.MinLevel; level <= settings.MaxLevel; level *= 2)
        {
            yield return level;
        }
    }

    private static void Line(StringBuilder text, string line)
    {
        text.Append(line).Append('\n');
    }

    private static async Task PublishAsync(string output, string document, CancellationToken token)
    {
        var path = Path.GetFullPath(output);
        var folder = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, document, new UTF8Encoding(false), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: false);
        }
        finally
        {
            if (File.Exists(temporary))
            {
                File.Delete(temporary);
            }
        }
    }

    /// <summary>Every instanced block of the world decoded once.</summary>
    private sealed class Census
    {
        public Dictionary<string, Dictionary<int, int>> LevelsByArchive { get; } = new(StringComparer.OrdinalIgnoreCase);

        public Dictionary<int, long> TransformsByLevel { get; } = [];

        public Dictionary<ObjectLodBlockKey, int> TransformsByBlock { get; } = [];

        public Dictionary<ObjectLodBlockKey, string> FailedBlocks { get; } = [];

        public HashSet<string> Meshes { get; } = new(StringComparer.OrdinalIgnoreCase);

        public HashSet<string> Variants { get; } = new(StringComparer.OrdinalIgnoreCase);

        public int InstancedBlocks { get; private set; }

        public long Instances { get; private set; }

        public long Transforms { get; private set; }

        public long Unresolved { get; private set; }

        public long RehashFailures { get; private set; }

        public long Warnings { get; private set; }

        public static Census Read(ObjectLodArchiveIndex index, ObjectLodResourceIndex resources, CancellationToken token)
        {
            var census = new Census();
            foreach (var entry in index.Blocks.Values.OrderBy(entry => entry.Key.Level).ThenBy(entry => entry.Key.X)
                         .ThenBy(entry => entry.Key.Y))
            {
                if (!census.LevelsByArchive.TryGetValue(entry.ArchivePath, out var levels))
                {
                    levels = [];
                    census.LevelsByArchive[entry.ArchivePath] = levels;
                }

                levels[entry.Key.Level] = levels.GetValueOrDefault(entry.Key.Level) + 1;
            }

            foreach (var key in index.Blocks.Keys.Where(key => key.Level > index.Settings.MinLevel)
                         .OrderBy(key => key.Level).ThenBy(key => key.X).ThenBy(key => key.Y))
            {
                token.ThrowIfCancellationRequested();
                if (!index.TryReadBlock(key, CellSize, out var block, out var refusal))
                {
                    census.FailedBlocks[key] = refusal;
                    continue;
                }

                census.Add(block, resources);
            }

            return census;
        }

        private void Add(ObjectLodInstancedBlock block, ObjectLodResourceIndex resources)
        {
            InstancedBlocks++;
            Warnings += block.Warnings.Count;
            var transforms = block.TransformCount;
            TransformsByBlock[block.Key] = transforms;
            TransformsByLevel[block.Key.Level] = TransformsByLevel.GetValueOrDefault(block.Key.Level) + transforms;
            Transforms += transforms;
            foreach (var instance in block.Instances)
            {
                Instances++;
                if (!resources.TryResolve(instance.ResourceId, out var resource))
                {
                    Unresolved++;
                    continue;
                }

                Meshes.Add(resource.Path);
                Variants.Add(resource.Path + "|" + string.Join(",",
                    instance.UnknownData.Select(row => row.Unknown2.ToString(CultureInfo.InvariantCulture))));
                if (!Ba2PathHash.TrySplit(resource.Path, out var directory, out var file, out var extension) ||
                    directory != instance.ResourceId.DirectoryHash || file != instance.ResourceId.FileHash ||
                    !ObjectLodResourceId.TryPackExtension(extension, out var packed) ||
                    packed != instance.ResourceId.Extension)
                {
                    RehashFailures++;
                }
            }
        }
    }

    /// <summary>One camera's selection.</summary>
    private sealed record Selection(int CellX, int CellY, Vector2 Camera, ObjectLodSelectionResult Result,
        IReadOnlyDictionary<ObjectLodBlockKey, int> TransformsByBlock)
    {
        public long TotalTransforms => Result.Selected.Sum(key => (long)TransformsByBlock.GetValueOrDefault(key));

        public long TransformsAt(int level)
        {
            return Result.Selected.Where(key => key.Level == level)
                .Sum(key => (long)TransformsByBlock.GetValueOrDefault(key));
        }
    }

    /// <summary>
    ///     Fallout 76's five terrain grids at the center of one cell, from the loose terrain file and the world's
    ///     <c>.lod</c> grid (--terrain; FO76-CLIPMAP-DRAW design r2 9.1): the frame
    ///     (<see cref="TerrainClipmapFrame" />, the game's snap, windows, rings and level-4 clamp, Read) in the game's
    ///     no-camera state, and per drawn grid its patches against the file, the blocks a full fill reads and one read
    ///     of its whole window through <see cref="BtdFile.ReadLevelWindow" />, which never throws for a bad block but
    ///     counts it (the command refuses then).
    /// </summary>
    /// <param name="BtdPath">The loose terrain file.</param>
    /// <param name="MinHeight">The file's lowest height (raw 0, also the height past the file).</param>
    /// <param name="MaxHeight">The file's highest height.</param>
    /// <param name="CellX">The camera cell X.</param>
    /// <param name="CellY">The camera cell Y.</param>
    /// <param name="Frame">The grids at the cell's center.</param>
    /// <param name="Levels">The drawn grids, finest first.</param>
    internal sealed record TerrainGrids(
        string BtdPath,
        float MinHeight,
        float MaxHeight,
        int CellX,
        int CellY,
        TerrainClipmapFrame Frame,
        IReadOnlyList<TerrainGridLevel> Levels)
    {
        /// <summary>A stored block's side in its level's texels, as a shift (128).</summary>
        private const int BlockTexelShift = 7;

        /// <summary>The blocks a full fill of every grid reads (Appalachia: 655 at cells (0, 0), (-30, 20)).</summary>
        public int FullFillBlocks => Levels.Sum(grid => grid.Fill.Total);

        /// <summary>The height blocks the five window reads inflated.</summary>
        public int HeightBlocksRead => Levels.Sum(grid => grid.Read.BlocksRead);

        /// <summary>The blocks that failed to decode, over every grid.</summary>
        public int FailedBlocks => Levels.Sum(grid => grid.Read.FailedBlockCount);

        /// <summary>
        ///     Reads the grids. Refuses (InvalidDataException) a Starfield-style terrain file: the grids are Fallout
        ///     76's, and Starfield's terrain program is not read. The layout refuses (ArgumentOutOfRangeException) a
        ///     <c>.lod</c> fifth field that is not a power of two up to 512 and a resolution that is not a multiple of
        ///     128.
        /// </summary>
        /// <param name="btdPath">The loose terrain file.</param>
        /// <param name="settings">The world's <c>.lod</c> grid (south-west cell and fifth field).</param>
        /// <param name="cellX">The camera cell X.</param>
        /// <param name="cellY">The camera cell Y.</param>
        /// <param name="token">Cancels between window reads.</param>
        /// <returns>The grids, with every window's read result (failures counted, never thrown).</returns>
        internal static TerrainGrids Read(string btdPath, ObjectLodSettings settings, int cellX, int cellY,
            CancellationToken token)
        {
            using var btd = new BtdFile(btdPath);
            if (btd.IsStarfield)
            {
                throw new InvalidDataException(btdPath +
                                               " is a Starfield-style terrain file; the terrain grids are read for " +
                                               "Fallout 76 only");
            }

            var layout = new TerrainClipmapLayout(settings, btd.SampleResolutionX, btd.SampleResolutionY);
            var frame = TerrainClipmapFrame.AtCellCenter(layout, cellX, cellY);
            var side = Math.Max(frame.Level0Width, TerrainClipmapLayout.WindowTexels);
            var heights = new ushort[side * side];
            var levels = new List<TerrainGridLevel>(frame.DrawnLevels.Count);
            foreach (var level in frame.DrawnLevels)
            {
                token.ThrowIfCancellationRequested();
                var texels = frame.WindowTexels(level);
                var read = btd.ReadLevelWindow(level, frame.TexelOrigin(level, TerrainClipmapAxis.X),
                    frame.TexelOrigin(level, TerrainClipmapAxis.Y), texels, texels, heights, null);
                levels.Add(new TerrainGridLevel(level, frame.Census(level), FullFill(frame, level), read));
            }

            return new TerrainGrids(btdPath, btd.MinHeight, btd.MaxHeight, cellX, cellY, frame, levels);
        }

        /// <summary>
        ///     The blocks the game reads to fill one grid's whole window (design r2 2.2, round one's survey
        ///     <c>s1_clipmap_numbers.py</c>, <c>refill</c>): for each stored level l from 3 down to the grid's level,
        ///     the level-l blocks (128 x 128 level-l texels) the window touches inside the file, [0, res) on each axis,
        ///     once as height and land texture; again as color when the grid is level 2 or coarser and l is 2 or 3; and
        ///     the level-0 blocks again as ground cover for grid 0 (CLIPMAP row 1, Read). Level 4 reads the base
        ///     arrays only: 0. Appalachia: 655 at the centers of cells (0, 0) and (-30, 20).
        /// </summary>
        /// <param name="frame">The grids.</param>
        /// <param name="level">A drawn level, 0 to 4.</param>
        /// <returns>The block counts by kind.</returns>
        internal static TerrainGridFill FullFill(TerrainClipmapFrame frame, int level)
        {
            ArgumentNullException.ThrowIfNull(frame);
            var height = 0;
            var color = 0;
            var groundCover = 0;
            for (var stored = TerrainClipmapLayout.CoarsestLevel - 1; stored >= level; stored--)
            {
                var blocks = BlocksTouched(frame, level, stored, TerrainClipmapAxis.X) *
                             BlocksTouched(frame, level, stored, TerrainClipmapAxis.Y);
                height += blocks;
                if (level >= 2 && stored >= 2)
                {
                    color += blocks;
                }

                if (level == 0 && stored == 0)
                {
                    groundCover += blocks;
                }
            }

            return new TerrainGridFill(height, color, groundCover);
        }

        /// <summary>
        ///     The text of a failed read: the file, each grid level with its failed block count, and the first
        ///     failure's block and message.
        /// </summary>
        /// <returns>One line.</returns>
        public string FailureText()
        {
            var failed = Levels.Where(grid => grid.Read.FailedBlockCount > 0).ToList();
            var counts = string.Join(", ", failed.Select(grid => string.Create(CultureInfo.InvariantCulture,
                $"grid level {grid.Level}: {grid.Read.FailedBlockCount} failed")));
            var first = failed.Count == 0 ? null : failed[0].Read.FirstFailureMessage;
            return BtdPath + ": terrain blocks that fail to decode, " + counts + "; first: " + first +
                   "; the grids are not printed";
        }

        /// <summary>
        ///     The level-<paramref name="stored" /> blocks a grid's window touches inside the file on one axis. The
        ///     window starts on a multiple of 16 file samples (the layout's resolution rule), so its first level-l
        ///     texel (l at most 3) is exact.
        /// </summary>
        private static int BlocksTouched(TerrainClipmapFrame frame, int level, int stored, TerrainClipmapAxis axis)
        {
            var window = frame.WindowSamples(level, axis);
            var first = Math.Max(window.Start, 0);
            var end = Math.Min(window.End, frame.Layout.SampleResolution(axis));
            if (first >= end)
            {
                return 0;
            }

            return ((end - 1) >> stored >> BlockTexelShift) - (first >> stored >> BlockTexelShift) + 1;
        }
    }

    /// <summary>The blocks a grid's full fill reads, by kind (<see cref="TerrainGrids.FullFill" />).</summary>
    /// <param name="HeightBlocks">Height and land-texture blocks (the blocks the reader inflates).</param>
    /// <param name="ColorBlocks">Color blocks (grids 2 to 4, stored levels 2 and 3).</param>
    /// <param name="GroundCoverBlocks">Ground-cover blocks (grid 0, stored level 0).</param>
    internal readonly record struct TerrainGridFill(int HeightBlocks, int ColorBlocks, int GroundCoverBlocks)
    {
        /// <summary>All three kinds.</summary>
        public int Total => HeightBlocks + ColorBlocks + GroundCoverBlocks;
    }

    /// <summary>One drawn grid: its patches against the file, its full fill and what the reader read.</summary>
    /// <param name="Level">The grid level, 0 to 4.</param>
    /// <param name="Census">The drawn patches and those wholly and partly past the file (no camera).</param>
    /// <param name="Fill">The blocks a full fill reads.</param>
    /// <param name="Read">The window read once through <see cref="BtdFile.ReadLevelWindow" />.</param>
    internal sealed record TerrainGridLevel(int Level, TerrainClipmapPatchCensus Census, TerrainGridFill Fill,
        BtdWindowReadResult Read);
}
