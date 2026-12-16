// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Skinning;

/// <summary>Bridges strict K5 partition geometry and skin views into the existing native mesh export carrier.</summary>
/// <remarks>Per-extraction state borrows immutable bytes. No actor, body-morph or other NIF revision is admitted.
/// Work and owned storage are linear in the decoded blocks, vertices, influences and partition faces.
/// Source vertex order, palette slots and triangle order remain unchanged; no fallback weights are invented.</remarks>
internal sealed class SkyrimSePartitionMeshReader
{
    private readonly byte[] _data;
    private readonly NifInfo _nif;
    private readonly Lazy<NifBlockDecoder> _decoder;
    private readonly Dictionary<int, NifDecodedBlock> _blocks = [];

    /// <summary>Creates a reader for one exact little-endian Skyrim Special Edition source.</summary>
    internal SkyrimSePartitionMeshReader(byte[] data, NifInfo nif)
    {
        if (nif.IsBigEndian || nif.BinaryVersion != 0x14020007 || nif.UserVersion != 12 || nif.BsVersion != 100)
        {
            throw new NotSupportedException("Partition-backed meshes require the exact Skyrim SE NIF profile.");
        }
        _data = data;
        _nif = nif;
        _decoder = new Lazy<NifBlockDecoder>(() =>
        {
            var decoder = new NifBlockDecoder(NifSchema.LoadEmbedded(), nif, data);
            decoder.ValidateLayout();
            return decoder;
        });
    }

    /// <summary>Creates a reader when the file is of the one kind that keeps vertices in skin partitions; null otherwise.</summary>
    /// <param name="data">The bytes of the file.</param>
    /// <param name="nif">Its parsed header.</param>
    internal static SkyrimSePartitionMeshReader? TryCreate(byte[] data, NifInfo nif) =>
        nif is { IsBigEndian: false, BinaryVersion: 0x14020007, UserVersion: 12, BsVersion: 100 }
            ? new SkyrimSePartitionMeshReader(data, nif)
            : null;

