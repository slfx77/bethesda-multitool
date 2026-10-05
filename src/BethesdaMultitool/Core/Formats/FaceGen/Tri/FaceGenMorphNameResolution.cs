namespace BethesdaMultitool.Core.Formats.FaceGen.Tri;

/// <summary>The outcome of resolving one engine facial channel under one explicit morph naming policy.</summary>
/// <remarks>
///     Every candidate stays visible, in source order (differential family first, then statistical, each by index),
///     so a caller can show ambiguity and conflicts instead of a silently chosen morph. The selected morph keeps
///     the document's own family and index; no label, byte or hash is rewritten.
/// </remarks>
public sealed class FaceGenMorphNameResolution
{
    /// <summary>Owns the policy's candidate arrays and publishes them as read-only views.</summary>
    /// <remarks>A selected morph with no canonical candidate can only have come from the raw Ee candidates.</remarks>
    internal FaceGenMorphNameResolution(string engineChannel, FaceGenMorphNamePolicy policy,
        FaceGenMorphNameStatus status, TriMorphReference? morph, TriMorphReference[] canonicalCandidates,
        TriMorphReference[] compatibilityCandidates, string reason)
    {
        EngineChannel = engineChannel;
        Policy = policy;
        Status = status;
        Morph = morph;
        UsedEeCompatibility = morph.HasValue && canonicalCandidates.Length == 0;
        CanonicalCandidates = Array.AsReadOnly(canonicalCandidates);
        CompatibilityCandidates = Array.AsReadOnly(compatibilityCandidates);
        Conflicts = canonicalCandidates.Length > 0 ? CompatibilityCandidates : Array.Empty<TriMorphReference>();
        Reason = reason;
    }

    /// <summary>The engine channel name that was resolved, exactly as the caller supplied it.</summary>
    public string EngineChannel { get; }

    /// <summary>The explicit policy that produced this outcome.</summary>
    public FaceGenMorphNamePolicy Policy { get; }

    /// <summary>Whether one morph was selected, none qualified, or several did.</summary>
    public FaceGenMorphNameStatus Status { get; }

    /// <summary>The selected source morph when <see cref="Status" /> is <see cref="FaceGenMorphNameStatus.Mapped" />.</summary>
    public TriMorphReference? Morph { get; }

    /// <summary>True only when the selected morph is a raw Ee label standing in for the engine's Eee channel.</summary>
    public bool UsedEeCompatibility { get; }

    /// <summary>Every morph whose label equals the engine channel under the engine's ASCII case-insensitive comparison.</summary>
    public IReadOnlyList<TriMorphReference> CanonicalCandidates { get; }

    /// <summary>Every raw Ee morph the repair policy considered for the Eee channel; empty for any other channel or policy.</summary>
    public IReadOnlyList<TriMorphReference> CompatibilityCandidates { get; }

    /// <summary>Raw Ee morphs left unapplied because a canonical Eee candidate exists; reported, never blended.</summary>
    public IReadOnlyList<TriMorphReference> Conflicts { get; }

    /// <summary>A short explanation suitable for an inspection report.</summary>
    public string Reason { get; }
}
