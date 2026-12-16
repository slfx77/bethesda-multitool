using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     A hand-laid skinned model in the form of Oblivion's Xbox 360 disc, and the same model in the form the PC game's
///     files have: a root, two bones, one NiTriShape of seven vertices in two skin partitions (a strip of four, a list
///     of three), its NiTriShapeData, skin instance, skin data and skin partitions, and a
///     BSPackedAdditionalGeometryData in the skinned layout L3 or, with colors, L4. Every field is written here from
///     nif.xml's field order, never by a production writer, schema, layout table or reader.
/// </summary>
/// <remarks>
///     The first partition's bones are stored second bone first, so a reader that takes a local index for one of the
///     skin's bones names the wrong bone; the four index bytes run backwards (weight k belongs to byte 3 - k), so a
///     reader that takes them forwards names the wrong bone too; vertex 0's fourth weight is the marker 1 that stands
///     for none.
/// </remarks>
internal static class SyntheticOblivionXboxSkinnedNif
{
    /// <summary>The shape's block.</summary>
    public const int ShapeBlock = 3;

    /// <summary>The shape's geometry data.</summary>
    public const int DataBlock = 4;

    /// <summary>The packed rows; the PC form's tangent space.</summary>
    public const int PackedBlock = 5;

    /// <summary>The skin instance, followed by its data and its partitions.</summary>
    public const int SkinInstanceBlock = 6;

    private const int Vertices = 7;
    private const string TangentSpaceName = "Tangent space (binormal & tangent vectors)";

    /// <summary>Three a vertex, every one exact in binary16.</summary>
    public static readonly float[] Positions =
        [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0.5f, 1f, 1f, 0f, 2f, 0f, 0f, 3f, 0f, 0.25f, 2f, 1f, -0.5f];

    /// <summary>Two a vertex.</summary>
    public static readonly float[] Uvs =
        [0f, 0f, 0.25f, 0f, 0f, 0.25f, 0.25f, 0.25f, 0.5f, 0f, 0.75f, 0f, 0.5f, 0.25f];

    /// <summary>Four a vertex, as the PC form has them: vertex 0's fourth is 0, not the stored marker.</summary>
    public static readonly float[] Weights =
    [
        1f, 0f, 0f, 0f,
        0.75f, 0.25f, 0f, 0f,
        0.5f, 0.5f, 0f, 0f,
        0.25f, 0.75f, 0f, 0f,
        1f, 0f, 0f, 0f,
        1f, 0f, 0f, 0f,
        1f, 0f, 0f, 0f
    ];

    /// <summary>The bone of each weight in its partition's own numbers.</summary>
    public static readonly byte[] LocalBones =
    [
        0, 0, 0, 0,
        0, 1, 0, 0,
        0, 1, 0, 0,
        0, 1, 0, 0,
        0, 0, 0, 0,
        0, 0, 0, 0,
        0, 0, 0, 0
    ];

    /// <summary>
    ///     The triangles in the shape's numbers: the strip 0 1 2 3 and the list 0 1 2 of the second partition, whose
    ///     first vertex is the shape's fifth.
    /// </summary>
    public static readonly ushort[] Triangles = [0, 1, 2, 1, 3, 2, 4, 5, 6];

    /// <summary>The color bytes of every vertex as stored: A, R, G, B.</summary>
    private static readonly byte[] StoredColor = [0x80, 0x10, 0x50, 0xFF];

    private static readonly float[] Normal = [0f, 0f, 1f];
    private static readonly float[] Lower = [1f, 0f, 0f];
    private static readonly float[] Upper = [0f, 1f, 0f];
    private static readonly float[] Bound = [1.5f, 0.5f, 0f, 2f];

    /// <summary>Rotation, then Translation, then Scale: NiSkinData's order.</summary>
    private static readonly float[] SkinTransform = [1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f];

    private static readonly string[] DiscTypes =
    [
        "NiNode", "NiTriShape", "NiTriShapeData", "BSPackedAdditionalGeometryData", "NiSkinInstance", "NiSkinData",
        "NiSkinPartition"
    ];

