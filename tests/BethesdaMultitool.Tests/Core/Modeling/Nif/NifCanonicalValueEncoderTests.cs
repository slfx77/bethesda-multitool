using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Modeling.Nif;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Nif.Decoding.NifPackedStructTestSupport;
using PackedStruct = BethesdaMultitool.Tests.Core.Formats.Nif.Decoding.NifPackedStructTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     The buffered canonical encoder digests what HEAD's unbuffered encoder digested (a private transcription of
///     NifModelNativeValues.Append at 8e4e0e9a4, <see cref="HeadEncoding" />): a packed vertex array's template digest
///     equals the element-by-element tree's at counts that stay under, reach and cross the 64-element inline limit and
///     the 64 KB buffer, and a mixed tree of every value kind, with a byte array larger than the buffer, digests alike.
///     Every attribute setting encodes from the template. Control: one changed stored byte changes both decodes'
///     digests alike.
/// </summary>
public sealed class NifCanonicalValueEncoderTests
{
    /// <summary>Every attribute but Full_Precision: a 40-byte Fallout 76 vertex.</summary>
    private const int RichAttributes = BsVertexAttributes.Vertex | BsVertexAttributes.Uvs |
                                       BsVertexAttributes.Normals | BsVertexAttributes.Tangents |
                                       BsVertexAttributes.VertexColors | BsVertexAttributes.Skinned |
                                       BsVertexAttributes.EyeData;

    /// <summary>The packed digest equals the tree's and HEAD's, from 1 to 4,097 vertices.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(64)]
    [InlineData(65)]
    [InlineData(193)]
    [InlineData(4097)]
    public void PackedDigest_EqualsTheTreeDigest(int vertices)
    {
        var bytes = PackedStruct.Scene(155, RichAttributes, vertices, vertices);
        var generic = OpenGeneric(bytes).Decode(ShapeBlock, NifDecodeMode.Strict).Root.Get("Vertex Data");
        var packed = OpenPacked(bytes).Decode(ShapeBlock, NifDecodeMode.Strict).Root.Get("Vertex Data");

        Assert.Equal(vertices >= 2, Assert.IsType<NifArrayValue>(packed).Items is NifPackedStructArray);
        var expected = HeadEncoding.Sha256(generic);
        Assert.Equal(expected, NifModelNativeValues.Sha256(generic));
        Assert.Equal(expected, NifModelNativeValues.Sha256(packed));
    }

    /// <summary>
    ///     Every attribute setting at each key encodes its packed array from the template: no stored layout falls back to
    ///     building and encoding each element, which gives the same digest many times more slowly and so no digest test
    ///     can see.
    /// </summary>
    [Theory]
    [InlineData(100u)]
    [InlineData(130u)]
    [InlineData(155u)]
    public void EverySetting_EncodesFromTheTemplate(uint bsVersion)
    {
        for (var setting = 0; setting < 256; setting++)
        {
            var attributes = Attributes(setting);
            if (Stride(bsVersion, attributes) == 0)
            {
                continue;
            }

            var packedScene = PackedStruct.Scene(bsVersion, attributes, 5, setting);
            var block = OpenPacked(packedScene).Decode(ShapeBlock, NifDecodeMode.Strict);
            var packed = Assert.IsType<NifPackedStructArray>(block.Root.Get<NifArrayValue>("Vertex Data").Items);
            Assert.True(NifCanonicalValueEncoder.EncodesFromTemplate(packed), $"attributes 0x{attributes:X3}");
        }
    }

