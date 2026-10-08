using System.Globalization;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     The bounded content probe of <c>bmt.arena.mif</c> (cut-2 SCENE-3D plan, slice S5): the 3D pane's map test (the file
///     opens with <c>MHDR</c>, <c>ArenaLevelPreview.IsMif</c>) tightened by the map parser's own structure walk
///     (<see cref="ArenaMifSceneSource.Walk" />), never by the <c>.MIF</c> extension.
/// </summary>
/// <remarks>
///     <para>
///         Recognized: the candidate opens with <c>MHDR</c>, holds at least the 67 bytes the parser requires, declares a
///         header of at least 25 bytes and a non-empty map. Supported and Confirmed when the candidate is complete, its
///         chunks tile it exactly and it holds at least one level inside the reader's bounds; Unsupported and Confirmed when
///         a complete candidate does not tile, holds no level, or its header exceeds the bounds (the read would refuse it);
///         Supported and Tentative on an incomplete prefix (every retail map is complete: the largest is 24,097 bytes,
///         under the 64 KiB probe).
///     </para>
///     <para>
///         No other registered scene reader recognizes an MHDR-first file: a Battlespire level opens with GNRL, a Redguard
///         map with RAHD, a MAPS.BSA dungeon record's first u32 is its door count (MHDR read so is 1,380,206,669, which no
///         record length fits), and the Arena RMD probe needs the <c>.RMD</c> name. The Daggerfall RDB arithmetic (1 to 64
///         at +4 and +8, 9,532 at +12) falls on MHDR's header size and its first four start points' x words; none of the
///         554 retail map occurrences meets it (measured 2026-10-07: 430 of them read 61 at +4, and none 9,532 at +12).
///     </para>
/// </remarks>
internal static class ArenaMifSceneModelProbe
{
    /// <summary>The bytes the probe's evidence names: the MHDR chunk header and the 25 header bytes the parser reads.</summary>
    public const int HeaderBytes = ArenaMifSceneSource.ChunkHeaderBytes + ArenaMifSceneSource.MinimumHeaderBytes;

    /// <summary>The evidence description of a recognized map.</summary>
    public const string Evidence =
        "MHDR at offset 0 (u16 header size of at least 25 bytes, a non-zero width and depth) followed by LEVL blocks " +
        "whose chunks the map parser walks";

    /// <summary>Probes one candidate (see the type remarks).</summary>
    /// <param name="candidate">The bounded content prefix.</param>
    /// <returns>Supported (Confirmed or Tentative), Unsupported (Confirmed), or not a model.</returns>
    public static ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        if (ArenaMifSceneSource.Walk(candidate.Content) is not { } walk)
        {
            return ModelProbeResult.NotAModel;
        }

        var evidence = new ModelProbeEvidence(0, HeaderBytes, string.Create(CultureInfo.InvariantCulture,
            $"{Evidence}; {walk.Width} x {walk.Depth} voxels, {walk.Levels} level(s) in the probed bytes"));
        var complete = candidate.IsComplete && (candidate.Length is null || candidate.Length == candidate.ContentLength);
        if (!complete)
        {
            if (walk.Width > ArenaSceneFormat.MaximumMapSide || walk.Depth > ArenaSceneFormat.MaximumMapSide)
            {
                return new ModelProbeResult(ModelProbeKind.Unsupported, ModelProbeConfidence.Confirmed, evidence,
                    string.Create(CultureInfo.InvariantCulture,
                        $"the map declares {walk.Width} x {walk.Depth} voxels, more than the reader's " +
                        $"{ArenaSceneFormat.MaximumMapSide} x {ArenaSceneFormat.MaximumMapSide} bound"));
            }

            return new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Tentative, evidence);
        }

        return ArenaMifSceneSource.Refusal(walk) is { } reason
            ? new ModelProbeResult(ModelProbeKind.Unsupported, ModelProbeConfidence.Confirmed, evidence, reason)
            : new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Confirmed, evidence);
    }
}
