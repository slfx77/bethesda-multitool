using System.Globalization;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The bounded content probe of <c>bmt.daggerfall.dungeon</c> (cut-2 SCENE-3D plan, slice S3): a whole dungeon record
///     as <see cref="DaggerfallDungeonSource" /> serves it, recognized by exact arithmetic (a record has no magic): its
///     length is exactly 4 + 6 x doors + 257 bytes, its name is printable text, its block count fits the 32-slot table and
///     every used slot names a block family (<see cref="DaggerfallDungeonRecord.TryParse" />).
/// </summary>
/// <remarks>
///     The record must arrive whole (it is at most <see cref="DaggerfallDungeonSceneFormat.MaximumSourceBytes" />, inside the
///     64 KiB probe), so a prefix of unknown length is not a model. A record whose header declares no block is recognized
///     and declined (Unsupported): it places nothing. An RDB block, which opens with the RDB header that
///     <see cref="DaggerfallRdbSceneModelProbe" /> recognizes, is never claimed here, so the two readers stay disjoint.
/// </remarks>
internal static class DaggerfallDungeonSceneModelProbe
{
    /// <summary>The evidence description of a recognized record.</summary>
    public const string Evidence =
        "MAPS.BSA dungeon record: u32 door count whose length 4 + 6 x doors + 257 equals the record exactly, a printable " +
        "NUL-terminated name at header +71, a block count of at most 32 and a block family index of at most 5 in every " +
        "used slot";

    /// <summary>The fixed reason a record that places no block is declined.</summary>
    public const string EmptyReason = "the dungeon record declares no block, so it places nothing";

    /// <summary>Probes one candidate (see the type remarks).</summary>
    /// <param name="candidate">The bounded content prefix.</param>
    /// <returns>Supported (Confirmed), Unsupported (Confirmed) or not a model.</returns>
    public static ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        var length = candidate.Length ?? (candidate.IsComplete ? (long?)candidate.ContentLength : null);
        if (length is not { } exact || exact > DaggerfallDungeonSceneFormat.MaximumSourceBytes ||
            candidate.ContentLength != exact || DaggerfallRdbSceneModelProbe.Matches(candidate.Content, out _))
        {
            return ModelProbeResult.NotAModel;
        }

        if (!DaggerfallDungeonRecord.TryParse(candidate.Content.ToArray(), out var record, out _))
        {
            return ModelProbeResult.NotAModel;
        }

        var evidence = new ModelProbeEvidence(0, candidate.ContentLength, string.Create(CultureInfo.InvariantCulture,
            $"{Evidence}; '{record.Name}', {record.DoorCount} doors, {record.BlockCount} blocks"));
        return record.BlockCount == 0
            ? new ModelProbeResult(ModelProbeKind.Unsupported, ModelProbeConfidence.Confirmed, evidence, EmptyReason)
            : new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Confirmed, evidence);
    }
}
