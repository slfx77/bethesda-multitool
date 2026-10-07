using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The bounded content probe of <c>bmt.daggerfall.rdb</c> (cut-2 SCENE-3D plan, slice S3): the exact arithmetic of
///     <see cref="DaggerfallRdbBlock.IsRdb" />, never the <c>.RDB</c> name. An RDB has no magic; its object-root offset at
///     +12 is exactly 9,532 (the fixed part's length), and the object-list grid it declares (1 to 64 lists each way) must
///     fit the record.
/// </summary>
/// <remarks>
///     Measured over all 1,295 BLOCKS.BSA entries (CLAUDE.md, <c>DaggerfallRdbBlock.IsRdb</c>): 187 of 187 dungeon blocks
///     accepted, and none of the 920 RMB, the 187 RDI or the stray FOO. A Battlespire level opens with <c>GNRL</c> and a
///     MAPS.BSA dungeon record is shorter than 9,532 bytes, so no other scene reader recognizes the same bytes. Supported
///     and Confirmed when the root table fits the declared length (or the complete prefix); Tentative when neither is
///     known.
/// </remarks>
internal static class DaggerfallRdbSceneModelProbe
{
    /// <summary>The bytes the probe examines: the first 16 of the 20-byte header (the two list counts and the root offset).</summary>
    public const int HeaderBytes = 16;

    /// <summary>The evidence description of a recognized block.</summary>
    public const string Evidence =
        "RDB header: +4 and +8 list counts of 1 to 64 each and +12 object-root offset exactly 9,532 (20-byte header, 750 " +
        "8-byte reference slots, 750 model data words, 512-byte object header), the root table fitting the record";

    /// <summary>Probes one candidate (see the type remarks).</summary>
    /// <param name="candidate">The bounded content prefix.</param>
    /// <returns>Supported (Confirmed or Tentative), or not a model.</returns>
    public static ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var content = candidate.Content;
        if (!Matches(content, out var lists))
        {
            return ModelProbeResult.NotAModel;
        }

        var needed = DaggerfallRdbBlock.FixedLength + lists * 4L;
        var sourceLength = candidate.Length ?? (candidate.IsComplete ? (long?)candidate.ContentLength : null);
        var evidence = new ModelProbeEvidence(0, HeaderBytes, string.Create(CultureInfo.InvariantCulture,
            $"{Evidence}; {lists} lists"));
        if (sourceLength is { } length)
        {
            return length >= needed
                ? new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Confirmed, evidence)
                : ModelProbeResult.NotAModel;
        }

        return new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Tentative, evidence);
    }

    /// <summary>Whether a prefix opens with the RDB header (see the type remarks), and its list count.</summary>
    /// <param name="content">At least the first 16 bytes.</param>
    /// <param name="lists">The declared width x height, or 0.</param>
    /// <returns>True when the header matches.</returns>
    internal static bool Matches(ReadOnlySpan<byte> content, out int lists)
    {
        lists = 0;
        if (content.Length < HeaderBytes)
        {
            return false;
        }

        var width = BinaryPrimitives.ReadInt32LittleEndian(content[4..]);
        var height = BinaryPrimitives.ReadInt32LittleEndian(content[8..]);
        var root = BinaryPrimitives.ReadInt32LittleEndian(content[12..]);
        if (root != DaggerfallRdbBlock.FixedLength || width is < 1 or > 64 || height is < 1 or > 64)
        {
            return false;
        }

        lists = width * height;
        return true;
    }
}
