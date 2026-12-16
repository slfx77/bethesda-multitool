using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Skinning;
using BethesdaMultitool.Core.Modeling.Nif;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;

/// <summary>
///     The packed geometry of the Oblivion Xbox 360 final's static models for the legacy render route (Explore &gt;
///     Assets previews and tiles, Model Tools, the World viewer, <c>render model</c>, <c>render</c> and
///     <c>export nif</c>). The legacy route converts only a big-endian file (<c>NifConverter</c>); these files are
///     little-endian 20.0.0.5, user 11, BS 11, so they reach the submesh reader as stored, every NiTriShapeData or
///     NiTriStripsData with Has Vertices 0 (or a float copy, below) and its streams in the
///     BSPackedAdditionalGeometryData its Additional Data names.
/// </summary>
/// <remarks>
///     <para>
///         Measured (OB-X360-MEASURE, its verifier and OB-X360-PACKED-NIF, December 1, 2026, over the 8,025 20.0.0.5
///         NIFs of <c>data\Meshes\Oblivion - Meshes.bsa</c> against the 2022-6-18 Steam twins): every packed block is
///         one of the New Vegas layouts (static files hold only L1 and L2), read little-endian its positions, normals
///         and UVs match the twins within half precision, the fourth half of every half4 channel is 1.0 on all 32,769
///         static blocks, and colors are A, R, G, B in memory. The lower frame stream (+24 on L1, +20 on L2) equals
///         the twin's second tangent-space array, the one running along +U, on 201 of 201 compared blocks (mean at most
///         0.007 degrees, max 0.02; the other assignment is 80 to 104 degrees off), so it fills
///         <see cref="NifLittleEndianPackedChannels.Tangents" /> exactly as
///         <see cref="NifOblivionTangentExtraReader" /> fills it from a PC file: the names cross, because the layout
///         table calls that channel <see cref="NifPackedStreamKind.Bitangent" />, nif.xml's name for that stream.
///     </para>
///     <para>
///         Gates, each exact: the file identity; the link names a BSPackedAdditionalGeometryData whose stream table is
///         L1 or L2 exactly (<see cref="NifPackedGeometryLayout.Match" />); its one data block is the measured one
///         (Has Data, Block Size = vertices x stride, one inner block at offset 0, then the Shader Index and Total
///         Size); the packed vertex count equals Num Vertices. Anything else returns null and the caller keeps its
///         inline reading. Every channel is then read at the matched layout's own offset, never named by a vector
///         length: the review of December 1 found 73 retail static blocks whose first ten frame vectors are short
///         (anvilupperclass01 blocks 43 and 109), which a length sample drops. The packed halves win over inline floats
///         where a block keeps both (33,038 of 33,039 static blocks keep floats exactly when Num Vertices is below 64;
///         the floats differ from the halves within half rounding): one rule for every block. Which of the two the
///         game draws is not known (its executable was not read).
///     </para>
///     <para>
///         A skinned shape's rows are read by <see cref="ReadSkinned" /> for
///         <see cref="NifOblivionXboxSkinExpander" />, which gives the whole model the PC form before any of these
///         routes reads it.
///     </para>
/// </remarks>
internal static class NifLittleEndianPackedGeometry
{
    /// <summary>The packed block type.</summary>
    public const string PackedBlockType = "BSPackedAdditionalGeometryData";

    /// <summary>The binary version of the Oblivion Xbox 360 final's NIFs (20.0.0.5; 8,025 of the 8,032).</summary>
    public const uint OblivionXboxVersion = 0x14000005;

    /// <summary>The user version and BS stream version of the Oblivion Xbox 360 final's 20.0.0.5 NIFs.</summary>
    public const uint OblivionXboxUserAndBsVersion = 11;

    private const int StreamInfoBytes = 25;
    private const int MaximumStreams = 16;

    /// <summary>The Shader Index and Total Size after the payload of a packed data block.</summary>
    private const int DataBlockTailBytes = 8;

    /// <summary>
    ///     True for the identity of the Oblivion Xbox 360 final's NIFs: 20.0.0.5, user 11, BS 11, little-endian. The PC
    ///     game's 20.0.0.5 files share it but hold no packed block (OB-X360-MEASURE 2.1: Oblivion PC 0), so every rule
    ///     here also asks for BSPackedAdditionalGeometryData.
    /// </summary>
    /// <param name="nif">The parsed header.</param>
    public static bool IsOblivionXboxIdentity(NifInfo nif)
    {
        ArgumentNullException.ThrowIfNull(nif);
        return !nif.IsBigEndian && nif.BinaryVersion == OblivionXboxVersion &&
               nif.UserVersion == OblivionXboxUserAndBsVersion && nif.BsVersion == OblivionXboxUserAndBsVersion;
    }