    /// <summary>
    ///     A tree holding every value kind (integers of each width and sign, floats and halves with NaN payloads,
    ///     resolved and unresolved strings, a sized string, Ref and Ptr, bulk float, ushort and byte arrays, rows, a
    ///     repeated field name and a packed array) digests as HEAD digested it; its 70,000-byte array exceeds the buffer.
    /// </summary>
    [Fact]
    public void MixedTree_DigestsAsHead()
    {
        var big = new byte[70_000];
        new Random(5).NextBytes(big);
        var packed = OpenPacked(PackedStruct.Scene(130, RichAttributes, 3, 9)).Decode(ShapeBlock, NifDecodeMode.Strict)
            .Root.Get("Vertex Data");
        NifValue[] rowItems =
        [
            new NifFloatArrayValue("float", 1, [0x3F800000u]),
            new NifFloatArrayValue("float", 1, [0x40000000u, 0x7FC00001u])
        ];
        var rows = new NifArrayValue("float", rowItems, true);
        NifField[] fields =
        [
            new NifField("Byte", 0, 0, new NifIntegerValue("byte", "byte", 1, false, 0xAB)),
            new NifField("Short", 0, 1, new NifIntegerValue("short", "short", 2, true, 0xFFFE)),
            new NifField("Int", 0, 2, new NifIntegerValue("int", "int", 4, true, 0x80000000)),
            new NifField("Long", 0, 3, new NifIntegerValue("uint64", "uint64", 8, false, 0x0123456789ABCDEF)),
            new NifField("Float", 0, 4, new NifFloatValue("float", 0x7FC00001)),
            new NifField("Half", 0, 5, new NifHalfFloatValue("hfloat", 0x7E01)),
            new NifField("Name", 0, 6, new NifStringValue("NiFixedString", 3, Encoding.ASCII.GetBytes("Bip01"))),
            new NifField("Unresolved", 0, 7, new NifStringValue("NiFixedString", 9, null)),
            new NifField("Sized", 0, 8, new NifSizedStringValue("SizedString", 4, Encoding.ASCII.GetBytes("a.dds"))),
            new NifField("Child", 0, 9, new NifRefValue("Ref", 4, "NiNode")),
            new NifField("Parent", 0, 10, new NifRefValue("Ptr", -1, null)),
            new NifField("Floats", 0, 11, new NifFloatArrayValue("Vector3", 3, [1u, 2u, 3u, 4u, 5u, 6u])),
            new NifField("Shorts", 0, 12, new NifUInt16ArrayValue("Triangle", 3, [0, 1, 2])),
            new NifField("Bytes", 0, 13, new NifByteArrayValue("byte", big)),
            new NifField("Rows", 0, 14, rows),
            new NifField("Flags", 0, 15, new NifIntegerValue("ushort", "ushort", 2, false, 14)),
            new NifField("Flags", 1, 16, new NifIntegerValue("uint", "uint", 4, false, 14)),
            new NifField("Vertex Data", 0, 17, packed)
        ];
        var tree = new NifStructValue("Mixed", fields);

        Assert.Equal(HeadEncoding.Sha256(tree), NifModelNativeValues.Sha256(tree));
    }

    /// <summary>
    ///     Control: one stored byte of vertex 3 changed changes the digest, and the packed and tree decodes of the changed
    ///     file still digest alike.
    /// </summary>
    [Fact]
    public void Control_OneChangedByte_ChangesBothDigestsAlike()
    {
        var bytes = PackedStruct.Scene(155, RichAttributes, 65, 4);
        var original = NifModelNativeValues.Sha256(
            OpenPacked(bytes).Decode(ShapeBlock, NifDecodeMode.Strict).Root.Get("Vertex Data"));
        var span = Assert.Single(OpenGeneric(bytes).Decode(ShapeBlock, NifDecodeMode.Strict).Spans,
            field => field.Path == "Vertex Data");
        var changed = (byte[])bytes.Clone();
        changed[span.Offset + 3 * Stride(155, RichAttributes) + 6] ^= 0x10;

        var tree = NifModelNativeValues.Sha256(
            OpenGeneric(changed).Decode(ShapeBlock, NifDecodeMode.Strict).Root.Get("Vertex Data"));
        var packed = NifModelNativeValues.Sha256(
            OpenPacked(changed).Decode(ShapeBlock, NifDecodeMode.Strict).Root.Get("Vertex Data"));

        Assert.Equal(tree, packed);
        Assert.NotEqual(original, packed);
    }

    /// <summary>
    ///     HEAD's canonical encoder (NifModelNativeValues.Append at 8e4e0e9a4), transcribed once: every value appended to
    ///     one IncrementalHash, unbuffered. A packed array's elements are reached through its indexer.
    /// </summary>
    private static class HeadEncoding
    {
        internal static string Sha256(NifValue value)
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            Append(hash, value);
            return Convert.ToHexStringLower(hash.GetHashAndReset());
        }

