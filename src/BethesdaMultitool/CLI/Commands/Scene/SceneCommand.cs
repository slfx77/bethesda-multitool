using System.CommandLine;
using System.CommandLine.Invocation;
using System.CommandLine.Parsing;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Mesh;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Settings;

namespace BethesdaMultitool.CLI.Commands.Scene;

/// <summary>
///     The <c>scene</c> command (design section 3.8; cut-2 SCENE-3D plan, slice S0): <c>scene info</c> inspects one scene
///     and <c>scene convert</c> converts scenes to GLB or <c>.blend</c>, through the same Shared operations, planner, skip
///     rules, writers and exit codes as <c>mesh</c> (<see cref="MeshCommand" />), over the scene registry
///     (<see cref="BethesdaSceneRegistration" />): <c>scene</c> resolves placements, <c>mesh</c> exports one authored model.
/// </summary>
/// <remarks>
///     <para>
///         This shell reuses Shared's model operations over its own reader registry
///         (<see cref="BethesdaSceneWorkflow" />), following the adopted S0 ownership decision.
///         2D output (<c>--format png</c>) is cut 4, so <c>--format</c> takes glb or blend.
///     </para>
///     <para>
///         Options: <c>--entry</c> (one container entry) or, for <c>convert</c>, <c>--all</c> (every scene in the
///         container), which a container input requires; <c>--game</c>; <c>--data-root</c> (repeatable); for
///         <c>convert</c>, <c>--format</c>, <c>--scale</c>, <c>--overwrite</c>, <c>--layers default|all|&lt;id,...&gt;</c>,
///         <c>--include lights,markers,collision,editor,terrain</c> (<see cref="SceneLayerOptions" />, which keeps the
///         default-on <c>scene.ceilings</c>) and the three Blender options of <c>mesh convert</c>. <c>scene info</c> adds
///         the <c>dimension:</c> line its reader's format metadata declares (<see cref="SceneDimension" />) after the
///         Shared text; its <c>--json</c> is the Shared document, unchanged.
///     </para>
///     <para>
///         Exit codes: 0 success; 1 a failed or unattempted item, an explicitly named input that is no scene, or an input
///         that cannot be used; 2 a usage error (a parse error anywhere inside <c>scene</c>, <see cref="MapUsageExitCode" />;
///         a container without <c>--entry</c> or <c>--all</c>, or either beside a non-container; an ambiguous input; a plan
///         error or a writer preflight refusal); 130 on cancellation.
///     </para>
/// </remarks>
internal static class SceneCommand
{
    /// <summary>The exit code for a usage error on a <c>scene</c> command, the shared model shells' convention.</summary>
    public const int UsageExitCode = MeshCommand.UsageExitCode;

    /// <summary>The writers <c>scene convert --format</c> accepts (2D <c>png</c> is cut 4).</summary>
    private static readonly string[] ConvertFormats = ["glb", BethesdaModelWorkflow.BlendFormat];

    /// <summary>
    ///     Maps a parse error inside <c>scene</c> to <see cref="UsageExitCode" />, as <see cref="MeshCommand.MapUsageExitCode" />
    ///     does for <c>mesh</c>; System.CommandLine returns 1 for every parse error, and other commands keep that.
    /// </summary>
    /// <param name="parseResult">The root parse result.</param>
    /// <param name="exitCode">The exit code the invocation returned.</param>
    /// <returns><see cref="UsageExitCode" /> for a parse error inside <c>scene</c>, else <paramref name="exitCode" />.</returns>
    internal static int MapUsageExitCode(ParseResult parseResult, int exitCode)
    {
        ArgumentNullException.ThrowIfNull(parseResult);
        if (parseResult.Action is not ParseErrorAction)
        {
            return exitCode;
        }

        for (SymbolResult? current = parseResult.CommandResult; current is not null; current = current.Parent)
        {
            if (current is CommandResult { Command.Name: "scene" })
            {
                return UsageExitCode;
            }
        }

        return exitCode;
    }

    /// <summary>Creates the <c>scene</c> command group.</summary>
    /// <returns>The command.</returns>
    public static Command Create()
    {
        var command = new Command("scene", "Inspect and convert 3D scenes (placed meshes) through the shared model workflow");
        command.Subcommands.Add(CreateInfo());
        command.Subcommands.Add(CreateConvert());
        return command;
    }