    /// <summary>Reads a skinned partition-backed shape, or returns null for an unrelated/static shape.</summary>
    /// <exception cref="InvalidDataException">The linked source data is incomplete or inconsistent.</exception>
    /// <exception cref="NotSupportedException">The native carrier cannot represent the selected source.</exception>
    internal (RenderableSubmesh Geometry, NifExportExtractor.ExtractedSkinBinding Skin)? Read(
        int shapeIndex, IReadOnlyDictionary<int, Matrix4x4> worldTransforms)
    {
        var type = _nif.Blocks[shapeIndex].TypeName;
        if (!NifSkyrimSeShapeData.IsVertexDataShape(type))
        {
            return null;
        }
        var header = NifSceneGraphBlockReader.ParseBsTriShapeHeader(_data, _nif.Blocks[shapeIndex],
            _nif.BsVersion, _nif.BinaryVersion, false);
        if (header is null || header.Value.SkinRef < 0)
        {
            return null;
        }
        var shape = Block(shapeIndex);
        var skinRef = shape.Root.Get<NifRefValue>("Skin").Index;
        if (skinRef < 0)
        {
            return null;
        }
        var isDynamic = type == NifSkyrimSeShapeData.DynamicTriShapeType;
        if (type is not ("BSTriShape" or "BSDynamicTriShape") || Integer(shape.Root, "Data Size") != 0)
        {
            throw new NotSupportedException("This native Skyrim SE bridge requires partition-backed ordinary or dynamic triangle geometry.");
        }
        var skinBlock = Block(skinRef);
        if (skinBlock.Type is not ("NiSkinInstance" or "BSDismemberSkinInstance"))
        {
            throw new NotSupportedException("Skyrim SE partition geometry requires a NiSkinInstance-family binding.");
        }
        var instance = NifSkinInstanceView.Read(skinBlock, skinBlock.Type == "BSDismemberSkinInstance");
        var dataBlock = Block(instance.DataLink, "NiSkinData");
        var skinData = NifSkinDataView.Read(dataBlock);
        var partitionBlock = Block(instance.PartitionLink, "NiSkinPartition");
        var vertices = partitionBlock.Root.Get<NifArrayValue>("Vertex Data");
        var count = vertices.Count;
        if (count == 0 || count > ushort.MaxValue || instance.Bones.Count == 0 ||
            instance.Bones.Count != skinData.Bones.Count)
        {
            throw new InvalidDataException("Skyrim SE geometry and skin counts do not describe a complete binding.");
        }
        var partitions = NifSkinPartitionView.ReadAll(partitionBlock, instance.Bones.Count, count,
            trianglesInShapeIndices: true);
        if (instance.BodyParts is { } bodyParts && bodyParts.Count != partitions.Count)
        {
            throw new InvalidDataException("Skyrim SE dismember and geometry partition counts differ.");
        }
        var influenceResult = skinData.StoresWeights
            ? NifModelSkinInfluences.FromSkinData(dataBlock, skinData, count)
            : NifModelSkinInfluences.FromPartitions(partitions, count);
        var influences = influenceResult.Influences ??
            throw new NotSupportedException(influenceResult.Detail ?? "Skyrim SE source influences are unavailable.");
        var rows = new (int BoneIdx, float Weight)[count][];
        for (var vertex = 0; vertex < count; vertex++)
        {
            rows[vertex] = new (int, float)[influences.InfluencesPerVertex];
            var hasPositiveWeight = false;
            for (var slot = 0; slot < rows[vertex].Length; slot++)
            {
                var index = vertex * rows[vertex].Length + slot;
                var weight = influences.Weights[index];
                if (!float.IsFinite(weight) || weight < 0f)
                {
                    throw new NotSupportedException("The native Skyrim SE bridge requires finite nonnegative influences.");
                }
                hasPositiveWeight |= weight > 0f;
                rows[vertex][slot] = (influences.JointIndices[index], weight);
            }
            // The current native pose consumer treats an empty positive row as rigid geometry.
            if (!hasPositiveWeight)
            {
                throw new NotSupportedException("The native Skyrim SE bridge requires a positive influence for every vertex.");
            }
        }
        var names = new string[instance.Bones.Count];
        var binds = new Matrix4x4[names.Length];
        for (var bone = 0; bone < names.Length; bone++)
        {
            var block = Block(instance.Bones[bone]);
            if (!NifSceneGraphWalker.NodeTypes.Contains(block.Type) || !worldTransforms.ContainsKey(block.Index) ||
                !skinData.Bones[bone].Transform.IsFinite)
            {
                throw new InvalidDataException("Skyrim SE bone links and inverse binds must be complete and finite.");
            }
            names[bone] = NifBlockParsers.ReadBlockName(_data, _nif.Blocks[block.Index], _nif) ??
                throw new InvalidDataException("Skyrim SE bone names must be present.");
            binds[bone] = skinData.Bones[bone].Transform.ToMatrix();
            if (!SceneAffineTransform.IsFiniteAffine(binds[bone]))
            {
                throw new InvalidDataException("Skyrim SE composed inverse binds must be finite affine matrices.");
            }
        }
        var indices = Triangles(partitionBlock, partitions);
        var descriptor = partitionBlock.Root.Get<NifIntegerValue>("Vertex Desc").RawBits;
        var hasStoredPositions = ((descriptor >> 44) & 1) != 0;
        var stride = ValidateDescriptor(descriptor, isDynamic);
        var span = partitionBlock.Spans.Single(field => field.Path == "Vertex Data");
        if (Integer(partitionBlock.Root, "Vertex Size") != stride ||
            Integer(partitionBlock.Root, "Data Size") != checked(count * stride) || span.Length != count * stride)
        {
            throw new InvalidDataException("Skyrim SE vertex descriptor does not tile its source buffer.");
        }
        var streams = BsVertexDataDecoder.Decode(_data, span.Offset, count, descriptor, true, false,
            hasStoredPositions);
        if (isDynamic)
        {
            ApplyDynamicPositions(shape, streams, hasStoredPositions);
        }
        if (streams.Positions.Any(value => !float.IsFinite(value)) ||
            streams.Uvs?.Any(value => !float.IsFinite(value)) == true ||
            streams.Bitangents?.Any(value => !float.IsFinite(value)) == true)
        {
            throw new InvalidDataException("Skyrim SE native vertex attributes must be finite.");
        }
        return (new RenderableSubmesh
        {
            Positions = streams.Positions,
            Triangles = indices,
            Normals = streams.Normals,
            // The vector stored in three pieces runs along U, the whole one along V.
            Tangents = streams.Bitangents,
            Bitangents = streams.Tangents,
            UVs = streams.Uvs,
            VertexColors = streams.Colors,
            SourceBlockIndex = shapeIndex
        }, new NifExportExtractor.ExtractedSkinBinding
        {
            BoneBlockIndices = instance.Bones.ToArray(),
            BoneNames = names,
            InverseBindMatrices = binds,
            PerVertexInfluences = rows,
            SourcePartitionBlockIndex = partitionBlock.Index,
            SourcePartitions = partitions,
            SourceBodyParts = instance.BodyParts
        });
    }

