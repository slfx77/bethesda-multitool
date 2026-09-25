using System.CommandLine;
using System.Globalization;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Settings;

namespace BethesdaMultitool.CLI.Commands.Mesh;

/// <summary>
///     The <c>mesh</c> debug commands (plan section 5, "Debug commands"; AWE's <c>ModelValidateCommand</c>,
///     <c>ModelFidelityCommand</c> and <c>ModelFormatsCommand</c> are the pattern): <c>validate</c> and <c>fidelity</c>
///     go through the Shared inspection operation, <c>formats</c> prints the Shared format catalog, and <c>dump</c> and
///     <c>package</c> use the workflow's own read path (<see cref="BethesdaModelWorkflow.ReadDocumentAsync" />).
/// </summary>
/// <remarks>
///     Exit codes: the Shared result's for <c>validate</c> and <c>fidelity</c>; 0 for a completed <c>formats</c>,
///     <c>dump</c> or <c>package</c>; 1 with the message on standard error for an IO, access, argument, not-supported or
///     invalid-data failure (including an input no reader recognizes, and an existing package without
///     <c>--overwrite</c>); 130 on cancellation. No command launches Blender.
/// </remarks>
internal static class MeshDebugCommands
{
    /// <summary>Creates <c>mesh validate</c>.</summary>
    public static Command CreateValidate()
    {
        var input = new Argument<string>("input") { Description = "A model file, or a .bsa/.ba2 archive with --entry" };
        var entry = MeshCommand.CreateEntryOption("The model's path inside an archive input");
        var game = MeshCommand.CreateGameOption();
        var platform = MeshCommand.CreatePlatformOption();
        var dataRoot = MeshCommand.CreateDataRootOption();
        var json = new Option<bool>("--json") { Description = "Write the result with the shared model information JSON schema" };
        var command = new Command("validate",
            "Read a model and validate its normalized structure without decoding pixels or planning a writer");
        command.Arguments.Add(input);
        command.Options.Add(entry);
        command.Options.Add(game);
        command.Options.Add(platform);
        command.Options.Add(dataRoot);
        command.Options.Add(json);
        command.SetAction((parse, token) => ExecuteValidateAsync(parse.GetValue(input)!, parse.GetValue(entry),
            parse.GetValue(game), parse.GetValue(json), Console.Out, Console.OpenStandardOutput(), Console.Error, token,
            dataRoots: parse.GetValue(dataRoot), platform: parse.GetValue(platform)));
        return command;
    }

    /// <summary>Creates <c>mesh fidelity</c>.</summary>
    public static Command CreateFidelity()
    {
        var input = new Argument<string>("input") { Description = "A model file, or a .bsa/.ba2 archive with --entry" };
        var format = new Option<string>("--format")
        {
            Description = "The writer whose every fidelity row is resolved, without writing a model",
            Required = true,
            Arity = ArgumentArity.ExactlyOne
        };
        format.AcceptOnlyFromAmong("glb", "blend");
        var scale = MeshCommand.CreateScaleOption();
        var entry = MeshCommand.CreateEntryOption("The model's path inside an archive input");
        var game = MeshCommand.CreateGameOption();
        var platform = MeshCommand.CreatePlatformOption();
        var dataRoot = MeshCommand.CreateDataRootOption();
        var json = new Option<bool>("--json") { Description = "Write the shared model information JSON with every fidelity row" };
        var command = new Command("fidelity",
            "Resolve one writer's complete fidelity through its own preparation, without writing a model or starting a tool");
        command.Arguments.Add(input);
        command.Options.Add(format);
        command.Options.Add(scale);
        command.Options.Add(entry);
        command.Options.Add(game);
        command.Options.Add(platform);
        command.Options.Add(dataRoot);
        command.Options.Add(json);
        command.SetAction((parse, token) => ExecuteFidelityAsync(parse.GetValue(input)!, parse.GetValue(entry),
            parse.GetValue(game), parse.GetValue(format)!, parse.GetValue(scale), parse.GetValue(json), Console.Out,
            Console.OpenStandardOutput(), Console.Error, token, dataRoots: parse.GetValue(dataRoot),
            platform: parse.GetValue(platform)));
        return command;
    }

