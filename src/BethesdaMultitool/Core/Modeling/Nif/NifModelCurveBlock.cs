namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Why a NIF animation source (a key group, a B-spline channel, a controller or sequence clock) cannot be mapped onto
///     the Shared G13 animation vocabulary (cut-1b slice 2). Every reason is fail closed: the source stays native state and
///     nothing is approximated, resampled or substituted.
/// </summary>
internal enum NifModelCurveBlock
{
    /// <summary>Not blocked: the source mapped, or held nothing to map.</summary>
    None = 0,

    /// <summary>
    ///     The stored key type is not one the mapping knows (anything but LINEAR 1, QUADRATIC 2, TBC 3 and CONST 5 for a
    ///     component group, or 1 to 5 for a rotation). Fail closed rather than guess a stride or an evaluator.
    /// </summary>
    UnknownKeyType,

    /// <summary>An XYZ_ROTATION (key type 4) Euler rotation: Shared has no per-axis Euler form yet (SA3 pending).</summary>
    EulerRotation,

    /// <summary>
    ///     A TBC (key type 3) quaternion rotation: Shared refuses component TBC on a rotation and has no Squad form (SA6
    ///     pending; RE-24 settled the engine's evaluator).
    /// </summary>
    TbcRotation,

    /// <summary>A QUADRATIC (key type 2) quaternion rotation: no Shared form (SA6 pending; RE-24).</summary>
    QuadraticRotation,

    /// <summary>A key time is not finite, or the key times are not strictly increasing (Shared's key rule).</summary>
    InvalidKeyTimes,

    /// <summary>A key value, tangent, TBC parameter, endpoint tangent or control point is not finite.</summary>
    NonFiniteValue,

    /// <summary>
    ///     A rotation key is still outside Shared's Float32 unit tolerance after RE-17's exact normalization (never seen on
    ///     retail data; reachable only through extreme stored magnitudes).
    /// </summary>
    NonUnitRotation,

    /// <summary>A B-spline channel has a handle but its NiBSplineData or NiBSplineBasisData was not supplied.</summary>
    BsplineMissingData,

    /// <summary>
    ///     The NiBSplineBasisData control-point count is below the degree-3 minimum of four, or above Shared's
    ///     <c>SceneBSplineCurve.MaximumControlPointCount</c>.
    /// </summary>
    BsplineControlPointCount,

    /// <summary>The B-spline start or stop time is not finite, or the stop is not after the start.</summary>
    BsplineInvalidInterval,

    /// <summary>The channel's controls (handle plus count times width) run past the NiBSplineData array.</summary>
    BsplineControlsOutOfRange,

    /// <summary>
    ///     A compact channel's Half Range (the multiplier) is negative: BMT's existing admission rule
    ///     (NifBsplineTransformReader), which the plan keeps. Every retail half range is positive.
    /// </summary>
    BsplineNegativeHalfRange,

    /// <summary>
    ///     A free-running controller whose active bit (flags 0x08) is clear (RE-22 rule 3, NativeOnly 'inactive
    ///     controller'): the engine updates it only for consumers that call StartAnimations, which the file cannot reveal.
    /// </summary>
    InactiveController,

    /// <summary>
    ///     The NiControllerManager or NiMultiTargetTransformController that drives a sequence has its active bit clear
    ///     (RE-22 rule 1 exception): none of the sequences it drives play.
    /// </summary>
    InactiveManager,

    /// <summary>
    ///     A free-running controller with the double sentinel clock (start +FLT_MAX, stop -FLT_MAX) that carries a curve
    ///     (RE-22 rule 3a, NativeOnly 'sentinel clock with curve').
    /// </summary>
    SentinelClockWithCurve,

    /// <summary>
    ///     A clock whose engine output is degenerate (RE-22 rule 3b): exactly one sentinel, stop before start, the
    ///     undefined cycle 3, or a non-finite frequency, phase, start or stop.
    /// </summary>
    DegenerateClock
}
