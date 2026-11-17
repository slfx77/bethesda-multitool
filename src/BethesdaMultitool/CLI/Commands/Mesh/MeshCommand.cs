using System.CommandLine;
using System.CommandLine.Invocation;
using System.CommandLine.Parsing;
using System.Globalization;
using System.Text.Json;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Slfx77.Multitool.Core.Settings;
using Slfx77.Multitool.Media.Blender;

namespace BethesdaMultitool.CLI.Commands.Mesh;

/// <summary>
///     The shared <c>mesh</c> command (design section 3): <c>mesh info</c> inspects one model and <c>mesh convert</c>
///     converts models to GLB or <c>.blend</c> through the Shared operations; the debug commands <c>validate</c>,
///     <c>fidelity</c>, <c>formats</c>, <c>dump</c> and <c>package</c> live in <see cref="MeshDebugCommands" /> (plan
///     section 5). Legacy <c>export nif</c> and <c>classic mesh export</c> are unchanged.
/// </summary>
internal static class MeshCommand
{
    /// <summary>The exit code for a usage error on a <c>mesh</c> command, the shared model shells' convention.</summary>
    public const int UsageExitCode = 2;

    /// <summary>
    ///     The input description of the commands that read one model: a loose file, one archive entry, or one member model of
    ///     an Oblivion PSP pack.
    /// </summary>
    internal static string SingleInputDescription =>
        CliText.Format("Cli_MeshCommand_SingleInputDescription",
            BethesdaModelWorkflow.ArchiveKinds + ", or " + BethesdaModelWorkflow.MemberContainerKinds);

    /// <summary>The usage error of a Blender option given with another writer (the GLB writer takes no options).</summary>
    internal const string BlenderOptionsNeedBlend =
        "--blender, --blender-memory and --blender-timeout apply to --format blend only.";

    /// <summary>The plan-error label of a writer preflight refusal, as the Shared convert formatter prints one.</summary>
    internal const string PreflightRefusalPrefix = "plan error [writer-preflight]: ";

    /// <summary>
    ///     The usage error of a <c>--light</c> value other than <c>game</c> or <c>none</c> handed to
    ///     <see cref="ExecuteConvertAsync" /> or <c>SceneCommand.ExecuteConvertAsync</c> directly (the parser refuses it
    ///     on the command line first: <see cref="CreateLightOption" />).
    /// </summary>
    internal const string LightValueRefusal =
        "--light takes " + ClassicExportLight.GameValue + " or " + ClassicExportLight.NoneValue + ".";

    /// <summary>The writers <c>mesh convert --format</c> accepts.</summary>
    private static readonly string[] ConvertFormats = ["glb", BethesdaModelWorkflow.BlendFormat];

    /// <summary>
    ///     Maps a parse error on a <c>mesh</c> command to <see cref="UsageExitCode" />, as AWE's model shell does;
    ///     System.CommandLine returns 1 for every parse error, and other commands keep that.
    /// </summary>
    /// <param name="parseResult">The root parse result.</param>
    /// <param name="exitCode">The exit code the invocation returned.</param>
    /// <returns><see cref="UsageExitCode" /> for a parse error inside <c>mesh</c>, else <paramref name="exitCode" />.</returns>
    internal static int MapUsageExitCode(ParseResult parseResult, int exitCode)
    {
        ArgumentNullException.ThrowIfNull(parseResult);
        if (parseResult.Action is not ParseErrorAction)
        {
            return exitCode;
        }

        for (SymbolResult? current = parseResult.CommandResult; current is not null; current = current.Parent)
        {
            if (current is CommandResult { Command.Name: "mesh" })
            {
                return UsageExitCode;
            }
        }

        return exitCode;
    }

    /// <summary>Creates the <c>mesh</c> command group.</summary>
    public static Command Create()
    {
        var command = new Command("mesh", CliText.Get("Cli_MeshCommand_Create_command_Help"));
        command.Subcommands.Add(CreateInfo());
        command.Subcommands.Add(CreateConvert());
        command.Subcommands.Add(MeshDebugCommands.CreateValidate());
        command.Subcommands.Add(MeshDebugCommands.CreateFidelity());
        command.Subcommands.Add(MeshDebugCommands.CreateFormats());
        command.Subcommands.Add(MeshDebugCommands.CreateDump());
        command.Subcommands.Add(MeshDebugCommands.CreatePackage());
        command.Subcommands.Add(MeshCensusCommand.Create());
        CliOptionValueGrammar.Apply(command);
        return command;
    }

