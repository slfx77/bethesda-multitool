using System.CommandLine;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Mesh;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Modeling.Census;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Mesh;

/// <summary>
///     <c>mesh census</c> (plan section 1) on synthetic inputs in a private temporary directory: the registration, the
///     text summary and the JSON document, the exit codes (0 for a directory whose non-model neighbor is a row, 1 for an
///     explicitly named non-model or an <c>--entry</c> that names nothing, 2 for the archive usage rules, 130 on
///     cancellation) and <c>--output</c> publication (refuses an existing file, replaces it on request, publishes nothing
///     when canceled). A synthetic BSA written by the production writer carries a NIF and a non-model entry. The memory
///     gate is injected with an ample sample, as the sibling command tests inject it, so no result depends on the host.
/// </summary>
/// <remarks>
///     Controls: every usage case has a valid twin that does not exit 2, and the published file's content is checked, so
///     a command that skipped the census and wrote an empty document would fail.
/// </remarks>
public sealed class MeshCensusCommandTests : IDisposable
{
    private const string NifEntry = @"meshes\clutter\quad.nif";
    private const string TextEntry = @"meshes\clutter\readme.txt";

    private static readonly float[] QuadVertices = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f, 1f, 1f, 0.5f];
    private static readonly float[] QuadNormals = [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f];
    private static readonly ushort[] QuadTriangles = [0, 1, 2, 1, 3, 2];

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-mesh-census-cli-").FullName;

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

    [Fact]
    public void TheVerb_IsRegistered_AndAMissingInputIsAUsageError()
    {
        var root = new RootCommand();
        root.Subcommands.Add(MeshCommand.Create());

        Assert.Contains(MeshCommand.Create().Subcommands, static command => command.Name == "census");
        Assert.Empty(root.Parse(["mesh", "census", "a.nif", "--all", "--json"]).Errors);
        Assert.Empty(root.Parse(["mesh", "census", "a.bsa", "-e", "x.nif", "-e", "y.nif", "-o", "c.json"]).Errors);
        Assert.Equal(2, MeshCommand.MapUsageExitCode(root.Parse(["mesh", "census"]), 1));
        Assert.Equal(2, MeshCommand.MapUsageExitCode(root.Parse(["mesh", "census", "a.nif", "--platform", "pc"]), 1));
    }

    [Fact]
    public async Task ADirectory_WithANonModelNeighbor_ExitsZero_AndTheSummaryNamesTheKey()
    {
        var folder = Folder();

        var run = await RunAsync([folder], MeshCensusOptions.Default);

        Assert.Equal(0, run.Exit);
        Assert.Equal(string.Empty, run.Error);
        Assert.Contains("census  " + folder + ": 2 entries, 1 read, 0 declined, 1 not models", run.Text,
            StringComparison.Ordinal);
        Assert.Contains("key     20.2.0.7/uv11/bs34/LE  reader bmt.nif  files 1", run.Text, StringComparison.Ordinal);
        Assert.Contains("totals  files 2  keys 1  cover files 1", run.Text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Json_WritesOneDocument_WithEveryRow()
    {
        var folder = Folder();

        var run = await RunAsync([folder], MeshCensusOptions.Default, json: true);

        Assert.Equal(0, run.Exit);
        Assert.Equal(string.Empty, run.Text);
        using var json = JsonDocument.Parse(run.Json);
        Assert.Equal(MeshCensusDocument.Schema, json.RootElement.GetProperty("schema").GetString());
        var verdicts = json.RootElement.GetProperty("files").EnumerateArray()
            .Select(static file => file.GetProperty("verdict").GetString()).Order(StringComparer.Ordinal).ToArray();
        Assert.Equal(["NotAModel", "Supported"], verdicts);
    }

    [Fact]
    public async Task AnExplicitNonModel_ExitsOne_AndItsDirectoryTwinExitsZero()
    {
        var folder = Folder();

        var named = await RunAsync([Path.Combine(folder, "notes.txt")], MeshCensusOptions.Default, json: true);
        var twin = await RunAsync([folder], MeshCensusOptions.Default);

        Assert.Equal(1, named.Exit);
        using var json = JsonDocument.Parse(named.Json);
        var row = Assert.Single(json.RootElement.GetProperty("files").EnumerateArray().ToList());
        Assert.Equal("NotAModel", row.GetProperty("verdict").GetString());
        Assert.True(row.GetProperty("explicitlyNamed").GetBoolean());
        Assert.Equal(0, twin.Exit);
    }

    [Fact]
    public async Task TheArchiveUsageRules_ExitTwo_AndTheirValidTwinsDoNot()
    {
        var archive = Archive();
        var other = Path.Combine(_directory, "other.bsa");
        File.Copy(archive, other);
        var loose = Path.Combine(Folder(), "quad.nif");

        var noSelection = await RunAsync([archive], MeshCensusOptions.Default);
        var entryWithTwoArchives = await RunAsync([archive, other], Entries(NifEntry));
        var entryAndAll = await RunAsync([archive], Entries(NifEntry) with { All = true });
        var entryWithoutArchive = await RunAsync([loose], Entries(NifEntry));

        Assert.Equal(2, noSelection.Exit);
        Assert.Contains("--entry", noSelection.Error, StringComparison.Ordinal);
        Assert.Equal(2, entryWithTwoArchives.Exit);
        Assert.Equal(2, entryAndAll.Exit);
        Assert.Equal(2, entryWithoutArchive.Exit);

        Assert.Equal(0, (await RunAsync([archive], MeshCensusOptions.Default with { All = true })).Exit);
        Assert.Equal(0, (await RunAsync([archive, other], MeshCensusOptions.Default with { All = true })).Exit);
        Assert.Equal(0, (await RunAsync([archive], Entries(NifEntry))).Exit);
        Assert.Equal(0, (await RunAsync([loose], MeshCensusOptions.Default)).Exit);
    }

    [Fact]
    public async Task AnArchive_WithAll_CensusesEveryEntry_AndAnEntryReadsOnlyThatOne()
    {
        var archive = Archive();

        var all = await RunAsync([archive], MeshCensusOptions.Default with { All = true }, json: true);
        var one = await RunAsync([archive], Entries(NifEntry.Replace('\\', '/').ToUpperInvariant()), json: true);

        Assert.Equal(0, all.Exit);
        using (var json = JsonDocument.Parse(all.Json))
        {
            var files = json.RootElement.GetProperty("files").EnumerateArray().ToList();
            Assert.Equal(2, files.Count);
            Assert.Equal("archive", json.RootElement.GetProperty("inputs")[0].GetProperty("kind").GetString());
            var nif = Assert.Single(files, static f => f.GetProperty("verdict").GetString() == "Supported");
            Assert.False(nif.GetProperty("explicitlyNamed").GetBoolean());
            Assert.Equal("20.2.0.7/uv11/bs34/LE", nif.GetProperty("key").GetString());
        }

        Assert.Equal(0, one.Exit);
        using (var json = JsonDocument.Parse(one.Json))
        {
            var file = Assert.Single(json.RootElement.GetProperty("files").EnumerateArray().ToList());
            Assert.Equal("Supported", file.GetProperty("verdict").GetString());
            Assert.True(file.GetProperty("explicitlyNamed").GetBoolean());
        }
    }

    [Fact]
    public async Task AnEntryThatNamesNothing_OrANonModelEntry_ExitsOne()
    {
        var archive = Archive();
        const string missing = @"meshes\clutter\missing.nif";

        var absent = await RunAsync([archive], Entries(missing), json: true);
        var notModel = await RunAsync([archive], Entries(TextEntry));

        Assert.Equal(1, absent.Exit);
        using (var json = JsonDocument.Parse(absent.Json))
        {
            var input = json.RootElement.GetProperty("inputs")[0];
            Assert.Equal(0, input.GetProperty("items").GetInt32());
            Assert.Equal(missing, Assert.Single(input.GetProperty("missingEntries").EnumerateArray().ToList())
                .GetString());
        }

        Assert.Equal(1, notModel.Exit);
    }

    [Fact]
    public async Task Output_RefusesAnExistingFile_ReplacesItOnRequest_AndRefusesTheInput()
    {
        var folder = Folder();
        var output = Path.Combine(_directory, "census.json");
        await File.WriteAllTextAsync(output, "keep", TestContext.Current.CancellationToken);

        var refused = await RunAsync([folder], MeshCensusOptions.Default, outputPath: output);
        var kept = await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken);
        var replaced = await RunAsync([folder], MeshCensusOptions.Default, outputPath: output, overwrite: true);
        var input = Path.Combine(folder, "quad.nif");
        var aliased = await RunAsync([input], MeshCensusOptions.Default, outputPath: input, overwrite: true);

        Assert.Equal(1, refused.Exit);
        Assert.Contains("--overwrite", refused.Error, StringComparison.Ordinal);
        Assert.Equal("keep", kept);
        Assert.Equal(0, replaced.Exit);
        Assert.Contains("key     20.2.0.7/uv11/bs34/LE", replaced.Text, StringComparison.Ordinal);
        using (var json = JsonDocument.Parse(await File.ReadAllBytesAsync(output, TestContext.Current.CancellationToken)))
        {
            Assert.Equal(MeshCensusDocument.Schema, json.RootElement.GetProperty("schema").GetString());
            Assert.Equal(2, json.RootElement.GetProperty("files").GetArrayLength());
        }

        Assert.Equal(1, aliased.Exit);
        Assert.True(new FileInfo(input).Length > 4, "The input must not be replaced by the census document.");
    }

    [Fact]
    public async Task ACanceledCensus_ExitsOneThirty_AndPublishesNothing()
    {
        var folder = Folder();
        var output = Path.Combine(_directory, "canceled.json");
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        var run = await RunAsync([folder], MeshCensusOptions.Default, outputPath: output, token: canceled.Token);

        Assert.Equal(130, run.Exit);
        Assert.False(File.Exists(output));
    }

    /// <summary>Options naming one archive entry.</summary>
    private static MeshCensusOptions Entries(string entry)
    {
        return MeshCensusOptions.Default with { Entries = [entry] };
    }

    /// <summary>A folder holding a quad NIF and a non-model text file.</summary>
    private string Folder()
    {
        var folder = Path.Combine(_directory, "loose");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "quad.nif"), Quad());
        File.WriteAllText(Path.Combine(folder, "notes.txt"), "not a model");
        return folder;
    }

    /// <summary>A synthetic uncompressed BSA holding the quad NIF and a non-model text entry.</summary>
    private string Archive()
    {
        var path = Path.Combine(_directory, "census.bsa");
        using var writer = new BsaWriter(false);
        writer.AddFile(NifEntry, Quad());
        writer.AddFile(TextEntry, "not a model"u8.ToArray());
        writer.Write(path);
        return path;
    }

    /// <summary>0 NiNode "Root" [1], 1 NiTriShape "Shape", 2 NiTriShapeData with the quad's positions and normals.</summary>
    private static byte[] Quad()
    {
        return NifModelTestSupport.SingleTriShape(
            new NifTestGeometryStreams { Vertices = QuadVertices, Normals = QuadNormals }, QuadTriangles);
    }

    /// <summary>Runs the command with the ample memory gate and captures every output.</summary>
    private static async Task<(int Exit, string Text, byte[] Json, string Error)> RunAsync(string[] inputs,
        MeshCensusOptions options, bool json = false, string? outputPath = null, bool overwrite = false,
        CancellationToken? token = null)
    {
        var text = new StringWriter();
        var jsonOutput = new MemoryStream();
        var error = new StringWriter();
        var exit = await MeshCensusCommand.ExecuteAsync(inputs, options, json, outputPath, overwrite, text, jsonOutput,
            error, token ?? TestContext.Current.CancellationToken,
            new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024)));
        return (exit, text.ToString(), jsonOutput.ToArray(), error.ToString());
    }
}
