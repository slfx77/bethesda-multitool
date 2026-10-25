using System.CommandLine;
using System.Globalization;
using BethesdaMultitool.Core.Minidump;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Dmp;

/// <summary>
///     CLI commands for minidump (.dmp) analysis: modules, regions, VA conversion, hex dump, diagnostics.
/// </summary>
public static class DmpCommand
{
    /// <summary>
    ///     Creates the top-level 'dmp' command group with all subcommands.
    /// </summary>
    public static Command Create()
    {
        var command = new Command("dmp", CliText.Get("Cli_DmpCommand_Create_command_Help"));

        command.Subcommands.Add(CreateModulesCommand());
        command.Subcommands.Add(NpcInventoryCommand.CreateDmpCommand());
        command.Subcommands.Add(CreateRegionsCommand());
        command.Subcommands.Add(CreateVa2OffsetCommand());
        command.Subcommands.Add(CreateHexDumpCommand());
        command.Subcommands.Add(DmpAnalyzeCommand.Create());
        command.Subcommands.Add(DmpCellReportsCommand.Create());
        command.Subcommands.Add(DmpCellInventoryCommand.Create());
        command.Subcommands.Add(DmpCellAuthorityBuildCommand.Create());
        command.Subcommands.Add(DmpFormTypeCensusCommand.Create());
        command.Subcommands.Add(DmpGameTimeCommand.Create());
        command.Subcommands.Add(LeveledSpawnCensusCommand.Create());
        command.Subcommands.Add(ActorLedgerCommand.Create());
        command.Subcommands.Add(DmpGapInventoryCommand.Create());
        command.Subcommands.Add(DmpRecoveryProbeCommand.Create());
        command.Subcommands.Add(DmpDialogueRecoveryCommand.Create());
        command.Subcommands.Add(DmpXclcAuditCommand.Create());
        command.Subcommands.Add(BuffersCommand.Create());
        command.Subcommands.Add(CoverageCommand.Create());
        command.Subcommands.Add(ProbeShiftsCommand.Create());
        command.Subcommands.Add(DmpCompareCommand.Create());
        command.Subcommands.Add(RttiCommand.Create());
        command.Subcommands.Add(AnimationsCommand.Create());
        command.Subcommands.Add(WeaponSoundLayoutCommand.Create());
        command.Subcommands.Add(StructLayoutCommand.Create());
        command.Subcommands.Add(DmpToEsmCommand.Create());
        command.Subcommands.Add(DmpCandidateOverlayCommand.Create());

        return command;
    }

    // ===== modules =====

    private static Command CreateModulesCommand()
    {
        var inputArg = new Argument<string>("dump") { Description = CliText.Get("Cli_DmpCommand_CreateModulesCommand_inputArg_Help") };
        var formatOpt = new Option<string>("-f", "--format")
        {
            Description = CliText.Get("Cli_DmpCommand_CreateModulesCommand_formatOpt_Help"),
            DefaultValueFactory = _ => "text"
        };

        var command = new Command("modules", CliText.Get("Cli_DmpCommand_CreateModulesCommand_command_Help"));
        command.Arguments.Add(inputArg);
        command.Options.Add(formatOpt);

        command.SetAction(parseResult =>
        {
            var input = parseResult.GetValue(inputArg)!;
            var format = parseResult.GetValue(formatOpt)!;
            ListModules(input, format);
        });

        return command;
    }

