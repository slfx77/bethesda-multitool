using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Skinning;
using BethesdaMultitool.Core.Formats.Nif.Skinning;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>The body parts that a Skyrim shape is divided into, with the triangles of each in the shape's own numbering.</summary>
/// <param name="Ids">The stored body part numbers.</param>
/// <param name="Triangles">The triangles of each part.</param>
internal sealed record SkyrimBodyPartitions(int[] Ids, ushort[][] Triangles)
{
    /// <summary>Reads the parts of a shape and proves that together they are the whole shape.</summary>
    /// <param name="data">The model file.</param>
    /// <param name="nif">Its blocks.</param>
    /// <param name="mesh">The shape.</param>
    /// <param name="skin">The skin kept with it; the Special Edition stores the parts there.</param>
    /// <returns>The parts, or null for a shape that has none.</returns>
    /// <exception cref="InvalidDataException">The stored parts are incomplete or do not match the shape.</exception>
    internal static SkyrimBodyPartitions? Read(byte[] data, NifInfo nif, RenderableSubmesh mesh,
        NifExportExtractor.ExtractedSkinBinding? skin)
    {
        var shape = mesh.SourceBlockIndex is { } index && index >= 0 && index < nif.Blocks.Count
            ? nif.Blocks[index] : throw new InvalidDataException("Skyrim mesh has no original shape identity.");
        var special = !nif.IsBigEndian && nif.BinaryVersion == 0x14020007 && nif.UserVersion == 12 && nif.BsVersion == 100;
        return special ? ReadSpecialEdition(mesh, skin) : ReadOriginal(data, nif, shape, mesh);
    }

    private static SkyrimBodyPartitions? ReadOriginal(byte[] data, NifInfo nif, BlockInfo shape, RenderableSubmesh mesh)
    {
        var skinIndex = NifBlockParsers.ParseShapeSkinInstanceRef(data, shape, nif.BsVersion,
            nif.BinaryVersion, nif.IsBigEndian, nif.HasInlineStrings);
        if (skinIndex < 0 || skinIndex >= nif.Blocks.Count ||
            nif.Blocks[skinIndex].TypeName != "BSDismemberSkinInstance")
        {
            return null;
        }
        var skinBlock = nif.Blocks[skinIndex];
        var ids = NifBlockParsers.ParseDismemberPartitions(data, skinBlock, nif.IsBigEndian)
            ?? throw new InvalidDataException("Invalid Skyrim dismember partition identities.");
        var skin = NifSkinBlockParser.ParseNiSkinInstance(data, skinBlock, nif.IsBigEndian, nif.BinaryVersion)
            ?? throw new InvalidDataException("Invalid Skyrim skin instance.");
        if (skin.SkinPartitionRef < 0 || skin.SkinPartitionRef >= nif.Blocks.Count ||
            nif.Blocks[skin.SkinPartitionRef].TypeName != "NiSkinPartition")
        {
            throw new InvalidDataException("Skyrim dismember source has no corresponding NiSkinPartition.");
        }
        var block = nif.Blocks[skin.SkinPartitionRef];
        var partitions = NifSkinPartitionParser.ExtractTrianglePartitions(data, block.DataOffset,
            block.Size, nif.IsBigEndian, nif.BsVersion);
        if (partitions is null || partitions.Length != ids.Length)
        {
            throw new InvalidDataException("Skyrim body identities and triangle partitions do not correspond.");
        }
        _ = OriginalSkyrimBipedState.SelectTriangles(mesh.Triangles, mesh.Positions.Length / 3, partitions, new bool[ids.Length]);
        return new SkyrimBodyPartitions([.. ids], partitions);
    }

    /// <summary>Uses already-validated K5 source partition order and maps local indices back to shape indices once.</summary>
    private static SkyrimBodyPartitions? ReadSpecialEdition(RenderableSubmesh mesh, NifExportExtractor.ExtractedSkinBinding? skin)
    {
        if (skin is not { SourcePartitionBlockIndex: >= 0, SourcePartitions: { } sourcePartitions })
        {
            throw new InvalidDataException("SSE actor mesh has no retained source partition association.");
        }
        var partitions = new ushort[sourcePartitions.Count][];
        for (var ordinal = 0; ordinal < sourcePartitions.Count; ordinal++)
        {
            var partition = sourcePartitions[ordinal];
            if (partition.Ordinal != ordinal || partition.VertexMap is not { } map || partition.Triangles is not { } faces)
            {
                throw new InvalidDataException("SSE actor partitions have incomplete ordered maps or faces.");
            }
            var mapped = new ushort[faces.Indices.Length];
            for (var index = 0; index < mapped.Length; index++)
            {
                if ((uint)faces.Indices[index] >= (uint)map.Count)
                {
                    throw new InvalidDataException("SSE actor partition has an invalid local triangle index.");
                }
                mapped[index] = map[faces.Indices[index]];
            }
            partitions[ordinal] = mapped;
        }
        _ = OriginalSkyrimBipedState.SelectTriangles(mesh.Triangles, mesh.VertexCount, partitions, new bool[partitions.Length]);
        if (skin.SourceBodyParts is not { } bodyParts)
        {
            return null;
        }
        return bodyParts.Count == partitions.Length
            ? new SkyrimBodyPartitions([.. bodyParts.Select(part => (int)part.BodyPart)], partitions)
            : throw new InvalidDataException("SSE body identities and source partitions do not correspond.");
    }
}
