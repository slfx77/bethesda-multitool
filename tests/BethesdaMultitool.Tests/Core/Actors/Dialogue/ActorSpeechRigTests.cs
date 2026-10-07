using System.Numerics;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>
///     The per-part speech rig over the synthetic two-part actor (<see cref="SpeechRigFixture" />): geometry proof,
///     channel resolution, evaluation, head transforms, shapes and the explicit failures.
/// </summary>
public sealed class ActorSpeechRigTests
{
    /// <summary>
    ///     The head binds to the face block, not the decoy that precedes it with the same vertex count; its channel rows
    ///     follow the policy (Eee through the raw Ee, LookLeft mapped though empty), the head transforms are unsupported,
    ///     and the expression morph is listed as undriven. Wrong readings rejected: first-block-by-count selection would
    ///     bind block 2; routing head transforms through the policy would report them Missing.
    /// </summary>
    [Fact]
    public void BindsTheUniqueTopologyMatchAndReportsEveryChannel()
    {
        var rig = ActorSpeechRig.Create([SpeechRigFixture.Head()], FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility,
            TestContext.Current.CancellationToken);

        var head = Assert.Single(rig.Parts);
        Assert.Equal(ActorSpeechPartStatus.Bound, head.Status);
        Assert.Equal(SpeechRigFixture.HeadFaceBlock, head.GeometryBlockIndex);
        Assert.Equal([SpeechRigFixture.HeadDecoyBlock, SpeechRigFixture.HeadFaceBlock], head.TriedBlocks);
        Assert.Equal([SpeechRigFixture.HeadFaceBlock], head.MatchingBlocks);
        Assert.Equal(33, head.Channels.Count);
        Assert.Equal(new TriMorphReference(TriMorphKind.Differential, 0), Mapped(head, "Aah").Morph);
        var eee = Mapped(head, "Eee");
        Assert.True(eee.UsedEeCompatibility);
        Assert.Equal(new TriMorphReference(TriMorphKind.Differential, 1), eee.Morph);
        Assert.Equal(new TriMorphReference(TriMorphKind.Differential, 2), Mapped(head, "BrowUpLeft").Morph);
        Assert.Equal(new TriMorphReference(TriMorphKind.Statistical, 0), Mapped(head, "BlinkLeft").Morph);
        Assert.Equal(new TriMorphReference(TriMorphKind.Statistical, 1), Mapped(head, "LookLeft").Morph);
        Assert.Equal(ActorSpeechChannelStatus.Missing, Row(head, "BMP").Status);
        foreach (var transform in new[] { "HeadPitch", "HeadRoll", "HeadYaw" })
        {
            Assert.Equal(ActorSpeechChannelStatus.HeadTransformUnsupported, Row(head, transform).Status);
            Assert.Empty(rig.GetCarriers(Row(head, transform).ChannelIndex));
        }

        Assert.Equal(["differential:Anger"], head.UndrivenMorphs);
        Assert.Null(head.ShapeProvenance);
        Assert.Equal(SpeechRigFixture.HeadRest, head.RestPose.ToArray());
    }