    /// <summary>
    ///     True for a file of the Oblivion Xbox 360 identity whose header lists BSPackedAdditionalGeometryData: the
    ///     only files whose shapes this type fills, so every other file (a PC 20.0.0.5 one included) reads as before.
    /// </summary>
    /// <param name="nif">The parsed header.</param>
    public static bool HoldsPackedGeometry(NifInfo nif)
    {
        return IsOblivionXboxIdentity(nif) && nif.BlockTypeNames.Contains(PackedBlockType);
    }

    /// <summary>
    ///     Reads the static packed channels a data block's Additional Data names, or null when the file, the link, the
    ///     layout, the data block or the vertex count is not the measured form (the caller then keeps its inline
    ///     reading).
    /// </summary>
    /// <param name="data">The file bytes.</param>
    /// <param name="nif">The parsed file, or null when the caller has none.</param>
    /// <param name="linkOffset">The file offset of the data block's Additional Data ref.</param>
    /// <param name="blockEnd">The data block's end offset.</param>
    /// <param name="vertexCount">The data block's Num Vertices.</param>
    /// <returns>The channels, or null.</returns>
    public static NifLittleEndianPackedChannels? Read(byte[] data, NifInfo? nif, int linkOffset, int blockEnd,
        int vertexCount)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (nif is null || !HoldsPackedGeometry(nif) || vertexCount <= 0 || blockEnd > data.Length ||
            linkOffset < 0 || linkOffset > blockEnd - 4)
        {
            return null;
        }

