using System.CommandLine;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.CLI.Commands.Dialogue;

/// <summary>
///     <c>dialogue speak</c>: a headless speech-frame probe. It decodes one Fallout 3/New Vegas LIP, schedules it with an
///     explicit fSpeechDelay (Shared docs/m5-lip-clock-binding.md:56-92), samples the 33 channel weights at chosen
///     audio times through <see cref="LipSpeechCursor" />, and, when face parts are named, drives an
///     <see cref="ActorSpeechRig" /> and writes one CPU-rendered PNG per sample.
/// </summary>
/// <remarks>
///     <para>
///         Every choice is explicit and recorded in the JSON document: the speech delay and its source (an option or the
///         resolved GMST of the named plugins, in load order), the cadence, the naming policy, each part's sources, hashes
///         and geometry proof, and the render view. The default CPU probe reports head weights without applying them;
///         the explicit native branch requires the selected full actor and witnessed source profile. Original Skyrim
///         requires a cataloged FUZ belonging to the selected INFO response and explicit speaker.
///         a weighted channel no bound part carries is listed per sample. Nothing here plays audio or claims retail timing.
///     </para>
///     <para>
///         Exit codes: 0 success; 1 an unreadable or unsupported input, an unresolved speech delay, or a requested part
///         that could not be loaded or bound (the JSON document is still written for a part failure); 2 a usage error found
///         by this command (System.CommandLine's own parse errors keep its exit code 1); 130 on cancellation.
///     </para>
/// </remarks>
internal static class DialogueSpeakCommand
{
    /// <summary>The exit code for a usage error this command detects.</summary>
    internal const int UsageExitCode = 2;

    /// <summary>The exit code on cancellation.</summary>
    internal const int CanceledExitCode = 130;

    /// <summary>The most samples one run evaluates.</summary>
    internal const int MaximumSamples = 10_000;

    /// <summary>The JSON document's file name inside <c>--output</c>.</summary>
    internal const string JsonFileName = "speech-frames.json";

    /// <summary>The cadence used when <c>--cadence</c> is omitted.</summary>
    internal const int DefaultUpdatesPerSecond = 60;

    /// <summary>The PNG edge used when <c>--size</c> is omitted.</summary>
    internal const int DefaultSize = 512;

    /// <summary>The command-line names of the part kinds.</summary>
    private static readonly (string Name, ActorSpeechPartKind Kind)[] _kindNames =
    [
        ("head", ActorSpeechPartKind.Head), ("mouth", ActorSpeechPartKind.Mouth),
        ("teeth-lower", ActorSpeechPartKind.TeethLower), ("teeth-upper", ActorSpeechPartKind.TeethUpper),
        ("tongue", ActorSpeechPartKind.Tongue), ("eye-left", ActorSpeechPartKind.EyeLeft),
        ("eye-right", ActorSpeechPartKind.EyeRight)
    ];

    /// <summary>The seven Fallout 3/New Vegas human face parts of the checked table (spec :102-110).</summary>
    private static readonly (ActorSpeechPartKind Kind, string NifPath)[] _humanParts =
    [
        (ActorSpeechPartKind.Head, @"meshes\characters\head\headhuman.nif"),
        (ActorSpeechPartKind.Mouth, @"meshes\characters\head\mouthhuman.nif"),
        (ActorSpeechPartKind.TeethLower, @"meshes\characters\head\teethlowerhuman.nif"),
        (ActorSpeechPartKind.TeethUpper, @"meshes\characters\head\teethupperhuman.nif"),
        (ActorSpeechPartKind.Tongue, @"meshes\characters\head\tonguehuman.nif"),
        (ActorSpeechPartKind.EyeLeft, @"meshes\characters\head\eyelefthuman.nif"),
        (ActorSpeechPartKind.EyeRight, @"meshes\characters\head\eyerighthuman.nif")
    ];