    /// <summary>Creates <c>mesh info</c>.</summary>
    private static Command CreateInfo()
    {
        var input = new Argument<string>("input") { Description = SingleInputDescription };
        var entry = CreateEntryOption(CliText.Get("Cli_MeshCommand_CreateEntryOption_Help1"));
        var game = CreateGameOption();
        var platform = CreatePlatformOption();
        var skeleton = CreateSkeletonOption();
        var dataRoot = CreateDataRootOption();
        var json = new Option<bool>("--json") { Description = CliText.Get("Cli_MeshCommand_CreateInfo_json_Help") };
        var verbose = new Option<bool>("--verbose", "-v") { Description = CliText.Get("Cli_MeshCommand_CreateInfo_verbose_Help") };
        var command = new Command("info", CliText.Get("Cli_MeshCommand_CreateInfo_command_Help"));
        command.Arguments.Add(input);
        command.Options.Add(entry);
        command.Options.Add(game);
        command.Options.Add(platform);
        command.Options.Add(skeleton);
        command.Options.Add(dataRoot);
        command.Options.Add(json);
        command.Options.Add(verbose);
        command.SetAction((parse, token) => ExecuteInfoAsync(parse.GetValue(input)!, parse.GetValue(entry),
            parse.GetValue(game), parse.GetValue(json), parse.GetValue(verbose), Console.Out,
            Console.OpenStandardOutput(), Console.Error, token, dataRoots: parse.GetValue(dataRoot),
            platform: parse.GetValue(platform), skeleton: parse.GetValue(skeleton)));
        return command;
    }

    /// <summary>Creates <c>mesh convert</c>.</summary>
    private static Command CreateConvert()
    {
        var input = new Argument<string>("input")
        {
            Description = CliText.Format("Cli_MeshCommand_CreateConvert_input_Help",
                BethesdaModelWorkflow.ArchiveKinds + ", or " + BethesdaModelWorkflow.MemberContainerKinds)
        };
        var output = new Argument<string>("output_path") { Description = CliText.Get("Cli_MeshCommand_CreateConvert_output_Help") };
        var entry = CreateEntryOption(CliText.Get("Cli_MeshCommand_CreateEntryOption_Help2"));
        var game = CreateGameOption();
        var platform = CreatePlatformOption();
        var skeleton = CreateSkeletonOption();
        var dataRoot = CreateDataRootOption();
        var format = new Option<string>("--format") { Description = CliText.Get("Cli_MeshCommand_CreateConvert_format_Help"), DefaultValueFactory = _ => "glb" };
        format.AcceptOnlyFromAmong(ConvertFormats);
        var scale = CreateScaleOption();
        var layers = MeshLayerOptions.Create();
        var overwrite = new Option<bool>("--overwrite") { Description = CliText.Get("Cli_MeshCommand_CreateConvert_overwrite_Help") };
        var blender = CreateBlenderOption();
        var blenderMemory = CreateBlenderMemoryOption();
        var blenderTimeout = CreateBlenderTimeoutOption();
        var light = CreateLightOption();
        var command = new Command("convert", CliText.Get("Cli_MeshCommand_CreateConvert_command_Help"));
        command.Arguments.Add(input);
        command.Arguments.Add(output);
        command.Options.Add(entry);
        command.Options.Add(game);
        command.Options.Add(platform);
        command.Options.Add(skeleton);
        command.Options.Add(dataRoot);
        command.Options.Add(format);
        command.Options.Add(scale);
        command.Options.Add(layers);
        command.Options.Add(overwrite);
        command.Options.Add(blender);
        command.Options.Add(blenderMemory);
        command.Options.Add(blenderTimeout);
        command.Options.Add(light);
        command.Validators.Add(result =>
            ValidateBlenderOptions(result, format, blender, blenderMemory, blenderTimeout));
        command.SetAction((parse, token) => ExecuteConvertAsync(parse.GetValue(input)!, parse.GetValue(output)!,
            parse.GetValue(entry), parse.GetValue(game), parse.GetValue(format)!, parse.GetValue(scale),
            parse.GetValue(overwrite), Console.Out, Console.Error, token, dataRoots: parse.GetValue(dataRoot),
            platform: parse.GetValue(platform), skeleton: parse.GetValue(skeleton), blender: parse.GetValue(blender),
            blenderMemory: parse.GetValue(blenderMemory), blenderTimeout: parse.GetValue(blenderTimeout),
            layers: parse.GetValue(layers), light: parse.GetValue(light)!));
        return command;
    }

