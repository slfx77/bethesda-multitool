using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Decoding;

/// <summary>
///     Shared plumbing for the packed struct array tests: hand-laid BSTriShape scenes at the Skyrim SE (BS 100),
///     Fallout 4 (BS 130) and Fallout 76 (BS 155) keys with any attribute set, the two decoders compared (the production
///     one, which packs, and one built with <see cref="NifPackedStructAdmission.None" />, which decodes every element on
///     its own), and a deep comparer of decoded value trees that names the first difference.
/// </summary>
/// <remarks>
///     The vertex bytes are transcribed from nif.xml without NifSchema: BSVertexDataSSE below BS 130 (a Vector3 position
///     with a float Bitangent X, or an unused uint, when Vertex is set), BSVertexData from BS 130 (the same when
///     Full_Precision is set, else a HalfVector3 with a half Bitangent X or an unused ushort), then the half UV, the byte
///     Normal and Bitangent Y, the byte Tangent and Bitangent Z (Normals and Tangents both set), the four color bytes,
///     four half Bone Weights and four byte Bone Indices, and the float Eye Data. The BSTriShape around them is
///     NiObjectNET, NiAVObject without the Properties list, the Bounding Sphere, the BS 155 Bounding Box, three links,
///     the Vertex Desc, Num Triangles (ushort below BS 130, uint from it), Num Vertices, Data Size, the vertices, the
///     triangles and, at BS 100, a zero Particle Data Size.
/// </remarks>
internal static class NifPackedStructTestSupport
{
    /// <summary>The block index of the first shape in <see cref="Scene" />.</summary>
    public const int ShapeBlock = 1;

    /// <summary>
    ///     The settable attribute bits: Vertex, UVs, Normals, Tangents, Vertex_Colors, Skinned, Eye_Data, Full_Precision.
    /// </summary>
    private static readonly int[] AttributeBits = [0x001, 0x002, 0x008, 0x010, 0x020, 0x040, 0x100, 0x400];

    /// <summary>Halves a non-finite payload mixes in: signed zeros, infinities, NaN payloads, a subnormal, one.</summary>
    private static readonly ushort[] SpecialHalves = [0x0000, 0x8000, 0x7C00, 0xFC00, 0x7E01, 0x7C01, 0x0001, 0x3C00];

    /// <summary>Floats a non-finite payload mixes in: signed zeros, infinities, NaN payloads, a subnormal, one.</summary>
    private static readonly uint[] SpecialFloats =
    [
        0x00000000,
        0x80000000,
        0x7F800000,
        0xFF800000,
        0x7FC00001,
        0x7F800001,
        0x00000001,
        0x3F800000
    ];

    /// <summary>The attribute set of setting 0 to 255: bit i of the setting selects settable bit i.</summary>
    public static int Attributes(int setting)
    {
        var attributes = 0;
        for (var bit = 0; bit < AttributeBits.Length; bit++)
        {
            if ((setting & (1 << bit)) != 0)
            {
                attributes |= AttributeBits[bit];
            }
        }

        return attributes;
    }

    /// <summary>The bytes one vertex occupies under nif.xml's struct for the key (see the type remarks).</summary>
    public static int Stride(uint bsVersion, int attributes)
    {
        return (int)(Descriptor(bsVersion, attributes) & 0xF) * 4;
    }