    private static void ListModules(string path, string format)
    {
        var info = ParseDump(path);

        var buildType = MinidumpAnalyzer.DetectBuildType(info) ?? "Unknown";

        AnsiConsole.MarkupLine($"[cyan]Minidump:[/] {Path.GetFileName(path)}");
        AnsiConsole.MarkupLine($"[cyan]Build Type:[/] {buildType}");
        AnsiConsole.MarkupLine($"[cyan]Modules:[/] {info.Modules.Count:N0}");
        AnsiConsole.WriteLine();

        switch (format.ToLowerInvariant())
        {
            case "md":
            case "markdown":
                Console.WriteLine("| Module | Base Address | Size |");
                Console.WriteLine("|--------|-------------|------|");
                foreach (var module in info.Modules.OrderBy(m => m.BaseAddress32))
                {
                    var fileName = Path.GetFileName(module.Name);
                    Console.WriteLine($"| {fileName} | 0x{module.BaseAddress32:X8} | {module.Size / 1024.0:F0} KB |");
                }

                break;

            case "csv":
                Console.WriteLine("Name,BaseAddress,Size,Checksum,Timestamp");
                foreach (var module in info.Modules.OrderBy(m => m.BaseAddress32))
                {
                    var fileName = Path.GetFileName(module.Name);
                    Console.WriteLine(
                        $"{fileName},0x{module.BaseAddress32:X8},{module.Size},{module.Checksum},0x{module.TimeDateStamp:X8}");
                }

                break;

            default:
                var table = new Table().Border(TableBorder.Rounded);
                table.AddColumn(new TableColumn("[bold]#[/]").RightAligned());
                table.AddColumn("[bold]Module[/]");
                table.AddColumn(new TableColumn("[bold]Base Address[/]").RightAligned());
                table.AddColumn(new TableColumn("[bold]Size[/]").RightAligned());
                table.AddColumn("[bold]Checksum[/]");

                for (var i = 0; i < info.Modules.Count; i++)
                {
                    var m = info.Modules[i];
                    var fileName = Path.GetFileName(m.Name);
                    var isExe = fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
                    var nameMarkup = isExe ? $"[green]{fileName}[/]" : fileName;

                    table.AddRow(
                        i.ToString(CultureInfo.InvariantCulture),
                        nameMarkup,
                        $"0x{m.BaseAddress32:X8}",
                        $"{m.Size:N0}",
                        $"0x{m.Checksum:X8}");
                }

                AnsiConsole.Write(table);

                var gameModule = info.FindGameModule();
                if (gameModule != null)
                {
                    AnsiConsole.MarkupLine(
                        $"\n[green]Game module:[/] {Path.GetFileName(gameModule.Name)} at 0x{gameModule.BaseAddress32:X8}");
                }

                break;
        }
    }

    // ===== regions =====

    private static Command CreateRegionsCommand()
    {
        var inputArg = new Argument<string>("dump") { Description = CliText.Get("Cli_DmpCommand_CreateRegionsCommand_inputArg_Help") };

        var command = new Command("regions", CliText.Get("Cli_DmpCommand_CreateRegionsCommand_command_Help"));
        command.Arguments.Add(inputArg);

        command.SetAction(parseResult =>
        {
            var input = parseResult.GetValue(inputArg)!;
            ListRegions(input);
        });

        return command;
    }

    private static void ListRegions(string path)
    {
        var info = ParseDump(path);

        AnsiConsole.MarkupLine($"[cyan]Minidump:[/] {Path.GetFileName(path)}");
        AnsiConsole.MarkupLine(
            $"[cyan]Architecture:[/] {(info.IsXbox360 ? "Xbox 360 (PowerPC)" : $"0x{info.ProcessorArchitecture:X4}")}");
        AnsiConsole.MarkupLine($"[cyan]Memory Regions:[/] {info.MemoryRegions.Count:N0}");
        AnsiConsole.WriteLine();

        var table = new Table();
        table.AddColumn(new TableColumn("#").RightAligned());
        table.AddColumn("VA Start");
        table.AddColumn("VA End");
        table.AddColumn(new TableColumn("Size").RightAligned());
        table.AddColumn("File Offset");

        for (var i = 0; i < info.MemoryRegions.Count; i++)
        {
            var r = info.MemoryRegions[i];
            table.AddRow(
                i.ToString(CultureInfo.InvariantCulture),
                $"0x{r.VirtualAddress:X8}",
                $"0x{r.VirtualAddress + r.Size:X8}",
                $"{r.Size:N0}",
                $"0x{r.FileOffset:X8}");
        }

        AnsiConsole.Write(table);

        var totalSize = info.MemoryRegions.Sum(r => r.Size);
        AnsiConsole.MarkupLine(
            $"\n[dim]Total captured memory: {totalSize:N0} bytes ({totalSize / 1024.0 / 1024.0:F2} MB)[/]");

        var groups = info.GetContiguousRegionGroups();
        AnsiConsole.MarkupLine($"[dim]Contiguous groups: {groups.Count}[/]");
    }