    /// <summary>
    ///     The <c>--light</c> option of <c>mesh convert</c> and <c>scene convert</c> (LIT-EXPORT design 2026-11-11, section
    ///     5): <c>game</c>, the default, exports with the game's own light baked into the textures at one reference state;
    ///     <c>none</c> writes the plain unlit colors. The parser refuses any other value (a usage error, exit
    ///     <see cref="UsageExitCode" />). Under <c>mesh convert</c> the only lit format is the Shadowkey zone (its
    ///     <c>game</c> read is its read without the option), so its help is its own; every other model format, a
    ///     Battlespire <c>.3D</c> or a Redguard <c>.3DC</c> included, ignores the choice. <c>scene convert</c> replaces the
    ///     description with its own (Arena, Battlespire and Redguard scenes). The inspecting commands (<c>info</c>,
    ///     <c>validate</c>) take no choice: they read the source pixel-free.
    /// </summary>
    /// <returns>The option.</returns>
    internal static Option<string> CreateLightOption()
    {
        var option = new Option<string>("--light")
        {
            Description = CliText.Get("Cli_MeshCommand_CreateLightOption_Description_Help"),
            HelpName = ClassicExportLight.GameValue + "|" + ClassicExportLight.NoneValue,
            DefaultValueFactory = _ => ClassicExportLight.GameValue,
            Arity = ArgumentArity.ExactlyOne
        };
        option.AcceptOnlyFromAmong(ClassicExportLight.GameValue, ClassicExportLight.NoneValue);
        option.Validators.Add(result =>
        {
            // An adjacent option token can bypass the parser's allowed-value validation.
            if (!result.Implicit && (result.Tokens.Count != 1 ||
                !ClassicExportLight.TryParseMode(result.Tokens[0].Value, out _)))
            {
                result.AddError(LightValueRefusal);
            }
        });
        return option;
    }

    /// <summary>
    ///     The <c>--blender</c> option (design section 3.3): the Blender executable or its installation folder for this
    ///     run, a fully qualified path. It overrides the saved shared setting and discovery, and a selection that is
    ///     missing, unreadable or too old is an error, never a fall-through (design section 3.9).
    /// </summary>
    internal static Option<string?> CreateBlenderOption()
    {
        return new Option<string?>("--blender")
        {
            Description = CliText.Format("Cli_MeshCommand_BlenderHelp", BlenderToolDescriptor.MinimumVersion.ToString(2)),
            HelpName = "path",
            Arity = ArgumentArity.ExactlyOne
        };
    }

    /// <summary>
    ///     The <c>--blender-memory</c> option (design section 3.3): the Blender job's memory ceiling in GiB, passed to the
    ///     Shared writer exactly as typed; omitted, Shared's default applies
    ///     (<see cref="BethesdaModelWorkflow.BlenderWriterDefaults" />).
    /// </summary>
    internal static Option<string?> CreateBlenderMemoryOption()
    {
        var defaults = BethesdaModelWorkflow.BlenderWriterDefaults();
        return new Option<string?>("--blender-memory")
        {
            Description = CliText.Format("Cli_MeshCommand_CreateBlenderMemoryOption_Description_Help", defaults[BethesdaModelWorkflow.BlenderMemoryOptionKey]),
            HelpName = "GiB",
            Arity = ArgumentArity.ExactlyOne
        };
    }

