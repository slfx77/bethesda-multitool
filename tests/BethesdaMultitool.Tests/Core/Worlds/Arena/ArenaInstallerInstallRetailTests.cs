using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>Opens the original v1.04 floppy release through the same public source route as Explore and CLI readers.</summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaInstallerInstallRetailTests
{
    /// <summary>Both the original Disk 1 image and its extracted first volume expose actual records and the starting map.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OriginalFloppyReleaseOpensAsAnInstall(bool image)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var path = image ? RealAssetPaths.Classics.ArenaFloppyImage(1)
            : RealAssetPaths.Classics.ArenaFloppyInstallerAnchor();
        Assert.SkipWhen(path is null, RealAssetPaths.SkipMessage("Arena v1.04 floppy installer"));
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(AnalysisFileType.ClassicGameData, FileTypeDetector.Detect(path));
        var plan = ExploreSourcePlanner.Create(path, token);
        // The plan names the fully qualified path. A sample root given with forward slashes (the root variable is
        // used as it was typed) reaches this test with mixed separators, which name the same file.
        Assert.Equal(Path.GetFullPath(path), plan.AnalysisPath);
        Assert.Equal(GameSourceKind.DiscInstall, plan.Resolution!.Kind);
        Assert.Equal(BethesdaGame.Arena, plan.Resolution.Game);
        var analysis = await ClassicGameAnalyzer.LoadAsync(path, token);
        Assert.Contains(analysis.Records.GenericRecords,
            static record => record.RecordType == ArenaRecordSource.TemplateRecordType);
        Assert.Contains(analysis.Records.GenericRecords,
            static record => record.RecordType == ArenaRecordSource.InfRecordType);
        await using var world = ArenaWorldSource.Open(path);
        var catalog = await world.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("arena/mif/START.MIF", out var entry));
        Assert.NotNull(await world.LoadMapAsync(entry!, token));
        var scene = await world.LoadSceneAsync(entry!, token);
        Assert.NotNull(scene);
        var model = await scene.Content!.LoadModelAsync(Assert.Single(scene.Instances).ModelKey, token);
        Assert.NotNull(model);
        Assert.NotEmpty(model.Images);
    }
}
