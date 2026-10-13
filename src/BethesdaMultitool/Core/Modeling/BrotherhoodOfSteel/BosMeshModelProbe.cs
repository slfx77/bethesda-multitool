using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;

/// <summary>
///     The bounded content probes of the two Brotherhood of Steel object mesh readers (BoS level plan, slice S8). Neither
///     format has a magic, so each is a structural test over the 64 KiB prefix with the section's declared length; the
///     name is never consulted.
/// </summary>
/// <remarks>
///     <para>
///         PS2 (<see cref="ProbePs2(ReadOnlySpan{byte}, long?, bool)" />): <see cref="BosPs2Mesh.TryReadLayout" /> on
///         the prefix (count, offset table, last offset = the declared length, variant table placement), then every
///         submesh span that lies wholly inside the prefix must read as object batches. Xbox
///         (<see cref="ProbeXbox(ReadOnlySpan{byte}, long?, bool)" />): <see cref="BosXboxMesh.TryReadSegments" />, the
///         buffer offsets (index buffer from the table's end, ending exactly at the vertex buffer), and when the vertex
///         buffer's length word is inside the prefix its end at the declared length and a declared stride the render
///         flags agree with. Either is Confirmed when the whole section is inside the prefix and the format reader parses
///         it, Tentative otherwise (the read decides).
///     </para>
///     <para>
///         ⚑ Measured on both discs with a Python mirror of these two methods (scripts/census_probes.py, 2026-10-12): over
///         the PS2's 21,092 sections the PS2 probe claims exactly the 2,356 mesh sections (2,299 Confirmed, 57 Tentative)
///         and the Xbox probe none; over the Xbox's 21,905 sections the Xbox probe claims exactly its 2,358 mesh sections
///         (2,231 Confirmed, 127 Tentative) and the PS2 probe none. No other registered reader's probe claims a PS2 section;
///         the Starfield <c>.mesh</c> probe tentatively claims two Xbox <c>sfx.clp</c> sections (a 5 MB and a 10 MB one
///         whose first dwords read as version 0 with 65,535 indices), which its read then refuses.
///     </para>
/// </remarks>
internal static class BosMeshModelProbe
{
    /// <summary>The note a Tentative evidence carries.</summary>
    public const string IncompleteNote = "; the section extends past the 64 KiB probe prefix";

    /// <summary>Probes a candidate for a PS2 object mesh.</summary>
    public static ModelProbeResult ProbePs2(ModelSourceCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        return ProbePs2(candidate.Content, candidate.Length, candidate.IsComplete);
    }

    /// <summary>Probes a prefix for a PS2 object mesh (see the type remarks).</summary>
    public static ModelProbeResult ProbePs2(ReadOnlySpan<byte> prefix, long? length, bool complete)
    {
        var declared = length ?? (complete ? prefix.Length : (long?)null);
        if (!BosPs2Mesh.TryReadLayout(prefix, declared, out var offsets, out _))
        {
            return ModelProbeResult.NotAModel;
        }

        var flags = BinaryPrimitives.ReadUInt16LittleEndian(prefix[BosPs2Mesh.FlagsOffset..]);
        var layout = (flags & BosPs2Mesh.ShellNormalsFlag) != 0
            ? BosVifLayout.ObjectWithShellNormals
            : BosVifLayout.Object;
        for (var k = 0; k + 1 < offsets.Length; k++)
        {
            if (offsets[k + 1] > prefix.Length)
            {
                break;
            }

            if (!BosPs2Mesh.TryReadSubmesh(prefix, offsets, k, layout, out _, out _))
            {
                return ModelProbeResult.NotAModel;
            }
        }

        var evidence = string.Create(CultureInfo.InvariantCulture,
            $"Brotherhood of Steel PS2 object mesh: {offsets.Length - 1} submesh(es), flags 0x{flags:X4}, {offsets[^1]} bytes");
        if (declared is { } total && prefix.Length >= total)
        {
            return BosPs2Mesh.TryParse(prefix[..(int)total], "probe", out _, out _)
                ? new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Confirmed,
                    new ModelProbeEvidence(0, (int)total, evidence))
                : ModelProbeResult.NotAModel;
        }

