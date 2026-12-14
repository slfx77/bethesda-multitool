using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Media.Audio.Dialogue;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Actors.Dialogue;
using BethesdaMultitool.Tests.Core.Media.Audio.Fuz;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Dialogue;

/// <summary>
///     <c>dialogue speak</c> over fakes: an in-memory source holding a hand-encoded LIP and the synthetic head and eye
///     (<see cref="DialogueSpeakFixture" />), and a fake GMST loader. Covers the per-time weight JSON, the CPU-rendered PNG
///     files it names, the master-resolved delay, the exit codes 0, 1, 2 and 130, invariant option parsing, and parsing
///     through the process's real command tree.
/// </summary>
public sealed class DialogueSpeakCommandTests : IDisposable
{
    private readonly string _directory = Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory,
        "TestOutput", "bmt-dialogue-speak-" + Guid.NewGuid().ToString("N"))).FullName;

    /// <summary>The new option is explicit and cannot change CPU diagnostics or the independently admitted Skyrim branch.</summary>
    [Fact]
    public void ParsesHeadSettingsWithoutBroadeningNativeAdmission()
    {
        var parsed = DialogueSpeakCommand.Create().Parse(["input.lip", "--gpu", "--npc", "00092BD2", "--master",
            "FalloutNV.esm", "--time", "3.297", "--output", _directory, "--head-settings", "selected.ini"]);
        Assert.Empty(parsed.Errors);
        Assert.True(DialogueSpeakCommand.TryParseRequest(parsed, out var request, out var error), error);
        Assert.Equal("selected.ini", request!.HeadSettingsIni);
        Assert.Null(DialogueSpeakCommand.Validate(request));
        Assert.NotNull(DialogueSpeakCommand.Validate(request with { Gpu = false, NpcFormId = null }));
        Assert.NotNull(DialogueSpeakCommand.Validate(request with { HeadSettingsIni = " " }));
        Assert.NotNull(DialogueSpeakCommand.Validate(request with { Lip = FuzPath, Source = "voices.bsa" }));
        Assert.Null(DialogueSpeakCommand.Validate(request with { Lip = FuzPath, Source = "voices.bsa", HeadSettingsIni = null }));
    }

    /// <summary>The existing native command admits FO3/FNV LIP and Skyrim FUZ; only FNV can select an explicit INI.</summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3, false, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, false, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, false, true)]
    [InlineData(BethesdaGame.Skyrim, true, false)]
    public void NativeSourceProfilesAdmitOnlyTheirWitnessedVoiceAndSettings(BethesdaGame game, bool hasFuz, bool hasSettings)
    {
        DialogueSpeakNativeCapture.ValidateSourceProfile(game, hasFuz, hasSettings);
    }

    /// <summary>Cross-game containers and unqualified INI overrides refuse at the same validation used before native settings IO.</summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout3, false, true)]
    [InlineData(BethesdaGame.Fallout3, true, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, true, false)]
    [InlineData(BethesdaGame.Skyrim, false, false)]
    [InlineData(BethesdaGame.Skyrim, true, true)]
    [InlineData(BethesdaGame.Oblivion, false, false)]
    [InlineData(BethesdaGame.Oblivion, true, false)]
    [InlineData(BethesdaGame.Fallout4, false, false)]
    public void NativeSourceProfilesRefuseUnsupportedGameContainerOrIni(BethesdaGame game, bool hasFuz, bool hasSettings)
    {
        Assert.Throws<NotSupportedException>(() => DialogueSpeakNativeCapture.ValidateSourceProfile(game, hasFuz, hasSettings));
    }

    /// <summary>Native report metadata contains the selected bytes' identity and effective values rather than claiming engine defaults.</summary>
    [Fact]
    public void HeadSettingsReportPreservesProvenanceAndInvariantNumbers()
    {
        var bytes = System.Text.Encoding.ASCII.GetBytes(
            BethesdaMultitool.Tests.Core.Media.Audio.Lip.FnvSpeechHeadSettingsTests.Ini("3", "5", "7"));
        var settings = BethesdaMultitool.Core.Media.Audio.Lip.FnvSpeechHeadSettings.Parse(bytes, Path.Combine(_directory, "selected.ini"));
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject(); DialogueSpeakNativeCapture.WriteHeadSettings(writer, settings); writer.WriteEndObject();
        }
        using var document = JsonDocument.Parse(buffer.ToArray());
        var row = document.RootElement.GetProperty("headSettings");
        Assert.Equal("explicit-ini", row.GetProperty("source").GetString());
        Assert.Equal(settings.SourcePath, row.GetProperty("path").GetString());
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), row.GetProperty("sha256").GetString());
        Assert.Equal(3f, row.GetProperty("pitch").GetSingle());
        Assert.Equal(5f, row.GetProperty("roll").GetSingle());
        Assert.Equal(7f, row.GetProperty("yaw").GetSingle());
    }

    /// <summary>Unsupported settings combinations stop before source IO or output creation.</summary>
    [Fact]
    public async Task CpuHeadSettingsRequestRefusesBeforeOpeningInputs()
    {
        var request = Request([0.1], output: _directory) with { HeadSettingsIni = "selected.ini" };
        using var stdout = new StringWriter(); using var stderr = new StringWriter();
        var code = await DialogueSpeakCommand.RunAsync(request, stdout, stderr, TestContext.Current.CancellationToken,
            (_, _) => throw new InvalidOperationException("No source should open."));
        Assert.Equal(DialogueSpeakCommand.UsageExitCode, code);
        Assert.Empty(stdout.ToString()); Assert.Contains("--head-settings", stderr.ToString(), StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_directory));
    }

    /// <summary>Removes the temporary directory.</summary>
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is harmless; the test result stands.
        }
    }

    /// <summary>
    ///     Two samples of the mouth-opening LIP with the head and eye: at 0 s every weight is zero and the PNG shows the
    ///     rest pose; at 0.1 s Aah is exactly 1, the head's two lower vertices drop by 0.5, and the PNG shows the head below
    ///     its rest outline. Every hash in the document is lowercase hex, the LIP's and the parts' alike. Pixel positions
    ///     and colors are worked by hand (SpeechRigFixture.HeadColor, EyeColor and BackgroundColor; the 64-pixel view puts
    ///     the head on pixels 5 through 58 of both axes), not read from the renderer. Wrong readings rejected: a probe that
    ///     rendered the rest pose would leave pixel (32, 62) at the background in both PNGs; one that ignored the clock
    ///     would report Aah 0 or 1 at both times.
    /// </summary>
    [Fact]
    public async Task WritesPerTimeWeightsAndOnePngPerSample()
    {
        var lip = DialogueSpeakFixture.OpeningLip();
        using var source = DialogueSpeakFixture.Source(lip);
        var request = Request(times: [0.1, 0], output: _directory,
            parts: [(ActorSpeechPartKind.Head, DialogueSpeakFixture.HeadNifPath),
                (ActorSpeechPartKind.EyeLeft, DialogueSpeakFixture.EyeNifPath)]);

        var (exit, stdout, stderr) = await RunAsync(request, DialogueSpeakFixture.Opener(source));

        Assert.Equal(0, exit);
        Assert.Empty(stderr);
        Assert.Contains("2 sample(s)", stdout, StringComparison.Ordinal);
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(_directory,
            DialogueSpeakCommand.JsonFileName), TestContext.Current.CancellationToken));
        var root = json.RootElement;
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(lip)), root.GetProperty("lip").GetProperty("sha256").GetString());
        Assert.Equal("option", root.GetProperty("speechDelay").GetProperty("source").GetString());
        Assert.Equal(0, root.GetProperty("schedule").GetProperty("audioDelayMilliseconds").GetInt32());
        Assert.Equal(60, root.GetProperty("updatesPerSecond").GetInt32());
        Assert.Equal("Fallout3NewVegasEeCompatibility", root.GetProperty("policy").GetString());
        var head = root.GetProperty("parts")[0];
        Assert.Equal("bound", head.GetProperty("status").GetString());
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(SpeechRigFixture.HeadNif())),
            head.GetProperty("nifSha256").GetString());
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(SpeechRigFixture.HeadTri())),
            head.GetProperty("triSha256").GetString());
        Assert.Equal(SpeechRigFixture.HeadFaceBlock, head.GetProperty("geometryBlock").GetInt32());
        Assert.True(head.GetProperty("channels")[5].GetProperty("usedEeCompatibility").GetBoolean());
        Assert.Equal("headTransformUnsupported", head.GetProperty("channels")[32].GetProperty("status").GetString());
        var samples = root.GetProperty("samples");
        Assert.Equal(2, samples.GetArrayLength());
        Assert.Equal(0d, samples[0].GetProperty("audioSeconds").GetDouble());
        Assert.All(samples[0].GetProperty("weights").EnumerateArray(), weight => Assert.Equal(0f, weight.GetSingle()));
        Assert.Equal(1f, samples[1].GetProperty("weights")[0].GetSingle());
        Assert.Equal(0.5f, Displacement(samples[1], "head"));
        Assert.Equal(0f, Displacement(samples[1], "eye-left"));
        Assert.False(samples[1].GetProperty("headTransforms").GetProperty("applied").GetBoolean());

        var neutral = await Png(samples[0]);
        var open = await Png(samples[1]);
        Assert.Equal(64, neutral.Width);
        Assert.Equal(64, neutral.Height);
        Assert.Equal(Background, Pixel(neutral, 32, 62));
        Assert.NotEqual(Background, Pixel(neutral, 10, 10));
        Assert.Equal(Pixel(neutral, 10, 10), Pixel(open, 32, 62));
        Assert.Equal(SpeechRigFixture.BackgroundColor, Pixel(neutral, 4, 32));
        Assert.Equal(SpeechRigFixture.HeadColor, Pixel(neutral, 5, 32));
        Assert.Equal(SpeechRigFixture.HeadColor, Pixel(neutral, 10, 10));
        Assert.Equal(SpeechRigFixture.EyeColor, Pixel(neutral, 32, 38));
        Assert.Equal(SpeechRigFixture.HeadColor, Pixel(open, 32, 62));
    }

    /// <summary>
    ///     With <c>--master</c> the delay comes from the plugin's GMST: 0.17 (bits 0x3E2E147B) and a five-frame lead give
    ///     the documented 336 ms audio delay (Shared docs/m5-lip-clock-binding.md:89-90). Without parts the JSON goes to
    ///     standard output with no render. Control: a plugin without fSpeechDelay is missing, exits 1 and writes no
    ///     document, rather than falling back to the executable's static zero (166 ms).
    /// </summary>
    [Fact]
    public async Task MasterResolvedDelayGivesTheDocumentedClock()
    {
        using var source = DialogueSpeakFixture.Source(DialogueSpeakFixture.Lip(-5, 3));
        var request = Request(times: [0], delay: null, masters: ["FalloutNV.esm"]);

        var (exit, stdout, stderr) = await RunAsync(request, DialogueSpeakFixture.Opener(source),
            DialogueSpeakFixture.Settings(("FalloutNV.esm", 0x00056E31, 0.17f)));
        var (missingExit, missingStdout, missingStderr) = await RunAsync(request, DialogueSpeakFixture.Opener(source),
            DialogueSpeakFixture.Settings());

        Assert.Equal(0, exit);
        Assert.Empty(stderr);
        using var json = JsonDocument.Parse(stdout);
        var delay = json.RootElement.GetProperty("speechDelay");
        Assert.Equal("masters", delay.GetProperty("source").GetString());
        Assert.Equal("0x3E2E147B", delay.GetProperty("float32Bits").GetString());
        Assert.Equal("00056E31", delay.GetProperty("winner").GetProperty("formId").GetString());
        Assert.Equal(336, json.RootElement.GetProperty("schedule").GetProperty("audioDelayMilliseconds").GetInt32());
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("render").ValueKind);
        Assert.Equal(JsonValueKind.Null, json.RootElement.GetProperty("samples")[0].GetProperty("png").ValueKind);
        Assert.Equal(1, missingExit);
        Assert.Empty(missingStdout);
        Assert.Contains("missing", missingStderr, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A requested part that the source does not hold is reported in the JSON and exits 1, while the found part is still
    ///     bound and rendered.
    /// </summary>
    [Fact]
    public async Task AMissingPartIsReportedAndExitsOne()
    {
        using var source = DialogueSpeakFixture.Source(DialogueSpeakFixture.OpeningLip(), includeEye: false);
        var request = Request(times: [0.1], output: _directory,
            parts: [(ActorSpeechPartKind.Head, DialogueSpeakFixture.HeadNifPath),
                (ActorSpeechPartKind.EyeLeft, DialogueSpeakFixture.EyeNifPath)]);

        var (exit, _, stderr) = await RunAsync(request, DialogueSpeakFixture.Opener(source));

        Assert.Equal(1, exit);
        Assert.Contains("1 requested part", stderr, StringComparison.Ordinal);
        using var json = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(_directory,
            DialogueSpeakCommand.JsonFileName), TestContext.Current.CancellationToken));
        var parts = json.RootElement.GetProperty("parts");
        Assert.Equal("bound", parts[0].GetProperty("status").GetString());
        Assert.Equal("missing", parts[1].GetProperty("status").GetString());
        Assert.True(File.Exists(Path.Combine(_directory, "frame-0000.png")));
    }

    /// <summary>
    ///     Usage problems the command detects exit 2 and write nothing to standard output, including an interval so fine
    ///     that the queue would need more than the sample bound.
    /// </summary>
    [Fact]
    public async Task UsageErrorsExitTwo()
    {
        using var source = DialogueSpeakFixture.Source(DialogueSpeakFixture.OpeningLip());
        DialogueSpeakRequest[] requests =
        [
            Request(times: []),
            Request(times: [0], masters: ["FalloutNV.esm"]),
            Request(times: [0], delay: null),
            Request(times: [0], cadence: 0),
            Request(times: [0], size: 16),
            Request(times: [0], interval: -1),
            Request(times: [0], source: null, parts: [(ActorSpeechPartKind.Head, DialogueSpeakFixture.HeadNifPath)]),
            Request(times: [0], parts: [(ActorSpeechPartKind.Head, DialogueSpeakFixture.HeadNifPath),
                (ActorSpeechPartKind.Head, DialogueSpeakFixture.EyeNifPath)]),
            Request(times: [], interval: 1e-6)
        ];

        foreach (var request in requests)
        {
            var (exit, stdout, stderr) = await RunAsync(request, DialogueSpeakFixture.Opener(source));
            Assert.Equal(DialogueSpeakCommand.UsageExitCode, exit);
            Assert.Empty(stdout);
            Assert.StartsWith("dialogue speak:", stderr, StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     An unreadable LIP and a LIP outside the source exit 1; a canceled token exits 130. Control: the same request
    ///     with the readable LIP exits 0.
    /// </summary>
    [Fact]
    public async Task UnreadableInputsExitOneAndCancellationExits130()
    {
        using var garbage = DialogueSpeakFixture.Source([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13]);
        using var good = DialogueSpeakFixture.Source(DialogueSpeakFixture.OpeningLip());
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        var unreadable = await RunAsync(Request(times: [0]), DialogueSpeakFixture.Opener(garbage));
        var absent = await RunAsync(Request(times: [0]) with { Lip = @"sound\voice\absent.lip" },
            DialogueSpeakFixture.Opener(good));
        var canceled = await RunAsync(Request(times: [0]), DialogueSpeakFixture.Opener(good), token: cancellation.Token);
        var control = await RunAsync(Request(times: [0]), DialogueSpeakFixture.Opener(good));

        Assert.Equal(1, unreadable.Exit);
        Assert.Equal(1, absent.Exit);
        Assert.Contains("not found", absent.Stderr, StringComparison.Ordinal);
        Assert.Equal(DialogueSpeakCommand.CanceledExitCode, canceled.Exit);
        Assert.Equal(0, control.Exit);
    }

    /// <summary>
    ///     <c>--interval</c> samples from 0 through the end of the queue in audio time: for the six-row LIP with no lead or
    ///     delay the queue is 6 rows of 1/30 s plus the 0.2 s tail, so 0.1 s steps give 0 to 0.4 (five samples). Explicit
    ///     times merge in sorted order without duplicates.
    /// </summary>
    [Fact]
    public async Task IntervalSamplingCoversTheQueue()
    {
        using var source = DialogueSpeakFixture.Source(DialogueSpeakFixture.OpeningLip());

        var (exit, stdout, _) = await RunAsync(Request(times: [0.4, 0.05], interval: 0.1),
            DialogueSpeakFixture.Opener(source));

        Assert.Equal(0, exit);
        using var json = JsonDocument.Parse(stdout);
        var times = json.RootElement.GetProperty("samples").EnumerateArray()
            .Select(static sample => sample.GetProperty("audioSeconds").GetDouble()).ToArray();
        Assert.Equal([0d, 0.05d, 0.1d, 0.2d, 0.30000000000000004d, 0.4d], times);
    }

    /// <summary>
    ///     The System.CommandLine layer reads numbers with the invariant culture whatever the current culture is, accepts
    ///     comma-separated and repeated times, expands <c>--human-parts</c> to the seven checked parts, and refuses an
    ///     unknown part kind or a comma decimal. The command is registered under <c>dialogue</c>.
    /// </summary>
    [Fact]
    public void ParsesInvariantNumbersAndPartSpecifications()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("de-DE");
        try
        {
            var command = DialogueSpeakCommand.Create();
            var parsed = command.Parse(["line.lip", "--speech-delay", "0.17", "--time", "0,0.5", "--time", "1.25",
                "--human-parts", "--part", "eye-left=meshes\\other\\eye.nif", "--policy", "exact-source"]);
            var badKind = command.Parse(["line.lip", "--speech-delay", "0", "--time", "0", "--part", "brow=x.nif"]);
            var commaDecimal = command.Parse(["line.lip", "--speech-delay", "0,17", "--time", "0"]);

            Assert.True(DialogueSpeakCommand.TryParseRequest(parsed, out var request, out var error), error);
            Assert.Equal(0.17f, request!.SpeechDelaySeconds);
            Assert.Equal([0d, 0.5d, 1.25d], request.Times);
            Assert.Equal(8, request.Parts.Count);
            Assert.Equal((ActorSpeechPartKind.Head, @"meshes\characters\head\headhuman.nif"), request.Parts[0]);
            Assert.Equal((ActorSpeechPartKind.EyeLeft, @"meshes\other\eye.nif"), request.Parts[7]);
            Assert.Same(FaceGenMorphNamePolicy.ExactSource, request.Policy);
            Assert.Equal(DialogueSpeakCommand.DefaultUpdatesPerSecond, request.UpdatesPerSecond);
            Assert.False(DialogueSpeakCommand.TryParseRequest(badKind, out _, out var kindError));
            Assert.Contains("brow", kindError, StringComparison.Ordinal);
            Assert.False(DialogueSpeakCommand.TryParseRequest(commaDecimal, out _, out _));
            Assert.Contains(DialogueCommand.Create().Subcommands, static subcommand => subcommand.Name == "speak");
            Assert.Equal(@"meshes\a.b\head.tri", DialogueSpeakCommand.TriPathBeside(@"meshes\a.b\head.nif"));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    /// <summary>
    ///     The process's real command tree (Program.CreateCliCommand, with CliOptionValueGrammar applied at the root) reaches
    ///     <c>dialogue speak</c>, and the request converts from that tree exactly as from the command alone, although the
    ///     root also declares -o/--output with a default of "output": -o reaches this command's own --output, and without
    ///     it the request has no output directory and the JSON goes to standard output. Negative sample times, which only
    ///     start with a dash and name no option, still parse as values of --time; an option taken as another option's
    ///     value is a usage error. Wrong readings rejected: a value lookup that reached the root's option would give
    ///     "output" instead of null; a grammar that refused every dash-led value would reject -1,3.297; a parser that let
    ///     --speech-delay swallow --human-parts would run with a delay of "--human-parts" and no parts.
    /// </summary>
    [Fact]
    public void TheRealCliParsesNegativeTimesAndRejectsAnOptionSwallowedAsAValue()
    {
        var parsed = Program.CreateCliCommand().Parse(["dialogue", "speak", "line.lip", "--speech-delay", "0.17", "--time",
            "-1,3.297", "--time", "-0.5", "-o", _directory]);
        var withoutOutput = Program.CreateCliCommand().Parse(["dialogue", "speak", "line.lip", "--speech-delay", "0",
            "--time", "0"]);
        var swallowed = Program.CreateCliCommand().Parse(["dialogue", "speak", "line.lip", "--speech-delay",
            "--human-parts", "--time", "0"]);

        Assert.Empty(parsed.Errors);
        Assert.Equal("speak", parsed.CommandResult.Command.Name);
        Assert.True(DialogueSpeakCommand.TryParseRequest(parsed, out var request, out var error), error);
        Assert.Equal("line.lip", request!.Lip);
        Assert.Equal(0.17f, request.SpeechDelaySeconds);
        Assert.Equal([-1d, 3.297d, -0.5d], request.Times);
        Assert.Equal(_directory, request.Output);
        Assert.Empty(request.Parts);
        Assert.Equal(DialogueSpeakCommand.DefaultUpdatesPerSecond, request.UpdatesPerSecond);
        Assert.Empty(withoutOutput.Errors);
        Assert.True(DialogueSpeakCommand.TryParseRequest(withoutOutput, out var bare, out var bareError), bareError);
        Assert.Null(bare!.Output);
        Assert.Equal(DialogueSpeakCommand.DefaultSize, bare.Size);
        Assert.Contains(swallowed.Errors, static parseError => parseError.Message.Contains(
            "'--speech-delay' requires a value, but '--human-parts' is an option", StringComparison.Ordinal));
    }

    /// <summary>The real command retains its CPU grammar and accepts a single explicitly selected native actor.</summary>
    [Fact]
    public void ParsesNativeActorWithoutChangingCpuDefaults()
    {
        var parsed = Program.CreateCliCommand().Parse(["dialogue", "speak", "line.lip", "--gpu", "--npc", "0x00092BD2",
            "--master", "FalloutNV.esm", "--time", "3.297", "-o", _directory]);
        Assert.Empty(parsed.Errors);
        Assert.True(DialogueSpeakCommand.TryParseRequest(parsed, out var request, out var error), error);
        Assert.True(request!.Gpu);
        Assert.Equal(0x00092BD2u, request.NpcFormId);
        Assert.Equal(["FalloutNV.esm"], request.Masters);
        Assert.Equal([3.297d], request.Times);
        Assert.Null(DialogueSpeakCommand.Validate(request));
        var cpu = Request([-1d]);
        Assert.False(cpu.Gpu);
        Assert.Null(cpu.NpcFormId);
        Assert.Null(DialogueSpeakCommand.Validate(cpu));
    }

    /// <summary>Unsupported native combinations refuse before source opening or output creation.</summary>
    [Theory]
    [InlineData("missing-npc")]
    [InlineData("npc-without-gpu")]
    [InlineData("explicit-delay")]
    [InlineData("raw-parts")]
    [InlineData("meshes")]
    [InlineData("negative-time")]
    [InlineData("negative-time-in-sequence")]
    [InlineData("nonpositive-interval")]
    [InlineData("overflow-time")]
    [InlineData("missing-output")]
    public async Task NativeRequestsRefuseUnsupportedCombinationsBeforeOpeningSources(string variant)
    {
        var request = Request([0d], delay: null, masters: ["FalloutNV.esm"], output: _directory)
            with { Gpu = true, NpcFormId = 0x92BD2 };
        request = variant switch
        {
            "missing-npc" => request with { NpcFormId = null },
            "npc-without-gpu" => request with { Gpu = false },
            "explicit-delay" => request with { SpeechDelaySeconds = 0, Masters = [] },
            "raw-parts" => request with { Parts = [(ActorSpeechPartKind.Head, "head.nif")] },
            "meshes" => request with { Meshes = "other" },
            "negative-time" => request with { Times = [-1d] },
            "negative-time-in-sequence" => request with { Times = [0d, -1d] },
            "nonpositive-interval" => request with { Times = [], Interval = 0d },
            "overflow-time" => request with { Times = [double.MaxValue] },
            "missing-output" => request with { Output = null },
            _ => throw new ArgumentException(variant, nameof(variant))
        };
        var opened = false;
        var result = await RunAsync(request, (_, _) =>
        {
            opened = true;
            throw new InvalidOperationException("Validation must precede source access.");
        });
        Assert.Equal(DialogueSpeakCommand.UsageExitCode, result.Exit);
        Assert.False(opened);
        Assert.Empty(result.Stdout);
        Assert.NotEmpty(result.Stderr);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_directory));
    }

    /// <summary>A native frame sequence takes several --time values or an --interval, alone or together.</summary>
    [Theory]
    [InlineData("several-times")]
    [InlineData("interval")]
    [InlineData("times-and-interval")]
    public void NativeSequencesValidateWithSeveralTimesOrAnInterval(string variant)
    {
        var request = Request([0d], delay: null, masters: ["FalloutNV.esm"], output: _directory)
            with { Gpu = true, NpcFormId = 0x92BD2 };
        request = variant switch
        {
            "several-times" => request with { Times = [0d, 0.5d, 1d] },
            "interval" => request with { Times = [], Interval = 1d / 30d },
            "times-and-interval" => request with { Times = [0.25d], Interval = 0.1d },
            _ => throw new ArgumentException(variant, nameof(variant))
        };
        Assert.Null(DialogueSpeakCommand.Validate(request));
    }

    /// <summary>Skyrim uses the same command grammar with an exact FUZ response and explicit selected actor.</summary>
    [Fact]
    public void ParsesOriginalSkyrimFuzWithoutAddingInferredSpeakerSelection()
    {
        var parsed = Program.CreateCliCommand().Parse(["dialogue", "speak", FuzPath, "--gpu", "--npc", "01000900",
            "--source", "voices.bsa", "--master", "Skyrim.esm", "--time", "0.1", "-o", _directory]);
        Assert.Empty(parsed.Errors);
        Assert.True(DialogueSpeakCommand.TryParseRequest(parsed, out var request, out var error), error);
        Assert.Equal(FuzPath, request!.Lip);
        Assert.Equal(0x01000900u, request.NpcFormId);
        Assert.Equal("voices.bsa", request.Source);
        Assert.Null(DialogueSpeakCommand.Validate(request));
    }

    /// <summary>FUZ is never silently treated as a raw CPU LIP or admitted without its source catalog.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FuzUsageRefusesBeforeSourceOpening(bool missingSource)
    {
        var request = Request([0.1], delay: null, masters: ["Skyrim.esm"], output: _directory)
            with { Lip = FuzPath, Gpu = missingSource, NpcFormId = missingSource ? 0x900u : null,
                Source = missingSource ? null : DialogueSpeakFixture.SourceName };
        var result = await RunAsync(request, (_, _) => throw new InvalidOperationException("Must not open sources."));
        Assert.Equal(DialogueSpeakCommand.UsageExitCode, result.Exit);
        Assert.Contains("FUZ", result.Stderr, StringComparison.Ordinal);
        Assert.Empty(result.Stdout);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_directory));
    }

    /// <summary>The grid and bytes belong to the exact cataloged FUZ, never an external same-stem LIP.</summary>
    [Fact]
    public void FuzReadsItsOwnEmbeddedOriginalGridAndRetainsTheVoiceIdentity()
    {
        var lip = OriginalSkyrimLip();
        var fuz = FuzFixture.Compose(1, (uint)lip.Length, lip, FuzFixture.MinimalAudio());
        using var source = new MemoryGameFileSystem("voices.bsa", (FuzPath, fuz),
            (Path.ChangeExtension(FuzPath, ".lip"), DialogueSpeakFixture.OpeningLip()));
        var result = DialogueSpeakNativeCapture.ReadFuz(source, FuzPath.ToUpperInvariant().Replace('/', '\\'),
            TestContext.Current.CancellationToken);
        Assert.Equal(fuz, result.Bytes);
        Assert.Equal(lip, result.LipBytes);
        Assert.Equal("skyrim.esm", result.Candidate.Plugin);
        Assert.Equal("malecommoneraccented", result.Candidate.VoiceType);
        Assert.Equal(0x800u, result.Candidate.OriginalInfoFormId);
        Assert.Equal((byte)1, result.Candidate.ResponseNumber);
        Assert.Equal("voices.bsa", result.Candidate.Audio.Source);
        Assert.Empty(result.Candidate.LipCompanions);
        Assert.Equal(0x0Du, result.Timeline.Flags);
        Assert.Equal(-4, result.Timeline.StartingFrame);
        Assert.Equal(1f, result.Timeline.GetValue(0, 0));
        Assert.Equal(-0.125f, result.Timeline.GetValue(0, 32));
        Assert.Equal(1, source.Reads);
    }

    /// <summary>A same-stem external LIP cannot repair an empty or unsupported embedded grid.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FuzRefusesAbsentOrUnsupportedEmbeddedGrid(bool empty)
    {
        byte[] lip = empty ? [] : [1, 2, 3, 4];
        using var source = new MemoryGameFileSystem("voices.bsa",
            (FuzPath, FuzFixture.Compose(1, (uint)lip.Length, lip, FuzFixture.MinimalAudio())),
            (Path.ChangeExtension(FuzPath, ".lip"), DialogueSpeakFixture.OpeningLip()));
        Assert.Throws<NotSupportedException>(() => DialogueSpeakNativeCapture.ReadFuz(source, FuzPath,
            TestContext.Current.CancellationToken));
        Assert.Equal(1, source.Reads);
    }

    /// <summary>A noncataloged path and cancellation stop before payload access.</summary>
    [Fact]
    public void FuzDoesNotSearchForAnotherResponseOrIgnoreCancellation()
    {
        using var source = new MemoryGameFileSystem("voices.bsa", (FuzPath, FuzFixture.Minimal()));
        Assert.Throws<NotSupportedException>(() => DialogueSpeakNativeCapture.ReadFuz(source,
            FuzPath.Replace("_1.fuz", "_2.fuz", StringComparison.Ordinal), TestContext.Current.CancellationToken));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() => DialogueSpeakNativeCapture.ReadFuz(source,
            FuzPath, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Equal(0, source.Reads);
    }

    /// <summary>Equal low FormIDs in different plugin namespaces cannot select another INFO or speaker.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OriginalFuzResolvesThePluginQualifiedResponseAndExplicitSpeaker(bool declaredSpeaker)
    {
        var selected = OriginalSkyrimSelection();
        var info = selected.Records.Dialogues.Single(info => info.FormId == 0x01000800);
        selected.Records.Dialogues.Remove(info);
        selected.Records.Dialogues.Add(info with { SpeakerFormId = declaredSpeaker ? 0x01000900u : null });
        var winner = DialogueSpeakNativeCapture.ValidateOriginalSkyrimResponse(OriginalCandidate(), selected,
            0x01000900, "MaleCommonerAccented", TestContext.Current.CancellationToken);
        Assert.Equal("Skyrim.esm", winner.Plugin);
        Assert.Equal(0x01000800u, winner.LoadOrderFormId);
        Assert.Equal(0x800u, winner.FileLocalFormId);
        Assert.Equal(64, winner.Offset);
    }

    /// <summary>Refuses mismatched voices/responses and ambiguous, deleted, clamped or converted INFO provenance.</summary>
    [Theory]
    [InlineData("plugin")]
    [InlineData("response")]
    [InlineData("voice")]
    [InlineData("speaker")]
    [InlineData("deleted")]
    [InlineData("clamped")]
    [InlineData("ambiguous")]
    [InlineData("signature")]
    [InlineData("converted")]
    [InlineData("duplicate-response")]
    [InlineData("wrong-game")]
    public void OriginalFuzRefusesUnsupportedResponseIdentity(string variant)
    {
        var selected = OriginalSkyrimSelection(variant);
        var candidate = OriginalCandidate();
        if (variant == "plugin") candidate = candidate with { Plugin = "Absent.esm" };
        if (variant == "response") candidate = candidate with { ResponseNumber = 2 };
        if (variant == "voice") candidate = candidate with { VoiceType = "OtherVoice" };
        Assert.Throws<NotSupportedException>(() => DialogueSpeakNativeCapture.ValidateOriginalSkyrimResponse(
            candidate, selected, 0x01000900, "MaleCommonerAccented", TestContext.Current.CancellationToken));
    }

#if !WINDOWS_GUI
    /// <summary>The FUZ route also refuses native capture on portable builds without writing CPU substitutes.</summary>
    [Fact]
    public async Task PortableFuzRequestRefusesWithoutCpuFallback()
    {
        var lip = OriginalSkyrimLip();
        using var source = new MemoryGameFileSystem(DialogueSpeakFixture.SourceName,
            (FuzPath, FuzFixture.Compose(1, (uint)lip.Length, lip, FuzFixture.MinimalAudio())));
        var request = Request([0.1], delay: null, masters: ["Skyrim.esm"], output: _directory)
            with { Lip = FuzPath, Gpu = true, NpcFormId = 0x900 };
        var result = await RunAsync(request, DialogueSpeakFixture.Opener(source));
        Assert.Equal(1, result.Exit);
        Assert.Contains("Windows native build", result.Stderr, StringComparison.Ordinal);
        Assert.Empty(result.Stdout);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_directory));
        Assert.Equal(1, source.Reads);
    }

    /// <summary>A portable build never labels CPU pixels as a successfully submitted native head pose.</summary>
    [Fact]
    public async Task PortableNativeRequestRefusesWithoutCpuFallback()
    {
        using var source = DialogueSpeakFixture.Source(DialogueSpeakFixture.OpeningLip());
        var request = Request([0.1], delay: null, masters: ["FalloutNV.esm"], output: _directory)
            with { Gpu = true, NpcFormId = 0x92BD2 };
        var result = await RunAsync(request, DialogueSpeakFixture.Opener(source));
        Assert.Equal(1, result.Exit);
        Assert.Contains("Windows native build", result.Stderr, StringComparison.Ordinal);
        Assert.Empty(result.Stdout);
        Assert.Empty(Directory.EnumerateFileSystemEntries(_directory));
    }
