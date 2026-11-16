using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>The census is staged apart and replaces the published one in one call, copied and bounded.</summary>
public sealed class ReferenceMeshDemandCensusBuilderTests
{
    private const int Unbounded = 1_000;

    /// <summary>Staging never touches the published census; Publish swaps it whole, one generation on.</summary>
    [Fact]
    public void PublishReplacesThePublishedCensusAtomically()
    {
        var demand = Published("a", new Vector2(1, 0));
        var builder = new ReferenceMeshDemandCensusBuilder12();
        builder.Begin(new Vector2(5, 0), 120f, 4_096f, Unbounded, Unbounded);
        Assert.True(builder.TryAdd(builder.SlotFor("b"), new Vector2(6, 0)));
        var generation = demand.Generation;

        Assert.True(demand.Contains("a"));
        Assert.False(demand.Contains("b"));

        demand.Publish(builder, static _ => false);

        Assert.False(demand.Contains("a"));
        Assert.True(demand.Contains("b"));
        Assert.Equal(generation + 1, demand.Generation);
        Assert.Equal(120f, demand.Radius);
        Assert.True(demand.IsComplete);
    }

    /// <summary>A key of the old census keeps its positions only while the cache still holds it.</summary>
    [Fact]
    public void PublishKeepsHistoryOnlyForCachedKeys()
    {
        var demand = new ReferenceMeshDemand12();
        demand.Begin(default, 100f);
        demand.Include("cached", new Vector2(3, 0));
        demand.Include("dropped", new Vector2(4, 0));
        demand.Complete([]);
        var builder = Staged("b", new Vector2(1, 0));

        demand.Publish(builder, static key => key == "cached");

        Assert.Equal(9f, demand.NearestDistanceSquared("cached"));
        Assert.Equal(float.PositiveInfinity, demand.NearestDistanceSquared("dropped"));
    }

    /// <summary>Publication starts a clean census: no blocked key and no overflow survive it.</summary>
    [Fact]
    public void PublishClearsTheBlockedSetAndTheOverflow()
    {
        var demand = Published("a", new Vector2(1, 0));
        demand.MarkBudgetBlocked("a");
        demand.MarkOverflowed(50f);
        demand.ConfirmFrame();
        Assert.True(demand.BudgetUnreachable);
        var before = demand.Snapshot(true, false, false);
        Assert.True(before.CensusOverflowed);
        Assert.Equal(50f, before.OverflowRadius);
        Assert.Equal(100f, before.Radius);

        demand.Publish(Staged("a", new Vector2(2, 0)), static _ => true);
        demand.ConfirmFrame();

        Assert.False(demand.IsBudgetBlocked("a"));
        Assert.False(demand.BudgetUnreachable);
        var snapshot = demand.Snapshot(true, false, false);
        Assert.Equal(100f, snapshot.Radius);
        Assert.False(snapshot.BudgetUnreachable);
        Assert.False(snapshot.CensusOverflowed);
        Assert.Equal(0f, snapshot.OverflowRadius);
    }

    /// <summary>The demand copies the positions: reusing the builder afterwards changes nothing published.</summary>
    [Fact]
    public void PublishCopiesPositionsInsteadOfAliasingTheBuilderLists()
    {
        var demand = new ReferenceMeshDemand12();
        var builder = Staged("b", new Vector2(6, 0));
        demand.Publish(builder, static _ => false);
        demand.UpdateOrigin(new Vector2(5, 0));
        Assert.Equal(1f, demand.NearestDistanceSquared("b"));

        builder.Clear();
        builder.Begin(default, 100f, 4_096f, Unbounded, Unbounded);
        Assert.True(builder.TryAdd(builder.SlotFor("b"), new Vector2(1_000, 0)));

        Assert.Equal(1f, demand.NearestDistanceSquared("b"));
    }

    [Fact]
    public void SlotsIgnoreCaseLikeTheDemand()
    {
        var builder = new ReferenceMeshDemandCensusBuilder12();
        builder.Begin(default, 100f, 4_096f, Unbounded, Unbounded);

        Assert.Equal(builder.SlotFor("A"), builder.SlotFor("a"));
        Assert.Equal(1, builder.SlotCount);
    }

