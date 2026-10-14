using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     A disc image is opened as its game's install only when that game's readers open an image: Brotherhood of Steel's
///     discs do; the Arena CD and the Oblivion PSP UMDs, whose markers the disc probe also matches, open as plain archives
///     (their world adapters read directories, so a session carrying their profile would fail in Explore &gt; Maps).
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

    private static string WriteImage(IReadOnlyDictionary<string, byte[]> files)
    {
        var path = Path.Combine(Path.GetTempPath(), $"bmt-disc-install-{Guid.NewGuid():N}.iso");
        File.WriteAllBytes(path, BosLevelSceneDiscFixture.Build(files));
        return path;
    }
}
