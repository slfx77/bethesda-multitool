using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Skinning;
using BethesdaMultitool.Core.Formats.Nif.Skinning;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>Original TESV position-only body interpolation over owned copies of the low-weight endpoint.</summary>
internal static class OriginalSkyrimBodyMorph
{
    /// <summary>
    ///     Pairs raw scene children by ordinal and interpolates their extracted positions. Materials,
    ///     normals, transforms, topology and skin bindings remain those of the primary endpoint.
    ///     Invalid or unsupported source correspondence throws before a result is published.
    /// </summary>
    internal static NifExportExtractor.ExtractedScene Apply(byte[] primaryData, NifInfo primaryInfo,
        NifExportExtractor.ExtractedScene primary, byte[] companionData, NifInfo companionInfo,
        NifExportExtractor.ExtractedScene companion, float normalizedWeight)
    {
        ValidateWeight(normalizedWeight);
        var pairs = PairShapes(primaryData, primaryInfo, companionData, companionInfo);
        var companionParts = companion.MeshParts.ToDictionary(part => part.Submesh.SourceBlockIndex);
        var parts = new List<NifExportExtractor.ExtractedMeshPart>(primary.MeshParts.Count);
        foreach (var part in primary.MeshParts)
        {
            var mesh = NpcExportSceneBuilder.CloneSubmesh(part.Submesh);
            if (pairs.TryGetValue(mesh.SourceBlockIndex, out var companionBlock))
            {
                if (!companionParts.TryGetValue(companionBlock, out var other))
                {
                    throw new NotSupportedException("Skyrim weight companion geometry could not be extracted at its paired child ordinal.");
                }
                ValidateGeometry(primaryData, primaryInfo, mesh.SourceBlockIndex);
                ValidateGeometry(companionData, companionInfo, companionBlock);
                var maps = ReadPartitions(primaryData, primaryInfo, mesh.SourceBlockIndex);
                var otherMaps = maps is null ? null : ReadPartitions(companionData, companionInfo, companionBlock)
                    ?? throw new InvalidDataException("Skyrim weight companion has no matching skin partition source.");
                var positions = BlendPositions(mesh.Positions, other.Submesh.Positions, normalizedWeight, maps, otherMaps);
                positions.CopyTo(mesh.Positions, 0);
                // AddSkinnedPart derives the world-space bind positions from these new source positions.
                mesh.BindPosePositions = null;
            }
            parts.Add(new NifExportExtractor.ExtractedMeshPart
            {
                Name = part.Name, Submesh = mesh, Skin = part.Skin,
                ShapeLocalTransform = part.ShapeLocalTransform, ShapeWorldTransform = part.ShapeWorldTransform,
                ParentNodeBlockIndex = part.ParentNodeBlockIndex
            });
        }
        return new NifExportExtractor.ExtractedScene
        {
            Nodes = [.. primary.Nodes], MeshParts = parts,
            NamedNodeWorldTransforms = new(primary.NamedNodeWorldTransforms, primary.NamedNodeWorldTransforms.Comparer)
        };
    }

