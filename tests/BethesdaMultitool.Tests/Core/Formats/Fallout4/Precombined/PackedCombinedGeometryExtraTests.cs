using System.Numerics;
using BethesdaMultitool.Core.Formats.Fallout4.Precombined;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout4.Precombined;

/// <summary>
///     The typed view of BSPackedCombinedSharedGeomDataExtra over the strict nif.xml decoder (FO4-PRECOMBINE R9 steps 1
///     and 2; F1 at BS 130, nif.xml:18710-18726). Every fixture is laid out field by field by
///     <see cref="NifK6Fallout4Fixtures.PackedExtra" />, never through NifSchema.
/// </summary>
public sealed class PackedCombinedGeometryExtraTests
{
    // A rotation whose nine floats all differ, in Matrix33 FILE order: F row c = f[3c .. 3c + 2] (F2).
    private static readonly float[] Distinct = [0.11f, 0.12f, 0.13f, 0.21f, 0.22f, 0.23f, 0.31f, 0.32f, 0.33f];

    private static readonly ulong ObjectDesc = NifK6Fallout4Fixtures.Descriptor(NifK6Fallout4Fixtures.StaticAttributes);

    private static readonly int ShapeAttributes =
        NifK6Fallout4Fixtures.StaticAttributes | NifK6Fallout4Fixtures.FullPrecisionBit;

    /// <summary>
    ///     Test 10. Two objects with two and one instances, prims (2, 1, 0) and (1, 0, 3), and a rotation whose nine floats
    ///     all differ: every field reads, and each Transform holds its floats in file order. Near miss: reading the
    ///     Matrix33 by nif.xml's element names as rows (m11, m12, m13 = fields 0, 3, 6) gives the transpose, which fails
    ///     the pin.
    /// </summary>
    [Fact]
    public void Extra_ReadsTheDecodedBlockInFieldOrder()
    {
        var nif = NifK6Fallout4Fixtures.PrecombinedScene([TestShape()]);
        var block = Decode(nif, NifK6Fallout4Fixtures.PrecombinedExtraBlock(1, 0), NifDecodeMode.Strict);

        Assert.True(PackedCombinedGeometryExtra.TryRead(block, out var extra, out var refusal), refusal);
        Assert.Null(refusal);
        Assert.Equal(NifK6Fallout4Fixtures.Descriptor(ShapeAttributes), extra.VertexDesc);
        Assert.Equal(11u, extra.TotalVertices);
        Assert.Equal(10u, extra.TotalPrimitives);
        Assert.Equal(0x11111111u, extra.UnknownFlags1);
        Assert.Equal(0x22222222u, extra.UnknownFlags2);
        Assert.Equal(2, extra.Objects.Count);

        var first = extra.Objects[0];
        Assert.Equal(0xDDF19A67u, first.FileHash);
        Assert.Equal(0x100u, first.Offset);
        Assert.Equal(4, first.Vertices);
        Assert.Equal(3u, first.DiscardedLodLevels);
        Assert.Equal([2, 1, 0], first.Primitives);
        Assert.Equal([0, 6, 9], first.IndexOffsets);
        Assert.Equal(ObjectDesc, first.VertexDesc);
        Assert.True(first.IsNearBearing);
        Assert.False(first.IsFarOnly);
        Assert.Equal(2, first.Instances.Length);
        Assert.Equal(0.5f, first.Instances[0].LookupScale);
        Assert.Equal([.. Distinct, 10f, 20f, 30f, 1.5f], first.Instances[0].Transform.ToArray());
        Assert.Equal(PackedInstanceTransform.Create(Distinct, new Vector3(10f, 20f, 30f), 1.5f),
            first.Instances[0].Transform);
        Assert.Equal(new Vector3(10f, 20f, 30f), first.Instances[0].Transform.Translation);
        Assert.Equal(1.5f, first.Instances[0].Transform.Scale);
        Assert.Equal(new Vector4(1f, 2f, 3f, 4f), first.Instances[0].Bound);
        Assert.Equal(0.25f, first.Instances[1].LookupScale);
        Assert.Equal([.. NifK6Fallout4Fixtures.Identity, -5f, 6f, -7f, 1f], first.Instances[1].Transform.ToArray());
        Assert.Equal(new Vector4(5f, 6f, 7f, 8f), first.Instances[1].Bound);

        // Near miss: the transpose (nif.xml's element names read as rows) is another transform.
        float[] transposed = [0.11f, 0.21f, 0.31f, 0.12f, 0.22f, 0.32f, 0.13f, 0.23f, 0.33f];
        Assert.NotEqual(PackedInstanceTransform.Create(transposed, new Vector3(10f, 20f, 30f), 1.5f),
            first.Instances[0].Transform);
        Assert.Equal(0.12f, first.Instances[0].Transform[1]);

        var second = extra.Objects[1];
        Assert.Equal(0x2088054Du, second.FileHash);
        Assert.Equal(0x200u, second.Offset);
        Assert.Equal(3, second.Vertices);
        Assert.Equal(1u, second.DiscardedLodLevels);
        Assert.Equal([1, 0, 3], second.Primitives);
        Assert.Equal([0, 3, 3], second.IndexOffsets);
        Assert.True(second.IsNearBearing);
        Assert.False(second.IsFarOnly);
        var instance = Assert.Single(second.Instances);
        Assert.Equal(1f, instance.LookupScale);
        Assert.Equal([.. NifK6Fallout4Fixtures.QuarterTurnAboutZ, 100f, 200f, 300f, 2f], instance.Transform.ToArray());
        Assert.Equal(new Vector4(9f, 10f, 11f, 12f), instance.Bound);
    }

