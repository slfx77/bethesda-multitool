using System.Numerics;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>Exact source-to-destination proof; no scene names, count guesses or native device are used.</summary>
public sealed class ActorSpeechGeometryBindingTests
{
    [Fact]
    public void ExplicitReorderAndDuplicateFanOutRetainTheOriginalGeometryDomain()
    {
        var nif = SpeechRigFixture.HeadNif();
        var rig = Rig(nif);
        int[] map = [2, 0, 3, 1, 0];
        Vector3[] rest = [new(1, 0, 1), new(0, 0, 0), new(0, 0, 1), new(1, 0, 0), new(0, 0, 0)];
        int[] triangles = [1, 3, 0, 4, 0, 2];
        var binding = ActorSpeechGeometryBinding.Create(rig, 3, ActorSpeechPartKind.Head, nif, "synthetic::head.nif", 3,
            rest, triangles, map, TestContext.Current.CancellationToken);
        map[0] = 0;
        rest[0] = new Vector3(999);
        triangles[0] = 0;
        var frame = rig.EvaluateForSource(SpeechRigFixture.Sample(("Aah", 0.5f)), 3, TestContext.Current.CancellationToken);
        var pose = binding.GetPose(frame, TestContext.Current.CancellationToken);
        Assert.Equal(
            [new Vector3(1, 0, 1), new Vector3(0, 0, -0.25f), new Vector3(0, 0, 1), new Vector3(1, 0, -0.25f), new Vector3(0, 0, -0.25f)],
            pose);
        pose[0] = new Vector3(123);
        Assert.Equal(new Vector3(1, 0, 1), binding.GetPose(frame, TestContext.Current.CancellationToken)[0]);
        Assert.Equal(new Vector3(1, 0, 1), frame.GetPose(ActorSpeechPartKind.Head).Span[2]);
        Assert.Equal(3, binding.ShapeBlockIndex);
    }

    [Theory]
    [InlineData("source-bytes")]
    [InlineData("source-locator")]
    [InlineData("same-count-decoy-shape")]
    [InlineData("wrong-winding")]
    [InlineData("rest-coordinate")]
    [InlineData("omitted-source-vertex")]
    [InlineData("out-of-range-map")]
    [InlineData("facet-multiplicity")]
    public void SimilarNamesCountsOrCoordinatesCannotAuthorizeAnotherDestination(string scenario)
    {
        var nif = SpeechRigFixture.HeadNif();
        var rig = Rig(nif);
        var source = nif;
        var locator = "synthetic::head.nif";
        var shape = 3;
        var rest = SpeechRigFixture.HeadRest.ToArray();
        int[] map = [0, 1, 2, 3];
        int[] triangles = [0, 1, 2, 0, 2, 3];
        switch (scenario)
        {
            case "source-bytes": source = [.. nif, 0]; break;
            case "source-locator": locator = "another::head.nif"; break;
            case "same-count-decoy-shape": shape = 1; break;
            case "wrong-winding": triangles = [0, 2, 1, 0, 3, 2]; break;
            case "rest-coordinate": rest[0] = new Vector3(0, 0.5f, 0); break;
            case "omitted-source-vertex": map = [0, 1, 2, 2]; break;
            case "out-of-range-map": map = [0, 1, 2, 4]; break;
            case "facet-multiplicity": triangles = [0, 1, 2, 0, 1, 2]; break;
        }
        Assert.Throws<InvalidDataException>(() => ActorSpeechGeometryBinding.Create(rig, 3, ActorSpeechPartKind.Head,
            source, locator, shape, rest, triangles, map, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void ShapedRestPoseIsRequiredAndFramesKeepBothRigAndSourceGeneration()
    {
        var nif = SpeechRigFixture.HeadNif();
        var shape = new ActorSpeechShape([new(0, 0, 0.25f), new(0, 0, 0.25f), new(0, 0, 0.25f),
            new(0, 0, 0.25f), new(0, 0, 0.5f)], "synthetic actor V+K");
        var rig = ActorSpeechRig.Create([SpeechRigFixture.Head(nif: nif, shape: shape)],
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, TestContext.Current.CancellationToken);
        int[] map = [0, 1, 2, 3];
        int[] triangles = [0, 1, 2, 0, 2, 3];
        Assert.Throws<InvalidDataException>(() => ActorSpeechGeometryBinding.Create(rig, 5, ActorSpeechPartKind.Head,
            nif, "synthetic::head.nif", 3, SpeechRigFixture.HeadRest, triangles, map, TestContext.Current.CancellationToken));
        var binding = ActorSpeechGeometryBinding.Create(rig, 5, ActorSpeechPartKind.Head, nif, "synthetic::head.nif", 3,
            rig.Parts[0].RestPose.Span, triangles, map, TestContext.Current.CancellationToken);
        var weights = SpeechRigFixture.Sample(("BlinkLeft", 1f));
        var frame = rig.EvaluateForSource(weights, 5, TestContext.Current.CancellationToken);
        // Shaped statistical target - shaped base = -0.25z; rest v3=1.25z, so the blink ends at1.0z.
        Assert.Equal(new Vector3(0, 0, 1), binding.GetPose(frame, TestContext.Current.CancellationToken)[3]);
        Assert.Throws<InvalidOperationException>(() => binding.GetPose(rig.EvaluateForSource(weights, 4,
            TestContext.Current.CancellationToken), TestContext.Current.CancellationToken));
        Assert.Throws<InvalidOperationException>(() => binding.GetPose(rig.Evaluate(weights,
            TestContext.Current.CancellationToken), TestContext.Current.CancellationToken));
        Assert.Throws<InvalidOperationException>(() => binding.GetPose(Rig(nif).EvaluateForSource(weights, 5,
            TestContext.Current.CancellationToken), TestContext.Current.CancellationToken));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        Assert.Throws<OperationCanceledException>(() => binding.GetPose(frame, canceled.Token));
        Assert.Equal(new Vector3(0, 0, 1), binding.GetPose(frame, TestContext.Current.CancellationToken)[3]);
    }

    private static ActorSpeechRig Rig(byte[] nif) => ActorSpeechRig.Create([SpeechRigFixture.Head(nif: nif)],
        FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, TestContext.Current.CancellationToken);
}
