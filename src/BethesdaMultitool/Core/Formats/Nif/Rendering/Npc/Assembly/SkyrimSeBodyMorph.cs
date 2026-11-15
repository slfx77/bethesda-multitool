// SPDX-License-Identifier: 0BSD
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Schema;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>Position-only Skyrim SE partition interpolation from immutable endpoint arrays.</summary>
/// <remarks>
///     SkyrimSE.exe SHA256 846efccf0c1374d71f892907f46549560f2fcb0a75cb87a3eed438baa0f1402f,
///     0x140FEA5D0: the all-bits-selected caller processes at most 32 common partitions. Reads use the
///     original buffers and writes use a primary copy, so repeated destination indices use the last pair.
///     The scene adapter admits only paired static partition-backed shapes with matching layouts; the arithmetic
///     kernel accepts an explicit primary coefficient independently of actor-weight conversion and scene admission.
/// </remarks>
internal static class SkyrimSeBodyMorph
{
    /// <summary>Pairs raw SSE scene slots and morphs owned static geometry using the original authored-weight arithmetic.</summary>
    /// <param name="primaryData">Borrowed primary NIF bytes.</param>
    /// <param name="primaryInfo">The primary source header and block identities.</param>
    /// <param name="primary">The extracted primary geometry and retained partition associations.</param>
    /// <param name="companionData">Borrowed companion NIF bytes.</param>
    /// <param name="companionInfo">The companion source header and block identities.</param>
    /// <param name="companion">The extracted companion geometry and retained partition associations.</param>
    /// <param name="authoredWeight">Finite original NPC weight strictly between zero and 100, before normalization.</param>
    /// <returns>A new primary scene with owned geometry arrays and unchanged nodes, transforms and skin metadata.</returns>
    /// <exception cref="ArgumentNullException">A source argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The authored weight is outside the interior range.</exception>
    /// <exception cref="InvalidDataException">A paired source, retained association or mapping is incomplete.</exception>
    /// <exception cref="NotSupportedException">The source profile, paired shape or partition layout is unsupported.</exception>
    /// <remarks>
    ///     Validates both complete layouts and every drawable pair before constructing output. Raw unpaired primary
    ///     parts remain unchanged copies. The 0x14021961A MULSS normalizes weight by 0.01f, then 0x14021993F subtracts
    ///     that rounded value from one. Within the admitted static pairs, normalized zero copies position bits without
    ///     arithmetic; companion/layout/map validation still applies and bind-position storage is invalidated for reattachment.
    ///     This is not general endpoint-clone admission. Positive normalized weights still execute the kernel when the
    ///     primary complement rounds to one, preserving the original signed-zero distinction.
    ///     Time and temporary space are linear in decoded source fields, hierarchy slots, maps and geometry. Sources
    ///     and retained skin metadata are borrowed without mutation; no native resources or partial scene are published.
    /// </remarks>
    internal static NifExportExtractor.ExtractedScene Apply(byte[] primaryData, NifInfo primaryInfo,
        NifExportExtractor.ExtractedScene primary, byte[] companionData, NifInfo companionInfo,
        NifExportExtractor.ExtractedScene companion, float authoredWeight)
    {
        ArgumentNullException.ThrowIfNull(primaryData);
        ArgumentNullException.ThrowIfNull(primaryInfo);
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentNullException.ThrowIfNull(companionData);
        ArgumentNullException.ThrowIfNull(companionInfo);
        ArgumentNullException.ThrowIfNull(companion);
        if (!float.IsFinite(authoredWeight) || authoredWeight <= 0f || authoredWeight >= 100f)
        {
            throw new ArgumentOutOfRangeException(nameof(authoredWeight), authoredWeight,
                "An interior Skyrim SE actor weight must be finite, above zero and below 100.");
        }
        var pairs = OriginalSkyrimBodyMorph.PairShapes(primaryData, primaryInfo, companionData, companionInfo, 100);
        var schema = NifSchema.LoadEmbedded();
        var primaryDecoder = new NifBlockDecoder(schema, primaryInfo, primaryData);
        var companionDecoder = new NifBlockDecoder(schema, companionInfo, companionData);
        primaryDecoder.ValidateLayout();
        companionDecoder.ValidateLayout();
        var companionParts = companion.MeshParts.ToDictionary(part => part.Submesh.SourceBlockIndex);
        var prepared = new Dictionary<int, (NifExportExtractor.ExtractedMeshPart Companion,
            ushort[][] PrimaryMaps, ushort[][] CompanionMaps)>();
        foreach (var part in primary.MeshParts)
        {
            if (!pairs.TryGetValue(part.Submesh.SourceBlockIndex, out var companionBlock))
            {
                continue;
            }
            if (!companionParts.TryGetValue(companionBlock, out var other))
            {
                throw new NotSupportedException("Skyrim SE weight companion geometry is unavailable at its paired child ordinal.");
            }
            var first = ReadPartitionSource(primaryInfo, primaryDecoder, part);
            var second = ReadPartitionSource(companionInfo, companionDecoder, other);
            if (first.Maps.Length != second.Maps.Length || first.Descriptor != second.Descriptor ||
                first.VertexSize != second.VertexSize)
            {
                throw new NotSupportedException("Skyrim SE weight endpoints require equal partition counts and vertex layouts.");
            }
            for (var partition = 0; partition < Math.Min(32, first.Maps.Length); partition++)
            {
                if (second.Maps[partition].Length < first.Maps[partition].Length)
                {
                    throw new InvalidDataException("Skyrim SE weight companion partition lacks corresponding map entries.");
                }
            }
            prepared.Add(part.Submesh.SourceBlockIndex, (other, first.Maps, second.Maps));
        }

        var normalizedWeight = Multiply(authoredWeight, 0.01f);
        var primaryFactor = 1f - normalizedWeight;
        var parts = new List<NifExportExtractor.ExtractedMeshPart>(primary.MeshParts.Count);
        foreach (var part in primary.MeshParts)
        {
            var mesh = NpcExportSceneBuilder.CloneSubmesh(part.Submesh);
            if (prepared.TryGetValue(mesh.SourceBlockIndex, out var pair))
            {
                if (normalizedWeight != 0f)
                {
                    var positions = BlendPositions(part.Submesh.Positions, pair.Companion.Submesh.Positions,
                        primaryFactor, pair.PrimaryMaps, pair.CompanionMaps);
                    positions.CopyTo(mesh.Positions, 0);
                }
                // Skin attachment derives bind positions from the newly owned source geometry.
                mesh.BindPosePositions = null;
            }
            parts.Add(new NifExportExtractor.ExtractedMeshPart
            {
                Name = part.Name,
                Submesh = mesh,
                Skin = part.Skin,
                ShapeLocalTransform = part.ShapeLocalTransform,
                ShapeWorldTransform = part.ShapeWorldTransform,
                ParentNodeBlockIndex = part.ParentNodeBlockIndex
            });
        }
        return new NifExportExtractor.ExtractedScene
        {
            Nodes = [.. primary.Nodes],
            MeshParts = parts,
            NamedNodeWorldTransforms = new(primary.NamedNodeWorldTransforms, primary.NamedNodeWorldTransforms.Comparer)
        };
    }

