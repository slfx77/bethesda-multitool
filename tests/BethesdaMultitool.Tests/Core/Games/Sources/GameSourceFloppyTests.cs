using System.Globalization;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Games.Sources;

/// <summary>
///     What the resolver and Explore's planner make of a floppy image (OPEN-IMA), on the synthetic three-disk Arena
///     release of <see cref="ArenaFloppyFixture" />: Disk 1 of a complete set is Arena on the PC, whose records are
///     read from an installed folder; Disk 1 of an incomplete set names what no image holds, and of a set that does
///     not parse names nothing; any other floppy is no game; a .ima that is no floppy is no disc image.
/// </summary>
public sealed class GameSourceFloppyTests : IDisposable
{
    private static readonly string[] ThirdVolume = ["ARENA.H3", "ARENA.3"];

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("bmt-floppy-source-");

    public void Dispose()
    {
        _directory.Delete(true);
    }

    /// <summary>
    ///     Disk 1 of a complete set is a disc image of Arena on the PC, its records read from an installed folder.
    ///     Near miss: the classic marker match of step 1 (the installer lists GLOBAL.BSA under ARENA/, so no marker
    ///     matches and the image would be "no game").
    /// </summary>
    [Fact]
    public void ResolveDiscImage_CompleteSet_IsArenaOnThePc()
    {
        var disk1 = ArenaFloppyFixture.WriteImages(_directory.FullName);

        var resolution = GameSourceResolver.ResolveDiscImage(disk1, TestContext.Current.CancellationToken);

        Assert.Equal(GameSourceInput.DiscImage, resolution.Input);
        Assert.Equal(GameSourceKind.DiscImage, resolution.Kind);
        Assert.Equal(BethesdaGame.Arena, resolution.Game);
        Assert.Equal(GameSourcePlatform.Pc, resolution.Platform);
    }

    /// <summary>
    ///     Disk 1 of an incomplete set is no game and says what no image beside it holds; another disk says nothing
    ///     more than "no game". Near miss: an incomplete set reported with the plain no-game sentence.
    /// </summary>
    [Fact]
    public void ResolveDiscImage_IncompleteSetAndOtherDisk()
    {
        var disk1 = ArenaFloppyFixture.WriteImages(_directory.FullName, 3);

        var incomplete = GameSourceResolver.ResolveDiscImage(disk1, TestContext.Current.CancellationToken);
        var other = GameSourceResolver.ResolveDiscImage(ArenaFloppyFixture.ImagePath(_directory.FullName, 2),
            TestContext.Current.CancellationToken);

        Assert.Equal(GameSourceKind.Unknown, incomplete.Kind);
        Assert.Equal(GameSourceInput.DiscImage, incomplete.Input);
        Assert.Equal(BethesdaGame.Arena, incomplete.Game);
        Assert.Equal(ThirdVolume, incomplete.LookedFor);
        Assert.Equal(GameSourceKind.Unknown, other.Kind);
        Assert.Equal(BethesdaGame.Unknown, other.Game);
        Assert.Empty(other.LookedFor);
    }

    /// <summary>
    ///     A complete set whose data does not parse is Arena's, Unknown, with nothing looked for (the images could not
    ///     be read as the installer). Near miss: the plain "no game" of another floppy (Game Unknown), or a volume
    ///     named that no image lacks.
    /// </summary>
    [Fact]
    public void ResolveDiscImage_UnreadableSet_IsArenasAndNamesNothing()
    {
        var disk1 = ArenaFloppyFixture.WriteImages(_directory.FullName);
        ArenaFloppyFixture.DamageDataVolume(_directory.FullName, 2);

        var resolution = GameSourceResolver.ResolveDiscImage(disk1, TestContext.Current.CancellationToken);

        Assert.Equal(GameSourceKind.Unknown, resolution.Kind);
        Assert.Equal(GameSourceInput.DiscImage, resolution.Input);
        Assert.Equal(BethesdaGame.Arena, resolution.Game);
        Assert.Empty(resolution.LookedFor);
    }