    /// <summary>The <c>--game</c> option of the scene commands.</summary>
    /// <returns>The option.</returns>
    internal static Option<string?> CreateGameOption()
    {
        return new Option<string?>("--game")
        {
            Description = "The game whose world units apply (battlespire for a BS6 level, bos for a Brotherhood of Steel " +
                          "level); auto or omitted means the " +
                          "scene's own game (a classic install the input sits in is detected)"
        };
    }

    /// <summary>The <c>--data-root</c> option of the scene commands.</summary>
    /// <returns>The option.</returns>
    internal static Option<string[]?> CreateDataRootOption()
    {
        return new Option<string[]?>("--data-root")
        {
            Description = "A data folder the scene's meshes, textures and palettes resolve from; repeat for more. " +
                          "Omitted: the classic install the input sits in, then the input's own folder",
            Arity = ArgumentArity.OneOrMore,
            AllowMultipleArgumentsPerToken = false
        };
    }

    /// <summary>The <c>--layers</c> option of <c>scene convert</c>.</summary>
    /// <returns>The option.</returns>
    internal static Option<string?> CreateLayersOption()
    {
        return new Option<string?>("--layers")
        {
            Description = "default (the source's default-on layers), all (every layer as its own alternative), or a " +
                          "comma-separated list of layer ids",
            HelpName = "default|all|ids",
            Arity = ArgumentArity.ExactlyOne
        };
    }

    /// <summary>The <c>--include</c> option of <c>scene convert</c>.</summary>
    /// <returns>The option.</returns>
    internal static Option<string[]?> CreateIncludeOption()
    {
        return new Option<string[]?>("--include")
        {
            Description = "Also write these default-off content kinds, comma-separated or repeated: " +
                          string.Join(", ", SceneLayerKinds.IncludeKinds) +
                          " (the default-on ceilings stay drawn)",
            HelpName = "kinds",
            Arity = ArgumentArity.OneOrMore,
            AllowMultipleArgumentsPerToken = false
        };
    }

