using System.Numerics;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     Sampler for one native-viewer clip. Construction snapshots the rest graph
///     and builds the node-index track table once; <see cref="EvaluateNodeWorlds" /> then writes a
///     complete pose into caller-owned storage on every frame.
/// </summary>
internal sealed class BethesdaViewerAnimationPoseEvaluator
{
    private readonly int[] _parentIndices;
    private readonly RestTransform[] _restTransforms;
    private readonly BethesdaViewerNodeAnimationTrack?[] _tracksByNode;
    private readonly Matrix4x4[] _restLocalTransforms;
    private readonly Matrix4x4[] _havokNodeLocals;
    private readonly bool[] _havokVisibility;
    private readonly BethesdaViewerAnimationClip _samplingClip;
    private int? _havokTimeBits;
    private readonly OriginalSkyrimPosePlayback? _neutralPlayback;
    private long? _neutralSampleRevision;

    internal BethesdaViewerAnimationPoseEvaluator(
        IReadOnlyList<Matrix4x4> restLocalTransforms,
        IReadOnlyList<int?> parentIndices,
        BethesdaViewerAnimationClip clip)
    {
        ArgumentNullException.ThrowIfNull(restLocalTransforms);
        ArgumentNullException.ThrowIfNull(parentIndices);
        ArgumentNullException.ThrowIfNull(clip);
        if (restLocalTransforms.Count != parentIndices.Count)
        {
            throw new ArgumentException("Animation rest-transform and parent collections must be parallel.");
        }

        if (!BethesdaViewerAnimationValidator.TryValidate(
                clip,
                restLocalTransforms.Count,
                int.MaxValue,
                out var validationError))
        {
            throw new InvalidDataException(
                $"Animation clip '{clip.Name}' is invalid: {validationError}.");
        }

        Clip = clip;
        _samplingClip = clip;
        _neutralPlayback = clip.HavokAnimation?.CreateNeutralPosePlayback();
        _parentIndices = new int[parentIndices.Count];
        _restTransforms = new RestTransform[restLocalTransforms.Count];
        _tracksByNode = new BethesdaViewerNodeAnimationTrack?[restLocalTransforms.Count];
        _restLocalTransforms = restLocalTransforms.ToArray();
        _havokNodeLocals = new Matrix4x4[clip.HavokAnimation is null ? 0 : restLocalTransforms.Count];
        _havokVisibility = new bool[clip.HavokAnimation is null ? 0 : restLocalTransforms.Count];
        for (var nodeIndex = 0; nodeIndex < restLocalTransforms.Count; nodeIndex++)
        {
            var parentIndex = parentIndices[nodeIndex] ?? -1;
            if (parentIndex >= nodeIndex || parentIndex < -1)
            {
                throw new InvalidDataException(
                    $"Animation node {nodeIndex} has non-parent-first parent index {parentIndex}.");
            }

            _parentIndices[nodeIndex] = parentIndex;
            _restTransforms[nodeIndex] = Decompose(restLocalTransforms[nodeIndex]);
        }

        foreach (var track in clip.NodeTracks)
        {
            if (track.NodeIndex < 0 || track.NodeIndex >= _tracksByNode.Length)
            {
                throw new InvalidDataException(
                    $"Animation clip '{clip.Name}' targets invalid node {track.NodeIndex}.");
            }

            if (_tracksByNode[track.NodeIndex] is not null)
            {
                throw new InvalidDataException(
                    $"Animation clip '{clip.Name}' targets node {track.NodeIndex} more than once.");
            }

            _tracksByNode[track.NodeIndex] = track;
        }
    }

    internal int NodeCount => _restTransforms.Length;

    internal BethesdaViewerAnimationClip? Clip { get; }

    /// <summary>The effective source binding, including a static pose that is not a selectable clip.</summary>
    internal BethesdaViewerHavokAnimation? HavokAnimation => _samplingClip.HavokAnimation;

    /// <summary>Per-evaluator elapsed history; static and explicit single-clip routes have no composed clock.</summary>
    internal double NeutralPosePlaybackElapsedSeconds => _neutralPlayback?.ElapsedSeconds ?? 0;