    /// <summary>Validates one paired static shape and reads its original partition descriptor through the strict decoder.</summary>
    /// <param name="info">The already validated SSE source profile.</param>
    /// <param name="decoder">The decoder whose complete source layout was validated once by the caller.</param>
    /// <param name="part">A drawable part with retained source partition associations.</param>
    /// <returns>The original descriptor, byte stride and owned ordered partition maps.</returns>
    /// <exception cref="NotSupportedException">The paired geometry is not a static BSTriShape.</exception>
    /// <exception cref="InvalidDataException">The source association, vertex domain or partition maps are incomplete.</exception>
    /// <remarks>Linear time and temporary space in the decoded partition fields and retained map entries.</remarks>
    private static (ulong Descriptor, int VertexSize, ushort[][] Maps) ReadPartitionSource(NifInfo info,
        NifBlockDecoder decoder, NifExportExtractor.ExtractedMeshPart part)
    {
        var shapeIndex = part.Submesh.SourceBlockIndex;
        if ((uint)shapeIndex >= (uint)info.Blocks.Count || info.Blocks[shapeIndex].TypeName != "BSTriShape")
        {
            throw new NotSupportedException("Skyrim SE weight interpolation requires paired static BSTriShape geometry.");
        }
        if (part.Skin is not { SourcePartitionBlockIndex: { } partitionIndex, SourcePartitions: { Count: > 0 } partitions } ||
            (uint)partitionIndex >= (uint)info.Blocks.Count || info.Blocks[partitionIndex].TypeName != "NiSkinPartition")
        {
            throw new InvalidDataException("Skyrim SE weight geometry lacks its complete source partition association.");
        }
        ValidatePositions(part.Submesh.Positions);
        NifDecodedBlock block;
        try
        {
            block = decoder.Decode(partitionIndex, NifDecodeMode.Strict);
        }
        catch (NifDecodeException error)
        {
            throw new InvalidDataException(error.Message, error);
        }
        var vertexCount = block.Root.Get<NifArrayValue>("Vertex Data").Count;
        if (vertexCount == 0 || vertexCount != part.Submesh.Positions.Length / 3 ||
            block.Root.Get<NifArrayValue>("Partitions").Count != partitions.Count)
        {
            throw new InvalidDataException("Skyrim SE weight source counts disagree with retained geometry.");
        }
        var maps = new ushort[partitions.Count][];
        for (var ordinal = 0; ordinal < maps.Length; ordinal++)
        {
            var partition = partitions[ordinal];
            if (partition.Ordinal != ordinal || partition.VertexMap is not { } map || map.Count != partition.VertexCount)
            {
                throw new InvalidDataException("Skyrim SE weight geometry has incomplete ordered source maps.");
            }
            maps[ordinal] = map.ToArray();
            foreach (var index in maps[ordinal])
            {
                if (index >= vertexCount)
                {
                    throw new InvalidDataException("Skyrim SE weight source map references an unavailable vertex.");
                }
            }
        }
        return (block.Root.Get<NifIntegerValue>("Vertex Desc").RawBits,
            checked((int)block.Root.Get<NifIntegerValue>("Vertex Size").Value), maps);
    }

