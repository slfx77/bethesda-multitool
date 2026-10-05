namespace BethesdaMultitool.Core.Media.Audio.Lip;

/// <summary>A source-scoped fSpeechDelay problem retained even when a later source overrides that evidence.</summary>
/// <param name="SourceIndex">The source's position in the explicit load order, independent of its display name.</param>
/// <param name="SourceName">The caller's display identity for the source.</param>
/// <param name="Status">The problem kind: malformed record or ambiguous source definitions.</param>
/// <param name="Reason">The record or source detail suitable for an inspection report.</param>
public sealed record SpeechDelayDiagnostic(int SourceIndex, string SourceName, SpeechDelayResolutionStatus Status,
    string Reason);
