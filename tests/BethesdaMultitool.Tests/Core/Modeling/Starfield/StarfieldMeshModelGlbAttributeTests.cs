using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Starfield;
using BethesdaMultitool.Tests.Core.Modeling.Gate1a;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Starfield;

/// <summary>
///     The Starfield <c>.mesh</c> source streams in a GLB the model workflow writes (cut-2 plan decisions D3 and D4,
///     Shared <c>04ba9b19</c>, adopted at the pin bump to canonical <c>d0d30834</c>): a synthetic quad carrying every
///     stream kind the reader types is converted by <see cref="BethesdaModelWorkflow.ConvertAsync" />, read back with
///     <see cref="NifGlbBasisAndUnitsTests.ReadGlb" /> (no glTF library), and its GLB fidelity is resolved by
///     <see cref="BethesdaModelWorkflow.FidelityAsync" />. Expectations come from the builder's own values, decision
///     D4's white vertex color and the writer's declared layout, never from the decoder.
/// </summary>
/// <remarks>
///     <para>
///         The reader's streams, in source order (<c>StarfieldMeshModelGeometry</c>): <c>starfield.uv0.raw</c> (UInt16
///         x2, the set's half bits, present because a UV0 half is infinite), <c>starfield.color</c> (UInt8 x4
///         normalized, the stored B, G, R, A relaid to R, G, B, A, color space Unknown with its evidence), then per
///         slot <c>starfield.bone.k</c> (UInt16 x1) and <c>starfield.weight.k</c> (UInt16 x1 normalized), values as
///         stored; all are tightly packed and none is the primary color, so the vertex color (COLOR_0) stays the
///         reader's portable white.
///     </para>
///     <para>
///         The writer (Shared <c>SceneGltfVertexAttributes</c> and <c>ModelGltfGeometry</c>): each encodable
///         non-primary Vertex-domain stream becomes the custom accessor <c>_MULTITOOL_ATTRIBUTE_n</c>, n its output
///         order, on its own ARRAY_BUFFER view whose byteStride is the source stride rounded up to four; each row holds
///         the source tuple's bytes, then zero bytes; the primitive extras gain the version-1
///         <c>multitoolVertexAttributes</c> descriptor; and source stream k's fidelity row
///         <c>geometry/source-attributes/k</c> is Exact <c>geometry.source-attribute-data-preserved</c>. No stream is
///         filtered here, so n equals k.
///     </para>
///     <para>
///         Controls: no stored color has B equal to R, every bone and weight is distinct and has two different bytes,
///         and the four raw UV tuples differ, so a skipped relayout, a byte swap, a vertex permutation or an exchange
///         of two streams of one width changes the bytes compared. At Shared <c>d07da896</c>, the pin before the bump,
///         the writer wrote no custom accessor and no descriptor and dropped every stream
///         (<c>geometry.source-attribute-storage-omitted</c>), so each test here fails there.
///     </para>
/// </remarks>
public sealed class StarfieldMeshModelGlbAttributeTests : IDisposable
{
    /// <summary>The quad's vertex count: every stream's tuple count and every custom accessor's count.</summary>
    private const int VertexCount = 4;

    /// <summary>The weight slots per vertex the fixture stores.</summary>
    private const int Slots = 2;

    /// <summary>Every custom accessor's row stride: each source stride (4 or 2 bytes) rounded up to four.</summary>
    private const int RowStride = 4;

    /// <summary>The fields of one descriptor entry, <c>attribute</c> to <c>colorSpaceEvidence</c>.</summary>
    private const int DescriptorFields = 13;

    /// <summary>glTF's ARRAY_BUFFER buffer-view target.</summary>
    private const int ArrayBuffer = 34962;

    /// <summary>glTF's UNSIGNED_BYTE component type.</summary>
    private const int UnsignedByte = 5121;

    /// <summary>glTF's UNSIGNED_SHORT component type.</summary>
    private const int UnsignedShort = 5123;

    /// <summary>glTF's FLOAT component type.</summary>
    private const int Float = 5126;

    /// <summary>The file's stem, after which the reader names the document and its primitive.</summary>
    private const string Stem = "attributes";

    /// <summary>The fidelity feature prefix of the source streams; the source ordinal follows it.</summary>
    private const string FeaturePrefix = "geometry/source-attributes/";

    /// <summary>The reason of the row of a stream the GLB preserves.</summary>
    private const string PreservedReason = "geometry.source-attribute-data-preserved";

