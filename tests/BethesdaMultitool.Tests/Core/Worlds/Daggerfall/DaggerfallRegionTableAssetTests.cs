using BethesdaMultitool.Core.Worlds.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     A Daggerfall region table opens its region only as a MAPS.BSA entry (DF-MAPTABLE-LOOSE), decided from the
///     leaf's path and layer without a read: a retail install lists MAPS.BSA's members by bare name with the archive's
///     path as their source, while the 1995 demos ship loose MAPDITEM, MAPINDEX, MAPPITEM and MAPTABLE .058 files,
///     served by the install folder. Since DF95-REGION-TABLES those tables are read and the 1995 catalog lists region
///     58 with no view, and a loose table still opens nothing (whether it should name the region is an open question
///     for the review page). Near misses: the path-only mapping
///     (<see cref="DaggerfallWorldDocumentSource.EntryForAsset" />) maps the loose tables to daggerfall/region/58,
///     which the demos' catalogs did not list before DF95-REGION-TABLES; a rule that looked for any archive layer would
///     also map a table served by ARCH3D.BSA.
/// </summary>
public sealed class DaggerfallRegionTableAssetTests
{
    private const string InstallFolder = @"C:\Games\DAGGER";
    private const string MapsArchive = @"C:\Games\DAGGER\ARENA2\MAPS.BSA";

    [Fact]
    public void ARegionTableOpensItsRegionOnlyAsAMapsArchiveEntry()
    {
        // The retail shape: a bare name whose layer is MAPS.BSA, in either letter case and with a trailing separator.
        Assert.Equal("daggerfall/region/17",
            DaggerfallWorldDocumentSource.EntryForLayeredAsset("MAPPITEM.017", MapsArchive));
        Assert.Equal("daggerfall/region/17",
            DaggerfallWorldDocumentSource.EntryForLayeredAsset("MAPPITEM.017", @"C:\Games\DAGGER\ARENA2\maps.bsa\"));

        // A path that names the archive keeps its region whatever the layer.
        Assert.Equal("daggerfall/region/17",
            DaggerfallWorldDocumentSource.EntryForLayeredAsset(@"ARENA2\MAPS.BSA\MAPPITEM.017", InstallFolder));

        // The 1995 demos' loose tables, served by the install folder, and a table any other archive serves: no entry.
        Assert.Null(DaggerfallWorldDocumentSource.EntryForLayeredAsset("MAPDITEM.058", InstallFolder));
        Assert.Null(DaggerfallWorldDocumentSource.EntryForLayeredAsset(@"ARENA2\MAPTABLE.058", InstallFolder));
        Assert.Null(DaggerfallWorldDocumentSource.EntryForLayeredAsset("MAPTABLE.017",
            @"C:\Games\DAGGER\ARENA2\ARCH3D.BSA"));
        Assert.Equal("daggerfall/region/58", DaggerfallWorldDocumentSource.EntryForAsset("MAPDITEM.058"));

        // An unknown layer leaves the name to decide, as before.
        Assert.Equal("daggerfall/region/58",
            DaggerfallWorldDocumentSource.EntryForLayeredAsset("MAPDITEM.058", null));

        // The world files and every other file are not changed by the layer.
        Assert.Equal("daggerfall/world",
            DaggerfallWorldDocumentSource.EntryForLayeredAsset(@"ARENA2\WOODS.WLD", InstallFolder));
        Assert.Null(DaggerfallWorldDocumentSource.EntryForLayeredAsset(@"ARENA2\N0000002.RDB", InstallFolder));
    }
}
