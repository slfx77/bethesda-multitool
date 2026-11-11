using BethesdaMultitool.Core.Rendering.Level2D;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.Level2D;

public sealed class Level2DSourceOwnerTests
{
    [Fact]
    public void ReplacementCanRenderWhilePreviousCleanupRemainsOwnedForRetry()
    {
        var failure = new IOException("old map close failed");
        var old = new Source(failure, failures: 1);
        var replacement = new Source();
        var owner = new Level2DSourceOwner();
        owner.Replace(old);
        owner.Replace(replacement);

        Assert.Equal(0, old.DisposeCount);
        Assert.Same(failure, Assert.Single(Assert.Throws<AggregateException>(owner.DisposeRetired).InnerExceptions));
        Assert.Same(replacement, owner.Current);
        Assert.NotNull(owner.Current!.Render(Level2DLayer.Floor));
        Assert.False(owner.IsEmpty);
        owner.DisposeRetired();
        Assert.Equal(2, old.DisposeCount);
        Assert.Equal(0, replacement.DisposeCount);
        owner.Dispose();
        Assert.True(owner.IsEmpty);
        Assert.Equal(1, replacement.DisposeCount);
    }

    [Fact]
    public void ClearAttemptsIndependentMapsAndRetainsOnlyFailedReleases()
    {
        var old = new Source(new IOException("old close"), failures: 2);
        var current = new Source();
        var owner = new Level2DSourceOwner();
        owner.Replace(old);
        owner.Replace(current);
        Assert.Throws<AggregateException>(owner.DisposeRetired);

        Assert.Throws<AggregateException>(owner.Dispose);
        Assert.Null(owner.Current);
        Assert.False(owner.IsEmpty);
        Assert.Equal(1, current.DisposeCount);

        owner.Dispose();
        owner.Dispose();
        Assert.True(owner.IsEmpty);
        Assert.Equal(3, old.DisposeCount);
        Assert.Equal(1, current.DisposeCount);
    }

    [Fact]
    public void SupersededLoadCleanupIsRetainedWithoutReplacingTheDisplayedMap()
    {
        var current = new Source();
        var discarded = new Source(new IOException("discard close"), failures: 1);
        var owner = new Level2DSourceOwner();
        owner.Replace(current);
        owner.Discard(discarded);
        Assert.Throws<AggregateException>(owner.DisposeRetired);
        Assert.Same(current, owner.Current);
        Assert.Equal(0, current.DisposeCount);

        owner.Dispose();
        Assert.True(owner.IsEmpty);
        Assert.Equal(2, discarded.DisposeCount);
        Assert.Equal(1, current.DisposeCount);
    }

    [Fact]
    public void ReusingTheCurrentMapDoesNotRetireItAndEmptyClearsAreIdempotent()
    {
        var current = new Source();
        var owner = new Level2DSourceOwner();
        owner.Replace(current);
        owner.Replace(current);
        owner.DisposeRetired();
        owner.Discard(null);
        Assert.Equal(0, current.DisposeCount);
        owner.Dispose();
        owner.Dispose();
        Assert.Equal(1, current.DisposeCount);
        Assert.True(owner.IsEmpty);
    }

    private sealed class Source(Exception? failure = null, int failures = 0) : ILevel2DSource, IDisposable
    {
        public int DisposeCount { get; private set; }
        public IReadOnlyList<Level2DLayer> Layers => [Level2DLayer.Floor];
        public string DisplayName => "Fixture map";
        public Level2DRender? Render(Level2DLayer layer) => new(1, 1, [1, 2, 3, 255]);
        public void Dispose()
        {
            DisposeCount++;
            if (DisposeCount <= failures)
                throw failure!;
        }
    }
}