    /// <summary>Creates the <c>dialogue speak</c> subcommand.</summary>
    /// <returns>The command.</returns>
    internal static Command Create()
    {
        var command = new Command("speak",
            CliText.Get("Cli_DialogueSpeakCommand_Create_command_Help"));
        command.Arguments.Add(new Argument<string>("lip")
        {
            Description = CliText.Get("Cli_DialogueSpeakCommand_Create_Description_Help")
        });
        command.Options.Add(new Option<string?>("--source")
        {
            Description = CliText.Get("Cli_DialogueSpeakCommand_Create_Description_Help_2")
        });
        command.Options.Add(new Option<string?>("--meshes")
        {
            Description = CliText.Get("Cli_DialogueSpeakCommand_Create_Description_Help_3")
        });
        command.Options.Add(new Option<string[]?>("--part")
        {
            Description = CliText.Get("Cli_DialogueSpeakCommand_Create_Description_Help_4"),
            AllowMultipleArgumentsPerToken = false
        });
        command.Options.Add(new Option<bool>("--human-parts")
        {
            Description = CliText.Get("Cli_DialogueSpeakCommand_Create_Description_Help_5")
        });
        command.Options.Add(new Option<string?>("--speech-delay")
        {
            Description = CliText.Get("Cli_DialogueSpeakCommand_Create_Description_Help_6")
        });
        command.Options.Add(new Option<string[]?>("--master")
        {
            Description = CliText.Get("Cli_DialogueSpeakCommand_Create_Description_Help_7"),
            AllowMultipleArgumentsPerToken = false
        });
        command.Options.Add(new Option<int?>("--cadence")
        {
            Description = CliText.Get("Cli_DialogueSpeakCommand_Create_Description_Help_8")
        });
        command.Options.Add(new Option<string[]?>("--time")
        {
            Description = CliText.Get("Cli_DialogueSpeakCommand_Create_Description_Help_9"),
            AllowMultipleArgumentsPerToken = false
        });
        command.Options.Add(new Option<string?>("--interval")
        {
            Description = CliText.Get("Cli_DialogueSpeakCommand_Create_Description_Help_10")
        });
        command.Options.Add(new Option<string?>("--policy")
        {
            Description = CliText.Get("Cli_DialogueSpeakCommand_Create_Description_Help_11")
        });
        command.Options.Add(new Option<string?>("--output", "-o")
        {
            Description = CliText.Get("Cli_DialogueSpeakCommand_Create_Description_Help_12")
        });
        command.Options.Add(new Option<int?>("--size")
        {
            Description = CliText.Get("Cli_DialogueSpeakCommand_Create_Description_Help_13")
        });
        command.Options.Add(new Option<bool>("--gpu")
        {
            Description = CliText.Get("Cli_DialogueSpeak_GpuHelp")
        });
        command.Options.Add(new Option<string?>("--head-settings")
        {
            Description = CliText.Get("Cli_DialogueSpeak_HeadSettingsHelp")
        });
        command.Options.Add(new Option<string?>("--npc")
        {
            Description = CliText.Get("Cli_DialogueSpeak_NpcHelp")
        });
        command.SetAction(async (result, cancellationToken) =>
        {
            if (!TryParseRequest(result, out var request, out var usage))
            {
                await Console.Error.WriteLineAsync("dialogue speak: " + usage).ConfigureAwait(false);
                return UsageExitCode;
            }

            return await RunAsync(request!, Console.Out, Console.Error, cancellationToken).ConfigureAwait(false);
        });
        return command;
    }

    /// <summary>
    ///     Converts the parsed tokens into a request; numbers are read with the invariant culture. Every value is read
    ///     through the option or argument object this command declared (<see cref="OptionValue{T}" />), so the result is
    ///     the same whether <c>speak</c> was parsed alone or inside the whole CLI tree, whose root also declares
    ///     -o/--output with a default of "output".
    /// </summary>
    /// <param name="result">The <c>dialogue speak</c> parse result.</param>
    /// <param name="request">The request, when the tokens convert.</param>
    /// <param name="error">The usage error, when they do not.</param>
    /// <returns>True when the tokens convert.</returns>
    internal static bool TryParseRequest(ParseResult result, out DialogueSpeakRequest? request, out string? error)
    {
        ArgumentNullException.ThrowIfNull(result);
        request = null;
        var parts = new List<(ActorSpeechPartKind Kind, string NifPath)>();
        if (OptionValue<bool>(result, "--human-parts"))
        {
            parts.AddRange(_humanParts);
        }

        foreach (var specification in OptionValue<string[]?>(result, "--part") ?? [])
        {
            var separator = specification.IndexOf('=', StringComparison.Ordinal);
            var kind = separator > 0 ? ParseKind(specification[..separator]) : null;
            if (kind is null || separator == specification.Length - 1)
            {
                error = "--part takes kind=path with a kind of " + string.Join(", ", _kindNames.Select(static name => name.Name)) +
                        ": " + specification;
                return false;
            }

            parts.Add((kind.Value, specification[(separator + 1)..]));
        }

        float? delay = null;
        if (OptionValue<string?>(result, "--speech-delay") is { } delayText)
        {
            if (!float.TryParse(delayText, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedDelay))
            {
                error = "--speech-delay must be an invariant decimal number of seconds: " + delayText;
                return false;
            }

            delay = parsedDelay;
        }

        var times = new List<double>();
        foreach (var token in (OptionValue<string[]?>(result, "--time") ?? []).SelectMany(static text => text.Split(',')))
        {
            if (!double.TryParse(token.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var time))
            {
                error = "--time takes invariant decimal seconds: " + token;
                return false;
            }

            times.Add(time);
        }

        double? interval = null;
        if (OptionValue<string?>(result, "--interval") is { } intervalText)
        {
            if (!double.TryParse(intervalText, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsedInterval))
            {
                error = "--interval must be an invariant decimal number of seconds: " + intervalText;
                return false;
            }

            interval = parsedInterval;
        }

        var policy = OptionValue<string?>(result, "--policy") switch
        {
            null or "fallout3-newvegas-ee" => FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility,
            "exact-source" => FaceGenMorphNamePolicy.ExactSource,
            _ => null
        };
        if (policy is null)
        {
            error = "--policy takes fallout3-newvegas-ee or exact-source.";
            return false;
        }

        uint? npc = null;
        if (OptionValue<string?>(result, "--npc") is { } npcText)
        {
            npc = CliHelpers.ParseFormId(npcText);
            if (npc is null or 0)
            {
                error = "--npc requires a nonzero hexadecimal NPC FormID.";
                return false;
            }
        }

        request = new DialogueSpeakRequest(LipValue(result) ?? string.Empty,
            OptionValue<string?>(result, "--source"), OptionValue<string?>(result, "--meshes"), parts, delay,
            OptionValue<string[]?>(result, "--master") ?? [],
            OptionValue<int?>(result, "--cadence") ?? DefaultUpdatesPerSecond, times, interval, policy,
            OptionValue<string?>(result, "--output"), OptionValue<int?>(result, "--size") ?? DefaultSize,
            OptionValue<bool>(result, "--gpu"), npc, OptionValue<string?>(result, "--head-settings"));
        error = null;
        return true;
    }

