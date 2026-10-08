using System.Globalization;
using System.Numerics;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Reports the linear-slot nodes (<see cref="SceneNode.LocalLinearTrs" />) whose rotation the file's own
///     <see cref="NifModelAnimationReader.ControllersClipName" /> clip drives, because the document's first frame of that
///     clip departs from the stored rest where the engine's does not (RE-29 M2). The encoding is not changed.
/// </summary>
/// <remarks>
///     <para>
///         A driven rotation replaces the whole stored slot (RE-29 Q3a), so every frame of such a clip is exact except
///         for how the sampled quaternion is normalized. Shared normalizes every rotation sample exactly (RE-17 policy).
///         The engine's free-running path writes ToRotation of the interpolator's FastNormalize output without
///         normalizing it, and the exporter stored each animated bone's rest as exactly that first write: the
///         slaughterfish pelvis rest equals ToRotation of its non-unit static quaternion within 2.93e-8 (RE-29 M1, M2).
///         The engine therefore shows no step at clip start while the document does. A <c>.kf</c> binding normalizes
///         before its write (RE-29 Q3c), so it departs as the document does and is not reported.
///     </para>
///     <para>
///         Rule, per occurrence with linear-slot components: its rotation tracks in the
///         <see cref="NifModelAnimationReader.ControllersClipName" /> clip whose state is Keyed or Constant, and its Euler
///         tracks there. The departure is max |Q(normalize(q0)) - slot| over the nine linear elements in double, where q0
///         is the first stored rotation (the first key, the first B-spline control or the constant), Q its row-vector
///         rotation matrix (the System.Numerics convention <see cref="SceneTrs.ToMatrix" /> uses) and slot the stored
///         slot; an Euler track is reported without a departure. A clip that drives only translation or scale keeps the
///         stored slot exactly as the engine does (RE-29 Q4) and is not reported. The slaughterfish pelvis departs by
///         6.785e-4.
///     </para>
///     <para>
///         The report stands until a raw-amplitude rotation sample (the planned Shared slice S4) lets the free-running
///         clip reproduce the engine's unnormalized write.
///     </para>
/// </remarks>
internal static class NifModelLinearSlotDiagnostics
{
    /// <summary>Diagnostic code for a linear-slot node whose rotation the free-running clip drives.</summary>
    public const string Diagnostic = "bmt.nif.linear-slot-clip-start";