    /// <summary>
    ///     A .ima of a floppy's length (1,474,560 bytes of zeros) that no reader opens is no disc image: it gets what
    ///     an unknown file gets, with no sentence, through the resolver and through the planner. Near miss: "No game
    ///     was found on this disc image" for a file that is neither a disc image nor a floppy.
    /// </summary>
    [Fact]
    public void NotAFloppy_IsAnUnknownFile_WithNoSentence()
    {
        var zeros = Path.Combine(_directory.FullName, "zeros.ima");
        File.WriteAllBytes(zeros, new byte[1_474_560]);
        var english = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

        var resolution = GameSourceResolver.ResolveDiscImage(zeros, TestContext.Current.CancellationToken);
        var plan = ExploreSourcePlanner.Create(zeros, TestContext.Current.CancellationToken);

        Assert.Equal(GameSourceInput.File, resolution.Input);
        Assert.Equal(GameSourceKind.Unknown, resolution.Kind);
        Assert.Null(GameSourceText.Sentence(resolution, english));
        Assert.Equal(ExploreAssetSourceKind.Archive, plan.AssetKind);
        Assert.NotNull(plan.Resolution);
        Assert.Equal(GameSourceInput.File, plan.Resolution.Input);
    }

    /// <summary>
    ///     Explore keeps a floppy's archive plan (its files in Assets, no record source) and carries what the resolver
    ///     named. Near miss: a .ima never reaching the resolver (SceneDiscImage does not accept the extension).
    /// </summary>
    [Fact]
    public void Planner_Disk1_KeepsTheArchivePlanWithTheResolution()
    {
        var disk1 = ArenaFloppyFixture.WriteImages(_directory.FullName);

        var plan = ExploreSourcePlanner.Create(disk1, TestContext.Current.CancellationToken);

        Assert.Equal(disk1, plan.AssetPath);
        Assert.Equal(ExploreAssetSourceKind.Archive, plan.AssetKind);
        Assert.Null(plan.AnalysisPath);
        Assert.Equal(AnalysisFileType.Unknown, plan.AnalysisType);
        Assert.NotNull(plan.Resolution);
        Assert.Equal(GameSourceKind.DiscImage, plan.Resolution.Kind);
        Assert.Equal(BethesdaGame.Arena, plan.Resolution.Game);
    }

    /// <summary>
    ///     The English sentences, as Explore shows them (complete, incomplete, unreadable). Fails until OPEN-RESOLVER's
    ///     and this package's resource hunks are applied (a missing key renders as the key). Near misses: the
    ///     incomplete set shown with the plain no-game sentence, which names nothing; the unreadable set naming one.
    /// </summary>
    [Fact]
    public void EnglishSentences_NameArenaAndWhatIsMissing()
    {
        var english = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
        var complete = Directory.CreateDirectory(Path.Combine(_directory.FullName, "complete")).FullName;
        var partial = Directory.CreateDirectory(Path.Combine(_directory.FullName, "partial")).FullName;
        var damaged = Directory.CreateDirectory(Path.Combine(_directory.FullName, "damaged")).FullName;
        var damagedDisk1 = ArenaFloppyFixture.WriteImages(damaged);
        ArenaFloppyFixture.DamageDataVolume(damaged, 2);

        var arena = GameSourceResolver.ResolveDiscImage(ArenaFloppyFixture.WriteImages(complete),
            TestContext.Current.CancellationToken);
        var missing = GameSourceResolver.ResolveDiscImage(ArenaFloppyFixture.WriteImages(partial, 3),
            TestContext.Current.CancellationToken);
        var unreadable = GameSourceResolver.ResolveDiscImage(damagedDisk1, TestContext.Current.CancellationToken);

        Assert.Equal(
            "This disc image holds The Elder Scrolls: Arena, whose records are read from an installed folder; its " +
            "files are shown in Assets.",
            GameSourceText.Sentence(arena, english));
        Assert.Equal(
            "This floppy image starts the Arena installer, but no floppy image beside it holds ARENA.H3, ARENA.3; " +
            "its own files are shown in Assets.",
            GameSourceText.Sentence(missing, english));
        Assert.Equal(
            "This floppy image starts the Arena installer, but the floppy images beside it could not be read as its " +
            "installer; its own files are shown in Assets.",
            GameSourceText.Sentence(unreadable, english));
    }
}