    /// <summary>
    ///     Test 11. A block two bytes short of its extra (the last object's Vertex Desc cut) does not decode: the strict
    ///     decode throws and the tolerant block is refused as incomplete. Near miss: the exact block reads. A block of
    ///     another type is refused by name.
    /// </summary>
    [Fact]
    public void Extra_RefusesAnIncompleteBlock()
    {
        var writer = new NifTestBlockWriter(false);
        NifK6Fallout4Fixtures.PackedExtra(writer, TestShape());
        var body = writer.ToArray();

        var exact = LoneExtra(body);
        Assert.True(PackedCombinedGeometryExtra.TryRead(Decode(exact, 0, NifDecodeMode.Strict), out var extra,
            out var refusal), refusal);
        Assert.Equal(2, extra.Objects.Count);

        var shortNif = LoneExtra(body[..^2]);
        Assert.Throws<NifDecodeException>(() => Decode(shortNif, 0, NifDecodeMode.Strict));
        var tolerant = Decode(shortNif, 0, NifDecodeMode.Tolerant);
        Assert.False(tolerant.IsComplete);
        Assert.False(PackedCombinedGeometryExtra.TryRead(tolerant, out var refused, out var reason));
        Assert.Null(refused);
        Assert.Contains("incomplete", reason, StringComparison.Ordinal);

        var scene = NifK6Fallout4Fixtures.PrecombinedScene([TestShape()]);
        var shape = Decode(scene, NifK6Fallout4Fixtures.PrecombinedShapeBlock(0), NifDecodeMode.Strict);
        Assert.False(PackedCombinedGeometryExtra.TryRead(shape, out _, out var wrongType));
        Assert.Contains("BSMeshLODTriShape", wrongType, StringComparison.Ordinal);
    }

    /// <summary>
    ///     R9b compares stored transforms bit for bit: +0 and -0 differ (float equality would call them equal) and a
    ///     NaN equals the same NaN (float equality never would); equal bits hash alike.
    /// </summary>
    [Fact]
    public void Transform_ComparesByBitPattern()
    {
        var zero = PackedInstanceTransform.Create(NifK6Fallout4Fixtures.Identity, new Vector3(0f, 1f, 2f), 1f);
        var negativeZero = PackedInstanceTransform.Create(NifK6Fallout4Fixtures.Identity, new Vector3(-0f, 1f, 2f), 1f);
        Assert.NotEqual(zero, negativeZero);
        Assert.Equal(zero.Translation, negativeZero.Translation);

        var nan = PackedInstanceTransform.Create(NifK6Fallout4Fixtures.Identity, new Vector3(float.NaN, 1f, 2f), 1f);
        var sameNan = PackedInstanceTransform.Create(NifK6Fallout4Fixtures.Identity, new Vector3(float.NaN, 1f, 2f), 1f);
        Assert.Equal(nan, sameNan);
        Assert.Equal(nan.GetHashCode(), sameNan.GetHashCode());
        Assert.True(nan == sameNan);
        Assert.True(float.IsNaN(nan.Translation.X));

        var set = new HashSet<PackedInstanceTransform> { zero };
        Assert.Contains(PackedInstanceTransform.Create(NifK6Fallout4Fixtures.Identity, new Vector3(0f, 1f, 2f), 1f),
            set);
        Assert.DoesNotContain(negativeZero, set);
        Assert.Throws<ArgumentException>(() => new PackedInstanceTransform(new float[12]));
    }

    /// <summary>The shape of tests 10 and 11 (the totals are the instance-weighted sums: 4 x 2 + 3 = 11 vertices).</summary>
    private static NifK6PrecombinedShape TestShape()
    {
        var first = new NifK6PrecombinedObject(0xDDF19A67, 0x100, 4, 3, (2, 1, 0), (0, 6, 9),
        [
            new NifK6PrecombinedInstance(0.5f, Distinct, (10f, 20f, 30f), 1.5f, (1f, 2f, 3f, 4f)),
            new NifK6PrecombinedInstance(0.25f, NifK6Fallout4Fixtures.Identity, (-5f, 6f, -7f), 1f, (5f, 6f, 7f, 8f))
        ], ObjectDesc);
        var second = new NifK6PrecombinedObject(0x2088054D, 0x200, 3, 1, (1, 0, 3), (0, 3, 3),
        [
            new NifK6PrecombinedInstance(1f, NifK6Fallout4Fixtures.QuarterTurnAboutZ, (100f, 200f, 300f), 2f,
                (9f, 10f, 11f, 12f))
        ], ObjectDesc);
        return new NifK6PrecombinedShape("BSMeshLODTriShape", ShapeAttributes, (0f, 0f, 0f),
            NifK6Fallout4Fixtures.Identity, 1f, 10, 11, (5, 2, 3), [first, second], 0x11111111, 0x22222222);
    }

    private static byte[] LoneExtra(byte[] body)
    {
        var builder = new NifTestFileBuilder(false, 130, 12);
        builder.AddBlock(PackedCombinedGeometryExtra.BlockType, w => w.Bytes(body));
        return builder.Build();
    }

    private static NifDecodedBlock Decode(byte[] nif, int block, NifDecodeMode mode)
    {
        var info = NifParser.Parse(nif) ?? throw new InvalidDataException("the fixture's NIF header does not read");
        return new NifBlockDecoder(NifSchema.LoadEmbedded(), info, nif).Decode(block, mode);
    }
}
