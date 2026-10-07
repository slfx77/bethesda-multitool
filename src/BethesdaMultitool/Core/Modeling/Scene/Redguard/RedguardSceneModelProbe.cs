using System.Buffers.Binary;
using System.Globalization;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     The bounded content probe of <c>bmt.redguard.rgm</c> (cut-2 SCENE-3D plan, slice S2): the legacy RGM test (the file
///     opens with <c>RAHD</c>, <c>RedguardRgmFile.IsRgmFile</c>) tightened by RAHD's own arithmetic, never by the
///     <c>.RGM</c> extension.
/// </summary>
/// <remarks>
///     <para>
///         Recognized: the candidate opens with <c>RAHD</c> and a big-endian u32 length L, and the little-endian object
///         count c at +8 tiles it exactly (L = 8 + 165 c; measured on all 27 retail maps by the S2 source collection); when
///         the prefix holds the next chunk's header, its tag is printable ASCII. Supported and Confirmed when the candidate
///         is complete and its chunks tile it with the bare END terminator; Unsupported and Confirmed when a complete
///         candidate does not tile (the read would refuse it); Supported and Tentative when the prefix is incomplete (the
///         read then checks the tiling; retail maps run to 798,907 bytes, past the 64 KiB probe).
///     </para>
///     <para>No other registered scene reader recognizes a RAHD-first file (a Battlespire level opens with GNRL).</para>
/// </remarks>
internal static class RedguardSceneModelProbe
{
    /// <summary>The bytes the probe examines first: the RAHD header, the object count and the compile word.</summary>
    public const int HeaderBytes = 16;

    /// <summary>The bytes one RAHD object record holds.</summary>
    public const int ObjectRecordBytes = 165;

    /// <summary>The evidence description of a recognized map.</summary>
    public const string Evidence =
        "RAHD chunk at offset 0 (big-endian u32 length) whose little-endian object count tiles it exactly at 8 + 165 " +
        "bytes per object";

    /// <summary>The fixed reason a complete map whose chunks do not tile is declined.</summary>
    public const string TilingReason =
        "the map's chunks do not tile it exactly with a final END terminator; the map is not read";

    /// <summary>Probes one candidate (see the type remarks).</summary>
    /// <param name="candidate">The bounded content prefix.</param>
    /// <returns>Supported (Confirmed or Tentative), Unsupported (Confirmed), or not a model.</returns>
    public static ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var content = candidate.Content;
        if (content.Length < HeaderBytes || !content[..4].SequenceEqual("RAHD"u8))
        {
            return ModelProbeResult.NotAModel;
        }

        var length = (long)BinaryPrimitives.ReadUInt32BigEndian(content[4..]);
        var count = (long)BinaryPrimitives.ReadUInt32LittleEndian(content[8..]);
        if (length < 8 || 8 + ObjectRecordBytes * count != length)
        {
            return ModelProbeResult.NotAModel;
        }

        var next = 8 + length;
        if (next + 8 <= content.Length && !IsPrintableTag(content.Slice((int)next, 4)))
        {
            return ModelProbeResult.NotAModel;
        }

        var evidence = new ModelProbeEvidence(0, HeaderBytes, string.Create(CultureInfo.InvariantCulture,
            $"{Evidence}; RAHD holds {count} objects"));
        var complete = candidate.IsComplete && (candidate.Length is null || candidate.Length == candidate.ContentLength);
        if (!complete)
        {
            return new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Tentative, evidence);
        }

        return Tiles(content)
            ? new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Confirmed, evidence)
            : new ModelProbeResult(ModelProbeKind.Unsupported, ModelProbeConfidence.Confirmed, evidence, TilingReason);
    }

    /// <summary>Whether complete content tiles into printable-tagged chunks and ends exactly with the bare END terminator.</summary>
    /// <param name="content">The whole map.</param>
    /// <returns>True when the chunk walk ends exactly on END.</returns>
    public static bool Tiles(ReadOnlySpan<byte> content)
    {
        var at = 0L;
        while (at < content.Length)
        {
            var remaining = content.Length - at;
            if (remaining == 4 && content[(int)at..].SequenceEqual("END "u8))
            {
                return true;
            }

            if (remaining < 8 || !IsPrintableTag(content.Slice((int)at, 4)) ||
                content.Slice((int)at, 4).SequenceEqual("END "u8))
            {
                return false;
            }

            var length = (long)BinaryPrimitives.ReadUInt32BigEndian(content[((int)at + 4)..]);
            if (length > remaining - 8)
            {
                return false;
            }

            at += 8 + length;
        }

        return false;
    }

    /// <summary>Whether four bytes are printable ASCII (0x20 to 0x7E), as every RGM chunk tag is.</summary>
    private static bool IsPrintableTag(ReadOnlySpan<byte> tag)
    {
        foreach (var value in tag)
        {
            if (value is < 0x20 or > 0x7E)
            {
                return false;
            }
        }

        return true;
    }
}
