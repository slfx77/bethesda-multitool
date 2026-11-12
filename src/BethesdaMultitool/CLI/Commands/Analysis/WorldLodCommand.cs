using System.CommandLine;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using BethesdaMultitool.Core.Formats.Esm.Land;
using BethesdaMultitool.Core.Formats.Esm.Land.Btd;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.WorldData.ObjectLod;
using BethesdaMultitool.Core.WorldData.TerrainLod;

namespace BethesdaMultitool.CLI.Commands.Analysis;

/// <summary>
///     <c>world lod</c>: a windowless census of one world's object LOD from its mesh archives alone (no plugin is loaded,
///     so it runs without the master): the <c>.lod</c> grid, the blocks per archive and level with the refused names and
///     the orphans, every instanced block decoded once (instances, transforms, distinct meshes, (mesh, binding) variants,
///     unresolved resource IDs and resolved paths whose hashes do not re-compute to their triple), and with --x and --y
///     the selection a camera at that cell's center makes. With --terrain (and --x and --y) it also plans the distant
///     terrain ring the world view would draw from the loose <c>Terrain\&lt;world&gt;.btd</c> (FO76-TERRLOD 4.10): the
///     terrain selection, the patches by level, the cells, draws and reach, and the textures each patch names. No plugin
///     is opened there either, so every BTD cell in the admitted square is taken as full resolution (the world view uses
///     the CELL list, O-5); the report says so.
/// </summary>
internal static class WorldLodCommand
{
    /// <summary>The JSON schema written by --json and -o without --terrain (unchanged by the terrain ring, R2-S2).</summary>
    internal const string Schema = "bmt.world-lod/1";

    /// <summary>The JSON schema of a document that carries the <c>terrain</c> object: /1 plus <c>terrain</c>.</summary>
    internal const string TerrainSchema = "bmt.world-lod/2";

    /// <summary>The ring's default radius in cells: the world view's default render distance (16 cells).</summary>
    internal const int DefaultRadiusCells = 16;

    /// <summary>The smallest radius: the world view's MinRenderDistanceCells (4).</summary>
    internal const int MinimumRadiusCells = 4;

    /// <summary>The largest radius: the world view's MaxRenderDistance, 800,000 units, in whole cells (195).</summary>
    internal const int MaximumRadiusCells = 195;

    private const float CellSize = 4096f;

