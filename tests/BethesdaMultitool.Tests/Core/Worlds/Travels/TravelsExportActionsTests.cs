using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The exports Explore &gt; Maps offers for a Stormhold or Dawnstar map (<see cref="TravelsExportActions" />), each
///     the command line's own route, over the synthetic Stormhold JAR (<see cref="TravelsSceneTestInstalls" />): the map's
///     model as GLB, its floor plan and the view area of the game's screen, and their refusals in the exports' own words.
/// </summary>
public sealed class TravelsExportActionsTests : IDisposable
{
    /// <summary>The two files classic screen export names for the camp's center facing north.</summary>
    private static readonly string[] CampScreenFiles =
        ["travels_dungeon_1_9_9_n_screen.png", "travels_dungeon_1_9_9_n_screen.txt"];

    private readonly string _work = Directory.CreateTempSubdirectory("bmt-travels-gui-export-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_work, true);
    }

    /// <summary>
    ///     Map 2's model is written as one GLB at the chosen path (the binary glTF magic first). Controls that must fail:
    ///     a map the catalog does not hold is refused in the export's own words, with nothing written; another format
    ///     is refused before anything is read.
    /// </summary>
    [Fact]
    public async Task TheModel_IsWrittenAsOneGlb()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        var path = Path.Combine(_work, "map2.glb");

        var outcome = await TravelsExportActions.ModelAsync(install.Root, "travels/dungeon/2", path,
            TravelsExportActions.GlbFormat, TravelsDungeonSceneModelReaderTests.AmpleMemory(), Token);

        Assert.True(outcome.Succeeded, outcome.Refusal);
        Assert.Equal(Path.GetFullPath(path), Path.GetFullPath(Assert.Single(outcome.Written)));
        var bytes = await File.ReadAllBytesAsync(path, Token);
        Assert.Equal("glTF"u8.ToArray(), bytes[..4]);

        var missing = await TravelsExportActions.ModelAsync(install.Root, "travels/dungeon/99",
            Path.Combine(_work, "map99.glb"), TravelsExportActions.GlbFormat,
            TravelsDungeonSceneModelReaderTests.AmpleMemory(), Token);
        Assert.False(missing.Succeeded);
        Assert.False(string.IsNullOrWhiteSpace(missing.Refusal));
        Assert.False(File.Exists(Path.Combine(_work, "map99.glb")));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            TravelsExportActions.ModelAsync(install.Root, "travels/dungeon/2", path, "png", null, Token));
    }

    /// <summary>
    ///     Map 2's floor plan is written into the folder as <c>classic map export</c> names it (PNG files). Control that
    ///     must fail: the layout of another game's id is refused with nothing written.
    /// </summary>
    [Fact]
    public void TheFloorPlan_IsWrittenAsTheCommandNamesIt()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();

        var outcome = TravelsExportActions.FloorPlan(install.Root, "travels/dungeon/2", _work, Token);

        Assert.True(outcome.Succeeded, outcome.Refusal);
        Assert.All(outcome.Written, static path =>
        {
            Assert.True(File.Exists(path), path);
            Assert.Equal(".png", Path.GetExtension(path));
        });
        var refused = TravelsExportActions.FloorPlan(install.Root, "shadowkey/zone/none", _work, Token);
        Assert.False(refused.Succeeded);
        Assert.Empty(refused.Written);
    }

    /// <summary>
    ///     The game's screen at the camp's center facing north is written as the picture and its report, named as
    ///     <c>classic screen export</c> names them; a second save of the same place is refused (new files only) in the
    ///     export's own words. Controls that must fail: a facing letter swapped (the names would end in another letter);
    ///     an existing output overwritten.
    /// </summary>
    [Fact]
    public void TheGameScreen_IsWrittenOnceWithItsReport()
    {
        using var install = TravelsSceneTestInstalls.StormholdJar();
        var place = new TravelsScreenPlace(1, 9, 9, 1);

        var outcome = TravelsExportActions.Screen(install.Root, place, _work, Token);
        var again = TravelsExportActions.Screen(install.Root, place, _work, Token);

        Assert.True(outcome.Succeeded, outcome.Refusal);
        Assert.Equal(CampScreenFiles, outcome.Written.Select(static path => Path.GetFileName(path)));
        Assert.All(outcome.Written, static path => Assert.True(File.Exists(path), path));
        Assert.False(again.Succeeded);
        Assert.Empty(again.Written);
        Assert.False(string.IsNullOrWhiteSpace(again.Refusal));
    }
}