    /// <summary>
    ///     Returns owned positions using the original ordered partition recurrence. Without partitions,
    ///     each primary vertex uses the companion vertex at the same index. No input array is modified.
    /// </summary>
    internal static float[] BlendPositions(float[] primary, float[] companion, float normalizedWeight,
        IReadOnlyList<ushort[]>? primaryPartitions = null, IReadOnlyList<ushort[]>? companionPartitions = null)
    {
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentNullException.ThrowIfNull(companion);
        ValidateWeight(normalizedWeight);
        if (primary.Length % 3 != 0 || companion.Length % 3 != 0 ||
            primary.Any(value => !float.IsFinite(value)) || companion.Any(value => !float.IsFinite(value)))
        {
            throw new InvalidDataException("Skyrim weight endpoints require complete finite position triples.");
        }
        if ((primaryPartitions is null) != (companionPartitions is null))
        {
            throw new InvalidDataException("Skyrim weight interpolation requires both partition maps or neither.");
        }
        var count = primaryPartitions is null ? 0 : Math.Min(32, Math.Min(primaryPartitions.Count, companionPartitions!.Count));
        if (primaryPartitions is null)
        {
            if (companion.Length < primary.Length)
            {
                throw new InvalidDataException("Skyrim weight companion has fewer vertices than the primary endpoint.");
            }
        }
        else
        {
            for (var partition = 0; partition < count; partition++)
            {
                var first = primaryPartitions[partition];
                var second = companionPartitions![partition];
                if (first is null || second is null || second.Length < first.Length)
                {
                    throw new InvalidDataException("Skyrim weight partition maps do not have corresponding entries.");
                }
                for (var index = 0; index < first.Length; index++)
                {
                    if (first[index] >= primary.Length / 3 || second[index] >= companion.Length / 3)
                    {
                        throw new InvalidDataException("Skyrim weight partition map references an unavailable vertex.");
                    }
                }
            }
        }
        var result = (float[])primary.Clone();
        var primaryFactor = 1f - normalizedWeight;
        // TESV stores both subtractions separately, including the second 1 - t in the geometry routine.
        var companionFactor = 1f - primaryFactor;
        if (primaryPartitions is null)
        {
            for (var vertex = 0; vertex < primary.Length / 3; vertex++)
            {
                BlendVertex(result, companion, vertex, vertex, primaryFactor, companionFactor);
            }
        }
        else
        {
            for (var partition = 0; partition < count; partition++)
            {
                var first = primaryPartitions[partition];
                var second = companionPartitions![partition];
                for (var index = 0; index < first.Length; index++)
                {
                    BlendVertex(result, companion, first[index], second[index], primaryFactor, companionFactor);
                }
            }
        }
        return result;
    }

    /// <summary>Rejects weights outside the intermediate normalized actor range.</summary>
    private static void ValidateWeight(float weight)
    {
        if (!float.IsFinite(weight) || weight <= 0f || weight >= 1f)
        {
            throw new ArgumentOutOfRangeException(nameof(weight), "An intermediate Skyrim weight must be strictly between zero and one.");
        }
    }

    /// <summary>Updates one private position using independently rounded products and addition.</summary>
    private static void BlendVertex(float[] target, float[] companion, int targetVertex, int companionVertex,
        float primaryFactor, float companionFactor)
    {
        for (var axis = 0; axis < 3; axis++)
        {
            var left = Multiply(target[targetVertex * 3 + axis], primaryFactor);
            var right = Multiply(companion[companionVertex * 3 + axis], companionFactor);
            var value = left + right;
            if (!float.IsFinite(value))
            {
                throw new InvalidDataException("Skyrim body-weight interpolation produced a nonfinite position.");
            }
            target[targetVertex * 3 + axis] = value;
        }
    }

    /// <summary>Preserves the original float32 product boundary independently of a subsequent addition.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static float Multiply(float value, float factor) => value * factor;