    /// <summary>The reason the writer dropped every stream with before Shared <c>04ba9b19</c>.</summary>
    private const string OmittedReason = "geometry.source-attribute-storage-omitted";

    /// <summary>The stored colors (B, G, R, A): sixteen different bytes, so no vertex has B equal to R.</summary>
    private static readonly (byte B, byte G, byte R, byte A)[] StoredColors =
    [
        (0x10, 0x21, 0x32, 0x43),
        (0x54, 0x65, 0x76, 0x87),
        (0x98, 0xA9, 0xBA, 0xCB),
        (0xDC, 0xED, 0xFE, 0x0F)
    ];

    /// <summary>
    ///     The (bone, weight) pairs, vertex-major then slot: each vertex's two weights sum to 65535 as a retail pair
    ///     does, and every value is distinct and has two different bytes.
    /// </summary>
    private static readonly (ushort Bone, ushort Weight)[] WeightPairs =
    [
        (3, 0xC001), (17, 0x3FFE),
        (12, 0x8002), (5, 0x7FFD),
        (40, 0xE00F), (9, 0x1FF0),
        (26, 0x9C3B), (2, 0x63C4)
    ];

    /// <summary>The prefixes of glTF 2.0's indexed standard semantics; a set index follows each.</summary>
    private static readonly string[] IndexedSemantics = ["TEXCOORD_", "COLOR_", "JOINTS_", "WEIGHTS_"];

    /// <summary>
    ///     The six streams in source order, each as the reader declares it and as the custom accessor it must become.
    /// </summary>
    private static readonly ExpectedStream[] Streams =
    [
        new(StarfieldMeshModelGeometry.RawUvAttribute(0), StarfieldMeshModelGeometry.RawUvSemantic,
            nameof(SceneAttributeComponentType.UInt16), Components: 2, Normalized: false, SourceByteStride: 4,
            ComponentType: UnsignedShort, AccessorType: "VEC2", Evidence: null),
        new(StarfieldMeshModelGeometry.ColorAttribute, StarfieldMeshModelGeometry.ColorSemantic,
            nameof(SceneAttributeComponentType.UInt8), Components: 4, Normalized: true, SourceByteStride: 4,
            ComponentType: UnsignedByte, AccessorType: "VEC4", Evidence: StarfieldMeshModelGeometry.ColorEvidence),
        Bone(0),
        Weight(0),
        Bone(1),
        Weight(1)
    ];

    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-starfield-glb-attributes-").FullName;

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
    ///     Beside the standard semantics the primitive has exactly <c>_MULTITOOL_ATTRIBUTE_0</c> to <c>_5</c>, one per
    ///     stream: its component type, type, normalization and count are the stream's, its own ARRAY_BUFFER view has
    ///     the four-byte stride, and every row is the stream's tuple followed by zero bytes. No JOINTS or WEIGHTS
    ///     attribute and no skin appear, and COLOR_0 keeps the reader's portable white through the writer.
    /// </summary>
    [Fact]
    public async Task EachStream_IsATypedCustomAccessor_HoldingItsSourceBytes()
    {
        var builder = Fixture();

        var (root, bin) = await ConvertToGlbAsync(await WriteMeshAsync(builder));

        var attributes = Primitive(root).GetProperty("attributes");
        var names = attributes.EnumerateObject().Select(static attribute => attribute.Name).ToList();
        Assert.Equal(Enumerable.Range(0, Streams.Length).Select(AttributeName),
            names.Where(static name => !IsStandardSemantic(name)).Order(StringComparer.Ordinal));
        Assert.DoesNotContain("JOINTS_0", names);
        Assert.DoesNotContain("WEIGHTS_0", names);
        Assert.False(root.TryGetProperty("skins", out _), "the reader binds no skin");
        var tuples = SourceTuples(builder);
        var written = new List<byte[]>();
        for (var ordinal = 0; ordinal < Streams.Length; ordinal++)
        {
            var stream = Streams[ordinal];
            var accessor = root.GetProperty("accessors")[attributes.GetProperty(AttributeName(ordinal)).GetInt32()];
            Assert.Equal(stream.ComponentType, accessor.GetProperty("componentType").GetInt32());
            Assert.Equal(stream.AccessorType, accessor.GetProperty("type").GetString());
            Assert.Equal(stream.Normalized,
                accessor.TryGetProperty("normalized", out var normalized) && normalized.GetBoolean());
            Assert.Equal(VertexCount, accessor.GetProperty("count").GetInt32());
            var (view, rows) = ViewRows(root, bin, accessor);
            Assert.Equal(RowStride, view.GetProperty("byteStride").GetInt32());
            Assert.Equal(ArrayBuffer, view.GetProperty("target").GetInt32());
            Assert.Equal(Padded(tuples[ordinal]), rows);
            written.Add(rows);
        }

        // Controls on the fixture: the stored order is B, G, R, A, which these colors make differ from the relaid
        // rows, and the two slots' bone streams and weight streams differ. So a reader that kept the stored order,
        // or a writer that exchanged two streams of one width, fails the comparisons above; once they pass, these
        // lines only confirm that the fixture can tell those cases apart.
        var storedOrder = Padded([.. builder.Colors!.Select(static c => new[] { c.B, c.G, c.R, c.A })]);
        Assert.NotEqual(storedOrder, written[1]);
        Assert.NotEqual(written[2], written[4]);
        Assert.NotEqual(written[3], written[5]);

        // No stream is the primary color, so COLOR_0 (FLOAT VEC4 in the interleaved vertex view) keeps the white the
        // reader gives every vertex.
        var colorAccessor = root.GetProperty("accessors")[attributes.GetProperty("COLOR_0").GetInt32()];
        var colors = FloatVec4Rows(root, bin, colorAccessor);
        Assert.Equal(VertexCount, colors.Count);
        Assert.All(colors, static color => Assert.Equal(Vector4.One, color));
    }