    // ===== va2offset =====

    private static Command CreateVa2OffsetCommand()
    {
        var inputArg = new Argument<string>("dump") { Description = CliText.Get("Cli_DmpCommand_CreateVa2OffsetCommand_inputArg_Help") };
        var vaArg = new Argument<string>("va") { Description = CliText.Get("Cli_DmpCommand_CreateVa2OffsetCommand_vaArg_Help") };

        var command = new Command("va2offset", CliText.Get("Cli_DmpCommand_CreateVa2OffsetCommand_command_Help"));
        command.Arguments.Add(inputArg);
        command.Arguments.Add(vaArg);

        command.SetAction(parseResult =>
        {
            var input = parseResult.GetValue(inputArg)!;
            var vaStr = parseResult.GetValue(vaArg)!;
            ConvertVaToOffset(input, vaStr);
        });

        return command;
    }

    private static void ConvertVaToOffset(string path, string vaStr)
    {
        var info = ParseDump(path);

        if (!TryParseHex(vaStr, out var va))
        {
            AnsiConsole.MarkupLine($"[red]Error: Invalid hex address: {vaStr}[/]");
            Environment.Exit(1);
            return;
        }

        var offset = info.VirtualAddressToFileOffset(va);
        if (offset == null)
        {
            AnsiConsole.MarkupLine($"[red]VA 0x{va:X8} is not captured in the minidump[/]");
            Environment.Exit(1);
            return;
        }

        AnsiConsole.MarkupLine($"VA 0x{va:X8} -> File offset 0x{offset.Value:X8} ({offset.Value:N0})");

        var module = info.FindModuleByVirtualAddress(va);
        if (module != null)
        {
            AnsiConsole.MarkupLine(
                $"[dim]Module: {Path.GetFileName(module.Name)} (base 0x{module.BaseAddress32:X8})[/]");
        }
    }

    // ===== hexdump =====

    private static Command CreateHexDumpCommand()
    {
        var inputArg = new Argument<string>("dump") { Description = CliText.Get("Cli_DmpCommand_CreateHexDumpCommand_inputArg_Help") };
        var addressArg = new Argument<string>("address")
        {
            Description = CliText.Get("Cli_DmpCommand_CreateHexDumpCommand_addressArg_Help")
        };
        var lengthOpt = new Option<int>("-n", "--length")
        {
            Description = CliText.Get("Cli_DmpCommand_CreateHexDumpCommand_lengthOpt_Help"),
            DefaultValueFactory = _ => 256
        };

        var command = new Command("hexdump", CliText.Get("Cli_DmpCommand_CreateHexDumpCommand_command_Help"));
        command.Arguments.Add(inputArg);
        command.Arguments.Add(addressArg);
        command.Options.Add(lengthOpt);

        command.SetAction(parseResult =>
        {
            var input = parseResult.GetValue(inputArg)!;
            var addressStr = parseResult.GetValue(addressArg)!;
            var length = parseResult.GetValue(lengthOpt);
            HexDump(input, addressStr, length);
        });

        return command;
    }