    /// <summary>
    ///     One sample drives both parts from their own rest poses. Every expected coordinate is worked by hand from the
    ///     fixture's deltas: Aah 0.5 lowers vertices 0 and 1 by 0.25; Eee 1 (the raw Ee) widens 1 and 2 by 0.25;
    ///     BlinkLeft 0.25 lowers vertex 3 by 0.125; LookLeft 1 moves the eye by -0.25 in x and nothing on the head, whose
    ///     LookLeft is empty. HeadYaw 0.7 is carried and not applied. Wrong reading rejected: a TRI-based rest pose would
    ///     put every head y at 0.5.
    /// </summary>
    [Fact]
    public void EvaluatesWeightsOnEachPartsBoundRestPose()
    {
        var rig = ActorSpeechRig.Create([SpeechRigFixture.Head(), SpeechRigFixture.EyeLeft()],
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, TestContext.Current.CancellationToken);
        var sample = SpeechRigFixture.Sample(("Aah", 0.5f), ("Eee", 1f), ("BlinkLeft", 0.25f), ("LookLeft", 1f),
            ("HeadYaw", 0.7f));

        var frame = rig.Evaluate(sample, TestContext.Current.CancellationToken);

        Assert.Equal(
            [new Vector3(0, 0, -0.25f), new Vector3(1.25f, 0, -0.25f), new Vector3(1.25f, 0, 1), new Vector3(0, 0, 0.875f)],
            frame.GetPose(ActorSpeechPartKind.Head).ToArray());
        Assert.Equal(
            [new Vector3(0, 0.25f, 0.25f), new Vector3(0.5f, 0.25f, 0.25f), new Vector3(0.25f, 0.25f, 0.75f)],
            frame.GetPose(ActorSpeechPartKind.EyeLeft).ToArray());
        Assert.Equal(new[] { 0f, 0f, 0.7f }, frame.HeadTransformWeights.ToArray());
        Assert.Empty(frame.UnappliedChannels);
        Assert.Equal(sample, frame.Weights.ToArray());
        Assert.Equal([ActorSpeechPartKind.Head, ActorSpeechPartKind.EyeLeft],
            rig.GetCarriers(Row(rig.Parts[0], "LookLeft").ChannelIndex));
    }

    /// <summary>
    ///     Head transforms never move geometry: a sample of only HeadPitch, HeadRoll and HeadYaw leaves both parts at rest,
    ///     bit for bit, while the frame still reports the three weights.
    /// </summary>
    [Fact]
    public void HeadTransformWeightsAreCarriedButNeverApplied()
    {
        var rig = ActorSpeechRig.Create([SpeechRigFixture.Head(), SpeechRigFixture.EyeLeft()],
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, TestContext.Current.CancellationToken);

        var frame = rig.Evaluate(SpeechRigFixture.Sample(("HeadPitch", 1f), ("HeadRoll", -1f), ("HeadYaw", 0.5f)),
            TestContext.Current.CancellationToken);

        Assert.Equal(SpeechRigFixture.HeadRest, frame.GetPose(ActorSpeechPartKind.Head).ToArray());
        Assert.Equal(SpeechRigFixture.EyeRest, frame.GetPose(ActorSpeechPartKind.EyeLeft).ToArray());
        Assert.Equal(new[] { 1f, -1f, 0.5f }, frame.HeadTransformWeights.ToArray());
        Assert.Empty(frame.UnappliedChannels);
    }

    /// <summary>
    ///     A weighted channel that no bound part carries is reported, not dropped: BMP has no morph on either part.
    ///     Under the exact-source policy Eee has no carrier either, so its weight is unapplied and the head stays at rest;
    ///     control: the repair policy applies the same weight.
    /// </summary>
    [Fact]
    public void UncarriedWeightsAreReportedAndThePolicyIsExplicit()
    {
        var exact = ActorSpeechRig.Create([SpeechRigFixture.Head()], FaceGenMorphNamePolicy.ExactSource,
            TestContext.Current.CancellationToken);
        var repaired = ActorSpeechRig.Create([SpeechRigFixture.Head()],
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, TestContext.Current.CancellationToken);
        var sample = SpeechRigFixture.Sample(("BMP", 1f), ("Eee", 1f));

        var exactFrame = exact.Evaluate(sample, TestContext.Current.CancellationToken);
        var repairedFrame = repaired.Evaluate(sample, TestContext.Current.CancellationToken);

        Assert.Equal([2, 5], exactFrame.UnappliedChannels);
        Assert.Equal(SpeechRigFixture.HeadRest, exactFrame.GetPose(ActorSpeechPartKind.Head).ToArray());
        Assert.Equal([2], repairedFrame.UnappliedChannels);
        Assert.Equal(new Vector3(1.25f, 0, 0), repairedFrame.GetPose(ActorSpeechPartKind.Head).Span[1]);
        Assert.Contains("differential:Ee", exact.Parts[0].UndrivenMorphs);
    }

