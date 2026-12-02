using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     Hand-laid files in the form of the Oblivion Xbox 360 final's models (OB-X360-MEASURE, OB-X360-PACKED-NIF): a
///     little-endian "Gamebryo File Format, Version 20.0.0.5" header (user 11, BS 11, no Block Size array), an NiNode
///     root, one NiTriShape or NiTriStrips, its data block (Has Vertices 0 unless a float copy is asked for, Has
///     Normals 0 unless inline normals are asked for, the UV sets Data Flags counts, Additional Data 3, one inline
///     triangle) and block 3, a BSPackedAdditionalGeometryData of three vertices in the measured L1, L2, L3 or L4
///     layout, or an NiAdditionalGeometryData. Every field is written here from nif.xml's field order and the measured
///     layouts, never from a production writer, schema, layout table or reader.
/// </summary>
/// <remarks>
///     The values are chosen so the two byte orders disagree: vertex 0's position is (1.5, 9000, -0.25), the halves
///     3E00, 7065 and B400 stored 00 3E, 65 70 and 00 B4 (read big-endian, 1.5 becomes 0x003E, about 3.7e-6); the
///     fourth half of every half4 is 1.0 (00 3C); the normals are +Z, the lower frame stream (+24 on L1, +20 on L2) +X
///     and the upper one +Y, so a reading that does not cross the frame names puts +Y where +X belongs; the L1 colors
///     are stored 80 10 50 C0, FF 7F 7F 7F and 40 FF 00 20 (A, R, G, B). Inline normals are +X and every inline UV
///     component is 7, so a reading that keeps them where the packed block holds the channel fails.
/// </remarks>
internal static class SyntheticOblivionXboxPackedNif
{
    /// <summary>The packed block's index in every file.</summary>
    public const int PackedBlock = 3;

    /// <summary>The data block's index in every file.</summary>
    public const int DataBlock = 2;

    /// <summary>The shape's index in every file.</summary>
    public const int ShapeBlock = 1;

    /// <summary>The footer: Num Roots 1, root 0.</summary>
    public const int FooterBytes = 8;

    /// <summary>Every component of every inline UV set a data block lays out.</summary>
    public const float InlineUv = 7f;

    /// <summary>The packed position halves, three per vertex, every one exact in binary16.</summary>
    public static readonly float[] Positions = [1.5f, 9000f, -0.25f, -2f, 0.5f, 3f, 0.125f, -1f, 4f];

    /// <summary>UV set 0, two per vertex, every one exact in binary16.</summary>
    public static readonly float[] Uvs = [0.25f, 0.75f, 1f, 0f, 0.5f, 2f];

    /// <summary>The normal of every vertex.</summary>
    public static readonly float[] Normal = [0f, 0f, 1f];

    /// <summary>The lower frame stream of every vertex (runs along +U).</summary>
    public static readonly float[] Lower = [1f, 0f, 0f];

    /// <summary>The upper frame stream of every vertex (runs along +V).</summary>
    public static readonly float[] Upper = [0f, 1f, 0f];

    /// <summary>
    ///     A normal of length sqrt(0.5) (about 0.707), every component exact in binary16: a vector the length sample of
    ///     a stream naming by vector length (the first ten vectors averaging 0.9 to 1.1) rejects.
    /// </summary>
    public static readonly float[] ShortNormal = [0f, 0.5f, 0.5f];

    /// <summary>A lower frame vector of length sqrt(0.5), exact in binary16.</summary>
    public static readonly float[] ShortLower = [0.5f, 0.5f, 0f];

    /// <summary>An upper frame vector of length sqrt(0.5), exact in binary16.</summary>
    public static readonly float[] ShortUpper = [0.5f, 0f, 0.5f];

    /// <summary>The normal a data block with Has Normals 1 stores for every vertex (+X, not the packed +Z).</summary>
    public static readonly float[] InlineNormal = [1f, 0f, 0f];

    /// <summary>Each vertex's four stored color bytes, in memory order (A, R, G, B).</summary>
    public static readonly byte[][] StoredColors =
    [
        [0x80, 0x10, 0x50, 0xC0],
        [0xFF, 0x7F, 0x7F, 0x7F],
        [0x40, 0xFF, 0x00, 0x20]
    ];

