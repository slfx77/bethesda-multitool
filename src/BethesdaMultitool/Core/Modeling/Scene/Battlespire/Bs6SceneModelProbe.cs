using System.Buffers.Binary;
using System.Globalization;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     The bounded content probe of <c>bmt.battlespire.bs6</c> (cut-2 SCENE-3D plan, slice S1): the GUI's level test (the
///     first chunk tag is <c>GNRL</c>, <c>ClassicLevelPreviewSource</c>) tightened by the chunk grammar and the file's own
///     length, never by the <c>.bs6</c> extension (Battlespire's naming is inverted: 3D.BS6 is the mesh archive and
///     BS6.BSA the level archive).
/// </summary>
/// <remarks>
///     <para>
///         Recognized: the candidate opens with <c>GNRL</c> and a u32 length, and the first child chunk's header (four
///         printable ASCII bytes and a u32 length) fits inside that length. Supported and Confirmed when the GNRL chunk
///         spans exactly the whole source (the declared length, else the complete prefix): measured on retail, 45 of the 46
///         GNRL entries of BS6.BSA tile exactly, and so do the loose DMKA, DMOG and DMZR levels. Supported and Tentative
///         when the length is unknown and the prefix incomplete (the read then checks the tiling). Unsupported when the
///         GNRL chunk does not span the source: the retail entry <c>C</c> declares 11,298 bytes in a 36,894-byte entry and
///         splices a second level into its light list, which no reader can place.
///     </para>
///     <para>
///         A Bethesda BA2 carries <c>GNRL</c> at offset 8, after <c>BTDX</c>, so it never opens with the tag; no other
///         registered scene reader recognizes a GNRL-first file.
///     </para>
/// </remarks>
internal static class Bs6SceneModelProbe
{
    /// <summary>The bytes the probe examines: the GNRL header and the first child's header.</summary>
    public const int HeaderBytes = 16;

    /// <summary>The evidence description of a recognized level.</summary>
    public const string Evidence =
        "GNRL chunk at offset 0 (4-byte ASCII tag, little-endian u32 length) whose first child chunk header (four " +
        "printable ASCII bytes and a u32 length) fits inside it";

    /// <summary>The fixed reason a level whose GNRL chunk does not span the source is declined.</summary>
    public const string IncompleteReason =
        "the GNRL chunk does not span the whole level (bytes before or after it belong to no chunk the level declares), " +
        "as in the retail BS6.BSA entry 'C', which splices a second level into its light list; the level is not read";

    /// <summary>Probes one candidate (see the type remarks).</summary>
    /// <param name="candidate">The bounded content prefix.</param>
    /// <returns>Supported (Confirmed or Tentative), Unsupported (Confirmed), or not a model.</returns>
    public static ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var content = candidate.Content;
        if (content.Length < HeaderBytes || !content[..4].SequenceEqual("GNRL"u8))
        {
            return ModelProbeResult.NotAModel;
        }

        var declared = (long)BinaryPrimitives.ReadUInt32LittleEndian(content[4..]);
        var childLength = (long)BinaryPrimitives.ReadUInt32LittleEndian(content[12..]);
        if (!IsPrintableTag(content.Slice(8, 4)) || declared < 8 || childLength > declared - 8)
        {
            return ModelProbeResult.NotAModel;
        }

        var total = declared + 8;
        var sourceLength = candidate.Length ?? (candidate.IsComplete ? (long?)candidate.ContentLength : null);
        var evidence = new ModelProbeEvidence(0, HeaderBytes, string.Create(CultureInfo.InvariantCulture,
            $"{Evidence}; GNRL spans {total} bytes"));
        if (sourceLength is { } length)
        {
            return length == total
                ? new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Confirmed, evidence)
                : new ModelProbeResult(ModelProbeKind.Unsupported, ModelProbeConfidence.Confirmed, evidence,
                    IncompleteReason);
        }

        return new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Tentative, evidence);
    }

    /// <summary>Whether four bytes are printable ASCII (0x20 to 0x7E), as every chunk tag the grammar names is.</summary>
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