    /// <summary>A census past either bound overflows and can never be published; nothing is silently dropped.</summary>
    [Fact]
    public void BoundsOverflowTheCensusAndPublicationRefusesIt()
    {
        var placements = new ReferenceMeshDemandCensusBuilder12();
        placements.Begin(default, 100f, 4_096f, 3, Unbounded);
        var slot = placements.SlotFor("a");
        Assert.True(placements.TryAdd(slot, Vector2.Zero));
        Assert.True(placements.TryAdd(slot, Vector2.One));
        Assert.True(placements.TryAdd(slot, Vector2.UnitX));
        Assert.False(placements.Overflowed);
        Assert.False(placements.TryAdd(slot, Vector2.UnitY));
        Assert.True(placements.Overflowed);
        var demand = Published("old", Vector2.Zero);
        var generation = demand.Generation;
        Assert.Throws<InvalidOperationException>(() => demand.Publish(placements, static _ => false));
        Assert.Equal(generation, demand.Generation);
        Assert.True(demand.Contains("old"));

        var keys = new ReferenceMeshDemandCensusBuilder12();
        keys.Begin(default, 100f, 4_096f, Unbounded, 2);
        Assert.True(keys.SlotFor("x") >= 0);
        Assert.True(keys.SlotFor("y") >= 0);
        Assert.Equal(-1, keys.SlotFor("z"));
        Assert.True(keys.Overflowed);
    }

    /// <summary>
    ///     The builder reuses its lists: after a 1,000-placement census, the publish-time Clear and the next Begin
    ///     (which clears again) keep the list, and a 900-placement census reuses it without growing. Before the fix
    ///     Begin's Clear ran with PlacementCount 0 and dropped every list (capacity 0 here).
    /// </summary>
    [Fact]
    public void ClearKeepsListsForTheNextCensus()
    {
        var builder = new ReferenceMeshDemandCensusBuilder12();
        builder.Begin(default, 100f, 4_096f, Unbounded, Unbounded);
        var slot = builder.SlotFor("large");
        for (var i = 0; i < 1_000; i++)
        {
            Assert.True(builder.TryAdd(slot, new Vector2(i, 0)));
        }
        var firstCapacity = builder.RetainedCapacity;
        builder.Clear();
        builder.Clear();
        builder.Begin(default, 100f, 4_096f, Unbounded, Unbounded);
        Assert.Equal(firstCapacity, builder.RetainedCapacity);
        slot = builder.SlotFor("next");
        for (var i = 0; i < 900; i++)
        {
            Assert.True(builder.TryAdd(slot, new Vector2(i, 0)));
        }

        Assert.Equal(firstCapacity, builder.RetainedCapacity);
    }

    /// <summary>After a large census and a small one, clearing the small one drops the large one's capacity.</summary>
    [Fact]
    public void ClearDropsListsLargerThanTwiceTheLastCensus()
    {
        var builder = new ReferenceMeshDemandCensusBuilder12();
        builder.Begin(default, 100f, 4_096f, Unbounded, Unbounded);
        var slot = builder.SlotFor("large");
        for (var i = 0; i < 1_000; i++)
        {
            Assert.True(builder.TryAdd(slot, new Vector2(i, 0)));
        }
        builder.Clear();
        builder.Begin(default, 100f, 4_096f, Unbounded, Unbounded);
        Assert.True(builder.RetainedCapacity >= 1_000);
        slot = builder.SlotFor("small");
        for (var i = 0; i < 10; i++)
        {
            Assert.True(builder.TryAdd(slot, new Vector2(i, 0)));
        }
        builder.Clear();

        Assert.InRange(builder.RetainedCapacity, 0, 2 * 10);
    }

    private static ReferenceMeshDemand12 Published(string key, Vector2 position)
    {
        var demand = new ReferenceMeshDemand12();
        demand.Begin(default, 100f);
        demand.Include(key, position);
        demand.Complete([]);
        return demand;
    }

    private static ReferenceMeshDemandCensusBuilder12 Staged(string key, Vector2 position)
    {
        var builder = new ReferenceMeshDemandCensusBuilder12();
        builder.Begin(default, 100f, 4_096f, Unbounded, Unbounded);
        Assert.True(builder.TryAdd(builder.SlotFor(key), position));
        return builder;
    }
}
