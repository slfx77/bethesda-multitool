using System.CommandLine;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Formats.SaveGame.Decoding;
using BethesdaMultitool.Core.Formats.SaveGame.Export;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Oblivion;
using BethesdaMultitool.Core.Formats.SaveGame.Plugin;
using BethesdaMultitool.Core.Semantic;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Save;

/// <summary>
///     CLI commands for save file hexdump and report generation.
/// </summary>
internal static class SaveReportCommand
{
    private const string InputArgName = "input";
    private const string ScreenshotName = "screenshot.png";
    private const string MapName = "map.png";
    private const string ScreenName = "screen.png";

    public static Command CreateHexdumpCommand()
    {
        var hexdumpCommand = new Command("hexdump", CliText.Get("Cli_SaveReportCommand_CreateHexdumpCommand_hexdumpCommand_Help"));
        hexdumpCommand.Arguments.Add(new Argument<string>(InputArgName) { Description = CliText.Get("Cli_SaveReportCommand_CreateHexdumpCommand_Description_Help") });
        var globalOpt = new Option<int?>("--global", "-g")
            { Description = CliText.Get("Cli_SaveReportCommand_CreateHexdumpCommand_globalOpt_Help") };
        var formOpt = new Option<string?>("--form")
            { Description = CliText.Get("Cli_SaveReportCommand_CreateHexdumpCommand_formOpt_Help") };
        var decodeOpt = new Option<bool>("--decode", "-d")
            { Description = CliText.Get("Cli_SaveReportCommand_CreateHexdumpCommand_decodeOpt_Help"), DefaultValueFactory = _ => true };
        hexdumpCommand.Options.Add(globalOpt);
        hexdumpCommand.Options.Add(formOpt);
        hexdumpCommand.Options.Add(decodeOpt);
        hexdumpCommand.SetAction((parseResult, _) =>
        {
            var input = parseResult.GetValue<string>(InputArgName)!;
            var globalType = parseResult.GetValue(globalOpt);
            var formRef = parseResult.GetValue(formOpt);
            var decode = parseResult.GetValue(decodeOpt);
            return Task.FromResult(ExecuteHexdump(input, globalType, formRef, decode));
        });

        return hexdumpCommand;
    }

    public static Command CreateReportsCommand()
    {
        var reportsCommand = new Command("reports", CliText.Get("Cli_SaveReportCommand_CreateReportsCommand_reportsCommand_Help"));
        reportsCommand.Aliases.Add("report");
        reportsCommand.Arguments.Add(new Argument<string>(InputArgName) { Description = CliText.Get("Cli_SaveReportCommand_CreateReportsCommand_Description_Help") });
        var esmOpt = new Option<string?>("--esm") { Description = CliText.Get("Cli_SaveReportCommand_CreateReportsCommand_esmOpt_Help") };
        var outputOpt = new Option<string?>("-o", "--output")
            { Description = CliText.Get("Cli_SaveReportCommand_CreateReportsCommand_outputOpt_Help") };
        var gameOpt = new Option<string?>("--game") { Description = CliText.Get("Cli_SaveCommand_GameOpt_Help") };
        reportsCommand.Options.Add(esmOpt);
        reportsCommand.Options.Add(outputOpt);
        reportsCommand.Options.Add(gameOpt);
        reportsCommand.SetAction((parseResult, _) =>
        {
            var input = parseResult.GetValue<string>(InputArgName)!;
            var esm = parseResult.GetValue(esmOpt);
            var output = parseResult.GetValue(outputOpt) ?? "./save_reports";
            return Task.FromResult(ExecuteReports(input, esm, output, parseResult.GetValue(gameOpt)));
        });

        return reportsCommand;
    }

