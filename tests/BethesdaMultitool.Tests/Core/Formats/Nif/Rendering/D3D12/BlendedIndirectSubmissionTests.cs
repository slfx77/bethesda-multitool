using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using System.Runtime.InteropServices;
using Vortice.Direct3D12;
using Vortice.DXGI;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

public sealed class BlendedIndirectSubmissionTests
{
    [Fact]
    public void OrderedSubmissionDefaultsOnlyToMorrowind()
    {
        foreach (var game in Enum.GetValues<BethesdaGame>())
        {
            Assert.Equal(game == BethesdaGame.Morrowind, BlendedIndirectSubmissionPolicy.IsEnabled(game, null));
        }
        Assert.False(BlendedIndirectSubmissionPolicy.IsEnabled((BethesdaGame)int.MaxValue, null));
    }

    [Fact]
    public void ExactOverridesPermitDirectControlAndOptInForEveryGame()
    {
        foreach (var game in Enum.GetValues<BethesdaGame>())
        {
            Assert.False(BlendedIndirectSubmissionPolicy.IsEnabled(game, "0"));
            Assert.True(BlendedIndirectSubmissionPolicy.IsEnabled(game, "1"));
        }
    }

    [Fact]
    public void OtherOverrideValuesRetainGameDefaults()
    {
        foreach (var value in new[] { "", "true", "false", " 0 ", " 1 ", "2" })
        {
            Assert.True(BlendedIndirectSubmissionPolicy.IsEnabled(BethesdaGame.Morrowind, value));
            Assert.False(BlendedIndirectSubmissionPolicy.IsEnabled(BethesdaGame.Fallout76, value));
        }
    }

    [Fact]
    public void OptionalUploadMemoryFailureFallsBackButDeviceRemovalAndBugsPropagate()
    {
        Assert.True(BlendedIndirectAllocationPolicy.CanFallback(new OutOfMemoryException()));
        Assert.True(BlendedIndirectAllocationPolicy.CanFallback(new COMException("memory", unchecked((int)0x8007000E))));
        Assert.True(BlendedIndirectAllocationPolicy.CanFallback(new COMException("unsupported", unchecked((int)0x887A0004))));
        Assert.False(BlendedIndirectAllocationPolicy.CanFallback(new COMException("removed", unchecked((int)0x887A0005))));
        Assert.False(BlendedIndirectAllocationPolicy.CanFallback(new COMException("reset", unchecked((int)0x887A0007))));
        Assert.False(BlendedIndirectAllocationPolicy.CanFallback(new InvalidOperationException()));
    }

    [Fact]
    public void AdjacentDrawsRetainEveryNativePerDrawArgumentInOrder()
    {
        var run = new OrderedIndirectRun<object>(8);
        run.BeginRecording(1, 0);
        var pso = new object();
        var commands = new OpaqueIndirectCommand12[8];
        for (var draw = 0; draw < 3; draw++)
        {
            Assert.True(run.TryAppend(pso, out var index));
            commands[index] = Command(draw);
        }
        Assert.Equal(0, run.Start);
        Assert.Equal(3, run.Count);
        Assert.Same(pso, run.State);
        for (var draw = 0; draw < run.Count; draw++)
        {
            var command = commands[run.Start + draw];
            Assert.Equal((ulong)(256 * (draw + 1)), command.PerDrawCbAddress);
            Assert.Equal((ulong)(4096 * (draw + 1)), command.VertexBufferView.BufferLocation);
            Assert.Equal((uint)(96 + draw * 32), command.VertexBufferView.SizeInBytes);
            Assert.Equal(32u, command.VertexBufferView.StrideInBytes);
            Assert.Equal((ulong)(8192 * (draw + 1)), command.IndexBufferView.BufferLocation);
            Assert.Equal(Format.R16_UInt, command.IndexBufferView.Format);
            Assert.Equal((uint)(6 + draw * 3), command.Draw.IndexCountPerInstance);
            Assert.Equal(1u, command.Draw.InstanceCount);
            Assert.Equal(0u, command.Draw.StartIndexLocation);
            Assert.Equal(0, command.Draw.BaseVertexLocation);
            Assert.Equal(0u, command.Draw.StartInstanceLocation);
        }
    }

