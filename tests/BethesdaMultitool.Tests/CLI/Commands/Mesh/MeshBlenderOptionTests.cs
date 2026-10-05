using System.CommandLine;
using BethesdaMultitool.CLI.Commands.Mesh;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Settings;
using Slfx77.Multitool.Media.Blender;
using Slfx77.Multitool.Media.Models;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Mesh;

/// <summary>
///     The Blender options of <c>mesh convert</c> (cut-2 SETTINGS-SKY slice A4; design sections 3.3 and 3.9):
///     <c>--blender</c>, <c>--blender-memory</c> and <c>--blender-timeout</c> parse only with <c>--format blend</c>
///     and only with values the Shared writer's own rules accept (a usage error, exit 2, otherwise, and never an unhandled
///     exception); the command passes them to the writer exactly as typed; a stale explicit path is a plan error (exit 2)
///     naming it, with nothing read or converted; and the conversion locates Blender through the settings it is given.
///     Nothing here starts Blender: every run that reaches conversion has a memory gate that admits no item, and the store
///     is a private file, never the user's.
/// </summary>
public sealed class MeshBlenderOptionTests : IDisposable
{
    private static readonly float[] QuadVertices = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f, 1f, 1f, 0.5f];
    private static readonly float[] QuadNormals = [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f];
    private static readonly ushort[] QuadTriangles = [0, 1, 2, 1, 3, 2];

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-mesh-blender-").FullName;
    private int _samples;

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
    ///     The three options parse with <c>--format blend</c>, at Shared's inclusive bounds included (1024 GiB, 1440
    ///     minutes). Each malformed value (zero, text, an exponent, above the bound, a relative path) and any Blender
    ///     option without <c>--format blend</c> is a parse error naming the option, without the runtime's parameter-name
    ///     suffix, mapped to the usage exit code. A Blender option without its value, or beside a <c>--format</c> outside
    ///     glb and blend, is that option's own usage error (exit 2) rather than an exception thrown out of parsing, which
    ///     reading the values in the command validator would cause. Control: the same command without a Blender option
    ///     parses with either format, so the errors are the options' own.
    /// </summary>
    [Fact]
    public void BlenderOptions_ParseOnlyOnBlend_WithValuesTheWriterAccepts()
    {
        var root = new RootCommand();
        root.Subcommands.Add(MeshCommand.Create());
        string[] convert = ["mesh", "convert", "a.nif", "out"];
        var blender = Path.Combine(_directory, "Blender", "blender.exe");

        Assert.Empty(root.Parse(convert).Errors);
        Assert.Empty(root.Parse([.. convert, "--format", "blend"]).Errors);
        Assert.Empty(root.Parse([.. convert, "--format", "blend", "--blender", blender, "--blender-memory", "2.5",
            "--blender-timeout", "30"]).Errors);
        Assert.Empty(root.Parse([.. convert, "--format", "blend", "--blender-memory", "1024"]).Errors);
        Assert.Empty(root.Parse([.. convert, "--format", "blend", "--blender-timeout", "1440"]).Errors);

        string[][] refused =
        [
            [.. convert, "--blender", blender],
            [.. convert, "--format", "glb", "--blender-memory", "2"],
            [.. convert, "--format", "glb", "--blender-timeout", "5"],
            [.. convert, "--format", "blend", "--blender", "relative/blender.exe"],
            [.. convert, "--format", "blend", "--blender-memory", "0"],
            [.. convert, "--format", "blend", "--blender-memory", "two"],
            [.. convert, "--format", "blend", "--blender-memory", "1e1"],
            [.. convert, "--format", "blend", "--blender-memory", "1025"],
            [.. convert, "--format", "blend", "--blender-timeout", "0"],
            [.. convert, "--format", "blend", "--blender-timeout", "1441"]
        ];
        foreach (var args in refused)
        {
            var parse = root.Parse(args);
            Assert.True(parse.Errors.Count > 0, string.Join(' ', args) + " parsed without an error");
            Assert.All(parse.Errors, e => Assert.Contains("blender", e.Message, StringComparison.Ordinal));
            Assert.All(parse.Errors, e => Assert.DoesNotContain("(Parameter", e.Message, StringComparison.Ordinal));
            Assert.Equal(MeshCommand.UsageExitCode, MeshCommand.MapUsageExitCode(parse, 1));
        }

        Assert.Contains(root.Parse(refused[1]).Errors,
            e => string.Equals(e.Message, MeshCommand.BlenderOptionsNeedBlend, StringComparison.Ordinal));

        string[][] malformed =
        [
            [.. convert, "--format", "blend", "--blender-memory"],
            [.. convert, "--format", "blend", "--blender-timeout", "--overwrite"],
            [.. convert, "--format", "blend", "--blender"],
            [.. convert, "--format", "fbx", "--blender", blender]
        ];
        foreach (var args in malformed)
        {
            var parse = root.Parse(args);
            Assert.True(parse.Errors.Count > 0, string.Join(' ', args) + " parsed without an error");
            Assert.DoesNotContain(parse.Errors,
                e => string.Equals(e.Message, MeshCommand.BlenderOptionsNeedBlend, StringComparison.Ordinal));
            Assert.Equal(MeshCommand.UsageExitCode, MeshCommand.MapUsageExitCode(parse, 1));
        }
    }

    /// <summary>
    ///     The request carries the Blender options under the Shared writer's keys exactly as typed, and the Shared writer
    ///     accepts that bag and keeps the typed text (its package-only preflight locates nothing). Control: without the
    ///     options the bag is empty, which the GLB writer requires (it refuses any key).
    /// </summary>
    [Fact]
    public async Task ConvertOptions_CarryTheBlenderBagAsTyped()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var blender = Path.Combine(_directory, "Blender", "blender.exe");

        var options = MeshCommand.CreateConvertOptions("blend", 1, false, blender, "2.5", "30");

        Assert.Equal(3, options.WriterOptions.Count);
        Assert.Equal(blender, options.WriterOptions[BethesdaModelWorkflow.BlenderOptionKey]);
        Assert.Equal("2.5", options.WriterOptions[BethesdaModelWorkflow.BlenderMemoryOptionKey]);
        Assert.Equal("30", options.WriterOptions[BethesdaModelWorkflow.BlenderTimeoutOptionKey]);
        var validated = ModelBlendWriter.PreflightPackage(options.WriterOptions, cancellationToken).Options;
        Assert.Equal("2.5", validated[BethesdaModelWorkflow.BlenderMemoryOptionKey]);
        Assert.Equal("30", validated[BethesdaModelWorkflow.BlenderTimeoutOptionKey]);
        Assert.Equal(Path.GetFullPath(blender), validated[BethesdaModelWorkflow.BlenderOptionKey]);

        var none = MeshCommand.CreateConvertOptions("glb", 1, false, null, null, null);
        Assert.Empty(none.WriterOptions);
        await new ModelGlbWriter().PreflightAsync(none.WriterOptions, cancellationToken);
        await Assert.ThrowsAsync<ArgumentException>(async () =>
            await new ModelGlbWriter().PreflightAsync(options.WriterOptions, cancellationToken));
    }

    /// <summary>
    ///     The omitted options take Shared's defaults, the design's 4 GiB and 10 minutes (section 3.3), and the help text
    ///     states them from the same source. A Shared change to either default fails here, so the design table is revisited.
    /// </summary>
    [Fact]
    public void BlenderDefaults_AreTheDesignsValues_AndTheHelpStatesThem()
    {
        var defaults = BethesdaModelWorkflow.BlenderWriterDefaults();

        Assert.Equal("4", defaults[BethesdaModelWorkflow.BlenderMemoryOptionKey]);
        Assert.Equal("10", defaults[BethesdaModelWorkflow.BlenderTimeoutOptionKey]);
        Assert.False(defaults.ContainsKey(BethesdaModelWorkflow.BlenderOptionKey));
        Assert.Contains("(default 4;", MeshCommand.CreateBlenderMemoryOption().Description, StringComparison.Ordinal);
        Assert.Contains("(default 10;", MeshCommand.CreateBlenderTimeoutOption().Description, StringComparison.Ordinal);
        Assert.Contains(BlenderToolDescriptor.MinimumVersion.ToString(2), MeshCommand.CreateBlenderOption().Description,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     A refusal reads without the parameter-name suffix the runtime appends to an argument exception's message, and
    ///     only that suffix goes, on the Shared writer's own refusal of a zero memory ceiling. Control: the same message
    ///     carried by an exception that is not an argument exception is kept whole.
    /// </summary>
    [Fact]
    public void RefusalText_DropsOnlyTheRuntimesParameterSuffix()
    {
        var failure = Assert.ThrowsAny<ArgumentException>(() => ModelBlendWriter.PreflightPackage(
            new Dictionary<string, string>(StringComparer.Ordinal) { [BethesdaModelWorkflow.BlenderMemoryOptionKey] = "0" },
            TestContext.Current.CancellationToken));
        var suffix = " (Parameter '" + failure.ParamName + "')";

        var refusal = BethesdaModelWorkflow.RefusalText(failure);

        Assert.EndsWith(suffix, failure.Message, StringComparison.Ordinal);
        Assert.Equal(failure.Message[..^suffix.Length], refusal);
        Assert.Contains(BethesdaModelWorkflow.BlenderMemoryOptionKey, refusal, StringComparison.Ordinal);
        Assert.Equal(failure.Message, BethesdaModelWorkflow.RefusalText(new InvalidDataException(failure.Message)));
    }

    /// <summary>
    ///     A stale explicit <c>--blender</c> path is a plan error (exit 2) carrying the locator's SelectionInvalid text,
    ///     which names the path and its source, before any input is read or any item admitted: the store holds no
    ///     selection, the memory gate is never sampled and no output exists. Control:
    ///     <see cref="SavedSetting_IsUsedWithoutBlender_AndTheExplicitPathWinsOverIt" />.
    /// </summary>
    [Fact]
    public async Task StaleExplicitBlender_IsAPlanError_AndNothingRuns()
    {
        var stale = Path.Combine(_directory, "no-blender", "blender.exe");
        var output = Path.Combine(_directory, "out");
        var error = new StringWriter();

        var exit = await ConvertBlendAsync(stale, Settings(), output, error);

        Assert.Equal(MeshCommand.UsageExitCode, exit);
        var text = error.ToString();
        Assert.StartsWith(MeshCommand.PreflightRefusalPrefix, text, StringComparison.Ordinal);
        Assert.Contains("Explicit", text, StringComparison.Ordinal);
        Assert.Contains("does not exist", text, StringComparison.Ordinal);
        Assert.Contains(stale, text, StringComparison.Ordinal);
        Assert.Equal(0, _samples);
        Assert.False(Directory.Exists(output));
    }

    /// <summary>
    ///     Control for <see cref="StaleExplicitBlender_IsAPlanError_AndNothingRuns" />, through the same harness: with a
    ///     saved selection (a file that is not a Blender executable) and no <c>--blender</c>, the refusal names the saved
    ///     setting and its path, so the saved setting is consulted and a bad one is refused rather than passed over; with
    ///     <c>--blender</c> as well, the refusal names the explicit path and not the saved one, so the explicit path wins
    ///     and never falls through. That the saved setting comes before PATH and the known installs is shown only where
    ///     discovery would find a real Blender (as on a development machine with Blender installed); elsewhere a reversed
    ///     order would give the same text.
    /// </summary>
    [Fact]
    public async Task SavedSetting_IsUsedWithoutBlender_AndTheExplicitPathWinsOverIt()
    {
        var saved = await SaveFakeBlenderAsync();
        var settings = Settings();
        Assert.True(settings.SetPath(BlenderToolDescriptor.ToolId, saved));
        var stale = Path.Combine(_directory, "no-blender", "blender.exe");

        var savedError = new StringWriter();
        var savedExit = await ConvertBlendAsync(null, settings, Path.Combine(_directory, "out-saved"), savedError);
        var explicitError = new StringWriter();
        var explicitExit = await ConvertBlendAsync(stale, settings, Path.Combine(_directory, "out-explicit"),
            explicitError);

        Assert.Equal(MeshCommand.UsageExitCode, savedExit);
        Assert.Contains("SavedSetting", savedError.ToString(), StringComparison.Ordinal);
        Assert.Contains(saved, savedError.ToString(), StringComparison.Ordinal);
        Assert.Equal(MeshCommand.UsageExitCode, explicitExit);
        Assert.Contains(stale, explicitError.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("SavedSetting", explicitError.ToString(), StringComparison.Ordinal);
        Assert.Equal(0, _samples);
    }

    /// <summary>
    ///     The conversion itself (not only the command's pre-check) locates Blender through the settings it is given:
    ///     <see cref="BethesdaModelWorkflow.ConvertAsync" /> with a private store holding a stale saved selection fails in
    ///     the Shared planner's writer preflight naming that setting and this test's path. Writers built from the default
    ///     per-user store instead would find the user's selection, a discovered Blender or none, and could not name it.
    ///     At Shared 78c4ef42 the planner lets the writer's <see cref="InvalidDataException" /> escape (the reason for the
    ///     command's pre-check); when Shared reports it as a plan error, this test and the pre-check change together.
    /// </summary>
    [Fact]
    public async Task ConvertAsync_LocatesBlenderThroughTheSettingsItIsGiven()
    {
        var saved = await SaveFakeBlenderAsync();
        var settings = Settings();
        Assert.True(settings.SetPath(BlenderToolDescriptor.ToolId, saved));
        var model = await WriteModelAsync();
        var output = Path.Combine(_directory, "out-direct");

        var failure = await Assert.ThrowsAsync<InvalidDataException>(() => BethesdaModelWorkflow.ConvertAsync(model,
            null, output, MeshCommand.CreateConvertOptions("blend", 1, false, null, null, null), "fnv", null,
            memory: RefusingGate(), cancellationToken: TestContext.Current.CancellationToken, toolSettings: settings));

        Assert.Contains("SavedSetting", failure.Message, StringComparison.Ordinal);
        Assert.Contains(saved, failure.Message, StringComparison.Ordinal);
        Assert.Equal(0, _samples);
        Assert.False(Directory.Exists(output));
    }

    /// <summary>A private settings store in the temporary directory (never the user's shared store).</summary>
    private ExternalToolSettings Settings()
    {
        return new ExternalToolSettings(Path.Combine(_directory, "external-tools.json"));
    }

    /// <summary>Writes a file named like Blender that is not a Blender executable, for a saved selection.</summary>
    private async Task<string> SaveFakeBlenderAsync()
    {
        var saved = Path.Combine(_directory, "saved", "blender.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
        await File.WriteAllTextAsync(saved, "not a Blender executable", TestContext.Current.CancellationToken);
        return saved;
    }

    /// <summary>Writes the synthetic single-shape NIF every conversion here reads.</summary>
    private async Task<string> WriteModelAsync()
    {
        var model = Path.Combine(_directory, "model.nif");
        await File.WriteAllBytesAsync(model, NifModelTestSupport.SingleTriShape(
                new NifTestGeometryStreams { Vertices = QuadVertices, Normals = QuadNormals }, QuadTriangles),
            TestContext.Current.CancellationToken);
        return model;
    }

    /// <summary>
    ///     A memory gate that admits no item (it throws when sampled and counts the samples), so no writer can start
    ///     Blender even if preflight were to accept a real installation: a sampled item fails and the rest are not
    ///     attempted.
    /// </summary>
    private ModelMemoryGate RefusingGate()
    {
        return new ModelMemoryGate(() =>
        {
            Interlocked.Increment(ref _samples);
            throw new InvalidOperationException("This test admits no item, so no writer can start Blender.");
        });
    }

    /// <summary>
    ///     Runs <c>mesh convert --format blend</c> over the synthetic NIF with the given <c>--blender</c> (or none) and
    ///     <see cref="RefusingGate" />.
    /// </summary>
    private async Task<int> ConvertBlendAsync(string? blender, ExternalToolSettings settings, string output,
        TextWriter error)
    {
        var model = await WriteModelAsync();
        return await MeshCommand.ExecuteConvertAsync(model, output, null, "fnv", "blend", 1, false, new StringWriter(),
            error, TestContext.Current.CancellationToken, RefusingGate(), blender: blender, toolSettings: settings);
    }
}