    /// <summary>
    ///     The <c>--blender-timeout</c> option (design section 3.3): the Blender run's deadline in minutes, passed to the
    ///     Shared writer exactly as typed; omitted, Shared's default applies
    ///     (<see cref="BethesdaModelWorkflow.BlenderWriterDefaults" />).
    /// </summary>
    internal static Option<string?> CreateBlenderTimeoutOption()
    {
        var defaults = BethesdaModelWorkflow.BlenderWriterDefaults();
        return new Option<string?>("--blender-timeout")
        {
            Description = CliText.Format("Cli_MeshCommand_CreateBlenderTimeoutOption_Description_Help", defaults[BethesdaModelWorkflow.BlenderTimeoutOptionKey]),
            HelpName = "minutes",
            Arity = ArgumentArity.ExactlyOne
        };
    }

    /// <summary>
    ///     The parse-time check of the Blender options (a usage error, exit <see cref="UsageExitCode" />): they need
    ///     <c>--format blend</c>, and their values must pass the Shared writer's own option rules
    ///     (<see cref="BethesdaModelWorkflow.ValidateBlenderWriterOptions" />, which locates nothing). A well-formed but
    ///     stale <c>--blender</c> path is refused by the writer's preflight when the command runs.
    /// </summary>
    /// <remarks>
    ///     System.CommandLine runs a command's validators before its options' own arity and allowed-value checks, and
    ///     <c>GetValue</c> throws (an unhandled exception, not a usage error) on a value those checks would refuse, as
    ///     AWE's model shell records. So this reads the options' tokens without converting them: an option given without
    ///     exactly one token, or a <c>--format</c> outside the accepted writers, is left to that option's own usage error.
    /// </remarks>
    internal static void ValidateBlenderOptions(CommandResult result, Option<string> format, Option<string?> blender,
        Option<string?> memory, Option<string?> timeout)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(format);
        if (!TryGetToken(result, blender, out var blenderText) || !TryGetToken(result, memory, out var memoryText) ||
            !TryGetToken(result, timeout, out var timeoutText) || !TryGetToken(result, format, out var formatText))
        {
            return;
        }

        var options = BethesdaModelWorkflow.CreateBlenderWriterOptions(blenderText, memoryText, timeoutText);
        if (options.Count == 0)
        {
            return;
        }

        // An omitted --format is the option's default; a value outside the accepted writers is its own error.
        var writer = formatText ?? format.GetDefaultValue() as string;
        if (writer is null || Array.IndexOf(ConvertFormats, writer) < 0)
        {
            return;
        }

        if (!string.Equals(writer, BethesdaModelWorkflow.BlendFormat, StringComparison.Ordinal))
        {
            result.AddError(BlenderOptionsNeedBlend);
            return;
        }