    /// <summary>The colors as R, G, B, A, read from the stored A, R, G, B.</summary>
    public static readonly byte[] ColorsRgba =
    [
        0x10, 0x50, 0xC0, 0x80,
        0x7F, 0x7F, 0x7F, 0xFF,
        0xFF, 0x00, 0x20, 0x40
    ];

    private const uint Half4 = 16;
    private const uint Half2 = 14;
    private const uint FourBytes = 28;
    private const uint Float3 = 3;

    private static readonly float[] BoundingSphere = [0f, 4500f, 2f, 4600f];
    private static readonly float[] IdentityTransform = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 1f];
    private static readonly float[] SlotZeroWeight = [1f, 0f, 0f];
    private static readonly uint[] TwoFloat3Streams = [12u, 12u];

    /// <summary>The bytes one packed block of <paramref name="layout" /> takes, counted from nif.xml by hand.</summary>
    /// <param name="layout">L1, L2, L3 or L4.</param>
    /// <returns>The size: the AbstractAdditionalGeometryData fields, then the data block.</returns>
    public static int PackedBlockBytes(string layout) => layout switch
    {
        // 2 + 4 + 25 x 6 + 4 + 1 + Block Size 4 + Num Blocks 4 + one offset 4 + Num Data 4 + 4 x 22 + 40 x 3 + 4 + 4
        "L1" => 393,
        // 2 + 4 + 25 x 5 + 4 + 1 + 4 + 4 + 4 + 4 + 4 x 18 + 36 x 3 + 4 + 4
        "L2" => 340,
        // 2 + 4 + 25 x 7 + 4 + 1 + 4 + 4 + 4 + 4 + 4 x 26 + 48 x 3 + 4 + 4
        "L3" => 458,
        // 2 + 4 + 25 x 8 + 4 + 1 + 4 + 4 + 4 + 4 + 4 x 30 + 52 x 3 + 4 + 4
        "L4" => 511,
        _ => throw new ArgumentOutOfRangeException(nameof(layout), layout, "not a laid-out layout")
    };

    /// <summary>The measured stride of a layout.</summary>
    /// <param name="layout">L1, L2, L3 or L4.</param>
    public static int Stride(string layout) => layout switch
    {
        "L1" => 40,
        "L2" => 36,
        "L3" => 48,
        "L4" => 52,
        _ => throw new ArgumentOutOfRangeException(nameof(layout), layout, "not a laid-out layout")
    };

    /// <summary>
    ///     The file offset of a packed file's vertex payload: the packed block is the last block, and its data block
    ///     ends with the payload, then Shader Index and Total Size.
    /// </summary>
    /// <param name="file">A file laid out by <see cref="Build" /> with a packed block.</param>
    /// <param name="layout">Its layout.</param>
    public static int PayloadOffset(byte[] file, string layout)
    {
        ArgumentNullException.ThrowIfNull(file);
        return file.Length - FooterBytes - 8 - 3 * Stride(layout);
    }

    /// <summary>Lays out one whole file.</summary>
    /// <param name="layout">L1, L2, L3 or L4 (ignored for an NiAdditionalGeometryData).</param>
    /// <param name="strips">NiTriStrips and NiTriStripsData instead of NiTriShape and NiTriShapeData.</param>
    /// <param name="inlineVertices">A float copy of the vertices (Has Vertices 1), or null for Has Vertices 0.</param>
    /// <param name="dataFlags">
    ///     The data block's Data Flags: its low six bits count the inline UV sets laid out (every component
    ///     <see cref="InlineUv" />); bit 12 must stay 0 with <paramref name="inlineNormals" /> (no tangents are laid
    ///     out).
    /// </param>
    /// <param name="listSkinInstance">Whether the type table also lists NiSkinInstance (no block uses it).</param>
    /// <param name="additionalGeometry">
    ///     Block 3 as an NiAdditionalGeometryData of <paramref name="additionalStreams" /> instead of the packed block.
    /// </param>
    /// <param name="additionalStreams">The NiAdditionalGeometryData's stream unit sizes (one float3 = 12).</param>
    /// <param name="inlineNormals">Has Normals 1 with <see cref="InlineNormal" /> for every vertex.</param>
    /// <param name="normal">The packed normal of every vertex, or null for <see cref="Normal" />.</param>
    /// <param name="lower">The packed lower frame vector of every vertex, or null for <see cref="Lower" />.</param>
    /// <param name="upper">The packed upper frame vector of every vertex, or null for <see cref="Upper" />.</param>
    /// <returns>The file.</returns>
    public static byte[] Build(string layout = "L1", bool strips = false, float[]? inlineVertices = null,
        ushort dataFlags = 0, bool listSkinInstance = false, bool additionalGeometry = false,
        uint[]? additionalStreams = null, bool inlineNormals = false, float[]? normal = null, float[]? lower = null,
        float[]? upper = null)
    {
        if (inlineNormals && (dataFlags & 0x1000) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(dataFlags), dataFlags, "no tangents are laid out");
        }

        var types = new List<string>
        {
            "NiNode",
            strips ? "NiTriStrips" : "NiTriShape",
            strips ? "NiTriStripsData" : "NiTriShapeData",
            additionalGeometry ? "NiAdditionalGeometryData" : "BSPackedAdditionalGeometryData"
        };
        if (listSkinInstance)
        {
            types.Add("NiSkinInstance");
        }

        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.Latin1, leaveOpen: true);
        writer.Write(Encoding.ASCII.GetBytes("Gamebryo File Format, Version 20.0.0.5\n"));
        writer.Write(0x14000005u);
        writer.Write((byte)1); // Little-endian.
        writer.Write(11u); // User Version.
        writer.Write(4u); // Num Blocks.
        writer.Write(11u); // BS Version, then Author, Process Script and Export Script, each "" (length 1, a null).
        for (var export = 0; export < 3; export++)
        {
            writer.Write((byte)1);
            writer.Write((byte)0);
        }

        writer.Write((ushort)types.Count);
        foreach (var type in types)
        {
            SizedString(writer, type);
        }

        for (var block = 0; block < 4; block++)
        {
            writer.Write((ushort)block);
        }

        writer.Write(0u); // Groups; no Block Size array, no string table.
        AvObject(writer, "Root");
        writer.Write(1u); // Num Children.
        writer.Write(ShapeBlock);
        writer.Write(0u); // Num Effects.
        AvObject(writer, "Shape");
        writer.Write(DataBlock);
        writer.Write(-1); // Skin Instance.
        writer.Write((byte)0); // Has Shader.
        GeometryData(writer, strips, inlineVertices, dataFlags, inlineNormals);
        if (additionalGeometry)
        {
            AdditionalGeometryData(writer, additionalStreams ?? TwoFloat3Streams);
        }
        else
        {
            PackedBlockBody(writer, layout, normal ?? Normal, lower ?? Lower, upper ?? Upper);
        }

        writer.Write(1u); // Footer: Num Roots, then root 0.
        writer.Write(0);
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>The stream table of a layout: (Type, Unit Size, Block Offset) in stored order.</summary>
    /// <param name="layout">L1, L2, L3 or L4.</param>
    public static (uint Type, uint UnitSize, uint Offset)[] Table(string layout) => layout switch
    {
        "L1" =>
        [
            (Half4, 8, 0),
            (Half4, 8, 8),
            (FourBytes, 4, 16),
            (Half2, 4, 20),
            (Half4, 8, 24),
            (Half4, 8, 32)
        ],
        "L2" =>
        [
            (Half4, 8, 0),
            (Half4, 8, 8),
            (Half2, 4, 16),
            (Half4, 8, 20),
            (Half4, 8, 28)
        ],
        "L3" =>
        [
            (Half4, 8, 0),
            (Half4, 8, 8),
            (FourBytes, 4, 16),
            (Half4, 8, 20),
            (Half2, 4, 28),
            (Half4, 8, 32),
            (Half4, 8, 40)
        ],
        "L4" =>
        [
            (Half4, 8, 0),
            (Half4, 8, 8),
            (FourBytes, 4, 16),
            (Half4, 8, 20),
            (FourBytes, 4, 28),
            (Half2, 4, 32),
            (Half4, 8, 36),
            (Half4, 8, 44)
        ],
        _ => throw new ArgumentOutOfRangeException(nameof(layout), layout, "not a laid-out layout")
    };

    /// <summary>
    ///     The bytes of a half as stored little-endian, read big-endian: what a big-endian reader would decode.
    /// </summary>
    /// <param name="value">A value exact in binary16.</param>
    public static float ReadBigEndian(float value)
    {
        var bits = BitConverter.HalfToUInt16Bits((Half)value);
        return (float)BitConverter.UInt16BitsToHalf(BinaryPrimitives.ReverseEndianness(bits));
    }

    /// <summary>One vector repeated for each of the three vertices, element-major.</summary>
    /// <param name="xyz">The vector.</param>
    public static float[] ForEveryVertex(float[] xyz)
    {
        ArgumentNullException.ThrowIfNull(xyz);
        return [.. xyz, .. xyz, .. xyz];
    }

    private static void GeometryData(BinaryWriter writer, bool strips, float[]? inlineVertices, ushort dataFlags,
        bool inlineNormals)
    {
        writer.Write(0); // Group ID.
        writer.Write((ushort)3); // Num Vertices.
        writer.Write((byte)0); // Keep Flags.
        writer.Write((byte)0); // Compress Flags.
        writer.Write((byte)(inlineVertices is null ? 0 : 1)); // Has Vertices.
        if (inlineVertices is not null)
        {
            Floats(writer, inlineVertices);
        }

        writer.Write(dataFlags); // Data Flags (the low six bits count the UV sets below).
        writer.Write((byte)(inlineNormals ? 1 : 0)); // Has Normals.
        if (inlineNormals)
        {
            Floats(writer, ForEveryVertex(InlineNormal));
        }

        Floats(writer, BoundingSphere); // Center, Radius.
        writer.Write((byte)0); // Has Vertex Colors.
        for (var component = 0; component < (dataFlags & 0x3F) * 3 * 2; component++)
        {
            writer.Write(InlineUv); // UV Sets: Num Vertices x (u, v) per set.
        }

        writer.Write((ushort)0x4000); // Consistency Flags (CT_STATIC).
        writer.Write(PackedBlock); // Additional Data.
        writer.Write((ushort)1); // Num Triangles.
        if (strips)
        {
            writer.Write((ushort)1); // Num Strips.
            writer.Write((ushort)3); // Strip Lengths.
            writer.Write((byte)1); // Has Points.
        }
        else
        {
            writer.Write(3u); // Num Triangle Points.
            writer.Write((byte)1); // Has Triangles.
        }

        writer.Write((ushort)0);
        writer.Write((ushort)1);
        writer.Write((ushort)2);
        if (!strips)
        {
            writer.Write((ushort)0); // Num Match Groups.
        }
    }

    private static void PackedBlockBody(BinaryWriter writer, string layout, float[] normal, float[] lower,
        float[] upper)
    {
        var table = Table(layout);
        var stride = Stride(layout);
        var payload = Payload(layout, stride, normal, lower, upper);
        var dataSizes = new List<uint>();
        foreach (var (type, _, _) in table)
        {
            // One Data Sizes entry a component: 2 bytes a half, 1 a byte (22, 18, 26 and 30 entries on L1 to L4).
            var count = type == Half2 ? 2 : 4;
            for (var i = 0; i < count; i++)
            {
                dataSizes.Add(type == FourBytes ? 1u : 2u);
            }
        }

        AgdBody(writer, table, (uint)stride, payload, dataSizes);
        writer.Write(layout switch
        {
            "L1" => 126u,
            "L2" => 124u,
            "L3" => 253u,
            _ => 255u
        }); // Shader Index (argument 1 only).
        writer.Write((uint)stride); // Total Size (argument 1 only).
    }

    private static void AdditionalGeometryData(BinaryWriter writer, uint[] unitSizes)
    {
        var table = new List<(uint Type, uint UnitSize, uint Offset)>();
        var dataSizes = new List<uint>();
        uint offset = 0;
        foreach (var unit in unitSizes)
        {
            table.Add((Float3, unit, offset));
            offset += unit;
            for (var i = 0; i < unit / 2; i++)
            {
                dataSizes.Add(2u); // One entry a 2-byte component (6 a float3; not read by any walk).
            }
        }

        var payload = new byte[offset * 3];
        for (var i = 0; i < payload.Length; i++)
        {
            payload[i] = (byte)(i * 7);
        }

        AgdBody(writer, table, offset, payload, dataSizes);
    }

    /// <summary>
    ///     The AbstractAdditionalGeometryData fields both types share: Num Vertices, the stream table, Num Blocks 1 and
    ///     one NiAGDDataBlocks with Has Data, Block Size, one inner block at offset 0, Num Data, Data Sizes and the
    ///     payload (Block Size bytes: nif.xml declares Num Data x Block Size, the erratum every retail block shows).
    /// </summary>
    private static void AgdBody(BinaryWriter writer, IReadOnlyList<(uint Type, uint UnitSize, uint Offset)> table,
        uint stride, byte[] payload, List<uint> dataSizes)
    {
        writer.Write((ushort)3); // Num Vertices.
        writer.Write((uint)table.Count);
        foreach (var (type, unitSize, offset) in table)
        {
            writer.Write(type);
            writer.Write(unitSize);
            writer.Write(unitSize * 3); // Total Size.
            writer.Write(stride);
            writer.Write(0u); // Block Index.
            writer.Write(offset);
            writer.Write((byte)2); // Flags.
        }

        writer.Write(1u); // Num Blocks.
        writer.Write((byte)1); // Has Data.
        writer.Write((uint)payload.Length); // Block Size.
        writer.Write(1u); // Num Blocks (inner).
        writer.Write(0u); // Block Offsets.
        writer.Write((uint)dataSizes.Count); // Num Data.
        foreach (var size in dataSizes)
        {
            writer.Write(size);
        }

        writer.Write(payload);
    }

    private static byte[] Payload(string layout, int stride, float[] normal, float[] lower, float[] upper)
    {
        var payload = new byte[3 * stride];
        for (var v = 0; v < 3; v++)
        {
            var at = v * stride;
            WriteHalf4(payload, at, Positions[(v * 3)..(v * 3 + 3)]);
            switch (layout)
            {
                case "L1":
                    WriteHalf4(payload, at + 8, normal);
                    StoredColors[v].CopyTo(payload, at + 16);
                    WriteHalf2(payload, at + 20, v);
                    WriteHalf4(payload, at + 24, lower);
                    WriteHalf4(payload, at + 32, upper);
                    break;
                case "L2":
                    WriteHalf4(payload, at + 8, normal);
                    WriteHalf2(payload, at + 16, v);
                    WriteHalf4(payload, at + 20, lower);
                    WriteHalf4(payload, at + 28, upper);
                    break;
                case "L3":
                    WriteHalf4(payload, at + 8, SlotZeroWeight, 0); // Weights: slot 3 zero; +16 bone indices 0.
                    WriteHalf4(payload, at + 20, normal);
                    WriteHalf2(payload, at + 28, v);
                    WriteHalf4(payload, at + 32, lower);
                    WriteHalf4(payload, at + 40, upper);
                    break;
                default:
                    WriteHalf4(payload, at + 8, SlotZeroWeight, 0); // Weights: slot 3 zero; +16 bone indices 0.
                    WriteHalf4(payload, at + 20, normal);
                    StoredColors[v].CopyTo(payload, at + 28);
                    WriteHalf2(payload, at + 32, v);
                    WriteHalf4(payload, at + 36, lower);
                    WriteHalf4(payload, at + 44, upper);
                    break;
            }
        }

        return payload;
    }

    private static void WriteHalf4(byte[] payload, int at, float[] xyz, ushort fourth = 0x3C00)
    {
        for (var c = 0; c < 3; c++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(at + c * 2),
                BitConverter.HalfToUInt16Bits((Half)xyz[c]));
        }

        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(at + 6), fourth);
    }

    private static void WriteHalf2(byte[] payload, int at, int vertex)
    {
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(at),
            BitConverter.HalfToUInt16Bits((Half)Uvs[vertex * 2]));
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(at + 2),
            BitConverter.HalfToUInt16Bits((Half)Uvs[vertex * 2 + 1]));
    }

    private static void AvObject(BinaryWriter writer, string name)
    {
        SizedString(writer, name);
        writer.Write(0u); // Num Extra Data.
        writer.Write(-1); // Controller.
        writer.Write((ushort)0x0E); // Flags.
        Floats(writer, IdentityTransform); // Translation, Rotation, Scale.
        writer.Write(0u); // Num Properties.
        writer.Write(-1); // Collision Object.
    }

    private static void SizedString(BinaryWriter writer, string text)
    {
        writer.Write((uint)text.Length);
        writer.Write(Encoding.ASCII.GetBytes(text));
    }

    private static void Floats(BinaryWriter writer, float[] values)
    {
        foreach (var value in values)
        {
            writer.Write(value);
        }
    }
}