    /// <summary>Advances each unique source once; pose reads never advance clocks.</summary>
    internal void AdvanceSource(float deltaSeconds, CancellationToken cancellationToken = default)
    {
        if (_neutralPlayback is null) throw new InvalidOperationException("No neutral generator playback is selected.");
        _neutralPlayback.Advance(deltaSeconds, cancellationToken);
    }

    /// <summary>Rejects unsupported complete capture histories before any update is applied.</summary>
    internal void ValidateSourceHistory(IReadOnlyList<float> updateDeltas, CancellationToken cancellationToken = default)
    {
        if (_neutralPlayback is null) throw new InvalidOperationException("No neutral generator playback is selected.");
        _neutralPlayback.ValidateHistory(updateDeltas, cancellationToken);
    }

    /// <summary>Uses the selected clip first, or the separately prepared static pose when no clip is selected.</summary>
    internal static BethesdaViewerAnimationPoseEvaluator? CreateForPresentation(
        IReadOnlyList<Matrix4x4> restLocalTransforms,
        IReadOnlyList<int?> parentIndices,
        BethesdaViewerAnimationClip? selectedClip,
        BethesdaViewerHavokAnimation? initialPose) => selectedClip is not null
        ? new(restLocalTransforms, parentIndices, selectedClip)
        : initialPose is not null ? new(restLocalTransforms, parentIndices, initialPose) : null;

    /// <summary>Reuses the exact named-node sampler without publishing a playable clip.</summary>
    private BethesdaViewerAnimationPoseEvaluator(
        IReadOnlyList<Matrix4x4> restLocalTransforms,
        IReadOnlyList<int?> parentIndices,
        BethesdaViewerHavokAnimation initialPose)
        : this(restLocalTransforms, parentIndices, InitialSamplingClip(initialPose))
    {
        Clip = null;
    }

    private static BethesdaViewerAnimationClip InitialSamplingClip(BethesdaViewerHavokAnimation initialPose)
    {
        if (!initialPose.IsInitialPose)
            throw new InvalidDataException("A default actor pose must be an explicitly prepared static HKX pose.");
        // This adapter exists only inside the evaluator; it is never added to a scene or export catalog.
        return new("Initial actor pose", 0, initialPose.Duration, false, [], [], [], HavokAnimation: initialPose);
    }