    /// <summary>
    ///     The primitive extras keep <c>multitoolPrimitiveName</c> and gain the version-1
    ///     <c>multitoolVertexAttributes</c> descriptor: one entry per stream in output order, whose 13 fields give the
    ///     accessor's name, the source ordinal, name and semantic, the component type and count, the tuple count, the
    ///     normalization, the source and row strides, the Unknown color space and provenance, and the color evidence on
    ///     the color stream alone.
    /// </summary>
    [Fact]
    public async Task TheDescriptor_DeclaresEachStreamsSourceIdentity()
    {
        var (root, _) = await ConvertToGlbAsync(await WriteMeshAsync(Fixture()));

        var extras = Primitive(root).GetProperty("extras");
        Assert.Equal(Stem, extras.GetProperty("multitoolPrimitiveName").GetString());
        Assert.True(extras.TryGetProperty("multitoolVertexAttributes", out var metadata),
            "the primitive extras must carry the vertex attribute descriptor");
        Assert.Equal(1, metadata.GetProperty("version").GetInt32());
        var descriptors = metadata.GetProperty("attributes").EnumerateArray().ToList();
        Assert.Equal(Streams.Length, descriptors.Count);
        for (var ordinal = 0; ordinal < Streams.Length; ordinal++)
        {
            var stream = Streams[ordinal];
            var descriptor = descriptors[ordinal];
            Assert.Equal(DescriptorFields, descriptor.EnumerateObject().Count());
            Assert.Equal(AttributeName(ordinal), descriptor.GetProperty("attribute").GetString());
            Assert.Equal(ordinal, descriptor.GetProperty("ordinal").GetInt32());
            Assert.Equal(stream.Name, descriptor.GetProperty("name").GetString());
            Assert.Equal(stream.Semantic, descriptor.GetProperty("semantic").GetString());
            Assert.Equal(stream.SourceType, descriptor.GetProperty("componentType").GetString());
            Assert.Equal(stream.Components, descriptor.GetProperty("components").GetInt32());
            Assert.Equal(VertexCount, descriptor.GetProperty("count").GetInt32());
            Assert.Equal(stream.Normalized, descriptor.GetProperty("normalized").GetBoolean());
            Assert.Equal(stream.SourceByteStride, descriptor.GetProperty("sourceByteStride").GetInt32());
            Assert.Equal(RowStride, descriptor.GetProperty("byteStride").GetInt32());
            Assert.Equal(nameof(SceneColorSpace.Unknown), descriptor.GetProperty("colorSpace").GetString());
            Assert.Equal(nameof(SceneValueProvenance.Unknown),
                descriptor.GetProperty("colorSpaceProvenance").GetString());
            Assert.Equal(stream.Evidence, descriptor.GetProperty("colorSpaceEvidence").GetString());
        }
    }

