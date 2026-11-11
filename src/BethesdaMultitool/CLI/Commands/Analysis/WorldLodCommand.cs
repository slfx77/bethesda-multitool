using System.CommandLine;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Bsa.Ba2;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.WorldData.ObjectLod;

namespace BethesdaMultitool.CLI.Commands.Analysis;

/// <summary>
///     <c>world lod</c>: a windowless census of one world's object LOD from its mesh archives alone (no plugin is loaded,
///     so it runs without the master): the <c>.lod</c> grid, the blocks per archive and level with the refused names and
///     the orphans, every instanced block decoded once (instances, transforms, distinct meshes, (mesh, binding) variants,
///     unresolved resource IDs and resolved paths whose hashes do not re-compute to their triple), and with --x and --y
///     the selection a camera at that cell's center makes.
/// </summary>
internal static class WorldLodCommand
{
    /// <summary>The JSON schema written by --json and -o.</summary>
    internal const string Schema = "bmt.world-lod/1";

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
        command.Arguments.Add(input);
        foreach (var option in new Option[] { world, x, y, json, output })
        {
            command.Options.Add(option);
        }

        command.SetAction((parsed, token) => ExecuteAsync(parsed.GetValue(input)!, parsed.GetValue(world)!,
            parsed.GetValue(x), parsed.GetValue(y), parsed.GetValue(json), parsed.GetValue(output), Console.Out,
            Console.Error, token));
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
    /// <returns>0; 1 for a bad argument, no <c>.lod</c> or a read failure; 130 when canceled.</returns>
    internal static async Task<int> ExecuteAsync(string input, string worldEditorId, int? cellX, int? cellY, bool json,
        string? output, TextWriter stdout, TextWriter stderr, CancellationToken token)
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

            var resources = ObjectLodResourceIndex.Build(archives, token);
            var census = Census.Read(index, resources, token);
            Selection? selection = null;
            if (cellX is { } cx && cellY is { } cy)
            {
                var camera = new Vector2((cx + 0.5f) * CellSize, (cy + 0.5f) * CellSize);
                var result = ObjectLodSelection.Select(index.Settings, index.PresentKeys, camera,
                    ObjectLodDistanceSettings.Default, 1f, CellSize);
                selection = new Selection(cx, cy, camera, result, census.TransformsByBlock);
            }

            var document = WriteJson(index, resources, census, selection);
            if (json)
            {
                await stdout.WriteLineAsync(document).ConfigureAwait(false);
            }
            else
            {
                await stdout.WriteAsync(WriteText(index, resources, census, selection)).ConfigureAwait(false);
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

    private static string WriteText(ObjectLodArchiveIndex index, ObjectLodResourceIndex resources, Census census,
        Selection? selection)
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

        return text.ToString();
    }

    private static string WriteJson(ObjectLodArchiveIndex index, ObjectLodResourceIndex resources, Census census,
        Selection? selection)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteString("schema", Schema);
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

            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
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
}
