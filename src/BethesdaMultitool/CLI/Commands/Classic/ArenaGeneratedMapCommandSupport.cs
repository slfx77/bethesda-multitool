using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Globalization;
using BethesdaMultitool.CLI.Rendering.Map;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Classic;

/// <summary>
///     <c>classic map export &lt;ARENA dir&gt; --location NAME</c>: generates a city location the way the
///     game does (<see cref="ArenaWorldGenerator" />, every table read from the install's executable)
///     and writes its textured top view through the .INF the generator chose, read over the generated
///     planes as the world viewer's 3D view reads them (<see cref="ArenaMapRenderer.RenderGeneratedTopView" />;
///     <c>--colors diagnostic</c> writes its three planes in hues instead, <c>--colors automap</c> the game's own automap,
///     <see cref="ArenaMapRenderer.RenderGeneratedAutomap" />), its wilderness grid as one image
///     in hues, and the four city quarters as the WILD001..WILD004.RMD files the game writes when the
///     player leaves.
/// </summary>
internal static class ArenaGeneratedMapCommandSupport
{
    /// <summary>The highest region weather value.</summary>
    private const int MaxWeather = 7;

    /// <summary>Generates and writes one city location.</summary>
    /// <param name="input">The ARENA directory, or a path inside it.</param>
    /// <param name="location">A CITYDATA name, or province:local.</param>
    /// <param name="weather">The region weather, 0 to 7, which picks the .INF.</param>
    /// <param name="outputDir">The output directory.</param>
    /// <param name="scale">The <c>--scale</c> value, or null (the top view's automatic scale, else 4).</param>
    /// <param name="arena">How the map is drawn.</param>
    public static void Export(string input, string location, int weather, string outputDir, int? scale,
        ArenaMapExportStyle arena)
    {
        ArgumentNullException.ThrowIfNull(arena);
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(location);
        if (weather is < 0 or > MaxWeather)
        {
            throw new InvalidOperationException($"--weather takes 0 to {MaxWeather}; got {weather}.");
        }

        var root = ArenaLevelLibrary.FindDataRoot(input)
                   ?? throw new InvalidOperationException($"No Arena data directory (GLOBAL.BSA) at or above {input}.");
        using var world = ArenaWorldGenerator.Open(ArchiveReader.Opener, root);
        var target = world.FindLocation(location)
                     ?? throw new InvalidOperationException(
                         $"No location '{location}' in {ArenaWorldGenerator.CityDataName} (give a name or province:local).");
        if (!target.IsCity)
        {
            throw new InvalidOperationException(
                $"{target.Name} is a dungeon; the game loads {world.DungeonMifName(target)}, which exports as a .MIF.");
        }

        var city = world.GenerateCity(target, new ArenaCityGenerationOptions { RegionWeather = weather });
        var stem = FileStem(city.Name);
        var level = city.ToLevel();
        var hueScale = scale ?? ArenaMapRenderer.DiagnosticScale;
        var layers = new List<ArenaMapRenderer.RenderedLayer>();
        if (arena.Diagnostic)
        {
            layers.AddRange(ArenaMapRenderer.RenderPlanes(level.Planes, stem, outputDir, hueScale));
        }
        else if (arena.Automap)
        {
            layers.Add(ArenaMapRenderer.RenderGeneratedAutomap(level, stem, world.Library, outputDir, scale));
        }
        else
        {
            var generated = new ArenaSceneGeneratedLevel(ArenaWorldIds.City(target.Province, target.Local),
                nameof(ArenaWorldDocumentKind.City), target.Province, target.Local, null, 0, city.Name, level.InfName,
                level.Planes, level.Kind, null);
            layers.Add(ArenaMapRenderer.RenderGeneratedTopView(generated, stem, root, outputDir, scale,
                arena.ThinWalls));
        }

        if (city.WildernessGrid is { } grid)
        {
            var cells = grid.Select(b => (ushort)b).ToArray();
            layers.Add(ArenaMapRenderer.RenderGrid(cells, ArenaWildernessGrid.Size, ArenaWildernessGrid.Size, stem,
                "WILDGRID", outputDir, hueScale));
        }

        var written = new List<string>();
        for (var i = 0; i < city.QuarterFiles.Count; i++)
        {
            var path = Path.Combine(outputDir, world.Tables.WildernessChunkName(i + 1).ToUpperInvariant());
            File.WriteAllBytes(path, city.QuarterFiles[i]);
            written.Add(path);
        }

        PrintSummary(world, target, city);
        AnsiConsole.MarkupLine("[green]Wrote {0} image(s) and {1} city quarter(s)[/]", layers.Count, written.Count);
        foreach (var layer in layers)
        {
            AnsiConsole.MarkupLine("  {0}  [grey]{1} {2}x{3}, {4}[/]", Markup.Escape(layer.Path),
                Markup.Escape(layer.Layer), layer.Width, layer.Height, Markup.Escape(layer.Report ??
                    string.Create(CultureInfo.InvariantCulture, $"{layer.DistinctVoxels} distinct id(s)")));
        }

        foreach (var path in written)
        {
            AnsiConsole.MarkupLine("  {0}", Markup.Escape(path));
        }
    }

