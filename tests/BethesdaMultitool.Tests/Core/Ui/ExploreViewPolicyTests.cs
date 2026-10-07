using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Ui;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Ui;

/// <summary>Separates classic maps and title-bar history ownership from the requested navigation label.</summary>
public sealed class ExploreViewPolicyTests
{
    /// <summary>The same Maps navigation has different owners for classic and plugin sources.</summary>
    [Fact]
    public void Maps_SelectTheSourceAppropriateRetainedPane()
    {
        Assert.True(ExploreViewPolicy.UsesClassicMaps(true, AnalysisFileType.ClassicGameData));
        Assert.True(ExploreViewPolicy.UsesClassicMaps(false, AnalysisFileType.Unknown));
        Assert.True(ExploreViewPolicy.UsesClassicMaps(false, AnalysisFileType.EsmFile));
        Assert.False(ExploreViewPolicy.UsesClassicMaps(true, AnalysisFileType.EsmFile));
        Assert.False(ExploreViewPolicy.UsesClassicMaps(true, AnalysisFileType.Minidump));
    }

    /// <summary>Recovery and Assets cannot alter or operate Explore's record-history buttons.</summary>
    [Fact]
    public void RecordHistory_BelongsOnlyToEffectiveDataPresentation()
    {
        Assert.True(ExploreViewPolicy.OwnsRecordNavigation(ExploreViewPolicy.DataPane));
        Assert.False(ExploreViewPolicy.OwnsRecordNavigation(ExploreViewPolicy.AssetsPane));
        Assert.False(ExploreViewPolicy.OwnsRecordNavigation("RecoveryFile"));
        Assert.False(ExploreViewPolicy.OwnsRecordNavigation("Explore"));
        Assert.False(ExploreViewPolicy.OwnsRecordNavigation(null));
    }
}
