using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Tests.Core.Formats.VanBuren;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Games;

/// <summary>
///     Van Buren's install detection over a synthetic tree (<see cref="VanBurenSyntheticInstall" />): the three markers
///     are conjunctive, the program is optional, the folder, its string table and its program open the install, and the
///     <c>.grp</c> archives keep the archive route Explore's Maps card needs (data\Maps.grp opened by itself).
/// </summary>
public sealed class VanBurenInstallDetectionTests : IDisposable
{
    private static readonly string[] OneString = ["Single Player"];

    private readonly string _root = Directory.CreateTempSubdirectory("bmt-vanburen-detect-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_root, true);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Install()
    {
        return VanBurenSyntheticInstall.Write(Path.Combine(_root, "install"), OneString, []);
    }

    /// <summary>The whole tree is Van Buren; it still is without F3.exe, the program being no marker.</summary>
    [Fact]
    public void TheTree_IsVanBuren_WithOrWithoutItsProgram()
    {
        var root = Install();
        Assert.Equal(BethesdaGame.VanBuren, ClassicGameLocator.DetectFromDirectory(root)?.Game);

        File.Delete(Path.Combine(root, "F3.exe"));
        Assert.Equal(BethesdaGame.VanBuren, ClassicGameLocator.DetectFromDirectory(root)?.Game);
    }

    /// <summary>
    ///     ⚑ Each marker is required: a tree missing any one of resource.rht, English.stf or data\_CRT.grp is no
    ///     install, so a stray string table or index elsewhere claims nothing.
    /// </summary>
    [Theory]
    [InlineData("resource.rht")]
    [InlineData("English.stf")]
    [InlineData(@"data\_CRT.grp")]
    public void ATreeMissingOneMarker_IsNoInstall(string marker)
    {
        ArgumentNullException.ThrowIfNull(marker);
        var root = Install();
        File.Delete(Path.Combine(root, marker.Replace('\\', Path.DirectorySeparatorChar)));

        Assert.Null(ClassicGameLocator.DetectFromDirectory(root));
    }

    /// <summary>
    ///     ⚑ The folder and English.stf open as the install; data\Maps.grp and data\_CRT.grp stay files no classic
    ///     detector claims, so Explore keeps opening them as archives. Near misses: an archive glob over data\*.grp, or
    ///     _CRT.grp as an ordinary marker, would make both classic data and close the .EMAP route.
    /// </summary>
    [Fact]
    public void TheFolderAndItsStringTableOpenTheInstall_ButItsArchivesKeepTheirRoute()
    {
        var root = Install();

        Assert.Equal(AnalysisFileType.ClassicGameData, FileTypeDetector.Detect(root));
        Assert.Equal(AnalysisFileType.ClassicGameData, FileTypeDetector.Detect(Path.Combine(root, "English.stf")));
        Assert.Equal(AnalysisFileType.Unknown, FileTypeDetector.Detect(Path.Combine(root, "data", "Maps.grp")));
        Assert.Equal(AnalysisFileType.Unknown, FileTypeDetector.Detect(Path.Combine(root, "data", "_CRT.grp")));
    }

    /// <summary>
    ///     ⚑ Explore's own route: data\Maps.grp and data\_CRT.grp plan as the ARCHIVE they are (the .EMAP Map Viewer
    ///     card needs that), with no record source; the folder, English.stf and F3.exe plan a FOLDER rooted at the
    ///     install with its classic records. Near miss: a .grp that detected as classic data would plan the install
    ///     folder.
    /// </summary>
    [Fact]
    public void ExplorePlans_TheInstallAsAFolder_AndItsArchivesAsArchives()
    {
        var root = Install();

        string[] archives = [Path.Combine(root, "data", "Maps.grp"), Path.Combine(root, "data", "_CRT.grp")];
        foreach (var archive in archives)
        {
            var plan = ExploreSourcePlanner.Create(archive, Token);
            Assert.Equal(ExploreAssetSourceKind.Archive, plan.AssetKind);
            Assert.Equal(archive, plan.AssetPath);
            Assert.Equal(AnalysisFileType.Unknown, plan.AnalysisType);
        }

        string[] installs = [root, Path.Combine(root, "English.stf"), Path.Combine(root, "F3.exe")];
        foreach (var opened in installs)
        {
            var plan = ExploreSourcePlanner.Create(opened, Token);
            Assert.Equal(ExploreAssetSourceKind.Folder, plan.AssetKind);
            Assert.Equal(root, plan.AssetPath);
            Assert.Equal(AnalysisFileType.ClassicGameData, plan.AnalysisType);
            Assert.NotNull(plan.AnalysisPath);
            Assert.Equal(BethesdaGame.VanBuren, plan.Resolution?.Game);
        }
    }

    /// <summary>
    ///     F3.exe places the install by its layout row and the data confirms it: an Install of Van Buren on PC rooted
    ///     at the folder, as the folder itself resolves. Near miss: no row, and the program opens nothing.
    /// </summary>
    [Fact]
    public void TheProgramAndTheFolder_ResolveToTheInstall()
    {
        var root = Install();

        var byProgram = GameSourceResolver.ResolveExecutable(Path.Combine(root, "F3.exe"), ExecutableFormat.Mz, Token);
        var byFolder = GameSourceResolver.ResolveFolder(root, Token);

        foreach (var resolution in new[] { byProgram, byFolder })
        {
            Assert.Equal(GameSourceKind.Install, resolution.Kind);
            Assert.Equal(BethesdaGame.VanBuren, resolution.Game);
            Assert.Equal(GameSourcePlatform.Pc, resolution.Platform);
            Assert.Equal(root, resolution.InstallRoot);
        }
    }

    /// <summary>
    ///     The profile: no plugin stream, the three markers, _CRT.grp identifying only, no archive mounted.
    /// </summary>
    [Fact]
    public void TheProfile_DeclaresTheMarkersAndMountsNoArchive()
    {
        var profile = GameProfiles.For(BethesdaGame.VanBuren);

        Assert.Equal(BethesdaGame.VanBuren, profile.Game);
        Assert.False(profile.HasPluginRecordStream);
        Assert.Equal(["resource.rht", "English.stf", @"data\_CRT.grp"], profile.InstallMarkers);
        Assert.Equal([@"data\_CRT.grp"], profile.ClassicMarkerOnlyFiles);
        Assert.Empty(profile.ClassicArchiveGlobs);
        Assert.Equal(string.Empty, profile.ClassicLooseRoot);
    }
}
