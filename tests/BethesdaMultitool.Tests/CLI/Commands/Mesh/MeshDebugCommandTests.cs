using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using BethesdaMultitool.CLI.Commands.Mesh;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Settings;
using Slfx77.Multitool.Media.Blender;
using Slfx77.Multitool.Media.Blender.Package;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Mesh;

/// <summary>
///     The <c>mesh</c> debug commands (plan section 6, slice 9) on synthetic NIF files in a private temporary directory:
///     <c>dump</c> (deterministic and sensitive), <c>validate</c>, <c>fidelity</c>, <c>formats</c> and <c>package</c>.
///     Nothing here launches Blender: <c>fidelity</c> runs the GLB writer, and <c>package</c> only plans and packages. The
///     memory gate is injected with an ample sample so results never depend on the host's free memory.
/// </summary>
public sealed class MeshDebugCommandTests : IDisposable
{
    private static readonly float[] QuadVertices = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f, 1f, 1f, 0.5f];
    private static readonly float[] MovedVertices = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f, 1f, 1f, 0.25f];
    private static readonly float[] QuadNormals = [0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f, 0f, 0f, 1f];
    private static readonly ushort[] QuadTriangles = [0, 1, 2, 1, 3, 2];

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-mesh-debug-").FullName;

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
    ///     Two dumps of one file are identical, and moving one vertex coordinate changes the primitive's vertices line.
    ///     Control: a dumper that printed only counts (or only the file digest) would leave that line unchanged.
    /// </summary>
    [Fact]
    public async Task Dump_IsDeterministic_AndOneMovedVertexChangesTheVerticesLine()
    {
        var path = WriteNif("model.nif", Quad(QuadVertices));

        var first = await DumpAsync(path);
        var second = await DumpAsync(path);
        await File.WriteAllBytesAsync(path, Quad(MovedVertices), TestContext.Current.CancellationToken);
        var moved = await DumpAsync(path);

        Assert.Equal(0, first.Exit);
        Assert.Equal(0, second.Exit);
        Assert.Equal(0, moved.Exit);
        Assert.Equal(first.Text, second.Text, StringComparer.Ordinal);
        Assert.Contains("format: \"bmt.nif\"", first.Text, StringComparison.Ordinal);
        var changed = ChangedLines(first.Text, moved.Text);
        Assert.Contains(changed, line => line.TrimStart().StartsWith("vertices: 4 | sha256 ", StringComparison.Ordinal));
    }

    /// <summary>
    ///     A material alpha of 0.5 instead of 0.75 changes the material's base color line. Control: the 0.75 fixture dumps
    ///     identically twice, so the difference is the alpha.
    /// </summary>
    [Fact]
    public async Task Dump_AChangedMaterialAlphaChangesTheBaseColorLine()
    {
        var path = WriteNif("material.nif", MaterialFixture(0.75f));

        var first = await DumpAsync(path);
        var again = await DumpAsync(path);
        await File.WriteAllBytesAsync(path, MaterialFixture(0.5f), TestContext.Current.CancellationToken);
        var faded = await DumpAsync(path);

        Assert.Equal(0, first.Exit);
        Assert.Equal(first.Text, again.Text, StringComparer.Ordinal);
        var changed = ChangedLines(first.Text, faded.Text);
        Assert.Contains(changed, line => line.TrimStart().StartsWith("baseColor: (", StringComparison.Ordinal) &&
                                         line.EndsWith(", 0.5)", StringComparison.Ordinal));
    }

    /// <summary>
    ///     <c>--native full</c> prints every row's payload JSON (a block row names its type); <c>--native metadata</c> prints
    ///     the same rows without payloads. Control: each assertion fails for a dumper that ignores the option.
    /// </summary>
    [Fact]
    public async Task Dump_NativeFullPrintsPayloadsThatMetadataOmits()
    {
        var path = WriteNif("model.nif", Quad(QuadVertices));

        var metadata = await DumpAsync(path, ModelNativeDetail.Metadata);
        var full = await DumpAsync(path, ModelNativeDetail.Full);

        Assert.Equal(0, metadata.Exit);
        Assert.Equal(0, full.Exit);
        Assert.Contains("\"type\":\"NiTriShapeData\"", full.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("\"type\":\"NiTriShapeData\"", metadata.Text, StringComparison.Ordinal);
        Assert.Contains("\n    payload: ", full.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("\n    payload: ", metadata.Text, StringComparison.Ordinal);
        Assert.Contains("\"bmt.nif.block\"", metadata.Text, StringComparison.Ordinal);
    }

    /// <summary>Bytes no reader recognizes are refused with exit 1 and a message; the NIF control dumps with exit 0.</summary>
    [Fact]
    public async Task Dump_RefusesAnUnrecognizedInput()
    {
        var notes = Path.Combine(_directory, "notes.nif");
        await File.WriteAllTextAsync(notes, "not a model", TestContext.Current.CancellationToken);
        var model = WriteNif("model.nif", Quad(QuadVertices));

        var refused = await DumpAsync(notes);
        var control = await DumpAsync(model);

        Assert.Equal(1, refused.Exit);
        Assert.Contains("No registered model reader recognized", refused.Error, StringComparison.Ordinal);
        Assert.Equal(string.Empty, refused.Text);
        Assert.Equal(0, control.Exit);
    }

    /// <summary>
    ///     Validation succeeds on a good fixture without planning any writer, and fails with exit 1 and a reason when the
    ///     root's child reference points past the last block. Control: the same builder with a valid reference passes.
    /// </summary>
    [Fact]
    public async Task Validate_PassesAGoodFixtureAndFailsABrokenChildReference()
    {
        var good = WriteNif("good.nif", ChildFixture(1));
        var broken = WriteNif("broken.nif", ChildFixture(7));

        var (goodExit, goodText) = await ValidateAsync(good);
        var (brokenExit, brokenText) = await ValidateAsync(broken);

        Assert.Equal(0, goodExit);
        Assert.Contains("fidelity: none registered or selected", goodText, StringComparison.Ordinal);
        Assert.DoesNotContain("status:", goodText, StringComparison.Ordinal);
        Assert.Equal(1, brokenExit);
        Assert.Contains("status: Failed", brokenText, StringComparison.Ordinal);
        Assert.Contains("reason: ", brokenText, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A textured fixture whose DDS resolves through <c>--data-root</c>: <c>mesh info</c> plans the GLB writer and leaves
    ///     its pixel rows pending, while <c>mesh fidelity --format glb</c> resolves every row (none pending) and exits 0.
    ///     Control: a fidelity command that did not request resolution would report the same pending count as info.
    /// </summary>
    [Fact]
    public async Task Fidelity_ResolvesTheGlbRowsThatInfoLeavesPending()
    {
        var data = Path.Combine(_directory, "data");
        Directory.CreateDirectory(Path.Combine(data, "textures", "t"));
        await File.WriteAllBytesAsync(Path.Combine(data, "textures", "t", "base.dds"),
            SyntheticDds.Dxt1Single(SyntheticDds.OpaqueDxt1Block), TestContext.Current.CancellationToken);
        var model = WriteNif("textured.nif", TexturedFixture(@"textures\t\base.dds"));

        var infoJson = new MemoryStream();
        await MeshCommand.ExecuteInfoAsync(model, null, "fnv", true, false, new StringWriter(), infoJson,
            new StringWriter(), TestContext.Current.CancellationToken, AmpleMemory(), [data]);
        var fidelityJson = new MemoryStream();
        var fidelityError = new StringWriter();
        var exit = await MeshDebugCommands.ExecuteFidelityAsync(model, null, "fnv", "glb", 1, true, new StringWriter(),
            fidelityJson, fidelityError, TestContext.Current.CancellationToken, AmpleMemory(), [data]);

        using var info = JsonDocument.Parse(infoJson.ToArray());
        var infoGlb = info.RootElement.GetProperty("writers").EnumerateArray()
            .Single(writer => writer.GetProperty("format").GetString() == "glb");
        Assert.True(infoGlb.GetProperty("fidelity").GetProperty("pending").GetInt32() > 0,
            "mesh info must leave the GLB pixel preparation pending");

        Assert.Equal(0, exit);
        Assert.Equal(string.Empty, fidelityError.ToString());
        using var fidelity = JsonDocument.Parse(fidelityJson.ToArray());
        var glb = Assert.Single(fidelity.RootElement.GetProperty("writers").EnumerateArray());
        Assert.Equal("glb", glb.GetProperty("format").GetString());
        Assert.Equal(JsonValueKind.Null, glb.GetProperty("failure").ValueKind);
        Assert.Equal(0, glb.GetProperty("fidelity").GetProperty("pending").GetInt32());
    }

    /// <summary>
    ///     <c>mesh formats</c> lists bmt.nif with its variants and default units, and its JSON carries the same format id.
    ///     Control: a reader without format metadata prints "metadata: unavailable" and none of these lines.
    /// </summary>
    [Fact]
    public async Task Formats_ListsTheNifReaderWithItsVariantsAndUnits()
    {
        var text = new StringWriter();
        var textExit = await MeshDebugCommands.ExecuteFormatsAsync(false, text, new MemoryStream(), new StringWriter(),
            TestContext.Current.CancellationToken);
        var json = new MemoryStream();
        var jsonExit = await MeshDebugCommands.ExecuteFormatsAsync(true, new StringWriter(), json, new StringWriter(),
            TestContext.Current.CancellationToken);

        Assert.Equal(0, textExit);
        Assert.Equal(0, jsonExit);
        var output = text.ToString();
        var fnv = GameProfiles.For(BethesdaGame.FalloutNewVegas).Units.MetersPerUnit;
        Assert.Contains("reader: bmt.nif", output, StringComparison.Ordinal);
        Assert.Contains("  metadata: available", output, StringComparison.Ordinal);
        Assert.Contains("  variant: NIF 20.2.0.7, user 11, BS 34, big-endian", output, StringComparison.Ordinal);
        Assert.Contains("  units: " + fnv.ToString("R", CultureInfo.InvariantCulture) + " meters per source unit",
            output, StringComparison.Ordinal);
        Assert.Contains("  unitProvenance: Assumed", output, StringComparison.Ordinal);

        using var document = JsonDocument.Parse(json.ToArray());
        var reader = Assert.Single(document.RootElement.GetProperty("readers").EnumerateArray());
        Assert.Equal("bmt.nif", reader.GetProperty("formatId").GetString());
        Assert.True(reader.GetProperty("metadataAvailable").GetBoolean());
        Assert.Contains("NIF 20.2.0.7, user 11, BS 14, little-endian",
            reader.GetProperty("metadata").GetProperty("supportedVariants").EnumerateArray()
                .Select(variant => variant.GetString()));
        Assert.Equal("glb,blend", string.Join(",", document.RootElement.GetProperty("writers").EnumerateArray()
            .Select(writer => writer.GetProperty("format").GetString())));
    }

    /// <summary>
    ///     The variants are exactly the probe's evidence for the ten supported keys, and the default units are the
    ///     resolver's no-game answer. Control: a deferred key (BS 24) probes Unsupported and is not listed.
    /// </summary>
    [Fact]
    public void FormatMetadata_VariantsAreTheKeysTheProbeSupports()
    {
        var metadata = NifModelFormatMetadata.Description;

        foreach (var bs in NifTestFileBuilder.CutOneABsVersions)
        {
            foreach (var bigEndian in new[] { false, true })
            {
                var probe = NifModelTestSupport.Probe(NifModelTestSupport.SingleTriShape(Streams(QuadVertices),
                    QuadTriangles, bigEndian, bs));
                Assert.Equal(ModelProbeKind.Supported, probe.Kind);
                Assert.Contains(probe.Evidence!.Description, metadata.SupportedVariants);
            }
        }

        Assert.Equal(NifTestFileBuilder.CutOneABsVersions.Length * 2, metadata.SupportedVariants.Count);
        var deferred = NifModelTestSupport.Probe(NifModelTestSupport.IdentityPrefix(
            "Gamebryo File Format, Version 20.2.0.7", 0x14020007, false, 11, 3, 24), isComplete: false);
        Assert.Equal(ModelProbeKind.Unsupported, deferred.Kind);
        Assert.DoesNotContain(deferred.Evidence!.Description, metadata.SupportedVariants);
        Assert.Equal(GameProfiles.For(BethesdaGame.FalloutNewVegas).Units.MetersPerUnit,
            metadata.DefaultUnits.MetersPerUnit);
        Assert.Equal(SceneValueProvenance.Assumed, metadata.DefaultUnits.Provenance);
        Assert.Contains(metadata.AdmissionRules, rule => rule.Id == "ddx-gate");
    }

    /// <summary>
    ///     <c>mesh package</c> writes the Blender package (its first entry is the manifest naming bmt.nif, followed by the
    ///     primitive streams) without running Blender; a second run without <c>--overwrite</c> refuses and leaves the zip
    ///     untouched; with <c>--overwrite</c> it replaces a damaged file, and no staging file is left behind. The Blender
    ///     preflight reads an isolated settings file, so no saved selection on the host is consulted.
    /// </summary>
    [Fact]
    public async Task Package_WritesWithoutBlender_RefusesAnExistingZip_AndOverwritesOnRequest()
    {
        var settings = new ExternalToolSettings(Path.Combine(_directory, "external-tools.json"));
        await SkipWhenTheHostBlenderIsRejectedAsync(settings);
        var model = WriteNif("model.nif", Quad(QuadVertices));
        var output = Path.Combine(_directory, "out");
        var zip = Path.Combine(output, "model.zip");

        var first = await PackageAsync(model, zip, false, settings);
        Assert.Equal(0, first.Exit);
        Assert.Contains("package: " + zip, first.Text, StringComparison.Ordinal);
        var bytes = await File.ReadAllBytesAsync(zip, TestContext.Current.CancellationToken);
        AssertPackage(bytes);

        var second = await PackageAsync(model, zip, false, settings);
        Assert.Equal(1, second.Exit);
        Assert.Contains("--overwrite", second.Error, StringComparison.Ordinal);
        Assert.Equal(bytes, await File.ReadAllBytesAsync(zip, TestContext.Current.CancellationToken));

        await File.WriteAllTextAsync(zip, "not a package", TestContext.Current.CancellationToken);
        var third = await PackageAsync(model, zip, true, settings);
        Assert.Equal(0, third.Exit);
        AssertPackage(await File.ReadAllBytesAsync(zip, TestContext.Current.CancellationToken));
        Assert.Equal(new[] { zip }, Directory.GetFiles(output));
    }

    /// <summary>A gate whose every sample reports 64 GiB available, so admission never waits on the host.</summary>
    private static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }

    /// <summary>
    ///     Skips when the host has a Blender installation the shared locator rejects (a version below 5.0 or unreadable
    ///     version metadata in PATH or a known install directory): preflight then throws before any plan exists, which
    ///     is a property of the machine, not of the package command.
    /// </summary>
    private static async Task SkipWhenTheHostBlenderIsRejectedAsync(ExternalToolSettings settings)
    {
        try
        {
            await new ModelBlendWriter(settings).PreflightAsync(new Dictionary<string, string>(StringComparer.Ordinal),
                TestContext.Current.CancellationToken);
        }
        catch (InvalidDataException rejected)
        {
            Assert.Skip("The host has a Blender installation the shared locator rejects: " + rejected.Message);
        }
    }

    /// <summary>Asserts a package: the manifest first, naming bmt.nif, then at least one primitive stream.</summary>
    private static void AssertPackage(byte[] bytes)
    {
        using var archive = new ZipArchive(new MemoryStream(bytes, false), ZipArchiveMode.Read);
        Assert.Equal(BlenderPackageWriter.ManifestEntryName, archive.Entries[0].FullName);
        using (var manifestStream = archive.Entries[0].Open())
        {
            using var manifest = JsonDocument.Parse(manifestStream);
            Assert.Equal("bmt.nif", manifest.RootElement.GetProperty("sourceFormat").GetString());
        }

        Assert.Contains(archive.Entries, entry => entry.FullName.StartsWith("streams/", StringComparison.Ordinal));
    }

    /// <summary>The lines of <paramref name="after" /> that differ from the same line of <paramref name="before" />.</summary>
    private static List<string> ChangedLines(string before, string after)
    {
        var old = before.Split('\n');
        var current = after.Split('\n');
        Assert.Equal(old.Length, current.Length);
        return current.Where((line, index) => !string.Equals(line, old[index], StringComparison.Ordinal)).ToList();
    }

    /// <summary>The quad's streams with the given positions.</summary>
    private static NifTestGeometryStreams Streams(float[] vertices)
    {
        return new NifTestGeometryStreams { Vertices = vertices, Normals = QuadNormals };
    }

    /// <summary>0 NiNode "Root" [1], 1 NiTriShape "Shape", 2 NiTriShapeData with the given positions.</summary>
    private static byte[] Quad(float[] vertices)
    {
        return NifModelTestSupport.SingleTriShape(Streams(vertices), QuadTriangles);
    }

    /// <summary>0 NiNode "Root" [child], 1 NiTriShape "Shape" (data 2), 2 NiTriShapeData.</summary>
    private static byte[] ChildFixture(int child)
    {
        var builder = new NifTestFileBuilder(false, 34);
        NifModelTestSupport.AddNode(builder, builder.AddString("Root"), [child]);
        NifModelTestSupport.AddTriShape(builder, builder.AddString("Shape"), 2);
        NifModelTestSupport.AddTriShapeData(builder, Streams(QuadVertices), QuadTriangles);
        return builder.Build();
    }

    /// <summary>
    ///     A BSShaderPPLightingProperty over a one-path texture set on the quad. The flags are the ones the GLB writer can
    ///     lower: SF1 bit 31 (depth test) and bit 3 (vertex alpha), SF2 bit 0 (depth write) and bit 5 (vertex colors), so
    ///     the reader's assumed vertex-color use is AmbientDiffuse with alpha for opacity; with vertex colors ignored the GLB
    ///     plan would carry a blocking vertex-color limitation and resolution would fail for a reason unrelated to pixels.
    /// </summary>
    private static byte[] TexturedFixture(string path)
    {
        return NifMaterialFixtures.Shape(34, [NifMaterialFixtures.FirstExtraBlock], builder =>
        {
            builder.AddBlock("BSShaderPPLightingProperty", w => NifTestBlockLayouts.PerPixelLightingProperty(w, 34,
                0x80000008u, 0x21u, 1f, 3, NifMaterialFixtures.FirstExtraBlock + 1));
            builder.AddBlock("BSShaderTextureSet", w => NifTestBlockLayouts.TextureSet(w, path));
        });
    }

    /// <summary>The material fixture: an NiMaterialProperty with the given alpha on the shape.</summary>
    private static byte[] MaterialFixture(float alpha)
    {
        return NifMaterialFixtures.Shape(34, [NifMaterialFixtures.FirstExtraBlock],
            builder => NifMaterialFixtures.AddMaterial(builder, alpha: alpha));
    }

    /// <summary>Writes a fixture into the temporary directory and returns its path.</summary>
    private string WriteNif(string name, byte[] bytes)
    {
        var path = Path.Combine(_directory, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    /// <summary>Runs <c>mesh dump</c> with FNV units and the ample memory gate.</summary>
    private static async Task<(int Exit, string Text, string Error)> DumpAsync(string path,
        ModelNativeDetail native = ModelNativeDetail.Metadata)
    {
        var text = new StringWriter();
        var error = new StringWriter();
        var exit = await MeshDebugCommands.ExecuteDumpAsync(path, null, "fnv", native, text, error,
            TestContext.Current.CancellationToken, AmpleMemory());
        return (exit, text.ToString(), error.ToString());
    }

    /// <summary>Runs <c>mesh validate</c> as text with FNV units and the ample memory gate.</summary>
    private static async Task<(int Exit, string Text)> ValidateAsync(string path)
    {
        var text = new StringWriter();
        var exit = await MeshDebugCommands.ExecuteValidateAsync(path, null, "fnv", false, text, new MemoryStream(),
            new StringWriter(), TestContext.Current.CancellationToken, AmpleMemory());
        return (exit, text.ToString());
    }

    /// <summary>Runs <c>mesh package</c> with FNV units, the ample memory gate and the isolated tool settings.</summary>
    private static async Task<(int Exit, string Text, string Error)> PackageAsync(string input, string output,
        bool overwrite, ExternalToolSettings settings)
    {
        var text = new StringWriter();
        var error = new StringWriter();
        var exit = await MeshDebugCommands.ExecutePackageAsync(input, output, null, "fnv", 1, overwrite, text, error,
            TestContext.Current.CancellationToken, AmpleMemory(), toolSettings: settings);
        return (exit, text.ToString(), error.ToString());
    }
}
