using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.RealAsset;

/// <summary>
///     Thirty-three common controls, four quaternion and five linear-slot controls on slaughterfish, and six reused
///     native/TRS controls.
/// </summary>
internal static class Cut2NifK1KeyedControls
{
    private const string SlaughterfishSha256 = "acbbcfdedbe2771975e554e0acef51e40a4d399b26a6ef62d30621106f7b9fc7";

    public static void AssertAll(ModelReadResult result, JsonObject expected)
    {
        var clip = Assert.Single(result.Document.Animations);
        var tracks = clip.TransformTracks.ToArray();
        var eulers = clip.EulerRotationTracks.ToArray();
        var original = tracks[0];
        var staticIndex = Array.FindIndex(tracks, static t => t.StaticValue is not null);
        var undriven = Array.FindIndex(tracks, static t => t.State == SceneAnimationChannelState.NotDriven);
        Assert.True(staticIndex >= 0 && undriven >= 0 && eulers.Length >= 2);

        // 1-8: membership, identities, exact static state, track/clip clocks and missing provenance.
        Reject(Changed(clip, tracks: tracks.Skip(1)), expected, "track membership");
        var changed = tracks.ToArray();
        var other = Array.FindIndex(tracks, t => t.Property == original.Property && t.NodeIndex != original.NodeIndex);
        Assert.True(other >= 0);
        (changed[0], changed[other]) = (changed[other], changed[0]);
        Reject(Changed(clip, tracks: changed), expected, "source target/component identity");
        changed = tracks.ToArray();
        changed[0] = Copy(original, node: (original.NodeIndex + 1) % result.Document.Nodes.Count);
        Reject(Changed(clip, tracks: changed), expected, "source target/component identity");
        changed = tracks.ToArray();
        var values = tracks[staticIndex].StaticValue!.ToArray();
        values[0] = float.BitIncrement(values[0]);
        changed[staticIndex] = Copy(tracks[staticIndex], staticValue: values);
        Reject(Changed(clip, tracks: changed), expected, "source static bits");
        changed = tracks.ToArray();
        changed[undriven] = Copy(tracks[undriven], state: SceneAnimationChannelState.Constant,
            staticValue: tracks[undriven].Property == SceneTransformProperty.Rotation ? [0, 0, 0, 1] : [1, 1, 1]);
        Reject(Changed(clip, tracks: changed), expected, "source state/interpolation");
        changed = tracks.ToArray();
        var clock = original.Clock!;
        changed[0] = Copy(original, clock: PhaseChanged(clock));
        Reject(Changed(clip, tracks: changed), expected, "exact source clock");
        Reject(Changed(clip, clipClock: clock), expected, "clip source kind");
        Reject(Changed(clip, extras: "{}"), expected, "source provenance membership");

        EulerControls(clip, expected);
        ProvenanceControls(clip, expected);
        CoverageControls(result.Coverage, expected);
        SourceControls(expected);
        if (expected["sha256"]!.GetValue<string>() == SlaughterfishSha256)
        {
            QuaternionControls(clip, expected);
            LinearSlotControls(result.Document, expected);
        }

        Cut2NifK1RetainedControls.AssertNativeAndComponents(result.Document, expected);
    }