    /// <summary>The disc's form.</summary>
    /// <param name="colors">Layout L4, whose rows hold colors, instead of L3.</param>
    /// <param name="weightsPerVertex">
    ///     The partitions' Num Weights Per Vertex: 4 on the disc; another number is a form no reader knows.
    /// </param>
    /// <param name="partitionVertices">The first partition's Num Vertices: 4, the rows it has.</param>
    public static byte[] BuildDisc(bool colors = false, ushort weightsPerVertex = 4, ushort partitionVertices = 4)
    {
        return File(DiscTypes, 3, writer =>
        {
            Shape(writer, []);
            DiscGeometry(writer);
            PackedRows(writer, colors);
            SkinInstance(writer);
            DiscSkinData(writer);
            writer.Write(2u); // Num Partitions.
            DiscPartition(writer, partitionVertices, 2, [1, 0], [4], [0, 1, 2, 3], weightsPerVertex);
            DiscPartition(writer, 3, 1, [1], [], [0, 1, 2], weightsPerVertex);
        });
    }

    /// <summary>The same model as a PC file has it: the bytes the expander must write.</summary>
    /// <param name="colors">With colors.</param>
    public static byte[] BuildPc(bool colors = false)
    {
        return File([.. DiscTypes, "NiBinaryExtraData"], 7, writer =>
        {
            Shape(writer, [PackedBlock]);
            PcGeometry(writer, colors);
            SizedString(writer, TangentSpaceName);
            writer.Write(Vertices * 24);
            ForEveryVertex(writer, Upper);
            ForEveryVertex(writer, Lower);
            SkinInstance(writer);
            PcSkinData(writer);
            writer.Write(2u); // Num Partitions.
            PcPartition(writer, 0, 4, 2, [1, 0], [4], [0, 1, 2, 3]);
            PcPartition(writer, 4, 3, 1, [1], [], [0, 1, 2]);
        });
    }