    /// <summary>
    ///     The GLB fidelity report (<c>mesh fidelity --format glb</c>) gives each stream one row on primitive (0, 0),
    ///     Exact with <c>geometry.source-attribute-data-preserved</c>, and drops none; the written file carries the
    ///     same rows in its <c>multitoolFidelity</c> extras.
    /// </summary>
    [Fact]
    public async Task EachStreamsFidelityRow_IsExact_InTheReportAndInTheFile()
    {
        var model = await WriteMeshAsync(Fixture());

        var result = await BethesdaModelWorkflow.FidelityAsync(model, null, "glb", 1, null, null, memory: AmpleMemory(),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(ModelInfoStatus.Completed, result.Status);
        var writer = Assert.Single(result.Writers);
        Assert.Equal("glb", writer.Format);
        var rows = Assert.IsType<ModelFidelityReport>(writer.Fidelity).Rows;
        var primitive = new SceneElementRef(SceneElementKind.Primitive, 0, 0);
        for (var ordinal = 0; ordinal < Streams.Length; ordinal++)
        {
            var feature = Feature(ordinal);
            var row = Assert.Single(rows, candidate => candidate.FeatureId == feature);
            Assert.Equal(primitive, row.Target);
            Assert.Equal(ModelFidelityOutcome.Exact, row.Outcome);
            Assert.Equal(PreservedReason, row.ReasonCode);
        }

        Assert.Equal(Streams.Length,
            rows.Count(static candidate => candidate.FeatureId.StartsWith(FeaturePrefix, StringComparison.Ordinal)));
        Assert.DoesNotContain(rows, static candidate => candidate.ReasonCode == OmittedReason);

        var (root, _) = await ConvertToGlbAsync(model);
        var carried = root.GetProperty("extras").GetProperty("multitoolFidelity").GetProperty("rows").EnumerateArray()
            .ToList();
        for (var ordinal = 0; ordinal < Streams.Length; ordinal++)
        {
            var feature = Feature(ordinal);
            var row = Assert.Single(carried, candidate => candidate.GetProperty("featureId").GetString() == feature);
            var target = row.GetProperty("target");
            Assert.Equal(nameof(SceneElementKind.Primitive), target.GetProperty("kind").GetString());
            Assert.Equal(0, target.GetProperty("index").GetInt32());
            Assert.Equal(0, target.GetProperty("primitiveIndex").GetInt32());
            Assert.Equal(nameof(ModelFidelityOutcome.Exact), row.GetProperty("outcome").GetString());
            Assert.Equal(PreservedReason, row.GetProperty("reasonCode").GetString());
        }
    }

    /// <summary>
    ///     The standard quad (<see cref="StarfieldMeshTestBuilder.Quad" />) with <see cref="StoredColors" />,
    ///     <see cref="Slots" /> weight slots of <see cref="WeightPairs" /> and vertex 2's UV0 U set to positive
    ///     infinity, so the reader types all six streams.
    /// </summary>
    private static StarfieldMeshTestBuilder Fixture()
    {
        var builder = StarfieldMeshTestBuilder.Quad();
        builder.Colors = [.. StoredColors];
        builder.WeightsPerVertex = Slots;
        builder.Weights = [.. WeightPairs];
        builder.Uv0![2] = (StarfieldMeshTestBuilder.HalfInfinity, StarfieldMeshTestBuilder.HalfOne);
        return builder;
    }

    /// <summary>Writes the fixture's stream as <c>attributes.mesh</c> in the test's temporary directory.</summary>
    private async Task<string> WriteMeshAsync(StarfieldMeshTestBuilder builder)
    {
        var model = Path.Combine(_directory, Stem + ".mesh");
        await File.WriteAllBytesAsync(model, builder.Build(), TestContext.Current.CancellationToken);
        return model;
    }

    /// <summary>
    ///     Converts a loose <c>.mesh</c> to GLB through the model workflow and reads the written file back.
    /// </summary>
    private async Task<(JsonElement Root, byte[] Bin)> ConvertToGlbAsync(string model)
    {
        var result = await BethesdaModelWorkflow.ConvertAsync(model, null, Path.Combine(_directory, "out"),
            new ModelConvertOptions("glb"), null, null, memory: AmpleMemory(),
            cancellationToken: TestContext.Current.CancellationToken);

        var item = Assert.Single(result.Items);
        Assert.Equal(ModelItemOutcome.Converted, item.Outcome);
        var glb = Assert.IsType<string>(item.Item.OutputPath);
        var bytes = await File.ReadAllBytesAsync(glb, TestContext.Current.CancellationToken);
        return NifGlbBasisAndUnitsTests.ReadGlb(bytes);
    }

    /// <summary>The single primitive of the GLB's single mesh (the quad has no LOD list).</summary>
    private static JsonElement Primitive(JsonElement root)
    {
        var mesh = Assert.Single(root.GetProperty("meshes").EnumerateArray());
        return Assert.Single(mesh.GetProperty("primitives").EnumerateArray());
    }

    /// <summary>
    ///     An accessor's buffer view and that view's bytes in the GLB-embedded buffer 0. The accessor starts at the
    ///     view's first byte and the view is exactly count x byteStride bytes long, so the bytes are every row, padding
    ///     included.
    /// </summary>
    private static (JsonElement View, byte[] Rows) ViewRows(JsonElement root, byte[] bin, JsonElement accessor)
    {
        Assert.Equal(0, accessor.TryGetProperty("byteOffset", out var accessorOffset) ? accessorOffset.GetInt32() : 0);
        var view = root.GetProperty("bufferViews")[accessor.GetProperty("bufferView").GetInt32()];
        Assert.Equal(0, view.GetProperty("buffer").GetInt32());
        Assert.False(root.GetProperty("buffers")[0].TryGetProperty("uri", out _), "buffer 0 must be the BIN chunk");
        var length = view.GetProperty("byteLength").GetInt32();
        Assert.Equal(accessor.GetProperty("count").GetInt32() * view.GetProperty("byteStride").GetInt32(), length);
        var start = view.TryGetProperty("byteOffset", out var viewOffset) ? viewOffset.GetInt32() : 0;
        return (view, bin.AsSpan(start, length).ToArray());
    }

    /// <summary>
    ///     A FLOAT VEC4 accessor's tuples, read through its buffer view (honoring byteOffset on both and byteStride on
    ///     the view, as an attribute interleaved with others needs) from the GLB-embedded buffer 0.
    /// </summary>
    private static List<Vector4> FloatVec4Rows(JsonElement root, byte[] bin, JsonElement accessor)
    {
        Assert.Equal(Float, accessor.GetProperty("componentType").GetInt32());
        Assert.Equal("VEC4", accessor.GetProperty("type").GetString());
        var view = root.GetProperty("bufferViews")[accessor.GetProperty("bufferView").GetInt32()];
        Assert.Equal(0, view.GetProperty("buffer").GetInt32());
        var stride = view.TryGetProperty("byteStride", out var byteStride) ? byteStride.GetInt32() : 16;
        var start = (view.TryGetProperty("byteOffset", out var viewOffset) ? viewOffset.GetInt32() : 0) +
                    (accessor.TryGetProperty("byteOffset", out var accessorOffset) ? accessorOffset.GetInt32() : 0);
        var count = accessor.GetProperty("count").GetInt32();
        var rows = new List<Vector4>(count);
        for (var row = 0; row < count; row++)
        {
            var at = bin.AsSpan(start + row * stride);
            rows.Add(new Vector4(BinaryPrimitives.ReadSingleLittleEndian(at),
                BinaryPrimitives.ReadSingleLittleEndian(at[4..]), BinaryPrimitives.ReadSingleLittleEndian(at[8..]),
                BinaryPrimitives.ReadSingleLittleEndian(at[12..])));
        }

        return rows;
    }

    /// <summary>
    ///     Every stream's tuples in stream order, from what the builder wrote: UV0's half bits, U then V, as
    ///     little-endian u16 values; the stored colors relaid to R, G, B, A; then per slot the bone and the weight, one
    ///     little-endian u16 each.
    /// </summary>
    private static List<List<byte[]>> SourceTuples(StarfieldMeshTestBuilder builder)
    {
        var pairs = builder.Weights!;
        var slots = (int)builder.WeightsPerVertex;
        List<List<byte[]>> result =
        [
            [.. builder.Uv0!.Select(static uv => LittleEndian(uv.U).Concat(LittleEndian(uv.V)).ToArray())],
            [.. builder.Colors!.Select(static c => new[] { c.R, c.G, c.B, c.A })]
        ];
        for (var slot = 0; slot < slots; slot++)
        {
            List<byte[]> bones = [];
            List<byte[]> weights = [];
            for (var vertex = 0; vertex < VertexCount; vertex++)
            {
                var (bone, weight) = pairs[vertex * slots + slot];
                bones.Add(LittleEndian(bone));
                weights.Add(LittleEndian(weight));
            }

            result.Add(bones);
            result.Add(weights);
        }

        return result;
    }

    /// <summary>
    ///     Rows of <see cref="RowStride" /> bytes: each tuple's bytes, then zero bytes to the end of its row.
    /// </summary>
    private static byte[] Padded(List<byte[]> tuples)
    {
        var rows = new byte[tuples.Count * RowStride];
        for (var index = 0; index < tuples.Count; index++)
        {
            tuples[index].CopyTo(rows, index * RowStride);
        }

        return rows;
    }

    /// <summary>A u16 as its two little-endian bytes, the byte order of every Shared attribute stream.</summary>
    private static byte[] LittleEndian(ushort value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        return bytes;
    }

    /// <summary>The custom accessor name of output stream <paramref name="index" />.</summary>
    private static string AttributeName(int index)
    {
        return string.Create(CultureInfo.InvariantCulture, $"_MULTITOOL_ATTRIBUTE_{index}");
    }

    /// <summary>The fidelity feature of source stream <paramref name="ordinal" />.</summary>
    private static string Feature(int ordinal)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{FeaturePrefix}{ordinal}");
    }

