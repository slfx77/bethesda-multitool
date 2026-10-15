using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     <c>stats</c>, <c>list</c> and <c>show</c> (<see cref="ClassicGameAnalyzer" />) take a disc image as an install by the
///     rule Explore and <c>render classic-world</c> apply (<see cref="ClassicSourceProbe.TryDetectDiscInstall" />): an image
///     whose entries carry the install markers of a game whose readers read directories is refused with the rule's reason,
///     the reason Explore gives, never synthesized into an empty collection stamped with that game.
/// </summary>
public sealed class ClassicGameAnalyzerDiscInstallTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-analyzer-disc-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>
    ///     ⚑ An image with Daggerfall's install markers at its root (<c>ARENA2/ARCH3D.BSA</c> and <c>ARENA2/MAPS.BSA</c>),
    ///     which the disc probe names Daggerfall, is refused by the analyzer with the rule's reason, and Explore's rule
    ///     refuses it with the same clause. The near miss is the analyzer before the rule: it handed the image to
    ///     Daggerfall's record synthesizer as a data root and returned an empty collection, with no error.
    /// </summary>
    [Fact]
    public async Task AnImageCarryingDaggerfallsMarkers_IsRefusedWithTheRulesReason()
    {
        var image = WriteImage("DAGGER.ISO", new Dictionary<string, byte[]>
        {
            ["ARENA2/ARCH3D.BSA"] = [0],
            ["ARENA2/MAPS.BSA"] = [0]
        });
        Assert.Equal(BethesdaGame.Daggerfall, ClassicSourceProbe.TryDetectDiscImage(image)?.Game);

        var (profile, refusal) = ClassicSourceProbe.TryDetectDiscInstall(image);
        Assert.Null(profile);
        Assert.NotNull(refusal);
        Assert.StartsWith("a disc image of Daggerfall, ", refusal, StringComparison.Ordinal);
        Assert.Contains("read an install directory", refusal, StringComparison.Ordinal);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            ClassicGameAnalyzer.LoadAsync(image, TestContext.Current.CancellationToken));
        Assert.Equal("'DAGGER.ISO' is " + refusal + "; pass the install directory the image unpacks to.",
            error.Message);

        var (exploreProfile, exploreRefusal) = AssetBrowseSession.DetectInstallFile(Path.GetFullPath(image));
        Assert.Null(exploreProfile);
        Assert.Equal("the file is " + refusal + ", so Explore opens it as a plain archive", exploreRefusal);
    }

    /// <summary>
    ///     The rule admits an image of a game whose readers read the image itself (Brotherhood of Steel's markers, Oblivion
    ///     PSP's) with no refusal, and gives a file that is no disc image neither a profile nor a refusal, so the analyzer
    ///     goes on to look for an install around it.
    /// </summary>
    [Fact]
    public void TheRule_AdmitsTheGamesWhoseReadersReadAnImage_AndIgnoresAnyOtherFile()
    {
        var bos = WriteImage("BOS.ISO", new Dictionary<string, byte[]>
        {
            ["SYSTEM.CNF"] = [0],
            ["DATA/ALL.DDF"] = [0]
        });
        var umd = WriteImage("UMD.ISO", new Dictionary<string, byte[]>
        {
            ["PSP_GAME/PARAM.SFO"] = [0],
            ["PSP_GAME/SYSDIR/EBOOT.BIN"] = [0],
            ["PSP_GAME/USRDIR/GR.ARC"] = [0]
        });
        var text = Path.Combine(_folder, "NOTES.ISO");
        File.WriteAllText(text, "NOT A DISC IMAGE AT ALL, ONLY TEXT");

        var (bosProfile, bosRefusal) = ClassicSourceProbe.TryDetectDiscInstall(bos);
        var (umdProfile, umdRefusal) = ClassicSourceProbe.TryDetectDiscInstall(umd);
        var (textProfile, textRefusal) = ClassicSourceProbe.TryDetectDiscInstall(text);

        Assert.Equal(BethesdaGame.FalloutBrotherhoodOfSteel, bosProfile?.Game);
        Assert.Null(bosRefusal);
        Assert.Equal(BethesdaGame.OblivionPsp, umdProfile?.Game);
        Assert.Null(umdRefusal);
        Assert.Null(textProfile);
        Assert.Null(textRefusal);
    }

    private string WriteImage(string name, IReadOnlyDictionary<string, byte[]> files)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, BosLevelSceneDiscFixture.Build(files));
        return path;
    }
}
