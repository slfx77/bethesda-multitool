using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The Actors tab's thumbnail cache reports under its own diagnostics row; the asset browser's row keeps the name it
///     has always had, so the existing counters and memory-pressure history are unchanged.
/// </summary>
public sealed class ThumbnailCacheObservationNameTests
{
    /// <summary>Two browsers' observations are two named rows, and each retires its own.</summary>
    [Fact]
    public void EachBrowserReportsUnderItsOwnRow()
    {
        var registry = new ResourceRegistry();
        var assets = new ThumbnailCacheObservation(registry);
        var actors = new ThumbnailCacheObservation(registry, "ActorGalleryThumbnails");

        var rows = registry.GetSnapshot().Select(row => row.DisplayName).Order(StringComparer.Ordinal).ToArray();

        Assert.Equal(2, rows.Length);
        Assert.Equal("ActorGalleryThumbnails", rows[0]);
        Assert.Equal("AssetBrowserThumbnails", rows[1]);
        Assert.Equal(ThumbnailCacheObservation.AssetBrowserResourceName, assets.ResourceName);
        Assert.Equal("ActorGalleryThumbnails", actors.ResourceName);
        assets.CompleteBrowserRetirement();
        actors.CompleteBrowserRetirement();
        Assert.Empty(registry.GetSnapshot());
    }

    /// <summary>A blank row name would be indistinguishable in diagnostics.</summary>
    [Fact]
    public void ABlankNameIsRejected()
    {
        Assert.Throws<ArgumentException>(() => new ThumbnailCacheObservation(new ResourceRegistry(), " "));
    }
}