        return Tentative(prefix, evidence + IncompleteNote);
    }

    /// <summary>Probes a candidate for an Xbox object mesh.</summary>
    public static ModelProbeResult ProbeXbox(ModelSourceCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        return ProbeXbox(candidate.Content, candidate.Length, candidate.IsComplete);
    }

    /// <summary>Probes a prefix for an Xbox object mesh (see the type remarks).</summary>
    public static ModelProbeResult ProbeXbox(ReadOnlySpan<byte> prefix, long? length, bool complete)
    {
        if (prefix.Length < BosXboxMesh.HeaderLength ||
            !BosXboxMesh.TryReadSegments(prefix, out var segments, out _))
        {
            return ModelProbeResult.NotAModel;
        }

        var indexCount = segments[^1];
        var vertexBufferOffset = BinaryPrimitives.ReadInt32LittleEndian(prefix[BosXboxMesh.VertexBufferPointerOffset..]);
        var indexBufferOffset = BinaryPrimitives.ReadInt32LittleEndian(prefix[BosXboxMesh.IndexBufferPointerOffset..]);
        var vertexCount = BinaryPrimitives.ReadInt32LittleEndian(prefix[BosXboxMesh.VertexCountOffset..]);
        var tableEnd = BosXboxMesh.SegmentTableOffset + 4 * segments.Length;
        if (indexCount < 3 || vertexCount <= 0 || indexBufferOffset < BosXboxMesh.HeaderLength ||
            indexBufferOffset < tableEnd || indexBufferOffset >= vertexBufferOffset ||
            indexBufferOffset + 2L * indexCount != vertexBufferOffset)
        {
            return ModelProbeResult.NotAModel;
        }

        var declared = length ?? (complete ? prefix.Length : (long?)null);
        if (declared is { } bound && vertexBufferOffset + 4L > bound)
        {
            return ModelProbeResult.NotAModel;
        }

        if (vertexBufferOffset + 4L <= prefix.Length &&
            !VertexBufferFits(prefix, vertexBufferOffset, vertexCount, declared))
        {
            return ModelProbeResult.NotAModel;
        }

        var evidence = string.Create(CultureInfo.InvariantCulture,
            $"Brotherhood of Steel Xbox object mesh: {segments.Length / 2 - 1} segment(s) per batch, {indexCount} indices, {vertexCount} vertices");
        if (declared is { } total && prefix.Length >= total)
        {
            return BosXboxMesh.TryParse(prefix[..(int)total], "probe", out _, out _)
                ? new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Confirmed,
                    new ModelProbeEvidence(0, (int)total, evidence))
                : ModelProbeResult.NotAModel;
        }

        return Tentative(prefix, evidence + IncompleteNote);
    }

    /// <summary>The vertex buffer's length word against the declared end, the vertex count and the render flags.</summary>
    private static bool VertexBufferFits(ReadOnlySpan<byte> prefix, int vertexBufferOffset, int vertexCount,
        long? declared)
    {
        var vertexBufferLength = BinaryPrimitives.ReadInt32LittleEndian(prefix[vertexBufferOffset..]);
        if (vertexBufferLength < 0 || vertexBufferLength % vertexCount != 0 ||
            (declared is { } end && vertexBufferOffset + 4L + vertexBufferLength != end))
        {
            return false;
        }

        var stride = vertexBufferLength / vertexCount;
        if (Array.IndexOf(BosXboxMesh.DeclaredStrides, stride) < 0)
        {
            return false;
        }

        var halo = (prefix[BosXboxMesh.RenderFlagsOffset] & BosXboxMesh.HaloStrideFlag) != 0;
        return stride is not (32 or 38) || halo == (stride == 38);
    }

    private static ModelProbeResult Tentative(ReadOnlySpan<byte> prefix, string evidence)
    {
        return new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Tentative,
            new ModelProbeEvidence(0, Math.Min(prefix.Length, ModelSourceCandidate.MaximumProbeBytes), evidence));
    }
}
