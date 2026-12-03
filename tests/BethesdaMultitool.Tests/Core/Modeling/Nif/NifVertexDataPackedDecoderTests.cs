using System.Buffers.Binary;
using System.Globalization;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Formats.Nif.Decoding;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Decoding.NifPackedStructTestSupport;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;
using PackedStruct = BethesdaMultitool.Tests.Core.Formats.Nif.Decoding.NifPackedStructTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     The packed vertex decoder fills the streams the element-by-element decoder fills from the generic tree, bit for
///     bit, for every attribute setting at the Skyrim SE, Fallout 4 and Fallout 76 keys: positions, bitangent X and
///     vectors, normals, tangents, texture coordinates, colors, eye data, the kept lanes and the skin-lane facts, also
///     across the 4,096-vertex chunks. Control: one changed UV half differs in exactly its own entry. A non-finite half
///     position refuses the file with the same message from both decoders, and the finite twin reads. The reader's
///     dispatch is held to the column decoder by the bytes it allocates.
/// </summary>
public sealed class NifVertexDataPackedDecoderTests
{
    private const int StaticAttributes = BsVertexAttributes.Vertex | BsVertexAttributes.Uvs |
                                         BsVertexAttributes.Normals | BsVertexAttributes.Tangents;

    /// <summary>Every attribute but Full_Precision: skinned, with colors and eye data.</summary>
    private const int RichAttributes = StaticAttributes | BsVertexAttributes.VertexColors |
                                       BsVertexAttributes.Skinned | BsVertexAttributes.EyeData;

    /// <summary>Every attribute setting, with a seeded payload of five vertices (finite and non-finite mixed).</summary>
    [Theory]
    [InlineData(100u)]
    [InlineData(130u)]
    [InlineData(155u)]
    public void PackedStreams_EqualTheTreeStreams(uint bsVersion)
    {
        var token = TestContext.Current.CancellationToken;
        for (var setting = 0; setting < 256; setting++)
        {
            var attributes = Attributes(setting);
            if (Stride(bsVersion, attributes) == 0)
            {
                continue;
            }

            var packedScene = PackedStruct.Scene(bsVersion, attributes, 5, setting);
            var (tree, packed) = BothStreams(packedScene, bsVersion, attributes, token);
            AssertSameStreams(tree, packed);
        }
    }

    /// <summary>
    ///     8,193 skinned vertices with colors and eye data fill two 4,096-vertex chunks and a one-vertex tail: the weight
    ///     counts come from the chunk scratch at the Skyrim SE key and from the kept lanes at the Fallout 76 key.
    /// </summary>
    [Theory]
    [InlineData(100u)]
    [InlineData(155u)]
    public void ChunkBoundaries_EqualTheTreeStreams(uint bsVersion)
    {
        var token = TestContext.Current.CancellationToken;
        var packedScene = PackedStruct.Scene(bsVersion, RichAttributes, 8193, 24);
        var (tree, packed) = BothStreams(packedScene, bsVersion, RichAttributes, token);
        AssertSameStreams(tree, packed);
    }

    /// <summary>
    ///     The reader's dispatch sends a packed array to the column decoder: the streams of 20,000 packed vertices are
    ///     decoded with under 256 bytes allocated a vertex (the streams themselves take at most 96), where rebuilding each
    ///     vertex's tree for the vertex-by-vertex decoder takes about 1.5 KB. A bound on allocated bytes, not a timing.
    /// </summary>
    [Theory]
    [InlineData(100u)]
    [InlineData(155u)]
    public void PackedDispatch_AllocatesOnlyTheStreams(uint bsVersion)
    {
        const int vertices = 20_000;
        var token = TestContext.Current.CancellationToken;
        var fallout4 = bsVersion >= 130;
        var packedScene = PackedStruct.Scene(bsVersion, RichAttributes, vertices, 25);
        var block = OpenPacked(packedScene).Decode(ShapeBlock, NifDecodeMode.Strict);
        var vertexData = block.Root.Get<NifArrayValue>("Vertex Data");
        Assert.IsType<NifPackedStructArray>(vertexData.Items);
        _ = NifSkyrimSeShapeData.DecodeStreams(block, vertexData, RichAttributes, fallout4, token);

        var before = GC.GetAllocatedBytesForCurrentThread();
        var streams = NifSkyrimSeShapeData.DecodeStreams(block, vertexData, RichAttributes, fallout4, token);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(vertices, streams.Count);
        Assert.True(allocated < 256L * vertices,
            string.Create(CultureInfo.InvariantCulture, $"{allocated:N0} bytes allocated for {vertices:N0} vertices."));
    }