    /// <summary>
    ///     Duplicate labels are ambiguous and never applied (two differentials spelled Aah and aah under the engine's
    ///     case-insensitive comparison); a canonical Eee beside the raw Ee wins and the Ee is reported as a conflict.
    /// </summary>
    [Fact]
    public void AmbiguousLabelsAreNotAppliedAndCanonicalEeeWins()
    {
        var rig = ActorSpeechRig.Create([SpeechRigFixture.Head(tri: SpeechRigFixture.HeadTri(duplicateAah: true,
                canonicalEee: true))],
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, TestContext.Current.CancellationToken);
        var head = rig.Parts[0];

        var frame = rig.Evaluate(SpeechRigFixture.Sample(("Aah", 1f), ("Eee", 1f)), TestContext.Current.CancellationToken);

        Assert.Equal(ActorSpeechChannelStatus.Ambiguous, Row(head, "Aah").Status);
        Assert.Equal(2, Row(head, "Aah").Candidates.Count);
        var eee = Mapped(head, "Eee");
        Assert.False(eee.UsedEeCompatibility);
        Assert.Equal(new TriMorphReference(TriMorphKind.Differential, 5), eee.Morph);
        Assert.Equal([new TriMorphReference(TriMorphKind.Differential, 1)], eee.Conflicts);
        Assert.Equal([0], frame.UnappliedChannels);
        Assert.Equal(
            [new Vector3(0, 0, 0.25f), new Vector3(1, 0, 0), new Vector3(1, 0, 1), new Vector3(0, 0, 1)],
            frame.GetPose(ActorSpeechPartKind.Head).ToArray());
    }

    /// <summary>
    ///     Two blocks with the TRI's topology are ambiguous and the part is not bound. An explicit block is honored and
    ///     checked without fallback: the decoy block is rejected, the face block binds, a block past the end is no match.
    ///     A TRI with a fifth vertex matches no block.
    /// </summary>
    [Fact]
    public void GeometryIsProvenNeverGuessed()
    {
        var policy = FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility;
        var token = TestContext.Current.CancellationToken;

        var ambiguous = ActorSpeechRig.Create([SpeechRigFixture.Head(nif: SpeechRigFixture.HeadNif(decoyMatches: true))],
            policy, token).Parts[0];
        var explicitDecoy = ActorSpeechRig.Create([SpeechRigFixture.Head(block: SpeechRigFixture.HeadDecoyBlock)], policy,
            token).Parts[0];
        var explicitFace = ActorSpeechRig.Create([SpeechRigFixture.Head(block: SpeechRigFixture.HeadFaceBlock)], policy,
            token).Parts[0];
        var pastTheEnd = ActorSpeechRig.Create([SpeechRigFixture.Head(block: 99)], policy, token).Parts[0];
        var extraVertex = ActorSpeechRig.Create([SpeechRigFixture.Head(tri: SpeechRigFixture.HeadTri(extraVertices: 1))],
            policy, token).Parts[0];

        Assert.Equal(ActorSpeechPartStatus.AmbiguousGeometry, ambiguous.Status);
        Assert.Equal([SpeechRigFixture.HeadDecoyBlock, SpeechRigFixture.HeadFaceBlock], ambiguous.MatchingBlocks);
        Assert.Null(ambiguous.GeometryBlockIndex);
        Assert.Equal(ActorSpeechPartStatus.NoGeometryMatch, explicitDecoy.Status);
        Assert.Equal([SpeechRigFixture.HeadDecoyBlock], explicitDecoy.TriedBlocks);
        Assert.Equal(ActorSpeechPartStatus.Bound, explicitFace.Status);
        Assert.Equal(SpeechRigFixture.HeadFaceBlock, explicitFace.GeometryBlockIndex);
        Assert.Equal(ActorSpeechPartStatus.NoGeometryMatch, pastTheEnd.Status);
        Assert.Equal(ActorSpeechPartStatus.NoGeometryMatch, extraVertex.Status);
        Assert.Equal(33, extraVertex.Channels.Count);
        var frame = ActorSpeechRig.Create([SpeechRigFixture.Head(nif: SpeechRigFixture.HeadNif(decoyMatches: true))],
            policy, token).Evaluate(SpeechRigFixture.Sample(("Aah", 1f)), token);
        Assert.Empty(frame.PosedParts);
        Assert.Equal([0], frame.UnappliedChannels);
    }