        private static void Append(IncrementalHash hash, NifValue value)
        {
            Span<byte> scratch = stackalloc byte[16];
            switch (value)
            {
                case NifIntegerValue integer:
                    scratch[0] = (byte)'I';
                    scratch[1] = (byte)integer.ByteWidth;
                    scratch[2] = integer.IsSigned ? (byte)1 : (byte)0;
                    BinaryPrimitives.WriteUInt64LittleEndian(scratch[3..], integer.RawBits);
                    hash.AppendData(scratch[..11]);
                    break;
                case NifFloatValue single:
                    scratch[0] = (byte)'F';
                    BinaryPrimitives.WriteUInt32LittleEndian(scratch[1..], single.RawBits);
                    hash.AppendData(scratch[..5]);
                    break;
                case NifHalfFloatValue half:
                    scratch[0] = (byte)'H';
                    BinaryPrimitives.WriteUInt16LittleEndian(scratch[1..], half.RawBits);
                    hash.AppendData(scratch[..3]);
                    break;
                case NifStringValue text:
                    scratch[0] = (byte)'S';
                    BinaryPrimitives.WriteInt32LittleEndian(scratch[1..], text.Index);
                    BinaryPrimitives.WriteInt32LittleEndian(scratch[5..], text.IsResolved ? text.RawBytes.Length : -1);
                    hash.AppendData(scratch[..9]);
                    hash.AppendData(text.RawBytes.Span);
                    break;
                case NifSizedStringValue sized:
                    scratch[0] = (byte)'Z';
                    BinaryPrimitives.WriteInt32LittleEndian(scratch[1..], sized.RawBytes.Length);
                    hash.AppendData(scratch[..5]);
                    hash.AppendData(sized.RawBytes.Span);
                    break;
                case NifRefValue reference:
                    scratch[0] = reference.IsPointer ? (byte)'P' : (byte)'R';
                    BinaryPrimitives.WriteInt32LittleEndian(scratch[1..], reference.Index);
                    hash.AppendData(scratch[..5]);
                    break;
                case NifStructValue structure:
                    scratch[0] = (byte)'T';
                    BinaryPrimitives.WriteInt32LittleEndian(scratch[1..], structure.Fields.Count);
                    hash.AppendData(scratch[..5]);
                    foreach (var field in structure.Fields)
                    {
                        var name = Encoding.UTF8.GetBytes(field.Name);
                        BinaryPrimitives.WriteInt32LittleEndian(scratch, name.Length);
                        hash.AppendData(scratch[..4]);
                        hash.AppendData(name);
                        BinaryPrimitives.WriteInt32LittleEndian(scratch, field.Ordinal);
                        hash.AppendData(scratch[..4]);
                        Append(hash, field.Value);
                    }

                    break;
                case NifArrayValue array:
                    scratch[0] = (byte)'A';
                    scratch[1] = array.IsRows ? (byte)1 : (byte)0;
                    BinaryPrimitives.WriteInt32LittleEndian(scratch[2..], array.Count);
                    hash.AppendData(scratch[..6]);
                    foreach (var item in array.Items)
                    {
                        Append(hash, item);
                    }

                    break;
                case NifFloatArrayValue floats:
                    BulkHeader(hash, scratch, 'f', floats.ComponentsPerElement, floats.Count);
                    hash.AppendData(MemoryMarshal.AsBytes(floats.Bits));
                    break;
                case NifUInt16ArrayValue shorts:
                    BulkHeader(hash, scratch, 'u', shorts.ComponentsPerElement, shorts.Count);
                    hash.AppendData(MemoryMarshal.AsBytes(shorts.Values));
                    break;
                case NifByteArrayValue bytes:
                    BulkHeader(hash, scratch, 'b', 1, bytes.Count);
                    hash.AppendData(bytes.Bytes.Span);
                    break;
                default:
                    throw new InvalidOperationException($"Unhandled NIF value shape {value.GetType().Name}.");
            }
        }

        private static void BulkHeader(IncrementalHash hash, Span<byte> scratch, char tag, int components, int count)
        {
            scratch[0] = (byte)tag;
            BinaryPrimitives.WriteInt32LittleEndian(scratch[1..], components);
            BinaryPrimitives.WriteInt32LittleEndian(scratch[5..], count);
            hash.AppendData(scratch[..9]);
        }
    }
}