    /// <summary>Reports every linear-slot occurrence whose rotation the free-running clip drives.</summary>
    /// <param name="graph">The placed node graph (its nodes, occurrences and per-block facts).</param>
    /// <param name="clips">The document's clips in document order.</param>
    /// <param name="cancellationToken">Observed per clip and per occurrence.</param>
    /// <returns>One diagnostic per reported occurrence, bounded per code.</returns>
    public static IReadOnlyList<SceneDiagnostic> Report(NifModelNodeGraph graph, IReadOnlyList<SceneAnimation> clips,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(clips);
        var sink = new NifModelDiagnosticSink();
        var linearNodes = new List<int>();
        for (var node = 0; node < graph.Nodes.Count; node++)
        {
            if (graph.Nodes[node].LocalLinearTrs is not null)
            {
                linearNodes.Add(node);
            }
        }

        if (linearNodes.Count == 0)
        {
            return sink.ToList();
        }

        var blockByNode = new int[graph.Nodes.Count];
        Array.Fill(blockByNode, -1);
        for (var block = 0; block < graph.OccurrencesByBlock.Count; block++)
        {
            foreach (var node in graph.OccurrencesByBlock[block])
            {
                blockByNode[node] = block;
            }
        }

        foreach (var clip in clips)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!string.Equals(clip.Name, NifModelAnimationReader.ControllersClipName, StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var node in linearNodes)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var linear = graph.Nodes[node].LocalLinearTrs!.Value;
                var rotations = clip.TransformTracks.Where(track => track.NodeIndex == node &&
                    track.Property == SceneTransformProperty.Rotation &&
                    track.State != SceneAnimationChannelState.NotDriven).ToList();
                var eulers = clip.EulerRotationTracks.Count(track => track.NodeIndex == node);
                if (rotations.Count == 0 && eulers == 0)
                {
                    continue;
                }

                sink.Add(Diagnostic, Message(graph, blockByNode[node], node, linear, rotations, eulers));
            }
        }

        return sink.ToList();
    }

    /// <summary>
    ///     The largest absolute difference between the rotation matrix of the normalized first stored rotation and the
    ///     stored slot, over the nine linear elements in double.
    /// </summary>
    /// <param name="linear">The node's stored linear-slot components.</param>
    /// <param name="track">A rotation track on the node.</param>
    /// <returns>The departure, or null when the track states no first rotation or that rotation has no direction.</returns>
    internal static double? Departure(SceneLinearTrs linear, SceneTransformTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        if (FirstRotation(track) is not { } first)
        {
            return null;
        }

        double x = first.X, y = first.Y, z = first.Z, w = first.W;
        var length = Math.Sqrt(x * x + y * y + z * z + w * w);
        if (!(length > 0) || !double.IsFinite(length))
        {
            return null;
        }

        x /= length;
        y /= length;
        z /= length;
        w /= length;
        double xx = x * x, yy = y * y, zz = z * z;
        double xy = x * y, wz = w * z, xz = x * z, wy = w * y, yz = y * z, wx = w * x;
        var slot = linear.RotationSlot;
        Span<double> difference =
        [
            1.0 - 2.0 * (yy + zz) - slot.M11, 2.0 * (xy + wz) - slot.M12, 2.0 * (xz - wy) - slot.M13,
            2.0 * (xy - wz) - slot.M21, 1.0 - 2.0 * (zz + xx) - slot.M22, 2.0 * (yz + wx) - slot.M23,
            2.0 * (xz + wy) - slot.M31, 2.0 * (yz - wx) - slot.M32, 1.0 - 2.0 * (yy + xx) - slot.M33
        ];
        var departure = 0.0;
        foreach (var element in difference)
        {
            departure = Math.Max(departure, Math.Abs(element));
        }

        return departure;
    }

    /// <summary>
    ///     The first rotation a track states, in Shared's X, Y, Z, W order: a Constant track's value; for a Keyed track
    ///     the first key (the middle of the first incoming, key, outgoing triple for cubic, Hermite and Squad keys) or the
    ///     first decoded B-spline control.
    /// </summary>
    /// <param name="track">A rotation track.</param>
    /// <returns>The first rotation, or null when the track states none.</returns>
    internal static Quaternion? FirstRotation(SceneTransformTrack track)
    {
        ArgumentNullException.ThrowIfNull(track);
        switch (track.State)
        {
            case SceneAnimationChannelState.Constant when track.StaticValue is { Count: 4 } constant:
                return new Quaternion(constant[0], constant[1], constant[2], constant[3]);
            case SceneAnimationChannelState.Keyed when track.Spline is { ComponentCount: 4 } spline:
                if (spline.IsQuantized)
                {
                    var bias = spline.Bias ?? 0f;
                    var multiplier = spline.Multiplier ?? 0f;
                    var controls = spline.QuantizedControlPoints;

                    // SceneBSplineCurve's documented decode, in Float32 and in that order.
                    return new Quaternion(bias + controls[0] / 32767f * multiplier,
                        bias + controls[1] / 32767f * multiplier, bias + controls[2] / 32767f * multiplier,
                        bias + controls[3] / 32767f * multiplier);
                }

                return new Quaternion(spline.ControlPoints[0], spline.ControlPoints[1], spline.ControlPoints[2],
                    spline.ControlPoints[3]);
            case SceneAnimationChannelState.Keyed when track.Times.Count > 0:
                var offset = track.Interpolation is SceneInterpolation.CubicSpline or SceneInterpolation.Hermite or
                    SceneInterpolation.GamebryoSquad
                    ? 4
                    : 0;
                var values = track.Values;
                return values.Count >= offset + 4
                    ? new Quaternion(values[offset], values[offset + 1], values[offset + 2], values[offset + 3])
                    : null;
            default:
                return null;
        }
    }

    /// <summary>The occurrence's diagnostic: where it is, why it keeps its slot, its drivers and the departure.</summary>
    private static string Message(NifModelNodeGraph graph, int block, int node, SceneLinearTrs linear,
        List<SceneTransformTrack> rotations, int eulers)
    {
        var facts = block >= 0 && graph.FactsByBlock.TryGetValue(block, out var known) ? known : null;
        var where = facts is null
            ? string.Create(CultureInfo.InvariantCulture, $"Node {node} '{graph.Nodes[node].Name}'")
            : string.Create(CultureInfo.InvariantCulture,
                $"Block {facts.BlockIndex} ({facts.TypeName}) '{facts.Name}', node {node}");
        var error = facts is null
            ? ""
            : string.Create(CultureInfo.InvariantCulture, $" (E = {facts.Transform.OrthonormalityError:R})");
        var drivers = new List<string>();
        double? largest = null;
        foreach (var track in rotations)
        {
            drivers.Add(string.Create(CultureInfo.InvariantCulture, $"{track.State} {track.Interpolation} rotation"));
            if (Departure(linear, track) is { } departure)
            {
                largest = Math.Max(largest ?? 0.0, departure);
            }
        }

        if (eulers > 0)
        {
            drivers.Add(string.Create(CultureInfo.InvariantCulture, $"{eulers} Euler rotation track(s)"));
        }

        var measured = largest is { } value
            ? string.Create(CultureInfo.InvariantCulture,
                $"departs from the stored slot by up to {value:R} per element")
            : "has no measured departure (an Euler rotation, or no stated first rotation)";
        var driverText = string.Join(", ", drivers);
        return string.Create(CultureInfo.InvariantCulture,
            $"{where}: its stored rotation is not orthonormal{error}, so the node keeps its stored linear-slot " +
            $"components, and the '{NifModelAnimationReader.ControllersClipName}' clip drives its rotation " +
            $"({driverText}), replacing the slot. The document's first frame of that clip, the normalized first " +
            $"rotation, {measured}. The engine's free-running path writes the unnormalized interpolator value, " +
            $"which the stored rest equals, so it starts at rest; a .kf binding normalizes and departs as the " +
            $"document does (RE-29 M1, M2, Q3c).");
    }
}