    /// <summary>
    ///     Reads one of this command's own options by name from the parsed command: the value comes through the option
    ///     object the command declared, never through a name lookup across the whole CLI tree.
    /// </summary>
    /// <typeparam name="T">The option's value type, as the command declared it.</typeparam>
    /// <param name="result">The <c>dialogue speak</c> parse result.</param>
    /// <param name="name">The option's name.</param>
    /// <returns>The parsed value, or the option's default.</returns>
    private static T? OptionValue<T>(ParseResult result, string name) =>
        result.GetValue(result.CommandResult.Command.Options.OfType<Option<T>>().Single(option => option.Name == name));

    /// <summary>Reads the LIP argument this command declared, from the parsed command.</summary>
    /// <param name="result">The <c>dialogue speak</c> parse result.</param>
    /// <returns>The LIP path, or null when absent.</returns>
    private static string? LipValue(ParseResult result) =>
        result.GetValue(result.CommandResult.Command.Arguments.OfType<Argument<string>>()
            .Single(static argument => argument.Name == "lip"));

    /// <summary>Runs one probe and writes its JSON document and PNGs.</summary>
    /// <param name="request">The parsed options.</param>
    /// <param name="output">Standard output: the JSON document, or a summary when <c>--output</c> is given.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <param name="openSource">Opens a folder, data folder or archive; null uses the Explore source rules.</param>
    /// <param name="loadGameSettings">Loads one plugin's complete GMST inventory; null uses the semantic loader.</param>
    /// <returns>The exit code.</returns>
    internal static async Task<int> RunAsync(DialogueSpeakRequest request, TextWriter output, TextWriter error,
        CancellationToken cancellationToken, Func<string, CancellationToken, IGameFileSystem>? openSource = null,
        Func<string, CancellationToken, Task<IReadOnlyList<GameSettingRecord>?>>? loadGameSettings = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(error);
        openSource ??= OpenSource;
        loadGameSettings ??= LoadGameSettingsAsync;
        if (Validate(request) is { } usage)
        {
            await error.WriteLineAsync("dialogue speak: " + usage).ConfigureAwait(false);
            return UsageExitCode;
        }

        var opened = new List<IGameFileSystem>();
        try
        {
            IGameFileSystem? source = null;
            if (request.Source is { } sourcePath)
            {
                source = openSource(sourcePath, cancellationToken);
                opened.Add(source);
            }

            if (request.Gpu && DialogueAudioPayload.IsFuz(request.Lip))
            {
                var fuz = DialogueSpeakNativeCapture.ReadFuz(source!, request.Lip, cancellationToken);
                return await DialogueSpeakNativeCapture.RunAsync(request,
                    (fuz.LipBytes, fuz.Candidate.Audio.Source + "::" + fuz.Candidate.Audio.Path + "#embedded-lip"),
                    fuz.Timeline, output, error, cancellationToken, (fuz.Candidate, fuz.Bytes)).ConfigureAwait(false);
            }

            var lip = await ReadLipAsync(request, source, cancellationToken).ConfigureAwait(false);
            if (lip is null)
            {
                await error.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
                    $"dialogue speak: the LIP {request.Lip} was not found in {request.Source}, could not be extracted, or exceeds the decoder's {LipDecoder.MaximumEncodedBytes}-byte limit.")).ConfigureAwait(false);
                return 1;
            }

            var timeline = LipDecoder.Decode(lip.Value.Bytes, cancellationToken);
            if (request.Gpu)
            {
                return await DialogueSpeakNativeCapture.RunAsync(request, lip.Value, timeline, output, error,
                    cancellationToken).ConfigureAwait(false);
            }
            var delay = await ResolveDelayAsync(request, loadGameSettings, error, cancellationToken).ConfigureAwait(false);
            if (delay is null)
            {
                return 1;
            }

