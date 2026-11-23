using System.CommandLine;

namespace BethesdaMultitool.CLI.Commands.Render;

/// <summary>
///     Registers <c>render classic-world</c>: a bounded native offscreen capture of one classic world's 3D scene (a
///     game whose world adapter offers 3D views,
///     <see cref="ClassicWorldNativeCaptureOptions.ThreeDimensionalProfileNames" />), composed as Explore &gt; Maps
///     composes it, with explicit portable unavailability.
/// </summary>
internal static class ClassicWorldNativeCaptureCommand
{
    /// <summary>Builds the command without opening the install, creating outputs, or initializing a native device.</summary>
    /// <returns>The same syntax on portable and Windows builds; portable execution returns status two.</returns>
    /// <remarks>
    ///     The help is constant text, so building the command reads no registry. The games <c>--profile</c> names are
    ///     the registry's three-dimensional ones, which its refusals print
    ///     (<see cref="ClassicWorldNativeCaptureOptions.ThreeDimensionalProfileNames" />); a test holds the two equal.
    /// </remarks>
    internal static Command Create()
    {
        var command = new Command("classic-world",
            CliText.Get("Cli_ClassicWorldNativeCaptureCommand_Create_command_Help"));
        var root = new Argument<string>("data-root")
        {
            Description = CliText.Get("Cli_ClassicWorldNativeCaptureCommand_Create_root_Help")
        };
        var entry = new Option<string?>("--entry", "-e")
        {
            Description = CliText.Get("Cli_ClassicWorldNativeCaptureCommand_Create_entry_Help")
        };
        var output = new Option<string?>("--output", "-o")
        {
            Description = CliText.Get("Cli_ClassicWorldNativeCaptureCommand_Create_output_Help")
        };
        var profile = new Option<string?>("--profile")
        {
            Description = CliText.Get("Cli_ClassicWorldNativeCaptureCommand_Create_profile_Help")
        };
        var size = new Option<string>("--size")
        {
            DefaultValueFactory = _ => ClassicWorldNativeCaptureOptions.DefaultSize,
            Description = CliText.Get("Cli_ClassicWorldNativeCaptureCommand_Create_size_Help")
        };
        var pose = new Option<string[]>("--pose")
        {
            Arity = ArgumentArity.OneOrMore,
            AllowMultipleArgumentsPerToken = true,
            Description = CliText.Get("Cli_ClassicWorldNativeCaptureCommand_Create_pose_Help")
        };
        var list = new Option<bool>("--list")
        {
            Description = CliText.Get("Cli_ClassicWorldNativeCaptureCommand_Create_list_Help")
        };
        var faithful = new Option<bool>("--faithful")
        {
            Description = CliText.Get("Cli_ClassicWorldNativeCaptureCommand_Create_faithful_Help")
        };
        var hideLayer = new Option<string[]>("--hide-layer")
        {
            Arity = ArgumentArity.OneOrMore,
            AllowMultipleArgumentsPerToken = true,
            Description = CliText.Get("Cli_ClassicWorldNativeCaptureCommand_Create_hideLayer_Help")
        };
        var fillView = new Option<bool>("--fill-view")
        {
            Description = CliText.Get("Cli_ClassicWorldNativeCaptureCommand_Create_fillView_Help")
        };
        var noFog = new Option<bool>("--no-fog")
        {
            Description = CliText.Get("Cli_ClassicWorldNativeCaptureCommand_Create_noFog_Help")
        };
        var gameLens = new Option<double>("--game-lens")
        {
            Description = CliText.Get("Cli_ClassicWorldNativeCaptureCommand_Create_gameLens_Help")
        };
        command.Arguments.Add(root);
        command.Options.Add(entry);
        command.Options.Add(output);
        command.Options.Add(profile);
        command.Options.Add(size);
        command.Options.Add(pose);
        command.Options.Add(list);
        command.Options.Add(faithful);
        command.Options.Add(hideLayer);
        command.Options.Add(fillView);
        command.Options.Add(noFog);
        command.Options.Add(gameLens);
        command.SetAction((parsed, token) =>
        {
            try
            {
                var options = new ClassicWorldNativeCaptureOptions(parsed.GetValue(root)!, parsed.GetValue(profile),
                    parsed.GetValue(entry), parsed.GetValue(output), parsed.GetValue(list), parsed.GetValue(size),
                    parsed.GetValue(pose))
                {
                    PointSampledTextures = parsed.GetValue(faithful),
                    HiddenLayerSets = ClassicWorldNativeCaptureOptions.ParseLayerSets(parsed.GetValue(hideLayer)),
                    FillsView = parsed.GetValue(fillView),
                    NoFog = parsed.GetValue(noFog),
                    GameLens = parsed.GetValue(gameLens)
                };
#if WINDOWS_GUI
                return ExecuteAsync(options, token);
#else
                _ = options;
                if (token.IsCancellationRequested) return Task.FromResult(3);
                Console.Error.WriteLine(
                    "Native classic world capture is unavailable in this portable build; use the Windows GUI build.");
                return Task.FromResult(2);
#endif
            }
            catch (ArgumentException exception)
            {
                Console.Error.WriteLine(exception.Message);
                return Task.FromResult(1);
            }
        });
        return command;
    }

#if WINDOWS_GUI
    /// <summary>Maps capture outcomes to stable success, failure, unsupported, and cancellation exit statuses.</summary>
    /// <param name="options">The validated request.</param>
    /// <param name="token">Command cancellation; GPU retirement remains mandatory after cancellation.</param>
    /// <returns>Zero on a listing or a complete PNG plus receipt, one on failure, two on unsupported, three on cancellation.</returns>
    private static async Task<int> ExecuteAsync(ClassicWorldNativeCaptureOptions options, CancellationToken token)
    {
        try
        {
            if (options.List)
            {
                foreach (var line in await ClassicWorldNativeCapture.ListAsync(options, token).ConfigureAwait(false))
                    Console.WriteLine(line);
                return 0;
            }

            await ClassicWorldNativeCapture.RunAsync(options, token).ConfigureAwait(false);
            Console.WriteLine(options.OutputPath);
            Console.WriteLine(options.ReceiptPath);
            return 0;
        }
        catch (OperationCanceledException)
        {
            await Console.Error.WriteLineAsync("Native classic world capture was canceled.").ConfigureAwait(false);
            return 3;
        }
        catch (NotSupportedException exception)
        {
            await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
            return 2;
        }
        catch (ArgumentException exception)
        {
            await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
            return 1;
        }
        catch (Exception exception)
        {
            await Console.Error.WriteLineAsync(exception.ToString()).ConfigureAwait(false);
            return 1;
        }
    }
#endif
}