    /// <summary>
    ///     The Vertex Desc of an attribute set: the vertex size and each present field's offset in 4-byte units (UV bits
    ///     8 to 11, normal 16 to 19, tangent 20 to 23, color 24 to 27, skin 28 to 31, eye 36 to 39) and the attributes
    ///     at bit 44.
    /// </summary>
    public static ulong Descriptor(uint bsVersion, int attributes)
    {
        var descriptor = (ulong)(uint)attributes << 44;
        var offset = 0;
        if ((attributes & BsVertexAttributes.Vertex) != 0)
        {
            offset += FloatPositions(bsVersion, attributes) ? 16 : 8;
        }

        if ((attributes & BsVertexAttributes.Uvs) != 0)
        {
            descriptor |= (ulong)(offset / 4) << 8;
            offset += 4;
        }

        if ((attributes & BsVertexAttributes.Normals) != 0)
        {
            descriptor |= (ulong)(offset / 4) << 16;
            offset += 4;
        }

        if (HasTangents(attributes))
        {
            descriptor |= (ulong)(offset / 4) << 20;
            offset += 4;
        }

        if ((attributes & BsVertexAttributes.VertexColors) != 0)
        {
            descriptor |= (ulong)(offset / 4) << 24;
            offset += 4;
        }

        if ((attributes & BsVertexAttributes.Skinned) != 0)
        {
            descriptor |= (ulong)(offset / 4) << 28;
            offset += 12;
        }

        if ((attributes & BsVertexAttributes.EyeData) != 0)
        {
            descriptor |= (ulong)(offset / 4) << 36;
            offset += 4;
        }

        return descriptor | (ulong)(uint)(offset / 4);
    }

    /// <summary>
    ///     A scene: 0 NiNode "Root" with the shapes as children; then <paramref name="shapes" /> BSTriShape blocks, each
    ///     storing <paramref name="vertexCount" /> vertices of a seeded payload (finite values only when
    ///     <paramref name="finite" />, else mixed with <see cref="SpecialHalves" /> and <see cref="SpecialFloats" />)
    ///     and Num Vertices / 3 triangles. <paramref name="editVertex" /> may change any vertex's bytes.
    ///     <paramref name="truncateBy" /> drops that many bytes from the end of the vertex run and writes nothing after
    ///     it (no triangles), so the block ends inside the run. <paramref name="bigEndian" /> writes the body, the
    ///     vertices included, in big-endian order (the uint64 Vertex Desc high word first).
    /// </summary>
    public static byte[] Scene(uint bsVersion, int attributes, int vertexCount, int seed, bool finite = false,
        int truncateBy = 0, int shapes = 1, Action<int, byte[]>? editVertex = null, bool bigEndian = false)
    {
        var random = new Random(seed);
        var builder = new NifTestFileBuilder(bigEndian, bsVersion, 12);
        var root = builder.AddString("Root");
        var children = Enumerable.Range(ShapeBlock, shapes).ToArray();
        builder.AddBlock("NiNode", w => Node(w, bsVersion, root, children));
        for (var shape = 0; shape < shapes; shape++)
        {
            var name = builder.AddString(shape == 0
                ? "Shape"
                : string.Create(CultureInfo.InvariantCulture, $"Shape {shape}"));
            var run = new NifTestBlockWriter(bigEndian);
            for (var v = 0; v < vertexCount; v++)
            {
                var vertex = VertexBytes(bsVersion, attributes, random, finite, bigEndian);
                editVertex?.Invoke(v, vertex);
                run.Bytes(vertex);
            }

            var stored = run.ToArray();
            var vertexBytes = stored[..(stored.Length - truncateBy)];
            var triangles = truncateBy > 0 ? 0 : vertexCount / 3;
            var dataSize = (uint)Math.Max(1, Stride(bsVersion, attributes) * vertexCount + 6 * triangles);
            builder.AddBlock("BSTriShape", w =>
            {
                TriShapeHead(w, bsVersion, name, attributes, (ushort)vertexCount, (uint)triangles, dataSize);
                w.Bytes(vertexBytes);
                if (truncateBy > 0)
                {
                    return;
                }

                for (var t = 0; t < triangles; t++)
                {
                    w.U16((ushort)(t * 3)).U16((ushort)(t * 3 + 1)).U16((ushort)(t * 3 + 2));
                }

                if (bsVersion < 130)
                {
                    w.U32(0); // Particle Data Size (BS 100 only)
                }
            });
        }

        return builder.Build();
    }

