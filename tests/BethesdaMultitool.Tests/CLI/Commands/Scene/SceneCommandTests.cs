using System.Buffers.Binary;
using System.CommandLine;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Mesh;
using BethesdaMultitool.CLI.Commands.Scene;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Scene;

/// <summary>
///     The <c>scene</c> shell (cut-2 SCENE-3D plan, slice S0) over the Shared model operations, with fake readers in a
///     private temporary directory: parsing, the <c>--include</c> mapping onto Shared's layer selection (as values and as
///     what the GLB writer draws), the <c>dimension:</c> line, and the exit codes 0, 1, 2 and 130. Only the GLB writer is
///     exercised (a <c>.blend</c> would launch Blender). The memory gate is injected with an ample sample, so results do
///     not depend on the host's free memory.
/// </summary>
public sealed class SceneCommandTests : IDisposable
{
    private const string FormatId = "test.scene";

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-scene-command-").FullName;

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
    ///     <c>scene info</c> on a recognized scene exits 0 and prints the Shared text and the <c>dimension:</c> line its
    ///     reader's format metadata declares. Control: the same scene under a reader whose metadata declares no dimension
    ///     prints "not declared", so the line comes from the metadata, not from the shell.
    /// </summary>
    [Fact]
    public async Task Info_ExitsZero_AndPrintsTheDimensionTheReaderDeclares()
    {
        var scene = WriteScene("level.scn");

        var (exit, text, _) = await InfoAsync(scene, Registry(new FakeSceneReader(FormatId)));
        var (controlExit, controlText, _) = await InfoAsync(scene,
            Registry(new FakeSceneReader(FormatId, declaresDimension: false)));

        Assert.Equal(0, exit);
        Assert.Contains("format: " + FormatId, text, StringComparison.Ordinal);
        Assert.Contains("dimension: " + SceneDimension.ThreeD, text, StringComparison.Ordinal);
        Assert.Equal(0, controlExit);
        Assert.Contains("dimension: " + SceneDimension.NotDeclared, controlText, StringComparison.Ordinal);
        Assert.DoesNotContain("dimension: " + SceneDimension.ThreeD + Environment.NewLine, controlText,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     <c>scene info</c> exit codes: a reader that throws on corrupt input is 1; two readers that both recognize the
    ///     content are ambiguous, 2; a reader that cancels the caller's token mid-read is 130; content no reader recognizes,
    ///     named explicitly, is 1. A container without <c>--entry</c> and <c>--entry</c> on a file are usage errors, 2.
    /// </summary>
    [Fact]
    public async Task Info_ExitCodes_AreTheSharedShellConvention()
    {
        var scene = WriteScene("level.scn");
        var other = Path.Combine(_directory, "notes.scn");
        await File.WriteAllTextAsync(other, "not a scene", TestContext.Current.CancellationToken);
        var container = Path.Combine(_directory, "pack.bsa");
        await File.WriteAllBytesAsync(container, [1, 2, 3, 4], TestContext.Current.CancellationToken);

        var failed = await InfoAsync(scene, Registry(new FakeSceneReader(FormatId, FakeSceneBehavior.Throw)));
        var ambiguous = await InfoAsync(scene,
            Registry(new FakeSceneReader(FormatId), new FakeSceneReader(FormatId + ".twin")));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var canceled = await InfoAsync(scene,
            Registry(new FakeSceneReader(FormatId, FakeSceneBehavior.Cancel, cancellation.Cancel)),
            token: cancellation.Token);
        var notAScene = await InfoAsync(other, Registry(new FakeSceneReader(FormatId)));
        var containerWithoutEntry = await InfoAsync(container, Registry(new FakeSceneReader(FormatId)));
        var entryOnAFile = await InfoAsync(scene, Registry(new FakeSceneReader(FormatId)), "L8.BS6");

        Assert.Equal(1, failed.Exit);
        Assert.Contains("corrupt", failed.Text, StringComparison.Ordinal);
        Assert.Equal(2, ambiguous.Exit);
        Assert.Equal(130, canceled.Exit);
        Assert.Equal(1, notAScene.Exit);
        Assert.Equal(SceneCommand.UsageExitCode, containerWithoutEntry.Exit);
        Assert.Contains(BethesdaSceneWorkflow.ContainerNeedsEntry, containerWithoutEntry.Error, StringComparison.Ordinal);
        Assert.Equal(SceneCommand.UsageExitCode, entryOnAFile.Exit);
        Assert.Contains(BethesdaSceneWorkflow.SelectionNeedsContainer, entryOnAFile.Error, StringComparison.Ordinal);
    }

    /// <summary>
    ///     <c>scene convert</c> exit codes: a recognized scene converts to a GLB (0); a throwing reader is 1 and writes
    ///     nothing; a reader that cancels mid-read is 130; a container without <c>--entry</c> or <c>--all</c> is a usage
    ///     error (2). Control: the same container WITH <c>--entry</c> passes the usage check and fails on its garbage
    ///     content instead (1), so the 2 is the missing selection's.
    /// </summary>
    [Fact]
    public async Task Convert_ExitCodes_AreTheSharedShellConvention()
    {
        var scene = WriteScene("level.scn");
        var container = Path.Combine(_directory, "pack.bsa");
        await File.WriteAllBytesAsync(container, [1, 2, 3, 4], TestContext.Current.CancellationToken);

        var converted = await ConvertAsync(scene, "ok", Registry(new FakeSceneReader(FormatId)));
        var failed = await ConvertAsync(scene, "failed", Registry(new FakeSceneReader(FormatId, FakeSceneBehavior.Throw)));
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var canceled = await ConvertAsync(scene, "canceled",
            Registry(new FakeSceneReader(FormatId, FakeSceneBehavior.Cancel, cancellation.Cancel)),
            token: cancellation.Token);
        var noSelection = await ConvertAsync(container, "pack", Registry(new FakeSceneReader(FormatId)));
        var withEntry = await ConvertAsync(container, "pack-entry", Registry(new FakeSceneReader(FormatId)),
            request => request with { Entry = "L8.BS6" });

        Assert.Equal(0, converted.Exit);
        Assert.True(File.Exists(Path.Combine(_directory, "ok", "level.glb")), converted.Text);
        Assert.Equal(1, failed.Exit);
        Assert.False(File.Exists(Path.Combine(_directory, "failed", "level.glb")));
        Assert.Equal(130, canceled.Exit);
        Assert.Equal(SceneCommand.UsageExitCode, noSelection.Exit);
        Assert.Contains(BethesdaSceneWorkflow.ContainerNeedsSelection, noSelection.Text, StringComparison.Ordinal);
        Assert.Equal(1, withEntry.Exit);
    }

    /// <summary>
    ///     The <c>--include</c> and <c>--layers</c> mapping onto Shared's <see cref="ModelLayerSelection" />: no include keeps
    ///     the <c>--layers</c> mode (an id list stays exact); an include is an explicit selection of the included kinds'
    ///     <c>scene.*</c> ids and then the default-on <c>scene.ceilings</c> (case-insensitive kinds, comma-separated or
    ///     repeated, an id list's own ids first and never repeated); an unknown or repeated kind, an empty item, the
    ///     default-on <c>ceilings</c> as an include, and an include beside <c>--layers all</c> are refused. Updated
    ///     2026-10-09 for the sixth conventional set: the expected ids gained <c>scene.ceilings</c>.
    /// </summary>
    [Fact]
    public void Include_MapsOntoTheSharedLayerSelection()
    {
        Assert.Equal(ModelLayerSelectionMode.Default, SceneLayerOptions.Create(null, null).Mode);
        Assert.Equal(ModelLayerSelectionMode.Default, SceneLayerOptions.Create("DEFAULT", []).Mode);
        Assert.Equal(ModelLayerSelectionMode.All, SceneLayerOptions.Create("all", null).Mode);
        var ids = SceneLayerOptions.Create("a, b", null);
        Assert.Equal(ModelLayerSelectionMode.Explicit, ids.Mode);
        Assert.Equal(["a", "b"], ids.Ids);

        var lights = SceneLayerOptions.Create(null, ["lights,MARKERS", "Terrain"]);
        Assert.Equal(ModelLayerSelectionMode.Explicit, lights.Mode);
        Assert.Equal(["scene.lights", "scene.markers", "scene.terrain", "scene.ceilings"], lights.Ids);
        var merged = SceneLayerOptions.Create("scene.lights,custom", ["lights", "editor"]);
        Assert.Equal(["scene.lights", "custom", "scene.editor", "scene.ceilings"], merged.Ids);
        var named = SceneLayerOptions.Create("scene.ceilings", ["markers"]);
        Assert.Equal(["scene.ceilings", "scene.markers"], named.Ids);
        Assert.Equal(["scene.lights"], SceneLayerOptions.Create("scene.lights", null).Ids);

        Assert.Throws<ArgumentException>(() => SceneLayerOptions.Create("all", ["lights"]));
        Assert.Throws<ArgumentException>(() => SceneLayerOptions.Create(null, ["lamps"]));
        Assert.Throws<ArgumentException>(() => SceneLayerOptions.Create(null, ["lights,lights"]));
        Assert.Throws<ArgumentException>(() => SceneLayerOptions.Create(null, ["lights,,markers"]));
        Assert.Throws<ArgumentException>(() => SceneLayerOptions.Create("a,a", null));
        Assert.False(SceneLayerOptions.TryCreate(null, ["Ceilings"], out _, out var ceilingsError));
        Assert.Contains("already drawn by default", ceilingsError, StringComparison.Ordinal);
        Assert.Equal(["scene.lights", "scene.markers", "scene.collision", "scene.editor", "scene.terrain", "scene.ceilings"],
            SceneLayerKinds.All.Select(SceneLayerKinds.LayerId));
    }

    /// <summary>
    ///     The ceilings reach the writer: a scene whose <c>ceiling</c> node is the one member of the default-on
    ///     <c>scene.ceilings</c> set draws it by default and keeps it under <c>--include lights</c> (the include mapping
    ///     appends <c>scene.ceilings</c>), while the exact id list <c>--layers scene.lights</c> leaves it out and
    ///     <c>--layers scene.lights,scene.ceilings</c> keeps it. Control: without the append the include would draw no
    ///     ceiling, exactly as the bare id list does.
    /// </summary>
    [Fact]
    public async Task Ceilings_AreDrawnByDefault_KeptByInclude_AndLeftOutByAnExactIdList()
    {
        var scene = WriteScene("level.scn");
        var readers = Registry(new FakeSceneReader(FormatId, withCeiling: true));

        var byDefault = await ConvertAsync(scene, "ceiling-default", readers);
        var included = await ConvertAsync(scene, "ceiling-include", readers,
            request => request with { Include = ["lights"] });
        var exact = await ConvertAsync(scene, "ceiling-exact", readers,
            request => request with { Layers = "scene.lights" });
        var named = await ConvertAsync(scene, "ceiling-named", readers,
            request => request with { Layers = "scene.lights,scene.ceilings" });

        Assert.All(new[] { byDefault, included, exact, named }, result => Assert.Equal(0, result.Exit));
        Assert.Equal(["body", "ceiling"], DrawnNodes(Path.Combine(_directory, "ceiling-default", "level.glb")));
        Assert.Equal(["body", "ceiling", "lightbulb"],
            DrawnNodes(Path.Combine(_directory, "ceiling-include", "level.glb")));
        Assert.Equal(["body", "lightbulb"], DrawnNodes(Path.Combine(_directory, "ceiling-exact", "level.glb")));
        Assert.Equal(["body", "ceiling", "lightbulb"], DrawnNodes(Path.Combine(_directory, "ceiling-named", "level.glb")));
    }

    /// <summary>
    ///     The mapping reaches the writer: by default the GLB's scene draws the unlayered <c>body</c> but not the
    ///     <c>lightbulb</c> in the default-off <c>scene.lights</c> set; <c>--include lights</c> draws both, as does the
    ///     explicit id <c>--layers scene.lights</c>. Control: <c>--include markers</c> (an empty set) leaves the lightbulb
    ///     out, so it is the lights kind that brought it in.
    /// </summary>
    [Fact]
    public async Task Include_ReachesTheGlbWriter()
    {
        var scene = WriteScene("level.scn");

        var byDefault = await ConvertAsync(scene, "default", Registry(new FakeSceneReader(FormatId)));
        var included = await ConvertAsync(scene, "lights", Registry(new FakeSceneReader(FormatId)),
            request => request with { Include = ["lights"] });
        var byId = await ConvertAsync(scene, "by-id", Registry(new FakeSceneReader(FormatId)),
            request => request with { Layers = "scene.lights" });
        var markers = await ConvertAsync(scene, "markers", Registry(new FakeSceneReader(FormatId)),
            request => request with { Include = ["markers"] });

        Assert.All(new[] { byDefault, included, byId, markers }, result => Assert.Equal(0, result.Exit));
        Assert.Equal(["body"], DrawnNodes(Path.Combine(_directory, "default", "level.glb")));
        Assert.Equal(["body", "lightbulb"], DrawnNodes(Path.Combine(_directory, "lights", "level.glb")));
        Assert.Equal(["body", "lightbulb"], DrawnNodes(Path.Combine(_directory, "by-id", "level.glb")));
        Assert.Equal(["body"], DrawnNodes(Path.Combine(_directory, "markers", "level.glb")));
    }

    /// <summary>
    ///     Parse errors anywhere inside <c>scene</c> exit 2: a missing argument, a format outside glb and blend, an unknown
    ///     or repeated include kind, an include beside <c>--layers all</c>, <c>--entry</c> beside <c>--all</c>, a Blender
    ///     option without <c>--format blend</c>. Controls: the well-formed commands parse without error and keep their own
    ///     code, a parse error in another command keeps 1, and the root routes <c>scene</c> to the command line.
    /// </summary>
    [Fact]
    public void UsageErrors_InsideScene_ExitTwo()
    {
        var root = new RootCommand();
        root.Subcommands.Add(SceneCommand.Create());
        var other = new Command("other");
        other.Arguments.Add(new Argument<string>("value"));
        root.Subcommands.Add(other);
        string[] convert = ["scene", "convert", "BS6.BSA", "out"];

        Assert.Empty(root.Parse(["scene", "info", "L8.BS6"]).Errors);
        Assert.Empty(root.Parse(["scene", "info", "BS6.BSA", "-e", "L8.BS6", "--json", "--data-root", "a"]).Errors);
        Assert.Empty(root.Parse([.. convert, "--all", "--include", "lights,markers", "--layers", "default"]).Errors);
        Assert.Empty(root.Parse([.. convert, "-e", "L8.BS6", "--include", "lights", "--include", "terrain"]).Errors);
        Assert.Empty(root.Parse([.. convert, "--all", "--format", "blend", "--blender-memory", "2"]).Errors);
        Assert.Equal(0, SceneCommand.MapUsageExitCode(root.Parse(["scene", "info", "L8.BS6"]), 0));

        string[][] refused =
        [
            ["scene", "info"],
            ["scene", "convert", "L8.BS6"],
            [.. convert, "--format", "png"],
            [.. convert, "--include", "lamps"],
            [.. convert, "--include", "ceilings"],
            [.. convert, "--include", "lights", "--include", "lights"],
            [.. convert, "--layers", "all", "--include", "lights"],
            [.. convert, "-e", "L8.BS6", "--all"],
            [.. convert, "--blender-memory", "2"]
        ];
        foreach (var args in refused)
        {
            var parse = root.Parse(args);
            Assert.True(parse.Errors.Count > 0, string.Join(' ', args) + " parsed without an error");
            Assert.Equal(SceneCommand.UsageExitCode, SceneCommand.MapUsageExitCode(parse, 1));
        }

        Assert.Contains(root.Parse([.. convert, "--layers", "all", "--include", "lights"]).Errors,
            e => string.Equals(e.Message, SceneLayerOptions.IncludeWithAllLayers, StringComparison.Ordinal));
        Assert.Contains(root.Parse([.. convert, "-e", "L8.BS6", "--all"]).Errors,
            e => string.Equals(e.Message, BethesdaSceneWorkflow.EntryExcludesAll, StringComparison.Ordinal));
        Assert.Equal(1, SceneCommand.MapUsageExitCode(root.Parse(["other"]), 1));
        Assert.True(Program.ShouldRunCli(["scene", "info", "L8.BS6"]));
        Assert.True(Program.ShouldRunCli(["--plain", "scene", "convert", "BS6.BSA", "out", "--all"]));
    }

    /// <summary>Both archive shell paths enforce the scene source bound before a permissive fake reader can accept it.</summary>
    [Fact]
    public async Task ArchiveInputs_UseBoundedSource_ForInfoAndConvert()
    {
        using var fixture = new ClassicContainerFixture();
        byte[] small = [.. FakeSceneReader.Magic, 0, 0, 0, 0];
        var large = new byte[Bs6SceneFormat.MaximumSourceBytes + 1];
        small.CopyTo(large, 0);
        var path = fixture.WriteNamedBsa(("SMALL.SCN", small, false), ("LARGE.SCN", large, false));
        var readers = Registry(new FakeSceneReader(FormatId));
        Assert.Equal(0, (await InfoAsync(path, readers, "SMALL.SCN")).Exit);
        Assert.Equal(1, (await InfoAsync(path, readers, "LARGE.SCN")).Exit);
        Assert.Equal(0, (await ConvertAsync(path, "archive-small", readers,
            request => request with { Entry = "SMALL.SCN" })).Exit);
        Assert.Equal(1, (await ConvertAsync(path, "archive-large", readers,
            request => request with { Entry = "LARGE.SCN" })).Exit);
        Assert.False(Directory.Exists(Path.Combine(_directory, "archive-large")) &&
            Directory.EnumerateFiles(Path.Combine(_directory, "archive-large"), "*.glb", SearchOption.AllDirectories).Any());
    }

    /// <summary>A gate whose every sample reports 64 GiB available, so admission never waits on the host.</summary>
    private static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }

    private static ModelSourceRegistry Registry(params IModelSourceReader[] readers)
    {
        return new ModelSourceRegistry(readers);
    }

    /// <summary>The names of the nodes the GLB's default scene reaches that draw a mesh, sorted.</summary>
    private static List<string> DrawnNodes(string glb)
    {
        var bytes = File.ReadAllBytes(glb);
        Assert.Equal("glTF"u8.ToArray(), bytes[..4]);
        var length = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(12));
        using var json = JsonDocument.Parse(bytes.AsMemory(20, length));
        var root = json.RootElement;
        var scene = root.TryGetProperty("scene", out var selected) ? selected.GetInt32() : 0;
        var nodes = root.GetProperty("nodes");
        var pending = new Stack<int>(root.GetProperty("scenes")[scene].GetProperty("nodes").EnumerateArray()
            .Select(static element => element.GetInt32()));
        var names = new List<string>();
        while (pending.TryPop(out var index))
        {
            var node = nodes[index];
            if (node.TryGetProperty("mesh", out _) && node.TryGetProperty("name", out var name))
            {
                names.Add(name.GetString()!);
            }

            if (node.TryGetProperty("children", out var children))
            {
                foreach (var child in children.EnumerateArray())
                {
                    pending.Push(child.GetInt32());
                }
            }
        }

        names.Sort(StringComparer.Ordinal);
        return names;
    }

