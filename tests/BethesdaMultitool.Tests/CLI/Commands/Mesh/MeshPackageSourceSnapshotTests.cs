using System.CommandLine;
using System.IO.Compression;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Mesh;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Mesh;

/// <summary>Same-read source sidecars use the actual package action and independent literal source geometry.</summary>
public sealed class MeshPackageSourceSnapshotTests : IDisposable
{
    /// <summary>
    ///     The fixture texture's HICL, a non-trivial pattern: since 2026-10-08 the PNG's PLTE is this HICL's display
    ///     palette (each word shifted right one bit, read x555, bit-replicated), not the CMAP's.
    /// </summary>
    private static readonly byte[] HighColor =
        Enumerable.Range(0, 256).Select(static value => (byte)((value * 37) & 0xFE)).ToArray();

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-package-source-").FullName;
    private readonly ClassicContainerFixture _archives = new();

    /// <summary>The actual parser/action publishes exact source bytes with one package read for loose and archive inputs.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ActionPublishesOriginalSnapshotAlongsidePackage(bool archive)
    {
        var input = WriteModel();
        string? entry = null;
        if (archive)
        {
            input = _archives.WriteNamedBsa(("MODEL.NIF", Fixture(), false));
            entry = "MODEL.NIF";
        }
        var zip = Path.Combine(_directory, "result.zip");
        var snapshot = Path.Combine(_directory, "original.json");
        var call = await InvokeAsync(input, zip, snapshot, entry: entry);

        Assert.Equal(0, call.Exit);
        Assert.Equal(string.Empty, call.Error);
        Assert.Contains("Converted", call.Output, StringComparison.Ordinal);
        var bytes = await File.ReadAllBytesAsync(snapshot, TestContext.Current.CancellationToken);
        AssertOriginal(bytes, 0.5f, entry ?? "model.nif");
        Assert.Equal(bytes, await ReadPackageOriginalAsync(zip));
        AssertNoStages();
    }

    /// <summary>Decoded companion pixels and fresh owner GUIDs discriminate the same-read capture from a reopened dump.</summary>
    [Fact]
    public async Task ActionCapturesConversionPixelsAndUnchangedCompanionIdentity()
    {
        var mesh = new XnGineTestMeshBuilder("v2.7", 10) { Radius = 362, WritePlaneData = true };
        mesh.AddPoint(0, 0, 0); mesh.AddPoint(256, 0, 0); mesh.AddPoint(256, 0, 256); mesh.AddPoint(0, 0, 256);
        mesh.AddPlane(XnGineTestTextureBuilder.BattlespireKey("wall35"),
            [(0, 0, 0), (1, 1024, 0), (2, 1024, 1024), (3, 0, 1024)], normal: (0, 256, 0),
            planeData: Enumerable.Range(0, 24).Select(static value => (byte)value).ToArray());
        var model = Path.Combine(_directory, "model.3D");
        await File.WriteAllBytesAsync(model, mesh.Build(), TestContext.Current.CancellationToken);
        var palette = Enumerable.Range(0, 768).Select(static value => (byte)(value % 64)).ToArray();
        var original = XnGineTestTextureBuilder.Bsi(false,
            new XnGineTestTextureBuilder.BsiImage(2, 2, [[0, 1, 2, 3]], palette, HighColor, null));
        File.Copy(_archives.WriteNamedBsa(("WALL35.BSI", original, false)), Path.Combine(_directory, "BSI.BSA"));
        var zip = Path.Combine(_directory, "result.zip");
        var snapshot = Path.Combine(_directory, "original.json");
        var call = await InvokeAsync(model, zip, snapshot, game: "battlespire", dataRoot: _directory);
        Assert.Equal(0, call.Exit);
        var bytes = await File.ReadAllBytesAsync(snapshot, TestContext.Current.CancellationToken);
        Assert.Equal(bytes, await ReadPackageOriginalAsync(zip));
        using var json = JsonDocument.Parse(bytes);
        var image = Assert.Single(json.RootElement.GetProperty("document").GetProperty("images").EnumerateArray());
        var source = image.GetProperty("source");
        Assert.Equal(original, source.GetProperty("original").GetProperty("content").GetBytesFromBase64());
        var png = source.GetProperty("standardPayload").GetProperty("payload").GetProperty("content").GetBytesFromBase64();
        Assert.Equal(new byte[] { 0, 1, 2, 3 }, XnGineTextureTestSupport.Indices(png));
        Assert.Equal(XnGineTextureTestSupport.HiclRgb(HighColor), XnGineTextureTestSupport.Plte(png));
        var reference = source.GetProperty("location").GetProperty("assetReference");
        Assert.Equal("0/bsi/WALL35.BSI", reference.GetProperty("path").GetString());
        Assert.Equal("1", reference.GetProperty("occurrenceId").GetString());
        var owner = reference.GetProperty("sourceId").GetString();
        Assert.StartsWith("bmt-classic-companions-", owner, StringComparison.Ordinal);
        using var reopened = new MemoryStream();
        using var error = new StringWriter();
        Assert.Equal(0, await MeshDebugCommands.ExecuteDumpAsync(model, null, "battlespire", false, reopened, error,
            TestContext.Current.CancellationToken, OnceMemory(static () => { }), [_directory], purpose: ModelReadPurpose.Conversion));
        using var second = JsonDocument.Parse(reopened.ToArray());
        var secondReference = second.RootElement.GetProperty("document").GetProperty("images")[0].GetProperty("source")
            .GetProperty("location").GetProperty("assetReference");
        Assert.NotEqual(owner, secondReference.GetProperty("sourceId").GetString());
        Assert.Equal(reference.GetProperty("path").GetString(), secondReference.GetProperty("path").GetString());
        AssertNoStages();
    }