    private static void EulerControls(SceneAnimation clip, JsonObject expected)
    {
        var eulers = clip.EulerRotationTracks.ToArray();
        var source = eulers[0];
        Assert.Equal(SceneInterpolation.Hermite, source.X.Interpolation);
        Assert.NotEqual(source.X.Values.Select(BitConverter.SingleToUInt32Bits),
            source.Y.Values.Select(BitConverter.SingleToUInt32Bits));
        // 9-17: missing/swapped tracks; swapped axes; value, time and tangent errors; clock, order and interpolation.
        Reject(Changed(clip, eulers: eulers.Skip(1)), expected, "track membership");
        var changed = eulers.ToArray();
        (changed[0], changed[1]) = (changed[1], changed[0]);
        Reject(Changed(clip, eulers: changed), expected, "source Euler target/order/policy");
        changed = eulers.ToArray();
        changed[0] = EulerCopy(source, x: source.Y, y: source.X);
        Reject(Changed(clip, eulers: changed), expected, "source key values/tangents");
        changed = eulers.ToArray();
        var values = source.X.Values.ToArray();
        values[1] = float.BitIncrement(values[1]);
        changed[0] = EulerCopy(source, x: CurveCopy(source.X, values: values));
        Reject(Changed(clip, eulers: changed), expected, "source key values/tangents");
        changed = eulers.ToArray();
        var times = source.X.Times.ToArray();
        times[^1] = float.BitIncrement(times[^1]);
        changed[0] = EulerCopy(source, x: CurveCopy(source.X, times: times));
        Reject(Changed(clip, eulers: changed), expected, "source key times");
        changed = eulers.ToArray();
        values = source.X.Values.ToArray();
        values[0] = float.BitIncrement(values[0]);
        changed[0] = EulerCopy(source, x: CurveCopy(source.X, values: values));
        Reject(Changed(clip, eulers: changed), expected, "source key values/tangents");
        changed = eulers.ToArray();
        changed[0] = EulerCopy(source, clock: PhaseChanged(source.Clock!));
        Reject(Changed(clip, eulers: changed), expected, "exact source clock");
        changed = eulers.ToArray();
        changed[0] = EulerCopy(source, order: (SceneEulerOrder)1);
        Reject(Changed(clip, eulers: changed), expected, "source Euler target/order/policy");
        changed = eulers.ToArray();
        changed[0] = EulerCopy(source, x: new SceneCurve(1, source.X.Times,
            source.X.Values.Where(static (_, i) => i % 3 == 1), SceneInterpolation.Linear,
            source.X.State, source.X.StaticValue));
        Reject(Changed(clip, eulers: changed), expected, "source state/interpolation");
    }

    private static void ProvenanceControls(SceneAnimation clip, JsonObject expected)
    {
        // 18-21: identities and values in output reports are checked, never used to derive expectations.
        var extras = JsonNode.Parse(clip.ExtrasJson!)!.AsObject();
        var map = extras["bmt.nif.animation.clip"]!["tracks"]!.AsArray();
        var first = map[0]!["controller"]!.GetValue<int>();
        var other = map.First(row => row!["controller"]!.GetValue<int>() != first)!;
        map[0]!["controller"] = other["controller"]!.GetValue<int>();
        other["controller"] = first;
        Reject(Changed(clip, extras: extras.ToJsonString()), expected, "source provenance identity");
        extras = JsonNode.Parse(clip.ExtrasJson!)!.AsObject();
        extras["bmt.nif.animation.clip"]!["eulerTracks"]![0]!["axisKeyTypes"]![0] = 1U;
        Reject(Changed(clip, extras: extras.ToJsonString()), expected, "source provenance identity/key types");
        extras = JsonNode.Parse(clip.ExtrasJson!)!.AsObject();
        var controller = extras["bmt.nif.animation.clip"]!["controllers"]![0]!;
        controller["stopTimeBits"] = controller["stopTimeBits"]!.GetValue<uint>() ^ 1U;
        Reject(Changed(clip, extras: extras.ToJsonString()), expected, "source provenance values");
        extras = JsonNode.Parse(clip.ExtrasJson!)!.AsObject();
        map = extras["bmt.nif.animation.clip"]!["eulerTracks"]!.AsArray();
        var a = map[0]!.DeepClone();
        var b = map[1]!.DeepClone();
        map[0] = b;
        map[1] = a;
        Reject(Changed(clip, extras: extras.ToJsonString()), expected, "source provenance identity/key types");
    }

