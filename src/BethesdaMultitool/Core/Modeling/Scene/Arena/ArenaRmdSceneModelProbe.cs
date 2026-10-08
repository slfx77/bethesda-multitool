using System.Buffers.Binary;
using System.Globalization;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     The bounded content probe of <c>bmt.arena.rmd</c> (cut-2 SCENE-3D plan, slice S5): an RMD has no magic, so the
///     probe requires both the <c>.RMD</c> name and the arithmetic of one of its two forms
///     (<see cref="ArenaRmdSceneSource.Measure" />), the rule BMT applies to every no-magic format (the Fallout DAT probes
///     are gated to <c>.dat</c> the same way).
/// </summary>
/// <remarks>
///     <para>
///         Why the name: a raw RMD is any 24,576-byte file whose first word is 0, which a six-tile .SET could also be. The
///         arithmetic alone claims exactly the 74 retail RMD occurrences over the whole Arena install (measured 2026-10-07),
///         but nothing bounds what another install holds.
///     </para>
///     <para>
///         Supported and Confirmed when the arithmetic holds over the whole chunk (every retail RMD is at most 24,576 bytes,
///         inside the 64 KiB probe); Supported and Tentative when an incomplete prefix opens an RLE chunk whose stream runs
///         past it; otherwise not a model. A <c>.RMD</c> that meets neither form is not claimed, so the 3D pane's rule that
///         an RMD is never recognized by content alone still holds for every other reader.
///     </para>
/// </remarks>
internal static class ArenaRmdSceneModelProbe
{
    /// <summary>The name an RMD must carry.</summary>
    public const string Extension = ".RMD";

    /// <summary>The bytes the probe's evidence names: the length word.</summary>
    public const int HeaderBytes = 2;

    /// <summary>The evidence description of a recognized chunk.</summary>
    public const string Evidence =
        "a *.RMD name and either a first word of 0 over exactly 24,576 bytes (raw) or a first word of 12,288 whose " +
        "word-RLE packets decode exactly 12,288 words inside the chunk";

    /// <summary>Whether a file or entry name carries the <c>.RMD</c> extension (without regard to case).</summary>
    /// <param name="name">The name, or null.</param>
    /// <returns>True for an RMD name.</returns>
    public static bool HasRmdName(string? name)
    {
        return name is not null && name.EndsWith(Extension, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Probes one candidate (see the type remarks).</summary>
    /// <param name="candidate">The bounded content prefix.</param>
    /// <returns>Supported (Confirmed or Tentative), or not a model.</returns>
    public static ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        if (!HasRmdName(Path.GetFileName(candidate.Reference.Path)))
        {
            return ModelProbeResult.NotAModel;
        }

        var content = candidate.Content;
        var complete = candidate.IsComplete && (candidate.Length is null || candidate.Length == candidate.ContentLength);
        var length = candidate.Length ?? (complete ? (long?)candidate.ContentLength : null);
        if (ArenaRmdSceneSource.Measure(content, length, out var compressed) is { } stream)
        {
            return new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Confirmed,
                new ModelProbeEvidence(0, HeaderBytes, string.Create(CultureInfo.InvariantCulture,
                    $"{Evidence}; {(compressed ? "word RLE" : "raw")}, the stream uses {stream} bytes")));
        }

        if (!complete && content.Length >= HeaderBytes &&
            BinaryPrimitives.ReadUInt16LittleEndian(content) == ArenaRmdSceneSource.PlaneWords)
        {
            return new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Tentative,
                new ModelProbeEvidence(0, HeaderBytes, Evidence + "; the prefix ends before the RLE stream does"));
        }

        return ModelProbeResult.NotAModel;
    }
}
