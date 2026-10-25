using System.CommandLine;
using System.Text;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Xref;
using BethesdaMultitool.Core.Semantic.LoadOrder;

namespace BethesdaMultitool.CLI.Commands.Analysis;

/// <summary>Bounded static FormID evidence. Does not certify gameplay reachability.</summary>
public static class RefsCommand
{
    public static Command Create()
    {
        var command = new Command("refs", CliText.Get("Cli_RefsCommand_Create_command_Help"));
        var input = new Argument<string>("input") { Description = CliText.Get("Cli_RefsCommand_Create_input_Help") };
        var target = new Argument<string>("target") { Description = CliText.Get("Cli_RefsCommand_Create_target_Help") };
        var incoming = new Option<bool>("--in") { Description = CliText.Get("Cli_RefsCommand_Create_incoming_Help") };
        var outgoing = new Option<bool>("--out") { Description = CliText.Get("Cli_RefsCommand_Create_outgoing_Help") };
        var raw = new Option<bool>("--untyped-scan") { Description = CliText.Get("Cli_RefsCommand_Create_raw_Help") };
        var all = new Option<bool>("--all-versions") { Description = CliText.Get("Cli_RefsCommand_Create_all_Help") };
        var kind = new Option<string?>("--kind") { Description = CliText.Get("Cli_RefsCommand_Create_kind_Help") };
        var format = new Option<string>("--format") { DefaultValueFactory = _ => "text", Description = CliText.Get("Cli_RefsCommand_Create_format_Help") };
        var output = new Option<string?>("-o", "--output") { Description = CliText.Get("Cli_RefsCommand_Create_output_Help") };
        var loadOrder = LoadOrderOptions.CreateOption();
        var allowMissing = LoadOrderOptions.CreateAllowMissingMastersOption();
        var roots = new Option<string[]>("--root")
        { Description = CliText.Get("Cli_RefsCommand_Create_roots_Help"), AllowMultipleArgumentsPerToken = true };
        var maxDepth = new Option<int>("--max-depth") { Description = CliText.Get("Cli_RefsCommand_Create_maxDepth_Help"), DefaultValueFactory = _ => 3 };
        var maxNodes = new Option<int>("--max-nodes") { Description = CliText.Get("Cli_RefsCommand_Create_maxNodes_Help"), DefaultValueFactory = _ => 1000 };
        command.Arguments.Add(input); command.Arguments.Add(target);
        foreach (var option in new Option[] { incoming, outgoing, raw, all, kind, format, output, loadOrder, allowMissing, roots, maxDepth, maxNodes })
        { command.Options.Add(option); }
        command.SetAction(async (parse, cancellationToken) =>
        {
            try
            {
                var source = parse.GetValue(input)!;
                var formatValue = parse.GetValue(format)!;
                var json = formatValue.Equals("json", StringComparison.OrdinalIgnoreCase);
                if (!json && !formatValue.Equals("text", StringComparison.OrdinalIgnoreCase))
                { throw new ArgumentException("--format must be text or json."); }
                Logger.SetOutput(Console.Error);
                var specs = parse.GetValue(loadOrder) ?? [];
                var paths = LoadOrderOptions.ResolvePaths(source, specs);
                var order = PluginLoadOrder.Open(paths, specs.Length == 0 || parse.GetValue(allowMissing));
                var index = LoadOrderRecordIndex.Build(order, cancellationToken);
                var selector = parse.GetValue(target)!;
                // A standalone file uses its native ID namespace, even when its MAST files are absent.
                if (specs.Length == 0 && CliHelpers.ParseFormId(selector) != null)
                { selector = $"{Path.GetFileName(source)}:{selector}"; }
                var id = index.ResolveTarget(selector, order);
                var rootIds = (parse.GetValue(roots) ?? []).Select(value => index.ResolveTarget(
                    specs.Length == 0 && CliHelpers.ParseFormId(value) != null ? $"{Path.GetFileName(source)}:{value}" : value, order)).ToList();
                var depth = parse.GetValue(maxDepth); var nodeLimit = parse.GetValue(maxNodes);
                if (depth < 0 || nodeLimit < 1 || rootIds.Distinct().Count() > nodeLimit)
                { throw new ArgumentException("--max-depth must be nonnegative and --max-nodes must be positive and include all roots."); }
                if (rootIds.Any(value => value == 0 || value >> 24 == 0xFF))
                { throw new ArgumentException("--root must identify a static form, not a null, sentinel or runtime-only ID."); }
                var wantsIn = parse.GetValue(incoming); var wantsOut = parse.GetValue(outgoing);
                var report = PluginEdgeScanner.Query(order, index, id, wantsIn || !wantsOut, wantsOut || !wantsIn,
                    parse.GetValue(all), parse.GetValue(raw), parse.GetValue(kind), cancellationToken, rootIds, depth, nodeLimit);
                var destination = parse.GetValue(output);
                await using var stream = destination == null ? Console.OpenStandardOutput() :
                    new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
                if (json)
                {
                    await CliJsonDocumentWriter.WriteAsync(stream, buffer => ReferenceReportWriter.WriteJson(buffer, report), cancellationToken);
                }
                else
                {
                    using var writer = new StreamWriter(stream, new UTF8Encoding(false), leaveOpen: true);
                    ReferenceReportWriter.WriteText(writer, report); await writer.FlushAsync(cancellationToken);
                }
                return 0;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return 130;
            }
            catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                await Console.Error.WriteLineAsync($"refs: {exception.Message}");
                return 1;
            }
        });
        return command;
    }
}
