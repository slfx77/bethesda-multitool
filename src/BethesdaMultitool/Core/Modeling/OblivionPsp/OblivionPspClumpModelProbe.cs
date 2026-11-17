using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.RenderWare;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.OblivionPsp;

/// <summary>
///     The bounded probe of <c>bmt.oblivionpsp.clump</c>: a candidate whose entry carries
///     <see cref="OblivionPspMemberSource.ClumpMediaType" /> (only <see cref="OblivionPspMemberSource" /> sets it) and whose
///     content opens with a 12-byte chunk header of type <c>0x10</c>, a RenderWare CLUMP.
/// </summary>
/// <remarks>
///     <para>
///         Both conditions are required: the media type alone would claim an entry whose served bytes are no clump, the
///         content alone would claim any CLUMP chunk anywhere, which no reader can read without its pack (its textures bind
///         through the pack). Measured over the six dated builds before this reader existed: of 56 / 449 / 481 / 510 / 510 /
///         147 member models, no registered mesh reader and no zone probe claims one (Measured by OblivionPspMemberCensusTool).
///     </para>
///     <para>
///         The claim is Tentative: the reader refuses an item no member source serves. The chunk's library id is reported
///         in the evidence, not required (no line read states the library id of an RWS's inner CLUMP chunk).
///     </para>
/// </remarks>
internal static class OblivionPspClumpModelProbe
{
    /// <summary>The evidence description of a recognized member model.</summary>
    public const string Evidence = "Oblivion PSP member model: served by OblivionPspMemberSource (media type " +
                                   OblivionPspMemberSource.ClumpMediaType + "), a 0x10 CLUMP chunk";

    /// <summary>Probes one candidate (see the type remarks).</summary>
    /// <param name="candidate">The bounded content prefix and its entry.</param>
    /// <returns>Supported (Tentative) or not a model.</returns>
    public static ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var content = candidate.Content;
        if (!string.Equals(candidate.Entry.MediaType, OblivionPspMemberSource.ClumpMediaType, StringComparison.Ordinal) ||
            content.Length < RwChunk.HeaderLength || BinaryPrimitives.ReadUInt32LittleEndian(content) != RwChunk.Clump)
        {
            return ModelProbeResult.NotAModel;
        }

        var library = BinaryPrimitives.ReadUInt32LittleEndian(content[8..]);
        var evidence = new ModelProbeEvidence(0, RwChunk.HeaderLength,
            string.Create(CultureInfo.InvariantCulture, $"{Evidence}; library id 0x{library:X8}"));
        return new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Tentative, evidence);
    }
}
