using System.Buffers.Binary;
using System.CommandLine;
using System.Globalization;
using System.Text;
using BethesdaMultitool.CLI.Rendering.Map;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Formats.Granny;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Core.Rendering.TopDown;
using Spectre.Console;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.Worlds.MapExport;
using BethesdaMultitool.Core.Worlds.VanBuren;

namespace BethesdaMultitool.CLI.Commands.Classic;

/// <summary>
///     <c>classic</c> command group — reads the pre-plugin-era games (Arena, Daggerfall,
///     Battlespire, Redguard, Fallout 1/2, Fallout Tactics), whose content lives in bespoke
///     containers rather than a plugin record stream. <c>classic text</c> today; the map and
///     audio arms join as their game verticals land.
/// </summary>
public static class ClassicCommand
{
    /// <summary>Battlespire's mesh archives, in the order a directory input is searched.</summary>
    private static readonly string[] BattlespireMeshArchives = ["3D.BSA", "3D.BS6"];

    private static readonly string[] TextSources = ["all", "template", "inf", "text", "books", "quests"];

    private static readonly string[] ShadowkeyTables = [ShadowkeyStringRecords.EnglishTableName,
        .. ShadowkeyStringRecords.OtherLanguages.Select(static language => "stringtable." + language)];

    /// <summary>The <c>--colors</c> value that writes the textured top view.</summary>
    private const string TexturesColors = "textures";

    /// <summary>
    ///     The <c>--colors</c> value that writes diagnostic hues: an Arena map's FLOR, MAP1 and MAP2 planes, a Daggerfall
    ///     block's automap codes.
    /// </summary>
    private const string DiagnosticColors = "diagnostic";

    /// <summary>
    ///     The <c>--colors</c> value that writes the game's own automap: ACD.EXE's colors for an Arena map, FALL.EXE's for
    ///     a Daggerfall block.
    /// </summary>
    private const string AutomapColors = "automap";

    public static Command Create()
    {
        var command = new Command("classic", CliText.Get("Cli_ClassicCommand_Create_command_Help"));
        command.Subcommands.Add(CreateTextCommand());
        command.Subcommands.Add(CreateMapCommand());
        command.Subcommands.Add(CreateMeshCommand());
        command.Subcommands.Add(CreateBlockCommand());
        command.Subcommands.Add(CreateDungeonCommand());
        command.Subcommands.Add(CreateLevelCommand());
        command.Subcommands.Add(CreateExeCommand());
        command.Subcommands.Add(TravelsScreenCommand.Create());
        command.Subcommands.Add(ClassicActorsCommand.Create());
        return command;
    }

    private static Command CreateLevelCommand()
    {
        var command = new Command("level",
            CliText.Get("Cli_ClassicCommand_CreateLevelCommand_command_Help"));
        command.Subcommands.Add(CreateLevelInfoCommand());
        command.Subcommands.Add(CreateLevelExportCommand());
        return command;
    }

    private static Command CreateLevelInfoCommand()
    {
        var command = new Command("info", CliText.Get("Cli_ClassicCommand_CreateLevelInfoCommand_command_Help"));
        var inputArg = new Argument<string>("input")
            { Description = CliText.Get("Cli_ClassicCommand_CreateLevelInfoCommand_inputArg_Help") };
        var entryOption = new Option<string?>("--entry", "-e")
            { Description = CliText.Get("Cli_ClassicCommand_CreateLevelInfoCommand_entryOption_Help") };
        command.Arguments.Add(inputArg);
        command.Options.Add(entryOption);
        command.SetAction((parseResult, _) => Guarded(() =>
        {
            var input = parseResult.GetValue(inputArg)!;
            var entry = parseResult.GetValue(entryOption);
            // Arena .MIF / .RMD levels (loose, or a GLOBAL.BSA entry) take their own route.
            if (ArenaLevelCommandSupport.IsArenaLevel(input, entry))
            {
                ArenaLevelCommandSupport.Info(input, entry, null);
                return;
            }

            RunLevelInfo(input, entry);
        }));
        return command;
    }

