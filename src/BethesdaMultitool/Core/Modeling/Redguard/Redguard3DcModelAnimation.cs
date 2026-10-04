using System.Globalization;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Redguard;

/// <summary>
///     The pose clip of a Redguard <c>.3DC</c> document (cut-1c plan section 4, "Clip"): one <see cref="SceneAnimation" />
///     named <see cref="ClipName" /> holding one <see cref="SceneMorphTargetTrack" /> per pose target on node 0. Frame i
///     (i = 0 .. N-1) is shown from <c>i / 15</c> s, frame 0 being the keyframe itself (every weight zero); target t (pose
///     t, frame t, t = 1 .. N-1) is a Step curve of <see cref="KeysPerTarget" /> keys, 0 at 0 s, 1 at <c>t / 15</c> s and 0
///     again at <c>(t + 1) / 15</c> s, except that the last target holds 1 to <c>N / 15</c> s: ONE DERIVED FINAL KEY
///     repeating frame N-1, so the clip spans N frame periods and the last pose is held for one period.
/// </summary>
/// <remarks>
///     <para>
///         Sampled at any time, the targets give exactly the one-hot weights of the plan's single morph-weight track (keys
///         at <c>i / 15</c> s for i = 0 .. N with the derived final key), and every key time is the same correctly rounded
///         float32 division <see cref="KeyTime" />, so the curves share their knots. The per-target form is the only one
///         whose Blender payload is linear in N (slice-7 follow-up, owner rule "close each Blender clip gap"): Shared's
///         native-animation budget (<c>BlendAnimationAdmission.Validate</c> and the importer's matching 128 MiB check in
///         <c>import_model._animation_prepare</c>) charges each channel keys x (1 + width) x 4 bytes plus keys x width x
///         primitives x 80, plus the owner's rest reset (N - 1) x primitives x 80 once per clip. One (N - 1)-wide track
///         of N + 1 keys therefore costs about 80 x N^2 x primitives and was refused on CYRSA001, CYRSA013 and THUGA005
///         (137,162,168, 143,274,920 and 141,389,344 bytes against 134,217,728), while N - 1 scalar curves of 3 keys cost
///         (N - 1) x (24 + 320 x primitives), at most 3,066,176 bytes on retail (CYRSA013). Blender
///         carries the curves natively (Shared SA5, <c>animation-native-curves</c>). The GLB writer packs them into one
///         Step weights sampler per node over their union knots, the same (N + 1) keys and one-hot values
///         (<c>animation.morph-targets-packed</c>, Converted with zero packing error), and records each curve's declaration
///         in its animation metadata.
///     </para>
///     <para>
///         <see cref="SceneAnimation.DurationSeconds" /> stays null on purpose: the GLB writer refuses a keyed clip whose
///         authored duration differs from its last key (Shared <c>ModelGltfAdmission</c>, "An authored clip duration
///         differing from its last standard key requires explicit timeline lowering"), so the draft's duration N/15 with
///         the last key at (N-1)/15 would have made every <c>.3DC</c> unwritable; the derived key carries the N/15 end
///         instead. The rate and the interpolation are Assumed (design section 4.2; RE-3), declared through
///         <see cref="SceneAnimationTiming" />, and the derived key is recorded in the <c>bmt.redguard.3dc.clip</c> native
///         row (<see cref="NativePayload" />). On Blender's 32 frames per second timeline a key lands at
///         <c>32 * key / 15</c>, a fractional native frame; hop D confirms the readback at those times.
///     </para>
///     <para>
///         The clip itself holds <see cref="KeysPerTarget" /> x (N - 1) keys, but a writer that packs it into one weights
///         sampler (the GLB writer does) holds (N + 1) x (N - 1) weights (<see cref="WeightCount" />): 229 x 227 = 51,983 on
///         the longest retail stack (TIRBA001, 228 frames). The reader refuses a stack past <see cref="MaximumWeights" />
///         packed weights before it parses (slice-6 review finding 5).
///     </para>
/// </remarks>
internal static class Redguard3DcModelAnimation
{
    /// <summary>The clip's name.</summary>
    public const string ClipName = "poses";

    /// <summary>The assumed playback rate, frames per second.</summary>
    public const int FramesPerSecond = 15;

    /// <summary>The Step keys of every pose target's curve: off, on at its frame, off (or held) one period later.</summary>
    public const int KeysPerTarget = 3;

    /// <summary>
    ///     The most packed weights a clip may reach, 2^20 (4 MiB of float32 per copy): (N + 1) x (N - 1) = N^2 - 1 stays
    ///     within it up to <see cref="MaximumFrames" /> frames, about 20 times the longest retail clip's 51,983.
    /// </summary>
    public const long MaximumWeights = 1L << 20;

