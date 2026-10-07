using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>
///     The CPU speech-frame view over the synthetic actor, 64 pixels square. The framing comes from the rest poses
///     (x 0 to 1, z 0 to 1, a 10 percent margin), so the head quad covers pixel centers from 5.33 to 58.67 on both axes
///     (pixels 5 through 58; 4 and 59 are outside) and the eye triangle, 0.25 nearer, sits inside it. Expected colors are
///     worked by hand (<see cref="SpeechRigFixture.HeadColor" />, <see cref="SpeechRigFixture.EyeColor" />,
///     <see cref="SpeechRigFixture.BackgroundColor" />), not read from the renderer.
/// </summary>
public sealed class ActorSpeechFrameRendererTests
{
    /// <summary>
    ///     A neutral frame shows the head over the background and the nearer eye over the head, at hand-derived pixels and
    ///     colors: the head's edges at pixels 5 and 58 on both axes with the background at 4 and 59, the head's shade at
    ///     (10, 10) and the eye's at (32, 38), where the two overlap. The one-part renders agree at the same view. Wrong
    ///     reading rejected: a depth test that kept the farther fragment would show the head's color at (32, 38).
    /// </summary>
    [Fact]
    public void NeutralFrameDrawsTheRestPoseWithTheNearerPartOnTop()
    {
        var (rig, view) = Rig();
        var eyeOnly = ActorSpeechRig.Create([SpeechRigFixture.EyeLeft()],
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, TestContext.Current.CancellationToken);
        var headOnly = ActorSpeechRig.Create([SpeechRigFixture.Head()],
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, TestContext.Current.CancellationToken);

        var both = Render(rig, view, new float[33]);
        var eye = Render(eyeOnly, view, new float[33]);
        var head = Render(headOnly, view, new float[33]);

        Assert.Equal(SpeechRigFixture.BackgroundColor, Pixel(both, 0, 0));
        Assert.Equal(SpeechRigFixture.BackgroundColor, Pixel(both, 32, 62));
        Assert.Equal(SpeechRigFixture.BackgroundColor, Pixel(both, 4, 32));
        Assert.Equal(SpeechRigFixture.BackgroundColor, Pixel(both, 59, 32));
        Assert.Equal(SpeechRigFixture.BackgroundColor, Pixel(both, 32, 4));
        Assert.Equal(SpeechRigFixture.BackgroundColor, Pixel(both, 32, 59));
        Assert.Equal(SpeechRigFixture.HeadColor, Pixel(both, 5, 32));
        Assert.Equal(SpeechRigFixture.HeadColor, Pixel(both, 58, 32));
        Assert.Equal(SpeechRigFixture.HeadColor, Pixel(both, 32, 5));
        Assert.Equal(SpeechRigFixture.HeadColor, Pixel(both, 32, 58));
        Assert.NotEqual(SpeechRigFixture.BackgroundColor, Pixel(both, 10, 10));
        Assert.Equal(SpeechRigFixture.HeadColor, Pixel(both, 10, 10));
        Assert.Equal(SpeechRigFixture.EyeColor, Pixel(both, 32, 38));
        Assert.Equal(Pixel(head, 10, 10), Pixel(both, 10, 10));
        Assert.Equal(Pixel(eye, 32, 38), Pixel(both, 32, 38));
        Assert.NotEqual(Pixel(head, 32, 38), Pixel(both, 32, 38));
        Assert.Equal(SpeechRigFixture.HeadColor, Pixel(head, 32, 38));
    }

