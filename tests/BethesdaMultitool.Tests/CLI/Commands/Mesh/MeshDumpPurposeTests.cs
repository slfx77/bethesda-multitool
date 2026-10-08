using System.CommandLine;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Mesh;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Mesh;

/// <summary>Purpose selection reaches the ordinary admitted dump operation independently of native retention.</summary>
public sealed class MeshDumpPurposeTests : IDisposable
{
    private const long MiB = 1024L * 1024;

    /// <summary>
    ///     The fixture texture's HICL, a non-trivial pattern: since 2026-10-08 the PNG's PLTE is this HICL's display
    ///     palette (each word shifted right one bit, read x555, bit-replicated), not the CMAP's.
    /// </summary>
    private static readonly byte[] HighColor =
        Enumerable.Range(0, 256).Select(static value => (byte)((value * 37) & 0xFE)).ToArray();

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "bmt-dump-purpose-" + Guid.NewGuid().ToString("N"));
    private readonly ClassicContainerFixture _archives = new();

    /// <summary>The default is inspection, while --native remains an independent reader choice.</summary>
    [Theory]
    [InlineData(null, false)]
    [InlineData("inspection", true)]
    [InlineData("conversion", false)]
    [InlineData("conversion", true)]
    public void CliPurposeAndNativeAreIndependent(string? purpose, bool native)
    {
        var root = CreateRoot();
        List<string> args = ["mesh", "dump", "model.3D"];
        if (purpose is not null)
        {
            args.AddRange(["--purpose", purpose]);
        }
        if (native)
        {
            args.Add("--native");
        }
        var parsed = root.Parse(args.ToArray());
        Assert.Empty(parsed.Errors);
        var purposeOption = Assert.IsType<Option<string>>(Assert.Single(parsed.CommandResult.Command.Options,
            option => option.Name == "--purpose"));
        var nativeOption = Assert.IsType<Option<bool>>(Assert.Single(parsed.CommandResult.Command.Options,
            option => option.Name == "--native"));
        Assert.Equal(purpose ?? "inspection", parsed.GetValue(purposeOption));
        Assert.Equal(native, parsed.GetValue(nativeOption));
        Assert.Contains("conversion may decode", parsed.CommandResult.Command.Description, StringComparison.Ordinal);
    }

    /// <summary>Preview, numeric values and missing/extra/repeated values cannot fall through to inspection.</summary>
    [Fact]
    public void CliRejectsUnsupportedPurposeOrArity()
    {
        var root = CreateRoot();
        string[][] invalid =
        [
            ["--purpose", "preview"], ["--purpose", "0"], ["--purpose", ""],
            ["--purpose", "inspection,conversion"], ["--purpose"], ["--purpose", "--native"],
            ["--purpose", "conversion", "extra"], ["--purpose", "inspection", "--purpose", "conversion"]
        ];
        foreach (var arguments in invalid)
        {
            var parsed = root.Parse(["mesh", "dump", "model.3D", .. arguments]);
            Assert.NotEmpty(parsed.Errors);
            Assert.Equal(MeshCommand.UsageExitCode, MeshCommand.MapUsageExitCode(parsed, 1));
        }
    }

    /// <summary>Identity, resolver, options and the existing conversion workspace reach the Shared request unchanged.</summary>
    [Theory]
    [InlineData(ModelReadPurpose.Inspection, false)]
    [InlineData(ModelReadPurpose.Inspection, true)]
    [InlineData(ModelReadPurpose.Conversion, false)]
    [InlineData(ModelReadPurpose.Conversion, true)]
    public async Task RequestRetainsIdentityOptionsAndConversionAllowance(ModelReadPurpose purpose, bool native)
    {
        await using var source = new InMemoryAssetSource("dump-purpose-request");
        var item = ModelInputItem.ContainerEntry(new ModelSourceItem(source, source.Add("model.3D", [1, 2, 3])),
            Path.Combine(_directory, "models.bsa"));
        using var output = new MemoryStream();
        ModelCompanionResolver resolver = (_, _, _) => ValueTask.FromResult<IReadOnlyList<ModelSourceItem>>([]);
        var request = BethesdaModelWorkflow.CreateDumpRequest(item, output, native, "battlespire", resolver,
            platform: "x360", skeleton: "skeleton.nif", purpose: purpose);
        Assert.Same(item, request.Input);
        Assert.Same(output, request.Output);
        Assert.Same(resolver, request.CompanionResolver);
        Assert.Equal(purpose, request.Purpose);
        Assert.Equal(native ? ModelNativeDetail.Full : ModelNativeDetail.Metadata, request.NativeDetail);
        Assert.Equal("battlespire", request.AppOptions[BethesdaModelRegistration.GameOption]);
        Assert.Equal("x360", request.AppOptions[BethesdaModelRegistration.PlatformOption]);
        Assert.Equal("skeleton.nif", request.AppOptions[BethesdaModelRegistration.SkeletonOption]);
        var estimate = request.EstimateMemory(item);
        Assert.Equal(3, estimate.SourceBytes);
        Assert.Equal((64 + 512) * MiB, estimate.CompanionBytes);
        var nif = ModelInputItem.ContainerEntry(new ModelSourceItem(source, source.Add("model.nif", [4, 5])),
            Path.Combine(_directory, "models.bsa"));
        Assert.Equal((256 + 512) * MiB, request.EstimateMemory(nif).CompanionBytes);
        Assert.Equal(0, output.Length);
        var defaults = BethesdaModelWorkflow.CreateDumpRequest(item, output, false, null);
        Assert.Equal(ModelReadPurpose.Inspection, defaults.Purpose);
        Assert.Equal(ModelNativeDetail.Metadata, defaults.NativeDetail);
    }

    /// <summary>The Shared purpose contract still rejects unsupported direct API values without writing output.</summary>
    [Theory]
    [InlineData(ModelReadPurpose.Preview)]
    [InlineData((ModelReadPurpose)99)]
    public async Task RequestRejectsUnsupportedPurpose(ModelReadPurpose purpose)
    {
        await using var source = new InMemoryAssetSource();
        var item = ModelInputItem.ContainerEntry(new ModelSourceItem(source, source.Add("model.3D", [1])),
            Path.Combine(_directory, "models.bsa"));
        using var output = new MemoryStream();
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            BethesdaModelWorkflow.CreateDumpRequest(item, output, false, null, purpose: purpose));
        Assert.True(output.CanWrite);
        Assert.Equal(0, output.Length);
    }

    /// <summary>A literal texture and plane-data record discriminate decoded pixels from native raw retention.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConversionDecodesLiteralPixelsAndKeepsNativeSelection(bool native)
    {
        var fixture = WriteFixture();
        using var output = new MemoryStream();
        using var errors = new StringWriter();
        var exit = await MeshDebugCommands.ExecuteDumpAsync(fixture.Model, null, "battlespire", native,
            output, errors, TestContext.Current.CancellationToken, AmpleMemory(), [_directory],
            purpose: ModelReadPurpose.Conversion);
        Assert.Equal(0, exit);
        Assert.Equal(string.Empty, errors.ToString());
        Assert.True(output.CanWrite);
        using var json = JsonDocument.Parse(output.ToArray());
        AssertImage(json, fixture.Texture, decoded: true);
        var planeData = Assert.Single(json.RootElement.GetProperty("document").GetProperty("nativeStates").EnumerateArray(),
            row => row.GetProperty("kind").GetString() == "bmt.xngine.plane-data");
        Assert.Equal(native, planeData.GetProperty("hasRawContent").GetBoolean());
        if (native)
        {
            Assert.Equal(Enumerable.Range(0, 24).Select(static value => (byte)value).ToArray(),
                planeData.GetProperty("rawContent").GetBytesFromBase64());
        }
        else
        {
            Assert.Equal(JsonValueKind.Null, planeData.GetProperty("rawContent").ValueKind);
        }
    }

    /// <summary>Calling the old signature still keeps encoded source bytes and omits the decoded standard payload.</summary>
    [Fact]
    public async Task DefaultInspectionRetainsEncodedImageWithoutPixels()
    {
        var fixture = WriteFixture();
        using var output = new MemoryStream();
        using var errors = new StringWriter();
        var exit = await MeshDebugCommands.ExecuteDumpAsync(fixture.Model, null, "battlespire", false,
            output, errors, TestContext.Current.CancellationToken, AmpleMemory(), [_directory]);
        Assert.Equal(0, exit);
        Assert.Equal(string.Empty, errors.ToString());
        Assert.True(output.CanWrite);
        using var json = JsonDocument.Parse(output.ToArray());
        AssertImage(json, fixture.Texture, decoded: false);
    }

    /// <summary>Conversion follows the existing staged path; cancellation and read refusal cannot replace an old file.</summary>
    [Fact]
    public async Task FilePublicationUsesConversionAndPreservesExistingOnCancelOrRefusal()
    {
        var fixture = WriteFixture();
        var destination = Path.Combine(_directory, "dump.json");
        var token = TestContext.Current.CancellationToken;
        using var unused = new MemoryStream();
        using var errors = new StringWriter();
        var exit = await MeshDebugCommands.ExecuteDumpAsync(fixture.Model, null, "battlespire", false,
            unused, errors, token, AmpleMemory(), [_directory], outputPath: destination,
            purpose: ModelReadPurpose.Conversion);
        Assert.Equal(0, exit);
        Assert.Equal(0, unused.Length);
        Assert.True(unused.CanWrite);
        var complete = await File.ReadAllBytesAsync(destination, token);
        using (var json = JsonDocument.Parse(complete))
        {
            AssertImage(json, fixture.Texture, decoded: true);
        }
        var files = Directory.GetFiles(_directory).Order(StringComparer.Ordinal).ToArray();
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        Assert.Equal(130, await MeshDebugCommands.ExecuteDumpAsync(fixture.Model, null, "battlespire", false,
            unused, errors, canceled.Token, AmpleMemory(), [_directory], outputPath: destination, overwrite: true,
            purpose: ModelReadPurpose.Conversion));
        Assert.Equal(complete, await File.ReadAllBytesAsync(destination, token));
        Assert.Equal(files, Directory.GetFiles(_directory).Order(StringComparer.Ordinal).ToArray());
        await File.WriteAllBytesAsync(fixture.Model, [1, 2, 3], token);
        Assert.Equal(1, await MeshDebugCommands.ExecuteDumpAsync(fixture.Model, null, "battlespire", false,
            unused, errors, token, AmpleMemory(), [_directory], outputPath: destination, overwrite: true,
            purpose: ModelReadPurpose.Conversion));
        Assert.Equal(complete, await File.ReadAllBytesAsync(destination, token));
        Assert.Equal(files, Directory.GetFiles(_directory).Order(StringComparer.Ordinal).ToArray());
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _archives.Dispose();
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    private (string Model, byte[] Texture) WriteFixture()
    {
        Directory.CreateDirectory(_directory);
        var mesh = new XnGineTestMeshBuilder("v2.7", 10) { Radius = 362, WritePlaneData = true };
        mesh.AddPoint(0, 0, 0);
        mesh.AddPoint(256, 0, 0);
        mesh.AddPoint(256, 0, 256);
        mesh.AddPoint(0, 0, 256);
        mesh.AddPlane(XnGineTestTextureBuilder.BattlespireKey("wall35"),
            [(0, 0, 0), (1, 1024, 0), (2, 1024, 1024), (3, 0, 1024)],
            normal: (0, 256, 0), planeData: Enumerable.Range(0, 24).Select(static value => (byte)value).ToArray());
        var model = Path.Combine(_directory, "model.3D");
        File.WriteAllBytes(model, mesh.Build());
        var palette = Enumerable.Range(0, 768).Select(static value => (byte)(value % 64)).ToArray();
        var texture = XnGineTestTextureBuilder.Bsi(false,
            new XnGineTestTextureBuilder.BsiImage(2, 2, [[0, 1, 2, 3]], palette, HighColor, null));
        File.Copy(_archives.WriteNamedBsa(("WALL35.BSI", texture, false)), Path.Combine(_directory, "BSI.BSA"));
        return (model, texture);
    }

    private static void AssertImage(JsonDocument json, byte[] original, bool decoded)
    {
        var document = json.RootElement.GetProperty("document");
        Assert.Equal("bmt.xngine.3d", document.GetProperty("sourceFormat").GetString());
        var image = Assert.Single(document.GetProperty("images").EnumerateArray());
        Assert.Equal("wall35", image.GetProperty("name").GetString());
        var source = image.GetProperty("source");
        Assert.Equal("BSI", source.GetProperty("container").GetString());
        Assert.Equal(2, source.GetProperty("descriptor").GetProperty("width").GetInt32());
        Assert.Equal(2, source.GetProperty("descriptor").GetProperty("height").GetInt32());
        Assert.Equal(original, source.GetProperty("original").GetProperty("content").GetBytesFromBase64());
        var reference = source.GetProperty("location").GetProperty("assetReference");
        Assert.StartsWith("bmt-classic-companions-", reference.GetProperty("sourceId").GetString(), StringComparison.Ordinal);
        Assert.Equal("0/bsi/WALL35.BSI", reference.GetProperty("path").GetString());
        Assert.Equal("1", reference.GetProperty("occurrenceId").GetString());
        var standard = source.GetProperty("standardPayload");
        if (!decoded)
        {
            Assert.Equal(JsonValueKind.Null, standard.ValueKind);
            return;
        }
        var png = standard.GetProperty("payload").GetProperty("content").GetBytesFromBase64();
        Assert.Equal(new byte[] { 0, 1, 2, 3 }, XnGineTextureTestSupport.Indices(png));
        Assert.Equal(XnGineTextureTestSupport.HiclRgb(HighColor), XnGineTextureTestSupport.Plte(png));
    }

    private static RootCommand CreateRoot()
    {
        var root = new RootCommand();
        root.Subcommands.Add(MeshCommand.Create());
        return root;
    }

    private static ModelMemoryGate AmpleMemory() => new(() => new ModelMemorySample(64L * 1024 * MiB));
}
