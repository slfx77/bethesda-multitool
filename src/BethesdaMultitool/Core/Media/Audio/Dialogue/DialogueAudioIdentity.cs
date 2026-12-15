namespace BethesdaMultitool.Core.Media.Audio.Dialogue;

/// <summary>Identifies an original Bethesda voice response independently of allocated output records.</summary>
/// <param name="Plugin">The originating plugin filename from the voice directory.</param>
/// <param name="OriginalInfoFormId">The original INFO identity, before conversion allocation.</param>
/// <param name="ResponseNumber">The original TRDT response number.</param>
/// <param name="VoiceType">An exact voice-type directory or Oblivion race/sex pair, or null to retain all candidates.</param>
/// <param name="Provenance">An exact source-layer identity, or null to retain available source layers.</param>
public sealed record DialogueAudioIdentity(string Plugin, uint OriginalInfoFormId, byte ResponseNumber,
    string? VoiceType = null, string? Provenance = null)
{
    /// <summary>
    ///     The response's media number (Starfield's TRDA WEM File ID), which then names the voice file in place of the
    ///     INFO and the response number; null for every other game.
    /// </summary>
    public uint? MediaId { get; init; }
}
