using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Decoding.NifPackedStructTestSupport;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Decoding;

/// <summary>
///     A packed BSVertexData or BSVertexDataSSE array decodes to the tree the element-by-element walker builds for the
///     same bytes, at the Skyrim SE, Fallout 4 and Fallout 76 keys and for every setting of the eight attribute bits the
///     structs read (Vertex, UVs, Normals, Tangents, Vertex_Colors, Skinned, Eye_Data, Full_Precision): the same value
///     tree (kinds, type names, field names, ordinals, declaration indices, widths and bits), spans, consumed bytes,
///     failures and problems, and the same native-state JSON and digest. Faults inside a vertex run are the generic
///     walker's own, and a big-endian run is never packed. The comparer is shown to name a one-byte change.
/// </summary>
public sealed class NifPackedStructDecodeTests
{
    /// <summary>
    ///     Every attribute setting, with seeded payloads that mix finite values, signed zeros, infinities and NaN payloads:
    ///     the decodes agree, the array is packed exactly when it holds two or more elements of at least one byte, and the
    ///     native-state JSON and SHA-256 of the block's fields agree.
    /// </summary>
    [Theory]
    [InlineData(100u, 1)]
    [InlineData(100u, 5)]
    [InlineData(130u, 1)]
    [InlineData(130u, 5)]
    [InlineData(155u, 1)]
    [InlineData(155u, 5)]
    public void EveryAttributeSet_DecodesTheGenericTree(uint bsVersion, int vertices)
    {
        for (var setting = 0; setting < 256; setting++)
        {
            var attributes = Attributes(setting);
            var bytes = Scene(bsVersion, attributes, vertices, setting);
            var generic = OpenGeneric(bytes).Decode(ShapeBlock, NifDecodeMode.Tolerant);
            var packed = OpenPacked(bytes).Decode(ShapeBlock, NifDecodeMode.Tolerant);

            if (Stride(bsVersion, attributes) == 0 && !generic.IsComplete)
            {
                // A vertex of no attribute is zero bytes: the walker refuses an element of it, and the packed
                // reader, which must decode exactly as the walker does, refuses it with the same words.
                Assert.False(packed.IsComplete, $"attributes 0x{attributes:X3}: the packed decode completed");
                Assert.Equal(generic.Failure?.Message, packed.Failure?.Message);
                continue;
            }

            Assert.True(generic.IsComplete, $"attributes 0x{attributes:X3}: {generic.Failure?.Message}");
            AssertSameBlock(generic, packed);
            var items = packed.Root.Get<NifArrayValue>("Vertex Data").Items;
            Assert.Equal(vertices >= 2 && Stride(bsVersion, attributes) > 0, items is NifPackedStructArray);
            Assert.Equal(NifModelNativeValues.ToJson(generic.Root)!.ToJsonString(),
                NifModelNativeValues.ToJson(packed.Root)!.ToJsonString());
            Assert.Equal(NifModelNativeValues.Sha256(generic.Root), NifModelNativeValues.Sha256(packed.Root));
        }
    }

