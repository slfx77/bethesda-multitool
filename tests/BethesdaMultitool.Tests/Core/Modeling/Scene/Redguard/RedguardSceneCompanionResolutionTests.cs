using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>
///     The companion plumbing S2 adds to the shared hot files: a map's ROB and loose .3DC resolve in <c>3dart</c> and its
///     WLD in <c>maps</c> before the data root itself, and the scene's per-companion bound is Redguard's only for a
///     Redguard input.
/// </summary>
public sealed class RedguardSceneCompanionResolutionTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory("bmt-redguard-companions-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_directory, true);
    }

    /// <summary>
    ///     With a copy in both places, 3dart wins for .ROB, .3DC and HAZE.nnn and maps wins for .WLD, without regard
    ///     to case; with a 3dart copy gone, the root's answers. Distinct bytes expose a root-only lookup or lost fallback.
    /// </summary>
    [Fact]
    public async Task RobAnd3dcResolveIn3dart_AndWldInMaps_BeforeTheRoot()
    {
        var token = TestContext.Current.CancellationToken;
        var root = Directory.CreateDirectory(Path.Combine(_directory, "Redguard")).FullName;
        var art = Directory.CreateDirectory(Path.Combine(root, "3dart")).FullName;
        var maps = Directory.CreateDirectory(Path.Combine(root, "maps")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(art, "ISLAND.ROB"), [1], token);
        await File.WriteAllBytesAsync(Path.Combine(root, "ISLAND.ROB"), [2], token);
        await File.WriteAllBytesAsync(Path.Combine(art, "BWAGA001.3DC"), [3], token);
        await File.WriteAllBytesAsync(Path.Combine(root, "BWAGA001.3DC"), [4], token);
        await File.WriteAllBytesAsync(Path.Combine(maps, "ISLAND.WLD"), [5], token);
        await File.WriteAllBytesAsync(Path.Combine(root, "ISLAND.WLD"), [6], token);
        await File.WriteAllBytesAsync(Path.Combine(art, "HAZE.000"), [7], token);
        await File.WriteAllBytesAsync(Path.Combine(root, "HAZE.000"), [8], token);
        await using var companions = ClassicModelCompanions.OpenDataRoots([root]);
        Assert.Equal(new byte[] { 1 }, await ReadAsync(companions, "island.rob"));
        Assert.Equal(new byte[] { 3 }, await ReadAsync(companions, "bwaga001.3dc"));
        Assert.Equal(new byte[] { 5 }, await ReadAsync(companions, "island.wld"));
        Assert.Equal(new byte[] { 7 }, await ReadAsync(companions, "haze.000"));
        File.Delete(Path.Combine(art, "ISLAND.ROB"));
        Assert.Equal(new byte[] { 2 }, await ReadAsync(companions, "ISLAND.ROB"));
        File.Delete(Path.Combine(art, "HAZE.000"));
        Assert.Equal(new byte[] { 8 }, await ReadAsync(companions, "HAZE.000"));
    }

    /// <summary>
    ///     A file that opens with the map's RAHD tag, an input inside a Redguard install and <c>--game redguard</c> raise
    ///     the per-companion bound to Redguard's (a ROB reaches 3.7 MB); a BS6 level, a plain folder and another game keep
    ///     S1's 1 MiB, and the bound reaches the companion source the scene workflow opens. The bound follows the content
    ///     the reader's probe admits, not the name: a map renamed .BIN takes Redguard's bound and a non-map named .RGM keeps
    ///     S1's.
    /// </summary>
    [Fact]
    public async Task CompanionBound_IsRedguardsOnlyForRedguardInputs()
    {
        var token = TestContext.Current.CancellationToken;
        var map = Path.Combine(_directory, "TEST.RGM");
        var level = Path.Combine(_directory, "LEVEL.BS6");
        var renamed = Path.Combine(_directory, "TEST.BIN");
        var misnamed = Path.Combine(_directory, "JUNK.RGM");
        await File.WriteAllBytesAsync(map, RedguardSceneTestInstall.Map(), token);
        await File.WriteAllBytesAsync(level, [0], token);
        await File.WriteAllBytesAsync(renamed, RedguardSceneTestInstall.Map(), token);
        await File.WriteAllBytesAsync(misnamed, [1, 2, 3], token);
        Assert.Equal(RedguardSceneMemory.CompanionEntryBytes, BethesdaSceneWorkflow.CompanionEntryBytes(map, null, null));
        Assert.Equal(Bs6SceneMemory.MeshCompanionAllowance, BethesdaSceneWorkflow.CompanionEntryBytes(level, null, null));
        Assert.Equal(RedguardSceneMemory.CompanionEntryBytes,
            BethesdaSceneWorkflow.CompanionEntryBytes(renamed, null, null));
        Assert.Equal(Bs6SceneMemory.MeshCompanionAllowance,
            BethesdaSceneWorkflow.CompanionEntryBytes(misnamed, null, null));
        Assert.Equal(Bs6SceneMemory.MeshCompanionAllowance, BethesdaSceneWorkflow.CompanionEntryBytes(_directory, null, null));
        Assert.Equal(RedguardSceneMemory.CompanionEntryBytes,
            BethesdaSceneWorkflow.CompanionEntryBytes(_directory, null, "redguard"));
        Assert.Equal(Bs6SceneMemory.MeshCompanionAllowance,
            BethesdaSceneWorkflow.CompanionEntryBytes(_directory, null, "battlespire"));
        await using (var companions = BethesdaSceneWorkflow.OpenCompanions(map, null, null))
        {
            Assert.Equal(RedguardSceneMemory.CompanionEntryBytes, companions.MaximumCompanionBytes);
        }

        await using (var companions = BethesdaSceneWorkflow.OpenCompanions(level, null, null))
        {
            Assert.Equal(Bs6SceneMemory.MeshCompanionAllowance, companions.MaximumCompanionBytes);
        }

        var install = Directory.CreateDirectory(Path.Combine(_directory, "install")).FullName;
        await File.WriteAllTextAsync(Path.Combine(install, "WORLD.INI"), "[world]\n", token);
        await File.WriteAllBytesAsync(Path.Combine(install, "ENGLISH.RTX"), [0], token);
        var detected = ClassicModelInstall.Detect(install);
        Assert.NotNull(detected);
        Assert.Equal(BethesdaGame.Redguard, detected.Game);
        Assert.Equal(RedguardSceneMemory.CompanionEntryBytes,
            BethesdaSceneWorkflow.CompanionEntryBytes(install, detected, null));
    }

    private static async Task<byte[]> ReadAsync(ClassicModelCompanions companions, string name)
    {
        await using var source = new InMemoryAssetSource();
        var owner = new ModelSourceItem(source, source.Add("maps/ISLAND.RGM", [0]));
        var item = Assert.Single(await companions.ResolveAsync(owner, name, TestContext.Current.CancellationToken));
        await using var stream = await item.OpenReadAsync(TestContext.Current.CancellationToken);
        using var output = new MemoryStream();
        await stream.CopyToAsync(output, TestContext.Current.CancellationToken);
        return output.ToArray();
    }
}
