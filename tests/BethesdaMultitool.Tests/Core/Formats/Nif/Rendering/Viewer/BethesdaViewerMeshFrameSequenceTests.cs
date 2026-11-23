using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

public sealed class BethesdaViewerMeshFrameSequenceTests
{
    [Fact]
    public void RestAndSelectedFramesShowOnlyTheirMaterializedSourceParts()
    {
        var scene = new BethesdaViewerScene("frames", BethesdaViewerScenePurpose.ClassicMesh);
        for (var part = 0; part < 4; part++)
        {
            scene.MeshParts.Add(new BethesdaViewerMeshPart
            {
                Name = $"shape{part}",
                Submesh = new RenderableSubmesh
                {
                    Positions = [part, 0, 0, part, 2, 0, part, 0, 3],
                    Triangles = [0, 1, 2]
                }
            });
        }
        var legacy = BethesdaViewerScenePoseMaterializer12.Materialize(BethesdaViewerSceneDecoder12.Decode(scene));
        Assert.True(legacy.IsPartVisible(3));

        BethesdaViewerMeshFrame[] source = [new(0, 1, 2), new(1, 3, 1), new(2, 1, 2)];
        scene.RestMeshPartCount = 1;
        scene.AnimationClips.Add(Clip(new(source)));
        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);
        source[0] = new(0, 0, 1);
        scene.AnimationClips.Clear();
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);
        var frames = Assert.Single(decoded.AnimationClips).MeshFrames!;
        var first = frames.FrameAt(0.5f);
        var second = frames.FrameAt(1f);
        Assert.True(posed.IsPartVisible(0));
        Assert.False(posed.IsPartVisible(1));
        Assert.False(posed.IsPartVisible(0, first));
        Assert.True(posed.IsPartVisible(1, first));
        Assert.True(posed.IsPartVisible(2, first));
        Assert.False(posed.IsPartVisible(3, first));
        Assert.True(posed.IsPartVisible(3, second));
        Assert.False(posed.IsPartVisible(2, second));
        Assert.Equal(first.FirstPart, frames.FrameAt(2.9f).FirstPart);
        Assert.Equal(new Vector3(1, 0, 0), posed.GetFrameBounds(first).Minimum);
        Assert.Equal(new Vector3(2, 2, 3), posed.GetFrameBounds(first).Maximum);
        Assert.Equal(new Vector3(3, 0, 0), posed.GetFrameBounds(second).Minimum);
    }

    [Fact]
    public void PlaybackRepeatsOnlyTheAuthoredLoopAndScrubCanReachTheLastPose()
    {
        var frames = new BethesdaViewerMeshFrameSequence([new(0, 1, 1), new(1, 2, 1), new(2, 1, 1)], 1);
        var clip = Clip(frames);
        var window = BethesdaViewerAnimationClockPolicy.Resolve(clip);
        var startOfLoop = BethesdaViewerAnimationClockPolicy.AdvancePlayback(clip, window, 2f, 1f, true, 3f, out var ended);
        Assert.False(ended);
        Assert.Equal(1f, startOfLoop);
        var afterTwoLoops = BethesdaViewerAnimationClockPolicy.AdvancePlayback(clip, window, 2f, 5.5f, true, 3f, out ended);
        Assert.False(ended);
        Assert.Equal(1.5f, afterTwoLoops);
        Assert.Equal(2, frames.FrameAt(afterTwoLoops).FirstPart);
        var end = BethesdaViewerAnimationClockPolicy.GetSeekClock(window, 4f);
        Assert.Equal(3f, BethesdaViewerAnimationClockPolicy.GetDisplayTime(clip, window, end));
        Assert.Equal(1, frames.FrameAt(end).FirstPart);
        Assert.Equal(end, BethesdaViewerAnimationClockPolicy.AdvancePlayback(clip, window, 2f, 2f, false, end, out ended));
        Assert.True(ended);
        var oneShot = Clip(new([new(0, 1, 1), new(1, 2, 1)]));
        Assert.False(oneShot.Loops);
        Assert.Equal(3f, BethesdaViewerAnimationClockPolicy.AdvancePlayback(oneShot, window, 1f, 20f, false, end, out ended));
        Assert.True(ended);
        Assert.Equal(2, oneShot.MeshFrames!.FrameAt(end).FirstPart);
    }

    [Fact]
    public void IncompletePartRangesAndInconsistentClocksAreDeclined()
    {
        var outside = Clip(new([new(0, 0, 1), new(1, int.MaxValue, 2)]));
        Assert.False(BethesdaViewerAnimationValidator.TryValidate(outside, 1, 4, out _));
        var overlapsEnd = Clip(new([new(0, 0, 1), new(3, 1, 1)]));
        Assert.False(BethesdaViewerAnimationValidator.TryValidate(overlapsEnd, 1, 4, out _));
        var clip = Clip(new([new(0, 0, 1)]));
        Assert.False(BethesdaViewerAnimationValidator.TryValidate(clip with { Loops = true }, 1, 4, out _));
        Assert.Throws<ArgumentException>(() => new BethesdaViewerMeshFrameSequence([new(0, 0, 1), new(0, 1, 1)]));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BethesdaViewerMeshFrameSequence([new(0, 0, 1)], 1));
    }

    private static BethesdaViewerAnimationClip Clip(BethesdaViewerMeshFrameSequence frames) =>
        new("sequence", 0, 3, frames.LoopStartTime.HasValue, [], [], []) { MeshFrames = frames };
}