    /// <summary>Creates <c>mesh formats</c>.</summary>
    public static Command CreateFormats()
    {
        var json = new Option<bool>("--json") { Description = "Write the registered model format catalog as invariant JSON" };
        var command = new Command("formats",
            "List the registered model readers and writers, their variants, unit policies and admission rules");
        command.Options.Add(json);
        command.SetAction((parse, token) => ExecuteFormatsAsync(parse.GetValue(json), Console.Out,
            Console.OpenStandardOutput(), Console.Error, token));
        return command;
    }

    /// <summary>Creates <c>mesh dump</c>.</summary>
    public static Command CreateDump()
    {
        var input = new Argument<string>("input") { Description = "A model file, or a .bsa/.ba2 archive with --entry" };
        var entry = MeshCommand.CreateEntryOption("The model's path inside an archive input");
        var game = MeshCommand.CreateGameOption();
        var platform = MeshCommand.CreatePlatformOption();
        var dataRoot = MeshCommand.CreateDataRootOption();
        var native = new Option<string>("--native")
        {
            Description = "metadata: native-state rows by kind, version and target; full: also their payloads and raw bytes",
            DefaultValueFactory = _ => "metadata"
        };
        native.AcceptOnlyFromAmong("metadata", "full");
        var command = new Command("dump", "Print a deterministic text dump of the model document the reader produces");
        command.Arguments.Add(input);
        command.Options.Add(entry);
        command.Options.Add(game);
        command.Options.Add(platform);
        command.Options.Add(dataRoot);
        command.Options.Add(native);
        command.SetAction((parse, token) => ExecuteDumpAsync(parse.GetValue(input)!, parse.GetValue(entry),
            parse.GetValue(game), ParseNativeDetail(parse.GetValue(native)), Console.Out, Console.Error, token,
            dataRoots: parse.GetValue(dataRoot), platform: parse.GetValue(platform)));
        return command;
    }

    /// <summary>Creates <c>mesh package</c>.</summary>
    public static Command CreatePackage()
    {
        var input = new Argument<string>("input") { Description = "A model file, or a .bsa/.ba2 archive with --entry" };
        var output = new Argument<string>("output_zip") { Description = "The Blender package (.zip) to write" };
        var entry = MeshCommand.CreateEntryOption("The model's path inside an archive input");
        var game = MeshCommand.CreateGameOption();
        var platform = MeshCommand.CreatePlatformOption();
        var dataRoot = MeshCommand.CreateDataRootOption();
        var scale = MeshCommand.CreateScaleOption();
        var overwrite = new Option<bool>("--overwrite") { Description = "Replace an existing package" };
        var command = new Command("package",
            "Write the Blender import package (manifest, streams, images) without running Blender");
        command.Arguments.Add(input);
        command.Arguments.Add(output);
        command.Options.Add(entry);
        command.Options.Add(game);
        command.Options.Add(platform);
        command.Options.Add(dataRoot);
        command.Options.Add(scale);
        command.Options.Add(overwrite);
        command.SetAction((parse, token) => ExecutePackageAsync(parse.GetValue(input)!, parse.GetValue(output)!,
            parse.GetValue(entry), parse.GetValue(game), parse.GetValue(scale), parse.GetValue(overwrite), Console.Out,
            Console.Error, token, dataRoots: parse.GetValue(dataRoot), platform: parse.GetValue(platform)));
        return command;
    }

    /// <summary>Runs <c>mesh validate</c> and writes the Shared text or JSON result.</summary>
    /// <returns>The Shared exit code (0, or 1 for a read or validation failure), 1 for a failure outside a result, or 130.</returns>
    internal static Task<int> ExecuteValidateAsync(string input, string? entry, string? game, bool json,
        TextWriter textOutput, Stream jsonOutput, TextWriter error, CancellationToken cancellationToken,
        ModelMemoryGate? memory = null, IReadOnlyList<string>? dataRoots = null, string? platform = null)
    {
        return GuardAsync(async () =>
        {
            var result = await BethesdaModelWorkflow.ValidateAsync(input, entry, game, platform, dataRoots, memory,
                cancellationToken).ConfigureAwait(false);
            await WriteInfoAsync(result, json, false, textOutput, jsonOutput, cancellationToken).ConfigureAwait(false);
            return result.ExitCode;
        }, error, cancellationToken);
    }