    /// <summary>Pairs complete raw hierarchy slots before drawable filtering, retaining null child ordinals.</summary>
    /// <param name="primaryData">Borrowed primary source bytes.</param>
    /// <param name="primaryInfo">Parsed primary header and block extents.</param>
    /// <param name="companionData">Borrowed companion source bytes.</param>
    /// <param name="companionInfo">Parsed companion header and block extents.</param>
    /// <param name="expectedBsVersion">Explicit caller-qualified source profile: original Skyrim 83 or SSE 100.</param>
    /// <returns>Primary-to-companion shape indices from matching raw child slots.</returns>
    /// <exception cref="InvalidDataException">Required block extents or corresponding node kinds disagree.</exception>
    /// <exception cref="NotSupportedException">The profile, root count or aliased/cyclic hierarchy is unsupported.</exception>
    /// <remarks>Linear work and storage in visited source blocks. SSE 140FEADA0 uses the same child-slot traversal;
    /// arithmetic and geometry admission remain separate in each caller.</remarks>
    internal static Dictionary<int, int> PairShapes(byte[] primaryData, NifInfo primaryInfo,
        byte[] companionData, NifInfo companionInfo, int expectedBsVersion = 83)
    {
        var pending = new Stack<(int Primary, int Companion)>();
        pending.Push((ReadRoot(primaryData, primaryInfo, expectedBsVersion), ReadRoot(companionData, companionInfo, expectedBsVersion)));
        var visitedPrimary = new HashSet<int>();
        var visitedCompanion = new HashSet<int>();
        var result = new Dictionary<int, int>();
        while (pending.TryPop(out var pair))
        {
            if (!visitedPrimary.Add(pair.Primary) || !visitedCompanion.Add(pair.Companion))
            {
                throw new NotSupportedException("Skyrim weight interpolation requires acyclic, unaliased scene children.");
            }
            var first = primaryInfo.Blocks[pair.Primary];
            var second = companionInfo.Blocks[pair.Companion];
            var firstShape = NifSceneGraphWalker.ShapeTypes.Contains(first.TypeName);
            var secondShape = NifSceneGraphWalker.ShapeTypes.Contains(second.TypeName);
            if (firstShape || secondShape)
            {
                if (!firstShape || !secondShape)
                {
                    throw new InvalidDataException("Skyrim weight endpoint child ordinals disagree on geometry.");
                }
                result.Add(pair.Primary, pair.Companion);
                continue;
            }
            var firstNode = NifSceneGraphWalker.NodeTypes.Contains(first.TypeName);
            var secondNode = NifSceneGraphWalker.NodeTypes.Contains(second.TypeName);
            if (!firstNode && !secondNode)
            {
                continue;
            }
            if (!firstNode || !secondNode)
            {
                throw new InvalidDataException("Skyrim weight endpoint child ordinals disagree on scene nodes.");
            }
            var firstChildren = ReadChildren(primaryData, primaryInfo, first);
            var secondChildren = ReadChildren(companionData, companionInfo, second);
            for (var child = Math.Min(firstChildren.Count, secondChildren.Count) - 1; child >= 0; child--)
            {
                if (firstChildren[child] >= 0 && secondChildren[child] >= 0)
                {
                    pending.Push((firstChildren[child], secondChildren[child]));
                }
            }
        }
        return result;
    }

    /// <summary>Reads one authored root for the explicitly selected Skyrim source profile.</summary>
    /// <param name="data">Borrowed complete source bytes.</param>
    /// <param name="info">Parsed header and block extents for those bytes.</param>
    /// <param name="expectedBsVersion">The caller-qualified Bethesda version: original Skyrim 83 or SSE 100.</param>
    /// <returns>The single authored root block index from the source footer.</returns>
    /// <exception cref="InvalidDataException">A source block extent or footer is invalid.</exception>
    /// <exception cref="NotSupportedException">The source profile differs or the footer does not contain exactly one root.</exception>
    /// <remarks>Linear time in block count plus footer roots and linear temporary space in footer roots.
    /// Sources remain borrowed and unmodified, and no native resource is acquired.</remarks>
    private static int ReadRoot(byte[] data, NifInfo info, int expectedBsVersion)
    {
        if (info.IsBigEndian || info.BinaryVersion != 0x14020007 || info.UserVersion != 12 || info.BsVersion != expectedBsVersion)
        {
            throw new NotSupportedException("Skyrim body-weight interpolation requires the selected little-endian NIF profile.");
        }
        var end = 0;
        foreach (var block in info.Blocks)
        {
            if (block.DataOffset < 0 || block.Size < 0 || block.Size > data.Length - block.DataOffset)
            {
                throw new InvalidDataException("Skyrim weight source has an invalid block extent.");
            }
            end = Math.Max(end, block.DataOffset + block.Size);
        }
        var roots = NifFooterReader.Read(data, false, end, info.Blocks.Count).Roots;
        if (roots.Count != 1)
        {
            throw new NotSupportedException("Skyrim body-weight interpolation requires one authored root per endpoint.");
        }
        return roots[0];
    }

