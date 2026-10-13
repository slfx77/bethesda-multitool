using System.Buffers.Binary;
using System.CommandLine;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Mesh;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Mesh;

/// <summary>
///     Individual <c>.btr</c> and <c>.bto</c> terrain inputs reach <c>mesh convert</c> and are routed by content, never
///     by suffix. The synthetic supported-key NIFs prove the shell route only; the user-12 header controls hold the
///     K6-K7 boundary and claim no retail terrain decoding. Since cut-2 package K4 the Skyrim LE key (user 12, BS 83)
///     converts, since cut-2 package K5 the Skyrim SE key (user 12, BS 100) and since cut-2 package K6 the Fallout 4 key
///     (user 12, BS 130); their retail terrain is qualified by the Bucket-B K4, K5 and K6 classes, not here.
/// </summary>
public sealed class MeshTerrainInputTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-mesh-terrain-").FullName;

    /// <summary>Deletes only this test's temporary files.</summary>
    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // A temporary handle held by the runner does not invalidate the assertions.
        }
    }

    /// <summary>
    ///     The terrain-key family the reader does not admit: the Fallout 4 development stream BS 139, which nif.xml lists for
    ///     .btr and .bto files (V20_2_0_7_FO4_2). Skyrim LE (BS 83) is admitted since cut-2 package K4, Skyrim SE (BS 100)
    ///     since cut-2 package K5, Fallout 4 (BS 130) since cut-2 package K6 and Fallout 76 (BS 155) since cut-2 package
    ///     K7, so no retail terrain key of the corpus remains outside.
    /// </summary>
    public static TheoryData<string, uint> UnsupportedTerrainKeys => new()
    {
        { ".btr", 139u }, { ".bto", 139u }
    };

    /// <summary>
    ///     The real <c>mesh convert</c> grammar takes a terrain name as the input and as an archive entry and binds
    ///     both unchanged; its action hands exactly these values to <c>MeshCommand.ExecuteConvertAsync</c>, which the
    ///     other controls run. Rejects a suffix allowlist, a file-name validator or a rewriting parser on either
    ///     symbol.
    /// </summary>
    [Theory]
    [InlineData("ground.btr")]
    [InlineData("objects.BTO")]
    public void ConvertGrammarBindsTerrainNamesUnchanged(string name)
    {
        var input = Write(name, Geometry());
        var root = new RootCommand();
        root.Subcommands.Add(MeshCommand.Create());
        var parse = root.Parse(["mesh", "convert", input, Path.Combine(_directory, "output"), "--entry", name]);

        Assert.Empty(parse.Errors);
        var convert = parse.CommandResult.Command;
        Assert.Equal("convert", convert.Name);
        var argument = Assert.IsType<Argument<string>>(
            Assert.Single(convert.Arguments, candidate => candidate.Name == "input"));
        Assert.Equal(input, parse.GetValue(argument));
        var entry = Assert.IsType<Option<string>>(
            Assert.Single(convert.Options, candidate => candidate.Name == "--entry"));
        Assert.Equal(name, parse.GetValue(entry));
    }

    /// <summary>
    ///     Explicit terrain names, in either case, reach the registered NIF reader and the real GLB writer through the
    ///     command's execution method; the identical suffix on unrelated bytes is NotAModel, exits 1 and writes no
    ///     output. Rejects an extension allowlist (case-sensitive or not) and suffix-driven admission that would
    ///     publish a model or treat the suffix itself as evidence of a key.
    /// </summary>
    [Theory]
    [InlineData(".btr")]
    [InlineData(".bto")]
    [InlineData(".BTR")]
    [InlineData(".BTO")]
    public async Task IndividualTerrainNamesUseNifContentAndRejectUnrelatedBytes(string suffix)
    {
        var input = Write("tile" + suffix, Geometry());
        var output = Path.Combine(_directory, "tile.glb");
        using var text = new StringWriter();
        using var error = new StringWriter();
        var exit = await MeshCommand.ExecuteConvertAsync(input, output, null, "fnv", "glb", 1, false,
            text, error, TestContext.Current.CancellationToken, AmpleMemory());
        Assert.True(exit == 0, text + Environment.NewLine + error);
        AssertTriangleGlb(output);

        var noise = Write("noise" + suffix, "not a model"u8.ToArray());
        var noiseOutput = Path.Combine(_directory, "noise.glb");
        var rejected = await ConvertAsync(noise, noiseOutput);
        Assert.Equal(1, rejected.ExitCode);
        Assert.Equal(ModelItemOutcome.NotAModel, Assert.Single(rejected.Items).Outcome);
        Assert.False(File.Exists(noiseOutput));
    }

    /// <summary>
    ///     Extension adoption cannot admit an unread identity (the BS 139 development stream): the header alone lets the
    ///     planner name the exact unsupported key before any block is decoded.
    ///     Rejects extension-driven widening, a lost recognized-versus-unrecognized distinction (NotAModel, or a
    ///     second reader making the selection ambiguous), a misreported identity, and a reason that reports corruption
    ///     instead of the key.
    /// </summary>
    [Theory]
    [MemberData(nameof(UnsupportedTerrainKeys))]
    public async Task TerrainSuffixCannotAdmitAnUnimplementedRetailKey(string suffix, uint bsVersion)
    {
        var input = Write("unsupported" + suffix, new NifTestFileBuilder(false, bsVersion, userVersion: 12).Build());
        var output = Path.Combine(_directory, "unsupported.glb");
        var result = await ConvertAsync(input, output);
        var item = Assert.Single(result.Items);

        Assert.Equal(1, result.ExitCode);
        Assert.Equal(ModelItemOutcome.Unsupported, item.Outcome);
        var selection = Assert.IsType<ModelSourceSelection>(item.Item.Selection);
        Assert.Equal(ModelSourceSelectionKind.Unsupported, selection.Kind);
        var match = Assert.Single(selection.Matches);
        Assert.Equal("bmt.nif", match.Registration.Reader.FormatId);
        Assert.Equal($"NIF 20.2.0.7, user 12, BS {bsVersion}, little-endian", match.Result.Evidence?.Description);
        Assert.StartsWith("other version:", item.Reason, StringComparison.Ordinal);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     Cut-2 package K4: a Skyrim LE (20.2.0.7, user 12, BS 83) terrain shape, a BSSegmentedTriShape with no shader as
    ///     retail .btr files store it, converts by content under either suffix and the GLB carries its triangle. Control: the
    ///     same names over a BS 139 header stay Unsupported (<see cref="TerrainSuffixCannotAdmitAnUnimplementedRetailKey" />).
    /// </summary>
    [Theory]
    [InlineData(".btr")]
    [InlineData(".bto")]
    public async Task SkyrimLeTerrainShapeConvertsByContent(string suffix)
    {
        var input = Write("skyrim" + suffix, NifK4SkyrimFixtures.Segment());
        var output = Path.Combine(_directory, "skyrim.glb");
        var result = await ConvertAsync(input, output);
        var item = Assert.Single(result.Items);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(ModelItemOutcome.Converted, item.Outcome);
        AssertTriangleGlb(output);
    }

    /// <summary>
    ///     Cut-2 package K5: a Skyrim SE (20.2.0.7, user 12, BS 100) terrain shape, a BSSubIndexTriShape with no shader and
    ///     positions only as the 4,368 retail .btr segment shapes store it, converts by content under either suffix and the
    ///     GLB carries its triangle. Control: the same names over a BS 139 header stay Unsupported
    ///     (<see cref="TerrainSuffixCannotAdmitAnUnimplementedRetailKey" />).
    /// </summary>
    [Theory]
    [InlineData(".btr")]
    [InlineData(".bto")]
    public async Task SkyrimSeTerrainShapeConvertsByContent(string suffix)
    {
        var input = Write("skyrimse" + suffix, NifK5SkyrimSeFixtures.SubIndexScene());
        var output = Path.Combine(_directory, "skyrimse.glb");
        var result = await ConvertAsync(input, output);
        var item = Assert.Single(result.Items);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(ModelItemOutcome.Converted, item.Outcome);
        AssertTriangleGlb(output);
    }

    /// <summary>
    ///     Cut-2 package K6: a Fallout 4 (20.2.0.7, user 12, BS 130) land shape, a BSTriShape with half-float positions and
    ///     UVs and no shader (the 12-byte vertex of retail .btr land shapes), converts by content under either suffix and
    ///     the GLB carries its triangle. Control: the same names over a BS 139 header stay Unsupported
    ///     (<see cref="TerrainSuffixCannotAdmitAnUnimplementedRetailKey" />).
    /// </summary>
    [Theory]
    [InlineData(".btr")]
    [InlineData(".bto")]
    public async Task Fallout4TerrainShapeConvertsByContent(string suffix)
    {
        var input = Write("fallout4" + suffix, NifK6Fallout4Fixtures.TerrainScene());
        var output = Path.Combine(_directory, "fallout4.glb");
        var result = await ConvertAsync(input, output);
        var item = Assert.Single(result.Items);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(ModelItemOutcome.Converted, item.Outcome);
        AssertTriangleGlb(output, "Land");
    }

    /// <summary>
    ///     Cut-2 package K7: a Fallout 76 (20.2.0.7, user 12, BS 155) terrain-style shape, a BSTriShape with half-float
    ///     positions and UVs and no shader behind the BS 155 Bounding Box (Fallout 76 ships .bto files only, 3,056 of
    ///     them, and no .btr), converts by content under either suffix and the GLB carries its triangle. Control: the
    ///     same names over a BS 139 header stay Unsupported (<see cref="TerrainSuffixCannotAdmitAnUnimplementedRetailKey" />).
    /// </summary>
    [Theory]
    [InlineData(".btr")]
    [InlineData(".bto")]
    public async Task Fallout76TerrainShapeConvertsByContent(string suffix)
    {
        var input = Write("fallout76" + suffix, NifK7Fallout76Fixtures.TerrainScene());
        var output = Path.Combine(_directory, "fallout76.glb");
        var result = await ConvertAsync(input, output);
        var item = Assert.Single(result.Items);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(ModelItemOutcome.Converted, item.Outcome);
        AssertTriangleGlb(output, "Land");
    }

    /// <summary>
    ///     An admitted header truncated inside the block layout cannot become terrain geometry: the content probe still
    ///     admits the identity, so the refusal comes from the strict read. Rejects a header-only success path that
    ///     publishes on the probe's verdict, and a lenient read that drops the damaged block or the missing footer.
    /// </summary>
    [Theory]
    [InlineData(".btr")]
    [InlineData(".bto")]
    public async Task TerrainSuffixCannotTurnTruncatedNifContentIntoAnOutput(string suffix)
    {
        var bytes = Geometry();
        var input = Write("truncated" + suffix, bytes[..^10]);
        var output = Path.Combine(_directory, "truncated.glb");
        var result = await ConvertAsync(input, output);
        var item = Assert.Single(result.Items);

        Assert.Equal(1, result.ExitCode);
        Assert.Equal(ModelSourceSelectionKind.Supported, Assert.IsType<ModelSourceSelection>(item.Item.Selection).Kind);
        Assert.NotEqual(ModelItemOutcome.Converted, item.Outcome);
        Assert.False(File.Exists(output));
    }

    /// <summary>
    ///     Directory expansion keeps both terrain suffixes (in either case) and lets the registry classify a
    ///     same-suffix non-model, and each output carries its own source's geometry. Rejects an extension allowlist
    ///     that hides the drawable inputs or the refusal control from the result ledger, and outputs crossed between
    ///     inputs or decoded twice from one source.
    /// </summary>
    [Fact]
    public async Task DirectoryExpansionRetainsTerrainInputsAndClassifiesNoise()
    {
        var input = Path.Combine(_directory, "input");
        Write(Path.Combine("input", "ground.btr"), Geometry("Ground"));
        Write(Path.Combine("input", "objects.BTO"), Geometry("Objects"));
        Write(Path.Combine("input", "noise.btr"), "not a model"u8.ToArray());
        var output = Path.Combine(_directory, "output");
        var result = await ConvertAsync(input, output);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(3, result.Items.Count);
        Assert.Equal(ModelItemOutcome.Converted,
            Assert.Single(result.Items, item => item.Item.Input.RelativePath == "ground.btr").Outcome);
        Assert.Equal(ModelItemOutcome.Converted,
            Assert.Single(result.Items, item => item.Item.Input.RelativePath == "objects.BTO").Outcome);
        Assert.Equal(ModelItemOutcome.NotAModel,
            Assert.Single(result.Items, item => item.Item.Input.RelativePath == "noise.btr").Outcome);
        AssertTriangleGlb(Path.Combine(output, "ground.glb"), "Ground");
        AssertTriangleGlb(Path.Combine(output, "objects.glb"), "Objects");
        Assert.False(File.Exists(Path.Combine(output, "noise.glb")));
    }

    /// <summary>
    ///     An explicitly selected terrain-named entry takes the production archive path, including Battlespire LZSS
    ///     decompression, and keeps its name and identity; its invalid neighbor with the same suffix is not selected.
    ///     Rejects stem or suffix entry matching (a second item, or the neighbor), a dropped explicit-name flag, and
    ///     reading the stored bytes instead of the decoded entry (the probe would then find no NIF header).
    /// </summary>
    [Theory]
    [InlineData(".btr")]
    [InlineData(".bto")]
    public async Task ExplicitArchiveEntryKeepsItsTerrainNameAndContentIdentity(string suffix)
    {
        using var archiveFixture = new ClassicContainerFixture();
        var name = "tile" + suffix;
        var archive = archiveFixture.WriteNamedBsa((name, Geometry(), true),
            ("noise" + suffix, "not a model"u8.ToArray(), false));
        var result = await ConvertAsync(archive, Path.Combine(_directory, "archive-output"), name);
        var item = Assert.Single(result.Items);

        Assert.Equal(0, result.ExitCode);
        Assert.Equal(ModelItemOutcome.Converted, item.Outcome);
        Assert.Equal(name, item.Item.Input.Source.Reference.Path);
        Assert.True(item.Item.Input.ExplicitlyNamed);
        Assert.Equal("bmt.nif", Assert.IsType<ModelSourceSelection>(item.Item.Selection).Reader?.FormatId);
        AssertTriangleGlb(Assert.IsType<string>(item.Item.OutputPath));
    }

    /// <summary>Writes a file under this test's directory, creating its folder, and returns the full path.</summary>
    private string Write(string relativePath, byte[] bytes)
    {
        var path = Path.Combine(_directory, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>
    ///     The supported-key fixture (NIF 20.2.0.7, user 11, BS 34): 0 NiNode "Root" [1], 1 NiTriShape named
    ///     <paramref name="shapeName" /> (data 2), 2 NiTriShapeData with one triangle; the layout
    ///     <c>NifModelTestSupport.SingleTriShape</c> writes, with the shape's name chosen by the caller.
    /// </summary>
    private static byte[] Geometry(string shapeName = "Shape")
    {
        var builder = new NifTestFileBuilder(false, 34);
        NifModelTestSupport.AddNode(builder, builder.AddString("Root"), [1]);
        NifModelTestSupport.AddTriShape(builder, builder.AddString(shapeName), 2);
        NifModelTestSupport.AddTriShapeData(builder, new NifTestGeometryStreams
        {
            Vertices = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Normals = [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f]
        }, [0, 1, 2]);
        return builder.Build();
    }

    /// <summary>Runs the production conversion workflow with FNV units and an ample memory gate.</summary>
    private static Task<ModelConvertResult> ConvertAsync(string input, string output, string? entry = null)
    {
        return BethesdaModelWorkflow.ConvertAsync(input, entry, output, new ModelConvertOptions(), "fnv", null,
            memory: AmpleMemory(), cancellationToken: TestContext.Current.CancellationToken);
    }

    /// <summary>A gate whose every sample reports 64 GiB available, so admission never waits on the host.</summary>
    private static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }

    /// <summary>
    ///     Reads a GLB back: one mesh with one primitive whose POSITION accessor holds the fixture's three vertices,
    ///     drawn by a node named <paramref name="shapeName" />.
    /// </summary>
    private static void AssertTriangleGlb(string path, string shapeName = "Shape")
    {
        Assert.True(File.Exists(path), path);
        var bytes = File.ReadAllBytes(path);
        Assert.Equal("glTF"u8.ToArray(), bytes[..4]);
        var length = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12, 4)));
        using var document = JsonDocument.Parse(bytes.AsMemory(20, length));
        var mesh = Assert.Single(document.RootElement.GetProperty("meshes").EnumerateArray());
        var primitive = Assert.Single(mesh.GetProperty("primitives").EnumerateArray());
        var accessor = primitive.GetProperty("attributes").GetProperty("POSITION").GetInt32();
        Assert.Equal(3, document.RootElement.GetProperty("accessors")[accessor].GetProperty("count").GetInt32());
        Assert.Contains(document.RootElement.GetProperty("nodes").EnumerateArray(),
            node => node.TryGetProperty("name", out var name) && name.GetString() == shapeName &&
                    node.TryGetProperty("mesh", out _));
    }
}