    /// <summary>Parses a built file and opens the production decoder, which packs the confirmed struct arrays.</summary>
    public static NifBlockDecoder OpenPacked(byte[] bytes, NifSchema? schema = null)
    {
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        return new NifBlockDecoder(schema ?? NifSchema.LoadEmbedded(), info, bytes);
    }

    /// <summary>Parses a built file and opens a decoder that decodes every array element on its own.</summary>
    public static NifBlockDecoder OpenGeneric(byte[] bytes, NifSchema? schema = null)
    {
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        return new NifBlockDecoder(schema ?? NifSchema.LoadEmbedded(), info, bytes, null,
            NifPackedStructAdmission.None);
    }

    /// <summary>
    ///     Asserts two decodes of one block are the same: identity, consumed bytes, failure, problems, spans and the value
    ///     tree (<see cref="FirstDifference" />).
    /// </summary>
    public static void AssertSameBlock(NifDecodedBlock expected, NifDecodedBlock actual)
    {
        Assert.Equal(expected.Index, actual.Index);
        Assert.Equal(expected.Type, actual.Type);
        Assert.Equal(expected.Offset, actual.Offset);
        Assert.Equal(expected.Size, actual.Size);
        Assert.Equal(expected.Mode, actual.Mode);
        Assert.Equal(expected.ConsumedBytes, actual.ConsumedBytes);
        Assert.Equal(expected.Failure, actual.Failure);
        Assert.Equal(expected.Problems, actual.Problems);
        Assert.Equal(expected.Spans, actual.Spans);
        Assert.Null(FirstDifference(expected.Root, actual.Root, ""));
    }

    /// <summary>
    ///     The first difference between two value trees as "path: what differs", or null when they are the same: the
    ///     value kind and type name of every node; per struct field the name, ordinal and declaration index; per array
    ///     its rows flag, count and every element; per leaf its storage type, width, signedness and bits.
    /// </summary>
    public static string? FirstDifference(NifValue expected, NifValue actual, string path)
    {
        if (expected.GetType() != actual.GetType() ||
            !string.Equals(expected.TypeName, actual.TypeName, StringComparison.Ordinal))
        {
            return $"{path}: {expected} against {actual}";
        }

        return expected switch
        {
            NifStructValue structure => StructDifference(structure, (NifStructValue)actual, path),
            NifArrayValue array => ArrayDifference(array, (NifArrayValue)actual, path),
            _ => LeafDifference(expected, actual, path)
        };
    }

    /// <summary>A path's next field segment: the name, with #ordinal when the ordinal is above 0.</summary>
    public static string FieldPath(string path, string name, int ordinal)
    {
        var segment = ordinal > 0 ? string.Create(CultureInfo.InvariantCulture, $"{name}#{ordinal}") : name;
        return path.Length == 0 ? segment : path + "." + segment;
    }

    private static string? StructDifference(NifStructValue expected, NifStructValue actual, string path)
    {
        if (expected.Fields.Count != actual.Fields.Count)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{path}: {expected.Fields.Count} fields against {actual.Fields.Count}");
        }

        for (var i = 0; i < expected.Fields.Count; i++)
        {
            var left = expected.Fields[i];
            var right = actual.Fields[i];
            var fieldPath = FieldPath(path, left.Name, left.Ordinal);
            if (!string.Equals(left.Name, right.Name, StringComparison.Ordinal) || left.Ordinal != right.Ordinal ||
                left.DeclarationIndex != right.DeclarationIndex)
            {
                return string.Create(CultureInfo.InvariantCulture,
                    $"{fieldPath}: field {left.Name}#{left.Ordinal} (declaration {left.DeclarationIndex}) against " +
                    $"{right.Name}#{right.Ordinal} (declaration {right.DeclarationIndex})");
            }

            if (FirstDifference(left.Value, right.Value, fieldPath) is { } difference)
            {
                return difference;
            }
        }