    internal void EvaluateNodeWorlds(float clockSeconds, Span<Matrix4x4> nodeWorlds)
    {
        if (nodeWorlds.Length < _restTransforms.Length)
        {
            throw new ArgumentException("Node-world output span is too small.", nameof(nodeWorlds));
        }

        if (_samplingClip.HavokAnimation is { } havok)
        {
            EnsureHavokSample(clockSeconds);
            for (var nodeIndex = 0; nodeIndex < _restTransforms.Length; nodeIndex++)
            {
                var boneIndex = havok.BoneForNode(nodeIndex);
                var parent = _parentIndices[nodeIndex];
                var local = boneIndex >= 0 ? _havokNodeLocals[nodeIndex] : _restLocalTransforms[nodeIndex];
                nodeWorlds[nodeIndex] = local * (parent >= 0 ? nodeWorlds[parent] : Matrix4x4.Identity);
                if (!IsFinite(nodeWorlds[nodeIndex]))
                {
                    throw new InvalidDataException($"HKX animation node {nodeIndex} produced a non-finite world transform.");
                }
            }
            return;
        }

        for (var nodeIndex = 0; nodeIndex < _restTransforms.Length; nodeIndex++)
        {
            var rest = _restTransforms[nodeIndex];
            var rotation = rest.Rotation;
            var translation = rest.Translation;
            var scale = rest.Scale;
            if (_tracksByNode[nodeIndex] is { } track)
            {
                var trackTime = MapTime(
                    clockSeconds,
                    track.Frequency,
                    track.Phase,
                    _samplingClip.StartTime,
                    _samplingClip.EndTime,
                    _samplingClip.Loops,
                    _samplingClip.PingPongs);
                if (track.BsplineTransform is { } bspline)
                {
                    if (bspline.RotationControlPoints is { } rotationControlPoints)
                    {
                        rotation = NifOpenUniformCubicBspline.Sample(
                            rotationControlPoints,
                            bspline.StartTime,
                            bspline.StopTime,
                            trackTime);
                    }
                    else if (bspline.DefaultRotation is { } defaultRotation)
                    {
                        rotation = Normalize(defaultRotation);
                    }

                    if (bspline.TranslationControlPoints is { } translationControlPoints)
                    {
                        translation = NifOpenUniformCubicBspline.Sample(
                            translationControlPoints,
                            bspline.StartTime,
                            bspline.StopTime,
                            trackTime);
                    }
                    else if (bspline.DefaultTranslation is { } defaultTranslation)
                    {
                        translation = defaultTranslation;
                    }

                    if (bspline.ScaleControlPoints is { } scaleControlPoints)
                    {
                        scale = new Vector3(NifOpenUniformCubicBspline.Sample(
                            scaleControlPoints,
                            bspline.StartTime,
                            bspline.StopTime,
                            trackTime));
                    }
                    else if (bspline.DefaultScale is { } defaultScale)
                    {
                        scale = new Vector3(defaultScale);
                    }
                }
                else if (track.RotationKeys.Length > 0)
                {
                    rotation = SampleRotation(
                        track.RotationKeys,
                        trackTime,
                        track.RotationInterpolation);
                }
                else if (track.HasEulerRotation)
                {
                    rotation = SampleEulerRotation(track, trackTime);
                }

                if (track.TranslationKeys.Length > 0)
                {
                    translation = SampleTranslation(
                        track.TranslationKeys,
                        trackTime,
                        track.TranslationInterpolation);
                }

                if (track.ScaleKeys.Length > 0)
                {
                    scale = new Vector3(SampleFloat(
                        track.ScaleKeys,
                        trackTime,
                        track.ScaleInterpolation));
                }
            }

            var local = Matrix4x4.CreateScale(scale) * Matrix4x4.CreateFromQuaternion(rotation);
            local.Translation = translation;
            var parentIndex = _parentIndices[nodeIndex];
            nodeWorlds[nodeIndex] = parentIndex >= 0
                ? local * nodeWorlds[parentIndex]
                : local;
            if (!IsFinite(nodeWorlds[nodeIndex]))
            {
                throw new InvalidDataException(
                    $"Animation node {nodeIndex} produced a non-finite world transform.");
            }
        }
    }

    /// <summary>
    /// Evaluates written HKX visibility controllers and their descendants. Unwritten channels
    /// leave source presentation unchanged; they are never filled from a reference-float guess.
    /// </summary>
    /// <param name="clockSeconds">The same playback clock used for geometry.</param>
    /// <param name="nodeVisibility">Caller-owned output, in exact native node order.</param>
    internal void EvaluateNodeVisibility(float clockSeconds, Span<bool> nodeVisibility)
    {
        if (nodeVisibility.Length < NodeCount)
        {
            throw new ArgumentException("Node visibility output span is too small.", nameof(nodeVisibility));
        }
        nodeVisibility[..NodeCount].Fill(true);
        if (_samplingClip.HavokAnimation is not null)
        {
            EnsureHavokSample(clockSeconds);
            _havokVisibility.AsSpan().CopyTo(nodeVisibility);
        }
        for (var node = 0; node < NodeCount; node++)
        {
            var parent = _parentIndices[node];
            if (parent >= 0)
            {
                nodeVisibility[node] &= nodeVisibility[parent];
            }
        }
    }

    /// <summary>Shares one exact sample between geometry and visibility consumers at the same mapped clock.</summary>
    private void EnsureHavokSample(float clockSeconds)
    {
        if (_neutralPlayback is { } neutral)
        {
            if (_neutralSampleRevision == neutral.Revision) return;
            _samplingClip.HavokAnimation!.ApplySample(neutral.CurrentSample, _havokNodeLocals, _havokVisibility);
            _neutralSampleRevision = neutral.Revision;
            return;
        }
        var time = HavokAnimation?.IsInitialPose == true ? 0f : MapTime(clockSeconds, 1f, 0f,
            _samplingClip.StartTime, _samplingClip.EndTime, _samplingClip.Loops, _samplingClip.PingPongs);
        var bits = BitConverter.SingleToInt32Bits(time);
        if (_havokTimeBits == bits)
        {
            return;
        }
        _samplingClip.HavokAnimation!.Evaluate(time, _havokNodeLocals, _havokVisibility);
        _havokTimeBits = bits;
    }