    /// <summary>
    ///     Control: vertex 2's stored UV v replaced by another half differs from the tree decode in exactly
    ///     <c>TexCoords[5]</c>, and every other stream stays equal.
    /// </summary>
    [Fact]
    public void Control_OneChangedUv_DiffersInItsOwnEntry()
    {
        var token = TestContext.Current.CancellationToken;
        var bytes = PackedStruct.Scene(155, StaticAttributes, 5, 21, finite: true);
        var generic = OpenGeneric(bytes).Decode(ShapeBlock, NifDecodeMode.Strict);
        var block = OpenPacked(bytes).Decode(ShapeBlock, NifDecodeMode.Strict);
        var packed = Assert.IsType<NifPackedStructArray>(block.Root.Get<NifArrayValue>("Vertex Data").Items);
        var uvV = NifPackedStructDecodeTests.Node(packed.Layout, "UV", "v");
        var changed = packed.Bytes.ToArray();
        var at = 2 * packed.Layout.Stride + uvV.Offset;
        var replacement = BinaryPrimitives.ReadUInt16LittleEndian(changed.AsSpan(at, 2)) ==
                          BitConverter.HalfToUInt16Bits((Half)0.5f)
            ? (Half)0.25f
            : (Half)0.5f;
        BinaryPrimitives.WriteUInt16LittleEndian(changed.AsSpan(at, 2), BitConverter.HalfToUInt16Bits(replacement));

        var tree = NifVertexDataTreeDecoder.Decode(generic, generic.Root.Get<NifArrayValue>("Vertex Data"),
            StaticAttributes, true, token);
        var mutated = NifVertexDataPackedDecoder.Decode(block,
            new NifPackedStructArray(packed.Layout, changed, packed.Count), StaticAttributes, true, token);

        var expected = tree.TexCoords!;
        var actual = mutated.TexCoords!;
        var differing = Enumerable.Range(0, expected.Length)
            .Where(i => BitConverter.SingleToUInt32Bits(expected[i]) != BitConverter.SingleToUInt32Bits(actual[i]))
            .ToList();
        Assert.Equal(5, Assert.Single(differing));
        Assert.Equal((float)replacement, actual[5]);
        AssertSameFloats(tree.Positions, mutated.Positions, "Positions");
        AssertSameFloats(tree.Normals, mutated.Normals, "Normals");
        AssertSameFloats(tree.BitangentVectors, mutated.BitangentVectors, "BitangentVectors");
    }