    [Fact]
    public void WaterAndParticleBarriersKeepTheExactSortedSequenceAndSingletons()
    {
        var run = new OrderedIndirectRun<object>(8);
        run.BeginRecording(1, 0);
        var pso = new object();
        var uploaded = new int[8];
        var submitted = new List<int>();
        var runLengths = new List<int>();

        Append(10);
        Append(11);
        Flush();
        submitted.Add(-1); // The actual water drain occurs after every pending reference draw.
        Append(12);
        Flush();
        submitted.Add(-2); // A particle retains its direct draw and sorted index allocation.
        Append(13);
        Append(14);
        Flush();

        Assert.Equal<int>([10, 11, -1, 12, -2, 13, 14], submitted);
        Assert.Equal<int>([2, 1, 2], runLengths);
        Assert.Equal(5, run.Written); // Flushing never recycles a command the GPU may still read.
        return;

        void Append(int draw)
        {
            Assert.True(run.TryAppend(pso, out var index));
            uploaded[index] = draw;
        }
        void Flush()
        {
            runLengths.Add(run.Count);
            for (var index = run.Start; index < run.Start + run.Count; index++)
            {
                submitted.Add(uploaded[index]);
            }
            run.CompleteRun();
        }
    }

    [Fact]
    public void StateChangesUseIdentityAndNeverConsumeTheBoundaryDraw()
    {
        var run = new OrderedIndirectRun<string>(8);
        run.BeginRecording(1, 0);
        var first = new string('x', 1);
        var distinct = new string('x', 1);
        Assert.True(run.TryAppend(first, out _));
        Assert.False(run.TryAppend(distinct, out var rejected));
        Assert.Equal(-1, rejected);
        Assert.Equal(1, run.Written);
        Assert.Same(first, run.State);
        run.CompleteRun();
        Assert.True(run.TryAppend(distinct, out var next));
        Assert.Equal(1, next);
        Assert.Same(distinct, run.State);
    }

    [Fact]
    public void ExhaustionLeavesAllRemainingDrawsForTheDirectPath()
    {
        var run = new OrderedIndirectRun<object>(2);
        run.BeginRecording(1, 0);
        var pso = new object();
        Assert.True(run.TryAppend(pso, out _));
        Assert.True(run.TryAppend(pso, out _));
        Assert.False(run.TryAppend(pso, out _));
        Assert.Equal(2, run.Count);
        run.CompleteRun();
        Assert.False(run.TryAppend(pso, out _));
        Assert.Equal(0, run.Count);
        Assert.Equal(2, run.Written);
    }

    [Fact]
    public void PartitionsAppendUntilTheNextFenceProtectedRecording()
    {
        var run = new OrderedIndirectRun<object>(8);
        var pso = new object();
        run.BeginRecording(1, 0);
        Assert.True(run.TryAppend(pso, out var first));
        Assert.Equal(0, first);
        Assert.Throws<InvalidOperationException>(() => run.BeginRecording(2, 1));
        run.CompleteRun();
        run.BeginRecording(1, 0);
        Assert.True(run.TryAppend(pso, out var second));
        Assert.Equal(1, second);
        run.CompleteRun();
        run.BeginRecording(2, 1);
        Assert.True(run.TryAppend(pso, out var nextFrame));
        Assert.Equal(0, nextFrame);
    }

    [Fact]
    public void UnknownInterleaveConservativelyRequiresAFlush()
    {
        ITransparencyInterleave water = new UnknownInterleave();
        Assert.True(water.MayDrawAtOrBeyond(100));
        Assert.True(water.MayDrawAtOrBeyond(float.NegativeInfinity));
    }

