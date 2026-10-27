using System.Numerics;

namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>One evaluated sample: the 33 input weights, every bound part's pre-skin pose, and what was not applied.</summary>
public sealed class ActorSpeechFrame
{
    private readonly float[] _weights;
    private readonly Dictionary<ActorSpeechPart, Vector3[]> _poses;

    /// <summary>Takes ownership of the evaluated arrays.</summary>
    internal ActorSpeechFrame(ActorSpeechRig rig, float[] weights, Dictionary<ActorSpeechPart, Vector3[]> poses,
        IReadOnlyList<int> unappliedChannels, long? sourceGeneration)
    {
        Rig = rig;
        SourceGeneration = sourceGeneration;
        _weights = weights;
        _poses = poses;
        UnappliedChannels = unappliedChannels;
    }

    /// <summary>The exact immutable rig that evaluated this frame; part names alone cannot authorize a scene update.</summary>
    internal ActorSpeechRig Rig { get; }

    /// <summary>The prepared source opening, or null for a standalone diagnostic rig evaluation.</summary>
    internal long? SourceGeneration { get; }

    /// <summary>The 33 input weights in LIP track order, copied.</summary>
    public ReadOnlyMemory<float> Weights => _weights;

    /// <summary>The bound parts this frame carries a pose for.</summary>
    public IReadOnlyCollection<ActorSpeechPartKind> PosedParts => _poses.Keys.Select(part => part.Kind).ToArray();

    /// <summary>
    ///     Facial channels (0 to 29) with a nonzero weight that no bound part applied, because every part lacks the
    ///     channel or finds it ambiguous. Head transform tracks are reported by <see cref="HeadTransformWeights" />.
    /// </summary>
    public IReadOnlyList<int> UnappliedChannels { get; }

    /// <summary>The HeadPitch, HeadRoll and HeadYaw weights (tracks 30 to 32). Original Skyrim LE can apply these
    /// to exact named TRI morphs; other rigs carry them for separate head motion.</summary>
    public ReadOnlyMemory<float> HeadTransformWeights => _weights.AsMemory(ActorSpeechRig.FacialChannelCount);

    /// <summary>Returns a bound part's pose in its geometry block's local frame.</summary>
    /// <exception cref="KeyNotFoundException">The part is not bound in this rig.</exception>
    public ReadOnlyMemory<Vector3> GetPose(ActorSpeechPartKind kind)
    {
        var matches = _poses.Keys.Where(part => part.Kind == kind).ToArray();
        if (matches.Length > 1) throw new InvalidOperationException("Several authored carriers share this kind; an exact part is required.");
        return matches.Length == 1 ? _poses[matches[0]] : throw new KeyNotFoundException("The part is not bound in this rig.");
    }

    /// <summary>Uses the immutable rig part, never a generic-kind alias, to select a prepared carrier.</summary>
    internal ReadOnlyMemory<Vector3> GetPose(ActorSpeechPart part) => _poses[part];

    /// <summary>Returns a bound part's pose when the rig carries one.</summary>
    public bool TryGetPose(ActorSpeechPartKind kind, out ReadOnlyMemory<Vector3> pose)
    {
        var matches = _poses.Keys.Where(part => part.Kind == kind).ToArray();
        if (matches.Length == 1)
        {
            pose = _poses[matches[0]];
            return true;
        }

        pose = ReadOnlyMemory<Vector3>.Empty;
        return false;
    }
}