    /// <summary>The header, the root and its two bones, the given blocks 3 to 8 and the footer.</summary>
    private static byte[] File(string[] types, ushort packedType, Action<BinaryWriter> blocks)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.Latin1, leaveOpen: true);
        writer.Write(Encoding.ASCII.GetBytes("Gamebryo File Format, Version 20.0.0.5\n"));
        writer.Write(0x14000005u);
        writer.Write((byte)1); // Little-endian.
        writer.Write(11u); // User Version.
        writer.Write(9u); // Num Blocks.
        writer.Write(11u); // BS Version, then Author, Process Script and Export Script.
        writer.Write((byte)5);
        writer.Write(Encoding.ASCII.GetBytes("test\0"));
        writer.Write((byte)1);
        writer.Write((byte)0);
        writer.Write((byte)1);
        writer.Write((byte)0);
        writer.Write((ushort)types.Length);
        foreach (var type in types)
        {
            SizedString(writer, type);
        }

        Numbers(writer, [0, 0, 0, 1, 2, packedType, 4, 5, 6]);
        writer.Write(0u); // Groups.
        Node(writer, "Root", [1, 2, ShapeBlock]);
        Node(writer, "Bone A", []);
        Node(writer, "Bone B", []);
        blocks(writer);
        writer.Write(1u); // Footer: Num Roots, then root 0.
        writer.Write(0);
        writer.Flush();
        return stream.ToArray();
    }

    private static void Node(BinaryWriter writer, string name, int[] children)
    {
        Object(writer, name, []);
        writer.Write(children.Length);
        foreach (var child in children)
        {
            writer.Write(child);
        }

        writer.Write(0u); // Num Effects.
    }

    private static void Shape(BinaryWriter writer, int[] extraData)
    {
        Object(writer, "Shape", extraData);
        writer.Write(DataBlock);
        writer.Write(SkinInstanceBlock);
        writer.Write((byte)0); // Has Shader.
    }

    private static void Object(BinaryWriter writer, string name, int[] extraData)
    {
        SizedString(writer, name);
        writer.Write(extraData.Length);
        foreach (var extra in extraData)
        {
            writer.Write(extra);
        }

        writer.Write(-1); // Controller.
        writer.Write((ushort)0x0E); // Flags.
        Floats(writer, [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 1f]); // Translation, Rotation, Scale.
        writer.Write(0u); // Num Properties.
        writer.Write(-1); // Collision Object.
    }

    private static void DiscGeometry(BinaryWriter writer)
    {
        writer.Write(0); // Group ID.
        writer.Write((ushort)6); // Num Vertices: 51 shapes of the disc state fewer than their rows, as this one does.
        writer.Write((ushort)0x0102); // Keep Flags and Compress Flags.
        writer.Write((byte)0); // Has Vertices.
        writer.Write((ushort)0x0100); // Data Flags: no UV set here.
        writer.Write((byte)0); // Has Normals.
        Floats(writer, Bound);
        writer.Write((byte)0); // Has Vertex Colors.
        writer.Write((ushort)0x4000); // Consistency Flags.
        writer.Write(PackedBlock); // Additional Data.
        writer.Write((ushort)9); // Num Triangles: the disc's number is seldom the partitions'.
        writer.Write(27u); // Num Triangle Points.
        writer.Write((byte)0); // Has Triangles.
        writer.Write((ushort)1); // Num Match Groups, and one group of two vertices.
        Numbers(writer, [2, 0, 1]);
    }

    private static void PcGeometry(BinaryWriter writer, bool colors)
    {
        writer.Write(0);
        writer.Write((ushort)Vertices);
        writer.Write((ushort)0x0102);
        writer.Write((byte)1);
        Floats(writer, Positions);
        writer.Write((ushort)0x0101); // Data Flags: one UV set.
        writer.Write((byte)1);
        ForEveryVertex(writer, Normal);
        Floats(writer, Bound);
        writer.Write((byte)(colors ? 1 : 0));
        if (colors)
        {
            ForEveryVertex(writer, [0x10 / 255f, 0x50 / 255f, 1f, 0x80 / 255f]);
        }

        Floats(writer, Uvs);
        writer.Write((ushort)0x4000);
        writer.Write(-1); // Additional Data.
        writer.Write((ushort)3);
        writer.Write(9u);
        writer.Write((byte)1);
        Numbers(writer, Triangles);
        writer.Write((ushort)0); // Num Match Groups.
    }

    private static void SkinInstance(BinaryWriter writer)
    {
        writer.Write(SkinInstanceBlock + 1); // Data.
        writer.Write(SkinInstanceBlock + 2); // Skin Partition.
        writer.Write(0); // Skeleton Root.
        writer.Write(2u); // Num Bones.
        writer.Write(1);
        writer.Write(2);
    }

    /// <summary>The disc keeps each bone's number of vertices and leaves the weights out.</summary>
    private static void DiscSkinData(BinaryWriter writer)
    {
        Floats(writer, SkinTransform);
        writer.Write(2u); // Num Bones.
        writer.Write((byte)0); // Has Vertex Weights.
        foreach (var (count, radius) in new[] { (3, 1f), (7, 2f) })
        {
            Floats(writer, SkinTransform);
            Floats(writer, [0f, 0f, 0f, radius]);
            writer.Write((ushort)count);
        }
    }

    /// <summary>The first partition's local bone 0 is the skin's second bone, its local 1 the first.</summary>
    private static void PcSkinData(BinaryWriter writer)
    {
        Floats(writer, SkinTransform);
        writer.Write(2u);
        writer.Write((byte)1);
        Bone(writer, 1f, [(1, 0.25f), (2, 0.5f), (3, 0.75f)]);
        Bone(writer, 2f, [(0, 1f), (1, 0.75f), (2, 0.5f), (3, 0.25f), (4, 1f), (5, 1f), (6, 1f)]);
    }

    private static void Bone(BinaryWriter writer, float radius, (ushort Vertex, float Weight)[] weights)
    {
        Floats(writer, SkinTransform);
        Floats(writer, [0f, 0f, 0f, radius]);
        writer.Write((ushort)weights.Length);
        foreach (var (vertex, weight) in weights)
        {
            writer.Write(vertex);
            writer.Write(weight);
        }
    }

    private static void DiscPartition(BinaryWriter writer, ushort vertices, ushort triangles, ushort[] bones,
        ushort[] strips, ushort[] faces, ushort weightsPerVertex)
    {
        Numbers(writer, [vertices, triangles, (ushort)bones.Length, (ushort)strips.Length, weightsPerVertex]);
        Numbers(writer, bones);
        writer.Write((byte)0); // Has Vertex Map.
        writer.Write((byte)0); // Has Vertex Weights.
        Numbers(writer, strips);
        writer.Write((byte)1); // Has Faces.
        Numbers(writer, faces);
        writer.Write((byte)0); // Has Bone Indices.
    }

    private static void PcPartition(BinaryWriter writer, int first, int vertices, ushort triangles, ushort[] bones,
        ushort[] strips, ushort[] faces)
    {
        Numbers(writer, [(ushort)vertices, triangles, (ushort)bones.Length, (ushort)strips.Length, 4]);
        Numbers(writer, bones);
        writer.Write((byte)1);
        for (var v = 0; v < vertices; v++)
        {
            writer.Write((ushort)(first + v));
        }

        writer.Write((byte)1);
        Floats(writer, Weights[(first * 4)..((first + vertices) * 4)]);
        Numbers(writer, strips);
        writer.Write((byte)1);
        Numbers(writer, faces);
        writer.Write((byte)1);
        writer.Write(LocalBones[(first * 4)..((first + vertices) * 4)]);
    }

    private static void PackedRows(BinaryWriter writer, bool colors)
    {
        var layout = colors ? "L4" : "L3";
        var table = SyntheticOblivionXboxPackedNif.Table(layout);
        var stride = SyntheticOblivionXboxPackedNif.Stride(layout);
        writer.Write((ushort)Vertices);
        writer.Write((uint)table.Length);
        foreach (var (type, unitSize, offset) in table)
        {
            writer.Write(type);
            writer.Write(unitSize);
            writer.Write(unitSize * Vertices); // Total Size.
            writer.Write((uint)stride);
            writer.Write(0u); // Block Index.
            writer.Write(offset);
            writer.Write((byte)2); // Flags.
        }

        writer.Write(1u); // Num Blocks.
        writer.Write((byte)1); // Has Data.
        writer.Write((uint)(stride * Vertices)); // Block Size.
        writer.Write(1u); // Num Blocks (inner).
        writer.Write(0u); // Block Offsets.
        writer.Write(1u); // Num Data.
        writer.Write((uint)stride);
        for (var v = 0; v < Vertices; v++)
        {
            writer.Write(Row(v, stride, colors));
        }

        writer.Write(253u); // Shader Index.
        writer.Write((uint)stride); // Total Size.
    }

    private static byte[] Row(int vertex, int stride, bool colors)
    {
        var row = new byte[stride];
        Halves(row, 0, [.. Positions.AsSpan(vertex * 3, 3), 1f]);
        Halves(row, 8, Weights.AsSpan(vertex * 4, 4));
        if (vertex == 0)
        {
            Halves(row, 14, [1f]); // The marker: 1 beside three weights that already sum to 1.
        }

        for (var k = 0; k < 4; k++)
        {
            row[16 + 3 - k] = LocalBones[vertex * 4 + k];
        }

        Halves(row, 20, [.. Normal, 1f]);
        if (colors)
        {
            StoredColor.CopyTo(row, 28);
        }

        var after = colors ? 32 : 28;
        Halves(row, after, Uvs.AsSpan(vertex * 2, 2));
        Halves(row, after + 4, [.. Lower, 1f]);
        Halves(row, after + 12, [.. Upper, 1f]);
        return row;
    }

    private static void Halves(byte[] row, int at, ReadOnlySpan<float> values)
    {
        for (var i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(row.AsSpan(at + i * 2),
                BitConverter.HalfToUInt16Bits((Half)values[i]));
        }
    }

    private static void ForEveryVertex(BinaryWriter writer, float[] values)
    {
        for (var v = 0; v < Vertices; v++)
        {
            Floats(writer, values);
        }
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

    private static void Numbers(BinaryWriter writer, ushort[] values)
    {
        foreach (var value in values)
        {
            writer.Write(value);
        }
    }
}
