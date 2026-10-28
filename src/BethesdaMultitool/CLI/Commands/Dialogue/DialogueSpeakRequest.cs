using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;

namespace BethesdaMultitool.CLI.Commands.Dialogue;

/// <summary>The parsed options of <c>dialogue speak</c>, independent of System.CommandLine so the run can be tested.</summary>
/// <param name="Lip">A .lip file path, or the LIP's virtual path inside <paramref name="Source" />.</param>
/// <param name="Source">A folder, game data folder or archive the LIP (and, by default, the parts) resolve in; or null.</param>
/// <param name="Meshes">A folder, game data folder or archive the parts resolve in; null uses <paramref name="Source" />.</param>
/// <param name="Parts">Each requested part and its NIF's virtual path; the TRI is the .tri beside it.</param>
/// <param name="SpeechDelaySeconds">An explicit fSpeechDelay, or null to resolve it from <paramref name="Masters" />.</param>
/// <param name="Masters">Plugins in load order whose GMSTs resolve fSpeechDelay, when no explicit delay is given.</param>
/// <param name="UpdatesPerSecond">The preview cadence.</param>
/// <param name="Times">Explicit sample times, in seconds of decoded audio.</param>
/// <param name="Interval">A sampling interval from 0 to the end of the queue, or null.</param>
/// <param name="Policy">The morph naming policy.</param>
/// <param name="Output">The directory for the JSON document and the PNGs, or null for JSON on standard output.</param>
/// <param name="Size">The square PNG edge in pixels.</param>
/// <param name="Gpu">Captures one complete selected FNV actor with the native renderer.</param>
/// <param name="NpcFormId">The exact load-order NPC FormID required by native capture.</param>
/// <param name="HeadSettingsIni">One explicit complete FNV Audio INI input; null retains witnessed engine defaults.</param>
internal sealed record DialogueSpeakRequest(
    string Lip,
    string? Source,
    string? Meshes,
    IReadOnlyList<(ActorSpeechPartKind Kind, string NifPath)> Parts,
    float? SpeechDelaySeconds,
    IReadOnlyList<string> Masters,
    int UpdatesPerSecond,
    IReadOnlyList<double> Times,
    double? Interval,
    FaceGenMorphNamePolicy Policy,
    string? Output,
    int Size,
    bool Gpu = false,
    uint? NpcFormId = null,
    string? HeadSettingsIni = null);