            var schedule = LipSpeechSchedule.Create(timeline, delay.Value.Seconds, cancellationToken);
            var times = SampleTimes(request, schedule);
            if (times.Length > MaximumSamples)
            {
                await error.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
                    $"dialogue speak: {times.Length} samples exceed the {MaximumSamples}-sample bound.")).ConfigureAwait(false);
                return UsageExitCode;
            }

            IGameFileSystem? meshes = null;
            if (request.Parts.Count > 0)
            {
                meshes = request.Meshes is { } meshesPath ? openSource(meshesPath, cancellationToken) : source;
                if (request.Meshes is not null)
                {
                    opened.Add(meshes!);
                }
            }

            var (rig, missing) = LoadRig(request, meshes, cancellationToken);
            var probe = Sample(request, schedule, rig, times, cancellationToken);
            await WriteResultsAsync(request, lip.Value, timeline, delay.Value, schedule, rig, missing, probe, output,
                cancellationToken).ConfigureAwait(false);
            var failedParts = missing.Count + (rig?.Parts.Count(static part => part.Status != ActorSpeechPartStatus.Bound) ?? 0);
            if (failedParts > 0)
            {
                await error.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
                    $"dialogue speak: {failedParts} requested part(s) could not be loaded or bound; see the parts rows.")).ConfigureAwait(false);
                return 1;
            }

            return 0;
        }
        catch (OperationCanceledException)
        {
            return CanceledExitCode;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or NotSupportedException or
                                              UnauthorizedAccessException or ArgumentException)
        {
            await error.WriteLineAsync("dialogue speak: " + exception.Message).ConfigureAwait(false);
            return 1;
        }
        finally
        {
            foreach (var filesystem in opened)
            {
                filesystem.Dispose();
            }
        }
    }

    /// <summary>Returns the first usage problem in a request, or null.</summary>
    internal static string? Validate(DialogueSpeakRequest request)
    {
        if (DialogueSpeakNativeCapture.Validate(request) is { } nativeUsage)
        {
            return nativeUsage;
        }
        if (string.IsNullOrWhiteSpace(request.Lip))
        {
            return "a LIP path is required.";
        }

        var hasDelay = request.SpeechDelaySeconds is not null;
        var hasMasters = request.Masters.Count > 0;
        if (hasDelay == hasMasters)
        {
            return "give exactly one of --speech-delay and --master.";
        }

        if (request.SpeechDelaySeconds is { } delay && !float.IsFinite(delay))
        {
            return "--speech-delay must be finite.";
        }

        if (request.UpdatesPerSecond is < 1 or > LipSpeechSchedule.MaximumUpdatesPerSecond)
        {
            return "--cadence must be 1 to 1000 updates per second.";
        }

        if (request.Size is < ActorSpeechFrameRenderer.MinimumSize or > ActorSpeechFrameRenderer.MaximumSize)
        {
            return "--size must be 32 to 4096 pixels.";
        }

        if (request.Times.Count == 0 && request.Interval is null)
        {
            return "give --time or --interval.";
        }

        if (request.Times.Any(static time => !double.IsFinite(time)))
        {
            return "--time values must be finite.";
        }

        if (request.Interval is { } interval && !(double.IsFinite(interval) && interval > 0d))
        {
            return "--interval must be a positive number of seconds.";
        }

        if (request.Parts.Count > 0 && request.Source is null && request.Meshes is null)
        {
            return "face parts need --meshes or --source to resolve in.";
        }

        if (request.Parts.Select(static part => part.Kind).Distinct().Count() != request.Parts.Count)
        {
            return "each part kind may be given once.";
        }

        return request.Parts.Any(static part => string.IsNullOrWhiteSpace(part.NifPath)) ? "a part needs a NIF path." : null;
    }

    /// <summary>The sample times: the explicit ones and every interval step to the end of the queue, sorted and distinct.</summary>
    internal static double[] SampleTimes(DialogueSpeakRequest request, LipSpeechSchedule schedule)
    {
        var times = new SortedSet<double>(request.Times);
        if (request.Interval is { } interval)
        {
            var end = schedule.QueueDurationSeconds - schedule.AudioDelaySeconds;
            for (var step = 0L; step * interval <= end && times.Count <= MaximumSamples; step++)
            {
                times.Add(step * interval);
            }
        }

        return [.. times];
    }

    /// <summary>The TRI beside a NIF virtual path: its .nif extension replaced, separators of either kind kept.</summary>
    internal static string TriPathBeside(string nifPath)
    {
        var name = Math.Max(nifPath.LastIndexOf('\\'), nifPath.LastIndexOf('/')) + 1;
        var dot = nifPath.LastIndexOf('.');
        return (dot > name ? nifPath[..dot] : nifPath) + ".tri";
    }

    /// <summary>An enum value's name with its first letter lower-cased, as the JSON document spells statuses.</summary>
    internal static string Camel<TEnum>(TEnum value)
        where TEnum : struct, Enum
    {
        var name = value.ToString();
        return name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];
    }

    /// <summary>The command-line name of a part kind.</summary>
    internal static string KindName(ActorSpeechPartKind kind) => _kindNames.First(name => name.Kind == kind).Name;

    /// <summary>Parses a command-line part kind name, ignoring case.</summary>
    private static ActorSpeechPartKind? ParseKind(string text)
    {
        foreach (var (name, kind) in _kindNames)
        {
            if (string.Equals(name, text.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return kind;
            }
        }

        return null;
    }

    /// <summary>Reads the LIP from the source or the file system, bounded by the decoder's size limit.</summary>
    private static async Task<(byte[] Bytes, string Locator)?> ReadLipAsync(DialogueSpeakRequest request,
        IGameFileSystem? source, CancellationToken cancellationToken)
    {
        if (source is not null)
        {
            var read = source.TryReadAllBytesBounded(request.Lip, LipDecoder.MaximumEncodedBytes);
            return read is null ? null : (read.Data, Locator(read));
        }

        var path = Path.GetFullPath(request.Lip);
        if (new FileInfo(path).Length > LipDecoder.MaximumEncodedBytes)
        {
            throw new NotSupportedException("The LIP file exceeds the decoder's size limit.");
        }

        return (await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false), path);
    }

    /// <summary>The explicit delay, or the GMST resolution over the named plugins in load order.</summary>
    private static async Task<(float Seconds, SpeechDelayResolution? Resolution)?> ResolveDelayAsync(
        DialogueSpeakRequest request, Func<string, CancellationToken, Task<IReadOnlyList<GameSettingRecord>?>> loader,
        TextWriter error, CancellationToken cancellationToken)
    {
        if (request.SpeechDelaySeconds is { } explicitDelay)
        {
            return (explicitDelay, null);
        }

        var inventories = new List<GameSettingSource>();
        foreach (var master in request.Masters)
        {
            var settings = await loader(master, cancellationToken).ConfigureAwait(false);
            if (settings is null)
            {
                await error.WriteLineAsync("dialogue speak: the plugin could not be loaded: " + master).ConfigureAwait(false);
                return null;
            }

            inventories.Add(new GameSettingSource(Path.GetFileName(master), settings));
        }

        var resolution = SpeechDelayResolver.Resolve(inventories, cancellationToken);
        if (resolution.Status != SpeechDelayResolutionStatus.Resolved || resolution.Value is not { } value)
        {
            await error.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
                $"dialogue speak: fSpeechDelay is {resolution.Status.ToString().ToLowerInvariant()}: {resolution.Reason}")).ConfigureAwait(false);
            return null;
        }

        return (value, resolution);
    }

    /// <summary>Loads each requested part's NIF and TRI and binds the found ones; the rest are reported as missing.</summary>
    private static (ActorSpeechRig? Rig, List<(ActorSpeechPartKind Kind, string NifPath, string Reason)> Missing) LoadRig(
        DialogueSpeakRequest request, IGameFileSystem? meshes, CancellationToken cancellationToken)
    {
        var missing = new List<(ActorSpeechPartKind Kind, string NifPath, string Reason)>();
        if (request.Parts.Count == 0 || meshes is null)
        {
            return (null, missing);
        }

        var sources = new List<ActorSpeechPartSource>();
        foreach (var (kind, nifPath) in request.Parts)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var triPath = TriPathBeside(nifPath);
            var nif = meshes.TryReadAllBytesBounded(nifPath, TriNifBinding.MaximumNifBytes);
            var tri = meshes.TryReadAllBytesBounded(triPath, TriReader.MaximumEncodedBytes);
            if (nif is null || tri is null)
            {
                missing.Add((kind, nifPath, nif is null
                    ? "The NIF was not found, could not be extracted, or exceeds the binding's size limit."
                    : "The TRI beside the NIF (" + triPath + ") was not found, could not be extracted, or exceeds the reader's size limit."));
                continue;
            }

            sources.Add(new ActorSpeechPartSource(kind, nif.Data, Locator(nif), tri.Data, Locator(tri)));
        }

        return (ActorSpeechRig.Create(sources, request.Policy, cancellationToken), missing);
    }

    /// <summary>Evaluates every sample, and renders it when an output directory and a bound part exist.</summary>
    private static DialogueSpeakProbe Sample(DialogueSpeakRequest request, LipSpeechSchedule schedule, ActorSpeechRig? rig,
        double[] times, CancellationToken cancellationToken)
    {
        var view = request.Output is not null && rig is not null &&
                   rig.Parts.Any(static part => part.Status == ActorSpeechPartStatus.Bound)
            ? ActorSpeechFrameRenderer.CreateView(rig, request.Size, request.Size)
            : null;
        if (request.Output is { } directory)
        {
            Directory.CreateDirectory(directory);
        }

        var cursor = new LipSpeechCursor(schedule, request.UpdatesPerSecond);
        var samples = new List<DialogueSpeakSample>(times.Length);
        var weights = new float[LipSpeechSchedule.ChannelCount];
        for (var index = 0; index < times.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            cursor.Evaluate(times[index], weights, cancellationToken);
            var frame = rig?.Evaluate(weights, cancellationToken);
            string? png = null;
            if (view is not null && frame is not null)
            {
                png = string.Create(CultureInfo.InvariantCulture, $"frame-{index:D4}.png");
                PngWriter.SaveRgba(ActorSpeechFrameRenderer.Render(rig!, frame, view, cancellationToken), view.Width,
                    view.Height, Path.Combine(request.Output!, png));
            }

            samples.Add(new DialogueSpeakSample(times[index], schedule.GetQueueTimeSeconds(times[index]),
                (float[])weights.Clone(), frame, png));
        }

        return new DialogueSpeakProbe(view, samples);
    }

    /// <summary>Writes the JSON document to the output directory (with a summary on standard output) or to standard output.</summary>
    private static async Task WriteResultsAsync(DialogueSpeakRequest request, (byte[] Bytes, string Locator) lip,
        LipTimeline timeline, (float Seconds, SpeechDelayResolution? Resolution) delay, LipSpeechSchedule schedule,
        ActorSpeechRig? rig, List<(ActorSpeechPartKind Kind, string NifPath, string Reason)> missing,
        DialogueSpeakProbe probe, TextWriter output, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", 1);
            writer.WriteString("command", "dialogue speak");
            WriteLip(writer, request, lip, timeline);
            WriteDelay(writer, delay);
            WriteSchedule(writer, schedule);
            writer.WriteNumber("updatesPerSecond", request.UpdatesPerSecond);
            writer.WriteString("policy", request.Policy.Name);
            writer.WriteStartArray("channels");
            foreach (var track in LipTimeline.Tracks)
            {
                writer.WriteStartObject();
                writer.WriteNumber("index", track.Index);
                writer.WriteString("group", track.Group);
                writer.WriteString("name", track.Name);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            WriteParts(writer, request, rig, missing);
            WriteView(writer, probe.View);
            WriteSamples(writer, rig, probe.Samples, cancellationToken);
            writer.WriteEndObject();
        }

        var json = Encoding.UTF8.GetString(buffer.ToArray());
        if (request.Output is { } directory)
        {
            var path = Path.Combine(directory, JsonFileName);
            await File.WriteAllTextAsync(path, json, cancellationToken).ConfigureAwait(false);
            await output.WriteLineAsync(string.Create(CultureInfo.InvariantCulture,
                $"{probe.Samples.Count} sample(s); JSON {path}; {probe.Samples.Count(static sample => sample.Png is not null)} PNG(s)")).ConfigureAwait(false);
            return;
        }

        await output.WriteLineAsync(json).ConfigureAwait(false);
    }

    /// <summary>Writes the LIP's identity.</summary>
    private static void WriteLip(Utf8JsonWriter writer, DialogueSpeakRequest request, (byte[] Bytes, string Locator) lip,
        LipTimeline timeline)
    {
        writer.WriteStartObject("lip");
        writer.WriteString("path", request.Lip);
        writer.WriteString("locator", lip.Locator);
        writer.WriteString("sha256", Convert.ToHexStringLower(SHA256.HashData(lip.Bytes)));
        writer.WriteNumber("encodedBytes", timeline.EncodedSize);
        writer.WriteNumber("rows", timeline.FrameCount);
        writer.WriteNumber("startingFrame", timeline.StartingFrame);
        writer.WriteEndObject();
    }

    /// <summary>Writes the effective fSpeechDelay and where it came from.</summary>
    private static void WriteDelay(Utf8JsonWriter writer, (float Seconds, SpeechDelayResolution? Resolution) delay)
    {
        writer.WriteStartObject("speechDelay");
        writer.WriteNumber("seconds", delay.Seconds);
        writer.WriteString("float32Bits", string.Create(CultureInfo.InvariantCulture,
            $"0x{BitConverter.SingleToInt32Bits(delay.Seconds):X8}"));
        if (delay.Resolution is not { } resolution)
        {
            writer.WriteString("source", "option");
            writer.WriteEndObject();
            return;
        }

        writer.WriteString("source", "masters");
        writer.WriteString("status", Camel(resolution.Status));
        writer.WriteString("reason", resolution.Reason);
        writer.WriteStartObject("winner");
        writer.WriteString("plugin", resolution.Winner!.SourceName);
        writer.WriteString("formId", string.Create(CultureInfo.InvariantCulture, $"{resolution.Winner.Record.FormId:X8}"));
        writer.WriteString("editorId", resolution.Winner.Record.EditorId);
        writer.WriteEndObject();
        writer.WriteStartArray("overridden");
        foreach (var candidate in resolution.Overridden)
        {
            writer.WriteStartObject();
            writer.WriteString("plugin", candidate.SourceName);
            writer.WriteString("formId", string.Create(CultureInfo.InvariantCulture, $"{candidate.Record.FormId:X8}"));
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteStartArray("diagnostics");
        foreach (var diagnostic in resolution.Diagnostics)
        {
            writer.WriteStringValue(diagnostic.Reason);
        }

        writer.WriteEndArray();
        writer.WriteEndObject();
    }

    /// <summary>Writes the schedule's derived clock values (spec :56-65).</summary>
    private static void WriteSchedule(Utf8JsonWriter writer, LipSpeechSchedule schedule)
    {
        writer.WriteStartObject("schedule");
        writer.WriteNumber("leadInSeconds", schedule.LeadInSeconds);
        writer.WriteNumber("initialTransitionSeconds", schedule.InitialTransitionSeconds);
        writer.WriteNumber("audioDelayMilliseconds", schedule.AudioDelayMilliseconds);
        writer.WriteNumber("rowSeconds", LipSpeechSchedule.RowDurationSeconds);
        writer.WriteNumber("neutralTailSeconds", LipSpeechSchedule.NeutralTailSeconds);
        writer.WriteNumber("keyframes", schedule.KeyframeCount);
        writer.WriteNumber("queueSeconds", schedule.QueueDurationSeconds);
        writer.WriteNumber("audioEndSeconds", schedule.QueueDurationSeconds - schedule.AudioDelaySeconds);
        writer.WriteString("timeOrigin", "seconds of decoded audio; queue time = audio time + the audio delay");
        writer.WriteEndObject();
    }

    /// <summary>Writes one row per requested part: the rig's binding report, or why the part was not loaded.</summary>
    private static void WriteParts(Utf8JsonWriter writer, DialogueSpeakRequest request, ActorSpeechRig? rig,
        List<(ActorSpeechPartKind Kind, string NifPath, string Reason)> missing)
    {
        writer.WriteStartArray("parts");
        foreach (var (kind, nifPath) in request.Parts)
        {
            writer.WriteStartObject();
            writer.WriteString("kind", KindName(kind));
            writer.WriteString("nifPath", nifPath);
            writer.WriteString("triPath", TriPathBeside(nifPath));
            var part = rig?.Parts.FirstOrDefault(candidate => candidate.Kind == kind);
            if (part is null)
            {
                writer.WriteString("status", "missing");
                writer.WriteString("reason", missing.First(row => row.Kind == kind).Reason);
                writer.WriteEndObject();
                continue;
            }

            WritePart(writer, part);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes a bound or refused part's identities, geometry proof and channel rows.</summary>
    private static void WritePart(Utf8JsonWriter writer, ActorSpeechPart part)
    {
        writer.WriteString("status", Camel(part.Status));
        writer.WriteString("reason", part.Reason);
        writer.WriteString("nifLocator", part.NifLocator);
        writer.WriteString("nifSha256", LowerHex(part.NifSha256));
        writer.WriteString("triLocator", part.TriLocator);
        writer.WriteString("triSha256", LowerHex(part.TriSha256));
        if (part.GeometryBlockIndex is { } block)
        {
            writer.WriteNumber("geometryBlock", block);
        }
        else
        {
            writer.WriteNull("geometryBlock");
        }

        WriteIntegers(writer, "triedBlocks", part.TriedBlocks);
        WriteIntegers(writer, "matchingBlocks", part.MatchingBlocks);
        if (part.Document is { } document)
        {
            writer.WriteNumber("vertices", document.Header.VertexCount);
            writer.WriteNumber("statisticalVertices", document.Header.StatisticalVertexCount);
        }

        writer.WriteString("shape", part.ShapeProvenance ?? "not applied; statistical deltas use the TRI's unshaped V+K coordinates");
        writer.WriteString("frame", "the bound geometry block's local frame, before skinning");
        writer.WriteStartArray("channels");
        foreach (var row in part.Channels)
        {
            writer.WriteStartObject();
            writer.WriteNumber("index", row.ChannelIndex);
            writer.WriteString("name", row.ChannelName);
            writer.WriteString("status", Camel(row.Status));
            if (row.Morph is { } morph && part.Document is { } source)
            {
                writer.WriteString("family", Camel(morph.Kind));
                writer.WriteNumber("morphIndex", morph.Index);
                writer.WriteString("label", morph.Kind == TriMorphKind.Differential
                    ? source.DifferentialMorphs[morph.Index].Label.Text
                    : source.StatisticalMorphs[morph.Index].Label.Text);
            }

            writer.WriteBoolean("usedEeCompatibility", row.UsedEeCompatibility);
            writer.WriteNumber("candidates", row.Candidates.Count);
            writer.WriteNumber("conflicts", row.Conflicts.Count);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        writer.WriteStartArray("undrivenMorphs");
        foreach (var label in part.UndrivenMorphs)
        {
            writer.WriteStringValue(label);
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes the render view, or null when no PNG is written.</summary>
    private static void WriteView(Utf8JsonWriter writer, ActorSpeechRenderView? view)
    {
        if (view is null)
        {
            writer.WriteNull("render");
            return;
        }

        writer.WriteStartObject("render");
        writer.WriteString("fidelity",
            "approximation: a diagnostic CPU view of the bound parts' poses, not the game's renderer or its output");
        writer.WriteNumber("width", view.Width);
        writer.WriteNumber("height", view.Height);
        writer.WriteString("projection", "front orthographic: screen right = -X, screen up = +Z, nearer = +Y");
        writer.WriteString("frame",
            "each bound part in its geometry block's local frame; shape and node transforms, skinning, textures and the head transforms are not applied");
        writer.WriteString("shading", "flat, double-sided, one color per part kind, lit from the camera side");
        writer.WriteNumber("pixelsPerUnit", view.PixelsPerUnit);
        WriteVector(writer, "restBoundsMin", view.BoundsMin);
        WriteVector(writer, "restBoundsMax", view.BoundsMax);
        writer.WriteEndObject();
    }

    /// <summary>Writes every sample: its times, the 33 weights, the per-part displacement and the PNG name.</summary>
    private static void WriteSamples(Utf8JsonWriter writer, ActorSpeechRig? rig, IReadOnlyList<DialogueSpeakSample> samples,
        CancellationToken cancellationToken)
    {
        writer.WriteStartArray("samples");
        for (var index = 0; index < samples.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sample = samples[index];
            writer.WriteStartObject();
            writer.WriteNumber("index", index);
            writer.WriteNumber("audioSeconds", sample.AudioSeconds);
            writer.WriteNumber("queueSeconds", sample.QueueSeconds);
            writer.WriteStartArray("weights");
            foreach (var weight in sample.Weights)
            {
                writer.WriteNumberValue(weight);
            }

            writer.WriteEndArray();
            writer.WriteStartObject("headTransforms");
            writer.WriteNumber("headPitch", sample.Weights[30]);
            writer.WriteNumber("headRoll", sample.Weights[31]);
            writer.WriteNumber("headYaw", sample.Weights[32]);
            writer.WriteBoolean("applied", false);
            writer.WriteEndObject();
            if (sample.Frame is { } frame && rig is not null)
            {
                writer.WriteStartArray("unappliedChannels");
                foreach (var channel in frame.UnappliedChannels)
                {
                    writer.WriteStringValue(LipTimeline.Tracks[channel].Name);
                }

                writer.WriteEndArray();
                writer.WriteStartArray("parts");
                foreach (var part in rig.Parts)
                {
                    if (!frame.TryGetPose(part.Kind, out var pose))
                    {
                        continue;
                    }

                    writer.WriteStartObject();
                    writer.WriteString("kind", KindName(part.Kind));
                    writer.WriteNumber("maximumDisplacement", MaximumDisplacement(pose.Span, part.RestPose.Span));
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
            }

            if (sample.Png is { } png)
            {
                writer.WriteString("png", png);
            }
            else
            {
                writer.WriteNull("png");
            }

            writer.WriteEndObject();
            if ((index & 63) == 0)
            {
                writer.Flush();
            }
        }

        writer.WriteEndArray();
    }

    /// <summary>The largest per-vertex distance from the rest pose.</summary>
    private static float MaximumDisplacement(ReadOnlySpan<Vector3> pose, ReadOnlySpan<Vector3> rest)
    {
        var largest = 0f;
        for (var vertex = 0; vertex < pose.Length; vertex++)
        {
            largest = MathF.Max(largest, Vector3.Distance(pose[vertex], rest[vertex]));
        }

        return largest;
    }

    /// <summary>Writes an integer array.</summary>
    private static void WriteIntegers(Utf8JsonWriter writer, string name, IReadOnlyList<int> values)
    {
        writer.WriteStartArray(name);
        foreach (var value in values)
        {
            writer.WriteNumberValue(value);
        }

        writer.WriteEndArray();
    }

    /// <summary>Writes an x, y, z array.</summary>
    private static void WriteVector(Utf8JsonWriter writer, string name, Vector3 value)
    {
        writer.WriteStartArray(name);
        writer.WriteNumberValue(value.X);
        writer.WriteNumberValue(value.Y);
        writer.WriteNumberValue(value.Z);
        writer.WriteEndArray();
    }

    /// <summary>The archive or layer and the resolved member, for reports.</summary>
    private static string Locator(GameFileReadResult read) => read.Entry.Source + "::" + read.Entry.Path;

    /// <summary>The lowercase spelling of an uppercase hex digest, so every hash in the document reads like the LIP's.</summary>
    private static string LowerHex(string hex) => Convert.ToHexStringLower(Convert.FromHexString(hex));

    /// <summary>
    ///     Opens a source by the Explore planner's classification: an archive alone, a game data folder as its loose files
    ///     over its archives, or any other folder as loose files.
    /// </summary>
    private static IGameFileSystem OpenSource(string path, CancellationToken cancellationToken)
    {
        var plan = ExploreSourcePlanner.Create(path, cancellationToken);
        var fullPath = Path.GetFullPath(plan.AssetPath);
        return plan.AssetKind switch
        {
            ExploreAssetSourceKind.Archive => GameFileSystem.OpenArchive(fullPath),
            ExploreAssetSourceKind.DataDirectory => GameFileSystem.OpenDataFolder(fullPath),
            _ => new LooseFileSystem(fullPath)
        };
    }

    /// <summary>Loads one plugin's GMST inventory through the semantic loader, with progress on standard error.</summary>
    private static async Task<IReadOnlyList<GameSettingRecord>?> LoadGameSettingsAsync(string path,
        CancellationToken cancellationToken)
    {
        using var loaded = await CliSemanticLoader.TryLoadAsync(path, "Loading game settings...", null, cancellationToken,
            CliConsoles.Stderr).ConfigureAwait(false);
        return loaded?.Records.GameSettings.ToArray();
    }
}