    /// <summary>
    ///     An actor shape displaces the rest pose by its base rows and the statistical domain by all of its rows: with
    ///     +0.25 z on every base vertex and +0.5 z on the BlinkLeft target, the blink delta becomes -0.25 instead of the
    ///     unshaped -0.5, so a full blink leaves vertex 3 at z = 1.0. Wrong readings rejected: shaping only the rest gives
    ///     0.75, shaping nothing gives 0.5 (the unshaped control). A shape of the wrong length is reported and the part is
    ///     not bound.
    /// </summary>
    [Fact]
    public void ActorShapeShapesTheRestAndTheStatisticalDomain()
    {
        var token = TestContext.Current.CancellationToken;
        Vector3[] displacements =
            [new(0, 0, 0.25f), new(0, 0, 0.25f), new(0, 0, 0.25f), new(0, 0, 0.25f), new(0, 0, 0.5f)];
        var shaped = ActorSpeechRig.Create(
            [SpeechRigFixture.Head(shape: new ActorSpeechShape(displacements, "synthetic shape"))],
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, token);
        var unshaped = ActorSpeechRig.Create([SpeechRigFixture.Head()],
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, token);
        var mismatched = ActorSpeechRig.Create(
            [SpeechRigFixture.Head(shape: new ActorSpeechShape(displacements[..4], "short shape"))],
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, token);
        var blink = SpeechRigFixture.Sample(("BlinkLeft", 1f));

        Assert.Equal(new Vector3(0, 0, 1.25f), shaped.Parts[0].RestPose.Span[3]);
        Assert.Equal(new Vector3(0, 0, 1f), shaped.Evaluate(blink, token).GetPose(ActorSpeechPartKind.Head).Span[3]);
        Assert.Equal(new Vector3(0, 0, 0.5f), unshaped.Evaluate(blink, token).GetPose(ActorSpeechPartKind.Head).Span[3]);
        Assert.Equal("synthetic shape", shaped.Parts[0].ShapeProvenance);
        Assert.Equal(ActorSpeechPartStatus.ShapeMismatch, mismatched.Parts[0].Status);
        Assert.Throws<ArgumentException>(() => new ActorSpeechShape([new Vector3(float.NaN)], "bad"));
    }

    /// <summary>Unreadable sources are kept with their reasons; invalid calls fail before any pose is produced.</summary>
    [Fact]
    public void UnreadableSourcesAndInvalidCallsAreExplicit()
    {
        var token = TestContext.Current.CancellationToken;
        var policy = FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility;
        var badTri = ActorSpeechRig.Create([SpeechRigFixture.Head(tri: [1, 2, 3])], policy, token).Parts[0];
        var badNif = ActorSpeechRig.Create([SpeechRigFixture.Head(nif: new byte[64])], policy, token).Parts[0];
        var rig = ActorSpeechRig.Create([SpeechRigFixture.Head()], policy, token);
        var nan = SpeechRigFixture.Sample(("HeadYaw", float.NaN));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        Assert.Equal(ActorSpeechPartStatus.Unreadable, badTri.Status);
        Assert.Empty(badTri.Channels);
        Assert.Equal(ActorSpeechPartStatus.Unreadable, badNif.Status);
        Assert.Equal(33, badNif.Channels.Count);
        Assert.Throws<ArgumentException>(() => rig.Evaluate(new float[32], token));
        Assert.Throws<ArgumentException>(() => rig.Evaluate(nan, token));
        Assert.Throws<OperationCanceledException>(() => rig.Evaluate(new float[33], cancellation.Token));
        Assert.Throws<ArgumentException>(() => ActorSpeechRig.Create([SpeechRigFixture.Head(), SpeechRigFixture.Head()],
            policy, token));
        Assert.Throws<ArgumentOutOfRangeException>(() => rig.GetCarriers(33));
    }

    /// <summary>Returns a part's row for a LIP track name.</summary>
    private static ActorSpeechChannelBinding Row(ActorSpeechPart part, string track) =>
        part.Channels.Single(row => row.ChannelName == track);

    /// <summary>Returns a part's row and requires it to be mapped.</summary>
    private static ActorSpeechChannelBinding Mapped(ActorSpeechPart part, string track)
    {
        var row = Row(part, track);
        Assert.Equal(ActorSpeechChannelStatus.Mapped, row.Status);
        return row;
    }
}