    /// <summary>Uses the strict source Vector4 array for dynamic rest positions and absent packed bitangent X.</summary>
    /// <param name="shape">The strictly decoded original BSDynamicTriShape.</param>
    /// <param name="streams">Owned partition attributes whose position and optional bitangent-X lanes are replaced.</param>
    /// <param name="hasStoredPositions">Whether the partition descriptor already stores a position and bitangent X.</param>
    /// <exception cref="InvalidDataException">The dynamic array does not exactly match the partition vertex count.</exception>
    /// <remarks>Matches the existing K5 typed reader: xyz are the authored dynamic rest positions. When the partition
    /// lacks positions, w supplies bitangent X (the K5 interpretation remains Assumed; nif.xml leaves w unnamed).</remarks>
    private static void ApplyDynamicPositions(NifDecodedBlock shape, BsVertexBuffers streams, bool hasStoredPositions)
    {
        var count = streams.Positions.Length / 3;
        if (!shape.Root.TryGet("Vertices", out var value) ||
            value is not NifFloatArrayValue { ComponentsPerElement: 4 } vertices || vertices.Count != count ||
            Integer(shape.Root, "Dynamic Data Size") != checked(count * 16))
        {
            throw new InvalidDataException("Skyrim SE dynamic positions must exactly match their partition vertex count.");
        }
        for (var vertex = 0; vertex < count; vertex++)
        {
            var offset = vertex * 3;
            streams.Positions[offset] = vertices.Get(vertex, 0);
            streams.Positions[offset + 1] = vertices.Get(vertex, 1);
            streams.Positions[offset + 2] = vertices.Get(vertex, 2);
            if (!hasStoredPositions && streams.Bitangents is { } bitangents)
            {
                bitangents[offset] = vertices.Get(vertex, 3);
            }
        }
    }

    /// <summary>Decodes one linked block exactly once, retaining its original index.</summary>
    private NifDecodedBlock Block(int index, string? type = null)
    {
        if ((uint)index >= (uint)_nif.Blocks.Count || type is not null && _nif.Blocks[index].TypeName != type)
        {
            throw new InvalidDataException("Skyrim SE mesh references an absent or incompatible source block.");
        }
        if (!_blocks.TryGetValue(index, out var result))
        {
            try
            {
                result = _decoder.Value.Decode(index, NifDecodeMode.Strict);
            }
            catch (NifDecodeException error)
            {
                throw new InvalidDataException(error.Message, error);
            }
            _blocks.Add(index, result);
        }
        return result;
    }

    /// <summary>Reads a bounded nonnegative source count from its strict value tree.</summary>
    private static int Integer(NifStructValue value, string field) => checked((int)value.Get<NifIntegerValue>(field).Value);

    /// <summary>Retains shape-indexed triangles in partition order and rejects a contradictory copy.</summary>
    private static ushort[] Triangles(NifDecodedBlock block, IReadOnlyList<NifSkinPartitionView> partitions)
    {
        var stored = block.Root.Get<NifArrayValue>("Partitions");
        var triangles = new List<ushort>();
        for (var ordinal = 0; ordinal < partitions.Count; ordinal++)
        {
            var partition = partitions[ordinal];
            var fields = (NifStructValue)stored.Items[ordinal];
            var copy = fields.Get<NifUInt16ArrayValue>("Triangles Copy").Values;
            if (partition.StripCount != 0 || partition.Triangles is null || partition.VertexMap is null)
            {
                throw new NotSupportedException("The native Skyrim SE bridge requires complete partition triangle lists.");
            }
            var original = fields.Get<NifUInt16ArrayValue>("Triangles").Values;
            if (!copy.SequenceEqual(original))
            {
                throw new InvalidDataException("Skyrim SE partition triangles disagree with their stored copy.");
            }
            triangles.AddRange(copy.ToArray());
        }
        if (triangles.Count == 0)
        {
            throw new InvalidDataException("Skyrim SE partition geometry contains no drawable triangles.");
        }
        return triangles.ToArray();
    }

    /// <summary>Checks each packed offset against the existing strict SSE sequential field layout.</summary>
    /// <param name="descriptor">The original partition vertex descriptor.</param>
    /// <param name="isDynamic">Whether the source shape supplies its own strictly decoded position array.</param>
    /// <returns>The validated number of bytes per packed vertex.</returns>
    private static int ValidateDescriptor(ulong descriptor, bool isDynamic)
    {
        var flags = (int)((descriptor >> 44) & 0xfff);
        if ((!isDynamic && (flags & 1) == 0) || (flags & ~0x57b) != 0 ||
            (flags & 0x10) != 0 && (flags & 8) == 0)
        {
            throw new NotSupportedException("The native Skyrim SE bridge does not support this vertex descriptor.");
        }
        var offset = (flags & 1) != 0 ? 16 : 0;
        Check(2, 8, 4);
        Check(8, 16, 4);
        Check(0x10, 20, 4);
        Check(0x20, 24, 4);
        Check(0x40, 28, 12);
        if ((flags & 0x100) != 0)
        {
            offset += 4;
        }
        if ((int)(descriptor & 15) * 4 != offset)
        {
            throw new InvalidDataException("Skyrim SE packed stride disagrees with its decoded fields.");
        }
        return offset;

        // The existing byte decoder uses these nibbles, whereas the schema decoder walks fields in order.
        void Check(int flag, int shift, int bytes)
        {
            if ((flags & flag) == 0)
            {
                return;
            }
            if ((int)((descriptor >> shift) & 15) * 4 != offset)
            {
                throw new InvalidDataException("Skyrim SE packed attribute offset disagrees with its decoded fields.");
            }
            offset += bytes;
        }
    }
}
