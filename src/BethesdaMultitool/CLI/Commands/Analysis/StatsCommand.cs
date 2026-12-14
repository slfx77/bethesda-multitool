using System.CommandLine;
using System.Text.Encodings.Web;
using System.Text.Json;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Analysis;

/// <summary>
///     Format-agnostic record statistics. Works on ESM, DMP, and ESP files.
///     Auto-detects file type and runs the appropriate analyzer.
/// </summary>
public static class StatsCommand
{
    public static Command Create()
    {
        var command = new Command("stats", CliText.Get("Cli_StatsCommand_Create_command_Help"));

        var fileArg = new Argument<string>("file") { Description = CliText.Get("Cli_StatsCommand_Create_fileArg_Help") };
        var jsonOpt = new Option<bool>("--json") { Description = CliText.Get("Cli_StatsCommand_Create_json_Help") };
        var outputOpt = new Option<string?>("-o", "--output")
        {
            Description = CliText.Get("Cli_StatsCommand_Create_output_Help")
        };

        command.Arguments.Add(fileArg);
        command.Options.Add(jsonOpt);
        command.Options.Add(outputOpt);

        command.SetAction(async (parseResult, cancellationToken) =>
        {
            var filePath = parseResult.GetValue(fileArg)!;
            var output = parseResult.GetValue(outputOpt);
            if (parseResult.GetValue(jsonOpt))
            {
                return await RunJsonAsync(filePath, output, cancellationToken);
            }

            if (output != null)
            {
                await Console.Error.WriteLineAsync(CliText.Get("Cli_Stats_OutputNeedsJson"));
                return 1;
            }

            return await RunStatsAsync(filePath, cancellationToken);
        });

        return command;
    }