        if (BethesdaModelWorkflow.ValidateBlenderWriterOptions(options) is { } refusal)
        {
            result.AddError(refusal);
        }
    }

    /// <summary>
    ///     The text of an option as the command line gave it, read without converting it: true with null when the option
    ///     was not given, true with the token's text when it has exactly one token, and false when it has another count,
    ///     which the option's own arity check reports.
    /// </summary>
    private static bool TryGetToken(CommandResult result, Option option, out string? text)
    {
        text = null;
        if (result.GetResult(option) is not { Implicit: false } given)
        {
            return true;
        }

        if (given.Tokens.Count != 1)
        {
            return false;
        }

        text = given.Tokens[0].Value;
        return true;
    }

    /// <summary>
    ///     The conversion options <c>mesh convert</c> builds: the writer, scale, layer and overwrite policy, and the Blender
    ///     writer's option bag from the three Blender options
    ///     (<see cref="BethesdaModelWorkflow.CreateBlenderWriterOptions" />; empty when none is given, as the GLB writer
    ///     requires).
    /// </summary>
    internal static ModelConvertOptions CreateConvertOptions(string format, double scale, bool overwrite,
        string? blender, string? blenderMemory, string? blenderTimeout, ModelLayerSelection? layers = null)
    {
        return new ModelConvertOptions(format, scale, overwrite, layers: layers,
            writerOptions: BethesdaModelWorkflow.CreateBlenderWriterOptions(blender, blenderMemory, blenderTimeout));
    }

    /// <summary>The archive entry option shared by the subcommands.</summary>
    internal static Option<string?> CreateEntryOption(string description)
    {
        return new Option<string?>("--entry", "-e") { Description = description };
    }

    /// <summary>
    ///     The game option: which game's world units apply. NIF files take <c>fnv</c>, <c>fo3</c> or a Gamebryo game name
    ///     (default: not established, FNV's value assumed); since cut-1c slice 8 the classic XnGine <c>.3D</c> and
    ///     <c>.3DC</c> files take <c>daggerfall</c>, <c>battlespire</c> or <c>redguard</c>. Omitted (or <c>auto</c>), a
    ///     classic install the input sits in is detected instead and recorded under its own option key, which no NIF read
    ///     consults. A value that names a game the file cannot belong to fails the read.
    /// </summary>
    internal static Option<string?> CreateGameOption()
    {
        return new Option<string?>("--game")
        {
            Description = CliText.Get("Cli_MeshCommand_CreateGameOption_Description_Help")
        };
    }

    /// <summary>
    ///     The platform option: the console a big-endian (X360 or PS3) NIF was shipped for. It selects only the byte
    ///     order of packed vertex colors, the one measured difference between the consoles; omitted, X360 is assumed
    ///     and the reader reports every packed color stream it decodes under that assumption.
    /// </summary>
    internal static Option<string?> CreatePlatformOption()
    {
        var option = new Option<string?>("--platform")
        {
            Description = CliText.Get("Cli_MeshCommand_CreatePlatformOption_option_Help")
        };
        option.AcceptOnlyFromAmong("x360", "ps3");
        return option;
    }

    /// <summary>
    ///     The skeleton option (cut-1b slice 10, plan section 1.7): the <c>skeleton.nif</c> file a <c>.kf</c> animation
    ///     stream binds to, which wins over the nearest ancestor <c>skeleton.nif</c> of the stream's own path. It names a
    ///     file and switches no behavior: a <c>.nif</c> input ignores it. It sets the
    ///     <see cref="BethesdaModelRegistration.SkeletonOption" /> app option.
    /// </summary>
    internal static Option<string?> CreateSkeletonOption()
    {
        return new Option<string?>("--skeleton")
        {
            Description = CliText.Get("Cli_MeshCommand_CreateSkeletonOption_Description_Help"),
            Arity = ArgumentArity.ExactlyOne
        };
    }

    /// <summary>
    ///     The data-root option: data folders textures resolve from, earlier first (repeatable). Omitted, the nearest
    ///     ancestor of the input holding a <c>textures</c> folder is used (an archive input's own folder); for an input
    ///     the classic XnGine readers take, the classic install it sits in and its own folder (cut-1c slice 8).
    /// </summary>
    internal static Option<string[]?> CreateDataRootOption()
    {
        return new Option<string[]?>("--data-root")
        {
            Description = CliText.Get("Cli_MeshCommand_CreateDataRootOption_Description_Help"),
            Arity = ArgumentArity.OneOrMore,
            AllowMultipleArgumentsPerToken = false
        };
    }

    /// <summary>The scale option: a finite positive multiplier applied after conversion to meters (default 1).</summary>
    internal static Option<double> CreateScaleOption()
    {
        return new Option<double>("--scale")
        {
            Description = CliText.Get("Cli_MeshCommand_CreateScaleOption_Description_Help"),
            DefaultValueFactory = _ => 1d,
            Arity = ArgumentArity.ExactlyOne,
            CustomParser = result => ParsePositiveNumber(result, "--scale")
        };
    }

    /// <summary>Parses a finite positive invariant-culture number.</summary>
    internal static double ParsePositiveNumber(ArgumentResult result, string optionName)
    {
        if (result.Tokens.Count == 1 && double.TryParse(result.Tokens[0].Value, NumberStyles.Float,
                CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) && value > 0)
        {
            return value;
        }

        result.AddError($"{optionName} requires a finite positive number using a decimal point.");
        return 0;
    }

    /// <summary>Runs <c>mesh info</c> and writes the Shared text or JSON result.</summary>
    /// <returns>The Shared exit code, 1 for a failure outside a result, or 130 on cancellation.</returns>
    internal static async Task<int> ExecuteInfoAsync(string input, string? entry, string? game, bool json, bool verbose,
        TextWriter textOutput, Stream jsonOutput, TextWriter error, CancellationToken cancellationToken,
        ModelMemoryGate? memory = null, IReadOnlyList<string>? dataRoots = null, string? platform = null,
        string? skeleton = null)
    {
        try
        {
            var result = await BethesdaModelWorkflow.InfoAsync(input, entry, game, platform, dataRoots, memory,
                cancellationToken, skeleton).ConfigureAwait(false);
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

            return result.ExitCode;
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
    ///     Runs <c>mesh convert</c> and writes the Shared per-item accounting. The selected writer's preflight runs first
    ///     (<see cref="BethesdaModelWorkflow.PreflightWriterAsync" />): its refusal, such as a stale <c>--blender</c> path,
    ///     is a plan error printed with the writer's reason, and nothing is read or converted.
    /// </summary>
    /// <param name="input">A model file, a directory of models, or an archive.</param>
    /// <param name="output">An output directory, or an exact file name for one input.</param>
    /// <param name="entry">For an archive input, one entry to convert.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="format">The writer: <c>glb</c> or <c>blend</c>.</param>
    /// <param name="scale">The finite positive multiplier applied after conversion to meters.</param>
    /// <param name="overwrite">Whether existing model outputs may be replaced.</param>
    /// <param name="standardOutput">Receives the Shared per-item accounting.</param>
    /// <param name="error">Receives a refusal or a failure outside a result.</param>
    /// <param name="cancellationToken">Cancels preflight, planning, reading, writing and external execution.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="dataRoots">Data folders to resolve textures from, earlier first; null or empty infers one.</param>
    /// <param name="platform">The console platform of a big-endian input, or null.</param>
    /// <param name="skeleton">The skeleton file a <c>.kf</c> input binds to, or null.</param>
    /// <param name="blender">The <c>--blender</c> path, or null for the saved setting and discovery.</param>
    /// <param name="blenderMemory">The <c>--blender-memory</c> text, or null for Shared's default.</param>
    /// <param name="blenderTimeout">The <c>--blender-timeout</c> text, or null for Shared's default.</param>
    /// <param name="toolSettings">The shared external-tool settings, or null for the default per-user store.</param>
    /// <param name="layers">The requested layer selection, or null for source defaults.</param>
    /// <param name="light">
    ///     The <c>--light</c> value: <c>game</c> (the default) or <c>none</c> (<see cref="ClassicExportLight.TryParseMode" />);
    ///     any other value is a usage error (<see cref="LightValueRefusal" />), refused before anything is read.
    /// </param>
    /// <returns>
    ///     The Shared exit code, <see cref="UsageExitCode" /> for a preflight refusal or a <c>--light</c> value other than
    ///     game or none, 1 for a failure outside a result, or 130 on cancellation.
    /// </returns>
    internal static async Task<int> ExecuteConvertAsync(string input, string output, string? entry, string? game,
        string format, double scale, bool overwrite, TextWriter standardOutput, TextWriter error,
        CancellationToken cancellationToken, ModelMemoryGate? memory = null, IReadOnlyList<string>? dataRoots = null,
        string? platform = null, string? skeleton = null, string? blender = null, string? blenderMemory = null,
        string? blenderTimeout = null, ExternalToolSettings? toolSettings = null, ModelLayerSelection? layers = null,
        string light = ClassicExportLight.GameValue)
    {
        try
        {
            if (!ClassicExportLight.TryParseMode(light, out var lightMode))
            {
                await error.WriteLineAsync(LightValueRefusal).ConfigureAwait(false);
                return UsageExitCode;
            }

            var options = CreateConvertOptions(format, scale, overwrite, blender, blenderMemory, blenderTimeout, layers);
            if (await BethesdaModelWorkflow.PreflightWriterAsync(options, toolSettings, cancellationToken)
                    .ConfigureAwait(false) is { } refusal)
            {
                await error.WriteLineAsync(PreflightRefusalPrefix + refusal).ConfigureAwait(false);
                return UsageExitCode;
            }

            var result = await BethesdaModelWorkflow.ConvertAsync(input, entry, output, options, game, platform,
                dataRoots, memory, cancellationToken, skeleton, toolSettings,
                gameLight: lightMode == ClassicExportLightMode.Game).ConfigureAwait(false);
            ModelConvertTextFormatter.Write(standardOutput, result,
                result.ExitCode == 130 ? CancellationToken.None : cancellationToken);
            return result.ExitCode;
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