#endif

    private const string FuzPath = "sound/voice/skyrim.esm/malecommoneraccented/quest__00000800_1.fuz";

    // Independent 0x0D grid: one row starting at -4, Aah=1 and HeadYaw=-0.125.
    private static byte[] OriginalSkyrimLip() =>
        [1, 0, 0, 0, 160, 0, 0, 0, 13, 0, 0, 0, 1, 0, 3, 0, 252, 255, 255, 255, 16, 0, 5, 0, 128, 63, 0, 127, 0, 190];

    private static DialogueAudioCandidate OriginalCandidate() => new("skyrim.esm", "malecommoneraccented", 0x800, 1,
        new GameFileEntry(FuzPath, 64, "voices.bsa"), []);

    private LoadOrderSelectionView OriginalSkyrimSelection(string variant = "")
    {
        var order = PluginLoadOrder.Create([Path.Combine(_directory, "Other.esm"),
            Path.Combine(_directory, "Skyrim.esm")], false, _ => []);
        var other = new LoadOrderRecordVersion("Other.esm", order.Entries[0].Path, 0x800, 0x800, "INFO", null, 0, 24);
        var original = new LoadOrderRecordVersion("Skyrim.esm", order.Entries[1].Path, 0x800, 0x01000800,
            variant == "signature" ? "NPC_" : "INFO", null, variant == "deleted" ? 0x20u : 0, 64,
            WasClamped: variant == "clamped");
        var versions = new List<LoadOrderRecordVersion> { other, original };
        if (variant == "ambiguous") versions.Add(original with { Offset = 128 });
        var index = LoadOrderRecordIndex.Create(order, versions);
        var info = new DialogueRecord { FormId = 0x800, Responses = [new DialogueResponse { ResponseNumber = 1 }] };
        var records = new RecordCollection { Game = variant == "wrong-game" ? BethesdaGame.FalloutNewVegas : BethesdaGame.Skyrim,
            Dialogues = [info] };
        var selected = LoadOrderSelectionView.FromSources(order, index,
            [(order.Entries[0], records), (order.Entries[1], records)]);
        var selectedInfo = selected.Records.Dialogues.SingleOrDefault(item => item.FormId == 0x01000800);
        if (selectedInfo is not null)
        {
            selected.Records.Dialogues.Remove(selectedInfo);
            selected.Records.Dialogues.Add(selectedInfo with
            {
                SpeakerFormId = variant == "speaker" ? 0x01000901u : null,
                AudioSourceInfoFormId = variant == "converted" ? 0x800u : null,
                Responses = variant == "duplicate-response" ? [.. selectedInfo.Responses, new DialogueResponse { ResponseNumber = 1 }]
                    : selectedInfo.Responses
            });
        }
        return selected;
    }

    /// <summary>The background color, the renderer's documented (24, 24, 28), as a literal.</summary>
    private static (byte R, byte G, byte B) Background => SpeechRigFixture.BackgroundColor;

    /// <summary>A request over the fake source with the mouth-opening defaults.</summary>
    private static DialogueSpeakRequest Request(double[] times, float? delay = 0f, string[]? masters = null,
        int cadence = 60, int size = 64, double? interval = null, string? output = null,
        string? source = DialogueSpeakFixture.SourceName, (ActorSpeechPartKind, string)[]? parts = null) =>
        new(DialogueSpeakFixture.LipPath, source, null, parts ?? [], delay, masters ?? [], cadence, times, interval,
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, output, size);

    /// <summary>Runs the command with captured output streams.</summary>
    private static async Task<(int Exit, string Stdout, string Stderr)> RunAsync(DialogueSpeakRequest request,
        Func<string, CancellationToken, IGameFileSystem> opener,
        Func<string, CancellationToken, Task<IReadOnlyList<GameSettingRecord>?>>? settings = null,
        CancellationToken? token = null)
    {
        await using var stdout = new StringWriter(CultureInfo.InvariantCulture);
        await using var stderr = new StringWriter(CultureInfo.InvariantCulture);
        var exit = await DialogueSpeakCommand.RunAsync(request, stdout, stderr,
            token ?? TestContext.Current.CancellationToken, opener, settings ?? DialogueSpeakFixture.Settings());
        return (exit, stdout.ToString(), stderr.ToString());
    }

    /// <summary>A sample's per-part maximum displacement.</summary>
    private static float Displacement(JsonElement sample, string kind) =>
        sample.GetProperty("parts").EnumerateArray().Single(part => part.GetProperty("kind").GetString() == kind)
            .GetProperty("maximumDisplacement").GetSingle();

    /// <summary>Decodes the PNG a sample names inside the output directory.</summary>
    private async Task<DecodedTexture> Png(JsonElement sample)
    {
        var name = sample.GetProperty("png").GetString();
        Assert.NotNull(name);
        var bytes = await File.ReadAllBytesAsync(Path.Combine(_directory, name), TestContext.Current.CancellationToken);
        return PngImageDecoder.Decode(bytes);
    }

    /// <summary>The RGB of one pixel.</summary>
    private static (byte R, byte G, byte B) Pixel(DecodedTexture image, int x, int y)
    {
        var offset = (y * image.Width + x) * 4;
        return (image.Pixels[offset], image.Pixels[offset + 1], image.Pixels[offset + 2]);
    }
}