    private static void CoverageControls(ModelSourceCoverage coverage, JsonObject expected)
    {
        // 22-24: equal aggregate counts cannot hide a wrong block classification or reason.
        var derived = Cut2NifK1KeyedComparisons.Derive(expected);
        var identity = "block:" + derived.Bindings.First(static b => b.Data >= 0).Data.ToString(CultureInfo.InvariantCulture);
        var typed = coverage.Classifications.Single(row => row.ElementIdentity == identity);
        var native = coverage.Classifications.First(static row => row.Reason == "Havok (later-cut 2)");
        ModelSourceCoverage Change(IEnumerable<ModelSourceClassification> rows) =>
            new(coverage.Source, coverage.CensusEvidence, coverage.Elements, rows);
        var swapped = Change(coverage.Classifications.Select(row => row == typed
            ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.NativeOnly, native.Reason)
            : row == native ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.Typed) : row));
        Assert.Equal(coverage.TypedCount, swapped.TypedCount);
        Assert.Equal(2, Cut2NifK1KeyedComparisons.Classifications(swapped, expected).Count);
        var wrong = Change(coverage.Classifications.Select(row => row == native
            ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.NativeOnly, "other extra data") : row));
        Assert.Single(Cut2NifK1KeyedComparisons.Classifications(wrong, expected));
        var dropped = Change(coverage.Classifications.Select(row => row == typed
            ? new ModelSourceClassification(row.ElementIdentity, ModelSourceCoverageKind.Dropped, "control") : row));
        Assert.Single(Cut2NifK1KeyedComparisons.Classifications(dropped, expected));
    }

    private static void SourceControls(JsonObject expected)
    {
        // 25-33: refuse source changes outside the measured domain rather than treating native bytes as typed proof.
        var first = Cut2NifK1KeyedComparisons.Derive(expected).Bindings[0];
        var controller = first.Controller.ToString(CultureInfo.InvariantCulture);
        var interpolator = first.Interpolator.ToString(CultureInfo.InvariantCulture);
        foreach (var (field, value) in new[]
                 { ("flags", 4U), ("frequencyBits", 0x7FC00000U), ("startTimeBits", 0x7F7FFFFFU), ("stopTimeBits", 0xFF7FFFFFU) })
        {
            var altered = expected.DeepClone().AsObject();
            altered["sourceFields"]![controller]!["fields"]![field] = field == "flags"
                ? JsonValue.Create((int)value) : JsonValue.Create(value);
            Assert.Throws<InvalidDataException>(() => Cut2NifK1KeyedComparisons.Derive(altered));
        }
        var changed = expected.DeepClone().AsObject();
        changed["sourceFields"]![controller]!["fields"]!["target"] = -1;
        Assert.Throws<InvalidDataException>(() => Cut2NifK1KeyedComparisons.Derive(changed));
        changed = expected.DeepClone().AsObject();
        changed["sourceFields"]![interpolator]!["fields"]!["data"] = 999999;
        Assert.Throws<InvalidDataException>(() => Cut2NifK1KeyedComparisons.Derive(changed));
        changed = expected.DeepClone().AsObject();
        changed["sourceFields"]![interpolator]!["fields"]!["transform"]!["rotationBits"] =
            new JsonArray(0xFF7FFFFFU, 0U, 0U, 0U);
        Assert.Throws<InvalidDataException>(() => Cut2NifK1KeyedComparisons.Derive(changed));
        changed = expected.DeepClone().AsObject();
        changed["sourceFields"]![interpolator]!["fields"]!["transform"]!["rotationBits"] = new JsonArray(0U, 0U, 0U, 0U);
        Assert.Throws<InvalidDataException>(() => Cut2NifK1KeyedComparisons.Derive(changed));
        changed = expected.DeepClone().AsObject();
        foreach (var (_, source) in changed["sourceFields"]!.AsObject())
            if (source!["fields"]!["type"]!.GetValue<string>() == "NiNode") source["fields"]!["controller"] = -1;
        Assert.Throws<InvalidDataException>(() => Cut2NifK1KeyedComparisons.Derive(changed));
    }

    private static void QuaternionControls(SceneAnimation clip, JsonObject expected)
    {
        var tracks = clip.TransformTracks.ToArray();
        var linear = Array.FindIndex(tracks, static t => t.Interpolation == SceneInterpolation.GamebryoCounterWarpedNlerp);
        var squad = Array.FindIndex(tracks, static t => t.Interpolation == SceneInterpolation.GamebryoSquad);
        Assert.True(linear >= 0 && squad >= 0);
        // Four additional observations: WXYZ permutation, linear-policy substitution, one-ULP Squad inner, platform policy.
        var values = tracks[linear].Values.ToArray();
        (values[0], values[3]) = (values[3], values[0]);
        Assert.NotEqual(BitConverter.SingleToUInt32Bits(tracks[linear].Values[0]), BitConverter.SingleToUInt32Bits(values[0]));
        var changed = tracks.ToArray();
        changed[linear] = Copy(tracks[linear], values: values);
        Reject(Changed(clip, tracks: changed), expected, "source key values/tangents");
        changed = tracks.ToArray();
        changed[linear] = Copy(tracks[linear], interpolation: SceneInterpolation.Linear);
        Reject(Changed(clip, tracks: changed), expected, "source state/interpolation");
        changed = tracks.ToArray();
        values = tracks[squad].Values.ToArray();
        values[0] = float.BitIncrement(values[0]);
        changed[squad] = Copy(tracks[squad], values: values);
        Reject(Changed(clip, tracks: changed), expected, "source key values/tangents");
        changed = tracks.ToArray();
        changed[squad] = Copy(tracks[squad], policy: SceneGamebryoSquadPolicy.Xbox360Estimate);
        Reject(Changed(clip, tracks: changed), expected, "source policy or invented curve");
    }

    /// <summary>
    ///     The pelvis keeps its stored slot as explicit channel bases (exact-rest B1, RE-29): (a) demoted to matrix-only
    ///     with an equal LocalTransform the clip is refused with Shared's unchanged message; (b) a polar TRS pelvis (the
    ///     reader-side approximation the owner ruled out, O2) and (c) a transposed slot are reported by the skeleton
    ///     comparer; (d) rest evaluates to the stored words bit for bit; (e) the free-running clip's first frame keeps
    ///     the stored translation and departs from the stored slot by the normalized first rotation's 6.785e-4, the
    ///     documented Shared policy (RE-17) the reader reports.
    /// </summary>
    private static void LinearSlotControls(ModelDocument document, JsonObject expected)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var nodes = document.Nodes.ToArray();
        var pelvis = Array.FindIndex(nodes, static node => node.LocalLinearTrs is not null);
        Assert.True(pelvis >= 0, "The slaughterfish pelvis carries no linear-slot components.");
        Assert.Single(nodes, static node => node.LocalLinearTrs is not null);
        var original = nodes[pelvis];
        var linear = original.LocalLinearTrs!.Value;
        ModelDocument WithPelvis(SceneNode replacement)
        {
            var changed = nodes.ToArray();
            changed[pelvis] = replacement;
            return new ModelDocument("nif", "linear-slot control", document.Scenes, changed, [],
                animations: document.Animations);
        }

        // (a) Admission follows the declaration, not the matrix value.
        var demoted = WithPelvis(new SceneNode(original.Name, original.LocalTransform, original.Children));
        var refusal = Assert.Throws<InvalidDataException>(() => SceneValidation.ValidateStructure(demoted));
        Assert.Equal(
            "Transform channels require explicit authored base components; matrix decomposition is not implicit.",
            refusal.Message);
        SceneValidation.ValidateStructure(WithPelvis(original));

        // (b) and (c): the component oracle sees what an equal or nearly equal composite hides.
        var polar = WithPelvis(new SceneNode(original.Name, SceneLinearRestFidelity.WrittenComponents(linear),
            original.Children));
        Assert.Contains(Cut2NifK3SkeletonComparisons.Compare(polar, expected),
            static difference => difference.Contains(": TRS representation", StringComparison.Ordinal));
        var transposed = WithPelvis(new SceneNode(original.Name,
            new SceneLinearTrs(linear.Translation, Matrix4x4.Transpose(linear.RotationSlot), linear.Scale),
            original.Children));
        Assert.Contains(Cut2NifK3SkeletonComparisons.Compare(transposed, expected),
            static difference => difference.Contains(": linear-slot rotation slot[", StringComparison.Ordinal));

        // (d) Rest is the stored words: the scale is 1, so every linear element is a stored word bit for bit.
        var carried = new ModelDocument("nif", "linear-slot rest", document.Scenes,
            document.Nodes.Select(Cut1bAnimationStage.Carry).ToArray(), [], animations: document.Animations);
        var evaluator = new ScenePoseEvaluator(carried, cancellationToken);
        var pose = evaluator.CreateWorkspace(0, cancellationToken);
        evaluator.EvaluateRest(pose, cancellationToken);
        var rest = pose.LocalMatrices.Span[pelvis];
        var block = expected["nodeGraph"]!.AsObject()
            .Single(pair => pair.Value!["name"]!.GetValue<string>() == original.Name).Value!.AsObject();
        Assert.Equal(1.0, block["scale"]!.GetValue<double>());
        var rotation = block["rotation"]!.AsArray().Select(static value => (float)value!.GetValue<double>()).ToArray();
        var translation = block["translation"]!.AsArray().Select(static value => (float)value!.GetValue<double>())
            .ToArray();
        float[] restLinear = [rest.M11, rest.M12, rest.M13, rest.M21, rest.M22, rest.M23, rest.M31, rest.M32, rest.M33];
        for (var r = 0; r < 3; r++)
        {
            for (var c = 0; c < 3; c++)
            {
                Assert.Equal(BitConverter.SingleToUInt32Bits(rotation[3 * c + r]),
                    BitConverter.SingleToUInt32Bits(restLinear[r * 3 + c]));
            }
        }

        // (e) The first frame of the free-running clip: the stored translation, the slot replaced by the normalized
        // first rotation, 6.785e-4 from the stored rest (the engine's free-running path starts at rest; RE-29 M2).
        var clip = Array.FindIndex(carried.Animations.ToArray(),
            static candidate => candidate.Name == NifModelAnimationReader.ControllersClipName);
        Assert.True(clip >= 0);
        evaluator.EvaluateClip(pose, clip, 0f, cancellationToken);
        var first = pose.LocalMatrices.Span[pelvis];
        Assert.Equal(translation.Select(BitConverter.SingleToUInt32Bits),
            new[] { first.M41, first.M42, first.M43 }.Select(BitConverter.SingleToUInt32Bits));
        float[] firstLinear =
            [first.M11, first.M12, first.M13, first.M21, first.M22, first.M23, first.M31, first.M32, first.M33];
        var departure = 0.0;
        for (var r = 0; r < 3; r++)
        {
            for (var c = 0; c < 3; c++)
            {
                departure = Math.Max(departure, Math.Abs((double)firstLinear[r * 3 + c] - rotation[3 * c + r]));
            }
        }

        Assert.InRange(departure, 6.785e-4 - 2e-6, 6.785e-4 + 2e-6);
    }

    private static void Reject(SceneAnimation changed, JsonObject expected, string category) =>
        Assert.Contains(Cut2NifK1KeyedComparisons.Animation([changed], expected),
            difference => difference.Contains(category, StringComparison.Ordinal));

    private static SceneAnimation Changed(SceneAnimation source, IEnumerable<SceneTransformTrack>? tracks = null,
        IEnumerable<SceneEulerRotationTrack>? eulers = null, string? extras = null, SceneAnimationClock? clipClock = null) =>
        new(source.Name, [], extras ?? source.ExtrasJson, tracks ?? source.TransformTracks, clock: clipClock,
            timing: source.Timing, eulerRotationTracks: eulers ?? source.EulerRotationTracks);

    private static SceneAnimationClock PhaseChanged(SceneAnimationClock clock) =>
        new(clock.Frequency, 1, clock.StartSeconds, clock.StopSeconds, clock.Cycle);

    private static SceneTransformTrack Copy(SceneTransformTrack source, int? node = null, float[]? values = null,
        float[]? staticValue = null, SceneAnimationChannelState? state = null, SceneAnimationClock? clock = null,
        SceneInterpolation? interpolation = null, SceneGamebryoSquadPolicy? policy = null) =>
        new(node ?? source.NodeIndex, source.Property, source.Times, values ?? source.Values,
            interpolation ?? source.Interpolation, clock ?? source.Clock, state ?? source.State,
            staticValue ?? source.StaticValue, source.Spline, source.TbcParameters, source.TbcEndpoints,
            source.SourcePolicy, policy ?? source.GamebryoSquadPolicy, source.GrannyCurve);

    private static SceneEulerRotationTrack EulerCopy(SceneEulerRotationTrack source, SceneCurve? x = null,
        SceneCurve? y = null, SceneEulerOrder? order = null, SceneAnimationClock? clock = null) =>
        new(source.NodeIndex, order ?? source.Order, x ?? source.X, y ?? source.Y, source.Z,
            clock ?? source.Clock, source.SourcePolicy);

    private static SceneCurve CurveCopy(SceneCurve source, float[]? times = null, float[]? values = null) =>
        new(source.ComponentCount, times ?? source.Times, values ?? source.Values, source.Interpolation, source.State,
            source.StaticValue, source.Spline, source.TbcParameters, source.TbcEndpoints);
}
