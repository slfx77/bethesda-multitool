using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Media.Audio.Lip;

/// <summary>One GMST record that defines fSpeechDelay, with the position and name of the source that holds it.</summary>
/// <param name="SourceIndex">The source's position in the caller's explicit load order.</param>
/// <param name="SourceName">The caller's identity for that source.</param>
/// <param name="Record">The unmodified GMST record.</param>
public sealed record SpeechDelayCandidate(int SourceIndex, string SourceName, GameSettingRecord Record);