    /// <summary>The optional CLI grammar does not alter the original zero-argument command factory or other options.</summary>
    [Fact]
    public void GrammarRejectsMissingExtraAndRepeatedSnapshotValues()
    {
        var root = new RootCommand();
        var mesh = new Command("mesh");
        mesh.Subcommands.Add(MeshDebugCommands.CreatePackage());
        root.Subcommands.Add(mesh);
        Assert.Empty(root.Parse(["mesh", "package", "a.nif", "a.zip"]).Errors);
        string[][] invalid = [["--source-snapshot"], ["--source-snapshot", "--overwrite"],
            ["--source-snapshot", "a.json", "extra"], ["--source-snapshot", "a.json", "--source-snapshot", "b.json"]];
        foreach (var tail in invalid)
        {
            var parsed = root.Parse(["mesh", "package", "a.nif", "a.zip", .. tail]);
            Assert.NotEmpty(parsed.Errors);
            Assert.Equal(2, MeshCommand.MapUsageExitCode(parsed, 1));
        }
    }

    /// <summary>The thin request forwards an exact borrowed identity, options and sink; native Metadata remains independent.</summary>
    [Fact]
    public async Task RequestKeepsIdentityAndExistingMemoryAllowance()
    {
        await using var source = new InMemoryAssetSource("original-owner-guid");
        var item = ModelInputItem.ContainerEntry(new ModelSourceItem(source, source.Add("meshes/model.nif", [1, 2, 3])),
            Path.Combine(_directory, "models.bsa"));
        using var snapshot = new MemoryStream();
        ModelCompanionResolver resolver = (_, _, _) => ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([]);
        var request = BethesdaModelWorkflow.CreatePackageRequest(item, Path.Combine(_directory, "a.zip"),
            new ModelConvertOptions("blend", scale: 3), "fnv", resolver, sourceSnapshotOutput: snapshot);
        Assert.Same(item, request.Input);
        Assert.Same(resolver, request.CompanionResolver);
        Assert.Same(snapshot, request.SourceSnapshotOutput);
        Assert.Equal(ModelNativeDetail.Metadata, request.NativeDetail);
        Assert.Equal("fnv", request.AppOptions[BethesdaModelRegistration.GameOption]);
        Assert.Equal((256L + 512) * 1024 * 1024, request.EstimateMemory(item).CompanionBytes);
        Assert.Equal(0, snapshot.Length);
        var ordinary = BethesdaModelWorkflow.CreatePackageRequest(item, Path.Combine(_directory, "b.zip"),
            new ModelConvertOptions("blend"), "fnv");
        Assert.Null(ordinary.SourceSnapshotOutput);
    }

