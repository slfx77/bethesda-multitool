using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The bounded content probe of <c>bmt.bos.level</c> (BoS level plan, slice S4, "Probe: BosDataFile directory
///     arithmetic plus the 772-byte header constants and the per-record key echo (strong, magic-less); Supported Tentative
///     with exactly one class-8 record; Unsupported Confirmed for ALL.DDF"), never the <c>.DDF</c> extension.
/// </summary>
/// <remarks>
///     <para>
///         Recognized: the three header constants (<see cref="BosDataFile.Signature" />,
///         <see cref="BosDataFile.SecondSignature" />, <see cref="BosDataFile.ThirdSignature" /> at <c>+4</c>, <c>+8</c>,
///         <c>+12</c>), a non-zero record count whose directory fits the source, and over every directory entry inside the
///         prefix: the third field zero, the first record starting exactly at the directory's end, offsets strictly
///         ascending and inside the source, and each record whose first eight bytes are inside the prefix echoing its key
///         at <c>+4</c>. The class of every record whose first dword is inside the prefix is counted.
///     </para>
///     <para>
///         Two or more class-8 (level) records: Unsupported Confirmed, a master table. A complete candidate gives the exact
///         count, worded as the read refuses it (<see cref="BosLevelLocator.TryReadLevelRecord" />); an incomplete one
///         gives the count it saw. Otherwise Supported Tentative: the read requires exactly one level record. A complete
///         candidate with none is Unsupported Confirmed.
///     </para>
///     <para>
///         ⚠ Measured (scripts/census_ddf_probe.py): no retail level file fits the 64 KiB prefix (221,184 to 260,096
///         bytes) and only 2 of the 54 have their level record's class inside it, so the prefix cannot establish "exactly
///         one"; its directory always fits (it ends by 10,504). ALL.DDF (801,648 bytes, 2,243 records, directory end
///         27,688) shows 7 of its 85 level records inside the prefix, so its probe refusal says 7 and the read's says 85.
///     </para>
/// </remarks>
internal static class BosLevelSceneProbe
{
    /// <summary>The evidence description of a recognized file.</summary>
    public const string Evidence =
        "BosDataFile: the 772-byte header's constants 1055, 19 and 0xD590B5DE at +4, +8 and +12, a (hash, offset, 0) " +
        "directory whose first record starts where it ends, offsets ascending, every key echoed at payload +4";

    private const int ConstantsEnd = 16;

    /// <summary>Probes one candidate (see the type remarks).</summary>
    /// <param name="candidate">The bounded content prefix.</param>
    /// <returns>Supported (Tentative), Unsupported (Confirmed), or not a model.</returns>
    public static ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var content = candidate.Content;
        if (content.Length < BosDataFile.HeaderLength + BosDataFile.RecordLength ||
            BinaryPrimitives.ReadUInt32LittleEndian(content[4..]) != BosDataFile.Signature ||
            BinaryPrimitives.ReadUInt32LittleEndian(content[8..]) != BosDataFile.SecondSignature ||
            BinaryPrimitives.ReadUInt32LittleEndian(content[12..]) != BosDataFile.ThirdSignature)
        {
            return ModelProbeResult.NotAModel;
        }

        var count = (long)BinaryPrimitives.ReadUInt32LittleEndian(content);
        var directoryEnd = BosDataFile.HeaderLength + count * BosDataFile.RecordLength;
        var sourceLength = candidate.Length ?? (candidate.IsComplete ? (long?)candidate.ContentLength : null);
        if (count == 0 || (sourceLength is { } fits && directoryEnd >= fits))
        {
            return ModelProbeResult.NotAModel;
        }

        var visible = (int)Math.Min(count, (content.Length - BosDataFile.HeaderLength) / BosDataFile.RecordLength);
        if (!TryWalk(content, visible, directoryEnd, sourceLength, out var walk))
        {
            return ModelProbeResult.NotAModel;
        }

        var complete = candidate.IsComplete && visible == count;
        var evidence = new ModelProbeEvidence(0, Math.Max(ConstantsEnd, walk.Examined),
            string.Create(CultureInfo.InvariantCulture,
                $"{Evidence}; {count} records, directory end {directoryEnd}; {walk.Echoes} echoes and {walk.Classes} " +
                $"classes inside the prefix, {walk.LevelRecords} of them class 8"));
        var name = Path.GetFileName(candidate.Reference.Path);
        if (walk.LevelRecords >= 2)
        {
            var reason = complete
                ? string.Create(CultureInfo.InvariantCulture,
                    $"{name}: master table, not a level ({walk.LevelRecords} level records: open a level's own .DDF).")
                : string.Create(CultureInfo.InvariantCulture,
                    $"{name}: master table, not a level ({walk.LevelRecords} level records in its first {content.Length} bytes, more may follow: open a level's own .DDF).");
            return new ModelProbeResult(ModelProbeKind.Unsupported, ModelProbeConfidence.Confirmed, evidence, reason);
        }

        if (complete && walk.Classes == count && walk.LevelRecords == 0)
        {
            return new ModelProbeResult(ModelProbeKind.Unsupported, ModelProbeConfidence.Confirmed, evidence,
                string.Create(CultureInfo.InvariantCulture,
                    $"{name}: holds no level record (class 8), so it is not a level."));
        }

        return new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Tentative, evidence);
    }

    /// <summary>Walks the visible directory entries (see the type remarks).</summary>
    private static bool TryWalk(ReadOnlySpan<byte> content, int visible, long directoryEnd, long? sourceLength,
        out (int Examined, int Echoes, int Classes, int LevelRecords) walk)
    {
        walk = default;
        var examined = BosDataFile.HeaderLength + visible * BosDataFile.RecordLength;
        long previous = -1;
        var echoes = 0;
        var classes = 0;
        var levels = 0;
        for (var i = 0; i < visible; i++)
        {
            var at = BosDataFile.HeaderLength + i * BosDataFile.RecordLength;
            var hash = BinaryPrimitives.ReadUInt32LittleEndian(content[at..]);
            var offset = (long)BinaryPrimitives.ReadUInt32LittleEndian(content[(at + 4)..]);
            if (BinaryPrimitives.ReadUInt32LittleEndian(content[(at + 8)..]) != 0 ||
                (i == 0 && offset != directoryEnd) || offset <= previous ||
                (sourceLength is { } length && offset >= length))
            {
                return false;
            }

            previous = offset;
            if (offset + 8 <= content.Length)
            {
                if (BinaryPrimitives.ReadUInt32LittleEndian(content[(int)(offset + 4)..]) != hash)
                {
                    return false;
                }

                echoes++;
                examined = Math.Max(examined, (int)offset + 8);
            }

            if (offset + 4 <= content.Length)
            {
                classes++;
                if (BinaryPrimitives.ReadUInt32LittleEndian(content[(int)offset..]) == BosLevelRecord.LevelClass)
                {
                    levels++;
                }
            }
        }

        walk = (examined, echoes, classes, levels);
        return true;
    }
}