    /// <summary>
    ///     A non-finite stored half position (vertex 1's x is +infinity) refuses the file through the reader with the
    ///     corrupt-input message, which both decoders' streams produce alike. Control: the finite twin reads its six
    ///     vertices (two triangles).
    /// </summary>
    [Fact]
    public void NonFiniteHalfPosition_Refuses()
    {
        var token = TestContext.Current.CancellationToken;
        const string expected = "NIF block 1 (BSTriShape), field 'Vertex Data' element 1 component 0: the value " +
                                "0x7F800000 is not finite.";
        var bytes = PackedStruct.Scene(155, StaticAttributes, 6, 22, finite: true, editVertex: (v, vertex) =>
        {
            if (v == 1)
            {
                vertex[0] = 0x00;
                vertex[1] = 0x7C;
            }
        });

        var error = Assert.Throws<InvalidDataException>(() => Read(bytes));
        Assert.Equal(expected, error.Message);
        var (tree, packed) = BothStreams(bytes, 155, StaticAttributes, token);
        var block = OpenPacked(bytes).Decode(ShapeBlock, NifDecodeMode.Strict);
        Assert.Equal(expected, Assert.Throws<InvalidDataException>(() =>
            NifVertexDataStreams.RequireFinitePositions(block, block, tree)).Message);
        Assert.Equal(expected, Assert.Throws<InvalidDataException>(() =>
            NifVertexDataStreams.RequireFinitePositions(block, block, packed)).Message);

        var twin = PackedStruct.Scene(155, StaticAttributes, 6, 22, finite: true);
        Assert.Equal(6, PrimitiveOf(Read(twin).Document, "Shape").Vertices.Count);
    }

    /// <summary>
    ///     The tree decoder's streams from the generic decode and the packed decoder's from the production decode of the
    ///     same shape.
    /// </summary>
    internal static (NifVertexDataStreams Tree, NifVertexDataStreams Packed) BothStreams(byte[] bytes,
        uint bsVersion, int attributes, CancellationToken token)
    {
        var fallout4 = bsVersion >= 130;
        var generic = OpenGeneric(bytes).Decode(ShapeBlock, NifDecodeMode.Strict);
        var production = OpenPacked(bytes).Decode(ShapeBlock, NifDecodeMode.Strict);
        var packed = Assert.IsType<NifPackedStructArray>(production.Root.Get<NifArrayValue>("Vertex Data").Items);
        var tree = NifVertexDataTreeDecoder.Decode(generic, generic.Root.Get<NifArrayValue>("Vertex Data"), attributes,
            fallout4, token);
        return (tree, NifVertexDataPackedDecoder.Decode(production, packed, attributes, fallout4, token));
    }

    /// <summary>Every stream of two decodes equal bit for bit, and the skin-lane facts equal as JSON.</summary>
    internal static void AssertSameStreams(NifVertexDataStreams expected, NifVertexDataStreams actual)
    {
        Assert.Equal(expected.Count, actual.Count);
        AssertSameFloats(expected.Positions, actual.Positions, "Positions");
        AssertSameFloats(expected.BitangentX, actual.BitangentX, "BitangentX");
        AssertSameFloats(expected.Normals, actual.Normals, "Normals");
        AssertSameFloats(expected.BitangentYz, actual.BitangentYz, "BitangentYz");
        AssertSameFloats(expected.Tangents, actual.Tangents, "Tangents");
        AssertSameFloats(expected.BitangentVectors, actual.BitangentVectors, "BitangentVectors");
        AssertSameFloats(expected.TexCoords, actual.TexCoords, "TexCoords");
        AssertSameFloats(expected.EyeData, actual.EyeData, "EyeData");
        AssertSameFloats(expected.LaneWeights, actual.LaneWeights, "LaneWeights");
        Assert.Equal(expected.Colors, actual.Colors);
        Assert.Equal(expected.LaneBones, actual.LaneBones);
        Assert.Equal(expected.Lanes is null, actual.Lanes is null);
        Assert.Equal(expected.SkinLanes.ToJsonString(), actual.SkinLanes.ToJsonString());
        Assert.Equal(expected.PositionField, actual.PositionField);
    }

    private static void AssertSameFloats(float[]? expected, float[]? actual, string stream)
    {
        if (expected is null)
        {
            Assert.True(actual is null, $"{stream}: only the packed decode has it.");
            return;
        }

        Assert.True(actual is not null, $"{stream}: only the tree decode has it.");
        Assert.Equal(expected.Length, actual.Length);
        Assert.True(MemoryMarshal.Cast<float, uint>(expected.AsSpan()).SequenceEqual(
            MemoryMarshal.Cast<float, uint>(actual.AsSpan())), $"{stream}: the bits differ.");
    }
}
