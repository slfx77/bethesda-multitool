using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     NIF key interpolation basis, as authored (nif.xml KeyType). Vector3 quadratic tangents are
///     retained and sampled. Quaternion/scalar Quadratic
///     and TBC channels retain their existing labeled approximations.
/// </summary>
internal enum NifKeyInterpolation : byte
{
    Linear = 1,
    Quadratic = 2,
    Tbc = 3,
    XyzEuler = 4,
    Constant = 5
}

/// <summary>
///     A key with a time. <see cref="NifTrackSampler" /> finds the two keys around a time through this, so the
///     search is compiled for each key type and a sample allocates nothing.
/// </summary>
internal interface INifTimedKey
{
    float Time { get; }
}

internal readonly record struct NifQuatKey(float Time, Quaternion Value) : INifTimedKey;

internal readonly record struct NifVec3Key(
    float Time,
    Vector3 Value,
    Vector3 Forward = default,
    Vector3 Backward = default,
    bool HasQuadraticTangents = false) : INifTimedKey;

internal readonly record struct NifFloatKey(float Time, float Value) : INifTimedKey;

internal readonly record struct NifAnimTextKey(float Time, string Label);

/// <summary>
///     One animated node's keyframe tracks (from NiKeyframeData / NiTransformData) plus the timing
///     fields of the controller that drives it. Any channel may be empty — the node's authored rest
///     transform fills in per channel during pose evaluation.
/// </summary>
internal sealed record NifNodeTrack(
    string NodeName,
    float Frequency,
    float Phase,
    NifKeyInterpolation RotationInterpolation,
    NifQuatKey[] RotationKeys,
    NifKeyInterpolation TranslationInterpolation,
    NifVec3Key[] TranslationKeys,
    NifKeyInterpolation ScaleInterpolation,
    NifFloatKey[] ScaleKeys,
    // XYZ-Euler rotation (KeyType 4): three per-axis angle KeyGroups instead of quaternion keys
    // (the Goodsprings saloon sign's swing is authored this way). Null when the rotation channel
    // is quaternion-keyed or absent; an axis without keys holds angle 0.
    NifFloatKey[]? EulerXKeys = null,
    NifFloatKey[]? EulerYKeys = null,
    NifFloatKey[]? EulerZKeys = null)
{
    public bool HasEulerRotation =>
        EulerXKeys is { Length: > 0 } || EulerYKeys is { Length: > 0 } || EulerZKeys is { Length: > 0 };

    public bool HasAnyKeys =>
        RotationKeys.Length > 0 || TranslationKeys.Length > 0 || ScaleKeys.Length > 0 ||
        HasEulerRotation;

    /// <summary>True when any channel carries at least two keys — i.e. the track actually moves.</summary>
    public bool HasMotion =>
        RotationKeys.Length > 1 || TranslationKeys.Length > 1 || ScaleKeys.Length > 1 ||
        EulerXKeys is { Length: > 1 } || EulerYKeys is { Length: > 1 } || EulerZKeys is { Length: > 1 };
}

/// <summary>
///     One bone in the flattened animation rig. Bones are ordered parents-before-children so a single
///     forward pass composes world transforms. Rest S/R/T is the node's authored local transform.
///     <see cref="SourceBlockIndex" /> is the NIF node block this bone came from — the skin exporter
///     maps skin-bone REFS through it (names alone are ambiguous: FNV's nv_ncr_flag_s carries two
///     node chains with identical names).
/// </summary>
internal sealed record NifAnimBone(
    string Name,
    int ParentIndex,
    Vector3 RestTranslation,
    Quaternion RestRotation,
    float RestScale,
    int SourceBlockIndex = -1);

/// <summary>
///     A compatible clock shared by every moving TES3 per-node controller in one embedded rig.
///     This is deliberately independent of the selected ambient clip: a creature's plain
///     <c>Idle</c> text-key window remains the normal preview, while the native Mesh Viewer can
///     expose the complete authored controller traversal as a separate diagnostic clip.
/// </summary>
internal readonly record struct NifControllerCycle(
    float Frequency,
    float Phase,
    float StartTime,
    float StopTime,
    NifCycleType Cycle,
    // Bone/track slots driven by this clock. TES3 can mix clamp body controllers with an
    // independent reverse lane in one NIF, so the clock must retain its exact target subset.
    int[]? TrackIndices);

/// <summary>
///     A mesh's complete animation description: the bone tree, per-bone keyframe tracks (parallel to
///     <see cref="Bones" />; null = static bone), the authored text keys, and the resolved play window.
///     Both the TES3 per-node NiKeyframeController graph and the modern
///     NiControllerManager/NiControllerSequence graph compile down to this one model — only the
///     collector differs.
/// </summary>
internal sealed record NifMeshAnimation(
    NifAnimBone[] Bones,
    NifNodeTrack?[] Tracks,
    NifAnimTextKey[] TextKeys,
    float ClipStart,
    float ClipStop,
    bool ClipLoops,
    // Present only when all active moving TES3 node controllers agree on one finite reverse clock.
    // Placed-world playback continues to use the selected Clip* fields; the raw native viewer may
    // offer this full controller window alongside Embedded Idle.
    NifControllerCycle? FullControllerCycle = null)
{
    public float ClipLength => ClipStop - ClipStart;
}
