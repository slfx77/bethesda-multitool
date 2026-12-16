using BethesdaMultitool.Core.Formats.Nif.GeometryAnalysis;

namespace BethesdaMultitool.Core.Formats.Nif.Skinning;

/// <summary>
///     One partition of a skinned Oblivion Xbox 360 model as its NiSkinPartition stores it: the bones and the faces,
///     and no vertex map, weights or bone indices, because the packed rows hold those in partition order.
/// </summary>
/// <param name="VertexCount">Num Vertices: how many packed rows are this partition's.</param>
/// <param name="TriangleCount">Num Triangles.</param>
/// <param name="Bones">The skin's bones the partition's rows name.</param>
/// <param name="StripLengths">The strips' lengths; empty for a triangle list.</param>
/// <param name="Faces">The strips' points one after another, or the triangles; empty when none are stored.</param>
internal sealed record NifOblivionXboxSkinPartition(
    ushort VertexCount,
    ushort TriangleCount,
    ushort[] Bones,
    ushort[] StripLengths,
    ushort[] Faces)
{
    /// <summary>The weights a vertex has, on every partition of the disc.</summary>
    public const int WeightsPerVertex = 4;

    /// <summary>Reads a whole NiSkinPartition block.</summary>
    /// <param name="reader">A reader at the block's start.</param>
    /// <param name="boneCount">The skin's bones.</param>
    /// <exception cref="InvalidDataException">The block is not the form the disc's packed skins have.</exception>
    /// <exception cref="EndOfStreamException">The block ends early.</exception>
    public static List<NifOblivionXboxSkinPartition> ReadAll(BinaryReader reader, int boneCount)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var count = reader.ReadUInt32();
        var partitions = new List<NifOblivionXboxSkinPartition>();
        for (var p = 0u; p < count; p++)
        {
            partitions.Add(Read(reader, boneCount));
        }

        return partitions;
    }

    /// <summary>The partition's triangles in its own vertex numbers, without those that repeat a vertex.</summary>
    public ushort[] Triangles()
    {
        if (StripLengths.Length > 0)
        {
            var strips = new List<ushort[]>(StripLengths.Length);
            var at = 0;
            foreach (var length in StripLengths)
            {
                strips.Add(Faces[at..(at + length)]);
                at += length;
            }

            return NifTriStripExtractor.ConvertStripsToTriangles(strips);
        }

        var kept = new List<ushort>(Faces.Length);
        for (var t = 0; t < Faces.Length; t += 3)
        {
            if (Faces[t] != Faces[t + 1] && Faces[t + 1] != Faces[t + 2] && Faces[t] != Faces[t + 2])
            {
                kept.AddRange(Faces.AsSpan(t, 3));
            }
        }

        return [.. kept];
    }

    private static NifOblivionXboxSkinPartition Read(BinaryReader reader, int boneCount)
    {
        var vertices = reader.ReadUInt16();
        var triangles = reader.ReadUInt16();
        var bones = new ushort[reader.ReadUInt16()];
        var lengths = new ushort[reader.ReadUInt16()];
        var weights = reader.ReadUInt16();
        ReadInto(reader, bones);
        if (weights != WeightsPerVertex)
        {
            throw new InvalidDataException($"a partition gives its vertices {weights} weights, not four");
        }

        if (reader.ReadByte() != 0 || reader.ReadByte() != 0)
        {
            throw new InvalidDataException("a partition stores its own vertex map or weights beside the packed rows");
        }

        ReadInto(reader, lengths);
        var faces = reader.ReadByte() == 0
            ? []
            : new ushort[lengths.Length > 0 ? lengths.Sum(static length => length) : triangles * 3];
        ReadInto(reader, faces);
        if (reader.ReadByte() != 0)
        {
            throw new InvalidDataException("a partition stores its own bone indices beside the packed rows");
        }

        if (bones.Any(bone => bone >= boneCount) || faces.Any(vertex => vertex >= vertices))
        {
            throw new InvalidDataException("a partition names a bone or a vertex that does not exist");
        }

        return new NifOblivionXboxSkinPartition(vertices, triangles, bones, faces.Length == 0 ? [] : lengths, faces);
    }

    private static void ReadInto(BinaryReader reader, ushort[] values)
    {
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = reader.ReadUInt16();
        }
    }
}