    /// <summary>
    ///     The depth test, not the drawing order, decides an overlap: the same two parts supplied as [EyeLeft, Head] draw
    ///     the eye first and the head over it, yet the overlap pixel (32, 38) still shows the eye's color and the whole
    ///     frame is byte-identical to the [Head, EyeLeft] rig's. Wrong readings rejected: painter's order (no depth test, a
    ///     later fragment always replaces an earlier one) shows the head's color there; a farther-wins test shows it in
    ///     both orders; first-drawn-wins passes this order but fails the [Head, EyeLeft] order of the test above.
    /// </summary>
    [Fact]
    public void TheNearerPartWinsWhicheverOrderTheRigDrawsIn()
    {
        var (headFirst, view) = Rig();
        var eyeFirst = ActorSpeechRig.Create([SpeechRigFixture.EyeLeft(), SpeechRigFixture.Head()],
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, TestContext.Current.CancellationToken);

        var drawnHeadFirst = Render(headFirst, view, new float[33]);
        var drawnEyeFirst = Render(eyeFirst, view, new float[33]);

        Assert.Equal([ActorSpeechPartKind.EyeLeft, ActorSpeechPartKind.Head],
            eyeFirst.Parts.Select(static part => part.Kind));
        Assert.Equal(SpeechRigFixture.EyeColor, Pixel(drawnEyeFirst, 32, 38));
        Assert.Equal(SpeechRigFixture.HeadColor, Pixel(drawnEyeFirst, 10, 10));
        Assert.Equal(drawnHeadFirst, drawnEyeFirst);
    }

    /// <summary>
    ///     A frame is drawn from its own poses, not the rest poses: Aah 1 drops the head's lower edge by 0.5, to screen row
    ///     85.33, below the image, so pixel (32, 62) changes from the background to the head's color. A sample of only head
    ///     transforms renders byte-identically to the neutral frame.
    /// </summary>
    [Fact]
    public void FramesAreDrawnFromTheirOwnPoses()
    {
        var (rig, view) = Rig();
        var neutral = Render(rig, view, new float[33]);

        var open = Render(rig, view, SpeechRigFixture.Sample(("Aah", 1f)));
        var turned = Render(rig, view, SpeechRigFixture.Sample(("HeadPitch", 1f), ("HeadRoll", 1f), ("HeadYaw", 1f)));

        Assert.Equal(SpeechRigFixture.BackgroundColor, Pixel(neutral, 32, 62));
        Assert.Equal(SpeechRigFixture.HeadColor, Pixel(open, 32, 62));
        Assert.Equal(Pixel(neutral, 10, 10), Pixel(open, 32, 62));
        Assert.Equal(neutral, turned);
        Assert.NotEqual(neutral, open);
    }

    /// <summary>Image edges outside 32 to 4096 pixels and a rig with no bound part are refused.</summary>
    [Fact]
    public void RefusesInvalidViews()
    {
        var (rig, _) = Rig();
        var unbound = ActorSpeechRig.Create([SpeechRigFixture.Head(tri: [1, 2, 3])],
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, TestContext.Current.CancellationToken);

        Assert.Throws<ArgumentOutOfRangeException>(() => ActorSpeechFrameRenderer.CreateView(rig, 16, 64));
        Assert.Throws<ArgumentOutOfRangeException>(() => ActorSpeechFrameRenderer.CreateView(rig, 64, 8192));
        Assert.Throws<InvalidOperationException>(() => ActorSpeechFrameRenderer.CreateView(unbound, 64, 64));
    }

    /// <summary>The two-part rig, head first, and its 64-pixel view.</summary>
    private static (ActorSpeechRig Rig, ActorSpeechRenderView View) Rig()
    {
        var rig = ActorSpeechRig.Create([SpeechRigFixture.Head(), SpeechRigFixture.EyeLeft()],
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, TestContext.Current.CancellationToken);
        return (rig, ActorSpeechFrameRenderer.CreateView(rig, 64, 64));
    }

    /// <summary>Evaluates and draws one sample.</summary>
    private static byte[] Render(ActorSpeechRig rig, ActorSpeechRenderView view, float[] weights) =>
        ActorSpeechFrameRenderer.Render(rig, rig.Evaluate(weights, TestContext.Current.CancellationToken), view,
            TestContext.Current.CancellationToken);

    /// <summary>The RGB of one pixel of a 64-pixel-wide image.</summary>
    private static (byte R, byte G, byte B) Pixel(byte[] image, int x, int y)
    {
        var offset = (y * 64 + x) * 4;
        return (image[offset], image[offset + 1], image[offset + 2]);
    }
}