    /// <summary>
    ///     Whether an attribute name is a glTF 2.0 standard semantic: POSITION, NORMAL, TANGENT, or TEXCOORD, COLOR,
    ///     JOINTS or WEIGHTS with a set index. An application-specific semantic starts with an underscore instead.
    /// </summary>
    private static bool IsStandardSemantic(string name)
    {
        return name is "POSITION" or "NORMAL" or "TANGENT" || Array.Exists(IndexedSemantics, prefix =>
            name.StartsWith(prefix, StringComparison.Ordinal) &&
            int.TryParse(name.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out _));
    }

    /// <summary>Slot <paramref name="slot" />'s bone stream: UInt16 x1, values as stored.</summary>
    private static ExpectedStream Bone(int slot)
    {
        return new ExpectedStream(SlotName(StarfieldMeshModelGeometry.BoneAttributePrefix, slot),
            StarfieldMeshModelGeometry.BoneSemantic, nameof(SceneAttributeComponentType.UInt16), Components: 1,
            Normalized: false, SourceByteStride: 2, ComponentType: UnsignedShort, AccessorType: "SCALAR",
            Evidence: null);
    }

    /// <summary>Slot <paramref name="slot" />'s weight stream: UInt16 x1 normalized, values as stored.</summary>
    private static ExpectedStream Weight(int slot)
    {
        return new ExpectedStream(SlotName(StarfieldMeshModelGeometry.WeightAttributePrefix, slot),
            StarfieldMeshModelGeometry.WeightSemantic, nameof(SceneAttributeComponentType.UInt16), Components: 1,
            Normalized: true, SourceByteStride: 2, ComponentType: UnsignedShort, AccessorType: "SCALAR",
            Evidence: null);
    }

