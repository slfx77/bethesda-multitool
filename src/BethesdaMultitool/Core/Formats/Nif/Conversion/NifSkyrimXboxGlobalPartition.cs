// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.GeometryAnalysis;
using BethesdaMultitool.Core.Formats.Nif.Skinning;

namespace BethesdaMultitool.Core.Formats.Nif.Conversion;

/// <summary>Converts original Xbox Global VB face indices and shared vertex rows to local PC skin partitions.</summary>
internal sealed record NifSkyrimXboxGlobalPartition(ushort[] VertexMap, ushort[] ShapeTriangles, PackedGeometryData Influences)
{
    internal static NifSkyrimXboxGlobalPartition? Normalize(NifSkinPartitionExpander.SkinPartitionData skin,
        PackedGeometryData packed, ushort shapeVertices)
    {
        if (skin.Partitions.All(part => part.GlobalVertexBuffer == 0))
        {
            return null;
        }
        if (packed.NumVertices != shapeVertices || skin.Partitions.Any(part => part.GlobalVertexBuffer != 1))
        {
            throw new InvalidDataException("Unsupported Skyrim Xbox global vertex buffer or mixed partition storage.");
        }

        var rows = skin.Partitions.Sum(part => (int)part.NumVertices);
        if (rows > ushort.MaxValue)
        {
            throw new InvalidDataException("Skyrim Xbox local partition row count exceeds the supported range.");
        }
        var vertexMap = new ushort[rows];
        var weights = new float[rows * 4];
        var indices = new byte[rows * 4];
        var triangles = new List<ushort>();
        var row = 0;
        foreach (var part in skin.Partitions)
        {
            if (!part.HasVertexMap || part.VertexMap.Length != part.NumVertices || part.NumStrips != 0 ||
                !part.HasFaces || part.Triangles is not { } faces || part.NumWeightsPerVertex != 4 ||
                part.HasVertexWeights || part.HasBoneIndices)
            {
                throw new InvalidDataException("Unsupported Skyrim Xbox global skin partition storage.");
            }
            var localByVertex = new Dictionary<ushort, ushort>(part.NumVertices);
            for (var local = 0; local < part.NumVertices; local++, row++)
            {
                var vertex = part.VertexMap[local];
                if (vertex >= shapeVertices || !localByVertex.TryAdd(vertex, (ushort)local))
                {
                    throw new InvalidDataException("Invalid Skyrim Xbox global partition vertex map.");
                }
                vertexMap[row] = vertex;
                packed.BoneWeights.AsSpan(vertex * 4, 4).CopyTo(weights.AsSpan(row * 4, 4));
                packed.BoneIndices.AsSpan(vertex * 4, 4).CopyTo(indices.AsSpan(row * 4, 4));
            }
            for (var triangle = 0; triangle < part.NumTriangles; triangle++)
            {
                for (var corner = 0; corner < 3; corner++)
                {
                    var vertex = faces[triangle, corner];
                    if (!localByVertex.TryGetValue(vertex, out var local))
                    {
                        throw new InvalidDataException("Skyrim Xbox global face references a vertex outside its partition.");
                    }
                    triangles.Add(vertex);
                    faces[triangle, corner] = local;
                }
            }
            part.GlobalVertexBuffer = 0;
        }
        return new NifSkyrimXboxGlobalPartition(vertexMap, [.. triangles], new PackedGeometryData
        {
            IsSkyrimXboxPacked = true,
            IsSkyrimXboxPackedSkin = true,
            NumVertices = (ushort)rows,
            BoneWeights = weights,
            BoneIndices = indices
        });
    }
}
