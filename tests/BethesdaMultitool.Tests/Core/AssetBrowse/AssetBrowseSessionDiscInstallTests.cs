using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Worlds.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     A disc image is opened as its game's install only when that game's readers open an image: Brotherhood of Steel's
///     discs, the Oblivion PSP UMDs and the Arena CD do; an image whose markers name another game, one whose readers read
///     directories (Daggerfall's, with ARENA2 at the image's root), opens as a plain archive (a session carrying its
///     profile would fail in Explore &gt; Maps).
/// </summary>
public sealed class AssetBrowseSessionDiscInstallTests
{
    /// <summary>
    ///     ⚑ An image of an Arena install (the CD's layout, the data at its root) opens with Arena's profile, now that
    ///     Arena's library and scene companions read an image as the directory it holds; the rule says so with no refusal,
    ///     and Explore &gt; Maps loads the world catalog from the session's own path. The near miss is the guard before this
    ///     change, which named the game and refused the image.
    /// </summary>
    [Fact]
    public async Task AnImageOfAnArenaInstall_OpensWithItsProfile_AndItsWorldLoads()
    {
        using var disc = ArenaDiscTestData.Create();
        Assert.Equal(BethesdaGame.Arena, ClassicSourceProbe.TryDetectDiscImage(disc.Image)?.Game);
        var (profile, refusal) = AssetBrowseSession.DetectInstallFile(Path.GetFullPath(disc.Image));
        Assert.Equal(BethesdaGame.Arena, profile?.Game);
        Assert.Null(refusal);

        using var session = AssetBrowseSession.TryOpenGameArchive(disc.Image);

        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.Arena, session.Profile?.Game);
        Assert.Equal(Path.GetFullPath(disc.Image), session.SourcePath);
        await using var world = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 1);
        Assert.NotNull(world);
        var catalog = await world.LoadCatalogAsync(TestContext.Current.CancellationToken);
        Assert.True(catalog.TryGetEntry("arena/mif/START.MIF", out _));
    }

    /// <summary>
    ///     The control: an image whose entries carry Daggerfall's install markers (<c>ARENA2/ARCH3D.BSA</c> and
    ///     <c>ARENA2/MAPS.BSA</c> at its root) is named Daggerfall by the probe itself, so only the session's rule can
    ///     refuse it, and the rule gives its reason.
    /// </summary>
    [Fact]
    public void AnImageCarryingDaggerfallsMarkers_OpensWithoutAGameProfile()
    {
        var path = WriteImage(new Dictionary<string, byte[]>
        {
            ["ARENA2/ARCH3D.BSA"] = [0],
            ["ARENA2/MAPS.BSA"] = [0]
        });
        try
        {
            Assert.Equal(BethesdaGame.Daggerfall, ClassicSourceProbe.TryDetectDiscImage(path)?.Game);
            Assert.Null(AssetBrowseSession.TryOpenGameArchive(path));
            var (profile, refusal) = AssetBrowseSession.DetectInstallFile(Path.GetFullPath(path));
            Assert.Null(profile);
            Assert.NotNull(refusal);
            Assert.Contains("disc image of Daggerfall", refusal, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>Brotherhood of Steel's disc still opens as its install, profile and all.</summary>
    [Fact]
    public void AnImageCarryingBrotherhoodOfSteelsMarkers_IsClaimed()
    {
        var path = WriteImage(new Dictionary<string, byte[]> { ["SYSTEM.CNF"] = [0], ["DATA/ALL.DDF"] = [0] });
        try
        {
            using var session = AssetBrowseSession.TryOpenGameArchive(path);

            Assert.NotNull(session);
            Assert.Equal(BethesdaGame.FalloutBrotherhoodOfSteel, session.Profile?.Game);
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    ///     ⚑ An Oblivion PSP UMD opens as its install, profile and all, now that its readers read the pack inside the
    ///     image: <c>PSP_GAME</c> with <c>PARAM.SFO</c>, <c>USRDIR/GR.ARC</c> and the boot executable under either name
    ///     the install markers accept (<c>EBOOT.BIN</c>, or <c>BOOT.BIN</c> as on the 2007-1-11 build). The rule says so
    ///     with no refusal, and the session's root is the image itself, which Explore &gt; Maps hands the world adapter.
    ///     The near miss is the guard before this change, which named the game and refused the image.
    /// </summary>
    /// <param name="boot">The boot executable's name under <c>PSP_GAME/SYSDIR</c>.</param>
    [Theory]
    [InlineData("EBOOT.BIN")]
    [InlineData("BOOT.BIN")]
    public void AnImageCarryingOblivionPspsMarkers_IsClaimed(string boot)
    {
        var path = WriteImage(new Dictionary<string, byte[]>
        {
            ["PSP_GAME/PARAM.SFO"] = [0],
            ["PSP_GAME/SYSDIR/" + boot] = [0],
            ["PSP_GAME/USRDIR/GR.ARC"] = [0]
        });
        try
        {
            Assert.Equal(BethesdaGame.OblivionPsp, ClassicSourceProbe.TryDetectDiscImage(path)?.Game);
            var (profile, refusal) = AssetBrowseSession.DetectInstallFile(Path.GetFullPath(path));
            Assert.Equal(BethesdaGame.OblivionPsp, profile?.Game);
            Assert.Null(refusal);

            using var session = AssetBrowseSession.TryOpenGameArchive(path);

            Assert.NotNull(session);
            Assert.Equal(BethesdaGame.OblivionPsp, session.Profile?.Game);
            Assert.Equal(Path.GetFullPath(path), session.SourcePath);
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static string WriteImage(IReadOnlyDictionary<string, byte[]> files)
    {
        var path = Path.Combine(Path.GetTempPath(), $"bmt-disc-install-{Guid.NewGuid():N}.iso");
        File.WriteAllBytes(path, BosLevelSceneDiscFixture.Build(files));
        return path;
    }
}
