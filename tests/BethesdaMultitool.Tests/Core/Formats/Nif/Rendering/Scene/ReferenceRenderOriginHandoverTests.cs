using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Scene;

/// <summary>
///     The frame keeps the origin of the published reference batches while batches for the camera's new grid cell
///     are staged. The choice of origin is pure and tested here; the renderer's wiring needs a device, so the
///     statements that keep a frame from drawing batches folded for another origin are pinned by their text.
/// </summary>
public sealed class ReferenceRenderOriginHandoverTests
{
    private const float Grid = 4096f;

    private static readonly Vector3 Published = new(16384f, -4096f, 0f);

    [Fact]
    public void WithoutPublishedBatchesTheFrameTakesTheSnappedOrigin()
    {
        var snapped = new Vector3(16384f, 0f, 0f);

        var origin = ReferenceRenderOriginHandover.Resolve(
            snapped, new Vector3(18313f, 5f, 100f), Grid,
            publishedValid: false, Published, stagedComplete: false, default);

        Assert.Equal(snapped, origin);
    }

    [Fact]
    public void InsideThePublishedCellNothingChanges()
    {
        var origin = ReferenceRenderOriginHandover.Resolve(
            Published, new Vector3(18313f, -100f, 100f), Grid,
            publishedValid: true, Published, stagedComplete: true, new Vector3(16384f, 0f, 0f));

        Assert.Equal(Published, origin);
    }

    [Fact]
    public void PastTheGridLineTheFrameStaysAtThePublishedOriginUntilTheNextIsStaged()
    {
        var snapped = new Vector3(16384f, 0f, 0f);
        var camera = new Vector3(18313f, 5f, 100f);

        var staging = ReferenceRenderOriginHandover.Resolve(
            snapped, camera, Grid, publishedValid: true, Published, stagedComplete: false, snapped);
        var staged = ReferenceRenderOriginHandover.Resolve(
            snapped, camera, Grid, publishedValid: true, Published, stagedComplete: true, snapped);

        Assert.Equal(Published, staging);
        Assert.Equal(snapped, staged);
    }

    [Fact]
    public void ACompleteBuildForAnotherOriginDoesNotMoveTheFrame()
    {
        var snapped = new Vector3(16384f, 0f, 0f);

        var origin = ReferenceRenderOriginHandover.Resolve(
            snapped, new Vector3(18313f, 5f, 100f), Grid,
            publishedValid: true, Published, stagedComplete: true, Published);

        Assert.Equal(Published, origin);
    }

    [Theory]
    [InlineData(2047f, true)]
    [InlineData(2048f, false)]
    [InlineData(5000f, false)]
    public void TheStayEndsHalfACellPastTheLine(float pastTheLine, bool held)
    {
        var snapped = new Vector3(16384f, 0f, 0f);
        var camera = new Vector3(18313f, pastTheLine, 100f);

        var origin = ReferenceRenderOriginHandover.Resolve(
            snapped, camera, Grid, publishedValid: true, Published, stagedComplete: false, default);

        Assert.Equal(held ? Published : snapped, origin);
    }

    [Theory]
    [InlineData(-2048f, 0f, 0f, true)]
    [InlineData(-2049f, 0f, 0f, false)]
    [InlineData(0f, 6143f, 0f, true)]
    [InlineData(0f, 6144f, 0f, false)]
    [InlineData(0f, 0f, -2048f, true)]
    [InlineData(0f, 0f, 6144f, false)]
    [InlineData(float.NaN, 0f, 0f, false)]
    [InlineData(0f, float.PositiveInfinity, 0f, false)]
    public void TheStayIsBoundedOnEveryAxis(float x, float y, float z, bool within)
    {
        Assert.Equal(within, ReferenceRenderOriginHandover.WithinHold(new Vector3(x, y, z), Vector3.Zero, Grid));
    }

    [Fact]
    public void TheRendererNeverDrawsOrPublishesBatchesFoldedForAnotherOrigin()
    {
        var renderer = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "ReferenceRenderer12.cs");

        // New staged builds take the host's next origin; a frame at another origin than the published set's
        // publishes before it draws, and only with a build staged for its own origin does it avoid a whole rebuild.
        SourceContract.AssertOrder(
            renderer,
            "var buildOrigin = nextRenderOrigin ?? renderOrigin;",
            "var stagedForThisOrigin = validStagedContinuation && stagedOrigin == renderOrigin;",
            "var publishedOriginLeft = _lastBuildValid && _lastBuildRenderOrigin != renderOrigin;",
            "renderOriginMatches: _lastBuildRenderOrigin == renderOrigin || stagedForThisOrigin,",
            "canBuildIncrementally, publishedEnvelopeLeft || publishedOriginLeft, stagedForThisOrigin);",
            "var originHandoverDue = originHandoverWanted && buildMode == ReferenceBatchBuildMode.Slice;",
            "buildMode == ReferenceBatchBuildMode.Slice ? buildOrigin : renderOrigin,",
            // A complete build for the next origin waits; the branch that publishes comes after this test.
            "&& frameBuildState.RenderOrigin != renderOrigin)",
            "var finishedEarly = buildMode == ReferenceBatchBuildMode.FinishNow && !stagedWasComplete;");

        // Publication still refuses a build folded for another origin than the frame's.
        var publish = SourceContract.Extract(
            renderer, "private void PublishBatchBuild(", "_publishedBatchSet = state.Target;");
        Assert.Contains("state.RenderOrigin != renderOrigin ||", publish, StringComparison.Ordinal);

        // A whole rebuild inside the frame is always folded for the frame's own origin.
        var synchronous = SourceContract.Extract(
            renderer, "private bool TryCompleteSynchronousBatchBuild(", "private void PublishBatchBuild(");
        Assert.DoesNotContain("buildOrigin", synchronous, StringComparison.Ordinal);
    }

    [Fact]
    public void TheLiveFrameAsksTheRendererForItsOriginAndNamesTheNextOne()
    {
        var frame = SourceContract.ReadAppSource("WorldView3DControl.Frame.cs");

        SourceContract.AssertOrder(
            frame,
            "var snappedRenderOrigin = SnapToRenderOriginGrid(inputs.CameraPosition);",
            "nextSceneRenderOrigin = snappedRenderOrigin;",
            "originReferences.ResolveRenderOrigin(",
            "snappedRenderOrigin, inputs.CameraPosition, RenderOriginGridSize)");
        Assert.Equal(2, SourceContract.CountOccurrences(frame, "nextRenderOrigin: nextSceneRenderOrigin) ?? 0;"));

        // A capture is exact: it draws at its own snapped origin and stages nothing for another.
        var capture = SourceContract.ReadAppSource("WorldView3DControl.SceneCapture.cs");
        Assert.DoesNotContain("nextRenderOrigin", capture, StringComparison.Ordinal);
        Assert.DoesNotContain("ResolveRenderOrigin", capture, StringComparison.Ordinal);
    }
}