    /// <summary>Reads valid child references while retaining null slots for ordinal pairing.</summary>
    private static List<int> ReadChildren(byte[] data, NifInfo info, BlockInfo block)
    {
        var children = NifSceneGraphBlockReader.ParseNodeChildren(data, block, info.BsVersion,
            info.BinaryVersion, info.IsBigEndian, info.HasInlineStrings, preserveNullSlots: true)
            ?? throw new InvalidDataException("Invalid Skyrim weight endpoint child list.");
        if (children.Any(child => child < -1 || child >= info.Blocks.Count))
        {
            throw new InvalidDataException("Skyrim weight endpoint child reference is outside its source.");
        }
        return children;
    }

    /// <summary>Admits ordinary LE geometry with its original positions, without packed extension reinterpretation.</summary>
    private static void ValidateGeometry(byte[] data, NifInfo info, int shape)
    {
        var block = info.Blocks[shape];
        if (block.TypeName is not ("NiTriShape" or "NiTriStrips" or "BSLODTriShape"))
        {
            throw new NotSupportedException("Skyrim body-weight interpolation does not support this geometry class.");
        }
        var dataRef = NifSceneGraphBlockReader.ParseShapeDataRef(data, block, info.BsVersion,
            info.BinaryVersion, false, info.HasInlineStrings);
        if (dataRef < 0 || dataRef >= info.Blocks.Count ||
            info.Blocks[dataRef].TypeName is not ("NiTriShapeData" or "NiTriStripsData"))
        {
            throw new InvalidDataException("Skyrim weight source has no corresponding ordinary geometry data.");
        }
        if (NifSceneGraphBlockReader.ParseGeometryAdditionalDataRef(data, info.Blocks[dataRef], info.BsVersion,
                info.BinaryVersion, false) >= 0)
        {
            throw new NotSupportedException("Skyrim body-weight interpolation does not support packed additional geometry data.");
        }
    }

    /// <summary>Reads all authored skin-partition maps, or null for the ordinary unpartitioned geometry route.</summary>
    private static ushort[][]? ReadPartitions(byte[] data, NifInfo info, int shape)
    {
        var skinRef = NifSceneGraphBlockReader.ParseShapeSkinInstanceRef(data, info.Blocks[shape], info.BsVersion,
            info.BinaryVersion, false, info.HasInlineStrings);
        if (skinRef == -1)
        {
            return null;
        }
        if (skinRef < 0 || skinRef >= info.Blocks.Count ||
            info.Blocks[skinRef].TypeName is not ("NiSkinInstance" or "BSDismemberSkinInstance"))
        {
            throw new InvalidDataException("Skyrim weight source has an invalid skin instance.");
        }
        var skin = NifSkinBlockParser.ParseNiSkinInstance(data, info.Blocks[skinRef], false, info.BinaryVersion)
            ?? throw new InvalidDataException("Skyrim weight source has a truncated skin instance.");
        if (skin.SkinPartitionRef == -1)
        {
            return null;
        }
        if (skin.SkinPartitionRef < 0 || skin.SkinPartitionRef >= info.Blocks.Count ||
            info.Blocks[skin.SkinPartitionRef].TypeName != "NiSkinPartition")
        {
            throw new InvalidDataException("Skyrim weight source has an invalid skin partition reference.");
        }
        var partition = info.Blocks[skin.SkinPartitionRef];
        return NifSkinPartitionParser.ExtractVertexMapPartitions(data, partition.DataOffset, partition.Size, false, info.BsVersion)
            ?? throw new InvalidDataException("Skyrim weight source has incomplete skin partition vertex maps.");
    }
}
