using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     Morrowind's places on the 2D map, measured over the stored bytes on December 9, 2026
///     (TestOutput/matrix-plan-20261116/MW-MAP-LABELS/mw_names.py and its .out.txt): Morrowind.esm of Steam and of the
///     2002 Xbox build holds 82 distinct exterior cell names over 106 named cells, the Game of the Year Xbox master
///     (Tribunal and Bloodmoon merged in) 95. Every place joins the exterior world; none is left unassigned. Near miss:
///     before MW-MAP-LABELS the world had no marker entry at all and every place was unassigned.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class MorrowindPlaceMarkerRetailTests
{
    [Fact]
    public async Task TheSteamMasterPlacesItsTownsOnTheExteriorWorld()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var esm = RealAssetPaths.Masters.Morrowind();
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage("Morrowind.esm"));
        await AssertPlacesAsync(esm, 82, 106);
    }

    [Fact]
    public async Task TheXboxMasterPlacesTheSameTowns()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Consoles.MorrowindXboxBuild();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Morrowind Xbox build"));
        await AssertPlacesAsync(Path.Combine(root, "Data Files", "Morrowind.esm"), 82, 106);
    }

    [Fact]
    public async Task TheGameOfTheYearXboxMasterAddsTheExpansionsPlaces()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Consoles.MorrowindXboxGotyBuild();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Morrowind Game of the Year Xbox build"));
        await AssertPlacesAsync(Path.Combine(root, "Data Files", "Morrowind.esm"), 95, 126);
    }

    private static async Task AssertPlacesAsync(string path, int expected, int namedCells)
    {
        var loaded = await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken);

        var world = WorldMapOverlayBuilder.BuildFromRecords(loaded.Records, path);

        Assert.True(world.MarkersByWorldspace.TryGetValue(WorldspaceRecord.Tes3SyntheticExteriorFormId, out var places),
            "the exterior world holds no marker");
        Assert.Equal(expected, places.Count);
        Assert.Empty(world.UnlinkedMapMarkers);
        Assert.Single(places, place => place.MarkerName == "Balmora");
        Assert.Single(places, place => place.MarkerName == "Vivec, Temple");

        // The cells the game's own map marks (MW-MAP-MARKERS/oracle/named_cells.py, over the stored bytes).
        var marked = Tes3LocationMarkers.NamedCells(loaded.Records.Cells);
        Assert.Equal(expected, marked.Count);
        Assert.Equal(namedCells, marked.Sum(place => place.Cells.Count));
        Assert.Equal([(-4, -2), (-3, -3), (-3, -2), (-2, -2)],
            marked.Single(place => place.Name == "Balmora").Cells.Order());

        var exterior = Assert.Single(world.Worldspaces,
            candidate => candidate.FormId == WorldspaceRecord.Tes3SyntheticExteriorFormId);
        var squares = Assert.IsType<MorrowindLocationSquares>(world.MorrowindLocations);
        Assert.Equal(namedCells, places.Sum(place => squares.Centers(place).Count));
        foreach (var place in places)
        {
            var target = Assert.IsType<(float X, float Y)>(Tes3LocationMarkers.FindViewTarget(place, exterior.Cells));
            var grid = ((int)MathF.Floor(target.X / 8192f), (int)MathF.Floor(target.Y / 8192f));
            Assert.Contains(grid, marked.Single(candidate => candidate.Name == place.MarkerName).Cells);
        }
    }
}