    /// <summary>Runs <c>mesh fidelity</c> and writes the verbose Shared text or JSON result.</summary>
    /// <returns>The Shared exit code, 1 for a failure outside a result, or 130 on cancellation.</returns>
    internal static Task<int> ExecuteFidelityAsync(string input, string? entry, string? game, string format,
        double scale, bool json, TextWriter textOutput, Stream jsonOutput, TextWriter error,
        CancellationToken cancellationToken, ModelMemoryGate? memory = null, IReadOnlyList<string>? dataRoots = null,
        string? platform = null)
    {
        return GuardAsync(async () =>
        {
            var result = await BethesdaModelWorkflow.FidelityAsync(input, entry, format, scale, game, platform,
                dataRoots, memory, cancellationToken).ConfigureAwait(false);
            await WriteInfoAsync(result, json, true, textOutput, jsonOutput, cancellationToken).ConfigureAwait(false);
            return result.ExitCode;
        }, error, cancellationToken);
    }

    /// <summary>Runs <c>mesh formats</c>: captures the catalog and writes it as text or JSON.</summary>
    /// <returns>0, 1 for a catalog or output failure, or 130 on cancellation.</returns>
    internal static Task<int> ExecuteFormatsAsync(bool json, TextWriter textOutput, Stream jsonOutput,
        TextWriter error, CancellationToken cancellationToken)
    {
        return GuardAsync(async () =>
        {
            var catalog = BethesdaModelWorkflow.CreateFormatCatalog(cancellationToken);
            if (json)
            {
                await using var writer = new Utf8JsonWriter(jsonOutput, new JsonWriterOptions { Indented = true });
                ModelFormatJsonFormatter.Write(writer, catalog, cancellationToken);
                await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
            else
            {
                ModelFormatTextFormatter.Write(textOutput, catalog, cancellationToken);
            }

            return 0;
        }, error, cancellationToken);
    }

    /// <summary>Runs <c>mesh dump</c>: reads the model through the workflow's own read path and dumps its document.</summary>
    /// <param name="input">The model file or archive.</param>
    /// <param name="entry">The archive entry path.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="native">The native detail: <see cref="ModelNativeDetail.Full" /> also prints payloads and raw bytes.</param>
    /// <param name="output">The dump's destination.</param>
    /// <param name="error">The destination of a failure message.</param>
    /// <param name="cancellationToken">Cancels reading and dumping.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="dataRoots">Data folders to resolve textures from; null or empty infers one.</param>
    /// <param name="platform">The console a big-endian input was shipped for (x360 or ps3), or null.</param>
    /// <returns>0, 1 with a message (including an input no reader recognizes), or 130 on cancellation.</returns>
    internal static Task<int> ExecuteDumpAsync(string input, string? entry, string? game, ModelNativeDetail native,
        TextWriter output, TextWriter error, CancellationToken cancellationToken, ModelMemoryGate? memory = null,
        IReadOnlyList<string>? dataRoots = null, string? platform = null)
    {
        return GuardAsync(async () =>
        {
            var read = await BethesdaModelWorkflow.ReadDocumentAsync(input, entry, game, platform, dataRoots, native,
                memory, cancellationToken).ConfigureAwait(false);
            await using (read.ConfigureAwait(false))
            {
                ModelDocumentDumper.Write(output, read.Document, native == ModelNativeDetail.Full, Aliases(read),
                    cancellationToken);
            }

            return 0;
        }, error, cancellationToken);
    }

    /// <summary>Runs <c>mesh package</c> and reports the published zip.</summary>
    /// <param name="input">The model file or archive.</param>
    /// <param name="output">The zip to write.</param>
    /// <param name="entry">The archive entry path.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="scale">The finite positive multiplier applied after conversion to meters.</param>
    /// <param name="overwrite">Whether an existing zip may be replaced.</param>
    /// <param name="standardOutput">The report's destination.</param>
    /// <param name="error">The destination of a failure message.</param>
    /// <param name="cancellationToken">Cancels reading, planning and packaging.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="dataRoots">Data folders to resolve textures from; null or empty infers one.</param>
    /// <param name="toolSettings">The external tool settings the Blender preflight reads; null uses the default store.</param>
    /// <param name="platform">The console a big-endian input was shipped for (x360 or ps3), or null.</param>
    /// <returns>0, 1 with a message (an existing package without --overwrite included), or 130 on cancellation.</returns>
    internal static Task<int> ExecutePackageAsync(string input, string output, string? entry, string? game,
        double scale, bool overwrite, TextWriter standardOutput, TextWriter error, CancellationToken cancellationToken,
        ModelMemoryGate? memory = null, IReadOnlyList<string>? dataRoots = null,
        ExternalToolSettings? toolSettings = null, string? platform = null)
    {
        return GuardAsync(async () =>
        {
            var package = await BethesdaModelWorkflow.PackageAsync(input, entry, output, scale, overwrite, game, platform,
                dataRoots, memory, toolSettings, cancellationToken).ConfigureAwait(false);
            await standardOutput.WriteLineAsync("package: " + package.PackagePath).ConfigureAwait(false);
            await standardOutput.WriteLineAsync("bytes: " + package.Bytes.ToString(CultureInfo.InvariantCulture))
                .ConfigureAwait(false);
            await standardOutput.WriteLineAsync("fidelity: blend " + Summary(package.Fidelity)).ConfigureAwait(false);
            await standardOutput.WriteLineAsync("blender: " + (package.BlenderLocated
                ? "located (not used; packaging never runs Blender)"
                : "not located (not needed to package)")).ConfigureAwait(false);
            return 0;
        }, error, cancellationToken);
    }

    /// <summary>Maps the <c>--native</c> value to the reader's native detail.</summary>
    internal static ModelNativeDetail ParseNativeDetail(string? value)
    {
        return string.Equals(value, "full", StringComparison.Ordinal)
            ? ModelNativeDetail.Full
            : ModelNativeDetail.Metadata;
    }

    /// <summary>
    ///     The stable names the dump prints instead of the read's asset source ids (an archive's and the companion
    ///     source's ids are process-local GUIDs, a folder's is its absolute URI).
    /// </summary>
    private static List<KeyValuePair<string, string>> Aliases(BethesdaModelRead read)
    {
        var aliases = new List<KeyValuePair<string, string>> { new(read.InputSourceId, "<input>") };
        if (read.CompanionSourceId is { } companions)
        {
            aliases.Add(new KeyValuePair<string, string>(companions, "<textures>"));
        }

        return aliases;
    }

    /// <summary>One fidelity report as its per-outcome counts and pending count.</summary>
    private static string Summary(ModelFidelityReport report)
    {
        return string.Join(", ", Enum.GetValues<ModelFidelityOutcome>().Select(outcome =>
                   outcome.ToString().ToLowerInvariant() + " " +
                   report.Count(outcome).ToString(CultureInfo.InvariantCulture))) +
               ", pending " + report.PendingCount.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Writes a Shared inspection result as text or JSON; a canceled result is still written in full.</summary>
    private static async Task WriteInfoAsync(ModelInfoResult result, bool json, bool verbose, TextWriter textOutput,
        Stream jsonOutput, CancellationToken cancellationToken)
    {
        var outputToken = result.ExitCode == 130 ? CancellationToken.None : cancellationToken;
        if (json)
        {
            await using var writer = new Utf8JsonWriter(jsonOutput, new JsonWriterOptions { Indented = true });
            ModelInfoJsonFormatter.Write(writer, result, verbose, outputToken);
            await writer.FlushAsync(outputToken).ConfigureAwait(false);
        }
        else
        {
            ModelInfoTextFormatter.Write(textOutput, result, verbose, outputToken);
        }
    }

    /// <summary>Runs one command body with <see cref="MeshCommand" />'s exception mapping.</summary>
    /// <returns>The body's exit code, 130 on caller cancellation, or 1 with the message for an ordinary failure.</returns>
    private static async Task<int> GuardAsync(Func<Task<int>> body, TextWriter error,
        CancellationToken cancellationToken)
    {
        try
        {
            return await body().ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return 130;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ArgumentException
                                            or NotSupportedException or InvalidDataException)
        {
            await error.WriteLineAsync(failure.Message).ConfigureAwait(false);
            return 1;
        }
    }
}
