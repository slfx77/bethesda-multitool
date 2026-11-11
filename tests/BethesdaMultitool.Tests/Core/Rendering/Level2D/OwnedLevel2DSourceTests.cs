using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Tests.Core.Vfs;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.Level2D;

public sealed class OwnedLevel2DSourceTests
{
    [Fact]
    public void ResourceRemainsOpenForRenderingAndIsReleasedOnceWithThePreview()
    {
        var resource = new TrackingResource();
        var inner = new StubSource(resource);
        var source = Assert.IsType<OwnedLevel2DSource>(OwnedLevel2DSource.Create(resource, () => inner, UnexpectedRetirement));

        Assert.Equal(0, resource.DisposeCount);
        var render = Assert.NotNull(source.Render(Level2DLayer.Floor));
        Assert.Equal(new byte[] { 1, 2, 3, 255 }, render.Rgba);

        source.Dispose();
        source.Dispose();

        Assert.Equal(1, inner.DisposeCount);
        Assert.Equal(1, resource.DisposeCount);
        Assert.Throws<ObjectDisposedException>(() => source.Render(Level2DLayer.Floor));
    }

    [Fact]
    public void FailedInnerDisposalRetainsItsPrerequisiteUntilRetrySucceeds()
    {
        var resource = new TrackingResource();
        var failure = new InvalidOperationException("source disposal failed");
        var inner = new StubSource(resource, failure, failures: 1);
        var source = Assert.IsType<OwnedLevel2DSource>(OwnedLevel2DSource.Create(resource, () => inner, UnexpectedRetirement));

        var actual = Assert.Throws<AggregateException>(source.Dispose);
        Assert.Same(failure, Assert.Single(actual.InnerExceptions));
        Assert.Equal(0, resource.DisposeCount);
        Assert.Throws<ObjectDisposedException>(() => source.Render(Level2DLayer.Floor));
        source.Dispose();
        source.Dispose();

        Assert.Equal(2, inner.DisposeCount);
        Assert.Equal(1, resource.DisposeCount);
    }

    [Fact]
    public void FailedResourceDisposalRemainsRetryableWithoutDisposingTheInnerAgain()
    {
        var failure = new IOException("archive close failed");
        var resource = new TrackingResource(failure);
        var inner = new StubSource(resource);
        var source = Assert.IsType<OwnedLevel2DSource>(OwnedLevel2DSource.Create(resource, () => inner, UnexpectedRetirement));

        var actual = Assert.Throws<AggregateException>(source.Dispose);
        Assert.Same(failure, Assert.Single(actual.InnerExceptions));
        Assert.Throws<ObjectDisposedException>(() => source.Render(Level2DLayer.Floor));
        source.Dispose();
        source.Dispose();

        Assert.Equal(1, inner.DisposeCount);
        Assert.Equal(2, resource.DisposeCount);
    }

    [Fact]
    public void FailedOpenReleasesTheResource()
    {
        var resource = new TrackingResource();

        var source = OwnedLevel2DSource.Create(resource, () => null, UnexpectedRetirement);

        Assert.Null(source);
        Assert.Equal(1, resource.DisposeCount);
    }

    [Fact]
    public void ThrowingOpenReleasesTheResourceAndPreservesTheFailure()
    {
        var resource = new TrackingResource();
        var failure = new InvalidDataException("malformed map");

        var actual = Assert.Throws<InvalidDataException>(() =>
            OwnedLevel2DSource.Create(resource, () => throw failure, UnexpectedRetirement));

        Assert.Same(failure, actual);
        Assert.Equal(1, resource.DisposeCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FailedOpeningCleanupRemainsWithTheSessionAndPreservesBothFailures(bool openingThrows)
    {
        var filesystem = new RetirementFilesystem();
        var session = new AssetBrowseSession(filesystem, "map", "map", AssetTreeBuilder.Build(filesystem, "map"));
        var openFailure = new InvalidDataException("malformed private map");
        var cleanupFailure = new IOException("private mount close failed");
        var resource = new TrackingResource(cleanupFailure, failures: 2);

        var actual = Assert.Throws<AggregateException>(() => OwnedLevel2DSource.Create(resource,
            () => openingThrows ? throw openFailure : null, session.RetainFailedPreviewCleanup));

        Assert.Equal(openingThrows ? 2 : 1, actual.InnerExceptions.Count);
        if (openingThrows) Assert.Same(openFailure, actual.InnerExceptions[0]);
        Assert.Same(cleanupFailure, actual.InnerExceptions[^1]);
        Assert.Equal(1, resource.DisposeCount);
        Assert.Equal(0, filesystem.Attempts);

        var retry = Assert.Throws<AggregateException>(session.Dispose);
        Assert.Same(cleanupFailure, Assert.Single(retry.InnerExceptions));
        Assert.Equal(2, resource.DisposeCount);
        Assert.Equal(0, filesystem.Attempts);
        Assert.Throws<ObjectDisposedException>(() => session.FileSystem);

        session.Dispose();
        session.Dispose();
        Assert.Equal(3, resource.DisposeCount);
        Assert.Equal(1, filesystem.Attempts);
    }

    private static void UnexpectedRetirement(IDisposable resource) => Assert.Fail("No failed opening cleanup was expected.");

    private sealed class TrackingResource(Exception? firstFailure = null, int failures = 1) : IDisposable
    {
        public int DisposeCount { get; private set; }

        public void Dispose()
        {
            DisposeCount++;
            if (DisposeCount <= failures && firstFailure is not null)
                throw firstFailure;
        }
    }

    private sealed class StubSource(TrackingResource resource, Exception? disposeFailure = null, int failures = 0)
        : ILevel2DSource, IDisposable
    {
        public int DisposeCount { get; private set; }

        public IReadOnlyList<Level2DLayer> Layers => [Level2DLayer.Floor];

        public string DisplayName => "Synthetic map";

        public Level2DRender? Render(Level2DLayer layer)
        {
            ObjectDisposedException.ThrowIf(resource.DisposeCount != 0, resource);
            return new Level2DRender(1, 1, [1, 2, 3, 255]);
        }

        public void Dispose()
        {
            DisposeCount++;
            if (disposeFailure is not null && DisposeCount <= failures)
            {
#pragma warning disable S3877 // Deliberately failing cleanup verifies retained dependency ordering and retry.
                throw disposeFailure;
#pragma warning restore S3877
            }
        }
    }
}