    private string WriteScene(string name)
    {
        var path = Path.Combine(_directory, name);
        File.WriteAllBytes(path, [.. FakeSceneReader.Magic, 0, 0, 0, 0]);
        return path;
    }

    private static async Task<(int Exit, string Text, string Error)> InfoAsync(string input,
        ModelSourceRegistry readers, string? entry = null, CancellationToken? token = null)
    {
        var text = new StringWriter();
        var error = new StringWriter();
        var exit = await SceneCommand.ExecuteInfoAsync(input, entry, null, false, false, text, new MemoryStream(), error,
            token ?? TestContext.Current.CancellationToken, AmpleMemory(), readers: readers);
        return (exit, text + Environment.NewLine + error, error.ToString());
    }

    private async Task<(int Exit, string Text)> ConvertAsync(string input, string outputFolder,
        ModelSourceRegistry readers, Func<SceneConvertRequest, SceneConvertRequest>? configure = null,
        CancellationToken? token = null)
    {
        var request = new SceneConvertRequest(input, Path.Combine(_directory, outputFolder), "glb");
        request = configure?.Invoke(request) ?? request;
        var text = new StringWriter();
        var error = new StringWriter();
        var exit = await SceneCommand.ExecuteConvertAsync(request, text, error,
            token ?? TestContext.Current.CancellationToken, AmpleMemory(), readers: readers);
        return (exit, text + Environment.NewLine + error);
    }
}
