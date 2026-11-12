using System.CommandLine;
using System.Text;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using Spectre.Console;
using ArchiveEntry = BethesdaMultitool.Core.Formats.Archives.ArchiveEntry;

namespace BethesdaMultitool.CLI.Commands.Bsa;

/// <summary>
///     CLI commands for archive file searching and inspection (<c>archive find</c>, <c>archive inspect</c>).
///     Format-agnostic via <see cref="ArchiveReader" /> — accepts BSA or BA2.
/// </summary>
internal static class BsaFindCommand
{
    public static Command CreateFindCommand()
    {
        var command = new Command("find", CliText.Get("Cli_BsaFindCommand_CreateFindCommand_command_Help"));

        var inputArg = new Argument<string>("input") { Description = CliText.Get("Cli_BsaFindCommand_CreateFindCommand_inputArg_Help") };
        var patternArg = new Argument<string>("pattern") { Description = CliText.Get("Cli_BsaFindCommand_CreateFindCommand_patternArg_Help") };
        var limitOpt = new Option<int>("-l", "--limit")
        {
            Description = CliText.Get("Cli_BsaFindCommand_CreateFindCommand_limitOpt_Help"),
            DefaultValueFactory = _ => 50
        };

        command.Arguments.Add(inputArg);
        command.Arguments.Add(patternArg);
        command.Options.Add(limitOpt);

        command.SetAction((parseResult, _) =>
        {
            var input = parseResult.GetValue(inputArg)!;
            var pattern = parseResult.GetValue(patternArg)!;
            var limit = parseResult.GetValue(limitOpt);
            return Task.FromResult(RunFind(input, pattern, limit));
        });

        return command;
    }

    public static Command CreateInspectCommand()
    {
        var command = new Command("inspect", CliText.Get("Cli_BsaFindCommand_CreateInspectCommand_command_Help"));

        var inputArg = new Argument<string>("input") { Description = CliText.Get("Cli_BsaFindCommand_CreateInspectCommand_inputArg_Help") };
        var filenameArg = new Argument<string>("filename")
            { Description = CliText.Get("Cli_BsaFindCommand_CreateInspectCommand_filenameArg_Help") };

        command.Arguments.Add(inputArg);
        command.Arguments.Add(filenameArg);

        command.SetAction((parseResult, _) =>
        {
            var input = parseResult.GetValue(inputArg)!;
            var filename = parseResult.GetValue(filenameArg)!;
            return Task.FromResult(RunInspect(input, filename));
        });

        return command;
    }

    private static int RunFind(string input, string pattern, int limit)
    {
        if (!File.Exists(input))
        {
            return ArchiveCommand.Fail("File not found: " + input);
        }

        using var reader = ArchiveReader.Open(input);
        var searchPattern = pattern.Replace("*", "");

        // ⚠⚠ Count the WHOLE match set before applying the limit. Reporting the truncated count as
        // the total is how a census goes silently wrong: this command answered "Found 50" for a
        // pattern with 1,949 matches, which is the same failure CLAUDE.md records for `archive
        // list` ("that error made every figure in an earlier BOS count wrong").
        var all = reader.ListFiles()
            .Where(f => f.FullPath.Contains(searchPattern, StringComparison.OrdinalIgnoreCase))
            .ToList();
        var matches = all.Take(limit).ToList();

        AnsiConsole.MarkupLine("[cyan]Found {0} files matching[/] '{1}':", all.Count, Markup.Escape(pattern));
        if (matches.Count < all.Count)
        {
            AnsiConsole.MarkupLine(
                "[yellow]Showing the first {0}.[/] [grey]Pass -l/--limit for more — do NOT take this list as a census.[/]",
                matches.Count);
        }

        AnsiConsole.WriteLine();

        var table = new Table();
        table.AddColumn("Path");
        table.AddColumn(new TableColumn("Offset").RightAligned());
        table.AddColumn(new TableColumn("Size").RightAligned());
        table.AddColumn("Compressed");
        table.Border = TableBorder.Simple;

        foreach (var file in matches)
        {
            table.AddRow(
                Markup.Escape(file.FullPath),
                $"0x{file.Offset:X8}",
                CliHelpers.FormatSize(file.Size),
                file.Compressed ? "[green]Yes[/]" : "");
        }

        AnsiConsole.Write(table);

        return 0;
    }

    private static int RunInspect(string input, string filename)
    {
        if (!File.Exists(input))
        {
            return ArchiveCommand.Fail("File not found: " + input);
        }

        using var reader = ArchiveReader.Open(input);

        var file = FindMember(reader.ListFiles(), filename);

        if (file == null)
        {
            return ArchiveCommand.Fail("File not found in archive: " + filename);
        }

        var table = new Table();
        table.AddColumn("Property");
        table.AddColumn("Value");
        table.Border = TableBorder.Rounded;

        table.AddRow("Path", Markup.Escape(file.FullPath));
        table.AddRow("Offset", $"0x{file.Offset:X8} ({file.Offset})");
        table.AddRow("Size", $"{file.Size:N0} bytes");
        table.AddRow("Compressed", file.Compressed.ToString());

        AnsiConsole.Write(table);
        AnsiConsole.WriteLine();

        // Extract and display the leading bytes of the actual file content (decompressed).
        var data = reader.Extract(file);
        var readSize = Math.Min(data.Length, 256);

        AnsiConsole.MarkupLine("[bold]First {0} bytes of extracted content:[/]", readSize);
        BsaDebugCommand.PrintHexDump(data, readSize, 0);

        AnsiConsole.WriteLine();
        if (readSize >= 4)
        {
            var magicStr = Encoding.ASCII.GetString(data, 0, Math.Min(4, readSize));
            AnsiConsole.MarkupLine("[bold]Magic:[/] {0}", Markup.Escape(magicStr.Replace("\0", "\\0")));
        }

        return 0;
    }

    /// <summary>
    ///     The member a name addresses: the first whose whole path equals it (case-insensitive, either slash), and
    ///     only when none does, the first whose path contains it, as before. Listing order decides in both passes.
    ///     Without the first pass a member whose name ends an earlier member's name could not be addressed
    ///     (<c>itemsin.dat</c> answered <c>droppeditemsin.dat</c>). Not <see cref="ArchiveHandle.FindEntry" />: its
    ///     index keeps the last of two equal paths, and the command has always answered the first.
    /// </summary>
    /// <param name="files">The archive's listing.</param>
    /// <param name="name">The name given on the command line.</param>
    /// <returns>The member, or null when no path equals or contains the name.</returns>
    internal static ArchiveEntry? FindMember(IReadOnlyList<ArchiveEntry> files, string name)
    {
        var wanted = name.Replace('/', '\\');
        return files.FirstOrDefault(f =>
                   f.FullPath.Replace('/', '\\').Equals(wanted, StringComparison.OrdinalIgnoreCase))
               ?? files.FirstOrDefault(f => f.FullPath.Contains(name, StringComparison.OrdinalIgnoreCase));
    }
}