    private static Command CreateLevelExportCommand()
    {
        var command = new Command("export", CliText.Get("Cli_ClassicCommand_CreateLevelExportCommand_command_Help"));
        var inputArg = new Argument<string>("input")
            { Description = CliText.Get("Cli_ClassicCommand_CreateLevelExportCommand_inputArg_Help") };
        var entryOption = new Option<string?>("--entry", "-e")
            { Description = CliText.Get("Cli_ClassicCommand_CreateLevelExportCommand_entryOption_Help") };
        var outputOption = new Option<string>("--output", "-o")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateLevelExportCommand_outputOption_Help"),
            DefaultValueFactory = _ => "TestOutput/classic-levels"
        };
        var pngOption = new Option<bool>("--png")
            { Description = CliText.Get("Cli_ClassicCommand_CreateLevelExportCommand_pngOption_Help") };
        var levelOption = new Option<int?>("--level")
            { Description = CliText.Get("Cli_ClassicCommand_CreateLevelExportCommand_levelOption_Help") };
        var infOption = new Option<string?>("--inf")
            { Description = CliText.Get("Cli_ClassicCommand_CreateLevelExportCommand_infOption_Help") };
        command.Arguments.Add(inputArg);
        command.Options.Add(entryOption);
        command.Options.Add(outputOption);
        command.Options.Add(pngOption);
        command.Options.Add(levelOption);
        command.Options.Add(infOption);
        command.SetAction((parseResult, _) => Guarded(() =>
        {
            var input = parseResult.GetValue(inputArg)!;
            var entry = parseResult.GetValue(entryOption);
            var output = parseResult.GetValue(outputOption)!;
            // Arena .MIF / .RMD levels (loose, or a GLOBAL.BSA entry) take their own route.
            if (ArenaLevelCommandSupport.IsArenaLevel(input, entry))
            {
                ArenaLevelCommandSupport.Export(
                    input, entry, output, parseResult.GetValue(levelOption), parseResult.GetValue(infOption));
                return;
            }

            RunLevelExport(input, entry, output, parseResult.GetValue(pngOption));
        }));
        return command;
    }

    private static void RunLevelExport(string input, string? entryName, string outputDir, bool png)
    {
        if (IsRedguardMap(input))
        {
            RunRedguardLevelExport(input, outputDir, png);
            return;
        }

        var path = ResolveLevelPath(input);
        Bs6File level;
        string meshDirectory;
        if (Bs6File.IsBs6FileName(Path.GetFileName(path)))
        {
            level = Bs6File.Parse(File.ReadAllBytes(path), Path.GetFileName(path));
            meshDirectory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        }
        else
        {
            if (entryName is null)
            {
                throw new InvalidOperationException(
                    $"{Path.GetFileName(path)} holds many levels — pass --entry <name>.");
            }

            using var archive = ArchiveReader.Open(path);
            var entry = archive.ListFiles()
                            .FirstOrDefault(e => e.Name.Equals(entryName, StringComparison.OrdinalIgnoreCase))
                        ?? throw new InvalidOperationException(
                            $"No level named '{entryName}' in {Path.GetFileName(path)}.");
            level = Bs6File.Parse(archive.ReadFile(entry.FullPath)!, entry.Name);
            meshDirectory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        }

        using var meshes = BattlespireMeshLibrary.Open(meshDirectory);
        var assembly = Bs6SceneAssembler.Assemble(level, meshes.Resolve);
        if (assembly.Instances.Count == 0)
        {
            throw new InvalidOperationException(
                $"{level.Name} resolved none of its {assembly.Placed} placements against {meshDirectory}.");
        }

        // ⚑ Flats resolve by NAME through BSI.BSA, which decodes — they were never blocked on the
        // undecoded mesh-texture mapping, and they carry the level's monsters, items and flames.
        // Since 2026-10-07 only the FLADs GAME.EXE draws get a billboard, W x H texels at BHDR +22 / 256
        // world units each; its nine marker FILNs (start, stuff, monster1, ...) are kept as markers.
        using var sprites = BattlespireFlatSpriteSource.Open(ArchiveReader.Opener, meshDirectory);
        var flats = Bs6SceneAssembler.AssembleFlats(level.Flats, sprites.SizeOf, sprites.Register);

        // ⚑ Mesh textures resolve by NAME too, since 2026-09-08: a plane's 32-bit key is the
        // base-40 encoding of its BSI stem (GAME.EXE FUN_00075154 / FUN_00073FC8), so meshes and
        // flats both draw on BSI.BSA — flats under their reserved archive number, meshes by key.
        using var textures = BattlespireTextureResolver.Open(ArchiveReader.Opener, meshDirectory);
        var stem = Path.GetFileNameWithoutExtension(level.Name).ToUpperInvariant();
        var outputPath = Path.Combine(outputDir, stem + ".glb");
        XnGineMeshGlbExporter.WriteScene(
            stem, [.. assembly.Instances, .. flats.Instances], outputPath,
            (archive, record) => archive == Bs6FlatBillboard.FlatTextureArchive
                ? sprites.Resolve(archive, record)
                : textures.Resolve(archive, record));

        PrintLevel(level);
        AnsiConsole.MarkupLine(
            "[green]Wrote[/] {0} [grey]({1} of {2} placements assembled from {3} archived + {4} loose meshes)[/]",
            Markup.Escape(outputPath), assembly.Resolved, assembly.Placed, meshes.ArchivedCount, meshes.LooseCount);
        if (assembly.MissingNames.Count > 0)
        {
            AnsiConsole.MarkupLine("[yellow]{0} mesh name(s) unresolved:[/] {1}",
                assembly.MissingNames.Count,
                Markup.Escape(string.Join(", ", assembly.MissingNames.Take(12))));
        }

        AnsiConsole.MarkupLine(
            "[grey]{0} of {1} flats placed as textured billboards (sprites resolve by name through BSI.BSA).[/]",
            flats.Instances.Count, flats.Placed);
        if (flats.Markers.Count > 0)
        {
            // GAME.EXE makes these FLADs object type 0x22, which it never draws (Bs6FlatRules).
            AnsiConsole.MarkupLine(
                "[grey]{0} flat(s) kept out of the GLB as markers GAME.EXE never draws (object type 0x22).[/]",
                flats.Markers.Count);
        }
        if (textures.MissingNames.Count > 0)
        {
            AnsiConsole.MarkupLine("[yellow]{0} mesh texture name(s) absent from BSI.BSA:[/] {1}",
                textures.MissingNames.Count, Markup.Escape(string.Join(", ", textures.MissingNames.Take(12))));
        }
        if (flats.MissingSprites.Count > 0)
        {
            AnsiConsole.MarkupLine("[yellow]{0} sprite name(s) unresolved:[/] {1}",
                flats.MissingSprites.Count, Markup.Escape(string.Join(", ", flats.MissingSprites.Take(8))));
        }

    }

    private static string ResolveLevelPath(string input)
    {
        if (File.Exists(input))
        {
            return input;
        }

        if (!Directory.Exists(input))
        {
            throw new FileNotFoundException($"Input not found: {input}", input);
        }

        foreach (var candidate in new[] { Path.Combine(input, "BS6.BSA"), Path.Combine(input, "GAMEDATA", "BS6.BSA") })
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException($"No BS6.BSA under '{input}' (or its GAMEDATA).", input);
    }

    /// <summary>True when the input is a Redguard <c>maps\*.RGM</c> — by CONTENT (the <c>RAHD</c> tag), not by name.</summary>
    private static bool IsRedguardMap(string input)
    {
        if (!File.Exists(input))
        {
            return false;
        }

        Span<byte> head = stackalloc byte[RedguardRgmFile.ChunkHeaderLength];
        using var stream = File.OpenRead(input);
        var read = stream.Read(head);
        return RedguardRgmFile.IsRgmFile(head[..read]);
    }

    /// <summary>
    ///     Assembles one Redguard map into a textured GLB — its <c>MPSO</c> statics, <c>MPOB</c>
    ///     placements, <c>MPSF</c> flats and, for an outdoor world, the <c>.WLD</c> terrain — through
    ///     the same <see cref="RedguardLevelLoader" /> the GUI's level pane uses. Optionally leaves a
    ///     top-down and an oblique PNG beside it as a visual oracle.
    /// </summary>
    private static void RunRedguardLevelExport(string input, string outputDir, bool png)
    {
        using var level = RedguardLevelLoader.Load(input);
        if (level.Scene.Instances.Count == 0)
        {
            throw new InvalidOperationException(
                $"{level.Stem} resolved none of its {level.Scene.StaticsPlaced + level.Scene.PlacementsPlaced} statics and placements against {level.MeshArchiveName}.");
        }

        var outputPath = Path.Combine(outputDir, level.Stem + ".glb");
        var textured = 0;
        XnGineMeshGlbExporter.WriteScene(level.Stem, level.Instances, outputPath, (archive, record) =>
        {
            var image = level.Textures.Resolve(archive, record);
            if (image is not null)
            {
                textured++;
            }

            return image;
        });

        PrintRedguardLevel(level);
        AnsiConsole.MarkupLine(
            "[green]Wrote[/] {0} [grey]({1} instances; {2} material(s) textured through {3}{4})[/]",
            Markup.Escape(outputPath), level.Instances.Count, textured, Markup.Escape(level.PaletteName),
            level.Textures.UsesFxArt ? ", 3dfx fxart preferred" : ", software 3dart");

        if (!png)
        {
            return;
        }

        foreach (var (suffix, azimuth, elevation) in new[] { ("top", 0f, 90f), ("oblique", 45f, 30f) })
        {
            var sprite = XnGineScenePreviewRenderer.Render(level.Instances, azimuth, elevation, 1024);
            if (sprite is null)
            {
                continue;
            }

            var pngPath = Path.Combine(outputDir, $"{level.Stem}_{suffix}.png");
            PngWriter.SaveRgba(sprite.Pixels, sprite.Width, sprite.Height, pngPath);
            AnsiConsole.MarkupLine("[green]Wrote[/] {0} [grey]({1}x{2})[/]", Markup.Escape(pngPath), sprite.Width,
                sprite.Height);
        }
    }

    private static void RunRedguardLevelInfo(string input)
    {
        using var level = RedguardLevelLoader.Load(input);
        PrintRedguardLevel(level);
    }

    private static void PrintRedguardLevel(RedguardLevelAssembly level)
    {
        var map = level.Map;
        var scene = level.Scene;
        AnsiConsole.MarkupLine("[bold]{0}[/] [grey](Redguard map; meshes from {1}, {2} segments)[/]",
            Markup.Escape(map.Name), Markup.Escape(level.MeshArchiveName), level.MeshArchiveCount);
        AnsiConsole.MarkupLine(
            "  statics {0} placed, {1} resolved; object placements {2} with a mesh, {3} resolved; flats {4} of {5} placed; {6} lights, {7} markers, {8} ropes",
            scene.StaticsPlaced, scene.StaticsResolved, scene.PlacementsPlaced, scene.PlacementsResolved,
            level.Flats.Instances.Count, level.Flats.Placed, map.Lights.Count, map.Markers.Count, map.Ropes.Count);
        AnsiConsole.MarkupLine("  palette {0}; terrain {1}",
            Markup.Escape(level.PaletteName),
            level.TerrainName is null ? "none (interior)" : Markup.Escape(level.TerrainName));

        if (scene.MissingNames.Count > 0)
        {
            AnsiConsole.MarkupLine("  [yellow]{0} mesh name(s) unresolved:[/] {1}",
                scene.MissingNames.Count, Markup.Escape(string.Join(", ", scene.MissingNames.Take(12))));
        }

        // An empty ROB placeholder stands for the loose .3DC of its name, drawn at frame 0 with its recovered UVs
        // (the frame is an approximation, O-4), and an actor row draws a still of its RAGR rest frame; say so. The
        // GUI's 3D level pane shows the same lines.
        if (level.LooseKeyframeNote is { } looseNote)
        {
            AnsiConsole.MarkupLine("  {0}", Markup.Escape(looseNote));
        }

        if (level.ActorNote is { } actorNote)
        {
            AnsiConsole.MarkupLine("  {0}", Markup.Escape(actorNote));
        }

        if (level.Flats.MissingTextures.Count > 0)
        {
            AnsiConsole.MarkupLine("  [yellow]{0} flat texture(s) unresolved:[/] {1}",
                level.Flats.MissingTextures.Count, Markup.Escape(string.Join(", ", level.Flats.MissingTextures.Take(8))));
        }

        // A flat whose 256 + scale word is not positive is drawn with RG.EXE's 16-bit wrap; say so (none on retail).
        if (level.Flats.WrappedScaleNote is { } wrappedNote)
        {
            AnsiConsole.MarkupLine("  [yellow]{0}[/]", Markup.Escape(wrappedNote));
        }

        foreach (var (name, reason) in level.MeshFailures.Take(6))
        {
            AnsiConsole.MarkupLine("  [red]unparsed[/] {0}: {1}", Markup.Escape(name), Markup.Escape(reason));
        }

        var bounds = scene.Instances
            .Select(i => System.Numerics.Vector3.Transform(System.Numerics.Vector3.Zero, i.Transform))
            .ToList();
        if (bounds.Count > 0)
        {
            AnsiConsole.MarkupLine("  origins span ({0:F0}, {1:F0}, {2:F0}) to ({3:F0}, {4:F0}, {5:F0}) world units (Y negative-up)",
                bounds.Min(b => b.X), bounds.Min(b => b.Y), bounds.Min(b => b.Z),
                bounds.Max(b => b.X), bounds.Max(b => b.Y), bounds.Max(b => b.Z));
        }

        var mostPlaced = scene.Instances
            .Select(i => i.Name[(i.Name.LastIndexOf('_') + 1)..])
            .GroupBy(n => n, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Take(12)
            .Select(g => $"{g.Key} x{g.Count()}");
        AnsiConsole.MarkupLine("  most placed: {0}", Markup.Escape(string.Join(", ", mostPlaced)));
    }

    private static void RunLevelInfo(string input, string? entryName)
    {
        if (IsRedguardMap(input))
        {
            RunRedguardLevelInfo(input);
            return;
        }

        var path = ResolveLevelPath(input);
        if (Bs6File.IsBs6FileName(Path.GetFileName(path)))
        {
            PrintLevel(Bs6File.Parse(File.ReadAllBytes(path), Path.GetFileName(path)));
            return;
        }

        using var archive = ArchiveReader.Open(path);
        var entries = archive.ListFiles();
        if (entryName is not null)
        {
            var entry = entries.FirstOrDefault(e => e.Name.Equals(entryName, StringComparison.OrdinalIgnoreCase))
                        ?? throw new InvalidOperationException(
                            $"No level named '{entryName}' in {Path.GetFileName(path)}.");
            PrintLevel(Bs6File.Parse(archive.ReadFile(entry.FullPath)!, entry.Name));
            return;
        }

        var levels = 0;
        var meshNames = 0;
        var objects = 0;
        var lights = 0;
        var flats = 0;
        var markers = 0;
        var failures = new List<string>();
        foreach (var entry in entries)
        {
            var bytes = archive.ReadFile(entry.FullPath);
            if (bytes is null)
            {
                continue;
            }

            try
            {
                var level = Bs6File.Parse(bytes, entry.Name);
                levels++;
                meshNames += level.MeshNames.Count;
                objects += level.Objects.Count;
                lights += level.Lights.Count;
                flats += level.Flats.Count;
                markers += CountMarkers(level);
            }
            catch (InvalidDataException e)
            {
                failures.Add($"{entry.Name}: {e.Message}");
            }
        }

        AnsiConsole.MarkupLine("[bold cyan]{0}[/] — [grey]{1} entries, {2} levels[/]",
            Markup.Escape(Path.GetFileName(path)), entries.Count, levels);
        AnsiConsole.MarkupLine(
            "[grey]{0:N0} mesh-list names, {1:N0} placed meshes, {2:N0} lights, {3:N0} flats ({4:N0} drawn, {5:N0} markers).[/]",
            meshNames, objects, lights, flats, flats - markers, markers);
        foreach (var failure in failures)
        {
            AnsiConsole.MarkupLine("[red]unparsed[/] {0}", Markup.Escape(failure));
        }
    }

    /// <summary>The FLADs of a level GAME.EXE makes markers (object type 0x22) and never draws (Bs6FlatRules).</summary>
    private static int CountMarkers(Bs6File level)
    {
        return level.Flats.Count(static flat => Bs6FlatRules.MarkerRuleOf(flat.FileName) is not null);
    }

    /// <summary>Marker kinds with their counts, the most frequent first: <c>monster1 x54, restart x16</c>.</summary>
    private static string MarkerCensus(IEnumerable<string> kinds)
    {
        return string.Join(", ", kinds
            .GroupBy(static kind => kind, StringComparer.Ordinal)
            .OrderByDescending(static group => group.Count())
            .ThenBy(static group => group.Key, StringComparer.Ordinal)
            .Select(static group => string.Create(CultureInfo.InvariantCulture, $"{group.Key} x{group.Count()}")));
    }

    private static void PrintLevel(Bs6File level)
    {
        AnsiConsole.MarkupLine("[bold]{0}[/]", Markup.Escape(level.Name));
        var markers = level.Flats
            .Select(static flat => Bs6FlatRules.MarkerRuleOf(flat.FileName)?.Name)
            .OfType<string>()
            .ToList();
        AnsiConsole.MarkupLine(
            "  {0} meshes listed, {1} placed; {2} lights, {3} flats ({4} drawn, {5} markers); {6} views, {7} snap grids",
            level.MeshNames.Count, level.Objects.Count, level.Lights.Count, level.Flats.Count,
            level.Flats.Count - markers.Count, markers.Count, level.ViewCount, level.SnapCount);
        if (markers.Count > 0)
        {
            // GAME.EXE makes these FLADs object type 0x22, which it never draws (Bs6FlatRules).
            AnsiConsole.MarkupLine("  flat markers: {0}", Markup.Escape(MarkerCensus(markers)));
        }

        if (level.BoundingBox is { } box)
        {
            AnsiConsole.MarkupLine("  bounds ({0}, {1}, {2}) to ({3}, {4}, {5}); radius {6}; centre ({7}, {8}, {9})",
                box.Min.X, box.Min.Y, box.Min.Z, box.Max.X, box.Max.Y, box.Max.Z,
                level.Radius, level.Center.X, level.Center.Y, level.Center.Z);
        }

        AnsiConsole.MarkupLine("  water {0}, bits 0x{1:X}{2}",
            level.Water, level.Bits,
            level.TextureDirectory is null ? string.Empty : $", authored in {Markup.Escape(level.TextureDirectory)}");

        var placed = level.Objects
            .Where(o => o.MeshIndex >= 0 && o.MeshIndex < level.MeshNames.Count)
            .GroupBy(o => level.MeshNames[o.MeshIndex])
            .OrderByDescending(g => g.Count())
            .ThenBy(g => g.Key, StringComparer.Ordinal)
            .Take(12)
            .Select(g => $"{g.Key} x{g.Count()}");
        AnsiConsole.MarkupLine("  most placed: {0}", Markup.Escape(string.Join(", ", placed)));

        var dangling = level.Objects.Count(o => o.MeshIndex < 0 || o.MeshIndex >= level.MeshNames.Count);
        if (dangling > 0)
        {
            AnsiConsole.MarkupLine("  [yellow]{0} placement(s) index past the mesh list[/]", dangling);
        }
    }

    private static Command CreateDungeonCommand()
    {
        var command = new Command("dungeon",
            CliText.Get("Cli_ClassicCommand_CreateDungeonCommand_command_Help"));
        command.Subcommands.Add(CreateDungeonInfoCommand());
        command.Subcommands.Add(CreateDungeonExportCommand());
        return command;
    }

    private static Command CreateDungeonInfoCommand()
    {
        var command = new Command("info", CliText.Get("Cli_ClassicCommand_CreateDungeonInfoCommand_command_Help"));
        var inputArg = new Argument<string>("input") { Description = CliText.Get("Cli_ClassicCommand_CreateDungeonInfoCommand_inputArg_Help") };
        var entryOption = new Option<string?>("--entry", "-e") { Description = CliText.Get("Cli_ClassicCommand_CreateDungeonInfoCommand_entryOption_Help") };
        var limitOption = new Option<int>("--limit", "-l")
            { Description = CliText.Get("Cli_ClassicCommand_CreateDungeonInfoCommand_limitOption_Help"), DefaultValueFactory = _ => 40 };
        command.Arguments.Add(inputArg);
        command.Options.Add(entryOption);
        command.Options.Add(limitOption);
        command.SetAction((parseResult, _) => Guarded(() => RunDungeonInfo(
            parseResult.GetValue(inputArg)!,
            parseResult.GetValue(entryOption),
            parseResult.GetValue(limitOption))));
        return command;
    }

    private static Command CreateDungeonExportCommand()
    {
        var command = new Command("export", CliText.Get("Cli_ClassicCommand_CreateDungeonExportCommand_command_Help"));
        var inputArg = new Argument<string>("input") { Description = CliText.Get("Cli_ClassicCommand_CreateDungeonExportCommand_inputArg_Help") };
        var entryOption = new Option<string>("--entry", "-e")
            { Description = CliText.Get("Cli_ClassicCommand_CreateDungeonExportCommand_entryOption_Help"), Required = true };
        var outputOption = new Option<string>("--output", "-o") { Description = CliText.Get("Cli_ClassicCommand_CreateDungeonExportCommand_outputOption_Help"), Required = true };
        command.Arguments.Add(inputArg);
        command.Options.Add(entryOption);
        command.Options.Add(outputOption);
        command.SetAction((parseResult, _) => Guarded(() => RunDungeonExport(
            parseResult.GetValue(inputArg)!,
            parseResult.GetValue(entryOption)!,
            parseResult.GetValue(outputOption)!)));
        return command;
    }

    /// <summary>Finds a location carrying a dungeon by name, preferring an exact match.</summary>
    private static DaggerfallLocation RequireDungeonLocation(DaggerfallMapsFile maps, string name)
    {
        var matches = maps.Regions
            .SelectMany(r => r.Locations)
            .Where(l => l.Dungeon is not null)
            .Where(l => l.Name.Contains(name, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (matches.Count == 0)
        {
            throw new InvalidOperationException($"No dungeon whose name contains '{name}'.");
        }

        // An exact match wins over a longer name that merely contains it.
        return matches.Find(l => l.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? matches[0];
    }

    private static void RunDungeonInfo(string input, string? entryName, int limit)
    {
        var arena2 = Path.GetDirectoryName(Path.GetFullPath(ResolveBlocksPath(input)))!;
        var maps = DaggerfallMapsFile.Open(ArchiveReader.Opener, Path.Combine(arena2, "MAPS.BSA"));

        if (entryName is null)
        {
            var all = maps.Regions
                .SelectMany(r => r.Locations.Select(l => (Region: r.Name, Location: l)))
                .Where(x => x.Location.Dungeon is not null)
                .ToList();

            AnsiConsole.MarkupLine("[bold]{0}[/] dungeons across {1} regions", all.Count, maps.Regions.Count);
            var table = new Table().AddColumns("Region", "Location", "Type", "Blocks");
            foreach (var (region, location) in all.Take(limit))
            {
                table.AddRow(
                    Markup.Escape(region),
                    Markup.Escape(location.Name),
                    location.DungeonType.ToString(),
                    location.Dungeon!.Blocks.Count.ToString(CultureInfo.InvariantCulture));
            }

            AnsiConsole.Write(table);
            return;
        }

        var found = RequireDungeonLocation(maps, entryName);
        var dungeon = found.Dungeon!;
        AnsiConsole.MarkupLine(
            "[bold]{0}[/] - {1}, {2} block(s), {3} door(s)",
            Markup.Escape(found.Name), found.DungeonType, dungeon.Blocks.Count, dungeon.DoorCount);

        var grid = new Table().AddColumns("X", "Z", "Block", "Start");
        foreach (var block in dungeon.Blocks)
        {
            grid.AddRow(
                block.X.ToString(CultureInfo.InvariantCulture),
                block.Z.ToString(CultureInfo.InvariantCulture),
                Markup.Escape(DaggerfallDungeonBlockName.Resolve(block) ?? "(unnamed family)"),
                block.IsStartingBlock ? "yes" : string.Empty);
        }

        AnsiConsole.Write(grid);
    }

    private static void RunDungeonExport(string input, string entryName, string outputDir)
    {
        var blocksPath = ResolveBlocksPath(input);
        var arena2 = Path.GetDirectoryName(Path.GetFullPath(blocksPath))!;
        var maps = DaggerfallMapsFile.Open(ArchiveReader.Opener, Path.Combine(arena2, "MAPS.BSA"));
        var found = RequireDungeonLocation(maps, entryName);
        var blocks = DaggerfallBlocksFile.Open(blocksPath);
        var meshes = DaggerfallMeshLibrary.Open(arena2);

        // A dungeon repeats blocks across its grid, so parse each named block once.
        var parsed = new Dictionary<string, DaggerfallRdbBlock?>(StringComparer.OrdinalIgnoreCase);

        DaggerfallRdbBlock? ResolveBlock(string name)
        {
            if (parsed.TryGetValue(name, out var cached))
            {
                return cached;
            }

            var index = blocks.IndexOf(name);
            var block = index < 0 ? null : blocks.ParseRdb(index);
            parsed[name] = block;
            return block;
        }

        var assembly = DaggerfallDungeonSceneAssembler.Assemble(
            found.Name, found.Dungeon!.Blocks, ResolveBlock, meshes.Resolve);

        if (assembly.Instances.Count == 0)
        {
            throw new InvalidOperationException(
                $"'{found.Name}' assembled no geometry from {assembly.BlocksPlaced} block(s).");
        }

        Directory.CreateDirectory(outputDir);
        var stem = new string([.. found.Name.Select(c => char.IsLetterOrDigit(c) ? c : '_')]);
        var written = new List<string>();
        WriteBlockGlb(arena2, outputDir, stem, assembly.Instances, assembly.Placed, [], written,
            DungeonTextureVariants(arena2, found.Dungeon));

        AnsiConsole.MarkupLine(
            "[bold]{0}[/] - {1}, {2} block(s) placed, {3} object(s)",
            Markup.Escape(found.Name), found.DungeonType, assembly.BlocksPlaced, assembly.Placed);
        if (assembly.MissingBlockNames.Count > 0)
        {
            AnsiConsole.MarkupLine("[yellow]{0} block(s) not in the archive:[/] {1}",
                assembly.MissingBlockNames.Count,
                Markup.Escape(string.Join(", ", assembly.MissingBlockNames.Take(8))));
        }

        foreach (var file in written)
        {
            AnsiConsole.MarkupLine("[green]Wrote[/] {0}", Markup.Escape(file));
        }
    }

    /// <summary>
    ///     A dungeon's texture context (B5), as the dungeon scene reader takes it
    ///     (<see cref="DaggerfallDungeonSceneModelReader.TextureVariants(DaggerfallPakFile, string, int, int, ushort)" />):
    ///     the climate CLIMATE.PAK holds at the dungeon's origin and sub_1478f's table for its location id.
    /// </summary>
    private static DaggerfallTextureVariants DungeonTextureVariants(string arena2, DaggerfallDungeon? dungeon)
    {
        if (dungeon is null)
        {
            return DaggerfallTextureVariants.DungeonBlockAlone;
        }

        var path = Path.Combine(arena2, DaggerfallDungeonSceneModelReader.ClimateFileName);
        DaggerfallPakFile? pak = null;
        string? reason = null;
        if (!File.Exists(path))
        {
            reason = path + " does not exist";
        }
        else
        {
            try
            {
                pak = DaggerfallPakFile.Parse(File.ReadAllBytes(path), DaggerfallDungeonSceneModelReader.ClimateFileName);
            }
            catch (InvalidDataException error)
            {
                reason = error.Message;
            }
        }

        return DaggerfallDungeonSceneModelReader.TextureVariants(pak, reason, dungeon.OriginX, dungeon.OriginZ,
            dungeon.LocationId);
    }

    private static Command CreateBlockCommand()
    {
        var command = new Command("block", CliText.Get("Cli_ClassicCommand_CreateBlockCommand_command_Help"));
        command.Subcommands.Add(CreateBlockInfoCommand());
        command.Subcommands.Add(CreateBlockExportCommand());
        return command;
    }

    private static Command CreateBlockInfoCommand()
    {
        var command = new Command("info", CliText.Get("Cli_ClassicCommand_CreateBlockInfoCommand_command_Help"));
        var inputArg = new Argument<string>("input")
            { Description = CliText.Get("Cli_ClassicCommand_CreateBlockInfoCommand_inputArg_Help") };
        var entryOption = new Option<string?>("--entry", "-e")
            { Description = CliText.Get("Cli_ClassicCommand_CreateBlockInfoCommand_entryOption_Help") };
        command.Arguments.Add(inputArg);
        command.Options.Add(entryOption);
        command.SetAction((parseResult, _) => Guarded(() => RunBlockInfo(
            parseResult.GetValue(inputArg)!,
            parseResult.GetValue(entryOption))));
        return command;
    }

    private static Command CreateBlockExportCommand()
    {
        var command = new Command("export",
            CliText.Get("Cli_ClassicCommand_CreateBlockExportCommand_command_Help"));
        var inputArg = new Argument<string>("input")
            { Description = CliText.Get("Cli_ClassicCommand_CreateBlockExportCommand_inputArg_Help") };
        var entryOption = new Option<string>("--entry", "-e") { Description = CliText.Get("Cli_ClassicCommand_CreateBlockExportCommand_entryOption_Help"), Required = true };
        var outputOption = new Option<string>("--output", "-o")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateBlockExportCommand_outputOption_Help"),
            DefaultValueFactory = _ => "TestOutput/classic-blocks"
        };
        var scaleOption = new Option<int>("--scale")
        {
            Description =
                CliText.Get("Cli_ClassicCommand_CreateBlockExportCommand_scaleOption_Help"),
            DefaultValueFactory = _ => 8
        };
        var colorsOption = new Option<string>("--colors")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateBlockExportCommand_colorsOption_Help"),
            DefaultValueFactory = _ => AutomapColors
        };
        colorsOption.AcceptOnlyFromAmong(AutomapColors, DiagnosticColors);
        command.Arguments.Add(inputArg);
        command.Options.Add(entryOption);
        command.Options.Add(outputOption);
        command.Options.Add(scaleOption);
        command.Options.Add(colorsOption);
        command.SetAction((parseResult, _) => Guarded(() => RunBlockExport(
            parseResult.GetValue(inputArg)!,
            parseResult.GetValue(entryOption)!,
            parseResult.GetValue(outputOption)!,
            parseResult.GetValue(scaleOption),
            string.Equals(parseResult.GetValue(colorsOption), AutomapColors, StringComparison.Ordinal))));
        return command;
    }

    private static string ResolveBlocksPath(string input)
    {
        if (File.Exists(input))
        {
            return input;
        }

        if (!Directory.Exists(input))
        {
            throw new FileNotFoundException($"Input not found: {input}", input);
        }

        foreach (var candidate in new[]
                 {
                     Path.Combine(input, DaggerfallBlocksFile.FileName),
                     Path.Combine(input, "ARENA2", DaggerfallBlocksFile.FileName)
                 })
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException($"No {DaggerfallBlocksFile.FileName} under '{input}' (or its ARENA2).", input);
    }

    private static void RunBlockInfo(string input, string? entryName)
    {
        var path = ResolveBlocksPath(input);
        var blocks = DaggerfallBlocksFile.Open(path);

        if (entryName is not null)
        {
            var index = blocks.IndexOf(entryName);
            if (index < 0)
            {
                throw new InvalidOperationException($"No block named '{entryName}'.");
            }

            PrintBlock(blocks, index);
            return;
        }

        var byType = new Dictionary<DaggerfallBlockType, int>();
        var rmbModels = 0;
        var rmbSubBlocks = 0;
        var rdbObjects = 0;
        var failures = new List<string>();
        for (var i = 0; i < blocks.Count; i++)
        {
            var type = blocks.TypeAt(i);
            byType[type] = byType.GetValueOrDefault(type) + 1;
            try
            {
                switch (type)
                {
                    case DaggerfallBlockType.Rmb:
                        var rmb = blocks.ParseRmb(i);
                        rmbModels += rmb.AllModels.Count();
                        rmbSubBlocks += rmb.SubRecords.Count;
                        break;
                    case DaggerfallBlockType.Rdb:
                        rdbObjects += blocks.ParseRdb(i).AllObjects.Count();
                        break;
                }
            }
            catch (InvalidDataException e)
            {
                failures.Add($"{blocks.Name(i)}: {e.Message}");
            }
        }

        AnsiConsole.MarkupLine("[bold cyan]{0}[/] — [grey]{1} records[/]", Markup.Escape(Path.GetFileName(path)),
            blocks.Count);
        var table = new Table().Border(TableBorder.Rounded).AddColumn("Kind")
            .AddColumn("Records", c => c.RightAligned());
        foreach (var (type, count) in byType.OrderBy(kvp => kvp.Key))
        {
            table.AddRow(type.ToString().ToUpperInvariant(), count.ToString("N0", CultureInfo.InvariantCulture));
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine("[grey]RMB: {0:N0} sub-blocks, {1:N0} placed models. RDB: {2:N0} objects.[/]",
            rmbSubBlocks, rmbModels, rdbObjects);
        foreach (var failure in failures)
        {
            AnsiConsole.MarkupLine("[red]unparsed[/] {0}", Markup.Escape(failure));
        }
    }

    private static void PrintBlock(DaggerfallBlocksFile blocks, int index)
    {
        var name = blocks.Name(index);
        var type = blocks.TypeAt(index);
        AnsiConsole.MarkupLine("[bold]{0}[/] [grey](record #{1}, {2}, {3:N0} bytes)[/]",
            Markup.Escape(name), index, type.ToString().ToUpperInvariant(), blocks.RecordBytes(index).Length);

        switch (type)
        {
            case DaggerfallBlockType.Rmb:
                PrintRmb(blocks.ParseRmb(index));
                break;
            case DaggerfallBlockType.Rdb:
                PrintRdb(blocks.ParseRdb(index));
                break;
        }
    }

    private static void PrintRmb(DaggerfallRmbBlock block)
    {
        AnsiConsole.MarkupLine("  header name [yellow]{0}[/], {1} sub-blocks, {2} loose models, {3} loose flats",
            Markup.Escape(block.HeaderName), block.SubRecords.Count, block.Misc3dObjects.Count, block.MiscFlats.Count);
        for (var i = 0; i < block.SubRecords.Count; i++)
        {
            var sub = block.SubRecords[i];
            var building = block.Buildings[i];
            AnsiConsole.MarkupLine(
                "  [grey]#{0}[/] {1} q{2} at ({3}, {4}) rot {5:F1}° — ext {6} models/{7} flats/{8} doors, int {9} models/{10} flats/{11} people/{12} doors",
                i, building.BuildingType, building.Quality, sub.XPos, sub.ZPos,
                sub.YRotation / DaggerfallRmbBlock.RotationDivisor,
                sub.Exterior.Models.Count, sub.Exterior.Flats.Count, sub.Exterior.Doors.Count,
                sub.Interior.Models.Count, sub.Interior.Flats.Count, sub.Interior.People.Count,
                sub.Interior.Doors.Count);
        }

        var modelIds = block.AllModels.Select(m => m.ModelId).Distinct().Order().ToList();
        AnsiConsole.MarkupLine("  model ids ({0}): {1}", modelIds.Count,
            Markup.Escape(string.Join(", ", modelIds.Take(24).Select(id => id.ToString(CultureInfo.InvariantCulture))) +
                          (modelIds.Count > 24 ? ", …" : string.Empty)));
        var textures = block.GroundTiles.Select(t => t.TextureRecord).Distinct().Order().ToList();
        AnsiConsole.MarkupLine("  ground texture records: {0}; scenery on {1} tiles",
            Markup.Escape(string.Join(", ", textures.Select(t => t.ToString(CultureInfo.InvariantCulture)))),
            block.GroundScenery.Count(s => s.HasScenery));
    }

    private static void PrintRdb(DaggerfallRdbBlock block)
    {
        var objects = block.AllObjects.ToList();
        AnsiConsole.MarkupLine("  {0} dungeon block, {1}x{2} object lists ({3} used), DAGR tag '{4}'",
            block.Type, block.Width, block.Height, block.ObjectRoots.Count(r => r.Objects.Count > 0),
            Markup.Escape(block.ObjectHeader.Dagr));
        AnsiConsole.MarkupLine("  {0} objects: {1} models, {2} flats, {3} lights; {4} actions",
            objects.Count,
            objects.Count(o => o.Type == DaggerfallRdbResourceType.Model),
            objects.Count(o => o.Type == DaggerfallRdbResourceType.Flat),
            objects.Count(o => o.Type == DaggerfallRdbResourceType.Light),
            objects.Count(o => o.Model?.Action is not null));

        var modelIds = objects.Select(o => o.Model)
            .OfType<DaggerfallRdbModelResource>()
            .Select(m => block.ModelReferences[m.ModelIndex])
            .Where(r => r.ModelIdNumber is not null)
            .Select(r => $"{r.ModelId}{(r.Description.Length > 0 ? "/" + r.Description : string.Empty)}")
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();
        AnsiConsole.MarkupLine("  model references ({0}): {1}", modelIds.Count,
            Markup.Escape(string.Join(", ", modelIds.Take(24)) + (modelIds.Count > 24 ? ", …" : string.Empty)));
    }

    private static void RunBlockExport(string input, string entryName, string outputDir, int scale, bool gameColors)
    {
        var path = ResolveBlocksPath(input);
        var blocks = DaggerfallBlocksFile.Open(path);
        var index = blocks.IndexOf(entryName);
        if (index < 0)
        {
            throw new InvalidOperationException($"No block named '{entryName}'.");
        }

        Directory.CreateDirectory(outputDir);
        var stem = Path.GetFileNameWithoutExtension(blocks.Name(index)).ToUpperInvariant();
        var written = new List<string>();

        // ⚑ The GLB is the explorable artefact; the PNGs beside it stay because a top-down plan
        // reads a dungeon's shape at a glance in a way a 3D scene does not. ARCH3D.BSA sits beside
        // BLOCKS.BSA in ARENA2, so one library serves every placement in the block — opened ONCE,
        // since a block repeats the same corridor piece dozens of times.
        var dataRoot = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var meshes = DaggerfallMeshLibrary.TryOpen(dataRoot);

        switch (blocks.TypeAt(index))
        {
            case DaggerfallBlockType.Rmb:
                var rmb = blocks.ParseRmb(index);
                var automap = RenderBlockAutomap(rmb, dataRoot, gameColors, scale);
                var automapPath = Path.Combine(outputDir, stem + "_automap.png");
                PngWriter.SaveRgba(automap.Pixels, automap.Width, automap.Height, automapPath);
                written.Add(automapPath);
                var ground = DaggerfallBlockRenderer.RenderGround(rmb, scale * 4);
                var groundPath = Path.Combine(outputDir, stem + "_ground.png");
                PngWriter.SaveRgba(ground.Pixels, ground.Width, ground.Height, groundPath);
                written.Add(groundPath);
                if (meshes is not null)
                {
                    var rmbScene = DaggerfallBlockSceneAssembler.Assemble(rmb.Name, rmb.SubRecords, meshes.Resolve);
                    WriteBlockGlb(dataRoot, outputDir, stem, rmbScene.Instances, rmbScene.Placed, rmbScene.MissingIds,
                        written, DaggerfallTextureVariants.ExteriorDefault);
                }

                PrintRmb(rmb);
                break;
            case DaggerfallBlockType.Rdb:
                var rdb = blocks.ParseRdb(index);
                var plan = DaggerfallBlockRenderer.RenderDungeonPlan(rdb, scale * 64);
                var planPath = Path.Combine(outputDir, stem + "_plan.png");
                PngWriter.SaveRgba(plan.Pixels, plan.Width, plan.Height, planPath);
                written.Add(planPath);
                if (meshes is not null)
                {
                    var rdbScene = DaggerfallRdbSceneAssembler.Assemble(
                        rdb.Name, rdb.ModelReferences, rdb.AllObjects, meshes.Resolve);
                    WriteBlockGlb(dataRoot, outputDir, stem, rdbScene.Instances, rdbScene.Placed, rdbScene.MissingIds,
                        written, DaggerfallTextureVariants.DungeonBlockAlone);
                }

                PrintRdb(rdb);
                break;
            default:
                throw new NotSupportedException(
                    $"{blocks.Name(index)} is a {blocks.TypeAt(index)} record; only RMB and RDB blocks render.");
        }

        foreach (var file in written)
        {
            AnsiConsole.MarkupLine("[green]Wrote[/] {0}", Markup.Escape(file));
        }
    }

    /// <summary>
    ///     An RMB block's automap image for <c>classic block export</c>: FALL.EXE's own town automap colors through the
    ///     PAL.RAW beside BLOCKS.BSA (<c>--colors automap</c>, the default; ungated, as a lone block has no location), or
    ///     the diagnostic hues per code (<c>--colors diagnostic</c>, and the fallback, its reason printed, when PAL.RAW
    ///     cannot be read).
    /// </summary>
    private static (byte[] Pixels, int Width, int Height) RenderBlockAutomap(DaggerfallRmbBlock block,
        string dataRoot, bool gameColors, int scale)
    {
        if (!gameColors)
        {
            AnsiConsole.MarkupLine("[grey]Automap: diagnostic hues per code (--colors diagnostic).[/]");
            return DaggerfallBlockRenderer.RenderAutoMap(block, scale);
        }

        var (palette, reason) = ReadBlockPalette(dataRoot);
        if (palette is null)
        {
            AnsiConsole.MarkupLine("[yellow]Automap in diagnostic hues per code:[/] {0}",
                Markup.Escape(reason ?? string.Empty));
            return DaggerfallBlockRenderer.RenderAutoMap(block, scale);
        }

        AnsiConsole.MarkupLine(
            "[grey]Automap: FALL.EXE's town automap colors through {0}; codes 0, 250 and 251 transparent.[/]",
            Markup.Escape(DaggerfallPalRaw.FileName));
        return DaggerfallBlockRenderer.RenderGameAutoMap(block, palette, scale);
    }

    /// <summary>
    ///     PAL.RAW from the directory BLOCKS.BSA sits in (<see cref="DaggerfallPalRaw.Parse" />), or why it does not read.
    /// </summary>
    private static (Palette? Palette, string? Reason) ReadBlockPalette(string dataRoot)
    {
        var path = Path.Combine(dataRoot, DaggerfallPalRaw.FileName);
        if (!File.Exists(path))
        {
            return (null, $"no {DaggerfallPalRaw.FileName} beside {DaggerfallBlocksFile.FileName} in {dataRoot}");
        }

        try
        {
            return (DaggerfallPalRaw.Parse(File.ReadAllBytes(path)), null);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return (null, DaggerfallPalRaw.FileName + " does not read: " + error.Message);
        }
    }

    /// <summary>
    ///     Writes an assembled Daggerfall block as one textured GLB. Shared by the RMB and RDB
    ///     paths, which produce the same instances from different assemblers. Every material draws the
    ///     TEXTURE set FALL.EXE picks in <paramref name="variants" /> (B5, the rule the scene readers apply).
    /// </summary>
    private static void WriteBlockGlb(
        string dataRoot,
        string outputDir,
        string stem,
        IReadOnlyList<XnGineMeshInstance> instances,
        int placed,
        IReadOnlyList<uint> missingIds,
        List<string> written,
        DaggerfallTextureVariants variants)
    {
        if (instances.Count == 0)
        {
            AnsiConsole.MarkupLine(
                "[yellow]No geometry assembled[/] [grey](none of {0} placements resolved against {1})[/]",
                placed, Markup.Escape(DaggerfallArch3DFile.FileName));
            return;
        }

        AnsiConsole.MarkupLine("[grey]Texture context: {0}[/]", Markup.Escape(variants.Describe()));
        var textures = new DaggerfallMeshTextureSource(dataRoot, variants);
        var textured = 0;
        var outputPath = Path.Combine(outputDir, stem + ".glb");
        XnGineMeshGlbExporter.WriteScene(stem, instances, outputPath, (textureArchive, record) =>
        {
            var png = textures.Resolve(textureArchive, record);
            if (png is not null)
            {
                textured++;
            }

            return png;
        });

        written.Add(outputPath);
        AnsiConsole.MarkupLine(
            "[grey]Assembled {0} of {1} placements; {2} material(s) textured.[/]", instances.Count, placed, textured);
        if (missingIds.Count > 0)
        {
            AnsiConsole.MarkupLine("[yellow]{0} model id(s) unresolved:[/] {1}",
                missingIds.Count,
                Markup.Escape(string.Join(", ", missingIds.Take(12))));
        }
    }

    private static Command CreateMeshCommand()
    {
        var command = new Command("mesh",
            CliText.Get("Cli_ClassicCommand_CreateMeshCommand_command_Help"));
        command.Subcommands.Add(CreateMeshInfoCommand());
        command.Subcommands.Add(CreateMeshExportCommand());
        return command;
    }

    private static Command CreateMeshInfoCommand()
    {
        var command = new Command("info", CliText.Get("Cli_ClassicCommand_CreateMeshInfoCommand_command_Help"));
        var inputArg = new Argument<string>("input")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateMeshInfoCommand_inputArg_Help")
        };
        var entryOption = new Option<string?>("--entry", "-e")
        {
            Description =
                CliText.Get("Cli_ClassicCommand_CreateMeshInfoCommand_entryOption_Help")
        };
        command.Arguments.Add(inputArg);
        command.Options.Add(entryOption);
        command.SetAction((parseResult, _) => Guarded(() => RunMeshInfo(
            parseResult.GetValue(inputArg)!,
            parseResult.GetValue(entryOption))));
        return command;
    }

    private static Command CreateMeshExportCommand()
    {
        var command = new Command("export",
            CliText.Get("Cli_ClassicCommand_CreateMeshExportCommand_command_Help"));
        var inputArg = new Argument<string>("input")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateMeshExportCommand_inputArg_Help")
        };
        var entryOption = new Option<string?>("--entry", "-e")
        {
            Description =
                CliText.Get("Cli_ClassicCommand_CreateMeshExportCommand_entryOption_Help")
        };
        var outputOption = new Option<string>("--output", "-o")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateMeshExportCommand_outputOption_Help"),
            DefaultValueFactory = _ => "TestOutput/classic-meshes"
        };
        command.Arguments.Add(inputArg);
        command.Options.Add(entryOption);
        command.Options.Add(outputOption);
        command.SetAction((parseResult, _) => Guarded(() => RunMeshExport(
            parseResult.GetValue(inputArg)!,
            parseResult.GetValue(entryOption),
            parseResult.GetValue(outputOption)!)));
        return command;
    }

    /// <summary>
    ///     Resolves a mesh input to a file: a loose <c>.3D</c>, a mesh archive, or a directory
    ///     holding one (an install root, ARENA2, or GAMEDATA).
    /// </summary>
    private static string ResolveMeshPath(string input)
    {
        if (File.Exists(input))
        {
            return input;
        }

        if (!Directory.Exists(input))
        {
            throw new FileNotFoundException($"Input not found: {input}", input);
        }

        var candidates = new List<string>
        {
            Path.Combine(input, DaggerfallArch3DFile.FileName),
            Path.Combine(input, "ARENA2", DaggerfallArch3DFile.FileName)
        };
        foreach (var archive in BattlespireMeshArchives)
        {
            candidates.Add(Path.Combine(input, archive));
            candidates.Add(Path.Combine(input, "GAMEDATA", archive));
        }

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        // The Daggerfall 1.0 CD keeps ARCH3D.BSA only inside ARENA2\PACKED.DAT: the path where the loose file would
        // sit, which DaggerfallArch3DFile.OpenAt serves out of the container in memory.
        foreach (var directory in new[] { input, Path.Combine(input, "ARENA2") })
        {
            if (Directory.Exists(directory)
                && ClassicPackedArchive.Find(directory, DaggerfallArch3DFile.FileName) is not null)
            {
                return Path.Combine(directory, DaggerfallArch3DFile.FileName);
            }
        }

        throw new FileNotFoundException(
            $"No mesh archive under '{input}': looked for {DaggerfallArch3DFile.FileName} and " +
            $"{string.Join("/", BattlespireMeshArchives)} (also under ARENA2 and GAMEDATA), or a PACKED.DAT holding " +
            "ARCH3D.BSA.",
            input);
    }

    /// <summary>True when a resolved path is Battlespire's, whose meshes use the 10-byte plane header.</summary>
    private static bool IsBattlespireMeshPath(string path)
    {
        var name = Path.GetFileName(path);
        return IsLooseMeshName(name)
               || BattlespireMeshArchives.Contains(name, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>A loose XnGine mesh: Battlespire's <c>.3D</c> or Redguard's <c>.3D</c>/<c>.3DC</c>.</summary>
    private static bool IsLooseMeshName(string name)
    {
        return name.EndsWith(".3D", StringComparison.OrdinalIgnoreCase)
               || name.EndsWith(".3DC", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Which plane-list layout a loose mesh uses. The extension and the tag cannot decide this: Battlespire
    ///     and Redguard both ship <c>.3D</c> files that both label themselves <c>v2.7</c>, yet
    ///     Battlespire's plane header is 10 bytes and Redguard's is 8, the same as Daggerfall's.
    ///     Measured 2026-09-04: all 199 Redguard meshes (52 <c>.3D</c> v2.7, 120 <c>.3DC</c> v2.6, 27
    ///     <c>.3DC</c> v2.7) tile with the 8-byte header and NONE tile with 10, 12, 14 or 16. The XnGine game
    ///     identity the <c>mesh</c> commands take decides (<see cref="XnGineGameIdentity.Resolve" />): the install
    ///     around the file (<see cref="ClassicModelInstall.Detect" />) when the record walks with its game's plane
    ///     headers, else the record's own bytes, which make a record that walks only with 10-byte headers Battlespire
    ///     (4,755 of 4,755 Battlespire meshes; no ARCH3D record and no Redguard file). A record that walks with
    ///     neither size keeps the 8-byte layout, whose parse says why.
    ///     <para>
    ///         ⛔ Until BS-LOOSE-3D-LAYOUT the install alone decided, so a Battlespire <c>.3D</c> outside its install
    ///         was parsed with 8-byte plane headers and the command failed at its first plane.
    ///     </para>
    /// </summary>
    /// <param name="path">The loose file.</param>
    /// <param name="bytes">Its whole contents.</param>
    /// <returns>The layout to parse it with.</returns>
    internal static XnGineMeshLayout ResolveLooseMeshLayout(string path, byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(bytes);
        // The bytes first: only a record that walks with 10-byte plane headers can take Battlespire's layout (every
        // identity step needs the record to walk with its game's headers), so any other record keeps 8 bytes without
        // an install probe; one that walks with neither size keeps them too, and its parse says why.
        var content = XnGineContentFacts.Measure(bytes);
        if (!content.WalksWithBattlespireLayout)
        {
            return XnGineMeshLayout.Daggerfall;
        }

        var options = BethesdaModelWorkflow.CreateAppOptions(null, classicInstall: ClassicModelInstall.Detect(path));
        return XnGineGameIdentity.Resolve(options, null, content).Layout;
    }

    /// <summary>True when a resolved path is a Redguard per-map <c>.ROB</c> object archive.</summary>
    private static bool IsRedguardRobPath(string path)
    {
        return Path.GetFileName(path).EndsWith(".ROB", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     True for Redguard's animated <c>.3DC</c>. It must be checked BEFORE the loose <c>.3D</c>
    ///     path: a <c>.3DC</c> parses cleanly as a <c>.3D</c> and yields the wrong geometry in
    ///     silence, because the header offsets a <c>.3D</c> reader trusts are frame 1's.
    /// </summary>
    private static bool Is3dcPath(string path)
    {
        return Path.GetFileName(path).EndsWith(".3DC", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Describes one animated Redguard mesh: frame 0, the pose stack, the cell index and the UV recovery.</summary>
    private static void Run3dcMeshInfo(string path)
    {
        var name = Path.GetFileName(path);
        PrintRedguard3Dc(name, Redguard3DcFile.Parse(File.ReadAllBytes(path), name));
    }

    /// <summary>The <c>classic mesh info</c> lines of one parsed <c>.3DC</c>.</summary>
    private static void PrintRedguard3Dc(string name, Redguard3DcFile file)
    {
        PrintXnGineMesh(name, file.KeyframeMesh);
        AnsiConsole.MarkupLine(
            "  frames {0} ({1}), frame record {2} dwords, flags 0x{3:X4}, key frame {4}, delta shift {5}",
            file.FrameCount,
            file.WideFrames ? "32-bit poses" : "16-bit deltas from the key frame",
            file.FrameRecordDwords,
            file.PreambleFlags,
            file.KeyFrameIndex,
            file.WideFrames ? 0 : file.DeltaShift);
        AnsiConsole.MarkupLine(file.CellIndex is { } index
            ? string.Create(CultureInfo.InvariantCulture,
                $"  cell index {index.Cells.Count} cells, {index.Length:N0} bytes; face-query count {index.DeclaredCount}")
            : string.Create(CultureInfo.InvariantCulture,
                $"  cell index {file.CellIndexLength:N0} bytes, not decoded: {Markup.Escape(file.CellIndexReason ?? string.Empty)}"));
        var words = file.UvWords;
        AnsiConsole.MarkupLine(
            "  UV words: {0} of {1} textured planes exact on every frame, {2} partial, {3} unrecovered; {4:N0} of {5:N0} plane-frames reproduced",
            words.ExactPlanes, words.TexturedPlanes, words.PartialPlanes, words.UnrecoveredPlanes,
            words.ReproducedPlaneFrames, words.ValidPlaneFrames);
    }

    /// <summary>
    ///     Exports an animated mesh's frame 0 to GLB, TEXTURED as a loose <c>.3D</c> is (RG-3DC): through its UV words
    ///     recovered from the stored gradients, <c>3dart\TEXTURE.nnn</c> and the standalone palette
    ///     (<see cref="RedguardLevelLoader.ResolveStandalonePalette" />, RG.EXE's startup palette REDGUARD.COL first) when
    ///     <c>WORLD.INI</c> is found above the file; bare, saying why, when it is not. The Assets pane draws the same frame
    ///     and shows the same note (<see cref="Redguard3DcFile.PoseNote" />).
    /// </summary>
    private static void Run3dcMeshExport(string path, string outputDir)
    {
        var name = Path.GetFileName(path);
        var file = Redguard3DcFile.Parse(File.ReadAllBytes(path), name);
        var decomposed = XnGineMeshDecomposer.Decompose(file.KeyframeMesh);
        var outputPath = Path.Combine(outputDir, Path.GetFileNameWithoutExtension(name).ToUpperInvariant() + ".glb");
        var dataRoot = RedguardLevelLoader.FindDataRoot(path);
        if (dataRoot is null)
        {
            XnGineMeshGlbExporter.Write(decomposed, outputPath);
            PrintRedguard3Dc(name, file);
            AnsiConsole.MarkupLine(
                "[green]Wrote[/] {0} [grey](untextured: no WORLD.INI above the file, so neither 3dart\\TEXTURE.nnn nor a palette can be found; {1})[/]",
                Markup.Escape(outputPath), Markup.Escape(file.PoseNote(0)));
            return;
        }

        var palette = RedguardLevelLoader.ResolveStandalonePalette(dataRoot);
        var textures = RedguardLevelLoader.OpenTextures(dataRoot, palette);
        var textured = 0;
        XnGineMeshGlbExporter.Write(decomposed, outputPath, (textureArchive, record) =>
        {
            var png = textures.Resolve(textureArchive, record);
            if (png is not null)
            {
                textured++;
            }

            return png;
        });

        PrintRedguard3Dc(name, file);
        AnsiConsole.MarkupLine(
            "[green]Wrote[/] {0} [grey]({1} of {2} materials textured through {3}; palette {4}; {5})[/]",
            Markup.Escape(outputPath), textured, decomposed.SubMeshes.Count,
            textures.UsesFxArt ? "fxart TEXBSI sets over 3dart\\TEXTURE.nnn" : "3dart\\TEXTURE.nnn",
            Markup.Escape(palette.Origin), Markup.Escape(file.PoseNote(0)));
    }

    /// <summary>True for a Van Buren <c>.grp</c> archive — the extension gates the (magic-less) tiling probe.</summary>
    private static bool IsVanBurenGrpPath(string path)
    {
        return path.EndsWith(".grp", StringComparison.OrdinalIgnoreCase) && VanBurenGrpArchive.TryProbe(path);
    }

    /// <summary>
    ///     Finds one B3D payload by entry index (<c>7</c> or <c>00007</c>, optionally with a
    ///     <c>.B3D</c> suffix), by the name the archive lists it by (<c>CR_Ant.b3d</c>, with or without
    ///     the extension), or by the mesh name inside it, which differs from that on 444 models of the build.
    /// </summary>
    private static (VanBurenGrpEntry Entry, VanBurenB3DFile File) FindVanBurenMesh(byte[] bytes,
        VanBurenGrpArchive archive, string entry)
    {
        var stem = entry.EndsWith(".B3D", StringComparison.OrdinalIgnoreCase) ? entry[..^4] : entry;
        if (int.TryParse(stem, NumberStyles.None, CultureInfo.InvariantCulture, out var index))
        {
            if (index < 0 || index >= archive.Entries.Count)
            {
                throw new InvalidOperationException(
                    $"{archive.Name} has {archive.Entries.Count} entries; there is no entry {index}.");
            }

            var payload = VanBurenGrpArchive.Read(bytes, archive.Entries[index]);
            if (!VanBurenB3DFile.IsB3d(payload))
            {
                throw new InvalidOperationException(
                    $"Entry {index} of {archive.Name} is a '{archive.Entries[index].Tag}' payload, not a B3D mesh.");
            }

            return (archive.Entries[index],
                VanBurenB3DFile.Parse(payload, $"{archive.Name}/{archive.Entries[index].Name}"));
        }

        foreach (var listed in archive.Entries.Where(candidate =>
                     candidate.Name.Equals(stem + ".b3d", StringComparison.OrdinalIgnoreCase)))
        {
            return (listed, VanBurenB3DFile.Parse(VanBurenGrpArchive.Read(bytes, listed),
                $"{archive.Name}/{listed.Name}"));
        }

        foreach (var candidate in archive.Entries)
        {
            var payload = VanBurenGrpArchive.Read(bytes, candidate);
            if (!VanBurenB3DFile.IsB3d(payload)
                || !VanBurenB3DFile.TryParse(payload, $"{archive.Name}/{candidate.Name}", out var file, out _))
            {
                continue;
            }

            if (string.Equals(file.MeshName, entry, StringComparison.OrdinalIgnoreCase))
            {
                return (candidate, file);
            }
        }

        throw new InvalidOperationException($"No B3D mesh named '{entry}' in {archive.Name}.");
    }

    private static void RunVanBurenMeshInfo(string path, string? entry)
    {
        var archive = VanBurenGrpArchive.Open(path, out var bytes);
        if (entry is not null)
        {
            if (TryFindVanBurenGranny(path, entry, out var grannyCatalog, out var granny))
            {
                PrintVanBurenGranny(granny);
                PrintVanBurenGrannyClips(grannyCatalog, granny);
                return;
            }

            var (found, file) = FindVanBurenMesh(bytes, archive, entry);
            PrintVanBurenMesh($"{archive.Name}/{found.Name}", file);
            return;
        }

        var table = new Table().Border(TableBorder.Rounded);
        table.AddColumn("Entry");
        table.AddColumn("Mesh");
        table.AddColumn("Form");
        table.AddColumn(new TableColumn("Verts").RightAligned());
        table.AddColumn(new TableColumn("Tris").RightAligned());
        table.AddColumn(new TableColumn("Groups").RightAligned());
        table.AddColumn(new TableColumn("Bones").RightAligned());
        table.AddColumn("Textures");

        int meshes = 0, decoded = 0, converted = 0, skinned = 0;
        long vertices = 0, triangles = 0;
        var failures = new List<string>();
        foreach (var candidate in archive.Entries)
        {
            var payload = VanBurenGrpArchive.Read(bytes, candidate);
            if (!VanBurenB3DFile.IsB3d(payload))
            {
                continue;
            }

            meshes++;
            var name = $"{archive.Name}/{candidate.Name}";
            if (!VanBurenB3DFile.TryParse(payload, name, out var file, out var error))
            {
                failures.Add(error);
                continue;
            }

            decoded++;
            var mesh = file.Meshes.Count > 0 ? file.Meshes[0] : null;
            if (mesh is not null)
            {
                vertices += mesh.Vertices.Count;
                triangles += mesh.TriangleCount;
                converted += mesh.Form == VanBurenB3dMeshForm.Converted ? 1 : 0;
                skinned += mesh.Skinned ? 1 : 0;
            }

            table.AddRow(
                Markup.Escape(candidate.Name),
                Markup.Escape(file.MeshName ?? "(unnamed)"),
                mesh?.Form.ToString() ?? "-",
                (mesh?.Vertices.Count ?? 0).ToString(CultureInfo.InvariantCulture),
                (mesh?.TriangleCount ?? 0).ToString(CultureInfo.InvariantCulture),
                (mesh?.Groups.Count ?? 0).ToString(CultureInfo.InvariantCulture),
                file.Bones.Count.ToString(CultureInfo.InvariantCulture),
                Markup.Escape(string.Join(", ",
                    (mesh?.Groups ?? []).SelectMany(g => g.Textures).Distinct(StringComparer.OrdinalIgnoreCase))));
        }

        AnsiConsole.MarkupLine(
            "[bold]{0}[/] [grey](GRP, Van Buren)[/]: {1} B3D payloads, {2} decoded ({3} converted, {4} source, {5} skinned), {6:N0} vertices, {7:N0} triangles",
            Markup.Escape(archive.Name), meshes, decoded, converted, decoded - converted, skinned, vertices, triangles);
        if (meshes == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No B3D payloads in this archive.[/]");
            PrintVanBurenGrannyCensus(path);
            return;
        }

        AnsiConsole.Write(table);
        foreach (var failure in failures)
        {
            AnsiConsole.MarkupLine("[yellow]Refused:[/] {0}", Markup.Escape(failure));
        }

        AnsiConsole.MarkupLine(
            "[grey]Texture names as the models state them; export finds the pictures through resource.rht.[/]");
        PrintVanBurenGrannyCensus(path);
    }

    private static void PrintVanBurenMesh(string name, VanBurenB3DFile file)
    {
        AnsiConsole.MarkupLine("[bold]{0}[/] [grey](B3D 1.1, {1})[/]",
            Markup.Escape(name), file.Versioned ? "versioned meshes" : "unversioned source meshes");
        AnsiConsole.MarkupLine("  nodes: {0}", Markup.Escape(string.Join(" > ", file.NodeNames)));
        AnsiConsole.MarkupLine("  materials {0}, bones {1}, lights {2}", file.Materials.Count, file.Bones.Count,
            file.LightCount);
        if (file.Bones.Count > 0)
        {
            AnsiConsole.MarkupLine("  skeleton: {0}", Markup.Escape(string.Join(", ", file.Bones.Select(b => b.Name))));
        }

        foreach (var mesh in file.Meshes)
        {
            var (min, max) = mesh.ComputeBounds();
            AnsiConsole.MarkupLine(
                "  [bold]{0}[/] ({1}{2}): {3} vertices, {4} triangles, {5} groups; bounds ({6:F3}, {7:F3}, {8:F3}) .. ({9:F3}, {10:F3}, {11:F3})",
                Markup.Escape(mesh.NodeName), mesh.Form, mesh.Skinned ? ", skinned" : string.Empty,
                mesh.Vertices.Count, mesh.TriangleCount, mesh.Groups.Count,
                min.X, min.Y, min.Z, max.X, max.Y, max.Z);
            foreach (var group in mesh.Groups)
            {
                AnsiConsole.MarkupLine("    {0}: {1} tris, {2} {3} {4}, textures: {5}",
                    Markup.Escape(group.Name), group.TriangleCount,
                    Markup.Escape(group.Shader), Markup.Escape(group.BlendState), Markup.Escape(group.SurfaceSound),
                    Markup.Escape(group.Textures.Count > 0 ? string.Join(", ", group.Textures) : "(none)"));
            }
        }
    }

    private static void RunVanBurenMeshExport(string path, string? entry, string outputDir)
    {
        var name = Path.GetFileName(path);
        if (entry is null)
        {
            throw new InvalidOperationException($"{name} holds many meshes — pass --entry <index or mesh name>.");
        }

        var archive = VanBurenGrpArchive.Open(path, out var bytes);
        if (TryFindVanBurenGranny(path, entry, out var catalog, out var granny))
        {
            RunVanBurenGrannyExport(catalog, granny, outputDir);
            return;
        }

        var (found, file) = FindVanBurenMesh(bytes, archive, entry);
        var stem = file.MeshName ?? Path.GetFileNameWithoutExtension(found.Name);
        var outputPath = Path.Combine(outputDir, stem + ".glb");
        var notes = VanBurenB3DGlbExporter.Write(file, outputPath, VanBurenModelTextures.TryLoadBeside(path));

        PrintVanBurenMesh($"{archive.Name}/{found.Name}", file);
        AnsiConsole.MarkupLine(
            "[green]Wrote[/] {0} [grey](Y up; the LEFT_HANDED source mirrored to glTF's right-handed frame by negating Z and reversing the winding; rigid bind pose)[/]",
            Markup.Escape(outputPath));
        foreach (var note in notes)
        {
            AnsiConsole.MarkupLine("  [grey]{0}[/]", Markup.Escape(note));
        }
    }

    /// <summary>
    ///     Resolves <c>-e</c> against the archive's GRANNY 2 payloads: an entry index whose payload
    ///     opens with the Granny magic, or a model, skeleton, mesh or CLIP name (a clip is named by
    ///     its authoring scene, e.g. <c>J:\...\DCla_Melee_Move.lws</c>). ⚠ A track-group name is
    ///     deliberately NOT matched: track groups carry the creature's bare name (<c>CR_Bat</c>),
    ///     which is also the B3D render mesh's name, and the B3D lookup below must keep winning it.
    ///     False when the selector is not a Granny payload, so the B3D lookup runs instead.
    /// </summary>
    private static bool TryFindVanBurenGranny(string path, string entry, out VanBurenGrannyCatalog catalog,
        out VanBurenGrannyEntry found)
    {
        catalog = VanBurenGrannyCatalog.Open(path);
        var result = catalog.GrannyEntries.Count > 0 ? catalog.Find(entry) : null;
        found = result!;
        return result is not null;
    }

    /// <summary>
    ///     The archive's Granny 2 census: how many payloads are model, skeleton and animation files,
    ///     and a row per model/skeleton file. ⚠ Measured on the prototype: only 25 of 547 carry a
    ///     mesh — 18 collision hulls, <c>deathclaw</c>, and six door boxes whose triangle list was
    ///     never written — Granny is the build's ANIMATION system (451 clips, 74 skeleton files); the
    ///     visible character geometry is <c>B3D</c>.
    /// </summary>
    private static void PrintVanBurenGrannyCensus(string path)
    {
        var catalog = VanBurenGrannyCatalog.Open(path);
        if (catalog.GrannyEntries.Count == 0)
        {
            return;
        }

        var kinds = new Dictionary<VanBurenGrannyKind, int>();
        var meshes = 0;
        var bones = 0;
        var clips = 0;
        var failures = new List<string>();
        var table = new Table().Border(TableBorder.Rounded).AddColumns("Entry", "Kind", "Name", "Contents");
        foreach (var grannyEntry in catalog.GrannyEntries)
        {
            VanBurenGrannyEntry decoded;
            try
            {
                decoded = catalog.Decode(grannyEntry.Index);
            }
            catch (Exception error) when (error is InvalidDataException or NotSupportedException)
            {
                failures.Add($"{grannyEntry.Name}: {error.Message}");
                continue;
            }

            kinds[decoded.Kind] = kinds.GetValueOrDefault(decoded.Kind) + 1;
            var file = decoded.File;
            meshes += file.Meshes.Count;
            bones += file.Skeletons.Sum(static skeleton => skeleton.Bones.Count);
            clips += file.Animations.Count;
            if (decoded.Kind == VanBurenGrannyKind.Animation)
            {
                continue;
            }

            var contents = decoded.Kind == VanBurenGrannyKind.Model
                ? string.Join("; ",
                    file.Meshes.Select(mesh =>
                        $"{mesh.Name}: {mesh.Positions.Length:N0} verts, {(mesh.TopologyDefect is null ? $"{mesh.TriangleCount:N0} tris" : "UNWRITTEN triangle list")}, {mesh.BoneBindings.Count} bone bindings"))
                : string.Join("; ",
                    file.Skeletons.Select(skeleton => $"{skeleton.Name}: {skeleton.Bones.Count} bones"));
            table.AddRow(Markup.Escape(grannyEntry.Name), decoded.Kind.ToString(), Markup.Escape(decoded.DisplayName),
                Markup.Escape(contents));
        }

        AnsiConsole.MarkupLine(
            "[bold]{0}[/] [grey](Granny 2)[/]: {1:N0} payloads — {2} model, {3} skeleton, {4} animation files; {5:N0} meshes, {6:N0} bones, {7:N0} clips",
            Markup.Escape(catalog.Name), catalog.GrannyEntries.Count,
            kinds.GetValueOrDefault(VanBurenGrannyKind.Model), kinds.GetValueOrDefault(VanBurenGrannyKind.Skeleton),
            kinds.GetValueOrDefault(VanBurenGrannyKind.Animation),
            meshes, bones, clips);
        if (table.Rows.Count > 0)
        {
            AnsiConsole.Write(table);
        }

        AnsiConsole.MarkupLine(
            "[grey]Granny animation files are omitted from the table; -e <skeleton name> lists the clips that animate it, and export binds them.[/]");
        foreach (var failure in failures)
        {
            AnsiConsole.MarkupLine("[red]unparsed[/] {0}", Markup.Escape(failure));
        }
    }

    /// <summary>
    ///     The clips elsewhere in the archive whose track group names one of this payload's skeletons
    ///     — the set <c>classic mesh export</c> binds. ⚠ Measured 2026-09-08: the 18 <c>*_Coll</c> hulls
    ///     get NONE, because their track groups are named for the creature (<c>CR_Bat</c>), not the
    ///     hull (<c>CR_Bat_Coll</c>); <c>deathclaw</c> gets its 12.
    /// </summary>
    private static void PrintVanBurenGrannyClips(VanBurenGrannyCatalog catalog, VanBurenGrannyEntry decoded)
    {
        foreach (var skeletonName in decoded.File.Skeletons.Select(static skeleton => skeleton.Name)
                     .Distinct(StringComparer.Ordinal))
        {
            var clips = catalog.AnimationsFor(skeletonName);
            if (clips.Count == 0)
            {
                AnsiConsole.MarkupLine(
                    "  [grey]no clip in {0} has a track group named {1}; export binds nothing[/]",
                    Markup.Escape(catalog.Name), Markup.Escape(skeletonName));
                continue;
            }

            AnsiConsole.MarkupLine("  {0} clip(s) in {1} animate [bold]{2}[/] (export binds them):", clips.Count,
                Markup.Escape(catalog.Name), Markup.Escape(skeletonName));
            foreach (var clip in clips)
            {
                AnsiConsole.MarkupLine("    {0}: {1:0.###} s, {2} transform tracks", Markup.Escape(clip.Name),
                    clip.Duration, clip.TrackGroups.Sum(static group => group.TransformTracks.Count));
            }
        }
    }

    private static void PrintVanBurenGranny(VanBurenGrannyEntry decoded)
    {
        var file = decoded.File;
        AnsiConsole.MarkupLine("[bold]{0}[/] [grey](Granny 2 {1} file, {2})[/]", Markup.Escape(file.Name), decoded.Kind,
            Markup.Escape(file.ExporterName ?? "unknown exporter"));
        if (file.ArtToolInfo is { } tool)
        {
            AnsiConsole.MarkupLine("  tool {0} {1}.{2}, {3} units/m, right {4} up {5} back {6}",
                Markup.Escape(tool.ToolName), tool.MajorRevision, tool.MinorRevision, tool.UnitsPerMeter, tool.Right,
                tool.Up, tool.Back);
        }

        if (file.FromFileName is not null)
        {
            AnsiConsole.MarkupLine("  from {0}", Markup.Escape(file.FromFileName));
        }

        foreach (var skeleton in file.Skeletons)
        {
            AnsiConsole.MarkupLine(
                "  skeleton [bold]{0}[/]: {1} bones ({2} stored inverse-world matrices agree with the parent chain), roots {3}",
                Markup.Escape(skeleton.Name), skeleton.Bones.Count, skeleton.CountConsistentInverses(),
                Markup.Escape(string.Join(", ",
                    skeleton.Bones.Where(static bone => bone.ParentIndex < 0).Select(static bone => bone.Name))));
        }

        foreach (var model in file.Models)
        {
            AnsiConsole.MarkupLine("  model [bold]{0}[/]: skeleton {1}, {2} bound mesh(es)", Markup.Escape(model.Name),
                Markup.Escape(model.Skeleton?.Name ?? "none"), model.Meshes.Count);
        }

        foreach (var mesh in file.Meshes)
        {
            AnsiConsole.MarkupLine(
                "  mesh [bold]{0}[/]: {1:N0} vertices ({2}-byte {3}), {4:N0} triangles ({5}-bit indices), {6} group(s), {7} material binding(s) [[{8}]], {9} bone binding(s)",
                Markup.Escape(mesh.Name), mesh.Positions.Length, mesh.VertexStride, Markup.Escape(mesh.VertexLayout),
                mesh.TriangleCount, mesh.SixteenBitIndices ? 16 : 32,
                mesh.Groups.Count, mesh.MaterialNames.Count,
                Markup.Escape(string.Join(", ", mesh.MaterialNames.Select(static name => name ?? "null"))),
                mesh.BoneBindings.Count);
            if (mesh.TopologyDefect is not null)
            {
                AnsiConsole.MarkupLine("    [yellow]topology unwritten:[/] {0}", Markup.Escape(mesh.TopologyDefect));
            }
        }

        foreach (var clip in file.Animations)
        {
            var tracks = clip.TrackGroups.Sum(static group => group.TransformTracks.Count);
            var degrees = string.Join("/", clip.TrackGroups.SelectMany(static group => group.TransformTracks)
                .SelectMany(static track => new[] { track.Position, track.Orientation, track.ScaleShear })
                .Where(static curve => !curve.IsEmpty).Select(static curve => curve.Degree).Distinct().Order());
            AnsiConsole.MarkupLine(
                "  animation [bold]{0}[/]: {1:0.###} s, step {2:0.####} s, {3} track group(s) [[{4}]], {5} transform tracks, curve degree(s) {6}",
                Markup.Escape(clip.Name), clip.Duration, clip.TimeStep, clip.TrackGroups.Count,
                Markup.Escape(string.Join(", ", clip.TrackGroups.Select(static group => group.Name))), tracks,
                degrees.Length == 0 ? "none" : degrees);
        }

        if (file.TextureFileNames.Count > 0 || file.MaterialNames.Count > 0)
        {
            AnsiConsole.MarkupLine("  {0} texture(s) [[{1}]], {2} material(s)", file.TextureFileNames.Count,
                Markup.Escape(string.Join(", ", file.TextureFileNames.Select(static name => name ?? "null"))),
                file.MaterialNames.Count);
        }
    }

    /// <summary>
    ///     Exports one Granny payload to GLB: its skeleton as nodes, its meshes skinned to them, and
    ///     every animation clip in the same archive whose track group names the skeleton. Untextured:
    ///     no Van Buren Granny payload carries a texture.
    /// </summary>
    private static void RunVanBurenGrannyExport(VanBurenGrannyCatalog catalog, VanBurenGrannyEntry found,
        string outputDir)
    {
        if (found.Kind == VanBurenGrannyKind.Animation)
        {
            throw new InvalidOperationException(
                $"{found.File.Name} is an animation file (track group {string.Join(", ", found.File.Animations.SelectMany(static clip => clip.TrackGroups).Select(static group => group.Name).Distinct())}); export the model or skeleton it animates and the clips come with it.");
        }

        var animations = new List<Gr2AnimationClip>();
        foreach (var skeletonName in found.File.Skeletons.Select(static skeleton => skeleton.Name)
                     .Distinct(StringComparer.Ordinal))
        {
            animations.AddRange(catalog.AnimationsFor(skeletonName));
        }

        var invalid = Path.GetInvalidFileNameChars();
        var stem = string.Concat(found.DisplayName.Select(c => invalid.Contains(c) ? '_' : c));
        var outputPath = Path.Combine(outputDir, stem + ".glb");
        var summary = Gr2ModelGlbExporter.Write(found.File, outputPath, animations);
        PrintVanBurenGranny(found);
        AnsiConsole.MarkupLine(
            "[green]Wrote[/] {0} [grey]({1} model(s), {2} mesh(es) of which {3} skinned, {4} bones, {5:N0} triangles, {6} animation clip(s) over {7} tracks; source basis {8}; untextured — no Van Buren Granny payload carries a texture)[/]",
            Markup.Escape(outputPath), summary.Models, summary.Meshes, summary.SkinnedMeshes, summary.Bones,
            summary.Triangles, summary.AnimationClips, summary.AnimatedTracks,
            summary.LeftHandedSource ? "left-handed, winding reversed" : "right-handed");
        if (summary.UnwrittenMeshes > 0)
        {
            AnsiConsole.MarkupLine(
                "[yellow]{0} mesh(es) omitted:[/] their triangle list is unwritten exporter memory (0xBAADF00D fill); only the skeleton was written.",
                summary.UnwrittenMeshes);
        }
    }

    private static void RunMeshInfo(string input, string? entry)
    {
        var path = ResolveMeshPath(input);
        if (IsVanBurenGrpPath(path))
        {
            RunVanBurenMeshInfo(path, entry);
            return;
        }

        if (IsRedguardRobPath(path))
        {
            RunRedguardRobMeshInfo(path, entry);
            return;
        }

        if (Is3dcPath(path))
        {
            Run3dcMeshInfo(path);
            return;
        }

        if (IsBattlespireMeshPath(path))
        {
            RunBattlespireMeshInfo(path, entry);
            return;
        }

        uint? objectId = null;
        if (entry is not null)
        {
            objectId = uint.TryParse(entry, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : throw new InvalidOperationException(
                    $"'{entry}' is not an object id; {DaggerfallArch3DFile.FileName} records are numbered.");
        }

        var archive = DaggerfallArch3DFile.OpenAt(path);
        AnsiConsole.MarkupLine("[bold cyan]{0}[/] — [grey]{1} records, {2} distinct ids[/]",
            Markup.Escape(Path.GetFileName(path)), archive.Count, archive.DistinctIdCount);

        if (objectId is { } id)
        {
            var index = archive.IndexOf(id);
            if (index < 0)
            {
                throw new InvalidOperationException($"No mesh with object id {id}.");
            }

            PrintMesh(archive.Parse(index), index);
            PrintPlacements(path, id);
            return;
        }

        var versions = new Dictionary<string, int>(StringComparer.Ordinal);
        var failures = new List<string>();
        var planes = 0;
        for (var i = 0; i < archive.Count; i++)
        {
            if (!archive.TryParse(i, out var mesh, out var error))
            {
                failures.Add($"#{i} id {archive.RecordId(i)}: {error}");
                continue;
            }

            versions[mesh.VersionTag] = versions.GetValueOrDefault(mesh.VersionTag) + 1;
            planes += mesh.Planes.Count;
        }

        var table = new Table().Border(TableBorder.Rounded).AddColumn("Version")
            .AddColumn("Records", c => c.RightAligned());
        foreach (var (tag, count) in versions.OrderBy(kvp => kvp.Key, StringComparer.Ordinal))
        {
            table.AddRow(Markup.Escape(tag), count.ToString("N0", CultureInfo.InvariantCulture));
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine("[grey]{0:N0} planes across the archive; first id {1}, last id {2}.[/]",
            planes, archive.RecordId(0), archive.RecordId(archive.Count - 1));
        foreach (var failure in failures)
        {
            AnsiConsole.MarkupLine("[red]unparsed[/] {0}", Markup.Escape(failure));
        }
    }

    /// <summary>
    ///     Where the game's blocks place a Daggerfall model, in the words of the Explore &gt; Assets preview: the line,
    ///     then its detail. Nothing is printed when no BLOCKS.BSA beside the archive counts completely, so no claim is
    ///     made without one (the 1.0 CD keeps it loose beside PACKED.DAT, and answers as an install does).
    /// </summary>
    /// <param name="archivePath">The ARCH3D.BSA path, loose or served from a PACKED.DAT beside it.</param>
    /// <param name="objectId">The model's object id.</param>
    private static void PrintPlacements(string archivePath, uint objectId)
    {
        if (Path.GetDirectoryName(Path.GetFullPath(archivePath)) is not { } directory
            || DaggerfallModelPlacementIndex.TryDescribe(directory, objectId) is not { } placement)
        {
            return;
        }

        AnsiConsole.MarkupLine("  {0}", Markup.Escape(DaggerfallModelPlacementText.Line(CliText.Catalog, placement)));
        foreach (var line in DaggerfallModelPlacementText.DetailLines(CliText.Catalog, placement))
        {
            AnsiConsole.MarkupLine("    [grey]{0}[/]", Markup.Escape(line));
        }
    }

    private static void PrintMesh(XnGineMesh mesh, int index)
    {
        var decomposed = XnGineMeshDecomposer.Decompose(mesh);
        var size = mesh.Size;
        AnsiConsole.MarkupLine("[bold]Mesh {0}[/] [grey](record #{1}, {2})[/]", mesh.ObjectId, index,
            Markup.Escape(mesh.VersionTag));
        AnsiConsole.MarkupLine("  points {0}, planes {1}, triangles {2}, object-data entries {3}",
            mesh.Points.Count, mesh.Planes.Count, decomposed.TriangleCount, mesh.ObjectDataCount);
        AnsiConsole.MarkupLine("  radius {0:F2}, size {1:F2} x {2:F2} x {3:F2} units",
            mesh.RadiusUnits, size.X, size.Y, size.Z);
        AnsiConsole.MarkupLine("  textures: {0}", Markup.Escape(string.Join(", ",
            mesh.UniqueTextures.Select(t =>
                string.Create(CultureInfo.InvariantCulture, $"TEXTURE.{t.Archive:D3}#{t.Record}")))));

        var polygonSizes = mesh.Planes.GroupBy(p => p.Points.Count).OrderBy(g => g.Key)
            .Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Key}-gon x{g.Count()}"));
        AnsiConsole.MarkupLine("  polygons: {0}", Markup.Escape(string.Join(", ", polygonSizes)));
        PrintTextureReferences(mesh);
    }

    /// <summary>
    ///     Lists a mesh's distinct texture references, raw and split.
    ///     <para>
    ///         The split is Daggerfall's: archive = bits &gt;&gt; 7, record = bits &amp; 0x7F, which
    ///         names <c>TEXTURE.nnn</c>. Battlespire's field is a 32-bit dword instead — the base-40
    ///         encoding of the BSI stem (GAME.EXE <c>FUN_00075154</c>) — so for that layout the
    ///         decoded names are printed as well.
    ///     </para>
    /// </summary>
    private static void PrintTextureReferences(XnGineMesh mesh)
    {
        if (mesh.Layout == XnGineMeshLayout.Battlespire)
        {
            var keys = mesh.Planes.Select(p => p.TextureKey).Distinct().ToList();
            var names = keys.Select(BattlespireTextureName.Decode).OfType<string>().Order(StringComparer.Ordinal).ToList();
            var colors = keys.Count(BattlespireTextureName.IsSolidColor);
            AnsiConsole.MarkupLine("  texture names ({0}): {1}{2}", names.Count, Markup.Escape(string.Join(", ", names)),
                colors > 0
                    ? string.Create(CultureInfo.InvariantCulture, $" + {colors} solid-colour key(s)")
                    : string.Empty);
        }

        var references = mesh.Planes
            .Select(p => p.TextureBits)
            .Distinct()
            .Order()
            .Select(bits => string.Create(
                CultureInfo.InvariantCulture, $"{bits} (archive {bits >> 7}, record {bits & 0x7F})"))
            .ToList();

        AnsiConsole.MarkupLine(
            "  texture refs ({0}): {1}", references.Count, Markup.Escape(string.Join(", ", references)));

        // Battlespire's plane header is 10 bytes to Daggerfall's 8, so it carries fields this
        // reader does not name. Showing the distinct tails is what makes the extra fields
        // measurable instead of invisible.
        var tails = mesh.Planes
            .Select(p => Convert.ToHexString(p.HeaderTail.Span))
            .Distinct()
            .Order(StringComparer.Ordinal)
            .Take(8)
            .ToList();

        if (tails.Count > 0 && tails[0].Length > 0)
        {
            AnsiConsole.MarkupLine("  plane header tails ({0} distinct): {1}",
                mesh.Planes.Select(p => Convert.ToHexString(p.HeaderTail.Span)).Distinct().Count(),
                Markup.Escape(string.Join(", ", tails)));
        }
    }

    /// <summary>Describes one Battlespire mesh, or censuses its archive.</summary>
    private static void RunBattlespireMeshInfo(string path, string? entry)
    {
        var name = Path.GetFileName(path);
        if (IsLooseMeshName(name))
        {
            var bytes = File.ReadAllBytes(path);
            PrintXnGineMesh(name, BattlespireMeshArchive.ParseLoose(bytes, name, ResolveLooseMeshLayout(path, bytes)));
            return;
        }

        using var archive = BattlespireMeshArchive.Open(path);
        if (entry is not null)
        {
            var index = archive.IndexOf(entry);
            if (index < 0)
            {
                throw new InvalidOperationException($"No mesh named '{entry}' in {name}.");
            }

            PrintXnGineMesh(archive.EntryName(index), archive.Parse(index));
            return;
        }

        var planes = 0;
        var points = 0;
        var failures = new List<string>();
        for (var i = 0; i < archive.Count; i++)
        {
            if (!archive.TryParse(i, out var mesh, out var error))
            {
                failures.Add($"{archive.EntryName(i)}: {error}");
                continue;
            }

            planes += mesh.Planes.Count;
            points += mesh.Points.Count;
        }

        AnsiConsole.MarkupLine("[bold cyan]{0}[/] — [grey]{1:N0} meshes, {2:N0} points, {3:N0} planes[/]",
            Markup.Escape(name), archive.Count, points, planes);
        foreach (var failure in failures)
        {
            AnsiConsole.MarkupLine("[red]unparsed[/] {0}", Markup.Escape(failure));
        }
    }

    /// <summary>
    ///     Summarises a Redguard <c>.ROB</c>, or one named segment inside it. The empty placeholder
    ///     segments are reported separately rather than counted as failures — a fifth of every
    ///     retail archive is made of them.
    /// </summary>
    private static void RunRedguardRobMeshInfo(string path, string? entry)
    {
        var name = Path.GetFileName(path);
        using var archive = RedguardRobMeshArchive.Open(path);

        if (entry is not null)
        {
            var index = archive.IndexOf(entry);
            if (index < 0)
            {
                throw new InvalidOperationException($"No segment named '{entry}' in {name}.");
            }

            PrintXnGineMesh(archive.EntryName(index), archive.Parse(index));
            return;
        }

        var planes = 0;
        var points = 0;
        var empty = 0;
        var failures = new List<string>();
        for (var i = 0; i < archive.Count; i++)
        {
            if (archive.IsEmpty(i))
            {
                empty++;
                continue;
            }

            if (!archive.TryParse(i, out var mesh, out var error))
            {
                failures.Add($"{archive.EntryName(i)}: {error}");
                continue;
            }

            planes += mesh.Planes.Count;
            points += mesh.Points.Count;
        }

        AnsiConsole.MarkupLine(
            "[bold cyan]{0}[/] — [grey]{1:N0} segments ({2:N0} empty), {3:N0} points, {4:N0} planes[/]",
            Markup.Escape(name), archive.Count, empty, points, planes);
        foreach (var failure in failures)
        {
            AnsiConsole.MarkupLine("[red]unparsed[/] {0}", Markup.Escape(failure));
        }
    }

    /// <summary>
    ///     Exports one <c>.ROB</c> segment to GLB, textured through <c>3dart\TEXTURE.nnn</c> (or the 3dfx
    ///     <c>fxart</c> sets when the install has them) in the palette of the map the archive belongs to
    ///     (<see cref="RedguardLevelLoader.ResolveArchivePalette" />, the rule <c>classic level export</c> and the
    ///     GUI's panes render that map's art through), when <c>WORLD.INI</c> is found above the archive; bare,
    ///     saying why, when it is not. ⛔ Until 2026-10-09 this wrote every segment bare with a reason that had
    ///     been stale since the resolver landed (2026-09-08): the art had been decoded for a month.
    /// </summary>
    private static void RunRedguardRobMeshExport(string path, string? entry, string outputDir)
    {
        var name = Path.GetFileName(path);
        if (entry is null)
        {
            throw new InvalidOperationException($"{name} holds many meshes — pass --entry <name>.");
        }

        using var archive = RedguardRobMeshArchive.Open(path);
        var index = archive.IndexOf(entry);
        if (index < 0)
        {
            throw new InvalidOperationException($"No segment named '{entry}' in {name}.");
        }

        var mesh = archive.Parse(index);
        var decomposed = XnGineMeshDecomposer.Decompose(mesh);
        var outputPath = Path.Combine(outputDir, archive.EntryName(index).ToUpperInvariant() + ".glb");
        var dataRoot = RedguardLevelLoader.FindDataRoot(path);
        if (dataRoot is null)
        {
            XnGineMeshGlbExporter.Write(decomposed, outputPath);
            PrintXnGineMesh(archive.EntryName(index), mesh);
            AnsiConsole.MarkupLine(
                "[green]Wrote[/] {0} [grey](untextured: no WORLD.INI above the archive, so neither 3dart\\TEXTURE.nnn nor a palette can be found)[/]",
                Markup.Escape(outputPath));
            return;
        }

        var palette = RedguardLevelLoader.ResolveArchivePalette(dataRoot, path);
        var textures = RedguardLevelLoader.OpenTextures(dataRoot, palette);
        var textured = 0;
        XnGineMeshGlbExporter.Write(decomposed, outputPath, (textureArchive, record) =>
        {
            var png = textures.Resolve(textureArchive, record);
            if (png is not null)
            {
                textured++;
            }

            return png;
        });

        PrintXnGineMesh(archive.EntryName(index), mesh);
        AnsiConsole.MarkupLine("[green]Wrote[/] {0} [grey]({1} of {2} materials textured through {3}; palette {4})[/]",
            Markup.Escape(outputPath), textured, decomposed.SubMeshes.Count,
            textures.UsesFxArt ? "fxart TEXBSI sets over 3dart\\TEXTURE.nnn" : "3dart\\TEXTURE.nnn",
            Markup.Escape(palette.Origin));
    }

    private static void PrintXnGineMesh(string name, XnGineMesh mesh)
    {
        var decomposed = XnGineMeshDecomposer.Decompose(mesh);
        var size = mesh.Size;
        AnsiConsole.MarkupLine("[bold]{0}[/] [grey]({1}, {2} layout)[/]",
            Markup.Escape(name), Markup.Escape(mesh.VersionTag), mesh.Layout);
        AnsiConsole.MarkupLine("  points {0}, planes {1}, triangles {2}, textures {3}",
            mesh.Points.Count, mesh.Planes.Count, decomposed.TriangleCount, mesh.UniqueTextures.Count);
        AnsiConsole.MarkupLine("  radius {0:F2}, size {1:F2} x {2:F2} x {3:F2} units", mesh.RadiusUnits, size.X, size.Y,
            size.Z);

        var polygonSizes = mesh.Planes.GroupBy(p => p.Points.Count).OrderBy(g => g.Key)
            .Select(g => string.Create(CultureInfo.InvariantCulture, $"{g.Key}-gon x{g.Count()}"));
        AnsiConsole.MarkupLine("  polygons: {0}", Markup.Escape(string.Join(", ", polygonSizes)));
        PrintTextureReferences(mesh);
    }

    /// <summary>
    ///     Exports one Battlespire mesh to GLB, textured through <see cref="BattlespireTextureResolver" />
    ///     when <c>BSI.BSA</c> sits beside the mesh source (a GAMEDATA directory).
    /// </summary>
    private static void RunBattlespireMeshExport(string path, string? entry, string outputDir)
    {
        var name = Path.GetFileName(path);
        XnGineMesh mesh;
        string stem;
        if (IsLooseMeshName(name))
        {
            var bytes = File.ReadAllBytes(path);
            mesh = BattlespireMeshArchive.ParseLoose(bytes, name, ResolveLooseMeshLayout(path, bytes));
            stem = Path.GetFileNameWithoutExtension(name);
        }
        else
        {
            if (entry is null)
            {
                throw new InvalidOperationException($"{name} holds many meshes — pass --entry <name>.");
            }

            using var archive = BattlespireMeshArchive.Open(path);
            var index = archive.IndexOf(entry);
            if (index < 0)
            {
                throw new InvalidOperationException($"No mesh named '{entry}' in {name}.");
            }

            mesh = archive.Parse(index);
            stem = Path.GetFileNameWithoutExtension(archive.EntryName(index));
        }

        var decomposed = XnGineMeshDecomposer.Decompose(mesh);
        var outputPath = Path.Combine(outputDir, stem.ToUpperInvariant() + ".glb");
        using var textures = BattlespireTextureResolver.Open(ArchiveReader.Opener, Path.GetDirectoryName(Path.GetFullPath(path))!);
        XnGineMeshGlbExporter.Write(decomposed, outputPath, textures.Resolve);

        PrintXnGineMesh(name, mesh);
        if (!textures.HasArchive)
        {
            AnsiConsole.MarkupLine(
                "[green]Wrote[/] {0} [grey](untextured: no BSI.BSA beside the mesh source)[/]",
                Markup.Escape(outputPath));
            return;
        }

        AnsiConsole.MarkupLine("[green]Wrote[/] {0} [grey](textured through BSI.BSA)[/]", Markup.Escape(outputPath));
        if (textures.MissingNames.Count > 0)
        {
            AnsiConsole.MarkupLine("[yellow]{0} texture name(s) absent from BSI.BSA:[/] {1}",
                textures.MissingNames.Count, Markup.Escape(string.Join(", ", textures.MissingNames)));
        }
    }

    private static void RunMeshExport(string input, string? entry, string outputDir)
    {
        var path = ResolveMeshPath(input);
        if (IsVanBurenGrpPath(path))
        {
            RunVanBurenMeshExport(path, entry, outputDir);
            return;
        }

        if (IsRedguardRobPath(path))
        {
            RunRedguardRobMeshExport(path, entry, outputDir);
            return;
        }

        if (Is3dcPath(path))
        {
            Run3dcMeshExport(path, outputDir);
            return;
        }

        if (IsBattlespireMeshPath(path))
        {
            RunBattlespireMeshExport(path, entry, outputDir);
            return;
        }

        if (entry is null || !uint.TryParse(entry, NumberStyles.None, CultureInfo.InvariantCulture, out var objectId))
        {
            throw new InvalidOperationException(
                $"Pass --entry <object id>; {DaggerfallArch3DFile.FileName} records are numbered.");
        }

        var archive = DaggerfallArch3DFile.OpenAt(path);
        var index = archive.IndexOf(objectId);
        if (index < 0)
        {
            throw new InvalidOperationException($"No mesh with object id {objectId}.");
        }

        var mesh = archive.Parse(index);
        var decomposed = XnGineMeshDecomposer.Decompose(mesh);
        var dataRoot = Path.GetDirectoryName(Path.GetFullPath(path))!;
        var textures = new DaggerfallMeshTextureSource(dataRoot);
        var textured = 0;
        var outputPath = Path.Combine(outputDir, objectId.ToString(CultureInfo.InvariantCulture) + ".glb");

        XnGineMeshGlbExporter.Write(decomposed, outputPath, (textureArchive, record) =>
        {
            var png = textures.Resolve(textureArchive, record);
            if (png is not null)
            {
                textured++;
            }

            return png;
        });

        PrintMesh(mesh, index);
        AnsiConsole.MarkupLine("[green]Wrote[/] {0} [grey]({1} of {2} materials textured)[/]",
            Markup.Escape(outputPath), textured, decomposed.SubMeshes.Count);
    }

    private static Command CreateExeCommand()
    {
        var command = new Command("exe", CliText.Get("Cli_ClassicCommand_CreateExeCommand_command_Help"));
        var inputArg = new Argument<string>("input") { Description = CliText.Get("Cli_ClassicCommand_CreateExeCommand_inputArg_Help") };
        var outputOption = new Option<string?>("--output", "-o")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateExeCommand_outputOption_Help")
        };
        var infoOnlyOption = new Option<bool>("--info")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateExeCommand_infoOnlyOption_Help")
        };
        var mzOption = new Option<bool>("--mz")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateExeCommand_mzOption_Help")
        };
        command.Arguments.Add(inputArg);
        command.Options.Add(outputOption);
        command.Options.Add(infoOnlyOption);
        command.Options.Add(mzOption);
        command.SetAction((parseResult, _) => Guarded(() => RunExe(
            parseResult.GetValue(inputArg)!,
            parseResult.GetValue(outputOption),
            parseResult.GetValue(infoOnlyOption),
            parseResult.GetValue(mzOption))));
        return command;
    }

    private static void RunExe(string input, string? output, bool infoOnly, bool writeMz)
    {
        if (!File.Exists(input))
        {
            throw new FileNotFoundException($"Input not found: {input}", input);
        }

        var name = Path.GetFileName(input);
        var bytes = File.ReadAllBytes(input);

        if (!ArenaExeUnpacker.LooksPacked(bytes))
        {
            throw new InvalidDataException(
                $"'{name}' does not look PKLITE-packed (no 0xFFFF terminator before its trailer). " +
                "An already-unpacked executable needs no processing.");
        }

        var declared = ArenaExeUnpacker.ReadDeclaredSize(bytes);
        var unpacked = ArenaExeUnpacker.Unpack(bytes, name);

        // The loader data (relocation table, registers) is reported when it parses; only --mz needs it.
        ArenaExeLoadImage? executable = null;
        string? loaderError = null;
        try
        {
            executable = ArenaExeUnpacker.UnpackExecutable(bytes, name);
        }
        catch (InvalidDataException ex)
        {
            loaderError = ex.Message;
        }

        AnsiConsole.MarkupLine("[bold cyan]{0}[/]", Markup.Escape(name));

        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Property");
        table.AddColumn(new TableColumn("Value").RightAligned());
        table.AddRow("Packed size", $"{bytes.Length:N0} bytes");
        table.AddRow("Declared size", $"{declared:N0} bytes");
        table.AddRow("Unpacked size", $"{unpacked.Length:N0} bytes");
        table.AddRow("Expansion", $"{(double)unpacked.Length / bytes.Length:F2}x");
        if (executable is not null)
        {
            table.AddRow("Relocations", $"{executable.Relocations.Count:N0} in {executable.RelocationGroupCount} groups");
            table.AddRow("Entry (CS:IP)", $"{executable.InitialCs:X4}:{executable.InitialIp:X4}");
            table.AddRow("Stack (SS:SP)", $"{executable.InitialSs:X4}:{executable.InitialSp:X4}");
            table.AddRow("Min / max alloc", $"0x{executable.MinAlloc:X4} (derived) / 0x{executable.MaxAlloc:X4} paragraphs");
        }
        else
        {
            table.AddRow("Relocations", Markup.Escape($"unavailable: {loaderError}"));
        }

        AnsiConsole.Write(table);

        if (infoOnly)
        {
            return;
        }

        var payload = writeMz
            ? executable?.ToMzExecutable()
              ?? throw new InvalidDataException($"'{name}' cannot be rebuilt as an MZ executable: {loaderError}")
            : unpacked;

        var target = output ?? Path.Combine(
            Path.GetDirectoryName(Path.GetFullPath(input)) ?? ".",
            Path.GetFileNameWithoutExtension(input) + (writeMz ? ".rebuilt.exe" : ".unpacked.exe"));

        var directory = Path.GetDirectoryName(Path.GetFullPath(target));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllBytes(target, payload);
        AnsiConsole.MarkupLine("[green]Wrote[/] {0}", Markup.Escape(target));
    }

    private static Command CreateMapCommand()
    {
        var command = new Command("map", CliText.Get("Cli_ClassicCommand_CreateMapCommand_command_Help"));
        command.Subcommands.Add(CreateMapInfoCommand());
        command.Subcommands.Add(CreateMapExportCommand());
        return command;
    }

    private static Command CreateMapInfoCommand()
    {
        var command = new Command("info", CliText.Get("Cli_ClassicCommand_CreateMapInfoCommand_command_Help"));
        var inputArg = new Argument<string>("input") { Description = CliText.Get("Cli_ClassicCommand_CreateMapInfoCommand_inputArg_Help") };
        var entryOption = new Option<string?>("--entry", "-e")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateMapInfoCommand_entryOption_Help")
        };
        command.Arguments.Add(inputArg);
        command.Options.Add(entryOption);
        command.SetAction((parseResult, cancellationToken) => Guarded(() => RunMapInfo(
            parseResult.GetValue(inputArg)!,
            parseResult.GetValue(entryOption), cancellationToken)));
        return command;
    }

    private static Command CreateMapExportCommand()
    {
        var command = new Command("export",
            CliText.Get("Cli_ClassicCommand_CreateMapExportCommand_command_Help"));
        var inputArg = new Argument<string>("input")
            { Description = CliText.Get("Cli_ClassicCommand_CreateMapExportCommand_inputArg_Help") };
        var entryOption = new Option<string?>("--entry", "-e")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateMapExportCommand_entryOption_Help")
        };
        var outputOption = new Option<string>("--output", "-o")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateMapExportCommand_outputOption_Help"),
            DefaultValueFactory = _ => "TestOutput/classic-maps"
        };
        var scaleOption = new Option<int?>("--scale")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateMapExportCommand_scaleOption_Help")
        };
        var colorsOption = new Option<string>("--colors")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateMapExportCommand_colorsOption_Help"),
            DefaultValueFactory = _ => TexturesColors
        };
        colorsOption.AcceptOnlyFromAmong(TexturesColors, DiagnosticColors, AutomapColors,
            OblivionPspTopViewCommandSupport.StoredColors, BosMapCommandSupport.LightingColors,
            BosMapCommandSupport.HeightColors, BosMapCommandSupport.AllColors,
            OblivionMobileMapCommandSupport.AnnotatedColors);
        var heightColorsOption = new Option<string?>("--height-colors")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateMapExportCommand_heightColorsOption_Help")
        };
        heightColorsOption.AcceptOnlyFromAmong([.. TopDownHeightLook.All.Select(static look => look.Id)]);
        var thinWallsOption = new Option<string>("--thin-walls")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateMapExportCommand_thinWallsOption_Help"),
            DefaultValueFactory = _ => "on"
        };
        thinWallsOption.AcceptOnlyFromAmong("on", "off");
        var locationOption = new Option<string?>("--location")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateMapExportCommand_locationOption_Help")
        };
        var weatherOption = new Option<int>("--weather")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateMapExportCommand_weatherOption_Help"),
            DefaultValueFactory = _ => 0
        };
        var worldEntryOption = new Option<string?>("--world-entry")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateMapExportCommand_worldEntryOption_Help")
        };
        var storeyOption = new Option<string?>("--storey")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateMapExportCommand_storeyOption_Help")
        };
        var scriptOption = new Option<string?>("--script")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateMapExportCommand_scriptOption_Help")
        };
        command.Arguments.Add(inputArg);
        command.Options.Add(entryOption);
        command.Options.Add(outputOption);
        command.Options.Add(scaleOption);
        command.Options.Add(colorsOption);
        command.Options.Add(scriptOption);
        command.Options.Add(heightColorsOption);
        command.Options.Add(thinWallsOption);
        command.Options.Add(locationOption);
        command.Options.Add(weatherOption);
        command.Options.Add(worldEntryOption);
        command.Options.Add(storeyOption);
        command.SetAction((parseResult, cancellationToken) =>
        {
            var worldEntry = parseResult.GetValue(worldEntryOption);
            var storey = parseResult.GetValue(storeyOption);
            var colors = parseResult.GetValue(colorsOption)!;
            var script = parseResult.GetValue(scriptOption);
            if (script is not null && colors != OblivionMobileMapCommandSupport.AnnotatedColors)
            {
                return Guarded(() => throw new InvalidOperationException("--script requires --colors annotated."));
            }

            if (colors == OblivionMobileMapCommandSupport.AnnotatedColors &&
                (worldEntry is null || !worldEntry.StartsWith(OblivionMobileMapCommandSupport.IdPrefix, StringComparison.Ordinal)))
            {
                return Guarded(() => throw new InvalidOperationException(
                    "--colors annotated requires --world-entry oblivion-mobile/level/STEM."));
            }

            if (worldEntry is not null)
            {
                // An Arena or file option given explicitly with a world entry is a usage error (review DR-N3: --weather
                // and --thin-walls have defaults, so only the parse result says whether they were given), and so is
                // --height-colors, which colors a Brotherhood of Steel level's height picture alone.
                Option[] arenaOptions = [entryOption, locationOption, weatherOption, thinWallsOption, heightColorsOption];
                return Guarded(() =>
                {
                    var given = arenaOptions.Where(option => parseResult.GetResult(option) is { Implicit: false })
                        .Select(static option => option.Name).ToList();
                    if (given.Count > 0)
                    {
                        throw new InvalidOperationException("--world-entry draws a world entry's map; it " +
                                                            "takes no " + string.Join(", ", given) + ".");
                    }

                    if (worldEntry.StartsWith("oblivion-psp/", StringComparison.Ordinal))
                    {
                        PrintLayers(OblivionPspTopViewCommandSupport.Export(parseResult.GetValue(inputArg)!, worldEntry,
                            storey, colors, parseResult.GetValue(scaleOption), parseResult.GetValue(outputOption)!,
                            cancellationToken));
                        return;
                    }

                    if (worldEntry.StartsWith(OblivionMobileMapCommandSupport.IdPrefix, StringComparison.Ordinal))
                    {
                        PrintLayers(OblivionMobileMapCommandSupport.Export(parseResult.GetValue(inputArg)!, worldEntry,
                            storey, colors, parseResult.GetValue(scaleOption), parseResult.GetValue(outputOption)!,
                            script, cancellationToken));
                        return;
                    }

                    if (worldEntry.StartsWith("shadowkey/", StringComparison.Ordinal) ||
                        worldEntry.StartsWith("travels/", StringComparison.Ordinal))
                    {
                        var layers = MobileWorldMapExport.Export(parseResult.GetValue(inputArg)!, worldEntry,
                            storey, colors, parseResult.GetValue(scaleOption), parseResult.GetValue(outputOption)!,
                            cancellationToken);
                        PrintLayers(layers.Select(static layer => new ArenaMapRenderer.RenderedLayer(
                            layer.Path, layer.Layer, layer.Width, layer.Height, 0, layer.Report)).ToArray());
                        return;
                    }

                    if (worldEntry.StartsWith(VanBurenWorldIds.LevelPrefix, StringComparison.Ordinal))
                    {
                        PrintLayers(VanBurenTopViewCommandSupport.Export(parseResult.GetValue(inputArg)!, worldEntry,
                            storey, colors, parseResult.GetValue(scaleOption), parseResult.GetValue(outputOption)!,
                            cancellationToken));
                        return;
                    }

                    if (string.Equals(colors, OblivionPspTopViewCommandSupport.StoredColors, StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException("--colors stored applies to an Oblivion PSP world entry only.");
                    }

                    // BEGIN bos-map-layers world-entry colors
                    // lighting, height and all are Brotherhood of Steel's --colors values (bos-map-layers); a
                    // Daggerfall world entry draws textures, automap or diagnostic only.
                    if (colors is BosMapCommandSupport.LightingColors or BosMapCommandSupport.HeightColors
                        or BosMapCommandSupport.AllColors)
                    {
                        throw new NotSupportedException("--colors " + colors + " is Brotherhood of Steel's: a " +
                                                        "Daggerfall world entry takes textures, automap or " +
                                                        "diagnostic.");
                    }
                    // END bos-map-layers world-entry colors

                    PrintLayers(DaggerfallTopViewCommandSupport.Export(parseResult.GetValue(inputArg)!, worldEntry,
                        storey, colors, parseResult.GetValue(scaleOption), parseResult.GetValue(outputOption)!,
                        cancellationToken));
                });
            }

            return Guarded(() =>
            {
                if (storey is not null)
                {
                    throw new InvalidOperationException("--storey needs --world-entry (a Daggerfall dungeon entry).");
                }

                if (string.Equals(parseResult.GetValue(colorsOption), OblivionPspTopViewCommandSupport.StoredColors,
                        StringComparison.Ordinal))
                {
                    throw new InvalidOperationException("--colors stored needs --world-entry for an Oblivion PSP zone.");
                }

                RunMapExport(
                    parseResult.GetValue(inputArg)!,
                    parseResult.GetValue(entryOption),
                    parseResult.GetValue(outputOption)!,
                    parseResult.GetValue(scaleOption),
                    parseResult.GetValue(locationOption),
                    parseResult.GetValue(weatherOption),
                    new ArenaMapExportStyle(
                        string.Equals(parseResult.GetValue(colorsOption), DiagnosticColors, StringComparison.Ordinal),
                        !string.Equals(parseResult.GetValue(thinWallsOption), "off", StringComparison.Ordinal))
                    {
                        Automap = string.Equals(parseResult.GetValue(colorsOption), AutomapColors,
                            StringComparison.Ordinal),
                        Colors = parseResult.GetValue(colorsOption)!
                    },
                    parseResult.GetValue(heightColorsOption),
                    cancellationToken);
            });
        });
        return command;
    }

    /// <summary>
    ///     Runs an action and turns a refusal (a file error, unreadable or unsupported data, an access refusal) into an
    ///     error line and exit code 1.
    /// </summary>
    /// <param name="action">The action.</param>
    /// <returns>0, or 1 after a refusal.</returns>
    internal static Task<int> Guarded(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException
                                       or NotSupportedException or UnauthorizedAccessException)
        {
            AnsiConsole.MarkupLine("[red]Error:[/] {0}", Markup.Escape(ex.Message));
            return Task.FromResult(1);
        }

        return Task.FromResult(0);
    }

    private static (byte[] Bytes, string Name) LoadMapSource(string input, string? entryName)
    {
        if (!File.Exists(input))
        {
            throw new FileNotFoundException($"Input not found: {input}", input);
        }

        if (entryName is null)
        {
            return (File.ReadAllBytes(input), Path.GetFileName(input));
        }

        using var archive = ArchiveReader.Open(input);
        var bytes = archive.ReadFile(entryName)
                    ?? throw new FileNotFoundException(
                        $"Entry '{entryName}' not found in {Path.GetFileName(input)} " +
                        $"({archive.FormatName}, {archive.TotalFiles} files).");
        return (bytes, Path.GetFileName(entryName.Replace('/', '\\')));
    }

    /// <summary>
    ///     Describes a Redguard <c>.WLD</c> by what its layers mean (see <see cref="RedguardWldFile" />):
    ///     the tile records, the height range through the game's table, the surface texture census
    ///     and the two layers retail leaves empty.
    /// </summary>
    private static void RunRedguardWldInfo(RedguardWldFile wld)
    {
        AnsiConsole.MarkupLine(
            "[bold cyan]{0}[/] — Redguard scape: {1}x{2} tiles of {3}x{3} cells, {4} layers of {5}x{5}, {6} world units per cell; texture set {7}",
            Markup.Escape(wld.Name), wld.TilesX, wld.TilesZ, RedguardWldFile.TileSize, RedguardWldFile.LayerCount,
            RedguardWldFile.MapSize, RedguardWldFile.WorldUnitsPerCell, wld.TextureSet);
        AnsiConsole.MarkupLine("  header {0}; trailer TULO {1}", Markup.Escape(string.Join(", ", wld.Header)),
            Markup.Escape(string.Join(", ", wld.Trailer)));
        AnsiConsole.MarkupLine(
            "  world -> cell: x >> 8, (65536 - z) >> 8 (rows run from high z to low z); world Y = -height table[[index]]");

        var tileTable = new Table().Border(TableBorder.Rounded)
            .AddColumn("Tile").AddColumn("Grid").AddColumn("Offset", c => c.RightAligned())
            .AddColumn("Word0", c => c.RightAligned())
            .AddColumn("Set", c => c.RightAligned()).AddColumn("Level", c => c.RightAligned()).AddColumn("Flags")
            .AddColumn("Stored");
        foreach (var tile in wld.Tiles)
        {
            tileTable.AddRow(
                tile.Index.ToString(CultureInfo.InvariantCulture),
                $"({tile.TileX}, {tile.TileZ})",
                tile.Offset.ToString(CultureInfo.InvariantCulture),
                tile.Word0.ToString(CultureInfo.InvariantCulture),
                tile.TextureSet.ToString(CultureInfo.InvariantCulture),
                tile.LevelIndex.ToString(CultureInfo.InvariantCulture),
                $"0x{tile.Flags:X2}",
                tile.IsStored ? "payload" : "procedural seed");
        }

        AnsiConsole.Write(tileTable);

        var layerTable = new Table().Border(TableBorder.Rounded)
            .AddColumn("Layer").AddColumn("Meaning").AddColumn("Distinct", c => c.RightAligned())
            .AddColumn("Non-zero", c => c.RightAligned()).AddColumn("Detail");
        for (var i = 0; i < wld.Layers.Count; i++)
        {
            var layer = wld.Layers[i];
            var nonZero = layer.Indices.Count(b => b != 0);
            var detail = i switch
            {
                0 => HeightDetail(wld),
                1 => nonZero == 0
                    ? "empty (retail never places scatter flats)"
                    : "bits 2-7 flat kind, bits 0-1 separate",
                2 => SurfaceDetail(wld),
                _ => nonZero == 0 ? "empty (unread at runtime)" : "non-zero — unread at runtime"
            };
            layerTable.AddRow(
                i.ToString(CultureInfo.InvariantCulture),
                RedguardWldFile.LayerNames[i],
                layer.Indices.Distinct().Count().ToString(CultureInfo.InvariantCulture),
                ((double)nonZero / layer.Indices.Length).ToString("P1", CultureInfo.InvariantCulture),
                Markup.Escape(detail));
        }

        AnsiConsole.Write(layerTable);
    }

    private static string HeightDetail(RedguardWldFile wld)
    {
        var min = int.MaxValue;
        var max = int.MinValue;
        var stored = 0;
        var computed = 0;
        for (var z = 0; z < RedguardWldFile.MapSize; z++)
        {
            for (var x = 0; x < RedguardWldFile.MapSize; x++)
            {
                var index = wld.HeightIndexAt(x, z);
                min = Math.Min(min, index);
                max = Math.Max(max, index);
                if (wld.StoredQuadSplitAt(x, z))
                {
                    stored++;
                }

                if (x < RedguardWldFile.MapSize - 1 && z < RedguardWldFile.MapSize - 1 && wld.ComputedQuadSplitAt(x, z))
                {
                    computed++;
                }
            }
        }

        return
            $"index {min}..{max} = world Y {-RedguardWldFile.HeightTable[max]}..{-RedguardWldFile.HeightTable[min]}; quad-split bit stored on {stored} cells, loader rule sets {computed}; the runtime flag is stored OR computed";
    }

    private static string SurfaceDetail(RedguardWldFile wld)
    {
        var textures = new int[64];
        var rotations = new int[4];
        for (var z = 0; z < RedguardWldFile.MapSize; z++)
        {
            for (var x = 0; x < RedguardWldFile.MapSize; x++)
            {
                textures[wld.SurfaceTextureAt(x, z)]++;
                rotations[wld.SurfaceRotationAt(x, z)]++;
            }
        }

        var top = textures.Select((count, index) => (index, count)).Where(t => t.count > 0)
            .OrderByDescending(t => t.count).Take(6)
            .Select(t => $"{t.index}:{t.count}");
        return
            $"TEXTURE.{wld.TextureSet:000} record (bits 0-5, {textures.Count(c => c > 0)} used, top {string.Join(' ', top)}); rotation quarter-turns {string.Join('/', rotations)}";
    }

    /// <summary>
    ///     Describes a Fallout <c>.MAP</c>: its header, the tile grid of each present elevation,
    ///     and the decoded scripts. Reports the remaining object section, which needs prototype
    ///     information to decode. The map's own script is named through the SCRIPTS.LST of the install
    ///     <paramref name="input" /> belongs to (the header word is 1-based, 0 for none).
    /// </summary>
    private static void RunFalloutMapInfo(byte[] bytes, string name, string input)
    {
        var map = FalloutMapFile.Parse(bytes, name);

        AnsiConsole.MarkupLine(
            "[bold cyan]{0}[/] — [grey]Fallout map v{1}, {2} of 3 elevations (flags 0x{3:X})[/]",
            Markup.Escape(map.MapName), map.Version, map.Elevations.Count, map.ElevationFlags);
        AnsiConsole.MarkupLine(Markup.Escape(CliText.Format("Cli_ClassicMap_FalloutStart", map.PlayerPosition,
            map.PlayerElevation, map.PlayerOrientation, FalloutMapScriptName.Describe(map, input))));

        var table = new Table().Border(TableBorder.Rounded)
            .AddColumn("Elevation")
            .AddColumn("Floor tiles", c => c.RightAligned())
            .AddColumn("Roofed", c => c.RightAligned())
            .AddColumn("Distinct floors", c => c.RightAligned())
            .AddColumn("Distinct roofs", c => c.RightAligned());
        foreach (var elevation in map.Elevations)
        {
            // Tile 1 is the empty tile, so "used" means anything else - that is what makes an
            // elevation's grid worth drawing.
            table.AddRow(
                elevation.Index.ToString(CultureInfo.InvariantCulture),
                elevation.Tiles.Count(t => t.HasFloor).ToString("N0", CultureInfo.InvariantCulture),
                elevation.Tiles.Count(t => t.HasRoof).ToString("N0", CultureInfo.InvariantCulture),
                elevation.Tiles.Select(t => t.FloorId).Distinct().Count().ToString("N0", CultureInfo.InvariantCulture),
                elevation.Tiles.Select(t => t.RoofId).Distinct().Count().ToString("N0", CultureInfo.InvariantCulture));
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine(
            "[grey]{0:N0} global variables, {1:N0} local variables; {2:N0} scripts decoded.[/]",
            map.GlobalVariables.Count, map.LocalVariables.Count, map.Scripts.Count(script => !script.IsPadding));
        if (!map.Undecoded.IsEmpty)
        {
            AnsiConsole.MarkupLine(
                "[grey]{0:N0} bytes of object data remain undecoded (prototype information required).[/]",
                map.Undecoded.Length);
        }
    }

    private static void RunMapInfo(string input, string? entryName, CancellationToken cancellationToken)
    {
        if (OblivionMobileMapCommandSupport.IsInstall(input))
        {
            // An Oblivion mobile JAR or the folder it was unpacked into: the level catalog, or with -e one level's detail.
            OblivionMobileMapCommandSupport.Info(input, entryName, cancellationToken);
            return;
        }

        var (bytes, name) = LoadMapSource(input, entryName);

        if (VanBurenMapFile.IsMapFile(bytes))
        {
            // A Van Buren EMAP needs its archive too: the scene and walk grid it names are
            // sibling entries, paired through resource.rht beside data/ when present.
            VanBurenMapCommandSupport.Info(VanBurenMapCommandSupport.Load(bytes, name, input, entryName is not null));
            return;
        }

        if (TacticsMissionFile.IsMission(bytes))
        {
            // A Tactics mission names its tiles by path; the install around the input supplies them.
            TacticsMapCommandSupport.Info(TacticsMapCommandSupport.Load(bytes, name, input));
            return;
        }

        if (FalloutMapFile.IsMapFile(bytes))
        {
            RunFalloutMapInfo(bytes, name, input);
            return;
        }

        if (RedguardWldFile.IsWldFile(bytes))
        {
            RunRedguardWldInfo(RedguardWldFile.Parse(bytes, name));
            return;
        }

        if (DaggerfallWoodsFile.IsWoodsFileName(name))
        {
            var woods = DaggerfallWoodsFile.Parse(bytes, name);
            var heights = woods.HeightMap.Span;
            var max = 0;
            var sea = 0;
            foreach (var h in heights)
            {
                max = Math.Max(max, h);
                if (h <= 3)
                {
                    sea++;
                }
            }

            AnsiConsole.MarkupLine(
                "[bold cyan]{0}[/] — Daggerfall world heightmap {1}x{2}, elevation 0..{3}, {4:P0} at sea level, 5x5 sub-grid per pixel",
                Markup.Escape(name),
                woods.Width,
                woods.Height,
                max,
                (double)sea / heights.Length);
            return;
        }

        if (DaggerfallPakFile.IsPakFileName(name))
        {
            var pak = DaggerfallPakFile.Parse(bytes, name);
            var values = pak.Values.Distinct().Order().ToList();
            AnsiConsole.MarkupLine(
                "[bold cyan]{0}[/] — Daggerfall world overlay {1}x{2}, {3} distinct value(s): {4}",
                Markup.Escape(name),
                pak.Width,
                pak.Height,
                values.Count,
                string.Join(", ", values));
            return;
        }

        if (name.EndsWith(".RMD", StringComparison.OrdinalIgnoreCase))
        {
            var chunk = ArenaRmdFile.Parse(bytes, name);
            AnsiConsole.MarkupLine(
                "[bold cyan]{0}[/] — wilderness chunk {1}x{2}, {3}",
                Markup.Escape(name),
                ArenaRmdFile.Width,
                ArenaRmdFile.Depth,
                chunk.WasCompressed ? "word-RLE compressed" : "stored uncompressed");
            AnsiConsole.MarkupLine(
                "  [grey]distinct voxels — FLOR {0}, MAP1 {1}, MAP2 {2}[/]",
                chunk.Floor.Distinct().Count(),
                chunk.Map1.Distinct().Count(),
                chunk.Map2.Distinct().Count());
            return;
        }

        var map = ArenaMifFile.Parse(bytes, name);
        AnsiConsole.MarkupLine(
            "[bold cyan]{0}[/] — {1}x{2} voxels, {3} level(s), starts on level {4}",
            Markup.Escape(map.Name),
            map.Width,
            map.Depth,
            map.Levels.Count,
            map.StartingLevelIndex);

        if (map.DeclaredLevelCount != map.Levels.Count)
        {
            AnsiConsole.MarkupLine(
                "  [yellow]header declares {0} level(s); {1} were actually present[/]",
                map.DeclaredLevelCount,
                map.Levels.Count);
        }

        var starts = map.StartPoints.Where(p => !p.IsUnset).ToList();
        if (starts.Count > 0)
        {
            AnsiConsole.MarkupLine("  [grey]start points:[/] {0}",
                string.Join(", ", starts.Select(p => $"({p.X}, {p.Y})")));
        }

        var table = new Table { Border = TableBorder.Rounded };
        table.AddColumn("Level");
        table.AddColumn("Name");
        table.AddColumn("INF");
        table.AddColumn(new TableColumn("Floors").RightAligned());
        table.AddColumn(new TableColumn("Locks").RightAligned());
        table.AddColumn(new TableColumn("Triggers").RightAligned());
        table.AddColumn("Layers");

        for (var i = 0; i < map.Levels.Count; i++)
        {
            var level = map.Levels[i];
            var layers = new List<string>();
            if (level.Floor.Length > 0)
            {
                layers.Add("FLOR");
            }

            if (level.Map1.Length > 0)
            {
                layers.Add("MAP1");
            }

            if (level.Map2.Length > 0)
            {
                layers.Add("MAP2");
            }

            layers.AddRange(level.UndecodedChunks.Keys.Select(k => $"{k}?"));

            table.AddRow(
                i.ToString(),
                Markup.Escape(level.LevelName ?? "—"),
                Markup.Escape(level.InfoFile ?? "—"),
                level.FloorTextureCount.ToString(),
                level.Locks.Count.ToString(),
                level.Triggers.Count.ToString(),
                string.Join(" ", layers));
        }

        AnsiConsole.Write(table);

        var withText = map.Levels.SelectMany(l => l.Triggers).Count(t => t.HasText);
        var withSound = map.Levels.SelectMany(l => l.Triggers).Count(t => t.HasSound);
        if (withText + withSound > 0)
        {
            AnsiConsole.MarkupLine(
                "[grey]{0} trigger(s) reference *TEXT, {1} reference @SOUND (both in the level's .INF).[/]",
                withText,
                withSound);
        }
    }

    private static void RunMapExport(string input, string? entryName, string outputDir, int? requestedScale,
        string? location, int weather, ArenaMapExportStyle arena, string? heightColors,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // BEGIN bos-map-layers route
        // A Brotherhood of Steel install, disc image or level file: its level's raster layers (BosMapCommandSupport).
        if (BosMapCommandSupport.TryResolve(input, out var bosRoot, out var bosFile))
        {
            PrintLayers(BosMapCommandSupport.Export(bosRoot, bosFile, entryName, outputDir, requestedScale, arena,
                location, weather, heightColors is null ? null : TopDownHeightLook.FromId(heightColors),
                cancellationToken));
            return;
        }

        if (heightColors is not null)
        {
            throw new NotSupportedException("--height-colors colors a Brotherhood of Steel level's height picture; the " +
                                            "input is not a Brotherhood of Steel install, disc image or level file.");
        }

        if (arena.Colors is BosMapCommandSupport.LightingColors or BosMapCommandSupport.HeightColors
            or BosMapCommandSupport.AllColors)
        {
            throw new NotSupportedException("--colors " + arena.Colors + " is Brotherhood of Steel's: Arena has no " +
                                            "lighting or height top view (the input is not a Brotherhood of Steel " +
                                            "install, disc image or level file).");
        }
        // END bos-map-layers route

        if (OblivionMobileMapCommandSupport.IsInstall(input))
        {
            throw new InvalidOperationException(OblivionMobileMapCommandSupport.NeedsWorldEntry);
        }

        if (location is not null)
        {
            ArenaGeneratedMapCommandSupport.Export(input, location, weather, outputDir, requestedScale, arena);
            return;
        }

        var (bytes, name) = LoadMapSource(input, entryName);
        var scale = requestedScale ?? ArenaMapRenderer.DiagnosticScale;

        IReadOnlyList<ArenaMapRenderer.RenderedLayer> layers;
        if (VanBurenMapFile.IsMapFile(bytes))
        {
            layers = VanBurenMapCommandSupport.Export(
                VanBurenMapCommandSupport.Load(bytes, name, input, entryName is not null), outputDir, scale);
        }
        else if (TacticsMissionFile.IsMission(bytes))
        {
            layers = TacticsMapCommandSupport.Export(TacticsMapCommandSupport.Load(bytes, name, input), outputDir, scale);
        }
        else if (FalloutMapFile.IsMapFile(bytes))
        {
            layers = FalloutMapRenderer.RenderElevations(FalloutMapFile.Parse(bytes, name), outputDir, scale);
        }
        else if (RedguardWldFile.IsWldFile(bytes))
        {
            var wld = RedguardWldFile.Parse(bytes, name);
            var art = RedguardMapRenderer.TryLocateArt(wld, entryName is null ? input : null);
            if (art is null)
            {
                AnsiConsole.MarkupLine(
                    "[yellow]No Redguard install found around the file: the surface is rendered in diagnostic hues, not TEXTURE.{0:000}.[/]",
                    wld.TextureSet);
            }

            layers = RedguardMapRenderer.RenderTerrain(wld, outputDir, scale, art);
        }
        else if (DaggerfallWoodsFile.IsWoodsFileName(name))
        {
            layers = [DaggerfallMapRenderer.RenderHeightMap(DaggerfallWoodsFile.Parse(bytes, name), outputDir, scale)];
        }
        else if (DaggerfallPakFile.IsPakFileName(name))
        {
            layers = [DaggerfallMapRenderer.RenderOverlay(DaggerfallPakFile.Parse(bytes, name), outputDir, scale)];
        }
        else if (arena.Automap)
        {
            var root = ArenaAutomapRoot(input);
            layers = name.EndsWith(".RMD", StringComparison.OrdinalIgnoreCase)
                ? ArenaMapRenderer.RenderRmdAutomap(bytes, name, root, outputDir, requestedScale)
                : ArenaMapRenderer.RenderMifAutomap(bytes, name, root, outputDir, requestedScale);
        }
        else if (name.EndsWith(".RMD", StringComparison.OrdinalIgnoreCase))
        {
            var root = ArenaTopViewRoot(input, arena);
            layers = root is null
                ? ArenaMapRenderer.RenderRmd(ArenaRmdFile.Parse(bytes, name), name, outputDir, scale)
                : ArenaMapRenderer.RenderRmdTopView(bytes, name, root, outputDir, requestedScale, arena.ThinWalls, cancellationToken);
        }
        else
        {
            var root = ArenaTopViewRoot(input, arena);
            layers = root is null
                ? ArenaMapRenderer.RenderMif(ArenaMifFile.Parse(bytes, name), outputDir, scale)
                : ArenaMapRenderer.RenderMifTopView(bytes, name, root, outputDir, requestedScale, arena.ThinWalls, cancellationToken);
        }

        PrintLayers(layers);
    }

    /// <summary>
    ///     Prints the images an export wrote: a top view with its report line (design section 10), a diagnostic plane with
    ///     the distinct voxel ids it uses.
    /// </summary>
    /// <param name="layers">The images.</param>
    internal static void PrintLayers(IReadOnlyList<ArenaMapRenderer.RenderedLayer> layers)
    {
        ArgumentNullException.ThrowIfNull(layers);
        AnsiConsole.MarkupLine("[green]Wrote {0} image(s)[/]", layers.Count(static layer => layer.Width > 0));
        foreach (var layer in layers)
        {
            if (layer.Report is { } report)
            {
                AnsiConsole.MarkupLine("  {0}  [grey]{1} {2}x{3}, {4}[/]", Markup.Escape(layer.Path),
                    Markup.Escape(layer.Layer), layer.Width, layer.Height, Markup.Escape(report));
                continue;
            }

            AnsiConsole.MarkupLine(
                "  {0}  [grey]{1} {2}x{3}, {4} distinct voxel id(s)[/]",
                Markup.Escape(layer.Path),
                Markup.Escape(layer.Layer),
                layer.Width,
                layer.Height,
                layer.DistinctVoxels);
        }
    }

    /// <summary>
    ///     The Arena data directory an exported map's top view resolves its .INF, images and PAL.COL through
    ///     (<see cref="ArenaLevelLibrary.FindDataRoot" />), or null for the diagnostic hue planes: when they were asked for,
    ///     or when no install is found, with a note.
    /// </summary>
    /// <param name="input">The map file, or the archive the map was read from.</param>
    /// <param name="arena">The Arena export style.</param>
    /// <returns>The data root, or null.</returns>
    internal static string? ArenaTopViewRoot(string input, ArenaMapExportStyle arena)
    {
        if (arena.Diagnostic)
        {
            return null;
        }

        var root = ArenaLevelLibrary.FindDataRoot(input);
        if (root is null)
        {
            AnsiConsole.MarkupLine(
                "[yellow]No Arena install found around the file: the FLOR, MAP1 and MAP2 planes are drawn in diagnostic " +
                "hues; the textured top view needs the install (GLOBAL.BSA or PAL.COL at or above the map).[/]");
        }

        return root;
    }

    /// <summary>
    ///     The Arena data directory <c>--colors automap</c> reads AUTOMAP.IMG and the levels' .INF files through
    ///     (<see cref="ArenaLevelLibrary.FindDataRoot" />); the game's colors cannot be drawn without it.
    /// </summary>
    /// <param name="input">The map file, or the archive the map was read from.</param>
    /// <returns>The data root.</returns>
    /// <exception cref="InvalidOperationException">No install is found at or above the input.</exception>
    internal static string ArenaAutomapRoot(string input)
    {
        return ArenaLevelLibrary.FindDataRoot(input) ??
               throw new InvalidOperationException(
                   "--colors automap draws the game's own automap colors, which need the Arena install around the map " +
                   "(AUTOMAP.IMG and the level's .INF; GLOBAL.BSA or PAL.COL at or above it); none was found for " +
                   input + ".");
    }

    private static Command CreateTextCommand()
    {
        var command = new Command(
            "text",
            CliText.Get("Cli_ClassicCommand_CreateTextCommand_command_Help"));
        var inputArg = new Argument<string>("input")
        {
            Description =
                CliText.Get("Cli_ClassicCommand_CreateTextCommand_inputArg_Help")
        };
        var filterOption = new Option<string?>("--filter", "-f")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateTextCommand_filterOption_Help")
        };
        var sourceOption = new Option<string>("--source", "-s")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateTextCommand_sourceOption_Help"),
            DefaultValueFactory = _ => "all"
        };
        var limitOption = new Option<int>("--limit", "-l")
        {
            Description = CliText.Get("Cli_ClassicCommand_CreateTextCommand_limitOption_Help"),
            DefaultValueFactory = _ => 0
        };

        command.Arguments.Add(inputArg);
        command.Options.Add(filterOption);
        command.Options.Add(sourceOption);
        command.Options.Add(limitOption);
        command.SetAction((parseResult, _) =>
        {
            try
            {
                Run(
                    parseResult.GetValue(inputArg)!,
                    parseResult.GetValue(sourceOption)!,
                    parseResult.GetValue(filterOption),
                    parseResult.GetValue(limitOption));
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException
                                           or NotSupportedException)
            {
                AnsiConsole.MarkupLine("[red]Error:[/] {0}", Markup.Escape(ex.Message));
                return Task.FromResult(1);
            }

            return Task.FromResult(0);
        });
        return command;
    }

    private static void Run(string input, string source, string? filter, int limit)
    {
        if (Array.IndexOf(TextSources, source) < 0)
        {
            throw new InvalidOperationException($"Unknown --source '{source}'. Use {string.Join(", ", TextSources)}.");
        }

        var printed = 0;
        var isFile = File.Exists(input);

        if (isFile)
        {
            if (RedguardRtxFile.IsRtxFile(input))
            {
                RunRedguardText(input, filter, limit, ref printed);
                WriteFooter(printed);
                return;
            }

            if (TryPrintFile(input, filter, limit, ref printed))
            {
                WriteFooter(printed);
                return;
            }
        }
        else if (!Directory.Exists(input))
        {
            throw new FileNotFoundException($"Input not found: {input}", input);
        }

        // A file that reaches this point has a name no single-file reader takes. An Oblivion PSP UMD image (.iso, .chd)
        // is the install itself. A J2ME title is its JAR, so a file the locator detects as an install takes the route
        // of the directory it unpacks to; any other is refused.
        GameProfile profile;
        string root;
        if (isFile)
        {
            profile = OblivionPspDiscInstall(input) ?? PackagedInstall(input);
            root = Path.GetFullPath(input);
        }
        else
        {
            (profile, root) = DetectInstall(Path.GetFullPath(input));
        }

        AnsiConsole.MarkupLine("[bold cyan]{0}[/] — [grey]{1}[/]", profile.Game, Markup.Escape(root));
        AnsiConsole.WriteLine();

        // The games read below from an install directory (Arena, Daggerfall and Redguard from its loose files, Fallout
        // and Fallout 2 through the mount of the install root's DATs) cannot take their route from an archive of it.
        if (isFile && (profile.Game is BethesdaGame.Arena or BethesdaGame.Daggerfall or BethesdaGame.Redguard
                or BethesdaGame.Fallout1 or BethesdaGame.Fallout2))
        {
            throw new NotSupportedException(
                $"'classic text' reads {profile.Game} from its install directory, and '{Path.GetFileName(input)}' " +
                "packages the install as one archive. Extract it and pass the directory.");
        }

        switch (profile.Game)
        {
            case BethesdaGame.Arena:
                RunArena(root, source is "all" or "template", source is "all" or "inf", filter, limit, ref printed);
                break;
            case BethesdaGame.Daggerfall:
                RunDaggerfall(HostPath.ResolveDirectory(root, profile.ClassicLooseRoot), source is "all" or "text",
                    source is "all" or "books", source is "all" or "quests", filter, limit, ref printed);
                break;
            case BethesdaGame.Redguard:
            {
                // Redguard's loose root is the install root (an empty ClassicLooseRoot): joining it as a prefix
                // gave "\ENGLISH.RTX", which Path.Combine takes as rooted, so the directory printed 0 entries. The
                // database is the one SYSTEM.INI names, as the record source reads it: the 1998 demo's ENGDEMO.RTX
                // (it ships no ENGLISH.RTX, so the retail name printed 0 entries there).
                var looseRoot = HostPath.ResolveDirectory(root, profile.ClassicLooseRoot);
                var database = RedguardSystemIni.TextDatabaseName(looseRoot);
                RunRedguardText(
                    HostPath.TryResolveExisting(looseRoot, database) ?? HostPath.Combine(looseRoot, database),
                    filter, limit, ref printed);
                break;
            }
            case BethesdaGame.OblivionPsp:
                // The install's string databases are its text: every source that takes text prints them.
                if (source is "all" or "text")
                {
                    RunOblivionPspText(root, filter, limit, ref printed);
                }

                break;
            case BethesdaGame.OblivionMobile:
                if (source is "all" or "text")
                {
                    using IGameFileSystem install = isFile ? new ArchiveFileSystem(root) : new LooseFileSystem(root);
                    foreach (var table in OblivionMobileRecordSource.ReadLangTables(install))
                    {
                        PrintOblivionMobileTable(table, filter, limit, ref printed);
                        if (limit > 0 && printed >= limit)
                        {
                            break;
                        }
                    }

                    if ((limit <= 0 || printed < limit) && install.TryReadAllBytes("start.txt") is { } bootText)
                    {
                        PrintOblivionMobileBootText(bootText, filter, limit, ref printed);
                    }
                }

                break;
            case BethesdaGame.Shadowkey:
                if (source is "all" or "text")
                {
                    using IGameFileSystem install = isFile ? new ArchiveFileSystem(root) : new LooseFileSystem(root);
                    foreach (var table in ShadowkeyTables)
                    {
                        if (limit > 0 && printed >= limit)
                        {
                            break;
                        }

                        if (install.Exists(table))
                        {
                            PrintShadowkeyTable(install, table, filter, limit, ref printed);
                        }
                    }
                }

                break;
            case BethesdaGame.Fallout1 or BethesdaGame.Fallout2:
                // The install's message files are its text: every source that takes text prints them.
                if (source is "all" or "text")
                {
                    RunFalloutText(profile.Game, root, filter, limit, ref printed);
                }

                break;
            default:
                throw new NotSupportedException(
                    $"'classic text' does not read {profile.Game} yet: its text formats land with its game vertical. " +
                    "Arena, Daggerfall, Redguard, Shadowkey, Oblivion mobile, Oblivion PSP, Fallout and Fallout 2 are supported today.");
        }

        WriteFooter(printed);
    }

    /// <summary>
    ///     Resolves the install a directory belongs to. Markers are install-root relative, and the
    ///     data directory (Daggerfall's ARENA2) is the natural thing to pass, so the parent is
    ///     tried when the directory itself is a profile's loose root.
    /// </summary>
    private static (GameProfile Profile, string Root) DetectInstall(string directory)
    {
        if (ClassicGameLocator.DetectFromDirectory(directory) is { } profile)
        {
            return (profile, directory);
        }

        var parent = Path.GetDirectoryName(directory);
        if (parent is not null
            && ClassicGameLocator.DetectFromDirectory(parent) is { } parentProfile
            && string.Equals(Path.GetFileName(directory), parentProfile.ClassicLooseRoot,
                StringComparison.OrdinalIgnoreCase))
        {
            return (parentProfile, parent);
        }

        throw new InvalidOperationException(
            $"'{directory}' is not a recognizable classic game install (no profile's markers matched).");
    }

    /// <summary>
    ///     The install a single file is: a classic game packaged as one archive, which is how the J2ME titles ship
    ///     (<see cref="ClassicGameLocator.DetectFromArchive" />). Any other file is one the command does not read.
    /// </summary>
    /// <param name="file">An existing file whose name no single-file reader takes.</param>
    /// <returns>The game's profile.</returns>
    /// <exception cref="NotSupportedException">The file is no install; the message says what is read.</exception>
    private static GameProfile PackagedInstall(string file)
    {
        return ClassicGameLocator.DetectFromArchive(file) ??
               throw new NotSupportedException(
                   $"'classic text' does not read '{Path.GetFileName(file)}'. It reads a classic install directory " +
                   "(Arena, Daggerfall, Redguard, Shadowkey, Oblivion mobile, Oblivion PSP, Fallout, Fallout 2), " +
                   "an Oblivion mobile JAR or language table, a Shadowkey string table, an Oblivion PSP UMD image " +
                   "(.iso, .chd), a single TEMPLATE.DAT, CITYTXT, .INF, TEXT.RSC, BOKnnnnn.TXT, .QRC or .QBN file, " +
                   "an Oblivion PSP GR.ARC, .sdb or String.db, or a Redguard .RTX text database (found by its " +
                   "content under any name). An Arena string table is read under those two names only.");
    }

    /// <summary>
    ///     Prints a single file a reader takes by its name, in any case: an Arena <c>.INF</c>, or one of the two Arena
    ///     string tables <c>TEMPLATE.DAT</c> and <c>CITYTXT</c> (the city greetings, same grammar); a Daggerfall
    ///     <c>TEXT.RSC</c>, <c>BOKnnnnn.TXT</c>, <c>.QRC</c> or <c>.QBN</c>; an Oblivion PSP <c>GR.ARC</c> (its string
    ///     databases, named from the pack only) or one string database (<c>.sdb</c>, <c>String.db</c>; no names), each
    ///     only when its first bytes are Oblivion PSP's (a pack, or the version word 2), so another game's file under
    ///     those names keeps the refusal by name. Shadowkey takes its six named localized string tables. Oblivion
    ///     mobile takes its chapter tables or a structurally valid positional lang.dat.
    ///     Otherwise the name decides and the content is never
    ///     sniffed: a string table under another name is not read, because reading every unknown name as one is what
    ///     printed a JAR's compressed bytes as text.
    /// </summary>
    /// <returns>False when no reader takes the name: nothing was read or printed.</returns>
    private static bool TryPrintFile(string input, string? filter, int limit, ref int printed)
    {
        var name = Path.GetFileName(input);
        if (name.Equals("start.txt", StringComparison.OrdinalIgnoreCase))
        {
            PrintOblivionMobileBootText(File.ReadAllBytes(input), filter, limit, ref printed);
        }
        else if (OblivionMobileLang.IsTableFileName(name))
        {
            var bytes = File.ReadAllBytes(input);
            OblivionMobileLang table;
            try
            {
                table = name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
                    ? OblivionMobileLang.Parse(bytes, name)
                    : OblivionMobileLang.ParseBinary(bytes, name);
            }
            catch (InvalidDataException) when (name.Equals(OblivionMobileLang.SingleTableFileName, StringComparison.OrdinalIgnoreCase))
            {
                // Redguard and Fallout Tactics also ship an unrelated lang.dat.
                return false;
            }

            PrintOblivionMobileTable(table, filter, limit, ref printed);
        }
        else if (ShadowkeyTables.Contains(name, StringComparer.OrdinalIgnoreCase))
        {
            using var directory = new LooseFileSystem(Path.GetDirectoryName(Path.GetFullPath(input))!);
            PrintShadowkeyTable(directory, name, filter, limit, ref printed);
        }
        else if (name.EndsWith(".INF", StringComparison.OrdinalIgnoreCase))
        {
            // A loose .INF is plaintext, but one the user extracted from GLOBAL.BSA is not.
            var bytes = File.ReadAllBytes(input);
            var inf = ArenaInfFile.Parse(bytes, name, ArenaInfFile.IsProbablyEncrypted(bytes));
            PrintInf(inf, filter, limit, ref printed);
        }
        else if (name.Equals(DaggerfallTextFile.FileName, StringComparison.OrdinalIgnoreCase))
        {
            PrintTextRecords(DaggerfallTextFile.Parse(File.ReadAllBytes(input)), filter, limit, ref printed);
        }
        else if (DaggerfallBookFile.IsBookFileName(name))
        {
            PrintBook(DaggerfallBookFile.Parse(File.ReadAllBytes(input), name), filter, limit, ref printed);
        }
        else if (name.EndsWith(".QRC", StringComparison.OrdinalIgnoreCase))
        {
            PrintQuest(
                DaggerfallQuestFile.Create(Path.GetFileNameWithoutExtension(name), File.ReadAllBytes(input), null),
                filter, ref printed);
        }
        else if (name.EndsWith(".QBN", StringComparison.OrdinalIgnoreCase))
        {
            PrintQuestProgram(input, filter, ref printed);
        }
        else if (name.Equals("TEMPLATE.DAT", StringComparison.OrdinalIgnoreCase) ||
                 name.Equals("CITYTXT", StringComparison.OrdinalIgnoreCase))
        {
            PrintTemplate(ArenaTemplateDat.Parse(File.ReadAllBytes(input)), filter, limit, ref printed);
        }
        else if (name.Equals(Path.GetFileName(OblivionPspPackSource.InstallPath), StringComparison.OrdinalIgnoreCase)
                 && OblivionPspArchive.TryProbe(input))
        {
            using var pack = OblivionPspPackSource.OpenFile(input);
            PrintOblivionPspPack(pack, filter, limit, ref printed);
        }
        else if (OblivionPspStringDatabases.IsStringMemberName(name) && IsOblivionPspDatabaseFile(input))
        {
            PrintOblivionPspDatabase(input, filter, limit, ref printed);
        }
        else
        {
            return false;
        }

        return true;
    }

    /// <summary>
    ///     The profile of a file that is an Oblivion PSP UMD image (an <c>.iso</c>, or the <c>.chd</c> the corpus stores):
    ///     such an image is the install itself (<see cref="ClassicSourceProbe.TryDetectDiscInstall" />). Null for any other
    ///     file, the disc images of other games included, which keep the route they had.
    /// </summary>
    private static GameProfile? OblivionPspDiscInstall(string file)
    {
        return ClassicSourceProbe.TryDetectDiscInstall(file).Profile is { Game: BethesdaGame.OblivionPsp } profile
            ? profile
            : null;
    }

    /// <summary>
    ///     Prints the texts of an Oblivion PSP install, an extracted UMD tree or its image. The pack is opened as the
    ///     install's, so its keys are named from the pack and the install's boot file.
    /// </summary>
    /// <exception cref="InvalidDataException">
    ///     No pack (a guard: the install markers include the pack), or none of its string databases reads.
    /// </exception>
    private static void RunOblivionPspText(string root, string? filter, int limit, ref int printed)
    {
        using var pack = OblivionPspPackSource.OpenInstall(ArchiveReader.Opener, root)
                         ?? throw new InvalidDataException(
                             $"'{Path.GetFileName(Path.TrimEndingDirectorySeparator(root))}' holds no " +
                             $"{OblivionPspPackSource.InstallPath}.");
        PrintOblivionPspPack(pack, filter, limit, ref printed);
    }

    /// <summary>
    ///     Prints an Oblivion PSP pack's string databases: a header for the database read (the member, its keys and heap
    ///     strings, how many keys are named and where the names come from), one line per other string member with its
    ///     status, then one line per key in table order. A pack without a string member says so; a pack none of whose
    ///     string members reads prints their statuses and fails.
    /// </summary>
    /// <exception cref="InvalidDataException">No string database of the pack reads.</exception>
    private static void PrintOblivionPspPack(OblivionPspPackSource pack, string? filter, int limit, ref int printed)
    {
        // The command's action drops its token, so the name scan of the whole pack and the boot file runs to its end.
        var databases = OblivionPspStringDatabases.Load(pack, CancellationToken.None);
        var packName = Path.GetFileName(pack.PackPath);
        if (databases.Members.Count == 0)
        {
            AnsiConsole.MarkupLine("[grey]{0} holds no string database.[/]", Markup.Escape(packName));
            return;
        }

        if (databases.Read is not { } database || databases.Names is not { } names)
        {
            foreach (var member in databases.Members)
            {
                AnsiConsole.MarkupLine("{0}: [grey]{1}[/]", Markup.Escape(member.Entry.Name),
                    Markup.Escape(member.Status));
            }

            throw new InvalidDataException(
                $"no string database of {packName} reads; the lines above give each one's status.");
        }

        var readMember = databases.Members.FirstOrDefault(
            static member => member.State == OblivionPspStringMemberState.Read);
        var readName = readMember?.Entry.Name ?? database.Name;
        // A table without keys is not searched for names, so no scope is stated for it.
        var namesClause = database.Entries.Count == 0
            ? "no key to name"
            : string.Create(CultureInfo.InvariantCulture,
                $"{names.NamedKeys} named ({OblivionPspStringDatabases.ScopeOf(names)})");
        WriteOblivionPspHeader(readName, database, namesClause);
        foreach (var member in databases.Members)
        {
            if (member.State != OblivionPspStringMemberState.Read)
            {
                AnsiConsole.MarkupLine("{0}: [grey]{1}[/]", Markup.Escape(member.Entry.Name),
                    Markup.Escape(member.Status));
            }
        }

        PrintOblivionPspKeys(database, names, filter, limit, ref printed);
    }

    /// <summary>
    ///     Prints one string database file given by its name (<c>.sdb</c>, <c>String.db</c>): its keys without names, as
    ///     there is no pack or boot file to search. The reader refuses a file over its size bound before reading it.
    /// </summary>
    private static void PrintOblivionPspDatabase(string path, string? filter, int limit, ref int printed)
    {
        OblivionPspStringDatabase database;
        try
        {
            database = OblivionPspStringDatabase.ReadFile(path);
        }
        catch (InvalidDataException refusal)
        {
            // The name and the version word took this route; the refusal says what the name is read as.
            throw new InvalidDataException(
                refusal.Message + " 'classic text' reads a .sdb or String.db as an Oblivion PSP string database only.",
                refusal);
        }

        WriteOblivionPspHeader(Path.GetFileName(path), database,
            "no names (a database read alone has no pack or boot file to search)");
        PrintOblivionPspKeys(database, null, filter, limit, ref printed);
    }

    /// <summary>
    ///     Whether a file named like a string database opens with the version word every Oblivion PSP database holds (2).
    ///     Another game's file under that name (Fallout: Brotherhood of Steel's <c>.sdb</c> databases open with 1499) does
    ///     not, and keeps the refusal by name it had before this route; so does a file that cannot be opened.
    /// </summary>
    private static bool IsOblivionPspDatabaseFile(string path)
    {
        Span<byte> head = stackalloc byte[4];
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return stream.ReadAtLeast(head, head.Length, false) == head.Length
                   && BinaryPrimitives.ReadUInt32LittleEndian(head) == OblivionPspStringDatabase.Version;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A file that cannot be opened is not shown to be Oblivion PSP's: it keeps the refusal by name.
            return false;
        }
    }

    /// <summary>
    ///     Writes a string database's header, the member's name, two spaces, then <c>{n} keys, {t} heap strings, </c> and
    ///     the names clause (numbers in the invariant culture, no group separator); and, for a table whose keys do not rise
    ///     (the June 2006 <c>String.db</c>), a line that says so.
    /// </summary>
    private static void WriteOblivionPspHeader(string memberName, OblivionPspStringDatabase database, string namesClause)
    {
        AnsiConsole.MarkupLine("[bold]{0}[/]  [grey]{1}[/]", Markup.Escape(memberName),
            Markup.Escape(string.Create(CultureInfo.InvariantCulture,
                $"{database.Entries.Count} keys, {database.HeapStrings} heap strings, {namesClause}")));
        if (database.KeyOrder == OblivionPspKeyOrder.Stored)
        {
            AnsiConsole.MarkupLine("[grey]keys in stored order[/]");
        }
    }

    /// <summary>
    ///     One line per key in table order: the key's eight hex digits, the id name when exactly one stored name gives the
    ///     key, and the text with backslash, CR, LF and the other control units escaped, so one text is one line.
    ///     <c>--filter</c> matches the hex digits, the name or the text as stored, ignoring case.
    /// </summary>
    private static void PrintOblivionPspKeys(OblivionPspStringDatabase database, OblivionPspStringNames? names,
        string? filter, int limit, ref int printed)
    {
        foreach (var entry in database.Entries)
        {
            if (limit > 0 && printed >= limit)
            {
                break;
            }

            var key = entry.Key.ToString("X8", CultureInfo.InvariantCulture);
            var name = names?.For(entry.Key)?.Name;
            if (filter is not null && !Matches(key, filter) && !Matches(name, filter) && !Matches(entry.Text, filter))
            {
                continue;
            }

            var text = Markup.Escape(OblivionPspStringDatabase.Escape(entry.Text));
            if (name is null)
            {
                AnsiConsole.MarkupLine("[cyan]{0}[/]: {1}", key, text);
            }
            else
            {
                AnsiConsole.MarkupLine("[cyan]{0}[/] {1}: {2}", key, Markup.Escape(name), text);
            }

            printed++;
        }
    }

    /// <summary>
    ///     Prints the message files of a Fallout or Fallout 2 install (<see cref="FalloutTextDump" />: every
    ///     <c>.MSG</c> of a folder under <c>TEXT\ENGLISH</c>, the winning copy through the install's mount, in path
    ///     order). For each file its path, how many entries it holds and the layer its copy comes from; then one line
    ///     per entry: its label (the number, a repeated number's later copies <c>100 (2nd)</c>, and an entry's speech
    ///     field beside it, <c>101, speech tw_101</c>), two spaces and its text, the text's further stored lines
    ///     indented beneath it. <c>--filter</c> prints every entry of a file whose path holds it, else the entries
    ///     whose label, speech field or text holds it, ignoring case; a file with no entry printed prints nothing. A
    ///     file no layer reads prints its path and says so, and counts as no entry.
    /// </summary>
    private static void RunFalloutText(BethesdaGame game, string root, string? filter, int limit, ref int printed)
    {
        using var install = FalloutScriptInstall.Open(game, root);
        foreach (var file in FalloutTextDump.Files(install, CancellationToken.None))
        {
            if (limit > 0 && printed >= limit)
            {
                break;
            }

            PrintFalloutMessages(file, filter, limit, ref printed);
        }
    }

    /// <summary>One message file of a Fallout install, as <see cref="RunFalloutText" /> prints it.</summary>
    private static void PrintFalloutMessages(FalloutTextDumpFile file, string? filter, int limit, ref int printed)
    {
        // The filter the entries are matched by: none when there is none or the file's path holds it.
        var lineFilter = filter is not null && !file.PathMatches(filter) ? filter : null;
        if (file.Lines is not { } lines)
        {
            if (lineFilter is null)
            {
                AnsiConsole.MarkupLine("[bold]{0}[/]  [grey]{1}[/]", Markup.Escape(file.Path),
                    Markup.Escape(CliText.Get("Cli_ClassicText_FalloutNotRead")));
            }

            return;
        }

        var wroteHeader = false;
        foreach (var line in lines)
        {
            if (limit > 0 && printed >= limit)
            {
                return;
            }

            if (lineFilter is not null && !line.Matches(lineFilter))
            {
                continue;
            }

            if (!wroteHeader)
            {
                AnsiConsole.MarkupLine("[bold]{0}[/]  [grey]{1}[/]", Markup.Escape(file.Path),
                    Markup.Escape(CliText.Format("Cli_ClassicText_FalloutFile", lines.Count, file.Layer)));
                wroteHeader = true;
            }

            var label = line.Speech.Length > 0
                ? CliText.Format("Cli_ClassicText_FalloutSpeech", line.Number, line.Speech)
                : line.Number;
            var stored = line.Text.Split('\n');
            AnsiConsole.MarkupLine("  [yellow]{0}[/]  {1}", Markup.Escape(label),
                Markup.Escape(stored[0].TrimEnd('\r')));
            foreach (var more in stored.Skip(1))
            {
                AnsiConsole.MarkupLine("    {0}", Markup.Escape(more.TrimEnd('\r')));
            }

            printed++;
        }
    }

    private static void RunArena(string root, bool wantTemplate, bool wantInf, string? filter, int limit,
        ref int printed)
    {
        if (wantTemplate)
        {
            var templatePath = Path.Combine(root, "TEMPLATE.DAT");
            if (File.Exists(templatePath))
            {
                PrintTemplate(ArenaTemplateDat.Parse(File.ReadAllBytes(templatePath)), filter, limit, ref printed);
            }
        }

        if (wantInf && (limit == 0 || printed < limit))
        {
            foreach (var (name, plain) in ArenaRecordSource.EnumerateInfFiles(root))
            {
                if (limit > 0 && printed >= limit)
                {
                    break;
                }

                PrintInf(ArenaInfFile.ParseText(Encoding.Latin1.GetString(plain), name),
                    filter, limit, ref printed);
            }
        }
    }

    /// <summary>
    ///     Redguard's text is one database, <c>ENGLISH.RTX</c> (the 1998 demo's <c>ENGDEMO.RTX</c>, the name its
    ///     <c>SYSTEM.INI</c> gives): every line keyed by the 4-character label the scripts use, most of them voiced.
    ///     Printed in file order as <c>tag  text</c>, with the voice's rate and length when there is one;
    ///     <c>--filter</c> matches the tag or the text.
    /// </summary>
    private static void RunRedguardText(string path, string? filter, int limit, ref int printed)
    {
        if (!File.Exists(path))
        {
            return;
        }

        using var database = RedguardRtxFile.Open(path);
        AnsiConsole.MarkupLine("[bold]{0}[/] — [grey]{1:N0} records, {2:N0} voiced[/]",
            Markup.Escape(database.Name), database.Entries.Count, database.Entries.Count(e => e.IsVoiced));

        foreach (var entry in database.Entries)
        {
            if (limit > 0 && printed >= limit)
            {
                break;
            }

            if (filter is not null &&
                !entry.Text.Contains(filter, StringComparison.OrdinalIgnoreCase) &&
                !entry.Tag.Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var voice = entry.Sound is { } sound
                ? string.Create(CultureInfo.InvariantCulture,
                    $"  [grey]({sound.SampleRate} Hz, {sound.DurationSeconds:F1}s)[/]")
                : string.Empty;
            AnsiConsole.MarkupLine("[cyan]{0}[/]  {1}{2}", Markup.Escape(entry.Tag), Markup.Escape(entry.Text), voice);
            printed++;
        }
    }

    private static void RunDaggerfall(string dataRoot, bool wantText, bool wantBooks, bool wantQuests, string? filter,
        int limit, ref int printed)
    {
        if (wantQuests)
        {
            var opcodes = DaggerfallQbnOpcodes.ForDataRoot(dataRoot);
            var names = DaggerfallQuestFile.EnumerateNames(dataRoot);

            // What each quest refers to is named from the install's own files, read once for every quest (the owner's
            // ruling of 2026-11-23: the printout lists the references with the text).
            var references = names.Count > 0
                ? DaggerfallQuestReferenceIndex.ForDataRoot(ArchiveReader.Opener, dataRoot)
                : null;
            foreach (var name in names)
            {
                if (limit > 0 && printed >= limit)
                {
                    break;
                }

                PrintQuest(DaggerfallQuestFile.Load(dataRoot, name, opcodes), filter, ref printed, references);
            }
        }

        if (wantText)
        {
            var textPath = Path.Combine(dataRoot, DaggerfallTextFile.FileName);
            if (File.Exists(textPath))
            {
                PrintTextRecords(DaggerfallTextFile.Parse(File.ReadAllBytes(textPath)), filter, limit, ref printed);
            }
        }

        if (wantBooks && (limit == 0 || printed < limit))
        {
            var booksDirectory = Path.Combine(dataRoot, "BOOKS");
            if (!Directory.Exists(booksDirectory))
            {
                return;
            }

            var bookPaths = Directory.EnumerateFiles(booksDirectory)
                .Where(p => DaggerfallBookFile.IsBookFileName(Path.GetFileName(p)))
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase);
            foreach (var path in bookPaths)
            {
                if (limit > 0 && printed >= limit)
                {
                    break;
                }

                PrintBook(DaggerfallBookFile.Parse(File.ReadAllBytes(path), Path.GetFileName(path)), filter, limit,
                    ref printed);
            }
        }
    }

    /// <summary>
    ///     One quest's text: a header summarizing its program, then each message the filter keeps (all of them when the
    ///     quest's name matches). With the install's <paramref name="references" />, the values the program points at
    ///     follow the text, each led by the record's display name (<see cref="DaggerfallQuestView.ReferenceLines" />):
    ///     the places, people, sounds, movies and quests it refers to. A quest no message of which is kept (one without
    ///     text included) prints nothing.
    /// </summary>
    private static void PrintQuest(DaggerfallQuestFile quest, string? filter, ref int printed,
        DaggerfallQuestReferenceIndex? references = null)
    {
        var messages = (quest.Text?.Records ?? [])
            .Where(r => filter is null || r.Subrecords.Any(s => Matches(s, filter)) || Matches(quest.Name, filter))
            .ToList();
        if (messages.Count == 0)
        {
            return;
        }

        var program = quest.Compiled.Length > 0 ? " (not decoded)" : string.Empty;
        if (quest.Program is { } decoded)
        {
            program = " (" + DaggerfallQbnDumpWriter.Summarize(decoded) + ")";
        }
        else if (quest.Program1995 is { } demo)
        {
            program = string.Create(CultureInfo.InvariantCulture, $" (1995 demo, {demo.Actions.Count} actions)");
        }

        AnsiConsole.MarkupLine("[bold]{0}[/] [grey]{1} message(s), {2:N0}-byte QBN{3}[/]",
            Markup.Escape(quest.Name), quest.Text?.Records.Count ?? 0, quest.Compiled.Length, Markup.Escape(program));
        foreach (var record in messages)
        {
            AnsiConsole.MarkupLine("  [yellow]#{0}[/]", record.Id);
            foreach (var line in record.Text.Split('\n'))
            {
                AnsiConsole.MarkupLine("    {0}", Markup.Escape(line));
            }
        }

        if (references is not null && (quest.Program is not null || quest.Program1995 is not null))
        {
            var lines = quest.Program1995 is { } demoProgram
                ? DaggerfallQbn1995Listing.ReferenceLines(quest, demoProgram)
                : DaggerfallQuestView.Build(quest, references).ReferenceLines();
            if (lines.Count > 0)
            {
                AnsiConsole.MarkupLine("  [yellow]references ({0})[/]", lines.Count);
                foreach (var line in lines)
                {
                    AnsiConsole.MarkupLine("    {0}", Markup.Escape(line));
                }
            }
        }

        printed++;
    }

    /// <summary>
    ///     A single <c>.QBN</c>: its decoded quest program (<see cref="DaggerfallQbnDumpWriter" />), named through the
    ///     <c>.QRC</c> of the same name beside it and decoded with the COUNT.DAT beside it, else the baked 1.07 table;
    ///     the values it points at are named from the files beside it (MAPS.BSA, FACTION.TXT, DAGGER.SND, the VID and
    ///     quest files: <see cref="DaggerfallQuestReferenceIndex" />). <c>--filter</c> keeps the listing when the
    ///     quest's name or any of its lines matches. Printed as plain text.
    /// </summary>
    private static void PrintQuestProgram(string path, string? filter, ref int printed)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".";
        var quest = DaggerfallQuestFile.Load(directory, Path.GetFileNameWithoutExtension(path),
            DaggerfallQbnOpcodes.ForDataRoot(directory));
        var references = DaggerfallQuestReferenceIndex.ForDataRoot(ArchiveReader.Opener, directory);
        var lines = DaggerfallQbnDumpWriter.Write(quest, references: references).TrimEnd('\n').Split('\n');
        if (filter is not null && !Matches(quest.Name, filter) && !Array.Exists(lines, line => Matches(line, filter)))
        {
            return;
        }

        foreach (var line in lines)
        {
            AnsiConsole.WriteLine(line);
        }

        printed++;
    }

    private static void PrintTextRecords(DaggerfallTextFile text, string? filter, int limit, ref int printed)
    {
        var wroteHeader = false;
        foreach (var record in text.Records)
        {
            if (limit > 0 && printed >= limit)
            {
                return;
            }

            var matches = record.Subrecords.Where(s => Matches(s, filter)).ToList();
            if (matches.Count == 0 && !Matches(record.Id.ToString(CultureInfo.InvariantCulture), filter))
            {
                continue;
            }

            if (!wroteHeader)
            {
                AnsiConsole.MarkupLine("[bold]{0}[/]", DaggerfallTextFile.FileName);
                wroteHeader = true;
            }

            AnsiConsole.MarkupLine("  [yellow]#{0}[/] [grey]{1} variant(s)[/]", record.Id, record.Subrecords.Count);
            foreach (var variant in filter is null ? record.Subrecords : matches)
            {
                foreach (var line in variant.Split('\n'))
                {
                    AnsiConsole.MarkupLine("    {0}", Markup.Escape(line));
                }
            }

            printed++;
        }
    }

    private static void PrintBook(DaggerfallBookFile book, string? filter, int limit, ref int printed)
    {
        if (limit > 0 && printed >= limit)
        {
            return;
        }

        var headerMatches = Matches(book.Title, filter) || Matches(book.Author, filter) || Matches(book.Name, filter);
        var pages = book.PageTexts
            .Select((pageText, index) => (Index: index, Text: pageText))
            .Where(p => headerMatches || Matches(p.Text, filter))
            .ToList();
        if (pages.Count == 0)
        {
            return;
        }

        AnsiConsole.MarkupLine("[bold]{0}[/] — [yellow]{1}[/] [grey]by {2}{3}, {4} page(s)[/]",
            Markup.Escape(book.Name), Markup.Escape(book.Title), Markup.Escape(book.Author),
            book.IsNaughty ? ", naughty" : string.Empty, book.Pages.Count);
        foreach (var (index, pageText) in pages)
        {
            AnsiConsole.MarkupLine("  [grey]page {0}[/]", index + 1);
            foreach (var line in pageText.Split('\n'))
            {
                AnsiConsole.MarkupLine("    {0}", Markup.Escape(line));
            }
        }

        printed++;
    }

    private static void PrintTemplate(ArenaTemplateDat template, string? filter, int limit, ref int printed)
    {
        var wroteHeader = false;
        foreach (var entry in template.Entries)
        {
            if (limit > 0 && printed >= limit)
            {
                return;
            }

            var matches = entry.Values.Where(v => Matches(v, filter)).ToList();
            if (matches.Count == 0 && !Matches(entry.DisplayKey, filter))
            {
                continue;
            }

            if (!wroteHeader)
            {
                AnsiConsole.MarkupLine("[bold]TEMPLATE.DAT[/]");
                wroteHeader = true;
            }

            var label = entry.Copy > 0 ? $"{entry.DisplayKey} (tileset copy {entry.Copy})" : entry.DisplayKey;
            AnsiConsole.MarkupLine("  [yellow]{0}[/] [grey]{1} value(s)[/]", Markup.Escape(label), entry.Values.Count);
            foreach (var value in filter is null ? entry.Values : matches)
            {
                AnsiConsole.MarkupLine("    {0}", Markup.Escape(Collapse(value)));
            }

            printed++;
        }
    }

    private static void PrintInf(ArenaInfFile inf, string? filter, int limit, ref int printed)
    {
        var wroteHeader = false;
        foreach (var text in inf.Texts)
        {
            if (limit > 0 && printed >= limit)
            {
                return;
            }

            var body = text.Text ?? text.Riddle?.Riddle;
            if (body is null && text.KeyId is null)
            {
                continue;
            }

            if (!Matches(body, filter) && !Matches(inf.Name, filter))
            {
                continue;
            }

            if (!wroteHeader)
            {
                AnsiConsole.MarkupLine("[bold]{0}[/]", Markup.Escape(inf.Name));
                wroteHeader = true;
            }

            var tags = new List<string>();
            if (text.KeyId is { } key)
            {
                tags.Add($"key +{key}");
            }

            if (text.Riddle is not null)
            {
                tags.Add("riddle");
            }

            if (text.DisplayedOnce)
            {
                tags.Add("once");
            }

            var suffix = tags.Count > 0 ? $" [grey]({string.Join(", ", tags)})[/]" : string.Empty;
            AnsiConsole.MarkupLine("  [yellow]*TEXT {0}[/]{1}", text.Id, suffix);

            if (body is not null)
            {
                foreach (var line in body.Split('\n'))
                {
                    AnsiConsole.MarkupLine("    {0}", Markup.Escape(line));
                }
            }

            if (text.Riddle is { } riddle)
            {
                if (riddle.Answers.Count > 0)
                {
                    AnsiConsole.MarkupLine("    [grey]answers:[/] {0}",
                        Markup.Escape(string.Join(" | ", riddle.Answers.Select(a => a.Trim()))));
                }

                if (riddle.Correct.Length > 0)
                {
                    AnsiConsole.MarkupLine("    [green]correct:[/] {0}", Markup.Escape(Collapse(riddle.Correct)));
                }

                if (riddle.Wrong.Length > 0)
                {
                    AnsiConsole.MarkupLine("    [red]wrong:[/] {0}", Markup.Escape(Collapse(riddle.Wrong)));
                }
            }

            printed++;
        }
    }

    /// <summary>Prints each matching boot prompt with its zero-based position in start.txt.</summary>
    private static void PrintOblivionMobileBootText(byte[] bytes, string? filter, int limit, ref int printed)
    {
        const string name = "start.txt";
        var strings = OblivionMobileLang.ParseStartText(bytes, name);
        for (var index = 0; index < strings.Count && (limit <= 0 || printed < limit); index++)
        {
            var key = $"BOOT_{index:D2}";
            var text = strings[index];
            if (Matches(name, filter) || Matches(key, filter) || Matches(text, filter))
            {
                AnsiConsole.MarkupLine("[grey]{0}[/] [cyan]{1}[/]  {2}", name, key,
                    Markup.Escape(OblivionPspStringDatabase.Escape(text)));
                printed++;
            }
        }
    }

    /// <summary>Prints each matching string with the language filename and its zero-based Records lookup key.</summary>
    private static void PrintOblivionMobileTable(OblivionMobileLang table, string? filter, int limit, ref int printed)
    {
        var matchesTable = Matches(table.Name, filter);
        foreach (var entry in table.Strings)
        {
            if (limit > 0 && printed >= limit)
            {
                break;
            }

            var key = OblivionMobileRecordSource.TextEditorId(table.Index, entry.Id);
            if (matchesTable || Matches(key, filter) || Matches(entry.Text, filter))
            {
                AnsiConsole.MarkupLine("[grey]{0}[/] [cyan]{1}[/]  {2}", Markup.Escape(table.Name), key,
                    Markup.Escape(OblivionPspStringDatabase.Escape(entry.Text)));
                printed++;
            }
        }
    }

    private static void PrintShadowkeyTable(IGameFileSystem install, string name, string? filter, int limit, ref int printed)
    {
        var read = install.TryReadAllBytesBounded(name, ShadowkeyStringRecords.MaximumTableBytes)
            ?? throw new InvalidDataException($"'{name}' could not be read within the {ShadowkeyStringRecords.MaximumTableBytes}-byte string-table limit.");
        var table = ShadowkeyStringTable.Parse(read.Data, name);
        var matchesTable = Matches(name, filter);
        for (var id = 0; id < table.Strings.Count && (limit <= 0 || printed < limit); id++)
        {
            var key = ShadowkeyStringRecords.EditorIdOf(id);
            var value = table.Strings[id];
            if (matchesTable || Matches(key, filter) || Matches(value, filter))
            {
                AnsiConsole.MarkupLine("[grey]{0}[/] [cyan]{1}[/]  {2}", Markup.Escape(name), key,
                    Markup.Escape(OblivionPspStringDatabase.Escape(value)));
                printed++;
            }
        }
    }

    private static void WriteFooter(int printed)
    {
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[grey]{0} entr{1} shown.[/]", printed, printed == 1 ? "y" : "ies");
    }

    private static bool Matches(string? value, string? filter)
    {
        return filter is null ||
               (value is not null && value.Contains(filter, StringComparison.OrdinalIgnoreCase));
    }

    private static string Collapse(string value)
    {
        return value.Replace('\n', ' ').Replace('\r', ' ').Trim();
    }
}

/// <summary>How <c>classic map export</c> draws an Arena map.</summary>
/// <param name="Diagnostic">Whether the FLOR, MAP1 and MAP2 planes are drawn in hues (<c>--colors diagnostic</c>).</param>
/// <param name="ThinWalls">Whether the top view strokes its thin walls and passage outlines (<c>--thin-walls on</c>).</param>
internal sealed record ArenaMapExportStyle(bool Diagnostic, bool ThinWalls)
{
    /// <summary>Whether the game's own automap is drawn instead (<c>--colors automap</c>).</summary>
    public bool Automap { get; init; }

    /// <summary>
    ///     The <c>--colors</c> value as given (bos-map-layers): Brotherhood of Steel reads it whole, and Arena refuses its
    ///     <c>lighting</c>, <c>height</c> and <c>all</c>.
    /// </summary>
    public string Colors { get; init; } = "textures";
}