    /// <summary>Copies primary positions and applies ordered partition pairs using an explicit primary coefficient.</summary>
    /// <param name="primary">Borrowed primary XYZ triples in shared shape-vertex order.</param>
    /// <param name="companion">Borrowed companion XYZ triples in shared shape-vertex order.</param>
    /// <param name="primaryFactor">The finite primary coefficient, strictly above zero and at most one.</param>
    /// <param name="primaryMaps">Ordered partition-local ordinals mapped to primary shape vertices.</param>
    /// <param name="companionMaps">Ordered corresponding maps to companion shape vertices.</param>
    /// <returns>Owned primary positions with only mapped XYZ triples replaced; inputs remain unchanged.</returns>
    /// <exception cref="ArgumentNullException">An endpoint or map collection is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The primary coefficient is outside the admitted range.</exception>
    /// <exception cref="InvalidDataException">Positions, reached maps or computed positions are incomplete or nonfinite.</exception>
    /// <remarks>
    ///     Time is linear in both position arrays and the reached primary map entries; owned space is one primary
    ///     position array. Every reached map is validated before allocation. Unreached partitions and unused companion
    ///     map entries are not consumed. A failed computation never publishes the private result.
    /// </remarks>
    internal static float[] BlendPositions(float[] primary, float[] companion, float primaryFactor,
        IReadOnlyList<ushort[]> primaryMaps, IReadOnlyList<ushort[]> companionMaps)
    {
        ArgumentNullException.ThrowIfNull(primary);
        ArgumentNullException.ThrowIfNull(companion);
        ArgumentNullException.ThrowIfNull(primaryMaps);
        ArgumentNullException.ThrowIfNull(companionMaps);
        if (!float.IsFinite(primaryFactor) || primaryFactor <= 0f || primaryFactor > 1f)
        {
            throw new ArgumentOutOfRangeException(nameof(primaryFactor), primaryFactor,
                "The Skyrim SE primary coefficient must be finite, above zero and at most one.");
        }
        ValidatePositions(primary);
        ValidatePositions(companion);
        var partitionCount = Math.Min(32, Math.Min(primaryMaps.Count, companionMaps.Count));
        for (var partition = 0; partition < partitionCount; partition++)
        {
            var first = primaryMaps[partition];
            var second = companionMaps[partition];
            if (first is null || second is null || second.Length < first.Length)
            {
                throw new InvalidDataException("Skyrim SE weight partition maps lack corresponding entries.");
            }
            for (var index = 0; index < first.Length; index++)
            {
                if (first[index] >= primary.Length / 3 || second[index] >= companion.Length / 3)
                {
                    throw new InvalidDataException("Skyrim SE weight partition map references an unavailable vertex.");
                }
            }
        }
        var result = (float[])primary.Clone();
        var companionFactor = 1f - primaryFactor;
        for (var partition = 0; partition < partitionCount; partition++)
        {
            var first = primaryMaps[partition];
            var second = companionMaps[partition];
            for (var index = 0; index < first.Length; index++)
            {
                var primaryOffset = first[index] * 3;
                var companionOffset = second[index] * 3;
                for (var axis = 0; axis < 3; axis++)
                {
                    // 0x140FEA825/82D read the original endpoints; 846/852/85C write separate scratch XYZ.
                    var left = Multiply(primary[primaryOffset + axis], primaryFactor);
                    var right = Multiply(companion[companionOffset + axis], companionFactor);
                    var value = left + right;
                    if (!float.IsFinite(value))
                    {
                        throw new InvalidDataException("Skyrim SE weight interpolation produced a nonfinite position.");
                    }
                    result[primaryOffset + axis] = value;
                }
            }
        }
        return result;
    }

    /// <summary>Checks a borrowed position domain without allocating or changing it.</summary>
    /// <param name="positions">The nonnull XYZ array to validate.</param>
    /// <exception cref="InvalidDataException">A triple is incomplete or a component is nonfinite.</exception>
    /// <remarks>Linear time in components and constant space.</remarks>
    private static void ValidatePositions(float[] positions)
    {
        if (positions.Length % 3 != 0 || positions.Any(value => !float.IsFinite(value)))
        {
            throw new InvalidDataException("Skyrim SE weight endpoints require complete finite position triples.");
        }
    }

    /// <summary>Preserves a float32 product boundary before the separate original ADDPS operation.</summary>
    /// <param name="value">One original endpoint component.</param>
    /// <param name="factor">Its explicit interpolation coefficient.</param>
    /// <returns>The rounded float32 product.</returns>
    /// <remarks>Constant time and space; the no-inline boundary prevents contraction with the caller's addition.</remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static float Multiply(float value, float factor) => value * factor;
}
