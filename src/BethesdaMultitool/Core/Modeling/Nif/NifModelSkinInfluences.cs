using System.Globalization;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Builds a skinned primitive's <see cref="SceneSkinInfluences" /> exactly as authored (plan section 3, "Skin";
///     Shared: no pruning, no renormalization, no duplicate merging). Pure: the views are already read and checked.
/// </summary>
/// <remarks>
///     <para>
///         From NiSkinData (Has Vertex Weights not 0): the stride is the largest number of weight entries any vertex has
///         across all bones; each vertex lists its entries in bone order (then stored order within a bone), with the
///         weight exactly as stored, and is padded to the stride with (joint 0, weight 0.0). Nothing is sorted by weight,
///         truncated to four, dropped for being small, or normalized, so a vertex whose weights do not sum to one keeps
///         that sum and a vertex with no entry is all padding.
///     </para>
///     <para>
///         From NiSkinPartition (Has Vertex Weights 0 on PC): every partition must carry a vertex map, weights and bone
///         indices. The stride is the largest Num Weights Per Vertex; a shape vertex takes its row from the first
///         partition that maps it (joint = the partition's Bones[bone index], weight as stored, zero-weight slots
///         included), padded to the stride. A vertex that two partitions map to different rows is a conflict the reader
///         does not resolve, so the influences are not typed; a vertex no partition maps is all padding and is counted.
///     </para>
///     <para>
///         A non-finite weight cannot be carried (Shared rejects it), so the influences are not typed and the caller
///         keeps the skin as native state with <see cref="NifModelCoverage.SkinNonFiniteReason" />. A weight's vertex
///         index at or beyond the geometry's Num Vertices is corrupt input.
///     </para>
/// </remarks>
internal static class NifModelSkinInfluences
{
    /// <summary>
    ///     The most influences per vertex the reader types. One partition addresses at most 256 bones (byte bone
    ///     indices), and Num Vertices is a u16, so the influence table stays below 16.8 million slots; a file claiming
    ///     more (for example thousands of weight entries naming one vertex) is kept as native state instead of
    ///     allocating gigabytes.
    /// </summary>
    public const int MaximumStride = 256;

    /// <summary>The rule recorded for influences built from NiSkinData.</summary>
    public const string SkinDataRule =
        "stride = the most weight entries of any vertex; per vertex, entries in bone order then stored order, " +
        "weights exactly as stored; padded with (joint 0, weight 0.0); no sorting, pruning or normalization";

    /// <summary>The rule recorded for influences built from NiSkinPartition.</summary>
    public const string PartitionRule =
        "stride = the largest Num Weights Per Vertex; each shape vertex takes the row of the first partition that " +
        "maps it (joint = partition Bones[bone index], weight as stored, zero-weight slots kept); padded with " +
        "(joint 0, weight 0.0); no sorting, pruning or normalization";