    /// <summary>
    ///     Control: the comparer names a one-byte change. Element 2's Normal.y byte flipped in a packed array built over
    ///     the same layout differs at exactly <c>Vertex Data[2].Normal.y</c>, and the unchanged array does not differ.
    /// </summary>
    [Fact]
    public void Control_OneChangedByte_IsNamed()
    {
        const int attributes = BsVertexAttributes.Vertex | BsVertexAttributes.Uvs | BsVertexAttributes.Normals |
                               BsVertexAttributes.Tangents;
        var bytes = Scene(155, attributes, 5, 7);
        var generic = OpenGeneric(bytes).Decode(ShapeBlock, NifDecodeMode.Strict).Root.Get("Vertex Data");
        var packedValue = OpenPacked(bytes).Decode(ShapeBlock, NifDecodeMode.Strict).Root.Get("Vertex Data");
        var packed = Assert.IsType<NifPackedStructArray>(Assert.IsType<NifArrayValue>(packedValue).Items);
        var y = Node(packed.Layout, "Normal", "y");

        var changed = packed.Bytes.ToArray();
        changed[2 * packed.Layout.Stride + y.Offset] ^= 0x01;
        var tampered = new NifArrayValue("BSVertexData", new NifPackedStructArray(packed.Layout, changed, 5), false);

        Assert.Null(FirstDifference(generic, packedValue, "Vertex Data"));
        var difference = FirstDifference(generic, tampered, "Vertex Data");
        Assert.NotNull(difference);
        Assert.StartsWith("Vertex Data[2].Normal.y: ", difference, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A vertex run cut short by 1 to 2 x stride bytes is refused at the walker's own element, field and offset: the
    ///     packed path declines the short run and the walker decodes on. The element named is the first one the remaining
    ///     bytes cannot hold, floor((5 x stride - cut) / stride): 4 for a cut of up to one stride, 3 beyond it, computed
    ///     here from the stride alone.
    /// </summary>
    [Theory]
    [InlineData(100u)]
    [InlineData(130u)]
    [InlineData(155u)]
    public void Faults_ShortRun_AreTheGenericFaults(uint bsVersion)
    {
        const int attributes = BsVertexAttributes.Vertex | BsVertexAttributes.Uvs | BsVertexAttributes.Normals |
                               BsVertexAttributes.Tangents | BsVertexAttributes.Skinned;
        var stride = Stride(bsVersion, attributes);
        for (var cut = 1; cut <= 2 * stride; cut++)
        {
            var bytes = Scene(bsVersion, attributes, 5, cut, truncateBy: cut);
            var generic = OpenGeneric(bytes).Decode(ShapeBlock, NifDecodeMode.Tolerant);
            var packed = OpenPacked(bytes).Decode(ShapeBlock, NifDecodeMode.Tolerant);

            var failure = Assert.IsType<NifDecodeFailure>(generic.Failure);
            AssertSameBlock(generic, packed);
            Assert.Equal(NifDecodeFailureKind.Data, failure.Kind);
            Assert.StartsWith($"Vertex Data[{(5 * stride - cut) / stride}].", failure.FieldPath,
                StringComparison.Ordinal);
            Assert.Throws<NifDecodeException>(() => OpenPacked(bytes).Decode(ShapeBlock, NifDecodeMode.Strict));
        }
    }

    /// <summary>
    ///     A vertex that stores bytes its attributes do not name (K6's trailing bytes) desynchronizes the block the same
    ///     way on both paths, and both report the same failure.
    /// </summary>
    [Fact]
    public void Faults_TrailingVertexBytes_AreTheGenericFaults()
    {
        var bytes = NifK6Fallout4Fixtures.Scene(trailingVertexBytes: 2);
        var generic = OpenGeneric(bytes).Decode(NifK6Fallout4Fixtures.ShapeBlock, NifDecodeMode.Tolerant);
        var packed = OpenPacked(bytes).Decode(NifK6Fallout4Fixtures.ShapeBlock, NifDecodeMode.Tolerant);

        Assert.NotNull(generic.Failure);
        AssertSameBlock(generic, packed);
    }

    /// <summary>
    ///     The Skyrim SE NiSkinPartition's own Vertex Data (BSVertexDataSSE, four vertices) packs and decodes to the
    ///     generic tree; so does a skinned Fallout 76 shape's (Bone Weights as four halves, Bone Indices as bytes).
    /// </summary>
    [Fact]
    public void SkinPartitionAndSkinnedShapeRuns_DecodeTheGenericTree()
    {
        var partitionScene = NifK5SkyrimSeFixtures.SkinnedScene();
        var generic = OpenGeneric(partitionScene).Decode(5, NifDecodeMode.Strict);
        var packed = OpenPacked(partitionScene).Decode(5, NifDecodeMode.Strict);
        AssertSameBlock(generic, packed);
        Assert.IsType<NifPackedStructArray>(packed.Root.Get<NifArrayValue>("Vertex Data").Items);

        var skinnedScene = NifK7Fallout76Fixtures.SkinnedScene();
        var skinnedGeneric = OpenGeneric(skinnedScene).Decode(NifK7Fallout76Fixtures.SkinnedShapeBlock,
            NifDecodeMode.Strict);
        var skinnedPacked = OpenPacked(skinnedScene).Decode(NifK7Fallout76Fixtures.SkinnedShapeBlock,
            NifDecodeMode.Strict);
        AssertSameBlock(skinnedGeneric, skinnedPacked);
        Assert.IsType<NifPackedStructArray>(skinnedPacked.Root.Get<NifArrayValue>("Vertex Data").Items);
    }

    /// <summary>
    ///     A big-endian file is never packed. Vertex 0 is all zeros, so its leaves read the same in either byte order and
    ///     would pass the layout's self-check; the run still decodes element by element, to the generic tree, and the
    ///     other vertices keep their big-endian values.
    /// </summary>
    [Fact]
    public void BigEndianRun_IsNotPacked()
    {
        const int attributes = BsVertexAttributes.Vertex | BsVertexAttributes.Uvs | BsVertexAttributes.Normals |
                               BsVertexAttributes.Tangents;
        var bytes = Scene(155, attributes, 5, 8, bigEndian: true, editVertex: (v, vertex) =>
        {
            if (v == 0)
            {
                Array.Clear(vertex);
            }
        });
        var generic = OpenGeneric(bytes).Decode(ShapeBlock, NifDecodeMode.Strict);
        var packed = OpenPacked(bytes).Decode(ShapeBlock, NifDecodeMode.Strict);

        AssertSameBlock(generic, packed);
        var items = packed.Root.Get<NifArrayValue>("Vertex Data").Items;
        Assert.Equal(5, items.Count);
        Assert.IsNotType<NifPackedStructArray>(items);
    }

    /// <summary>A shape with Data Size above 0 and no vertex decodes an empty, unpacked array on both paths.</summary>
    [Fact]
    public void EmptyRun_IsTheGenericEmptyArray()
    {
        var bytes = Scene(155, BsVertexAttributes.Vertex | BsVertexAttributes.Uvs, 0, 1);
        var generic = OpenGeneric(bytes).Decode(ShapeBlock, NifDecodeMode.Strict);
        var packed = OpenPacked(bytes).Decode(ShapeBlock, NifDecodeMode.Strict);

        AssertSameBlock(generic, packed);
        var items = packed.Root.Get<NifArrayValue>("Vertex Data").Items;
        Assert.Empty(items);
        Assert.IsNotType<NifPackedStructArray>(items);
    }

    /// <summary>A node of a layout by field path (each step ordinal 0).</summary>
    internal static NifPackedStructNode Node(NifPackedStructLayout layout, params string[] path)
    {
        var node = layout.Root;
        foreach (var name in path)
        {
            Assert.True(node.TryGetField(name, out var child), $"The layout has no field '{name}'.");
            node = child;
        }

        return node;
    }
}