        return null;
    }

    private static string? ArrayDifference(NifArrayValue expected, NifArrayValue actual, string path)
    {
        if (expected.IsRows != actual.IsRows || expected.Count != actual.Count)
        {
            return string.Create(CultureInfo.InvariantCulture,
                $"{path}: {expected.Count} items (rows {expected.IsRows}) against {actual.Count} (rows {actual.IsRows})");
        }

        for (var i = 0; i < expected.Count; i++)
        {
            var itemPath = string.Create(CultureInfo.InvariantCulture, $"{path}[{i}]");
            if (FirstDifference(expected.Items[i], actual.Items[i], itemPath) is { } difference)
            {
                return difference;
            }
        }

        return null;
    }

    private static string? LeafDifference(NifValue expected, NifValue actual, string path)
    {
        var same = expected switch
        {
            NifIntegerValue integer => actual is NifIntegerValue otherInteger &&
                                       string.Equals(integer.StorageType, otherInteger.StorageType,
                                           StringComparison.Ordinal) &&
                                       integer.ByteWidth == otherInteger.ByteWidth &&
                                       integer.IsSigned == otherInteger.IsSigned &&
                                       integer.RawBits == otherInteger.RawBits,
            NifFloatValue single => actual is NifFloatValue otherSingle && single.RawBits == otherSingle.RawBits,
            NifHalfFloatValue half => actual is NifHalfFloatValue otherHalf && half.RawBits == otherHalf.RawBits,
            NifStringValue text => actual is NifStringValue otherText && text.Index == otherText.Index &&
                                   text.IsResolved == otherText.IsResolved &&
                                   text.RawBytes.Span.SequenceEqual(otherText.RawBytes.Span),
            NifSizedStringValue sized => actual is NifSizedStringValue otherSized &&
                                         sized.LengthPrefixBytes == otherSized.LengthPrefixBytes &&
                                         sized.RawBytes.Span.SequenceEqual(otherSized.RawBytes.Span),
            NifRefValue reference => actual is NifRefValue otherReference &&
                                     reference.Index == otherReference.Index &&
                                     string.Equals(reference.Template, otherReference.Template,
                                         StringComparison.Ordinal),
            NifFloatArrayValue floats => actual is NifFloatArrayValue otherFloats &&
                                         floats.ComponentsPerElement == otherFloats.ComponentsPerElement &&
                                         floats.Bits.SequenceEqual(otherFloats.Bits),
            NifUInt16ArrayValue shorts => actual is NifUInt16ArrayValue otherShorts &&
                                          shorts.ComponentsPerElement == otherShorts.ComponentsPerElement &&
                                          shorts.Values.SequenceEqual(otherShorts.Values),
            NifByteArrayValue bytes => actual is NifByteArrayValue otherBytes &&
                                       bytes.Bytes.Span.SequenceEqual(otherBytes.Bytes.Span),
            _ => false
        };
        return same ? null : $"{path}: {expected} against {actual}";
    }

    private static bool FloatPositions(uint bsVersion, int attributes)
    {
        return bsVersion < 130 || (attributes & BsVertexAttributes.FullPrecision) != 0;
    }

    private static bool HasTangents(int attributes)
    {
        return (attributes & (BsVertexAttributes.Normals | BsVertexAttributes.Tangents)) ==
               (BsVertexAttributes.Normals | BsVertexAttributes.Tangents);
    }

    /// <summary>One vertex in nif.xml order (see the type remarks).</summary>
    private static byte[] VertexBytes(uint bsVersion, int attributes, Random random, bool finite, bool bigEndian)
    {
        var w = new NifTestBlockWriter(bigEndian);
        if ((attributes & BsVertexAttributes.Vertex) != 0)
        {
            var bitangent = (attributes & BsVertexAttributes.Tangents) != 0;
            if (FloatPositions(bsVersion, attributes))
            {
                w.U32(FloatBits(random, finite)).U32(FloatBits(random, finite)).U32(FloatBits(random, finite));
                w.U32(bitangent ? FloatBits(random, finite) : (uint)random.Next());
            }
            else
            {
                w.U16(HalfBits(random, finite)).U16(HalfBits(random, finite)).U16(HalfBits(random, finite));
                w.U16(bitangent ? HalfBits(random, finite) : (ushort)random.Next(0x10000));
            }
        }

        if ((attributes & BsVertexAttributes.Uvs) != 0)
        {
            w.U16(HalfBits(random, finite)).U16(HalfBits(random, finite));
        }

        if ((attributes & BsVertexAttributes.Normals) != 0)
        {
            w.Bytes(RandomBytes(random, 4));
        }

        if (HasTangents(attributes))
        {
            w.Bytes(RandomBytes(random, 4));
        }

        if ((attributes & BsVertexAttributes.VertexColors) != 0)
        {
            w.Bytes(RandomBytes(random, 4));
        }

        if ((attributes & BsVertexAttributes.Skinned) != 0)
        {
            for (var k = 0; k < 4; k++)
            {
                w.U16(HalfBits(random, finite));
            }

            w.Bytes(RandomBytes(random, 4));
        }

        if ((attributes & BsVertexAttributes.EyeData) != 0)
        {
            w.U32(FloatBits(random, finite));
        }

        return w.ToArray();
    }

    private static ushort HalfBits(Random random, bool finite)
    {
        if (finite)
        {
            return BitConverter.HalfToUInt16Bits((Half)(float)(random.NextDouble() * 4 - 2));
        }

        return random.Next(4) == 0 ? SpecialHalves[random.Next(SpecialHalves.Length)] : (ushort)random.Next(0x10000);
    }

    private static uint FloatBits(Random random, bool finite)
    {
        if (finite)
        {
            return BitConverter.SingleToUInt32Bits((float)(random.NextDouble() * 200 - 100));
        }

        return random.Next(4) == 0
            ? SpecialFloats[random.Next(SpecialFloats.Length)]
            : (uint)random.NextInt64(0, 1L << 32);
    }

    private static byte[] RandomBytes(Random random, int count)
    {
        var bytes = new byte[count];
        random.NextBytes(bytes);
        return bytes;
    }

    /// <summary>NiNode from BS 100: NiObjectNET, NiAVObject (no Properties), children, Num Effects below BS 130.</summary>
    private static void Node(NifTestBlockWriter w, uint bsVersion, int name, int[] children)
    {
        NifTestBlockLayouts.ObjectNet(w, name);
        AvObject(w);
        w.U32((uint)children.Length);
        foreach (var child in children)
        {
            w.Ref(child);
        }

        if (bsVersion < 130)
        {
            w.U32(0);
        }
    }

    /// <summary>NiAVObject from BS 100: Flags (uint), Translation, Rotation, Scale, Collision Object.</summary>
    private static void AvObject(NifTestBlockWriter w)
    {
        w.U32(0x0E).F32s(0f, 0f, 0f);
        w.F32s(NifTestBlockLayouts.Identity);
        w.F32(1f).Ref(-1);
    }

    /// <summary>The BSTriShape fields before its vertex data (see the type remarks).</summary>
    private static void TriShapeHead(NifTestBlockWriter w, uint bsVersion, int name, int attributes, ushort vertices,
        uint triangles, uint dataSize)
    {
        NifTestBlockLayouts.ObjectNet(w, name);
        AvObject(w);
        w.F32s(0f, 0f, 0f, 1f);
        if (bsVersion >= 155)
        {
            w.F32s(0f, 0f, 0f, 1f, 1f, 1f);
        }

        w.Ref(-1).Ref(-1).Ref(-1);
        var descriptor = Descriptor(bsVersion, attributes);
        if (w.BigEndian)
        {
            // A big-endian uint64 stores its high word first.
            w.U32((uint)(descriptor >> 32)).U32((uint)descriptor);
        }
        else
        {
            w.U32((uint)descriptor).U32((uint)(descriptor >> 32));
        }
        if (bsVersion >= 130)
        {
            w.U32(triangles);
        }
        else
        {
            w.U16((ushort)triangles);
        }

        w.U16(vertices).U32(dataSize);
    }
}