    /// <summary>
    ///     The parse-time check of <c>--entry</c> with <c>--all</c>, and of <c>--layers</c> with <c>--include</c>
    ///     (<see cref="SceneLayerOptions.TryCreate" />). Like <see cref="MeshCommand.ValidateBlenderOptions" /> it reads the
    ///     options' tokens without converting them: an option given without the token count its arity takes is left to
    ///     that option's own usage error.
    /// </summary>
    /// <param name="result">The <c>scene convert</c> command result.</param>
    /// <param name="entry">The <c>--entry</c> option.</param>
    /// <param name="all">The <c>--all</c> option.</param>
    /// <param name="layers">The <c>--layers</c> option.</param>
    /// <param name="include">The <c>--include</c> option.</param>
    internal static void ValidateSelection(CommandResult result, Option<string?> entry, Option<bool> all,
        Option<string?> layers, Option<string[]?> include)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.GetResult(entry) is { Implicit: false } && result.GetResult(all) is { Implicit: false } allGiven &&
            !allGiven.Tokens.Any(static token => string.Equals(token.Value, "false", StringComparison.OrdinalIgnoreCase)))
        {
            result.AddError(BethesdaSceneWorkflow.EntryExcludesAll);
        }

        string? layersText = null;
        if (result.GetResult(layers) is { Implicit: false } layersGiven)
        {
            if (layersGiven.Tokens.Count != 1)
            {
                return;
            }

            layersText = layersGiven.Tokens[0].Value;
        }

        List<string>? includeValues = null;
        if (result.GetResult(include) is { Implicit: false } includeGiven)
        {
            if (includeGiven.Tokens.Count == 0)
            {
                return;
            }

            includeValues = includeGiven.Tokens.Select(static token => token.Value).ToList();
        }

        if (!SceneLayerOptions.TryCreate(layersText, includeValues, out _, out var error))
        {
            result.AddError(error!);
        }
    }

    /// <summary>Runs <c>scene info</c> and writes the Shared text (with the dimension line) or JSON result.</summary>
    /// <param name="input">The scene file or container.</param>
    /// <param name="entry">The container entry, or null.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="json">Whether to write the Shared JSON instead of text.</param>
    /// <param name="verbose">Whether to include source metadata and every writer fidelity row.</param>
    /// <param name="textOutput">Receives the text result.</param>
    /// <param name="jsonOutput">Receives the JSON result.</param>
    /// <param name="error">Receives a usage error or a failure outside a result.</param>
    /// <param name="cancellationToken">Cancels the inspection.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="dataRoots">Data folders companions resolve from, earlier first; null or empty infers them.</param>
    /// <param name="readers">The reader registry; null uses <see cref="BethesdaSceneRegistration.CreateReaders" />.</param>
    /// <returns>The Shared exit code, 2 for a usage error, 1 for a failure outside a result, or 130 on cancellation.</returns>
    internal static async Task<int> ExecuteInfoAsync(string input, string? entry, string? game, bool json, bool verbose,
        TextWriter textOutput, Stream jsonOutput, TextWriter error, CancellationToken cancellationToken,
        ModelMemoryGate? memory = null, IReadOnlyList<string>? dataRoots = null, ModelSourceRegistry? readers = null)
    {
        ArgumentNullException.ThrowIfNull(textOutput);
        ArgumentNullException.ThrowIfNull(jsonOutput);
        ArgumentNullException.ThrowIfNull(error);
        try
        {
            var registry = readers ?? BethesdaSceneRegistration.CreateReaders();
            var result = await BethesdaSceneWorkflow.InfoAsync(input, entry, game, dataRoots, memory, cancellationToken,
                registry).ConfigureAwait(false);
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
                if (BethesdaSceneWorkflow.DescribeDimension(result, registry) is { } dimension)
                {
                    await textOutput.WriteLineAsync("dimension: " + dimension).ConfigureAwait(false);
                }
            }

            return result.ExitCode;
        }
        catch (SceneUsageException failure)
        {
            await error.WriteLineAsync(failure.Message).ConfigureAwait(false);
            return UsageExitCode;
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

    /// <summary>
    ///     Runs <c>scene convert</c> and writes the Shared per-item accounting. The selected writer's preflight runs first, as
    ///     for <c>mesh convert</c>: its refusal is a plan error (exit 2) and nothing is read.
    /// </summary>
    /// <param name="request">The parsed conversion request.</param>
    /// <param name="standardOutput">Receives the Shared per-item accounting.</param>
    /// <param name="error">Receives a usage error, a refusal or a failure outside a result.</param>
    /// <param name="cancellationToken">Cancels preflight, planning, reading, writing and external execution.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="toolSettings">The shared external-tool settings, or null for the default per-user store.</param>
    /// <param name="readers">The reader registry; null uses <see cref="BethesdaSceneRegistration.CreateReaders" />.</param>
    /// <returns>
    ///     The Shared exit code, <see cref="UsageExitCode" /> for a usage error or a preflight refusal, 1 for a failure outside
    ///     a result, or 130 on cancellation.
    /// </returns>
    internal static async Task<int> ExecuteConvertAsync(SceneConvertRequest request, TextWriter standardOutput,
        TextWriter error, CancellationToken cancellationToken, ModelMemoryGate? memory = null,
        ExternalToolSettings? toolSettings = null, ModelSourceRegistry? readers = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(standardOutput);
        ArgumentNullException.ThrowIfNull(error);
        try
        {
            if (!SceneLayerOptions.TryCreate(request.Layers, request.Include, out var layers, out var layerError))
            {
                await error.WriteLineAsync(layerError).ConfigureAwait(false);
                return UsageExitCode;
            }

            var options = new ModelConvertOptions(request.Format, request.Scale, request.Overwrite, layers,
                BethesdaModelWorkflow.CreateBlenderWriterOptions(request.Blender, request.BlenderMemory,
                    request.BlenderTimeout));
            if (await BethesdaModelWorkflow.PreflightWriterAsync(options, toolSettings, cancellationToken)
                    .ConfigureAwait(false) is { } refusal)
            {
                await error.WriteLineAsync(MeshCommand.PreflightRefusalPrefix + refusal).ConfigureAwait(false);
                return UsageExitCode;
            }

            var result = await BethesdaSceneWorkflow.ConvertAsync(request.Input, request.Entry, request.All,
                request.Output, options, request.Game, request.DataRoots, memory, cancellationToken, toolSettings,
                readers).ConfigureAwait(false);
            ModelConvertTextFormatter.Write(standardOutput, result,
                result.ExitCode == 130 ? CancellationToken.None : cancellationToken);
            return result.ExitCode;
        }
        catch (SceneUsageException failure)
        {
            await error.WriteLineAsync(failure.Message).ConfigureAwait(false);
            return UsageExitCode;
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

    /// <summary>Creates <c>scene info</c>.</summary>
    private static Command CreateInfo()
    {
        var input = new Argument<string>("input")
        {
            Description = "A scene file (a Battlespire .BS6 level, a Brotherhood of Steel level .DDF), or a container (" +
                          BethesdaSceneWorkflow.ContainerKinds + ") with --entry"
        };
        var entry = MeshCommand.CreateEntryOption(
            "The scene's path inside a container input (for example L8.BS6, or DATA/C1/BAR/BAR.DDF in a disc image)");
        var game = CreateGameOption();
        var dataRoot = CreateDataRootOption();
        var json = new Option<bool>("--json") { Description = "Write the invariant model information JSON" };
        var verbose = new Option<bool>("--verbose", "-v")
        {
            Description = "Include source metadata and every writer fidelity row"
        };
        var command = new Command("info",
            "Inspect a scene: dimension, structure, units, textures and each writer's fidelity plan");
        command.Arguments.Add(input);
        command.Options.Add(entry);
        command.Options.Add(game);
        command.Options.Add(dataRoot);
        command.Options.Add(json);
        command.Options.Add(verbose);
        command.SetAction((parse, token) => ExecuteInfoAsync(parse.GetValue(input)!, parse.GetValue(entry),
            parse.GetValue(game), parse.GetValue(json), parse.GetValue(verbose), Console.Out,
            Console.OpenStandardOutput(), Console.Error, token, dataRoots: parse.GetValue(dataRoot)));
        return command;
    }

    /// <summary>Creates <c>scene convert</c>.</summary>
    private static Command CreateConvert()
    {
        var input = new Argument<string>("input")
        {
            Description = "A scene file, a directory of scenes, or a container (" + BethesdaSceneWorkflow.ContainerKinds +
                          ") with --entry or --all (a disc image takes --entry only)"
        };
        var output = new Argument<string>("output_path")
        {
            Description = "An output directory, or an exact file name for one input"
        };
        var entry = MeshCommand.CreateEntryOption("For a container input, the one scene to convert (or use --all)");
        var all = new Option<bool>("--all") { Description = "For a container input, convert every scene it holds" };
        var game = CreateGameOption();
        var dataRoot = CreateDataRootOption();
        var format = new Option<string>("--format") { Description = "Output writer", DefaultValueFactory = _ => "glb" };
        format.AcceptOnlyFromAmong(ConvertFormats);
        var scale = MeshCommand.CreateScaleOption();
        var overwrite = new Option<bool>("--overwrite")
        {
            Description = "Replace existing scene outputs; reports are never overwritten"
        };
        var layers = CreateLayersOption();
        var include = CreateIncludeOption();
        var blender = MeshCommand.CreateBlenderOption();
        var blenderMemory = MeshCommand.CreateBlenderMemoryOption();
        var blenderTimeout = MeshCommand.CreateBlenderTimeoutOption();
        var command = new Command("convert", "Convert scenes through the shared GLB or Blender writer");
        command.Arguments.Add(input);
        command.Arguments.Add(output);
        command.Options.Add(entry);
        command.Options.Add(all);
        command.Options.Add(game);
        command.Options.Add(dataRoot);
        command.Options.Add(format);
        command.Options.Add(scale);
        command.Options.Add(overwrite);
        command.Options.Add(layers);
        command.Options.Add(include);
        command.Options.Add(blender);
        command.Options.Add(blenderMemory);
        command.Options.Add(blenderTimeout);
        command.Validators.Add(result =>
        {
            MeshCommand.ValidateBlenderOptions(result, format, blender, blenderMemory, blenderTimeout);
            ValidateSelection(result, entry, all, layers, include);
        });
        command.SetAction((parse, token) => ExecuteConvertAsync(
            new SceneConvertRequest(parse.GetValue(input)!, parse.GetValue(output)!, parse.GetValue(format)!)
            {
                Entry = parse.GetValue(entry),
                All = parse.GetValue(all),
                Game = parse.GetValue(game),
                DataRoots = parse.GetValue(dataRoot),
                Scale = parse.GetValue(scale),
                Overwrite = parse.GetValue(overwrite),
                Layers = parse.GetValue(layers),
                Include = parse.GetValue(include),
                Blender = parse.GetValue(blender),
                BlenderMemory = parse.GetValue(blenderMemory),
                BlenderTimeout = parse.GetValue(blenderTimeout)
            },
            Console.Out, Console.Error, token));
        return command;
    }
}
