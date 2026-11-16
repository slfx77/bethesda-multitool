using System.Globalization;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>
///     The content probe of <c>bmt.travels.generated</c> (travels-export): exactly the record rule of
///     <see cref="TravelsDungeonSceneFormat.TryParse" /> over a complete candidate whose declared length is the content's.
/// </summary>
/// <remarks>
///     <para>
///         One rule (as the Oblivion PSP zone probe): <see cref="TravelsDungeonSource" /> writes exactly what this probe
///         accepts, so the source's entries and the probe agree by construction. The whole record lies inside the 64 KiB
///         prefix and every field of it is checked, so the claim is Confirmed.
///     </para>
///     <para>
///         No game file starts with this ASCII line (Inferred: the games' data are Java classes, <c>.dat</c> tables,
///         lumps and PNG pictures); the probe tests run every other registered scene probe on the source's records.
///     </para>
/// </remarks>
internal static class TravelsDungeonSceneModelProbe
{
    /// <summary>The evidence description of a recognized record.</summary>
    public const string Evidence =
        "Stormhold or Dawnstar generated map: a bmt.travels.cells/1 line and its size x size cell bytes, x outer, " +
        "y inner; no file of the game holds them";

    /// <summary>Probes one candidate (see the type remarks).</summary>
    /// <param name="candidate">The bounded content prefix.</param>
    /// <returns>Supported (Confirmed) or not a model.</returns>
    public static ModelProbeResult Probe(ModelSourceCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        if (!candidate.IsComplete || (candidate.Length is { } length && length != candidate.ContentLength) ||
            !TravelsDungeonSceneFormat.TryParse(candidate.Content, out var cells))
        {
            return ModelProbeResult.NotAModel;
        }

        var token = TravelsDungeonSceneFormat.GameToken(cells.Game);
        var evidence = new ModelProbeEvidence(0, cells.LineLength, string.Create(CultureInfo.InvariantCulture,
            $"{Evidence}; {token} map {cells.MapId}, {cells.Size} x {cells.Size} cells"));
        return new ModelProbeResult(ModelProbeKind.Supported, ModelProbeConfidence.Confirmed, evidence);
    }
}
