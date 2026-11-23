using System.Text;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>Checks the normal installer source route through records, world documents and model companions.</summary>
public sealed class ArenaInstallerInstallTests
{
    /// <summary>The same actual install markers route an extracted first volume and Disk 1 into all normal readers.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CompleteInstallerOpensRecordsMapsAndScene(bool image)
    {
        var token = TestContext.Current.CancellationToken;
        using var install = ArenaWorldTestData.CreateInstall();
        install.Write("TEMPLATE.DAT", Encoding.Latin1.GetBytes(ArenaDiscTestData.TemplateText));
        using var packed = new ArenaInstallerInstallFixture(install.Root);
        var path = image ? packed.Image : packed.Anchor;
        Assert.Equal(AnalysisFileType.ClassicGameData, FileTypeDetector.Detect(path));
        var plan = ExploreSourcePlanner.Create(path, token);
        Assert.Equal(ExploreAssetSourceKind.Archive, plan.AssetKind);
        Assert.Equal(path, plan.AnalysisPath);
        Assert.Equal(GameSourceKind.DiscInstall, plan.Resolution!.Kind);
        Assert.Equal(BethesdaGame.Arena, plan.Resolution.Game);
        using var assets = AssetBrowseSession.TryOpenGameArchive(path, cancellationToken: token);
        Assert.NotNull(assets);
        Assert.Equal(BethesdaGame.Arena, assets.Profile!.Game);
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
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, path);
        Assert.True(library.HasArchive);
        Assert.Equal(File.ReadAllBytes(Path.Combine(install.Root, "PAL.COL")), library.ReadLooseFile("PAL.COL"));
        Assert.Equal(File.ReadAllBytes(Path.Combine(install.Root, "START.MIF")), library.ReadLooseFile("START.MIF"));
    }

    /// <summary>Scene/model texture lookup uses that same authored directory and its nested GLOBAL.BSA.</summary>
    [Theory]
    [InlineData("PAL.COL")]
    [InlineData("FLOOR.IMG")]
    [InlineData("TEST.INF")]
    public async Task CompanionsResolveFromInstallerLikeInstalledTree(string name)
    {
        var token = TestContext.Current.CancellationToken;
        using var install = ArenaWorldTestData.CreateInstall();
        install.Write("TEMPLATE.DAT", Encoding.Latin1.GetBytes(ArenaDiscTestData.TemplateText));
        using var packed = new ArenaInstallerInstallFixture(install.Root);
        using var tree = ArenaLevelLibrary.Open(ArchiveReader.Opener, install.Root);
        await using var companions = ClassicModelCompanions.OpenDataRoots([packed.Anchor]);
        await using var source = new InMemoryAssetSource();
        var owner = new ModelSourceItem(source, source.Add("START.MIF", [0]));
        var found = Assert.Single(await companions.ResolveAsync(owner, name, token));
        await using var stream = await found.OpenReadAsync(token);
        using var bytes = new MemoryStream();
        await stream.CopyToAsync(bytes, token);
        Assert.Equal(tree.ReadFile(name, out _), bytes.ToArray());
    }

    /// <summary>A parseable installer without the game markers stays an archive, and cancellation stops planning.</summary>
    [Fact]
    public void MissingMarkersDoNotAdmitAnInstall()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-arena-install-missing-");
        try
        {
            var path = ArenaFloppyFixture.WriteImages(directory.FullName);
            Assert.Null(ClassicSourceProbe.TryDetectDiscInstall(path).Profile);
            Assert.Null(ExploreSourcePlanner.Create(path, TestContext.Current.CancellationToken).AnalysisPath);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            Assert.Throws<OperationCanceledException>(() => ExploreSourcePlanner.Create(path, cancellation.Token));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