    /// <summary>The most frames whose clip fits <see cref="MaximumWeights" /> (1,024^2 - 1 = 1,048,575).</summary>
    public const int MaximumFrames = 1024;

    /// <summary>
    ///     The weights the clip of an <paramref name="frameCount" />-frame stack packs to when a writer lowers its curves
    ///     into one weights sampler: (N + 1) keys x (N - 1) targets, and 0 for a single frame, which has no clip.
    /// </summary>
    public static long WeightCount(int frameCount)
    {
        return frameCount < 2 ? 0 : ((long)frameCount + 1) * ((long)frameCount - 1);
    }

    /// <summary>The evidence the clip's timing and native row carry.</summary>
    public const string RateEvidence =
        "15 frames per second and Step interpolation are Assumed (design section 4.2; RE-3, RG.EXE, pending): frame i " +
        "is keyed at i/15 s and held until the next frame, and a derived final key at N/15 s holds the last pose for one " +
        "frame period at the assumed rate";

    /// <summary>The time of key <paramref name="key" /> in seconds: <c>key / 15f</c>.</summary>
    public static float KeyTime(int key)
    {
        return key / (float)FramesPerSecond;
    }

    /// <summary>
    ///     The clip of an <paramref name="frameCount" />-frame stack whose mesh node is <paramref name="nodeIndex" />, or
    ///     null for a single-frame stack, which has no later pose to show.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The frame count is not positive.</exception>
    public static SceneAnimation? Create(int frameCount, int nodeIndex = 0)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameCount);
        if (frameCount < 2)
        {
            return null;
        }

        var tracks = new SceneMorphTargetTrack[frameCount - 1];
        for (var frame = 1; frame < frameCount; frame++)
        {
            // The last target's third key is the derived final key: it repeats frame N-1 until N/15 s.
            var last = frame == frameCount - 1;
            var weight = new SceneCurve(1, [0f, KeyTime(frame), KeyTime(frame + 1)], [0f, 1f, last ? 1f : 0f],
                SceneInterpolation.Step);
            tracks[frame - 1] = new SceneMorphTargetTrack(nodeIndex, frame - 1, weight);
        }

        return new SceneAnimation(ClipName, [], durationSeconds: null,
            timing: new SceneAnimationTiming(FramesPerSecond, provenance: SceneValueProvenance.Assumed,
                evidence: RateEvidence),
            morphTargetTracks: tracks);
    }

    /// <summary>
    ///     The <c>bmt.redguard.3dc.clip</c> payload: the rate, the interpolation, the per-target curves and the derived
    ///     final key.
    /// </summary>
    public static JsonObject NativePayload(int frameCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frameCount);
        if (frameCount < 2)
        {
            return new JsonObject
            {
                ["frames"] = frameCount,
                ["clip"] = null,
                ["note"] = "a single-frame stack has no later pose, so no clip is written"
            };
        }

        return new JsonObject
        {
            ["frames"] = frameCount,
            ["clip"] = ClipName,
            ["targets"] = frameCount - 1,
            ["form"] = "one Step curve per pose target (SceneMorphTargetTrack), sharing its key times with every other",
            ["framesPerSecond"] = FramesPerSecond,
            ["rateProvenance"] = SceneValueProvenance.Assumed.ToString(),
            ["interpolation"] = SceneInterpolation.Step.ToString(),
            ["interpolationProvenance"] = SceneValueProvenance.Assumed.ToString(),
            ["keysPerTarget"] = KeysPerTarget,
            ["keys"] = (long)KeysPerTarget * (frameCount - 1),
            ["keyTimes"] = "key / 15 seconds, one float32 division each",
            ["weights"] = "target t (pose t, t = 1 .. N-1): 0 at 0 s, 1 at t/15 s, 0 at (t+1)/15 s; the last target " +
                          "keeps 1 at N/15 s (the derived final key), so at any time the weights are one-hot on the " +
                          "frame shown, all zero for frame 0 (the keyframe)",
            ["packedWeights"] = WeightCount(frameCount),
            ["packedWeightsNote"] = "(N + 1) keys x (N - 1) targets when a writer packs the curves into one weights " +
                                    "sampler over their shared key times",
            ["derivedFinalKey"] = new JsonObject
            {
                ["key"] = frameCount,
                ["timeSeconds"] = KeyTime(frameCount),
                ["repeatsFrame"] = frameCount - 1,
                ["reason"] = "holds the last pose for one frame period at the assumed rate, so the clip spans " +
                             string.Create(CultureInfo.InvariantCulture, $"{frameCount}") + " frame periods"
            },
            ["durationSeconds"] = null,
            ["durationReason"] =
                "not authored: the GLB writer refuses a keyed clip whose authored duration differs from its last key; " +
                "the derived final key carries the end instead",
            ["evidence"] = RateEvidence
        };
    }
}