        var span = PackedBlock(data, nif, BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(linkOffset, 4)));
        if (Layout(span) is not { Id: "L1" or "L2" } layout ||
            BinaryPrimitives.ReadUInt16LittleEndian(span) != vertexCount ||
            PayloadOffset(span, layout, vertexCount) is not { } payloadOffset)
        {
            return null;
        }

        return Channels(span.Slice(payloadOffset, vertexCount * layout.Stride), layout, vertexCount);
    }

    /// <summary>
    ///     Reads the rows of a skinned shape's packed block (layout L3 or L4), in their stored order: the channels as
    ///     <see cref="Read" /> reads a static shape's, the four weights and the four bones they belong to.
    /// </summary>
    /// <remarks>
    ///     Measured on December 16, 2026 over the 1,230,528 rows of the disc's 1,583 skinned packed blocks (see
    ///     <see cref="NifOblivionXboxSkinExpander" />): weight k belongs to the byte 3 - k of the bone indices, as in
    ///     New Vegas's big-endian files; a fourth weight of exactly 1 beside three that already sum to 1 stands for
    ///     none (10,968 rows); read so, every row's weights sum to 1 within 0.0004.
    /// </remarks>
    /// <param name="data">The file bytes.</param>
    /// <param name="nif">The parsed file.</param>
    /// <param name="link">The packed block.</param>
    /// <returns>The rows, or null when the block is static or not the measured form.</returns>
    public static NifLittleEndianPackedSkin? ReadSkinned(byte[] data, NifInfo nif, int link)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(nif);
        var span = HoldsPackedGeometry(nif) ? PackedBlock(data, nif, link) : default;
        if (Layout(span) is not { IsSkinned: true } layout)
        {
            return null;
        }

        var count = BinaryPrimitives.ReadUInt16LittleEndian(span);
        if (PayloadOffset(span, layout, count) is not { } payloadOffset)
        {
            return null;
        }

        var vertices = span.Slice(payloadOffset, count * layout.Stride);
        var weights = new float[count * 4];
        var bones = new byte[count * 4];
        var weightOffset = layout.Stream(NifPackedStreamKind.BoneWeights)!.Offset;
        var boneOffset = layout.Stream(NifPackedStreamKind.BoneIndices)!.Offset;
        for (var v = 0; v < count; v++)
        {
            var row = vertices.Slice(v * layout.Stride, layout.Stride);
            for (var k = 0; k < 4; k++)
            {
                weights[v * 4 + k] = NifPackedHalf.ToSingle(
                    BinaryPrimitives.ReadUInt16LittleEndian(row[(weightOffset + k * 2)..]));
                bones[v * 4 + k] = row[boneOffset + 3 - k];
            }

            var others = (double)weights[v * 4] + weights[v * 4 + 1] + weights[v * 4 + 2];
            if (weights[v * 4 + 3] == 1f && Math.Abs(others - 1) <= NifPackedGeometryDecoder.SentinelSiblingTolerance)
            {
                weights[v * 4 + 3] = 0f;
            }
        }

        return new NifLittleEndianPackedSkin(count, Channels(vertices, layout, count), weights, bones);
    }

    /// <summary>The bytes of a packed block, or none when the block is another type or lies outside the file.</summary>
    private static ReadOnlySpan<byte> PackedBlock(byte[] data, NifInfo nif, int link)
    {
        if (link < 0 || link >= nif.Blocks.Count)
        {
            return default;
        }

        var block = nif.Blocks[link];
        return string.Equals(block.TypeName, PackedBlockType, StringComparison.Ordinal) && block.DataOffset >= 0 &&
               block.Size >= 0 && block.DataOffset <= data.Length - block.Size
            ? data.AsSpan(block.DataOffset, block.Size)
            : default;
    }

    private static NifLittleEndianPackedChannels Channels(ReadOnlySpan<byte> vertices, NifPackedGeometryLayout layout,
        int vertexCount)
    {
        return new NifLittleEndianPackedChannels(
            HalfVector3(vertices, layout, NifPackedStreamKind.Position, vertexCount)!,
            HalfVector3(vertices, layout, NifPackedStreamKind.Normal, vertexCount),
            HalfVector2(vertices, layout, vertexCount),
            Colors(vertices, layout, vertexCount),
            HalfVector3(vertices, layout, NifPackedStreamKind.Bitangent, vertexCount),
            HalfVector3(vertices, layout, NifPackedStreamKind.Tangent, vertexCount));
    }

    /// <summary>
    ///     The layout of a little-endian packed block's stream table (Num Vertices, Num Block Infos, then each
    ///     NiAGDDataStream's Type, Unit Size, Total Size, Stride, Block Index, Block Offset and Flags), or null when
    ///     the table is truncated, declares more than one stride or matches none of the measured layouts.
    /// </summary>
    /// <param name="block">The block's bytes.</param>
    /// <returns>The layout, or null.</returns>
    internal static NifPackedGeometryLayout? Layout(ReadOnlySpan<byte> block)
    {
        if (block.Length < 6)
        {
            return null;
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(block[2..]);
        if (count is 0 or > MaximumStreams || block.Length < 6 + (int)count * StreamInfoBytes)
        {
            return null;
        }

        var table = new List<(uint Type, uint UnitSize, uint Offset)>((int)count);
        var stride = BinaryPrimitives.ReadUInt32LittleEndian(block[(6 + 12)..]);
        for (var i = 0; i < (int)count; i++)
        {
            var info = block.Slice(6 + i * StreamInfoBytes, StreamInfoBytes);
            if (BinaryPrimitives.ReadUInt32LittleEndian(info[12..]) != stride)
            {
                return null;
            }

            var type = BinaryPrimitives.ReadUInt32LittleEndian(info);
            var unitSize = BinaryPrimitives.ReadUInt32LittleEndian(info[4..]);
            table.Add((type, unitSize, BinaryPrimitives.ReadUInt32LittleEndian(info[20..])));
        }

        return NifPackedGeometryLayout.Match(table, stride);
    }

    /// <summary>
    ///     The offset of the vertex payload inside the block, or null when its data block is not the measured one:
    ///     after the stream table, Num Blocks 1, Has Data 1, Block Size = vertices x stride, Num Blocks (inner) 1 with
    ///     offset 0, Num Data and its Data Sizes, then Block Size bytes and the Shader Index and Total Size, which end
    ///     the block.
    /// </summary>
    private static int? PayloadOffset(ReadOnlySpan<byte> block, NifPackedGeometryLayout layout, int vertexCount)
    {
        var at = 6 + layout.Streams.Count * StreamInfoBytes;
        if (block.Length < at + 4 + 1 + 4 + 4 + 4 + 4 ||
            BinaryPrimitives.ReadUInt32LittleEndian(block[at..]) != 1 || block[at + 4] != 1)
        {
            return null;
        }

        var blockSize = BinaryPrimitives.ReadUInt32LittleEndian(block[(at + 5)..]);
        var inner = BinaryPrimitives.ReadUInt32LittleEndian(block[(at + 9)..]);
        var firstOffset = BinaryPrimitives.ReadUInt32LittleEndian(block[(at + 13)..]);
        var numData = BinaryPrimitives.ReadUInt32LittleEndian(block[(at + 17)..]);
        var payload = (long)at + 21 + 4L * numData;
        if (blockSize != (long)vertexCount * layout.Stride || inner != 1 || firstOffset != 0 ||
            payload + blockSize + DataBlockTailBytes != block.Length)
        {
            return null;
        }

        return (int)payload;
    }

    /// <summary>Three halves of the layout's channel per vertex, widened exactly; null without the channel.</summary>
    private static float[]? HalfVector3(ReadOnlySpan<byte> vertices, NifPackedGeometryLayout layout,
        NifPackedStreamKind kind, int vertexCount)
    {
        if (layout.Stream(kind) is not { } stream)
        {
            return null;
        }

        var result = new float[vertexCount * 3];
        for (var v = 0; v < vertexCount; v++)
        {
            var at = v * layout.Stride + stream.Offset;
            for (var c = 0; c < 3; c++)
            {
                result[v * 3 + c] = NifPackedHalf.ToSingle(BinaryPrimitives.ReadUInt16LittleEndian(
                    vertices[(at + c * 2)..]));
            }
        }

        return result;
    }

    /// <summary>UV set 0: two halves per vertex, widened exactly.</summary>
    private static float[]? HalfVector2(ReadOnlySpan<byte> vertices, NifPackedGeometryLayout layout, int vertexCount)
    {
        if (layout.Stream(NifPackedStreamKind.TexCoord) is not { } stream)
        {
            return null;
        }

        var result = new float[vertexCount * 2];
        for (var v = 0; v < vertexCount; v++)
        {
            var at = v * layout.Stride + stream.Offset;
            result[v * 2] = NifPackedHalf.ToSingle(BinaryPrimitives.ReadUInt16LittleEndian(vertices[at..]));
            result[v * 2 + 1] = NifPackedHalf.ToSingle(BinaryPrimitives.ReadUInt16LittleEndian(vertices[(at + 2)..]));
        }

        return result;
    }

    /// <summary>
    ///     The stored A, R, G, B bytes (memory order, OB-X360-MEASURE 2.3) as R, G, B, A, each byte exactly as stored
    ///     (an exporter value above 1 is stored wrapped, round(c x 255) mod 256, and is drawn so); null on L2.
    /// </summary>
    private static byte[]? Colors(ReadOnlySpan<byte> vertices, NifPackedGeometryLayout layout, int vertexCount)
    {
        if (layout.Stream(NifPackedStreamKind.VertexColor) is not { } stream)
        {
            return null;
        }

        var result = new byte[vertexCount * 4];
        for (var v = 0; v < vertexCount; v++)
        {
            var at = v * layout.Stride + stream.Offset;
            result[v * 4] = vertices[at + 1];
            result[v * 4 + 1] = vertices[at + 2];
            result[v * 4 + 2] = vertices[at + 3];
            result[v * 4 + 3] = vertices[at];
        }

        return result;
    }
}

/// <summary>
///     The channels of one static packed block, element-major, in the shape's vertex order (packed vertex i is shape
///     vertex i). <see cref="Tangents" /> runs along +U and <see cref="Bitangents" /> along +V, as
///     <see cref="NifOblivionTangentExtraReader" /> returns a PC file's pair.
/// </summary>
/// <param name="Positions">The widened position halves, three per vertex.</param>
/// <param name="Normals">The widened normal halves.</param>
/// <param name="UVs">UV set 0, two per vertex.</param>
/// <param name="VertexColors">R, G, B, A bytes read from the stored A, R, G, B (L1), or null (L2).</param>
/// <param name="Tangents">The lower frame stream (+U; the layout's Bitangent channel).</param>
/// <param name="Bitangents">The upper frame stream (+V; the layout's Tangent channel).</param>
internal sealed record NifLittleEndianPackedChannels(
    float[] Positions,
    float[]? Normals,
    float[]? UVs,
    byte[]? VertexColors,
    float[]? Tangents,
    float[]? Bitangents);
