using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Cut-1b slice 2: maps the lossless key-group views of slice 1 (<see cref="NifKeyGroupView" />,
///     <see cref="NifRotationKeysView" />) onto Shared transform curves (plan sections 1.2 and 1.3, with the RE results of
///     docs/formats/nif-animation-engine-behavior-20260925.md). Pure and synchronous; it allocates only the owned output
///     arrays.
/// </summary>
/// <remarks>
///     <para>Component groups (float and Vector3):</para>
///     <list type="bullet">
///         <item>LINEAR (1) maps to <see cref="SceneInterpolation.Linear" />, CONST (5) to <see cref="SceneInterpolation.Step" />.</item>
///         <item>
///             QUADRATIC (2) maps to <see cref="SceneInterpolation.Hermite" /> with each key's [Forward, Value, Backward] as
///             Shared's [incoming, value, outgoing], exactly as stored: no interval scaling, no exchange, signed zeros kept
///             (RE-18).
///         </item>
///         <item>
///             TBC (3) maps to <see cref="SceneInterpolation.Tbc" /> with <c>SceneTbcParameters(tension = float 0,
///             continuity = float 1, bias = float 2)</c> in file order (the TBC order rule; nif.xml's t, b, c labels are
///             wrong for the second and third floats) and the RE-19 endpoints of <see cref="NifModelTbcEndpoints" />.
///         </item>
///         <item>A scale float s becomes (s, s, s): values, tangents and endpoints are all replicated.</item>
///     </list>
///     <para>Quaternion rotation groups:</para>
///     <list type="bullet">
///         <item>
///             LINEAR (1) maps to <see cref="SceneInterpolation.GamebryoCounterWarpedNlerp" /> with the keys of
///             <see cref="NifRotationKeyEngineRule" /> (RE-17: chain sign alignment, W clamp, exact normalization),
///             permuted from the file's W, X, Y, Z to Shared's X, Y, Z, W with no conjugation.
///         </item>
///         <item>CONST (5) maps to <see cref="SceneInterpolation.Step" /> with the same RE-17 keys (RE-17 rule step 4).</item>
///         <item>
///             XYZ_ROTATION (4) is blocked until SA3; TBC (3) and QUADRATIC (2) quaternions are blocked until SA6; any
///             other key type is blocked (fail closed).
///         </item>
///     </list>
///     <para>
///         A group whose keys Shared could not hold (a non-finite or non-increasing time, a non-finite value, tangent or
///         parameter) is blocked rather than repaired.
///     </para>
/// </remarks>
internal static class NifModelCurveMapping
{
    /// <summary>How many times a NIF scale float is repeated to form Shared's three-component scale.</summary>
    public const int ScaleReplication = 3;

    /// <summary>The Shared width of a rotation value (X, Y, Z, W).</summary>
    public const int RotationComponentCount = 4;

    /// <summary>Maps a translation key group (Vector3) of NiTransformData or NiKeyframeData.</summary>
    /// <param name="group">The translation group.</param>
    /// <returns>The curve, a blocked reason, or <see cref="NifModelCurveResult.NoKeys" /> for an empty group.</returns>
    /// <exception cref="ArgumentException">The group is not a Vector3 group.</exception>
    public static NifModelCurveResult MapTranslation(in NifKeyGroupView group)
    {
        RequireLayout(group, NifKeyValueLayout.Vector3);
        return MapComponents(group, 1);
    }

    /// <summary>Maps a scale key group (float) of NiTransformData or NiKeyframeData, replicating s to (s, s, s).</summary>
    /// <param name="group">The scale group.</param>
    /// <returns>The curve, a blocked reason, or <see cref="NifModelCurveResult.NoKeys" /> for an empty group.</returns>
    /// <exception cref="ArgumentException">The group is not a float group.</exception>
    public static NifModelCurveResult MapScale(in NifKeyGroupView group)
    {
        RequireLayout(group, NifKeyValueLayout.Float);
        return MapComponents(group, ScaleReplication);
    }

    /// <summary>
    ///     Maps a float or Vector3 key group, each stored component repeated <paramref name="replication" /> times in the
    ///     Shared vector (component j of the output reads stored component j / replication).
    /// </summary>
    /// <param name="group">The float or Vector3 group.</param>
    /// <param name="replication">How many times each stored component is repeated; 1 keeps the stored width.</param>
    /// <returns>The curve, a blocked reason, or <see cref="NifModelCurveResult.NoKeys" /> for an empty group.</returns>
    /// <exception cref="ArgumentException">The group is neither a float nor a Vector3 group.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The replication is not positive.</exception>
    public static NifModelCurveResult MapComponents(in NifKeyGroupView group, int replication = 1)
    {
        if (group.Layout is not (NifKeyValueLayout.Float or NifKeyValueLayout.Vector3))
        {
            throw new ArgumentException(
                $"Only float and Vector3 key groups map to component curves, not {group.Layout}.", nameof(group));
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(replication);
        if (group.Count == 0)
        {
            return NifModelCurveResult.NoKeys;
        }

        SceneInterpolation interpolation;
        switch (group.KeyType)
        {
            case (uint)NifKeyInterpolation.Linear:
                interpolation = SceneInterpolation.Linear;
                break;
            case (uint)NifKeyInterpolation.Constant:
                interpolation = SceneInterpolation.Step;
                break;
            case (uint)NifKeyInterpolation.Quadratic:
                interpolation = SceneInterpolation.Hermite;
                break;
            case (uint)NifKeyInterpolation.Tbc:
                interpolation = SceneInterpolation.Tbc;
                break;
            default:
                return NifModelCurveResult.Blocked(NifModelCurveBlock.UnknownKeyType);
        }

        if (!TryReadTimes(group, out var times))
        {
            return NifModelCurveResult.Blocked(NifModelCurveBlock.InvalidKeyTimes);
        }

        var width = group.ComponentCount * replication;
        return interpolation switch
        {
            SceneInterpolation.Hermite => MapHermite(group, times, width, replication),
            SceneInterpolation.Tbc => MapTbc(group, times, width, replication),
            _ => MapPlain(group, times, width, replication, interpolation)
        };
    }

    /// <summary>
    ///     Maps the rotation part of NiTransformData or NiKeyframeData. Only LINEAR and CONST quaternion groups map; see
    ///     the class remarks for the blocked kinds.
    /// </summary>
    /// <param name="rotation">The rotation view.</param>
    /// <returns>The curve, a blocked reason, or <see cref="NifModelCurveResult.NoKeys" /> when no rotation key is stored.</returns>
    /// <exception cref="ArgumentException">The view's quaternion keys disagree with its stored count or type.</exception>
    public static NifModelCurveResult MapRotation(in NifRotationKeysView rotation)
    {
        if (rotation.StoredKeyCount == 0)
        {
            return NifModelCurveResult.NoKeys;
        }

        SceneInterpolation interpolation;
        switch (rotation.KeyType)
        {
            case (uint)NifKeyInterpolation.Linear:
                interpolation = SceneInterpolation.GamebryoCounterWarpedNlerp;
                break;
            case (uint)NifKeyInterpolation.Constant:
                interpolation = SceneInterpolation.Step;
                break;
            case (uint)NifKeyInterpolation.XyzEuler:
                return NifModelCurveResult.Blocked(NifModelCurveBlock.EulerRotation);
            case (uint)NifKeyInterpolation.Tbc:
                return NifModelCurveResult.Blocked(NifModelCurveBlock.TbcRotation);
            case (uint)NifKeyInterpolation.Quadratic:
                return NifModelCurveResult.Blocked(NifModelCurveBlock.QuadraticRotation);
            default:
                return NifModelCurveResult.Blocked(NifModelCurveBlock.UnknownKeyType);
        }

        var keys = rotation.Keys;
        if (keys.Layout != NifKeyValueLayout.Quaternion || keys.KeyType != rotation.KeyType ||
            keys.NumKeys != rotation.StoredKeyCount)
        {
            throw new ArgumentException(
                "The rotation view's quaternion keys disagree with its stored key count or key type.", nameof(rotation));
        }

        if (!TryReadTimes(keys, out var times))
        {
            return NifModelCurveResult.Blocked(NifModelCurveBlock.InvalidKeyTimes);
        }

        if (!NifRotationKeyEngineRule.TryApply(keys, out var engine))
        {
            throw new InvalidOperationException("RE-17 governs every non-empty LINEAR and CONST quaternion group.");
        }

        var values = new float[times.Length * RotationComponentCount];
        for (var key = 0; key < times.Length; key++)
        {
            var value = engine.Values[key];
            if (!float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Z) ||
                !float.IsFinite(value.W))
            {
                return NifModelCurveResult.Blocked(NifModelCurveBlock.NonFiniteValue);
            }

            if (!IsSharedUnitRotation(value))
            {
                return NifModelCurveResult.Blocked(NifModelCurveBlock.NonUnitRotation);
            }

            // RE-17 already returns System.Numerics X, Y, Z, W: the file's W, X, Y, Z permuted, never conjugated.
            var offset = key * RotationComponentCount;
            values[offset] = value.X;
            values[offset + 1] = value.Y;
            values[offset + 2] = value.Z;
            values[offset + 3] = value.W;
        }

        return NifModelCurveResult.Keyed(new NifModelCurve(
            rotation.KeyType, RotationComponentCount, times, values, interpolation, null, null));
    }

    /// <summary>Shared's own Float32 unit test for a rotation key (squared length within 1e-4 of one).</summary>
    /// <param name="value">The normalized key.</param>
    /// <returns>True when Shared's key validation accepts the key.</returns>
    private static bool IsSharedUnitRotation(Quaternion value)
    {
        return MathF.Abs(value.LengthSquared() - 1f) <= 0.0001f;
    }

    /// <summary>
    ///     Copies a LINEAR, CONST or TBC group's values key-major, each stored component repeated
    ///     <paramref name="replication" /> times.
    /// </summary>
    /// <param name="group">The float or Vector3 group.</param>
    /// <param name="times">The already validated key times.</param>
    /// <param name="width">The Shared width (stored components times replication).</param>
    /// <param name="replication">How many times each stored component is repeated.</param>
    /// <param name="interpolation">The Shared interpolation of the curve.</param>
    /// <returns>The curve, or <see cref="NifModelCurveBlock.NonFiniteValue" />.</returns>
    private static NifModelCurveResult MapPlain(
        in NifKeyGroupView group, float[] times, int width, int replication, SceneInterpolation interpolation)
    {
        var values = new float[times.Length * width];
        for (var key = 0; key < times.Length; key++)
        {
            for (var component = 0; component < width; component++)
            {
                var value = group.Value(key, component / replication);
                if (!float.IsFinite(value))
                {
                    return NifModelCurveResult.Blocked(NifModelCurveBlock.NonFiniteValue);
                }

                values[key * width + component] = value;
            }
        }

        return NifModelCurveResult.Keyed(new NifModelCurve(
            group.KeyType, width, times, values, interpolation, null, null));
    }

    /// <summary>
    ///     RE-18: each key's stored Forward is its incoming tangent and Backward its outgoing one, both normalized-segment
    ///     tangents; Shared's Hermite triple [incoming, value, outgoing] takes them exactly as stored.
    /// </summary>
    /// <param name="group">The QUADRATIC float or Vector3 group.</param>
    /// <param name="times">The already validated key times.</param>
    /// <param name="width">The Shared width (stored components times replication).</param>
    /// <param name="replication">How many times each stored component is repeated.</param>
    /// <returns>The Hermite curve, or <see cref="NifModelCurveBlock.NonFiniteValue" />.</returns>
    private static NifModelCurveResult MapHermite(in NifKeyGroupView group, float[] times, int width, int replication)
    {
        var values = new float[times.Length * 3 * width];
        for (var key = 0; key < times.Length; key++)
        {
            var incomingOffset = key * 3 * width;
            var valueOffset = incomingOffset + width;
            var outgoingOffset = valueOffset + width;
            for (var component = 0; component < width; component++)
            {
                var stored = component / replication;
                var incoming = group.Forward(key, stored);
                var value = group.Value(key, stored);
                var outgoing = group.Backward(key, stored);
                if (!float.IsFinite(incoming) || !float.IsFinite(value) || !float.IsFinite(outgoing))
                {
                    return NifModelCurveResult.Blocked(NifModelCurveBlock.NonFiniteValue);
                }

                values[incomingOffset + component] = incoming;
                values[valueOffset + component] = value;
                values[outgoingOffset + component] = outgoing;
            }
        }

        return NifModelCurveResult.Keyed(new NifModelCurve(
            group.KeyType, width, times, values, SceneInterpolation.Hermite, null, null));
    }

    /// <summary>
    ///     The TBC order rule and RE-19: the three stored floats are, in file order, tension, continuity and bias; the
    ///     boundary tangents are the engine's mirrored-neighbour tangents.
    /// </summary>
    /// <param name="group">The TBC float or Vector3 group.</param>
    /// <param name="times">The already validated key times.</param>
    /// <param name="width">The Shared width (stored components times replication).</param>
    /// <param name="replication">How many times each stored component is repeated.</param>
    /// <returns>The TBC curve, or <see cref="NifModelCurveBlock.NonFiniteValue" />.</returns>
    private static NifModelCurveResult MapTbc(in NifKeyGroupView group, float[] times, int width, int replication)
    {
        var plain = MapPlain(group, times, width, replication, SceneInterpolation.Tbc);
        if (plain.Curve is not { } curve)
        {
            return plain;
        }

        var parameters = new SceneTbcParameters[times.Length];
        for (var key = 0; key < times.Length; key++)
        {
            var tension = BitConverter.UInt32BitsToSingle(group.TensionBits(key));
            var continuity = BitConverter.UInt32BitsToSingle(group.ContinuityBits(key));
            var bias = BitConverter.UInt32BitsToSingle(group.BiasBits(key));
            if (!float.IsFinite(tension) || !float.IsFinite(continuity) || !float.IsFinite(bias))
            {
                return NifModelCurveResult.Blocked(NifModelCurveBlock.NonFiniteValue);
            }

            parameters[key] = new SceneTbcParameters(tension, continuity, bias);
        }

        if (!NifModelTbcEndpoints.TryCompute(group, replication, out var endpoints))
        {
            return NifModelCurveResult.Blocked(NifModelCurveBlock.NonFiniteValue);
        }

        return NifModelCurveResult.Keyed(curve with { TbcParameters = parameters, TbcEndpoints = endpoints });
    }

    /// <summary>Reads every key time; false when one is not finite or the times are not strictly increasing.</summary>
    /// <param name="group">A non-empty group with a known key type.</param>
    /// <param name="times">The key times, one per key.</param>
    /// <returns>True when Shared's time rule holds.</returns>
    private static bool TryReadTimes(in NifKeyGroupView group, out float[] times)
    {
        times = new float[group.Count];
        for (var key = 0; key < times.Length; key++)
        {
            var time = group.Time(key);
            if (!float.IsFinite(time) || (key > 0 && time <= times[key - 1]))
            {
                return false;
            }

            times[key] = time;
        }

        return true;
    }

    /// <summary>Rejects a group of the wrong value type for a transform channel.</summary>
    /// <param name="group">The group.</param>
    /// <param name="layout">The value type the channel stores.</param>
    private static void RequireLayout(in NifKeyGroupView group, NifKeyValueLayout layout)
    {
        if (group.Layout != layout)
        {
            throw new ArgumentException($"Expected a {layout} key group, not {group.Layout}.", nameof(group));
        }
    }
}