    private static void HexDump(string path, string addressStr, int length)
    {
        if (length <= 0)
        {
            AnsiConsole.MarkupLine($"[red]Error: --length must be a positive byte count (got {length})[/]");
            Environment.Exit(1);
            return;
        }

        var info = ParseDump(path);

        long fileOffset;
        if (addressStr.StartsWith("va:", StringComparison.OrdinalIgnoreCase))
        {
            if (!TryParseHex(addressStr[3..], out var va))
            {
                AnsiConsole.MarkupLine($"[red]Error: Invalid hex address: {addressStr}[/]");
                Environment.Exit(1);
                return;
            }

            var offset = info.VirtualAddressToFileOffset(va);
            if (offset == null)
            {
                AnsiConsole.MarkupLine($"[red]VA 0x{va:X8} is not captured in the minidump[/]");
                Environment.Exit(1);
                return;
            }

            fileOffset = offset.Value;
            AnsiConsole.MarkupLine($"[dim]VA 0x{va:X8} -> File offset 0x{fileOffset:X8}[/]");
        }
        else
        {
            if (!TryParseHex(addressStr, out var fo))
            {
                AnsiConsole.MarkupLine($"[red]Error: Invalid hex address: {addressStr}[/]");
                Environment.Exit(1);
                return;
            }

            fileOffset = fo;

            // Before this guard, an offset past EOF seeked beyond the file, read 0 bytes,
            // printed nothing, and exited 0 — usually because the user pasted a virtual
            // address without the 'va:' prefix.
            var fileLength = new FileInfo(path).Length;
            var resolvesAsVa = info.FindModuleByVirtualAddress(fileOffset) != null ||
                               info.VirtualAddressToFileOffset(fileOffset) != null;
            var classification = ClassifyBareOffset(fileOffset, fileLength, resolvesAsVa);
            if (classification != BareOffsetClassification.InRange)
            {
                AnsiConsole.MarkupLine(
                    $"[red]Error: File offset 0x{fileOffset:X8} is beyond the end of the dump " +
                    $"({fileLength:N0} bytes)[/]");
                if (classification == BareOffsetClassification.OutOfRangeLikelyVirtualAddress)
                {
                    AnsiConsole.MarkupLine(
                        $"[yellow]0x{fileOffset:X8} looks like a virtual address — retry with the " +
                        $"'va:' prefix: hexdump <dump> va:0x{fileOffset:X8}[/]");
                }

                Environment.Exit(1);
                return;
            }

            var va = info.FileOffsetToVirtualAddress(fileOffset);
            if (va != null)
            {
                AnsiConsole.MarkupLine($"[dim]File offset 0x{fileOffset:X8} -> VA 0x{va.Value:X8}[/]");
            }
        }

        AnsiConsole.WriteLine();

        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        fs.Seek(fileOffset, SeekOrigin.Begin);

        var buffer = new byte[length];
        var bytesRead = fs.Read(buffer, 0, length);

        const int bytesPerLine = 16;
        for (var i = 0; i < bytesRead; i += bytesPerLine)
        {
            var lineOffset = fileOffset + i;
            Console.Write($"{lineOffset:X8}  ");

            for (var j = 0; j < bytesPerLine; j++)
            {
                if (i + j < bytesRead)
                {
                    Console.Write($"{buffer[i + j]:X2} ");
                }
                else
                {
                    Console.Write("   ");
                }

                if (j == 7)
                {
                    Console.Write(" ");
                }
            }

            Console.Write(" ");

            for (var j = 0; j < bytesPerLine && i + j < bytesRead; j++)
            {
                var b = buffer[i + j];
                Console.Write(b is >= 32 and < 127 ? (char)b : '.');
            }

            Console.WriteLine();
        }
    }

    /// <summary>
    ///     Classifies a bare hexdump address against the dump file's length. Out-of-range
    ///     values at or above 0x80000000, or that resolve through the module/region tables,
    ///     are almost certainly virtual addresses the user forgot to prefix with 'va:'.
    /// </summary>
    internal static BareOffsetClassification ClassifyBareOffset(
        long offset, long fileLength, bool resolvesAsVirtualAddress)
    {
        if (offset >= 0 && offset < fileLength)
        {
            return BareOffsetClassification.InRange;
        }

        return offset >= 0x80000000L || resolvesAsVirtualAddress
            ? BareOffsetClassification.OutOfRangeLikelyVirtualAddress
            : BareOffsetClassification.OutOfRange;
    }

    private static MinidumpInfo ParseDump(string path)
    {
        if (!File.Exists(path))
        {
            AnsiConsole.MarkupLine($"[red]Error: File not found: {path}[/]");
            Environment.Exit(1);
        }

        var info = MinidumpParser.Parse(path);
        if (!info.IsValid)
        {
            AnsiConsole.MarkupLine("[red]Error: Not a valid minidump file[/]");
            Environment.Exit(1);
        }

        return info;
    }

    private static bool TryParseHex(string str, out long value)
    {
        str = str.Trim();
        if (str.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            str = str[2..];
        }

        return long.TryParse(str, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
    }

    // ===== shared helpers =====

    /// <summary>How a bare (non-'va:'-prefixed) hexdump address relates to the dump file.</summary>
    internal enum BareOffsetClassification
    {
        InRange,
        OutOfRange,
        OutOfRangeLikelyVirtualAddress
    }
}
