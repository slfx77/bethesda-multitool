using System.Diagnostics;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>Dense cells must not turn a best-effort census slice into an unbounded placement walk.</summary>
public sealed class ReferenceMemoryCensusPlacementSliceTests
{
    [Fact]
    public void DenseCellYieldsWithoutRequeryingOrPublishingPartialDemand()
    {
        var fixture = new Fixture(5) { SourceCostMilliseconds = 5 };
        var gatherer = fixture.Gatherer;
        fixture.Begin();

        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Incomplete, fixture.Advance(8));
        Assert.Equal(2, gatherer.PlacementsIncluded);
        Assert.Equal(0, gatherer.CellsDone);
        Assert.Equal(CensusPhase.Gathering, gatherer.Phase);
        Assert.Equal(10, gatherer.SliceMaxCellMilliseconds, precision: 5);
        Assert.Equal(1, gatherer.SliceCellsVisited);

        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Incomplete, fixture.Advance(8));
        Assert.Equal(4, gatherer.PlacementsIncluded);
        Assert.Equal(0, gatherer.SliceCellsVisited);
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Complete, fixture.Advance(8));
        Assert.Equal(1, fixture.QueryCalls);
        Assert.Equal(1, gatherer.CellsDone);
        Assert.Equal(CensusPhase.Published, gatherer.Phase);

        var unsliced = new Fixture(5);
        unsliced.Begin();
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Complete, unsliced.Advance(double.PositiveInfinity));
        Assert.Equal(unsliced.Gatherer.Builder.SlotCount, gatherer.Builder.SlotCount);
        Assert.Equal(unsliced.Gatherer.Builder.PlacementCount, gatherer.Builder.PlacementCount);
        for (var i = 0; i < gatherer.Builder.SlotCount; i++)
        {
            Assert.Equal(unsliced.Gatherer.Builder.KeyAt(i), gatherer.Builder.KeyAt(i));
            Assert.Equal(unsliced.Gatherer.Builder.PositionsAt(i).ToArray(), gatherer.Builder.PositionsAt(i).ToArray());
        }
    }

    [Fact]
    public void ResumedSnapshotKeepsPlacementsButRefreshesTheirSourceIdentities()
    {
        var fixture = new Fixture(2, samePath: true);
        fixture.Begin();
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Incomplete, fixture.Advance(0));
        fixture.SourceRevision = 2;
        fixture.Placements = []; // The queried snapshot, not a later cell replacement, is being completed.

        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Complete, fixture.Advance(0));

        Assert.Equal(1, fixture.QueryCalls);
        Assert.Equal(2, fixture.SourceCalls);
        Assert.Equal(1, fixture.Gatherer.SliceSourceKeyCalls);
        Assert.Equal(2, fixture.Gatherer.Builder.PlacementCount);
        Assert.Equal("1:mesh0.nif", fixture.Gatherer.Builder.KeyAt(0));
        Assert.Equal("2:mesh0.nif", fixture.Gatherer.Builder.KeyAt(1));
        Assert.Equal(new Vector2(1, 0), fixture.Gatherer.Builder.PositionsAt(1)[0]);
    }

    [Fact]
    public void RejectedPlacementsStillConsumeTheSliceAndMakeProgress()
    {
        var fixture = new Fixture(3) { Include = false };
        fixture.Begin();
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Incomplete, fixture.Advance(0));
        Assert.Equal(1, fixture.Gatherer.SlicePlacementsWalked);
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Incomplete, fixture.Advance(0));
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Complete, fixture.Advance(0));
        Assert.Equal(1, fixture.QueryCalls);
        Assert.Equal(0, fixture.SourceCalls);
        Assert.Equal(0, fixture.Gatherer.Builder.PlacementCount);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void CancellationDropsThePartialCellAndRestartBeginsAtItsFirstPlacement(int cancellation)
    {
        var fixture = new Fixture(3);
        fixture.Begin();
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Incomplete, fixture.Advance(0));
        switch (cancellation)
        {
            case 0:
                fixture.Gatherer.Cancel(CensusCancelReason.Visibility);
                break;
            case 1:
                fixture.Gatherer.ReleaseStorage();
                break;
            default:
                Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Cancelled,
                    fixture.Gatherer.Advance(fixture.Timestamp, 0, currentWorldGeneration: 2));
                break;
        }
        Assert.Equal(CensusPhase.Idle, fixture.Gatherer.Phase);
        Assert.Equal(0, fixture.Gatherer.StagedEntryCount);
        Assert.Equal(0, fixture.Gatherer.RetainedCellCount);

        fixture.Begin();
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Complete, fixture.Advance(double.PositiveInfinity));
        Assert.Equal(2, fixture.QueryCalls);
        Assert.Equal(3, fixture.Gatherer.Builder.PlacementCount);
        Assert.Equal(Vector2.Zero, fixture.Gatherer.Builder.PositionsAt(0)[0]);
    }

    [Fact]
    public void ReentrantReleaseWhileResumingCannotPublishOrReadClearedPlacements()
    {
        var fixture = new Fixture(3);
        fixture.Begin();
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Incomplete, fixture.Advance(0));
        fixture.OnSource = () =>
        {
            fixture.Gatherer.ReleaseStorage();
            Assert.Equal(CensusPhase.Gathering, fixture.Gatherer.Phase);
            Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Incomplete, fixture.Advance(0));
        };

        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Cancelled, fixture.Advance(double.PositiveInfinity));

        Assert.Equal(CensusPhase.Idle, fixture.Gatherer.Phase);
        Assert.Equal(0, fixture.Gatherer.StagedEntryCount);
        Assert.Equal(0, fixture.Gatherer.RetainedCellCount);
        Assert.Equal(2, fixture.SourceCalls);
    }

    [Fact]
    public void FailedSourceLookupRetriesTheSamePlacementWithoutRepeatingEarlierOnes()
    {
        var fixture = new Fixture(3);
        fixture.Begin();
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Incomplete, fixture.Advance(0));
        fixture.OnSource = () => throw new InvalidOperationException("source unavailable");
        Assert.Throws<InvalidOperationException>(() => fixture.Advance(double.PositiveInfinity));
        Assert.Equal(1, fixture.Gatherer.Builder.PlacementCount);
        fixture.OnSource = null;

        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Complete, fixture.Advance(double.PositiveInfinity));

        Assert.Equal(1, fixture.QueryCalls);
        Assert.Equal(3, fixture.Gatherer.Builder.PlacementCount);
        Assert.Equal(3, fixture.Gatherer.Builder.SlotCount);
        Assert.Equal(4, fixture.SourceCalls);
    }

    [Fact]
    public void PlacementOverflowWhileResumingNeverPublishesThePartialCensus()
    {
        var fixture = new Fixture(2, maxPlacements: 1);
        fixture.Begin();
        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Incomplete, fixture.Advance(0));

        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Overflowed, fixture.Advance(0));

        Assert.Equal(CensusPhase.Overflowed, fixture.Gatherer.Phase);
        Assert.Equal(0, fixture.Gatherer.CellsDone);
        Assert.Equal(1, fixture.Gatherer.Builder.PlacementCount);
    }

    [Fact]
    public void EmptyCellCompletesEvenWithNoBudget()
    {
        var fixture = new Fixture(0);
        fixture.Begin();

        Assert.Equal(ReferenceMemoryCensusAdvanceResult12.Complete, fixture.Advance(0));

        Assert.Equal(1, fixture.QueryCalls);
        Assert.Equal(1, fixture.Gatherer.CellsDone);
        Assert.Equal(0, fixture.SourceCalls);
    }

    private sealed class Fixture
    {
        internal Fixture(int count, bool samePath = false, int maxPlacements = 100)
        {
            Placements = Enumerable.Range(0, count).Select(index => new RenderableReference(
                (uint)index, Matrix4x4.Identity, $"mesh{(samePath ? 0 : index)}.nif", new Vector3(index, 0, 0),
                1, 1, false, false, false, PlacedObjectCategory.Static)).ToArray();
            Gatherer = new ReferenceMemoryCensusGatherer12<int>(Query, Filter, Source,
                static (key, alternate, flames, origin) =>
                    new ReferenceMeshDemandIdentity12(key, alternate is not null, alternate?.VariantKey, flames, origin),
                () => Timestamp, maxPlacements);
        }

        internal ReferenceMemoryCensusGatherer12<int> Gatherer { get; }
        internal RenderableReference[] Placements { get; set; }
        internal long Timestamp { get; private set; }
        internal int SourceCostMilliseconds { get; init; }
        internal bool Include { get; init; } = true;
        internal int SourceRevision { get; set; } = 1;
        internal int QueryCalls { get; private set; }
        internal int SourceCalls { get; private set; }
        internal Action? OnSource { get; set; }

        internal void Begin() => Gatherer.Begin(new ReferenceMemoryCensusRequest12(
            Vector2.Zero, 100, 10, default, 1, 0), [0]);

        internal ReferenceMemoryCensusAdvanceResult12 Advance(double milliseconds) =>
            Gatherer.Advance(Timestamp, milliseconds, currentWorldGeneration: 1);

        private bool Query(int cell, ReferenceMemoryCensusRequest12 request, List<RenderableReference> destination)
        {
            QueryCalls++;
            destination.AddRange(Placements);
            return true;
        }

        private bool Filter(in RenderableReference reference, in ReferenceMemoryCensusRequest12 request) => Include;

        private string Source(string path)
        {
            SourceCalls++;
            Timestamp += SourceCostMilliseconds * Stopwatch.Frequency / 1000;
            OnSource?.Invoke();
            return $"{SourceRevision}:{path}";
        }
    }
}