    [Fact]
    public void ActualIndirectCountersSurviveSnapshotTraceAndReset()
    {
        var stats = new WorldRenderStats
        {
            ReferenceBlendedIndirectDraws = 120,
            ReferenceBlendedIndirectExecuteCalls = 7,
        };
        var snapshot = stats.Snapshot();
        var fields = RendererProfilerTrace.StatsFields("refs.", snapshot);
        Assert.Equal(120, fields["refs.refBlendedIndirectDraws"]);
        Assert.Equal(7, fields["refs.refBlendedIndirectExecuteCalls"]);
        stats.Reset();
        Assert.Equal(0, stats.ReferenceBlendedIndirectDraws);
        Assert.Equal(0, stats.ReferenceBlendedIndirectExecuteCalls);
        Assert.Equal(120, snapshot.ReferenceBlendedIndirectDraws);
    }

    [Fact]
    public void NormalRendererFlushesWaterAndDirectBoundariesWithoutUsingTheCbRingForArguments()
    {
        var renderer = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "Formats", "Nif",
            "Rendering", "D3D12", "ReferenceRenderer12.cs");
        Assert.Contains("BlendedIndirectSubmissionPolicy.IsEnabled(game, BlendedIndirectOverride)", renderer,
            StringComparison.Ordinal);
        var blended = SourceContract.Extract(renderer, "private void DrawBlended(", "private void DrawDepthWritingBlend(");
        SourceContract.AssertOrder(blended,
            "ReserveNearestBlendedDrawConstants(", "interleave.MayDrawAtOrBeyond(",
            "_blendedIndirect.Flush(cmd, ref currentPso);", "interleave.DrainDownTo(", "DrawBlendedSubmesh(");
        Assert.Contains("_blendedIndirect?.Flush(cmd, ref currentPso);", blended, StringComparison.Ordinal);
        var depthWriting = SourceContract.Extract(renderer, "private void DrawDepthWritingBlend(",
            "private int ReserveNearestBlendedDrawConstants(");
        Assert.Contains("_blendedIndirect?.Flush(cmd, ref currentPso);", depthWriting, StringComparison.Ordinal);
        var draw = SourceContract.Extract(renderer, "private void DrawBlendedSubmesh(", "private void UpdateLiveParticleFrames(");
        SourceContract.AssertOrder(draw, "ParticleDepthSort.WriteBackToFrontQuadIndices(",
            "draw.Submesh.LiveParticles is null && draw.Submesh.EffectiveParticleCenters is null",
            "_blendedIndirect.TryAppend(", "if (!queued)", "_blendedIndirect?.Flush(",
            "cmd.SetGraphicsRootConstantBufferView(", "cmd.IASetVertexBuffers(", "cmd.IASetIndexBuffer(",
            "cmd.DrawIndexedInstanced(");
        var submission = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "Formats", "Nif",
            "Rendering", "D3D12", "BlendedIndirectSubmission12.cs");
        Assert.DoesNotContain("GpuRingBuffer12", submission, StringComparison.Ordinal);
        Assert.Contains("_run.BeginRecording(recorder.RecordingGeneration, recorder.FrameIndex)", submission,
            StringComparison.Ordinal);
        Assert.Contains("if (_run.Count == 1)", submission, StringComparison.Ordinal);
        var adapter = SourceContract.ReadAppSource("WorldView3DControl.Frame.cs");
        Assert.Contains("Water.HasPendingTransparency && Water.PeekTransparencyDepth() >= depth", adapter,
            StringComparison.Ordinal);
    }

    private static OpaqueIndirectCommand12 Command(int draw) => new()
    {
        PerDrawCbAddress = (ulong)(256 * (draw + 1)),
        VertexBufferView = new VertexBufferView
        {
            BufferLocation = (ulong)(4096 * (draw + 1)),
            SizeInBytes = (uint)(96 + draw * 32),
            StrideInBytes = 32,
        },
        IndexBufferView = new IndexBufferView
        {
            BufferLocation = (ulong)(8192 * (draw + 1)),
            SizeInBytes = (uint)(12 + draw * 6),
            Format = Format.R16_UInt,
        },
        Draw = new OpaqueIndirectDrawIndexedArguments
        {
            IndexCountPerInstance = (uint)(6 + draw * 3),
            InstanceCount = 1,
        },
    };

    private sealed class UnknownInterleave : ITransparencyInterleave
    {
        public bool DrainDownTo(float depth) => false;
    }
}
