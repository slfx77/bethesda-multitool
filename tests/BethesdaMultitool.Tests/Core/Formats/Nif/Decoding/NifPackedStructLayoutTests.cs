using BethesdaMultitool.Core.Formats.Nif.Decoding;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Decoding.NifPackedStructTestSupport;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Decoding;

/// <summary>
///     The layout learned from element 0: its leaves tile the element in decoded order, it rebuilds the walker's own
///     decode of the element from the stored bytes, and it refuses an element of no byte, a reference leaf and a
///     prototype whose bits are not the bytes it is given.
/// </summary>
public sealed class NifPackedStructLayoutTests
{
    private const int EveryAttribute = BsVertexAttributes.Vertex | BsVertexAttributes.Uvs |
                                       BsVertexAttributes.Normals | BsVertexAttributes.Tangents |
                                       BsVertexAttributes.VertexColors | BsVertexAttributes.Skinned |
                                       BsVertexAttributes.EyeData;

    private static readonly byte[] OneRefIndex = [1, 0, 0, 0];

    /// <summary>
    ///     At each key, element 0's layout spans the stride nif.xml's fields give, its leaves are contiguous from byte 0,
    ///     and it rebuilds element 0 and element 1 exactly as the walker decoded them.
    /// </summary>
    [Theory]
    [InlineData(100u)]
    [InlineData(130u)]
    [InlineData(155u)]
    public void Layout_TilesTheElement_AndRebuildsTheWalkerDecode(uint bsVersion)
    {
        var bytes = Scene(bsVersion, EveryAttribute, 2, 11);
        var block = OpenGeneric(bytes).Decode(ShapeBlock, NifDecodeMode.Strict);
        var items = block.Root.Get<NifArrayValue>("Vertex Data").Items;
        var span = Assert.Single(block.Spans, field => field.Path == "Vertex Data");
        var stride = Stride(bsVersion, EveryAttribute);
        Assert.Equal(2 * stride, span.Length);

        var element0 = bytes.AsSpan(span.Offset, stride);
        var layout = NifPackedStructLayout.TryCreate(Assert.IsType<NifStructValue>(items[0]), element0);

        Assert.NotNull(layout);
        Assert.Equal(stride, layout.Stride);
        var next = 0;
        foreach (var leaf in layout.Leaves)
        {
            Assert.Equal(next, leaf.Offset);
            next += leaf.Width;
        }

        Assert.Equal(stride, next);
        Assert.Null(FirstDifference(items[0], layout.Materialize(element0), "Vertex Data[0]"));
        Assert.Null(FirstDifference(items[1], layout.Materialize(bytes.AsSpan(span.Offset + stride, stride)),
            "Vertex Data[1]"));
    }

    /// <summary>An element of no byte, a reference leaf and bytes that disagree with the decoded bits are refused.</summary>
    [Fact]
    public void Layout_Refuses_WhatItCannotRebuild()
    {
        Assert.Null(NifPackedStructLayout.TryCreate(new NifStructValue("BSVertexData", []), []));

        var reference = new NifStructValue("Probe", [new NifField("Link", 0, 0, new NifRefValue("Ref", 1, null))]);
        Assert.Null(NifPackedStructLayout.TryCreate(reference, OneRefIndex));

        var bytes = Scene(155, EveryAttribute, 2, 12);
        var block = OpenGeneric(bytes).Decode(ShapeBlock, NifDecodeMode.Strict);
        var prototype = Assert.IsType<NifStructValue>(block.Root.Get<NifArrayValue>("Vertex Data").Items[0]);
        var span = Assert.Single(block.Spans, field => field.Path == "Vertex Data");
        var element0 = bytes.AsSpan(span.Offset, Stride(155, EveryAttribute)).ToArray();

        Assert.NotNull(NifPackedStructLayout.TryCreate(prototype, element0));
        element0[^1] ^= 0x01;
        Assert.Null(NifPackedStructLayout.TryCreate(prototype, element0));
        Assert.Null(NifPackedStructLayout.TryCreate(prototype, element0.AsSpan(0, element0.Length - 1)));
    }
}