    private static void PrintSummary(ArenaWorldGenerator world, ArenaWorldLocation target, ArenaGeneratedCity city)
    {
        var record = city.Record;
        var template = city.Template;
        var table = new Table().Border(TableBorder.Rounded).AddColumn("Field").AddColumn("Value");
        table.AddRow("Location", Markup.Escape($"{city.Name} ({target.Id}, {template.Type})"));
        table.AddRow("Executable", Markup.Escape($"{Path.GetFileName(world.ExecutablePath)} ({world.Tables.Build.Name})"));
        table.AddRow("Skeleton", Markup.Escape(
            $"{template.SkeletonName}{(template.Coastal ? ", coastal" : string.Empty)}, start ({template.StartColumn}, {template.StartRow})"));
        table.AddRow("City seed", record.CitySeed.ToString("X8", CultureInfo.InvariantCulture));
        table.AddRow("World", $"global ({record.GlobalX}, {record.GlobalY}), climate {record.Climate}"
                              + (record.ClimateFallbackStep > 0 ? $" (water fallback, ring {record.ClimateFallbackStep})" : string.Empty));
        table.AddRow(".INF", Markup.Escape($"{city.CityInfName} (wilderness {city.WildernessInfName}), weather byte {city.InfWeatherByte:X2}"));
        table.AddRow("Blocks", city.Plan is null
            ? "none (the Imperial City has no plan)"
            : $"{city.Plan.Blocks.Count(b => b is not null)} on a {city.Plan.Dimension}x{city.Plan.Dimension} plan, {city.RandomCalls} draws");
        var counts = city.Buildings.Counts;
        table.AddRow("Buildings", $"{counts.Taverns} tavern(s), {counts.EquipmentStores} equipment store(s), {counts.Temples} temple(s)");
        table.AddRow("Taverns", Markup.Escape(string.Join(", ", city.TavernNames.Take(counts.Taverns))));
        table.AddRow("Temples", Markup.Escape(string.Join(", ", city.TempleNames.Take(counts.Temples))));
        var names = world.Cities.NameGenerator;
        var stores = string.Join(", ",
            (names is null ? city.EquipmentTemplates : city.EquipmentNames(names)).Take(counts.EquipmentStores));
        if (names is null)
        {
            stores += $" (templates unexpanded: {world.Cities.NameGeneratorUnavailableReason})";
        }

        table.AddRow("Equipment stores", Markup.Escape(stores));
        table.AddRow("Doors", $"{city.Doors.Count(d => d.Action == ArenaDoorAction.EnterInterior)} to interiors, "
                              + $"{city.Doors.Count(d => d.Action == ArenaDoorAction.LeaveCity)} gate voxel(s)");
        if (city.Doors.FirstOrDefault(d => d.Action == ArenaDoorAction.EnterImperialPalace) is { } gate)
        {
            table.AddRow("Imperial Palace", Markup.Escape(
                $"{city.Doors.Count(d => d.Action == ArenaDoorAction.EnterImperialPalace)} gate voxel(s): {gate.Note}"));
        }

        AnsiConsole.Write(table);
    }

    private static string FileStem(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Select(c => invalid.Contains(c) || char.IsWhiteSpace(c) ? '_' : c).ToArray();
        return chars.Length == 0 ? "LOCATION" : new string(chars).ToUpperInvariant();
    }
}