    private static int ExecuteHexdump(string path, int? globalType, string? formRef, bool decode = true)
    {
        if (!File.Exists(path))
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] File not found: {Markup.Escape(path)}");
            return 1;
        }

        if (globalType is null && formRef is null)
        {
            AnsiConsole.MarkupLine("[red]Error:[/] Specify --global <typeId> or --form <refid>");
            return 1;
        }

        try
        {
            var save = SaveCommand.ParseFile(path);

            if (globalType is not null)
            {
                var allGlobal = save.GlobalData1.Concat(save.GlobalData2).ToList();
                var entry = allGlobal.FirstOrDefault(g => g.Type == (uint)globalType.Value);
                if (entry is null)
                {
                    AnsiConsole.MarkupLine($"[red]Error:[/] Global data type {globalType.Value} not found.");
                    AnsiConsole.MarkupLine("[grey]Available types:[/]");
                    foreach (var g in allGlobal)
                    {
                        AnsiConsole.MarkupLine($"  Type {g.Type}: {g.TypeName} ({g.Data.Length:N0} bytes)");
                    }

                    return 1;
                }

                AnsiConsole.MarkupLine(
                    $"[bold green]Global Data Type {entry.Type}: {entry.TypeName}[/] ({entry.Data.Length:N0} bytes)\n");
                PrintHexDump(entry.Data);
            }
            else if (formRef is not null)
            {
                // Parse refid as hex
                var targetRaw = Convert.ToUInt32(formRef.Replace("0x", ""), 16);
                var form = save.ChangedForms.FirstOrDefault(f => f.RefId.Raw == targetRaw);
                if (form is null)
                {
                    // Also try matching resolved FormID against the array
                    form = save.ChangedForms.FirstOrDefault(f =>
                    {
                        try
                        {
                            return f.RefId.ResolveFormId(save.FormIdArray.ToArray()) == targetRaw;
                        }
                        catch
                        {
                            return false;
                        }
                    });
                }

                if (form is null)
                {
                    AnsiConsole.MarkupLine(
                        $"[red]Error:[/] Changed form with RefID {Markup.Escape(formRef)} not found.");
                    return 1;
                }

                var formIdArray = save.FormIdArray.ToArray().AsSpan();
                AnsiConsole.MarkupLine(
                    $"[bold green]Changed Form {Markup.Escape(SaveCommand.FormatFormId(form.RefId, formIdArray))} ({form.TypeName})[/]");
                var flagNames = ChangeFlagRegistry.DescribeFlags(form.ChangeType, form.ChangeFlags);
                AnsiConsole.MarkupLine(
                    $"  Flags: 0x{form.ChangeFlags:X8}  Version: {form.Version}  Data: {form.Data.Length:N0} bytes");
                if (flagNames.Count > 0)
                {
                    AnsiConsole.MarkupLine($"  Active: [cyan]{Markup.Escape(string.Join(" | ", flagNames))}[/]");
                }

                AnsiConsole.WriteLine();
                PrintHexDump(form.Data);

                if (decode)
                {
                    PrintDecodedFields(save, form);
                }
            }

            return 0;
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(ex.Message)}");
            return 1;
        }
    }

    private static int ExecuteReports(string path, string? esmPath, string outputDir, string? gameRoot = null)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] File not found: {Markup.Escape(path)}");
            return 1;
        }

        if (gameRoot is not null && !File.Exists(gameRoot) && !Directory.Exists(gameRoot))
        {
            AnsiConsole.MarkupLine("[red]" + Markup.Escape(CliText.Format("Cli_SaveClassic_GameNotFound", gameRoot)) + "[/]");
            return 1;
        }

        try
        {
            AnsiConsole.MarkupLine("[bold green]Generating save reports...[/]");
            if (SaveCommand.TryReadPluginSave(path) is { } contents)
            {
                var plugin = LoadPlugin(esmPath);
                var names = new PluginSaveNames(contents, plugin.Resolver, plugin.Plugins, plugin.Quests);
                return WriteReports(PluginSaveReport.Generate(contents, names), outputDir, path,
                    (ScreenshotName, contents.File.ReadScreenshot()));
            }

            if (SaveCommand.TryReadOblivionSave(path) is { } oblivion)
            {
                var plugin = LoadPlugin(esmPath);
                var names = new OblivionSaveNames(oblivion, plugin.Resolver, plugin.Plugins, plugin.Quests);
                return WriteReports(OblivionSaveReport.Generate(oblivion, names), outputDir, path,
                    (ScreenshotName, oblivion.File.ReadPicture()));
            }

            if (File.Exists(path) && MorrowindSave.TryRead(path) is { } morrowind)
            {
                var morrowindReports = ClassicSaveReport.Generate(morrowind.Describe());
                if (morrowind.ReadJournal() is { } journal)
                {
                    morrowindReports["journal.txt"] = journal;
                }

                return WriteReports(morrowindReports, outputDir, path,
                    (ScreenshotName, morrowind.ReadScreenshot()), (MapName, morrowind.ReadMap()));
            }

            if (ClassicSaveDetails.TryRead(path, gameRoot) is { } classic)
            {
                return WriteReports(ClassicSaveReport.Generate(classic), outputDir, classic.SourcePath,
                    (ScreenshotName, classic.Picture), (ScreenName, classic.Screen));
            }

            if (Directory.Exists(path))
            {
                AnsiConsole.MarkupLine(CliText.Get("Cli_SaveClassic_SelectSlot"));
                return 1;
            }

            var save = SaveCommand.ParseFile(path);
            var formIdArray = save.FormIdArray.ToArray();

            // Decode all changed forms
            AnsiConsole.MarkupLine("  Decoding changed forms...");
            var decodedForms = new Dictionary<int, DecodedFormData>();
            for (var i = 0; i < save.ChangedForms.Count; i++)
            {
                var form = save.ChangedForms[i];
                if (form.Data.Length == 0) continue;
                var decoded = ChangedFormDecoder.Decode(form, formIdArray);
                if (decoded != null)
                {
                    decodedForms[i] = decoded;
                }
            }

            // Optional ESM/DMP enrichment for name resolution
            FormIdResolver? resolver = null;
            NpcRecord? masterPlayer = null;
            if (!string.IsNullOrEmpty(esmPath))
            {
                if (!File.Exists(esmPath))
                {
                    AnsiConsole.MarkupLine($"[yellow]Warning:[/] ESM/DMP not found: {Markup.Escape(esmPath)}");
                }
                else
                {
                    (resolver, masterPlayer) = LoadMasterFile(esmPath);
                }
            }

            // Generate reports
            AnsiConsole.MarkupLine("  Generating reports...");
            var reports = SaveReportGenerator.GenerateAllReports(save, decodedForms, resolver,
                SaveKinds.FromFileName(path), masterPlayer);

            return WriteReports(reports, outputDir, path, (ScreenshotName, save.Screenshot));
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[red]Error:[/] {Markup.Escape(ex.Message)}");
            AnsiConsole.WriteException(ex);
            return 1;
        }
    }

    private static int WriteReports(IReadOnlyDictionary<string, string> reports, string outputDir, string sourcePath,
        params (string Name, SaveScreenshot? Picture)[] pictures)
    {
        pictures = [.. pictures.Where(picture => picture.Picture is not null)];
        // A content-recognized input may itself be named save_fields.csv. Check every destination
        // before writing anything. Comparing equal-size files also covers symlinks and hard links.
        // A source that is a folder (a J2ME numbered record folder) cannot be overwritten by a report.
        var source = new FileInfo(sourcePath);
        foreach (var name in reports.Keys.Concat(pictures.Select(picture => picture.Name)))
        {
            var target = new FileInfo(Path.Combine(outputDir, name));
            if (!source.Exists || !target.Exists || target.Length != source.Length)
            {
                continue;
            }

            using var original = source.OpenRead();
            using var existing = target.OpenRead();
            if (SHA256.HashData(original).AsSpan().SequenceEqual(SHA256.HashData(existing)))
            {
                AnsiConsole.WriteLine(CliText.Get("Cli_SaveClassic_OutputCollision"));
                return 1;
            }
        }

        Directory.CreateDirectory(outputDir);
        foreach (var (filename, content) in reports)
        {
            var filePath = Path.Combine(outputDir, filename);
            File.WriteAllText(filePath, content);
        }

        foreach (var (name, picture) in pictures)
        {
            PngWriter.SaveRgb(picture!.Rgb, picture.Width, picture.Height, Path.Combine(outputDir, name));
        }

        AnsiConsole.MarkupLine(
            $"\n[bold green]Generated {reports.Count} reports to {Markup.Escape(outputDir)}:[/]");
        foreach (var (filename, content) in reports.OrderBy(kvp => kvp.Key))
        {
            AnsiConsole.MarkupLine($"  {filename} ({Encoding.UTF8.GetByteCount(content):N0} bytes)");
        }

        foreach (var (name, picture) in pictures)
        {
            var rows = picture!.IntactRows == picture.Height ? "" : $", {picture.IntactRows} rows intact";
            AnsiConsole.MarkupLine($"  {name} ({picture.Width} x {picture.Height}{rows})");
        }

        return 0;
    }

    /// <summary>
    ///     Names from the plugin the user gave, its masters with itself last, and its quests' words; nothing without
    ///     one. A save's records of other plugins keep their IDs.
    /// </summary>
    private static (FormIdResolver? Resolver, IReadOnlyList<string>? Plugins, Dictionary<uint, PluginQuestTexts>? Quests)
        LoadPlugin(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return default;
        }

        if (!File.Exists(path))
        {
            AnsiConsole.MarkupLine($"[yellow]Warning:[/] ESM/DMP not found: {Markup.Escape(path)}");
            return default;
        }

        var quests = new Dictionary<uint, PluginQuestTexts>();
        var resolver = LoadMasterFile(path, records => quests = PluginQuestTexts.ReadAll(records)).Resolver;
        return (resolver, DialoguePluginIdentity.ReadOwners(path), quests);
    }

    /// <summary>Loads a plugin or dump: the names of its records and its player.</summary>
    /// <param name="path">The plugin or dump.</param>
    /// <param name="read">Reads more from its records while the file is open.</param>
    private static (FormIdResolver? Resolver, NpcRecord? Player) LoadMasterFile(string path,
        Action<RecordCollection>? read = null)
    {
        try
        {
            AnsiConsole.MarkupLine($"  Loading ESM/DMP: {Markup.Escape(Path.GetFileName(path))}...");
            var fileType = FileTypeDetector.Detect(path);
            if (fileType != AnalysisFileType.EsmFile && fileType != AnalysisFileType.Minidump)
            {
                AnsiConsole.MarkupLine("[yellow]  Not an ESM/DMP file, skipping enrichment.[/]");
                return (null, null);
            }

            using var loaded = SemanticFileLoader.LoadAsync(
                    path,
                    new SemanticFileLoadOptions { FileType = fileType })
                .GetAwaiter()
                .GetResult();

            AnsiConsole.MarkupLine(
                $"  [green]Loaded {loaded.Records.TotalRecordsParsed:N0} records for name resolution.[/]");
            read?.Invoke(loaded.Records);
            return (loaded.Resolver,
                loaded.Records.Npcs.Find(npc => npc.FormId == SavedCharacter.PlayerRecord));
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[yellow]  ESM/DMP load failed: {Markup.Escape(ex.Message)}[/]");
            return (null, null);
        }
    }

    internal static void PrintHexDump(ReadOnlySpan<byte> data)
    {
        const int bytesPerLine = 16;
        var sb = new StringBuilder();

        for (var offset = 0; offset < data.Length; offset += bytesPerLine)
        {
            sb.Append($"  {offset:X6}  ");

            var lineLen = Math.Min(bytesPerLine, data.Length - offset);
            for (var i = 0; i < bytesPerLine; i++)
            {
                if (i < lineLen)
                {
                    sb.Append($"{data[offset + i]:X2} ");
                }
                else
                {
                    sb.Append("   ");
                }

                if (i == 7)
                {
                    sb.Append(' ');
                }
            }

            sb.Append(" |");
            for (var i = 0; i < lineLen; i++)
            {
                var b = data[offset + i];
                sb.Append(b is >= 32 and < 127 ? (char)b : '.');
            }

            sb.Append('|');
            AnsiConsole.WriteLine(sb.ToString());
            sb.Clear();
        }
    }

    internal static void PrintDecodedFields(SaveFile save, ChangedForm form)
    {
        var decoded = ChangedFormDecoder.Decode(form, save.FormIdArray.ToArray());
        if (decoded is null || decoded.Fields.Count == 0)
        {
            return;
        }

        AnsiConsole.MarkupLine(
            $"\n[bold yellow]Decoded Fields ({decoded.BytesConsumed}/{decoded.TotalBytes} bytes consumed):[/]");

        var table = new Table().Border(TableBorder.Simple);
        table.AddColumn("Flag/Field");
        table.AddColumn("Value");
        table.AddColumn(new TableColumn("Offset").RightAligned());
        table.AddColumn(new TableColumn("Size").RightAligned());

        foreach (var field in decoded.Fields)
        {
            table.AddRow(
                $"[cyan]{Markup.Escape(field.Name)}[/]",
                Markup.Escape(field.DisplayValue),
                $"0x{field.DataOffset:X}",
                field.DataLength.ToString());

            if (field.Children is { Count: > 0 })
            {
                foreach (var child in field.Children.Take(20))
                {
                    table.AddRow(
                        $"  [grey]{Markup.Escape(child.Name)}[/]",
                        Markup.Escape(child.DisplayValue),
                        $"0x{child.DataOffset:X}",
                        child.DataLength.ToString());
                }

                if (field.Children.Count > 20)
                {
                    table.AddRow("", $"[grey]... and {field.Children.Count - 20} more[/]", "", "");
                }
            }
        }

        AnsiConsole.Write(table);

        if (decoded.UndecodedBytes > 0)
        {
            AnsiConsole.MarkupLine($"[yellow]  {decoded.UndecodedBytes} bytes remaining undecoded[/]");
        }

        foreach (var warning in decoded.Warnings)
        {
            AnsiConsole.MarkupLine($"[red]  Warning: {Markup.Escape(warning)}[/]");
        }
    }
}