    internal static float MapTime(
        float clockSeconds,
        float frequency,
        float phase,
        float startTime,
        float endTime,
        bool loops,
        bool pingPongs = false)
    {
        var safeClock = float.IsFinite(clockSeconds) ? clockSeconds : 0f;
        var safeFrequency = float.IsFinite(frequency) ? frequency : 1f;
        var safePhase = float.IsFinite(phase) ? phase : 0f;
        // Finite floats can still overflow when multiplied as float (MaxValue * MaxValue). Do the
        // clock arithmetic in double so looping never reaches Infinity % duration => NaN.
        var mapped = (double)safeClock * safeFrequency + safePhase;
        var duration = (double)endTime - startTime;
        if (!double.IsFinite(duration) || duration <= 0d)
        {
            return startTime;
        }

        if (!loops)
        {
            return (float)Math.Clamp(mapped, startTime, endTime);
        }

        var cycleDuration = pingPongs ? duration * 2d : duration;
        var wrapped = (mapped - startTime) % cycleDuration;
        if (wrapped < 0d)
        {
            wrapped += cycleDuration;
        }

        if (pingPongs && wrapped > duration)
        {
            wrapped = cycleDuration - wrapped;
        }

        return (float)(startTime + wrapped);
    }

    private static RestTransform Decompose(Matrix4x4 transform)
    {
        if (!IsFinite(transform) ||
            !Matrix4x4.Decompose(transform, out var scale, out var rotation, out var translation) ||
            !IsFinite(scale) ||
            !IsFinite(rotation) ||
            !IsFinite(translation))
        {
            throw new InvalidDataException("Animation rest transform is non-finite or not decomposable.");
        }

        return new RestTransform(scale, Normalize(rotation), translation);
    }

    private static Quaternion SampleRotation(
        BethesdaViewerQuaternionKey[] keys,
        float time,
        BethesdaViewerKeyInterpolation interpolation)
    {
        var (lower, upper, fraction) = Bracket(keys, time);
        if (lower == upper || interpolation == BethesdaViewerKeyInterpolation.Constant)
        {
            return Normalize(keys[lower].Value);
        }

        // Quadratic and TBC tangents are not retained by the current key model. Preserve the
        // authored enum but use the same labeled slerp approximation as the placed-world sampler.
        return Normalize(Quaternion.Slerp(keys[lower].Value, keys[upper].Value, fraction));
    }

    private static Quaternion SampleEulerRotation(
        BethesdaViewerNodeAnimationTrack track,
        float time)
    {
        var x = track.EulerXKeys is { Length: > 0 } xKeys
            ? SampleFloat(xKeys, time, track.RotationInterpolation)
            : 0f;
        var y = track.EulerYKeys is { Length: > 0 } yKeys
            ? SampleFloat(yKeys, time, track.RotationInterpolation)
            : 0f;
        var z = track.EulerZKeys is { Length: > 0 } zKeys
            ? SampleFloat(zKeys, time, track.RotationInterpolation)
            : 0f;
        return Normalize(
            Quaternion.CreateFromAxisAngle(Vector3.UnitZ, z) *
            Quaternion.CreateFromAxisAngle(Vector3.UnitY, y) *
            Quaternion.CreateFromAxisAngle(Vector3.UnitX, x));
    }

    private static Vector3 SampleTranslation(
        BethesdaViewerVector3Key[] keys,
        float time,
        BethesdaViewerKeyInterpolation interpolation)
    {
        var (lower, upper, fraction) = Bracket(keys, time);
        if (lower == upper || interpolation == BethesdaViewerKeyInterpolation.Constant)
        {
            return keys[lower].Value;
        }

        return interpolation == BethesdaViewerKeyInterpolation.Quadratic &&
               keys[lower].HasQuadraticTangents && keys[upper].HasQuadraticTangents
            ? NifQuadraticVectorCurve.Sample(
                keys[lower].Value, keys[upper].Value, keys[lower].Backward, keys[upper].Forward, fraction)
            : Vector3.Lerp(keys[lower].Value, keys[upper].Value, fraction);
    }