    /// <summary>All identifiable collisions are rejected before memory/read/staging and preserve existing source bytes.</summary>
    [Theory]
    [InlineData("snapshot-input")]
    [InlineData("snapshot-package")]
    [InlineData("package-input")]
    [InlineData("snapshot-directory")]
    [InlineData("package-directory")]
    [InlineData("snapshot-skeleton")]
    [InlineData("package-skeleton")]
    public async Task ActionRefusesAliasesAndDirectoriesBeforeOpeningOutputs(string collision)
    {
        var input = WriteModel(collision == "package-input" ? "source.zip" : "model.nif");
        var original = await File.ReadAllBytesAsync(input, TestContext.Current.CancellationToken);
        var zip = collision == "package-input" ? input : Path.Combine(_directory, "result.zip");
        var snapshot = Path.Combine(_directory, "original.json");
        string? skeleton = null;
        switch (collision)
        {
            case "snapshot-input": snapshot = Path.Combine(_directory, ".", Path.GetFileName(input)); break;
            case "snapshot-package": snapshot = Path.Combine(_directory, "unused", "..", "result.zip"); break;
            case "snapshot-directory": Directory.CreateDirectory(snapshot); break;
            case "package-directory": Directory.CreateDirectory(zip); break;
            case "snapshot-skeleton":
                skeleton = snapshot = Path.Combine(_directory, "skeleton.nif");
                await File.WriteAllBytesAsync(skeleton, Fixture(), TestContext.Current.CancellationToken);
                break;
            case "package-skeleton":
                skeleton = zip;
                await File.WriteAllBytesAsync(skeleton, Fixture(), TestContext.Current.CancellationToken);
                break;
        }
        var before = Directory.GetFileSystemEntries(_directory).Order(StringComparer.Ordinal).ToArray();
        var call = await InvokeAsync(input, zip, snapshot, overwrite: true, skeleton: skeleton,
            memory: new ModelMemoryGate(() => throw new InvalidOperationException("No memory observation before alias refusal.")));
        Assert.Equal(1, call.Exit);
        Assert.True(call.Error.Contains("distinct paths", StringComparison.Ordinal) ||
                    call.Error.Contains("directories", StringComparison.Ordinal) ||
                    call.Error.Contains("skeleton companion", StringComparison.Ordinal), call.Error);
        Assert.Equal(original, await File.ReadAllBytesAsync(input, TestContext.Current.CancellationToken));
        if (skeleton is not null)
        {
            Assert.Equal(Fixture(), await File.ReadAllBytesAsync(skeleton, TestContext.Current.CancellationToken));
        }
        Assert.Equal(before, Directory.GetFileSystemEntries(_directory).Order(StringComparer.Ordinal).ToArray());
    }

