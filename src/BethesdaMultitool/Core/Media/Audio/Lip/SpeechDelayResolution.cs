namespace BethesdaMultitool.Core.Media.Audio.Lip;

/// <summary>The effective fSpeechDelay of an explicitly ordered GMST inventory, with every candidate kept visible.</summary>
public sealed class SpeechDelayResolution
{
    /// <summary>Owns the resolver's candidate array.</summary>
    internal SpeechDelayResolution(SpeechDelayResolutionStatus status, SpeechDelayCandidate[] candidates,
        SpeechDelayDiagnostic[] diagnostics, string reason)
    {
        Status = status;
        Candidates = Array.AsReadOnly(candidates);
        Diagnostics = Array.AsReadOnly(diagnostics);
        Winner = status == SpeechDelayResolutionStatus.Resolved ? candidates[^1] : null;
        Overridden = status == SpeechDelayResolutionStatus.Resolved
            ? Array.AsReadOnly(candidates[..^1])
            : Array.Empty<SpeechDelayCandidate>();
        Reason = reason;
    }

    /// <summary>Whether a setting was resolved, and if not, why no value is offered.</summary>
    public SpeechDelayResolutionStatus Status { get; }

    /// <summary>The record that supplies the effective value; null unless <see cref="Status" /> is resolved.</summary>
    public SpeechDelayCandidate? Winner { get; }

    /// <summary>The effective source setting in seconds, including finite negatives; null unless resolved.</summary>
    public float? Value => Winner?.Record.FloatValue;

    /// <summary>Every record named fSpeechDelay, in load order and then source order.</summary>
    public IReadOnlyList<SpeechDelayCandidate> Candidates { get; }

    /// <summary>The candidates the winner supersedes, in load order; empty unless resolved.</summary>
    public IReadOnlyList<SpeechDelayCandidate> Overridden { get; }

    /// <summary>
    ///     Malformed records and duplicated source definitions, including overridden evidence. A diagnostic from an
    ///     earlier source does not invalidate a unique finite value from the winning source.
    /// </summary>
    public IReadOnlyList<SpeechDelayDiagnostic> Diagnostics { get; }

    /// <summary>A short explanation suitable for an inspection report.</summary>
    public string Reason { get; }
}
