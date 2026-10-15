using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     A disc image is opened as its game's install only when that game's readers open an image: Brotherhood of Steel's
///     discs and the Oblivion PSP UMDs do; the Arena CD, whose markers the disc probe also matches, opens as a plain
///     archive (Arena's world adapter reads directories, so a session carrying its profile would fail in Explore &gt;
///     Maps).
/// </summary>
public sealed class AssetBrowseSessionDiscInstallTests
{
    /// <summary>The control: the probe itself names the Arena image, so only the session's guard can refuse it.</summary>
    [Fact]
    public void AnImageCarryingArenasMarkers_OpensWithoutAGameProfile()
    {
        var path = WriteImage(new Dictionary<string, byte[]> { ["GLOBAL.BSA"] = [0], ["TEMPLATE.DAT"] = [0] });
        try
        {
            Assert.Equal(BethesdaGame.Arena, ClassicSourceProbe.TryDetectDiscImage(path)?.Game);
            Assert.Null(AssetBrowseSession.TryOpenGameArchive(path));
            var (profile, refusal) = AssetBrowseSession.DetectInstallFile(Path.GetFullPath(path));
            Assert.Null(profile);
            Assert.NotNull(refusal);
            Assert.Contains("disc image of Arena", refusal, StringComparison.Ordinal);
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
