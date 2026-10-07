using BethesdaMultitool.Core.Formats.FaceGen.Tri;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>How one LIP channel resolved on one bound part, with every candidate kept visible.</summary>
public sealed class ActorSpeechChannelBinding
{
    /// <summary>Creates one channel row.</summary>
    internal ActorSpeechChannelBinding(int channelIndex, string channelName, ActorSpeechChannelStatus status,
        TriMorphReference? morph, bool usedEeCompatibility, IReadOnlyList<TriMorphReference> candidates,
        IReadOnlyList<TriMorphReference> conflicts, string reason)
    {
        ChannelIndex = channelIndex;
        ChannelName = channelName;
        Status = status;
        Morph = morph;
        UsedEeCompatibility = usedEeCompatibility;
        Candidates = candidates;
        Conflicts = conflicts;
        Reason = reason;
    }

    /// <summary>The LIP track index, 0 to 32.</summary>
    public int ChannelIndex { get; }

    /// <summary>The LIP track name.</summary>
    public string ChannelName { get; }

    /// <summary>Whether the channel drives a morph on this part.</summary>
    public ActorSpeechChannelStatus Status { get; }

    /// <summary>The driven source morph when <see cref="Status" /> is <see cref="ActorSpeechChannelStatus.Mapped" />.</summary>
    public TriMorphReference? Morph { get; }

    /// <summary>True when the driven morph is a raw Ee label standing in for the Eee channel.</summary>
    public bool UsedEeCompatibility { get; }

    /// <summary>Every source morph that qualified: the canonical candidates, then the raw Ee candidates.</summary>
    public IReadOnlyList<TriMorphReference> Candidates { get; }

    /// <summary>Raw Ee morphs left unapplied because a canonical Eee exists.</summary>
    public IReadOnlyList<TriMorphReference> Conflicts { get; }

    /// <summary>A short explanation for reports.</summary>
    public string Reason { get; }
}
