using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Games.Sources;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Verifies explicit source selection and bounded plugin discovery.</summary>
public sealed class ExploreSourcePlannerTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "explore-source-" + Guid.NewGuid().ToString("N"));

    public ExploreSourcePlannerTests() => Directory.CreateDirectory(_directory);

    [Fact]
    public async Task BattlespireDiscRootMountsVideosAlongsideTheInstallAssets()
    {
        var install = Path.Combine(_directory, "BATSpire");
        var data = Directory.CreateDirectory(Path.Combine(install, "GameData"));
        FakeInstall.Program(install, "GAME.EXE", ExecutableFormat.Mz);
        File.WriteAllBytes(Path.Combine(data.FullName, "3D.BS6"), [1]);
        File.WriteAllBytes(Path.Combine(data.FullName, "bsi.bsa"), [2]);
        File.WriteAllBytes(Path.Combine(data.FullName, "armor.3d"), [3]);
        var movies = Directory.CreateDirectory(Path.Combine(_directory, "ViDeOs"));
        File.WriteAllBytes(Path.Combine(movies.FullName, "ANCHORS.SMK"), [4]);
        File.WriteAllBytes(Path.Combine(_directory, "unrelated.txt"), [5]);
        var music = Directory.CreateDirectory(Path.Combine(install, "MUSIC"));
        File.WriteAllBytes(Path.Combine(music.FullName, "Track02.ogg"), [6]);

        var token = TestContext.Current.CancellationToken;
        var plan = ExploreSourcePlanner.Create(_directory, token);
        Assert.Equal(install, plan.AssetPath, ExploreSourcePlan.PathComparer);
        Assert.Equal(install, plan.AnalysisPath, ExploreSourcePlan.PathComparer);
        await using var source = BethesdaBrowseSource.Open(plan, cancellationToken: token);
        Assert.Equal(BethesdaGame.Battlespire, source.Session.Profile?.Game);
        Assert.Equal([3], source.Session.FileSystem.TryReadAllBytes("armor.3d"));
        Assert.Equal([4], source.Session.FileSystem.TryReadAllBytes(@"videos\ANCHORS.SMK"));
        Assert.False(source.Session.FileSystem.Exists("unrelated.txt"));
        var folder = Assert.Single(source.Session.Root.Children, node => node.Name == "videos");
        Assert.Equal(AssetNodeKind.Video, Assert.Single(folder.Children).Kind);
        Assert.Equal([6], source.Session.FileSystem.TryReadAllBytes(@"music\Track02.ogg"));
    }

    /// <summary>
    ///     A sound bank selected inside its install lists its own numbered sounds, not the install's tree, and the
    ///     records stay the install's. Any other archive of the install still opens the whole install.
    /// </summary>
    [Fact]
    public async Task SoundBankOpensByItselfAndKeepsTheInstallRecordSource()
    {
        var install = Path.Combine(_directory, "BATSpire");
        var data = Directory.CreateDirectory(Path.Combine(install, "GameData"));
        FakeInstall.Program(install, "GAME.EXE", ExecutableFormat.Mz);
        var token = TestContext.Current.CancellationToken;
        var bank = Path.Combine(data.FullName, "SPIRE.SND");
        await File.WriteAllBytesAsync(Path.Combine(data.FullName, "3D.BS6"), [1], token);
        await File.WriteAllBytesAsync(Path.Combine(data.FullName, "armor.3d"), [3], token);
        await File.WriteAllBytesAsync(Path.Combine(data.FullName, "BSI.BSA"),
            DaggerfallSoundFileTests.Archive((1, [7])), token);
        await File.WriteAllBytesAsync(bank, DaggerfallSoundFileTests.Archive((2, [7]), (505, [8, 9])), token);

        var plan = ExploreSourcePlanner.Create(bank, token);
        Assert.Equal((ExploreAssetSourceKind.Archive, bank), (plan.AssetKind, plan.AssetPath));
        Assert.Equal(BethesdaGame.Battlespire, plan.Resolution?.Game);
        await using var selected = BethesdaBrowseSource.Open(plan, cancellationToken: token);
        Assert.Equal([8, 9], selected.Session.FileSystem.TryReadAllBytes("505"));
        Assert.False(selected.Session.FileSystem.Exists("armor.3d"));

        Assert.Equal(ExploreAssetSourceKind.Folder,
            ExploreSourcePlanner.Create(Path.Combine(data.FullName, "BSI.BSA"), token).AssetKind);
    }

    /// <summary>The explicitly opened Dawnstar container and the loose installation can hold different bytes with the same name.</summary>
    [Fact]
    public async Task DawnstarLumpKeepsItsOwnAssetBytesAndTheInstallRecordSource()
    {
        File.WriteAllBytes(Path.Combine(_directory, "ESGame.class"), []);
        byte[] lump = [.. "-tile-"u8, 0, 0, 0, 12, 0, 1, 7];
        var imageLump = Path.Combine(_directory, "imgfiles.lmp");
        await File.WriteAllBytesAsync(imageLump, lump, TestContext.Current.CancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(_directory, "datfiles.lmp"), lump, TestContext.Current.CancellationToken);
        File.WriteAllBytes(Path.Combine(_directory, "tile"), [9]);

        var token = TestContext.Current.CancellationToken;
        var plan = ExploreSourcePlanner.Create(imageLump, token);
        Assert.Equal(ExploreAssetSourceKind.Archive, plan.AssetKind);
        Assert.Equal(imageLump, plan.AnalysisPath);
        Assert.Equal(BethesdaGame.Dawnstar, plan.Resolution?.Game);
        await using var selected = BethesdaBrowseSource.Open(plan, cancellationToken: token);
        Assert.Equal((byte)7, Assert.Single(selected.Session.FileSystem.TryReadAllBytes("tile")!));

        var root = ExploreSourcePlanner.Create(_directory, token);
        await using var install = BethesdaBrowseSource.Open(root, cancellationToken: token);
        Assert.Equal((byte)9, Assert.Single(install.Session.FileSystem.TryReadAllBytes("tile")!));
    }

    /// <summary>A sole immediate plugin can populate Data without a second picker.</summary>
    [Fact]
    public void FolderWithOnePlugin_SelectsItAndMountsDataDirectory()
    {
        var plugin = WritePlugin("primary.esm");
        var plan = ExploreSourcePlanner.Create(_directory, TestContext.Current.CancellationToken);
        Assert.Equal(plugin, plan.AnalysisPath);
        Assert.Equal(ExploreAssetSourceKind.DataDirectory, plan.AssetKind);
        Assert.Equal(AnalysisFileType.EsmFile, plan.AnalysisType);
    }

    /// <summary>Multiple candidates remain an explicit choice rather than a guessed load order.</summary>
    [Fact]
    public void MultiplePlugins_DoNotChooseOrMergeCandidates()
    {
        WritePlugin("z.esp");
        var first = WritePlugin("a.esm");
        var plan = ExploreSourcePlanner.Create(_directory, TestContext.Current.CancellationToken);
        Assert.Null(plan.AnalysisPath);
        Assert.Equal(2, plan.RecordCandidates.Count);
        Assert.Equal(first, plan.RecordCandidates[0]);
    }

    /// <summary>An explicitly opened plugin wins even beside other plugins.</summary>
    [Fact]
    public void ExplicitPlugin_RetainsSelection()
    {
        WritePlugin("a.esm");
        var selected = WritePlugin("selected.esp");
        var plan = ExploreSourcePlanner.Create(selected, TestContext.Current.CancellationToken);
        Assert.Equal(selected, plan.AnalysisPath);
        Assert.Equal(_directory, plan.AssetPath);
    }

    /// <summary>A game root resolves its immediate Data directory without scanning unrelated trees.</summary>
    [Fact]
    public void GameRoot_UsesDataChildButIgnoresDeeperPlugins()
    {
        Directory.CreateDirectory(Path.Combine(_directory, "Data"));
        var plugin = WritePlugin(Path.Combine("Data", "primary.ESM"));
        Directory.CreateDirectory(Path.Combine(_directory, "unrelated"));
        WritePlugin(Path.Combine("unrelated", "other.esm"));
        var plan = ExploreSourcePlanner.Create(_directory, TestContext.Current.CancellationToken);
        Assert.Equal(plugin, plan.AnalysisPath);
        Assert.Single(plan.RecordCandidates);
        Assert.Equal(Path.Combine(_directory, "Data"), plan.AssetPath);
    }

    /// <summary>Plugin-looking files without a plugin header cannot become the primary source.</summary>
    [Fact]
    public void UnsupportedPluginHeader_LeavesAssetOnlySource()
    {
        File.WriteAllText(Path.Combine(_directory, "invalid.esm"), "not a plugin");
        var plan = ExploreSourcePlanner.Create(_directory, TestContext.Current.CancellationToken);
        Assert.Null(plan.AnalysisPath);
        Assert.Empty(plan.RecordCandidates);
        Assert.Equal(ExploreAssetSourceKind.Folder, plan.AssetKind);
    }

    /// <summary>Choosing a dump opens its recovered assets and records together.</summary>
    [Fact]
    public void DumpSelection_PreservesTheExplicitFile()
    {
        var path = Path.Combine(_directory, "capture.dmp");
        File.WriteAllBytes(path, "MDMP"u8.ToArray());
        var plan = ExploreSourcePlanner.Create(path, TestContext.Current.CancellationToken);
        Assert.Equal(path, plan.AnalysisPath);
        Assert.Equal(AnalysisFileType.Minidump, plan.AnalysisType);
        Assert.Equal(path, plan.AssetPath);
        Assert.Equal(ExploreAssetSourceKind.MemoryDump, plan.AssetKind);
    }

    /// <summary>Canceled requests stop before probing a source.</summary>
    [Fact]
    public void CanceledRequest_DoesNotPublishAPlan()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => ExploreSourcePlanner.Create(_directory, cancellation.Token));
    }

    /// <summary>A reload retains an explicitly selected primary among multiple candidates and the existing ordering.</summary>
    [Fact]
    public void SameSourceReload_RetainsPrimaryAndLoadOrder()
    {
        WritePlugin("a.esm");
        var selected = WritePlugin("selected.esp");
        var initial = ExploreSourcePlanner.Create(_directory, TestContext.Current.CancellationToken);
        var previous = initial with { AnalysisPath = selected, AnalysisType = AnalysisFileType.EsmFile };
        var candidate = ExploreSourcePlanner.Create(_directory + Path.DirectorySeparatorChar,
            TestContext.Current.CancellationToken);
        var replacement = ExploreSourcePlanner.PlanReplacement(previous, candidate);
        Assert.Equal(selected, replacement.Plan.AnalysisPath);
        Assert.True(replacement.PreserveLoadOrder);
        Assert.False(replacement.IsInitialSource);
        Assert.Null(candidate.AnalysisPath);
    }

    /// <summary>Opening another source cannot inherit the first source's explicit primary or supplementary selection.</summary>
    [Fact]
    public void DifferentSource_DoesNotCarryCurrentChoices()
    {
        var primary = WritePlugin("primary.esm");
        var previous = ExploreSourcePlanner.Create(_directory, TestContext.Current.CancellationToken);
        var nextPath = Directory.CreateDirectory(Path.Combine(_directory, "next")).FullName;
        var candidate = ExploreSourcePlanner.Create(nextPath, TestContext.Current.CancellationToken);
        var replacement = ExploreSourcePlanner.PlanReplacement(previous, candidate);
        Assert.Equal(primary, previous.AnalysisPath);
        Assert.Null(replacement.Plan.AnalysisPath);
        Assert.False(replacement.PreserveLoadOrder);
        Assert.False(replacement.IsInitialSource);
    }

    /// <summary>A removed primary does not survive discovery, while the same-source ordering policy remains explicit.</summary>
    [Fact]
    public void MissingPrimary_IsNotResurrected_AndFirstOpenIsIndependent()
    {
        var primary = WritePlugin("primary.esm");
        var previous = ExploreSourcePlanner.Create(_directory, TestContext.Current.CancellationToken);
        File.Delete(primary);
        var candidate = ExploreSourcePlanner.Create(_directory, TestContext.Current.CancellationToken);
        var reload = ExploreSourcePlanner.PlanReplacement(previous, candidate);
        Assert.Null(reload.Plan.AnalysisPath);
        Assert.True(reload.PreserveLoadOrder);
        var first = ExploreSourcePlanner.PlanReplacement(null, candidate);
        Assert.True(first.IsInitialSource);
        Assert.False(first.PreserveLoadOrder);
    }

    /// <summary>The Arena wrapper opens the child as an identified game, not an anonymous folder.</summary>
    [Theory]
    [InlineData("ARENA")]
    [InlineData("arena")]
    public async Task ArenaWrapper_UsesTheDetectedChildForAssetsAndWorlds(string childName)
    {
        var install = WriteArenaMarkers(childName);
        File.WriteAllText(Path.Combine(install, "START.MIF"), "map fixture");
        var plan = ExploreSourcePlanner.Create(_directory, TestContext.Current.CancellationToken);
        Assert.Equal(_directory, plan.SourcePath);
        Assert.Equal(install, plan.AssetPath, ignoreCase: true);
        Assert.Equal(install, plan.AnalysisPath, ignoreCase: true);
        Assert.Equal(ExploreAssetSourceKind.Folder, plan.AssetKind);
        Assert.Equal(AnalysisFileType.ClassicGameData, plan.AnalysisType);
        Assert.Empty(plan.RecordCandidates);

        await using var browse = BethesdaBrowseSource.Open(plan);
        Assert.Equal(BethesdaGame.Arena, browse.Session.Profile?.Game);
        Assert.Equal(install, browse.Session.SourcePath, ignoreCase: true);
        Assert.True(browse.Session.FileSystem.Exists("START.MIF"));
        Assert.False(browse.Session.FileSystem.Exists(childName + "/START.MIF"));
        await using var world = ClassicWorldAdapters.TryOpen(browse.Session.Profile, browse.Session.SourcePath, 1);
        Assert.NotNull(world);
        Assert.True(world.OffersScenes);
        Assert.Equal(install, world.InstallRoot, ignoreCase: true);
        Assert.Equal("arena/mif/START.MIF", world.EntryForAsset("START.MIF"));
    }

    /// <summary>An exact install remains the selected game even if it contains another ARENA folder.</summary>
    [Fact]
    public void ArenaDirectRoot_IsNotRedirectedToItsChild()
    {
        WriteArenaMarkers(string.Empty);
        WriteArenaMarkers("ARENA");
        var plan = ExploreSourcePlanner.Create(_directory, TestContext.Current.CancellationToken);
        Assert.Equal(_directory, plan.SourcePath);
        Assert.Equal(_directory, plan.AssetPath);
        Assert.Equal(_directory, plan.AnalysisPath);
        Assert.Equal(AnalysisFileType.ClassicGameData, plan.AnalysisType);
    }

    /// <summary>A name alone, or an install in an arbitrary descendant, does not select a game.</summary>
    [Theory]
    [InlineData("ARENA", false)]
    [InlineData("other", true)]
    [InlineData("other/ARENA", true)]
    public void ArenaWrapper_RequiresCompleteMarkersInTheImmediateNamedChild(string child, bool complete)
    {
        var install = WriteArenaMarkers(child);
        if (!complete) File.Delete(Path.Combine(install, "TEMPLATE.DAT"));
        var plan = ExploreSourcePlanner.Create(_directory, TestContext.Current.CancellationToken);
        Assert.Equal(_directory, plan.AssetPath);
        Assert.Null(plan.AnalysisPath);
        Assert.Equal(AnalysisFileType.Unknown, plan.AnalysisType);
    }

    /// <summary>Plugins at either existing discovery location retain precedence and their explicit-choice requirement.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ArenaWrapper_DoesNotResolveAnAmbiguousPluginFolder(bool inData)
    {
        WriteArenaMarkers("ARENA");
        var pluginDirectory = inData ? Directory.CreateDirectory(Path.Combine(_directory, "Data")).FullName : _directory;
        File.WriteAllBytes(Path.Combine(pluginDirectory, "one.esm"), "TES4"u8.ToArray());
        File.WriteAllBytes(Path.Combine(pluginDirectory, "two.esm"), "TES4"u8.ToArray());
        var plan = ExploreSourcePlanner.Create(_directory, TestContext.Current.CancellationToken);
        Assert.Equal(pluginDirectory, plan.AssetPath);
        Assert.Equal(ExploreAssetSourceKind.DataDirectory, plan.AssetKind);
        Assert.Equal(2, plan.RecordCandidates.Count);
        Assert.Null(plan.AnalysisPath);
    }

    /// <summary>
    ///     A game's program opens its data folder with the game's master as the primary, which the resolution names.
    ///     The near miss is today's plan: an unknown file, opened as an archive that fails on "MZ".
    /// </summary>
    [Fact]
    public void GamesProgram_OpensItsDataFolderWithTheMaster()
    {
        var program = FakeInstall.Program(_directory, "FalloutNV.exe", ExecutableFormat.Mz);
        var master = FakeInstall.Master(_directory, @"Data\FalloutNV.esm", BethesdaGame.FalloutNewVegas);
        FakeInstall.Master(_directory, @"Data\DeadMoney.esm", BethesdaGame.FalloutNewVegas);

        var plan = ExploreSourcePlanner.Create(program, TestContext.Current.CancellationToken);

        Assert.Equal(program, plan.SourcePath);
        Assert.Equal(Path.Combine(_directory, "Data"), plan.AssetPath);
        Assert.Equal(ExploreAssetSourceKind.DataDirectory, plan.AssetKind);
        Assert.Equal(master, plan.AnalysisPath);
        Assert.Equal(AnalysisFileType.EsmFile, plan.AnalysisType);
        Assert.Equal(2, plan.RecordCandidates.Count);
        Assert.Equal(GameSourceKind.Install, plan.Resolution?.Kind);
        Assert.Equal(GameSourcePlatform.Pc, plan.Resolution?.Platform);
    }

    /// <summary>
    ///     A program no data confirms opens nothing new: today's archive plan of the program itself, carrying the
    ///     resolution whose sentence says what was looked for. This replaces the design's D6 (open the program's own
    ///     folder as plain files), the near miss here: a folder plan would make Explore list a whole drive for
    ///     D:\setup.exe.
    /// </summary>
    [Fact]
    public void UnplacedProgram_OpensNothingAndCarriesTheSentence()
    {
        var tool = Directory.CreateDirectory(Path.Combine(_directory, "tool")).FullName;
        var program = FakeInstall.Program(tool, "notes.exe", ExecutableFormat.Mz);

        var plan = ExploreSourcePlanner.Create(program, TestContext.Current.CancellationToken);

        Assert.Equal(program, plan.SourcePath);
        Assert.Equal(program, plan.AssetPath);
        Assert.Equal(ExploreAssetSourceKind.Archive, plan.AssetKind);
        Assert.Null(plan.AnalysisPath);
        Assert.Equal(AnalysisFileType.Unknown, plan.AnalysisType);
        Assert.Equal(GameSourceKind.Unknown, plan.Resolution?.Kind);
        Assert.Equal(GameSourceInput.Executable, plan.Resolution?.Input);
    }

    /// <summary>
    ///     A text file named like a program is no program: today's archive plan, with no resolution, even beside the
    ///     game's data. The near miss is a program found by its name.
    /// </summary>
    [Fact]
    public void TextNamedLikeAProgram_KeepsTodaysArchivePlan()
    {
        var fake = Path.Combine(_directory, "FalloutNV.exe");
        File.WriteAllText(fake, "hello");
        FakeInstall.Master(_directory, @"Data\FalloutNV.esm", BethesdaGame.FalloutNewVegas);

        var plan = ExploreSourcePlanner.Create(fake, TestContext.Current.CancellationToken);

        Assert.Equal(fake, plan.AssetPath);
        Assert.Equal(ExploreAssetSourceKind.Archive, plan.AssetKind);
        Assert.Null(plan.AnalysisPath);
        Assert.Null(plan.Resolution);
    }

    /// <summary>
    ///     A Data folder of the game's master beside its DLC selects the master (D4), where it was an explicit choice
    ///     before; plugins that are no game's master stay that choice (MultiplePlugins_DoNotChooseOrMergeCandidates).
    /// </summary>
    [Fact]
    public void MasterBesideItsDlc_IsThePrimary()
    {
        var master = FakeInstall.Master(_directory, "FalloutNV.esm", BethesdaGame.FalloutNewVegas);
        FakeInstall.Master(_directory, "DeadMoney.esm", BethesdaGame.FalloutNewVegas);

        var plan = ExploreSourcePlanner.Create(_directory, TestContext.Current.CancellationToken);

        Assert.Equal(master, plan.AnalysisPath);
        Assert.Equal(AnalysisFileType.EsmFile, plan.AnalysisType);
        Assert.Equal(2, plan.RecordCandidates.Count);
        Assert.Equal(ExploreAssetSourceKind.DataDirectory, plan.AssetKind);
    }

    /// <summary>
    ///     A disc image of a classic game whose readers need a folder stays a plain archive, now with no record source
    ///     and the resolution naming the game, so the records pane states the sentence instead of the analyzer's
    ///     refusal.
    /// </summary>
    [Fact]
    public void RefusedClassicDiscImage_IsAnArchiveWithoutRecords()
    {
        var image = Path.Combine(_directory, "disc.iso");
        File.WriteAllBytes(image, BosLevelSceneDiscFixture.Build(new Dictionary<string, byte[]>
        {
            ["ARENA2/ARCH3D.BSA"] = [0, 1, 2, 3],
            ["ARENA2/MAPS.BSA"] = [4, 5, 6, 7]
        }));

        var plan = ExploreSourcePlanner.Create(image, TestContext.Current.CancellationToken);

        Assert.Equal(image, plan.AssetPath);
        Assert.Equal(ExploreAssetSourceKind.Archive, plan.AssetKind);
        Assert.Null(plan.AnalysisPath);
        Assert.Equal(AnalysisFileType.Unknown, plan.AnalysisType);
        Assert.Equal(GameSourceKind.DiscImage, plan.Resolution?.Kind);
        Assert.Equal(BethesdaGame.Daggerfall, plan.Resolution?.Game);
    }

    private string WriteArenaMarkers(string relativeDirectory)
    {
        var install = Directory.CreateDirectory(Path.Combine(_directory,
            relativeDirectory.Replace('/', Path.DirectorySeparatorChar))).FullName;
        // Identity probes use markers; the private mount tolerates an unreadable archive layer.
        File.WriteAllBytes(Path.Combine(install, "GLOBAL.BSA"), [0x01]);
        File.WriteAllBytes(Path.Combine(install, "TEMPLATE.DAT"), [0x02]);
        return install;
    }

    private string WritePlugin(string name)
    {
        var path = Path.Combine(_directory, name);
        File.WriteAllBytes(path, "TES4"u8.ToArray());
        return path;
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);
}
