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
            "Capture a classic world's 3D scene (any game --profile names) as a new native PNG and provenance " +
            "receipt, composed and framed as Explore > Maps shows it (Windows GUI build only).");
        var root = new Argument<string>("data-root")
        {
            Description = "The install root the classic locator detects, any directory up to four levels below " +
                          "it, or a disc image that is the install (.iso, .xiso or .chd), detected as Explore " +
                          "detects it; with --profile, the directory or file that game's adapter opens"
        };
        var entry = new Option<string?>("--entry", "-e")
        {
            Description = "The catalog entry: its exact id, or a prefix of its name or id; with --list, a filter"
        };
        var output = new Option<string?>("--output", "-o")
        {
            Description = "New PNG destination; the .capture.json receipt is written beside it; never overwrites"
        };
        var profile = new Option<string?>("--profile")
        {
            Description = "The game (Arena, Battlespire, Daggerfall, FalloutBrotherhoodOfSteel, OblivionPsp, " +
                          "Redguard or Shadowkey); default: detected from the data root"
        };
        var size = new Option<string>("--size")
        {
            DefaultValueFactory = _ => ClassicWorldNativeCaptureOptions.DefaultSize,
            Description = "Output WIDTHxHEIGHT, each side 16..4096; default 1920x1080"
        };
        var pose = new Option<string[]>("--pose")
        {
            Arity = ArgumentArity.OneOrMore,
            AllowMultipleArgumentsPerToken = true,
            Description = "Explicit camera: x y z yaw pitch (document units; degrees, yaw 0 faces the map's top and " +
                          "turns right when positive, pitch looks up when positive), also accepted as one " +
                          "comma-separated value; default: the entry's start pose"
        };
        var list = new Option<bool>("--list")
        {
            Description = "List the catalog's entries (id, views, kind, name, detail), filtered by --entry, instead of capturing"
        };
        var faithful = new Option<bool>("--faithful")
        {
            Description = "Present textures point sampled at full resolution, as the viewer's faithful texture filtering does"
        };
        var hideLayer = new Option<string[]>("--hide-layer")
        {
            Arity = ArgumentArity.OneOrMore,
            AllowMultipleArgumentsPerToken = true,
            Description = "A layer set to turn off, as the viewer's Layers settings do (for example scene.ceilings); repeatable"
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
        command.SetAction((parsed, token) =>
        {
            try
            {
                var options = new ClassicWorldNativeCaptureOptions(parsed.GetValue(root)!, parsed.GetValue(profile),
                    parsed.GetValue(entry), parsed.GetValue(output), parsed.GetValue(list), parsed.GetValue(size),
                    parsed.GetValue(pose))
                {
                    PointSampledTextures = parsed.GetValue(faithful),
                    HiddenLayerSets = ClassicWorldNativeCaptureOptions.ParseLayerSets(parsed.GetValue(hideLayer))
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