    private static float SampleFloat(
        BethesdaViewerFloatKey[] keys,
        float time,
        BethesdaViewerKeyInterpolation interpolation)
    {
        var (lower, upper, fraction) = Bracket(keys, time);
        return lower == upper || interpolation == BethesdaViewerKeyInterpolation.Constant
            ? keys[lower].Value
            : float.Lerp(keys[lower].Value, keys[upper].Value, fraction);
    }

    private static (int Lower, int Upper, float Fraction) Bracket(
        BethesdaViewerQuaternionKey[] keys,
        float time)
    {
        if (keys.Length == 1 || time <= keys[0].Time)
        {
            return (0, 0, 0f);
        }

        if (time >= keys[^1].Time)
        {
            return (keys.Length - 1, keys.Length - 1, 0f);
        }

        var lower = 0;
        var upper = keys.Length - 1;
        while (upper - lower > 1)
        {
            var middle = (lower + upper) / 2;
            if (keys[middle].Time <= time) lower = middle;
            else upper = middle;
        }

        return Fraction(lower, upper, keys[lower].Time, keys[upper].Time, time);
    }

    private static (int Lower, int Upper, float Fraction) Bracket(
        BethesdaViewerVector3Key[] keys,
        float time)
    {
        if (keys.Length == 1 || time <= keys[0].Time)
        {
            return (0, 0, 0f);
        }

        if (time >= keys[^1].Time)
        {
            return (keys.Length - 1, keys.Length - 1, 0f);
        }

        var lower = 0;
        var upper = keys.Length - 1;
        while (upper - lower > 1)
        {
            var middle = (lower + upper) / 2;
            if (keys[middle].Time <= time) lower = middle;
            else upper = middle;
        }

        return Fraction(lower, upper, keys[lower].Time, keys[upper].Time, time);
    }

    private static (int Lower, int Upper, float Fraction) Bracket(
        BethesdaViewerFloatKey[] keys,
        float time)
    {
        if (keys.Length == 1 || time <= keys[0].Time)
        {
            return (0, 0, 0f);
        }

        if (time >= keys[^1].Time)
        {
            return (keys.Length - 1, keys.Length - 1, 0f);
        }

        var lower = 0;
        var upper = keys.Length - 1;
        while (upper - lower > 1)
        {
            var middle = (lower + upper) / 2;
            if (keys[middle].Time <= time) lower = middle;
            else upper = middle;
        }

        return Fraction(lower, upper, keys[lower].Time, keys[upper].Time, time);
    }

    private static (int Lower, int Upper, float Fraction) Fraction(
        int lower,
        int upper,
        float lowerTime,
        float upperTime,
        float time)
    {
        var span = upperTime - lowerTime;
        return (lower, upper, span <= 0f ? 0f : (time - lowerTime) / span);
    }

    private static Quaternion Normalize(Quaternion value)
    {
        return value.LengthSquared() > 1e-12f ? Quaternion.Normalize(value) : Quaternion.Identity;
    }

    private static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
    }

    private static bool IsFinite(Quaternion value)
    {
        return float.IsFinite(value.X) && float.IsFinite(value.Y) &&
               float.IsFinite(value.Z) && float.IsFinite(value.W);
    }

    private static bool IsFinite(Matrix4x4 value)
    {
        return float.IsFinite(value.M11) && float.IsFinite(value.M12) &&
               float.IsFinite(value.M13) && float.IsFinite(value.M14) &&
               float.IsFinite(value.M21) && float.IsFinite(value.M22) &&
               float.IsFinite(value.M23) && float.IsFinite(value.M24) &&
               float.IsFinite(value.M31) && float.IsFinite(value.M32) &&
               float.IsFinite(value.M33) && float.IsFinite(value.M34) &&
               float.IsFinite(value.M41) && float.IsFinite(value.M42) &&
               float.IsFinite(value.M43) && float.IsFinite(value.M44);
    }

    private readonly record struct RestTransform(
        Vector3 Scale,
        Quaternion Rotation,
        Vector3 Translation);
}