    /// <summary>A per-slot stream name: the reader's prefix, then the slot number.</summary>
    private static string SlotName(string prefix, int slot)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{prefix}{slot}");
    }

    /// <summary>A gate whose every sample reports 64 GiB available, so admission never waits on the host.</summary>
    private static ModelMemoryGate AmpleMemory()
    {
        return new ModelMemoryGate(() => new ModelMemorySample(64L * 1024 * 1024 * 1024));
    }

    /// <summary>One source stream as the reader declares it, and the custom accessor it must become.</summary>
    /// <param name="Name">The stream name.</param>
    /// <param name="Semantic">The stream semantic.</param>
    /// <param name="SourceType">The source component type, as the descriptor names it.</param>
    /// <param name="Components">The components per tuple.</param>
    /// <param name="Normalized">Whether the integers are normalized, in the descriptor and on the accessor.</param>
    /// <param name="SourceByteStride">The tightly packed source tuple's size in bytes.</param>
    /// <param name="ComponentType">The accessor's glTF component type.</param>
    /// <param name="AccessorType">The accessor's glTF type.</param>
    /// <param name="Evidence">The color-space evidence, or null.</param>
    private sealed record ExpectedStream(string Name, string Semantic, string SourceType, int Components,
        bool Normalized, int SourceByteStride, int ComponentType, string AccessorType, string? Evidence);
}