    /// <summary>Creates the command.</summary>
    /// <returns>The <c>lod</c> subcommand of <c>world</c>.</returns>
    internal static Command Create()
    {
        var command = new Command("lod", CliText.Get("Cli_WorldLod_Help"));
        var input = new Argument<string>("input") { Description = CliText.Get("Cli_WorldLod_Input") };
        var world = new Option<string>("-w", "--worldspace") { Required = true, Description = CliText.Get("Cli_WorldLod_World") };
        var x = new Option<int?>("--x") { Description = CliText.Get("Cli_WorldLod_X") };
        var y = new Option<int?>("--y") { Description = CliText.Get("Cli_WorldLod_Y") };
        var json = new Option<bool>("--json") { Description = CliText.Get("Cli_WorldLod_Json") };
        var output = new Option<string?>("-o", "--output") { Description = CliText.Get("Cli_WorldLod_Output") };
        var terrain = new Option<bool>("--terrain") { Description = CliText.Get("Cli_WorldLod_Terrain") };

        // ExactlyOne, stated: a bare --radius-cells followed by another option is a parse error, never a silent default.
        var radiusCells = new Option<int?>("--radius-cells")
        {
            Description = CliText.Get("Cli_WorldLod_RadiusCells"), Arity = ArgumentArity.ExactlyOne
        };
        command.Arguments.Add(input);
        foreach (var option in new Option[] { world, x, y, json, output, terrain, radiusCells })
        {
            command.Options.Add(option);
        }

        command.SetAction((parsed, token) => ExecuteAsync(parsed.GetValue(input)!, parsed.GetValue(world)!,
            parsed.GetValue(x), parsed.GetValue(y), parsed.GetValue(json), parsed.GetValue(output), Console.Out,
            Console.Error, token, parsed.GetValue(terrain), parsed.GetValue(radiusCells)));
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
    /// <param name="terrain">Also plan the distant terrain ring (needs --x and --y and the loose terrain file).</param>
    /// <param name="radiusCells">
    ///     The near terrain's render distance in cells (4 to 195), null when not given (then
    ///     <see cref="DefaultRadiusCells" /> with --terrain); refused without --terrain.
    /// </param>
    /// <returns>
    ///     0; 1 for a bad argument, no <c>.lod</c>, no terrain file with --terrain, or a read failure; 130 when canceled.
    /// </returns>
    internal static async Task<int> ExecuteAsync(string input, string worldEditorId, int? cellX, int? cellY, bool json,
        string? output, TextWriter stdout, TextWriter stderr, CancellationToken token, bool terrain = false,
        int? radiusCells = null)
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

            if (radiusCells.HasValue && !terrain)
            {
                throw new ArgumentException("--radius-cells needs --terrain.");
            }

            if (terrain && !cellX.HasValue)
            {
                throw new ArgumentException("--terrain needs --x and --y (the ring is planned for a camera).");
            }

            var radius = radiusCells ?? DefaultRadiusCells;
            if (radius is < MinimumRadiusCells or > MaximumRadiusCells)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                    $"--radius-cells takes {MinimumRadiusCells} to {MaximumRadiusCells} cells (the world view's render distances), not {radius}."));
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

            // One camera point for the object selection and the terrain ring: the cell's center.
            Vector2? camera = cellX is { } cameraCellX && cellY is { } cameraCellY
                ? CellCenter(cameraCellX, cameraCellY)
                : null;
            TerrainRing? ring = null;
            if (terrain && cellX is { } tx && cellY is { } ty && camera is { } ringCamera)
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

                ring = TerrainRing.Read(btdPath, index.Settings, tx, ty, ringCamera, radius, token);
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

            var document = WriteJson(index, resources, census, selection, ring);
            if (json)
            {
                await stdout.WriteLineAsync(document).ConfigureAwait(false);
            }
            else
            {
                await stdout.WriteAsync(WriteText(index, resources, census, selection, ring)).ConfigureAwait(false);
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
    ///     The camera point of a camera cell: its center, the one value the object selection and the terrain ring share
    ///     (review RULE-4).
    /// </summary>
    /// <param name="cellX">The camera cell X.</param>
    /// <param name="cellY">The camera cell Y.</param>
    /// <returns>The cell's center in world units.</returns>
    internal static Vector2 CellCenter(int cellX, int cellY)
    {
        return new Vector2((cellX + 0.5f) * CellSize, (cellY + 0.5f) * CellSize);
    }

    private static string WriteText(ObjectLodArchiveIndex index, ObjectLodResourceIndex resources, Census census,
        Selection? selection, TerrainRing? ring)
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

        if (ring is not null)
        {
            WriteTerrainText(text, index.Settings, ring);
        }

        return text.ToString();
    }

    private static void WriteTerrainText(StringBuilder text, ObjectLodSettings settings, TerrainRing ring)
    {
        var invariant = CultureInfo.InvariantCulture;
        var e = ring.Extent;
        var plan = ring.Plan;
        Line(text, string.Create(invariant,
            $"Terrain {ring.BtdPath}: cells ({e.CellMinX}, {e.CellMinY}) to ({e.CellMaxX}, {e.CellMaxY}), levels 0 to {TerrainLodPatchKey.CoarsestBtdLevel}, heights {ring.MinHeight:R} to {ring.MaxHeight:R}, {ring.LandTextures} land textures, {ring.GroundCovers} ground covers"));
        Line(text, string.Create(invariant,
            $"Terrain ring at cell ({ring.CellX}, {ring.CellY}) center ({ring.Camera.X:R}, {ring.Camera.Y:R}), R = {ring.RadiusCells} cells ({plan.RenderDistance:R} units), load distance {ring.Distances.MaximumDistance:R}, split multiplier {ring.Distances.SplitDistanceMultiplier:R}, Fallout 4 1.10.155's terrain split (Inferred for Fallout 76), node L drawing BTD level log2(L) - 1 (Inferred, Open): {ring.Selection.Selected.Count} nodes, {ring.Selection.NodeVisits} nodes visited"));
        Line(text, string.Create(invariant,
            $"  Full resolution: every BTD cell in the admitted square is taken as present, no plugin is opened: {plan.FullResolutionCells} cells"));
        foreach (var level in Levels(settings))
        {
            var btdLevel = TerrainLodPatchKey.BtdLevelForNode(level);
            var head = string.Create(invariant,
                $"  L{level}: {ring.Selection.CountAt(level)} nodes, {plan.PatchCountAt(btdLevel)} patches (BTD level {btdLevel}, spacing {32 << btdLevel})");
            if (ring.TexturesMax(btdLevel) is { } max)
            {
                head += string.Create(invariant,
                    $", ring cells {ring.RingCellsAt(btdLevel)}, folded cells {ring.FoldedCellsAt(btdLevel)}, textures a patch median {ring.TexturesMedian(btdLevel)}, max {max}, over 16 {ring.PatchesOverSixteen(btdLevel)}");
            }

            Line(text, head);
        }

        Line(text, string.Create(invariant,
            $"  Ring: {plan.Patches.Count} patches, ring cells {plan.RingCells}, folded cells {plan.FoldedCells}, vertices {plan.Vertices}, triangles {plan.Triangles}, draws {ring.Draws}, reach {plan.Reach:R}"));
    }

    private static string WriteJson(ObjectLodArchiveIndex index, ObjectLodResourceIndex resources, Census census,
        Selection? selection, TerrainRing? ring)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("schema", ring is null ? Schema : TerrainSchema);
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

            if (ring is not null)
            {
                WriteTerrainJson(writer, index.Settings, ring);
            }

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static void WriteTerrainJson(Utf8JsonWriter writer, ObjectLodSettings settings, TerrainRing ring)
    {
        var plan = ring.Plan;
        writer.WriteStartObject("terrain");
        writer.WriteString("btdPath", ring.BtdPath);
        writer.WriteNumber("cellMinX", ring.Extent.CellMinX);
        writer.WriteNumber("cellMinY", ring.Extent.CellMinY);
        writer.WriteNumber("cellMaxX", ring.Extent.CellMaxX);
        writer.WriteNumber("cellMaxY", ring.Extent.CellMaxY);
        writer.WriteNumber("coarsestLevel", TerrainLodPatchKey.CoarsestBtdLevel);
        writer.WriteNumber("minHeight", ring.MinHeight);
        writer.WriteNumber("maxHeight", ring.MaxHeight);
        writer.WriteNumber("landTextures", ring.LandTextures);
        writer.WriteNumber("groundCovers", ring.GroundCovers);
        writer.WriteNumber("cellX", ring.CellX);
        writer.WriteNumber("cellY", ring.CellY);
        writer.WriteNumber("cameraX", ring.Camera.X);
        writer.WriteNumber("cameraY", ring.Camera.Y);
        writer.WriteNumber("radiusCells", ring.RadiusCells);
        writer.WriteNumber("renderDistance", plan.RenderDistance);
        writer.WriteNumber("maximumDistance", ring.Distances.MaximumDistance);
        writer.WriteNumber("splitDistanceMultiplier", ring.Distances.SplitDistanceMultiplier);
        writer.WriteString("rule",
            "Fallout 4 1.10.155 BGSTerrainNode::ShouldSplitTerrain (Read-FO4); Inferred for Fallout 76; node L draws BTD level log2(L) - 1 (T2, Inferred, Open)");
        writer.WriteString("fullResolution",
            "every BTD cell in the admitted square is taken as full resolution: no plugin is opened (the world view uses the CELL list, O-5)");
        writer.WriteString("textureCount",
            "a patch names its vertices' quadrant bases and every layer with a nonzero alpha (BTD table entries, before the 16-slot projection); the median is the sorted counts' element n / 2");
        writer.WriteNumber("nodeVisits", ring.Selection.NodeVisits);
        writer.WriteNumber("selectedNodes", ring.Selection.Selected.Count);
        writer.WriteNumber("fullResolutionCells", plan.FullResolutionCells);
        writer.WriteNumber("ringCells", plan.RingCells);
        writer.WriteNumber("foldedCells", plan.FoldedCells);
        writer.WriteNumber("patches", plan.Patches.Count);
        writer.WriteNumber("vertices", plan.Vertices);
        writer.WriteNumber("triangles", plan.Triangles);
        writer.WriteNumber("draws", ring.Draws);
        writer.WriteNumber("reach", plan.Reach);
        writer.WriteStartObject("byLevel");
        foreach (var level in Levels(settings))
        {
            var btdLevel = TerrainLodPatchKey.BtdLevelForNode(level);
            writer.WriteStartObject(level.ToString(CultureInfo.InvariantCulture));
            writer.WriteNumber("btdLevel", btdLevel);
            writer.WriteNumber("spacing", 32 << btdLevel);
            writer.WriteNumber("selectedNodes", ring.Selection.CountAt(level));
            writer.WriteNumber("patches", plan.PatchCountAt(btdLevel));
            writer.WriteNumber("ringCells", ring.RingCellsAt(btdLevel));
            writer.WriteNumber("foldedCells", ring.FoldedCellsAt(btdLevel));
            WriteNumberOrNull(writer, "texturesMedian", ring.TexturesMedian(btdLevel));
            WriteNumberOrNull(writer, "texturesMax", ring.TexturesMax(btdLevel));
            writer.WriteNumber("patchesOver16", ring.PatchesOverSixteen(btdLevel));
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void WriteNumberOrNull(Utf8JsonWriter writer, string name, int? value)
    {
        if (value is { } number)
        {
            writer.WriteNumber(name, number);
        }
        else
        {
            writer.WriteNull(name);
        }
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
    ///     The distant terrain ring of one camera, read from the terrain file alone (--terrain, FO76-TERRLOD 4.10): the
    ///     selection (<see cref="TerrainLodSelection" />, T1: Fallout 4 1.10.155's terrain split, Read-FO4, Inferred for
    ///     Fallout 76), the plan (<see cref="TerrainLodRingPlan" />, T3, T5, T6, T7) with every admitted BTD cell taken as
    ///     full resolution, the draws with every such cell folded (the corner runs of revision 2a included), and the
    ///     land textures each drawn patch names (<see cref="TerrainLodPatch.NamedTextureCount" />, built through
    ///     <see cref="TerrainLodPatchBuilder" />), in the order of the plan's patches.
    /// </summary>
    internal sealed record TerrainRing(
        string BtdPath,
        TerrainLodExtent Extent,
        float MinHeight,
        float MaxHeight,
        int LandTextures,
        int GroundCovers,
        int CellX,
        int CellY,
        Vector2 Camera,
        int RadiusCells,
        ObjectLodDistanceSettings Distances,
        TerrainLodSelectionResult Selection,
        TerrainLodRingPlan Plan,
        int Draws,
        IReadOnlyList<int> NamedTextures)
    {
        /// <summary>
        ///     Reads the ring. Refuses (InvalidDataException) a Starfield-style terrain file (T9: the ring is Fallout 76's)
        ///     and a <c>.lod</c> grid with a level the block-size map T2 cannot draw (above L32: a BTD stores levels 0 to
        ///     4).
        /// </summary>
        /// <param name="btdPath">The loose terrain file.</param>
        /// <param name="settings">The world's <c>.lod</c> grid.</param>
        /// <param name="cellX">The camera cell X, reported with the ring.</param>
        /// <param name="cellY">The camera cell Y.</param>
        /// <param name="camera">
        ///     The camera point: the command passes the one value its object selection uses, the cell's center
        ///     (<see cref="CellCenter" />).
        /// </param>
        /// <param name="radiusCells">The near terrain's render distance in cells.</param>
        /// <param name="token">Cancels between patch builds.</param>
        /// <returns>The ring.</returns>
        internal static TerrainRing Read(string btdPath, ObjectLodSettings settings, int cellX, int cellY,
            Vector2 camera, int radiusCells, CancellationToken token)
        {
            foreach (var level in Levels(settings))
            {
                try
                {
                    _ = TerrainLodPatchKey.BtdLevelForNode(level);
                }
                catch (ArgumentOutOfRangeException failure)
                {
                    throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                        $"the .lod grid's levels {settings.MinLevel} to {settings.MaxLevel} include L{level}, which the block-size map T2 (BTD level log2(L) - 1, Inferred) cannot draw: a BTD stores levels 0 to {TerrainLodPatchKey.CoarsestBtdLevel}"),
                        failure);
                }
            }

            using var btd = new BtdFile(btdPath);
            if (btd.IsStarfield)
            {
                throw new InvalidDataException(btdPath +
                                               " is a Starfield-style terrain file; the terrain ring is planned for Fallout 76 terrain files only (T9)");
            }

            var extent = TerrainLodExtent.FromBtd(btd);
            var distances = ObjectLodDistanceSettings.Default;
            var selection = TerrainLodSelection.Select(settings, extent, camera, distances, CellSize);
            var plan = TerrainLodRingPlan.Build(selection, extent, camera, radiusCells * CellSize, static (_, _) => true,
                CellSize);
            var draws = plan.CountRuns(plan.IsCovered);
            var named = new List<int>(plan.Patches.Count);
            foreach (var patch in plan.Patches)
            {
                token.ThrowIfCancellationRequested();
                named.Add(TerrainLodPatchBuilder.Build(btd, patch.Key, CellSize, token).NamedTextureCount);
            }

            return new TerrainRing(btdPath, extent, btd.MinHeight, btd.MaxHeight, btd.LandTextureCount,
                btd.GroundCoverCount, cellX, cellY, camera, radiusCells, distances, selection, plan, draws, named);
        }

        /// <summary>The ring cells of the drawn patches of one BTD level.</summary>
        /// <param name="btdLevel">A BTD level (1 to 4).</param>
        /// <returns>The count.</returns>
        public int RingCellsAt(int btdLevel)
        {
            return Plan.Patches.Where(patch => patch.Key.BtdLevel == btdLevel).Sum(patch => patch.RingCellCount);
        }

        /// <summary>The covered (folded) cells of the drawn patches of one BTD level.</summary>
        /// <param name="btdLevel">A BTD level (1 to 4).</param>
        /// <returns>The count.</returns>
        public int FoldedCellsAt(int btdLevel)
        {
            return Plan.Patches.Where(patch => patch.Key.BtdLevel == btdLevel).Sum(patch => patch.CoveredCellCount);
        }

        /// <summary>
        ///     The median of the textures a drawn patch of one level names: the sorted counts' element n / 2 (the upper
        ///     median, as the design's band.py takes it), or null when the level draws no patch.
        /// </summary>
        /// <param name="btdLevel">A BTD level (1 to 4).</param>
        /// <returns>The median, or null.</returns>
        public int? TexturesMedian(int btdLevel)
        {
            var counts = CountsAt(btdLevel);
            counts.Sort();
            return counts.Count == 0 ? null : counts[counts.Count / 2];
        }

        /// <summary>The most textures a drawn patch of one level names, or null when the level draws no patch.</summary>
        /// <param name="btdLevel">A BTD level (1 to 4).</param>
        /// <returns>The maximum, or null.</returns>
        public int? TexturesMax(int btdLevel)
        {
            var counts = CountsAt(btdLevel);
            return counts.Count == 0 ? null : counts.Max();
        }

        /// <summary>
        ///     The drawn patches of one level that name more textures than the near terrain's 16 slots
        ///     (<see cref="CellTerrainTextureSet.MaxSlots" />), whose lightest the projection drops (SA-5).
        /// </summary>
        /// <param name="btdLevel">A BTD level (1 to 4).</param>
        /// <returns>The count.</returns>
        public int PatchesOverSixteen(int btdLevel)
        {
            return CountsAt(btdLevel).Count(count => count > CellTerrainTextureSet.MaxSlots);
        }

        private List<int> CountsAt(int btdLevel)
        {
            var counts = new List<int>();
            for (var i = 0; i < Plan.Patches.Count; i++)
            {
                if (Plan.Patches[i].Key.BtdLevel == btdLevel)
                {
                    counts.Add(NamedTextures[i]);
                }
            }

            return counts;
        }
    }
}