    /// <summary>Builds the influences from NiSkinData's per-bone vertex weights.</summary>
    /// <param name="block">The NiSkinData block (for messages).</param>
    /// <param name="data">Its view; <see cref="NifSkinDataView.StoresWeights" /> must be true.</param>
    /// <param name="vertexCount">The geometry's Num Vertices.</param>
    /// <returns>The influences and facts, or a NativeOnly reason and detail when they cannot be typed.</returns>
    /// <exception cref="InvalidDataException">A weight's vertex index is not below <paramref name="vertexCount" />.</exception>
    public static (SceneSkinInfluences? Influences, string? Reason, string? Detail, JsonObject Facts) FromSkinData(
        NifDecodedBlock block, NifSkinDataView data, int vertexCount)
    {
        ArgumentNullException.ThrowIfNull(block);
        ArgumentNullException.ThrowIfNull(data);
        var facts = new JsonObject { ["source"] = "NiSkinData", ["rule"] = SkinDataRule };
        var counts = new int[vertexCount];
        var entries = 0;
        for (var b = 0; b < data.Bones.Count; b++)
        {
            var weights = data.Bones[b].Weights;
            for (var w = 0; w < weights.Count; w++)
            {
                var (vertex, weight) = weights[w];
                if ((uint)vertex >= (uint)vertexCount)
                {
                    throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                        $"NIF block {block.Index} ({block.Type}) Bone List[{b}] weight {w} names vertex {vertex}, " +
                        $"which is not below the geometry's Num Vertices ({vertexCount})."));
                }

                if (!float.IsFinite(weight))
                {
                    return (null, NifModelCoverage.SkinNonFiniteReason, string.Create(CultureInfo.InvariantCulture,
                        $"Bone List[{b}] weight {w} (vertex {vertex}) is not finite " +
                        $"(0x{BitConverter.SingleToUInt32Bits(weight):X8})."), facts);
                }

                counts[vertex]++;
                entries++;
            }
        }

        var stride = counts.Length == 0 ? 0 : counts.Max();
        if (stride == 0)
        {
            return (null, NifModelCoverage.SkinNoInfluencesReason,
                "NiSkinData declares vertex weights but no bone stores any.", facts);
        }

        if (stride > MaximumStride)
        {
            return (null, NifModelCoverage.SkinStrideReason, string.Create(CultureInfo.InvariantCulture,
                $"one vertex has {stride} weight entries; the reader types at most {MaximumStride}."), facts);
        }

        var slots = checked(vertexCount * stride);
        var joints = new int[slots];
        var values = new float[slots];
        var fill = new int[vertexCount];
        for (var b = 0; b < data.Bones.Count; b++)
        {
            foreach (var (vertex, weight) in data.Bones[b].Weights)
            {
                var position = vertex * stride + fill[vertex]++;
                joints[position] = b;
                values[position] = weight;
            }
        }

        AddCensus(facts, joints, values, counts, stride, entries);
        return (new SceneSkinInfluences(stride, joints, values), null, null, facts);
    }

    /// <summary>Builds the influences from the skin partitions (used only when NiSkinData stores no weights).</summary>
    /// <param name="partitions">The checked partitions.</param>
    /// <param name="vertexCount">The geometry's Num Vertices.</param>
    /// <returns>The influences and facts, or a NativeOnly reason and detail when they cannot be typed.</returns>
    public static (SceneSkinInfluences? Influences, string? Reason, string? Detail, JsonObject Facts) FromPartitions(
        IReadOnlyList<NifSkinPartitionView> partitions, int vertexCount)
    {
        ArgumentNullException.ThrowIfNull(partitions);
        var facts = new JsonObject { ["source"] = "NiSkinPartition", ["rule"] = PartitionRule };
        if (partitions.Count == 0)
        {
            return (null, NifModelCoverage.SkinNoInfluencesReason,
                "NiSkinData stores no vertex weights and the NiSkinPartition has no partition.", facts);
        }

        var stride = 0;
        foreach (var partition in partitions)
        {
            if (partition.VertexMap is null || partition.Weights is null || partition.BoneIndices is null)
            {
                return (null, NifModelCoverage.SkinNoInfluencesReason, string.Create(CultureInfo.InvariantCulture,
                    $"NiSkinData stores no vertex weights and partition {partition.Ordinal} lacks its vertex map, " +
                    $"weights or bone indices."), facts);
            }

            foreach (var row in partition.Weights)
            {
                foreach (var weight in row)
                {
                    if (!float.IsFinite(weight))
                    {
                        return (null, NifModelCoverage.SkinNonFiniteReason, string.Create(
                            CultureInfo.InvariantCulture,
                            $"partition {partition.Ordinal} stores a non-finite weight " +
                            $"(0x{BitConverter.SingleToUInt32Bits(weight):X8})."), facts);
                    }
                }
            }

            stride = Math.Max(stride, partition.WeightsPerVertex);
        }

        if (stride == 0)
        {
            return (null, NifModelCoverage.SkinNoInfluencesReason,
                "NiSkinData stores no vertex weights and every partition stores zero weights per vertex.", facts);
        }

        if (stride > MaximumStride)
        {
            return (null, NifModelCoverage.SkinStrideReason, string.Create(CultureInfo.InvariantCulture,
                $"a partition stores {stride} weights per vertex; the reader types at most {MaximumStride}."), facts);
        }

        var slots = checked(vertexCount * stride);
        var joints = new int[slots];
        var values = new float[slots];
        var counts = new int[vertexCount];
        var owner = new int[vertexCount];
        Array.Fill(owner, -1);
        foreach (var partition in partitions)
        {
            for (var local = 0; local < partition.VertexCount; local++)
            {
                var vertex = partition.VertexMap![local];
                var weights = partition.Weights![local];
                var bones = partition.BoneIndices![local];
                if (owner[vertex] >= 0)
                {
                    if (!SameRow(joints, values, vertex * stride, partition, weights, bones, stride))
                    {
                        return (null, NifModelCoverage.SkinNoInfluencesReason, string.Create(
                            CultureInfo.InvariantCulture,
                            $"NiSkinData stores no vertex weights and partitions {owner[vertex]} and " +
                            $"{partition.Ordinal} give vertex {vertex} different influences."), facts);
                    }

                    continue;
                }

                owner[vertex] = partition.Ordinal;
                counts[vertex] = weights.Length;
                for (var k = 0; k < weights.Length; k++)
                {
                    joints[vertex * stride + k] = partition.Bones[bones[k]];
                    values[vertex * stride + k] = weights[k];
                }
            }
        }

        var entries = counts.Sum();
        AddCensus(facts, joints, values, counts, stride, entries);
        facts["verticesWithoutPartition"] = owner.Count(o => o < 0);
        return (new SceneSkinInfluences(stride, joints, values), null, null, facts);
    }

    /// <summary>
    ///     True when a later partition gives the vertex the same influences as the row already written: the same
    ///     multiset of (joint, weight bits) over the non-zero weights. Zero-weight slots are ignored, because an unused
    ///     slot names each partition's own Bones[bone index] (usually its Bones[0]) and partitions can store different
    ///     Num Weights Per Vertex; the first partition's row, zero slots included, is the one kept.
    /// </summary>
    private static bool SameRow(int[] joints, float[] values, int start, NifSkinPartitionView partition,
        float[] weights, byte[] bones, int stride)
    {
        var written = new List<(int Joint, uint Weight)>(stride);
        for (var k = 0; k < stride; k++)
        {
            if (values[start + k] != 0f)
            {
                written.Add((joints[start + k], BitConverter.SingleToUInt32Bits(values[start + k])));
            }
        }

        var later = new List<(int Joint, uint Weight)>(weights.Length);
        for (var k = 0; k < weights.Length; k++)
        {
            if (weights[k] != 0f)
            {
                later.Add((partition.Bones[bones[k]], BitConverter.SingleToUInt32Bits(weights[k])));
            }
        }

        written.Sort();
        later.Sort();
        return written.SequenceEqual(later);
    }

    /// <summary>Records the stride, padding and the authored properties Shared keeps but legacy consumers reject.</summary>
    private static void AddCensus(JsonObject facts, int[] joints, float[] values, int[] counts, int stride,
        int entries)
    {
        var vertexCount = counts.Length;
        int withoutEntries = 0, repeatedJoint = 0, negative = 0, notUnitSum = 0;
        var seen = new HashSet<int>();
        for (var v = 0; v < vertexCount; v++)
        {
            if (counts[v] == 0)
            {
                withoutEntries++;
            }

            seen.Clear();
            var sum = 0.0;
            var repeated = false;
            for (var k = 0; k < counts[v]; k++)
            {
                var weight = values[v * stride + k];
                sum += weight;
                if (weight < 0f)
                {
                    negative++;
                }

                repeated |= !seen.Add(joints[v * stride + k]);
            }

            if (repeated)
            {
                repeatedJoint++;
            }

            if (Math.Abs(sum - 1.0) > 1e-4)
            {
                notUnitSum++;
            }
        }

        facts["influencesPerVertex"] = stride;
        facts["authoredEntries"] = entries;
        facts["paddedSlots"] = (long)vertexCount * stride - entries;
        facts["verticesWithoutEntries"] = withoutEntries;
        facts["verticesRepeatingAJoint"] = repeatedJoint;
        facts["negativeWeights"] = negative;
        facts["verticesWhoseSumIsNotOneWithin1e-4"] = notUnitSum;
        facts["normalized"] = false;
    }
}
