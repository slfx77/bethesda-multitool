using BethesdaMultitool.Core.Vfs;

namespace BethesdaMultitool.Core.Media.Audio.Dialogue;

/// <summary>Retains an audio path, its actual catalog provenance, and available same-stem LIP companions.</summary>
/// <param name="Plugin">The plugin directory identity.</param>
/// <param name="VoiceType">
///     The voice-type directory identity, or Oblivion's race/sex pair separated by a slash, with Oblivion Remastered's
///     third folder when it has one (<c>imperial/m/altvoice</c>, <c>imperial/m/beggar</c>).
/// </param>
/// <param name="OriginalInfoFormId">
///     The INFO identity encoded in the source filename; zero in <see cref="DialogueAudioIndex.MediaEntries" />, whose
///     names hold a media number instead.
/// </param>
/// <param name="ResponseNumber">The response number encoded in the source filename; zero where the INFO is.</param>
/// <param name="Audio">The audio entry; availability does not imply codec support.</param>
/// <param name="LipCompanions">Matching path-stem companions with their own source provenance.</param>
public sealed record DialogueAudioCandidate(string Plugin, string VoiceType, uint OriginalInfoFormId,
    byte ResponseNumber, GameFileEntry Audio, IReadOnlyList<GameFileEntry> LipCompanions)
{
    /// <summary>
    ///     The media number a Starfield voice file is named by (<c>00f24821.wem</c>), which the response's TRDA holds
    ///     as its WEM File ID; null for every game that names the file by INFO and response.
    /// </summary>
    public uint? MediaId { get; init; }
}