    /// <summary>An existing sidecar without overwrite prevents package work, even when the package destination is absent.</summary>
    [Fact]
    public async Task ExistingSidecarIsProtectedBeforeRead()
    {
        var input = WriteModel();
        var zip = Path.Combine(_directory, "result.zip");
        var snapshot = Path.Combine(_directory, "original.json");
        await File.WriteAllTextAsync(snapshot, "old-sidecar", TestContext.Current.CancellationToken);
        var call = await InvokeAsync(input, zip, snapshot,
            memory: new ModelMemoryGate(() => throw new InvalidOperationException("Existing sidecar must refuse before admission.")));
        Assert.Equal(1, call.Exit);
        Assert.Contains("already exists", call.Error, StringComparison.Ordinal);
        Assert.Equal("old-sidecar", await File.ReadAllTextAsync(snapshot, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(zip));
        AssertNoStages();
    }

    /// <summary>A failure before a package result is assigned still reports an incomplete pair and preserves the old ZIP.</summary>
    [Fact]
    public async Task StageOpenFailureReportsIncompletePairWithoutChangingPackage()
    {
        var input = WriteModel();
        var zip = Path.Combine(_directory, "result.zip");
        Assert.Equal(0, (await InvokeAsync(input, zip, null)).Exit);
        var original = await File.ReadAllBytesAsync(zip, TestContext.Current.CancellationToken);
        var blocker = Path.Combine(_directory, "parent-is-file");
        await File.WriteAllTextAsync(blocker, "original-blocker", TestContext.Current.CancellationToken);
        var call = await InvokeAsync(input, zip, Path.Combine(blocker, "original.json"), overwrite: true,
            memory: new ModelMemoryGate(() => throw new InvalidOperationException("Stage open must fail before package admission.")));
        Assert.Equal(1, call.Exit);
        Assert.Contains("Source snapshot pair incomplete: staging, packaging or source retirement failed", call.Error, StringComparison.Ordinal);
        Assert.Equal(original, await File.ReadAllBytesAsync(zip, TestContext.Current.CancellationToken));
        Assert.Equal("original-blocker", await File.ReadAllTextAsync(blocker, TestContext.Current.CancellationToken));
        AssertNoStages();
    }

    /// <summary>Package-only calls keep their published/skip behavior and do not silently create a sidecar.</summary>
    [Fact]
    public async Task NullOptionPreservesPackageOnlySuccessAndSkip()
    {
        var input = WriteModel();
        var zip = Path.Combine(_directory, "result.zip");
        Assert.Equal(0, (await InvokeAsync(input, zip, null)).Exit);
        var first = await File.ReadAllBytesAsync(zip, TestContext.Current.CancellationToken);
        var skipped = await InvokeAsync(input, zip, null);
        Assert.Equal(0, skipped.Exit);
        Assert.Contains("Skipped", skipped.Output, StringComparison.Ordinal);
        Assert.Equal(first, await File.ReadAllBytesAsync(zip, TestContext.Current.CancellationToken));
        Assert.Equal(2, Directory.GetFiles(_directory).Length);
    }

    /// <summary>A failed full package request cannot overwrite either existing public artifact.</summary>
    [Fact]
    public async Task InvalidInputPreservesOldSidecarAndPackage()
    {
        var input = Path.Combine(_directory, "broken.nif");
        await File.WriteAllBytesAsync(input, [1, 2, 3], TestContext.Current.CancellationToken);
        var zip = Path.Combine(_directory, "result.zip");
        var snapshot = Path.Combine(_directory, "original.json");
        await File.WriteAllTextAsync(zip, "old-package", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(snapshot, "old-sidecar", TestContext.Current.CancellationToken);
        var call = await InvokeAsync(input, zip, snapshot, overwrite: true);
        Assert.Equal(1, call.Exit);
        Assert.Contains("pair incomplete", call.Error, StringComparison.Ordinal);
        Assert.Equal("old-package", await File.ReadAllTextAsync(zip, TestContext.Current.CancellationToken));
        Assert.Equal("old-sidecar", await File.ReadAllTextAsync(snapshot, TestContext.Current.CancellationToken));
        AssertNoStages();
    }

    /// <summary>Actual command cancellation during admission preserves the prior pair and reports a canceled incomplete pair.</summary>
    [Fact]
    public async Task ActionCancellationPreservesPriorPair()
    {
        var input = WriteModel();
        var zip = Path.Combine(_directory, "result.zip");
        var snapshot = Path.Combine(_directory, "original.json");
        await File.WriteAllTextAsync(zip, "old-package", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(snapshot, "old-sidecar", TestContext.Current.CancellationToken);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var memory = new ModelMemoryGate(() =>
        {
            cancellation.Cancel();
            return new ModelMemorySample(64L * 1024 * 1024 * 1024);
        });
        var call = await InvokeAsync(input, zip, snapshot, overwrite: true, memory: memory, token: cancellation.Token);
        Assert.Equal(130, call.Exit);
        Assert.Contains("pair incomplete", call.Error, StringComparison.Ordinal);
        Assert.Equal("old-package", await File.ReadAllTextAsync(zip, TestContext.Current.CancellationToken));
        Assert.Equal("old-sidecar", await File.ReadAllTextAsync(snapshot, TestContext.Current.CancellationToken));
        AssertNoStages();
    }

    /// <summary>A package that appears during admission is a failed requested pair, even though ordinary package skips exit zero.</summary>
    [Fact]
    public async Task PackageRaceDoesNotPublishOrReplaceSidecar()
    {
        var input = WriteModel();
        var zip = Path.Combine(_directory, "result.zip");
        var snapshot = Path.Combine(_directory, "original.json");
        var call = await InvokeAsync(input, zip, snapshot, memory: OnceMemory(() =>
        {
            File.WriteAllText(zip, "competing-package");
            File.WriteAllText(snapshot, "competing-sidecar");
        }));
        Assert.Equal(1, call.Exit);
        Assert.Contains("Skipped:", call.Error, StringComparison.Ordinal);
        Assert.Contains("pair incomplete", call.Error, StringComparison.Ordinal);
        Assert.Equal("competing-package", await File.ReadAllTextAsync(zip, TestContext.Current.CancellationToken));
        Assert.Equal("competing-sidecar", await File.ReadAllTextAsync(snapshot, TestContext.Current.CancellationToken));
        AssertNoStages();
    }

    /// <summary>A sidecar publication race retains the complete ZIP, preserves the competing path and fails the command.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SidecarMoveFailureKeepsValidPackage(bool directory)
    {
        var input = WriteModel();
        var zip = Path.Combine(_directory, "result.zip");
        var snapshot = Path.Combine(_directory, "original.json");
        var call = await InvokeAsync(input, zip, snapshot, memory: OnceMemory(() =>
        {
            if (directory) { Directory.CreateDirectory(snapshot); }
            else { File.WriteAllText(snapshot, "competing-sidecar"); }
        }));
        Assert.Equal(1, call.Exit);
        Assert.Contains("pair incomplete after package publication", call.Error, StringComparison.Ordinal);
        AssertOriginal(await ReadPackageOriginalAsync(zip), 0.5f, "model.nif");
        if (directory) { Assert.True(Directory.Exists(snapshot)); }
        else { Assert.Equal("competing-sidecar", await File.ReadAllTextAsync(snapshot, TestContext.Current.CancellationToken)); }
        AssertNoStages();
    }

    /// <summary>Same-count changed source values replace the old pair only after a new successful package.</summary>
    [Fact]
    public async Task OverwritePublishesNewLiteralSourceValues()
    {
        var input = WriteModel();
        var zip = Path.Combine(_directory, "result.zip");
        var snapshot = Path.Combine(_directory, "original.json");
        Assert.Equal(0, (await InvokeAsync(input, zip, snapshot)).Exit);
        var before = await File.ReadAllBytesAsync(snapshot, TestContext.Current.CancellationToken);
        AssertOriginal(before, 0.5f, "model.nif");
        await File.WriteAllBytesAsync(input, Fixture(0.25f), TestContext.Current.CancellationToken);
        Assert.Equal(0, (await InvokeAsync(input, zip, snapshot, overwrite: true)).Exit);
        var after = await File.ReadAllBytesAsync(snapshot, TestContext.Current.CancellationToken);
        AssertOriginal(after, 0.25f, "model.nif");
        Assert.NotEqual(before, after);
        Assert.Equal(after, await ReadPackageOriginalAsync(zip));
        AssertNoStages();
    }

    private async Task<(int Exit, string Output, string Error)> InvokeAsync(string input, string zip, string? snapshot,
        bool overwrite = false, string? entry = null, string? skeleton = null, ModelMemoryGate? memory = null,
        CancellationToken? token = null, string game = "fnv", string? dataRoot = null)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        var root = new RootCommand();
        var mesh = new Command("mesh");
        mesh.Subcommands.Add(MeshDebugCommands.CreatePackage(memory ?? OnceMemory(static () => { }), output, error));
        root.Subcommands.Add(mesh);
        List<string> arguments = ["mesh", "package", input, zip, "--game", game, "--scale", "3"];
        if (snapshot is not null) { arguments.AddRange(["--source-snapshot", snapshot]); }
        if (overwrite) { arguments.Add("--overwrite"); }
        if (entry is not null) { arguments.AddRange(["--entry", entry]); }
        if (skeleton is not null) { arguments.AddRange(["--skeleton", skeleton]); }
        if (dataRoot is not null) { arguments.AddRange(["--data-root", dataRoot]); }
        var parsed = root.Parse(arguments.ToArray());
        Assert.Empty(parsed.Errors);
        var exit = await parsed.InvokeAsync(new InvocationConfiguration
        {
            Output = output, Error = error, EnableDefaultExceptionHandler = false
        }, token ?? TestContext.Current.CancellationToken);
        return (exit, output.ToString(), error.ToString());
    }

    private string WriteModel(string name = "model.nif")
    {
        var path = Path.Combine(_directory, name);
        File.WriteAllBytes(path, Fixture());
        return path;
    }

    private static byte[] Fixture(float z = 0.5f) => NifModelTestSupport.SingleTriShape(new NifTestGeometryStreams
    {
        Vertices = [0, 0, 0, 1, 0, 0, 0, 1, 0, 1, 1, z],
        Normals = [0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1]
    }, [0, 1, 2, 1, 3, 2]);

    private static void AssertOriginal(byte[] bytes, float z, string sourceName)
    {
        using var json = JsonDocument.Parse(bytes);
        Assert.Equal(1, json.RootElement.GetProperty("schemaVersion").GetInt32());
        var document = json.RootElement.GetProperty("document");
        Assert.Equal("bmt.nif", document.GetProperty("sourceFormat").GetString());
        Assert.Contains(sourceName, document.GetProperty("sourceIdentity").GetString(), StringComparison.Ordinal);
        var mesh = Assert.Single(document.GetProperty("meshes").EnumerateArray());
        var primitive = Assert.Single(mesh.GetProperty("primitives").EnumerateArray());
        var vertices = primitive.GetProperty("vertices");
        Assert.Equal(4, vertices.GetArrayLength());
        Assert.Equal(new float[] { 1, 1, z }, vertices[3].GetProperty("position").EnumerateArray().Select(v => v.GetSingle()).ToArray());
        Assert.Equal(new[] { 0, 1, 2, 1, 3, 2 }, primitive.GetProperty("indices").EnumerateArray().Select(v => v.GetInt32()).ToArray());
        var native = document.GetProperty("nativeStates").EnumerateArray().ToArray();
        Assert.NotEmpty(native);
        Assert.All(native, row => Assert.False(row.GetProperty("hasRawContent").GetBoolean()));
    }

    private static async Task<byte[]> ReadPackageOriginalAsync(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        var entry = archive.GetEntry("source/model-document.json");
        Assert.NotNull(entry);
        await using var input = entry.Open();
        using var output = new MemoryStream();
        await input.CopyToAsync(output, TestContext.Current.CancellationToken);
        return output.ToArray();
    }

    private static ModelMemoryGate OnceMemory(Action action)
    {
        var called = 0;
        return new ModelMemoryGate(() =>
        {
            if (Interlocked.Exchange(ref called, 1) == 0) { action(); }
            return new ModelMemorySample(64L * 1024 * 1024 * 1024);
        });
    }

    private void AssertNoStages() => Assert.Empty(Directory.GetFiles(_directory, "*.tmp"));

    /// <inheritdoc />
    public void Dispose()
    {
        _archives.Dispose();
        Directory.Delete(_directory, recursive: true);
    }
}