    private static async Task<int> RunStatsAsync(string filePath, CancellationToken cancellationToken)
    {
        try
        {
            if (CliHelpers.ResolveAnalysisInput(filePath, out var analysisPath, cancellationToken) is not { } fileType)
            {
                return 1;
            }

            AnsiConsole.MarkupLine($"[bold]Stats:[/] [cyan]{Markup.Escape(CliHelpers.InputLabel(filePath))}[/] ({fileType})");
            AnsiConsole.WriteLine();

            using var result = await CliProgressRunner.RunWithProgressAsync(
                "Analyzing...",
                (progress, ct) => UnifiedAnalyzer.AnalyzeAsync(analysisPath, progress, ct),
                cancellationToken);

            DisplayStats(result.Records);
            return 0;
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(ex.Message)}");
            return 1;
        }
    }

    internal static List<(string Category, string Type, int Count)> BuildCategories(RecordCollection records)
    {
        var categories = new List<(string Category, string Type, int Count)>();

        // Characters
        AddIfNonZero(categories, "Characters", "NPC_", records.Npcs.Count);
        AddIfNonZero(categories, "Characters", "CREA", records.Creatures.Count);
        AddIfNonZero(categories, "Characters", "RACE", records.Races.Count);
        AddIfNonZero(categories, "Characters", "FACT", records.Factions.Count);
        AddIfNonZero(categories, "Characters", "CLAS", records.Classes.Count);
        AddIfNonZero(categories, "Characters", "ECZN", records.EncounterZones.Count);
        AddIfNonZero(categories, "Characters", "EYES", records.Eyes.Count);
        AddIfNonZero(categories, "Characters", "HAIR", records.Hair.Count);
        AddIfNonZero(categories, "Characters", "HDPT", records.HeadParts.Count);
        AddIfNonZero(categories, "Characters", "VTYP", records.VoiceTypes.Count);

        // Quests & Dialogue
        AddIfNonZero(categories, "Quests & Dialogue", "QUST", records.Quests.Count);
        AddIfNonZero(categories, "Quests & Dialogue", "DIAL", records.DialogTopics.Count);
        AddIfNonZero(categories, "Quests & Dialogue", "INFO", records.Dialogues.Count);
        AddIfNonZero(categories, "Quests & Dialogue", "NOTE", records.Notes.Count);
        AddIfNonZero(categories, "Quests & Dialogue", "BOOK", records.Books.Count);
        AddIfNonZero(categories, "Quests & Dialogue", "TERM", records.Terminals.Count);
        AddIfNonZero(categories, "Quests & Dialogue", "SCPT", records.Scripts.Count);
        AddIfNonZero(categories, "Quests & Dialogue", "MESG", records.Messages.Count);

        // Items
        AddIfNonZero(categories, "Items", "WEAP", records.Weapons.Count);
        AddIfNonZero(categories, "Items", "ARMO", records.Armor.Count);
        AddIfNonZero(categories, "Items", "AMMO", records.Ammo.Count);
        AddIfNonZero(categories, "Items", "ALCH", records.Consumables.Count);
        AddIfNonZero(categories, "Items", "INGR", records.Ingredients.Count);
        AddIfNonZero(categories, "Items", "MISC", records.MiscItems.Count);
        AddIfNonZero(categories, "Items", "KEYM", records.Keys.Count);
        AddIfNonZero(categories, "Items", "CONT", records.Containers.Count);
        AddIfNonZero(categories, "Items", "IMOD", records.WeaponMods.Count);

        // Abilities
        AddIfNonZero(categories, "Abilities", "PERK", records.Perks.Count);
        AddIfNonZero(categories, "Abilities", "SPEL", records.Spells.Count);
        AddIfNonZero(categories, "Abilities", "ENCH", records.Enchantments.Count);
        AddIfNonZero(categories, "Abilities", "MGEF", records.BaseEffects.Count);

        // World
        AddIfNonZero(categories, "World", "CELL", records.Cells.Count);
        AddIfNonZero(categories, "World", "WRLD", records.Worldspaces.Count);
        AddIfNonZero(categories, "World", "LVLI/LVLN/LVLC", records.LeveledLists.Count);
        AddIfNonZero(categories, "World", "NAVM", records.NavMeshes.Count);
        AddIfNonZero(categories, "World", "NAVI", records.NavMeshInfoMaps.Count);
        AddIfNonZero(categories, "World", "STAT", records.Statics.Count);
        AddIfNonZero(categories, "World", "SCOL", records.StaticCollections.Count);
        AddIfNonZero(categories, "World", "PWAT", records.PlaceableWaters.Count);
        AddIfNonZero(categories, "World", "TREE", records.Trees.Count);
        AddIfNonZero(categories, "World", "BNDS", records.BendableSplines.Count);
        // Starfield / Fallout 76 sky and environment. VOLI appears for whichever game's collection
        // is populated — a plugin fills one, never both, so only one line is ever non-zero.
        AddIfNonZero(categories, "World", "WTHS", records.WeatherSettings.Count);
        AddIfNonZero(categories, "World", "VOLI", records.VolumetricLightingSettings.Count);
        AddIfNonZero(categories, "World", "VOLI", records.Fallout76VolumetricLightingSettings.Count);
        AddIfNonZero(categories, "World", "CLDF", records.CloudForms.Count);
        AddIfNonZero(categories, "World", "ATMO", records.Atmospheres.Count);
        AddIfNonZero(categories, "World", "PNDT", records.PlanetData.Count);
        AddIfNonZero(categories, "World", "STDT", records.StarData.Count);
        AddIfNonZero(categories, "World", "SUNP", records.SunPresets.Count);
        AddIfNonZero(categories, "World", "CUR3", records.Curves3D.Count);
        AddIfNonZero(categories, "World", "ACTI", records.Activators.Count);
        AddIfNonZero(categories, "World", "DOOR", records.Doors.Count);
        AddIfNonZero(categories, "World", "FURN", records.Furniture.Count);
        AddIfNonZero(categories, "World", "LIGH", records.Lights.Count);
        AddIfNonZero(categories, "World", "CPTH", records.CameraPaths.Count);
        AddIfNonZero(categories, "World", "LSCT", records.LoadScreenTypes.Count);
        AddIfNonZero(categories, "World", "IDLE", records.IdleAnimations.Count);
        AddIfNonZero(categories, "World", "PGRE", records.PlacedGrenades.Count);
        AddIfNonZero(categories, "World", "REGN", records.Regions.Count);

        // Game Data
        AddIfNonZero(categories, "Game Data", "GMST", records.GameSettings.Count);
        AddIfNonZero(categories, "Game Data", "GLOB", records.Globals.Count);
        AddIfNonZero(categories, "Game Data", "RCPE", records.Recipes.Count);
        AddIfNonZero(categories, "Game Data", "RCCT", records.RecipeCategories.Count);
        AddIfNonZero(categories, "Game Data", "COBJ", records.ConstructibleObjects.Count);
        AddIfNonZero(categories, "Game Data", "CHAL", records.Challenges.Count);
        AddIfNonZero(categories, "Game Data", "REPU", records.Reputations.Count);
        AddIfNonZero(categories, "Game Data", "CCRD", records.CaravanCards.Count);
        AddIfNonZero(categories, "Game Data", "CMNY", records.CaravanMoney.Count);
        AddIfNonZero(categories, "Game Data", "CDCK", records.CaravanDecks.Count);
        AddIfNonZero(categories, "Game Data", "RADS", records.RadiationStages.Count);
        AddIfNonZero(categories, "Game Data", "DEHY", records.DehydrationStages.Count);
        AddIfNonZero(categories, "Game Data", "HUNG", records.HungerStages.Count);
        AddIfNonZero(categories, "Game Data", "SLPD", records.SleepDeprivationStages.Count);
        AddIfNonZero(categories, "Game Data", "FLST", records.FormLists.Count);
        AddIfNonZero(categories, "Game Data", "PROJ", records.Projectiles.Count);
        AddIfNonZero(categories, "Game Data", "EXPL", records.Explosions.Count);

        // AI
        AddIfNonZero(categories, "AI", "PACK", records.Packages.Count);
        AddIfNonZero(categories, "AI", "CSTY", records.CombatStyles.Count);

        // Graphics & Audio
        AddIfNonZero(categories, "Graphics & Audio", "TXST", records.TextureSets.Count);
        // MSWP registered as parsed (EsmParsedRecordTypes) — without a row here its count would
        // silently disappear from the table on FO4/FO76 files (no longer listed under Unparsed).
        AddIfNonZero(categories, "Graphics & Audio", "MSWP", records.MaterialSwaps.Count);
        AddIfNonZero(categories, "Graphics & Audio", "SOUN", records.Sounds.Count);
        AddIfNonZero(categories, "Graphics & Audio", "MUSC", records.MusicTypes.Count);
        AddIfNonZero(categories, "Graphics & Audio", "MICN", records.MenuIcons.Count);
        AddIfNonZero(categories, "Graphics & Audio", "ARMA", records.ArmorAddons.Count);
        AddIfNonZero(categories, "Graphics & Audio", "WATR", records.Water.Count);
        AddIfNonZero(categories, "Graphics & Audio", "WTHR", records.Weather.Count);
        AddIfNonZero(categories, "Graphics & Audio", "CLMT", records.Climate.Count);
        AddIfNonZero(categories, "Graphics & Audio", "LGTM", records.LightingTemplates.Count);
        AddIfNonZero(categories, "Graphics & Audio", "BPTD", records.BodyPartData.Count);
        AddIfNonZero(categories, "Graphics & Audio", "AVIF", records.ActorValueInfos.Count);
        AddIfNonZero(categories, "Graphics & Audio", "ALOC", records.AudioLocationControllers.Count);
        AddIfNonZero(categories, "Graphics & Audio", "DEBR", records.Debris.Count);
        AddIfNonZero(categories, "Graphics & Audio", "IPCT", records.ImpactData.Count);
        AddIfNonZero(categories, "Graphics & Audio", "LTEX", records.LandTextures.Count);
        AddIfNonZero(categories, "Graphics & Audio", "GRAS", records.Grasses.Count);
        AddIfNonZero(categories, "Graphics & Audio", "IMGS", records.ImageSpaces.Count);
        AddIfNonZero(categories, "Graphics & Audio", "IMAD", records.ImageSpaceModifiers.Count);

        // Map markers
        AddIfNonZero(categories, "World", "Markers", records.MapMarkers.Count);

        // Generic records, broken out by their own signature. A single lumped "Generic" row is
        // useless wherever the generic bucket IS the file: Morrowind routes every base record
        // through it, and a classic-game install is nothing but synthesized generic records.
        var genericCounts = records.GenericRecords
            .GroupBy(r => string.IsNullOrEmpty(r.RecordType) ? "Generic" : r.RecordType, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);

        // A load's own table (ClassicRecordCategories.RowsFor, the one place the record tree reads too: Daggerfall's
        // synthesized types, a TES3 load's topics, responses, start scripts and path grids; the table follows the
        // load's TES3 framing, not records.Game, though a real Morrowind plugin now loads with its game set) prints its
        // types under these headings, in the table's order, each right after the last line of its heading (at the end
        // when the heading has none), so a table row never opens a heading a second time. A type a typed line already
        // printed (Morrowind's typed topics and responses: DIAL, INFO) is not printed again. Every type the table does
        // not name stays under "Other".
        var typedTypes = categories.Select(c => c.Type).ToHashSet(StringComparer.Ordinal);
        foreach (var row in ClassicRecordCategories.RowsFor(records))
        {
            if (!genericCounts.Remove(row.RecordType, out var count) || count <= 0 ||
                typedTypes.Contains(row.RecordType))
            {
                continue;
            }

            var last = categories.FindLastIndex(c => string.Equals(c.Category, row.StatsCategory,
                StringComparison.Ordinal));
            if (last < 0)
            {
                categories.Add((row.StatsCategory, row.RecordType, count));
            }
            else
            {
                categories.Insert(last + 1, (row.StatsCategory, row.RecordType, count));
            }
        }

        foreach (var (type, count) in genericCounts
                     .OrderByDescending(x => x.Value)
                     .ThenBy(x => x.Key, StringComparer.Ordinal))
        {
            AddIfNonZero(categories, "Other", type, count);
        }

        // Unparsed
        foreach (var (type, count) in records.UnparsedTypeCounts.OrderByDescending(x => x.Value))
        {
            categories.Add(("Unparsed", type, count));
        }

        return categories;
    }

    /// <summary>
    ///     <c>stats --json</c>: the Overview's record breakdown as the app shows it (RecordBreakdown: the totals line,
    ///     the cards and rows that count more than 0, the card of unparsed types) and the text table's rows, as one JSON
    ///     document on stdout or in a new file. The resolver's lines and the log go to stderr.
    /// </summary>
    private static async Task<int> RunJsonAsync(string filePath, string? outputPath, CancellationToken cancellationToken)
    {
        Logger.SetOutput(Console.Error);
        try
        {
            if (outputPath != null && File.Exists(outputPath))
            {
                throw new IOException(CliText.Format("Cli_Stats_OutputExists", outputPath));
            }

            var errors = AnsiConsole.Create(new AnsiConsoleSettings { Out = new AnsiConsoleOutput(Console.Error) });
            if (CliHelpers.ResolveAnalysisInputOn(filePath, out var analysisPath, errors, cancellationToken) is null)
            {
                return 1;
            }

            using var result = await UnifiedAnalyzer.AnalyzeAsync(analysisPath, null, cancellationToken);
            using var document = new MemoryStream();
            WriteJson(document, result);
            document.Position = 0;
            using var stream = outputPath is null
                ? Console.OpenStandardOutput()
                : new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write);
            await document.CopyToAsync(stream, cancellationToken);
            return 0;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return 130;
        }
        catch (Exception exception)
        {
            await Console.Error.WriteLineAsync(exception.Message);
            return 1;
        }
    }

    internal static void WriteJson(Stream stream, UnifiedAnalysisResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var records = result.Records;
        using var writer = new Utf8JsonWriter(stream, new JsonWriterOptions
        {
            Indented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
        writer.WriteStartObject();
        writer.WriteString("source", result.FilePath);
        writer.WriteString("fileType", result.FileType.ToString());
        writer.WriteString("game", records.Game.ToString());
        writer.WriteStartObject("overview");
        writer.WriteString("totals", RecordBreakdown.TotalsText(records, result.FileType));
        writer.WriteNumber("processed", records.TotalRecordsProcessed);
        writer.WriteNumber("parsed", records.TotalRecordsParsed);
        writer.WriteStartArray("cards");
        foreach (var (name, rows) in RecordBreakdown.Categories(records))
        {
            if (rows.All(row => row.Count == 0))
            {
                continue;
            }

            writer.WriteStartObject();
            writer.WriteString("title", name);
            WriteRows(writer, "rows", "label", rows);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        if (records.UnparsedTypeCounts.Count > 0)
        {
            writer.WriteStartObject("unparsed");
            writer.WriteString("title", RecordBreakdown.UnparsedTitle(result.FileType == AnalysisFileType.EsmFile));
            WriteRows(writer, "rows", "type", RecordBreakdown.Unparsed(records.UnparsedTypeCounts));
            writer.WriteEndObject();
        }
        else
        {
            writer.WriteNull("unparsed");
        }

        writer.WriteEndObject();
        writer.WriteStartArray("stats");
        foreach (var (category, type, count) in BuildCategories(records))
        {
            writer.WriteStartObject();
            writer.WriteString("category", category);
            writer.WriteString("type", type);
            writer.WriteNumber("count", count);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteNumber("totalParsed", records.TotalRecordsParsed);
        writer.WriteNumber("totalProcessed", records.TotalRecordsProcessed);
        writer.WriteEndObject();
    }

    private static void WriteRows(Utf8JsonWriter writer, string name, string labelName,
        IEnumerable<(string Label, int Count)> rows)
    {
        writer.WriteStartArray(name);
        foreach (var (label, count) in rows)
        {
            if (count == 0)
            {
                continue;
            }

            writer.WriteStartObject();
            writer.WriteString(labelName, label);
            writer.WriteNumber("count", count);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void DisplayStats(RecordCollection records)
    {
        var categories = BuildCategories(records);

        // Display table
        var table = new Table();
        table.AddColumn("Category");
        table.AddColumn("Type");
        table.AddColumn(new TableColumn("Count").RightAligned());

        var lastCategory = "";
        foreach (var (category, type, count) in categories)
        {
            var catDisplay = category != lastCategory ? $"[bold]{Markup.Escape(category)}[/]" : "";
            lastCategory = category;
            table.AddRow(catDisplay, Markup.Escape(type), count.ToString("N0"));
        }

        AnsiConsole.Write(table);
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine($"[bold]Total parsed:[/] {records.TotalRecordsParsed:N0}");
        AnsiConsole.MarkupLine($"[bold]Total processed:[/] {records.TotalRecordsProcessed:N0}");
    }

    private static void AddIfNonZero(List<(string, string, int)> list,
        string category, string type, int count)
    {
        if (count > 0)
        {
            list.Add((category, type, count));
        }
    }
}
