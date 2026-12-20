using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Export.Map;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3PluginBytes;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>
///     Morrowind's places on the 2D map (MW-MAP-LABELS): TES3 has no map-marker records, and the places BMT names from
///     exterior cells (Tes3LocationMarkers) sit in the collection's map markers, not in a cell, so the world map's
///     grouping found none and the overview drew no place.
/// </summary>
public sealed class MorrowindPlaceMarkerTests
{
    /// <summary>
    ///     A plugin of two Balmora cells, an unnamed Bitter Coast cell and an interior, read by the real loader: the
    ///     exterior world holds one place, Balmora, at the mean of its two cells' centers, it is a place (no base
    ///     record), and nothing is left unassigned. Near miss: the grouping before this package (no world entry, one
    ///     unassigned marker).
    /// </summary>
    [Fact]
    public async Task TheExteriorWorldHoldsOnePlaceForANamedTown()
    {
        var (records, _) = await LoadAsync(
            Exterior("Balmora", -3, -2, "West Gash Region"),
            Exterior("Balmora", -4, -2, "West Gash Region"),
            Exterior("", 0, 0, "Bitter Coast Region"),
            Record("CELL", ("NAME", Z("Balmora, Guild of Mages")), ("DATA", Join(S32(1), S32(0), S32(0)))));

        var world = WorldMapOverlayBuilder.BuildFromRecords(records, null);

        Assert.Equal(BethesdaGame.Morrowind, records.Game);
        Assert.True(world.MarkersByWorldspace.TryGetValue(WorldspaceRecord.Tes3SyntheticExteriorFormId, out var places),
            "the exterior world holds no marker");
        var place = Assert.Single(places);
        Assert.Equal("Balmora", place.MarkerName);
        Assert.Equal((-24_576f, -12_288f), (place.X, place.Y));
        Assert.True(Tes3LocationMarkers.IsPlace(place, records.Game));
        Assert.Empty(world.UnlinkedMapMarkers);
    }

    /// <summary>
    ///     The cells the game's own map marks: every named exterior cell under its place, the first spelling kept, and
    ///     neither an unnamed cell (its "[x,y]" id) nor an interior.
    /// </summary>
    [Fact]
    public void ANamedPlaceKeepsEveryCellTheGameMarks()
    {
        var places = Tes3LocationMarkers.NamedCells(
        [
            new CellRecord { FormId = 1, EditorId = "Balmora", GridX = -3, GridY = -2 },
            new CellRecord { FormId = 2, EditorId = "Vos", GridX = 11, GridY = 14 },
            new CellRecord { FormId = 3, EditorId = "BALMORA", GridX = -4, GridY = -2 },
            new CellRecord { FormId = 4, EditorId = "[0,0]", GridX = 0, GridY = 0 },
            new CellRecord { FormId = 5, EditorId = "Balmora, Guild of Mages", Flags = 1 }
        ]);

        Assert.Equal(["Balmora", "Vos"], places.Select(place => place.Name));
        Assert.Equal([(-3, -2), (-4, -2)], places[0].Cells);
        Assert.Equal([(11, 14)], places[1].Cells);
    }

    [Fact]
    public void APlaceUsesALinkedDoorInTheClosestNamedExteriorCell()
    {
        var place = Place(7, "Balmora") with { X = -23_000, Y = -4_100 };
        var linkedDoor = new PlacedReference
        {
            FormId = 20, BaseFormId = 40, RecordType = "REFR", X = -20_700, Y = -4_300,
            DestinationCellFormId = 41, TeleportPosRot = new PositionSubrecord(0, 0, 0, 0, 0, 0, 0, false)
        };
        var closest = new CellRecord
        {
            FormId = 2, EditorId = "BALMORA", GridX = -3, GridY = -1,
            PlacedObjects =
            [
                linkedDoor with { FormId = 21, X = -20_480, Y = -4_096, IsInitiallyDisabled = true },
                linkedDoor with { FormId = 22, X = -20_480, Y = -4_096, DestinationCellFormId = null },
                linkedDoor
            ]
        };
        var farther = new CellRecord { FormId = 1, EditorId = "Balmora", GridX = -8, GridY = -1 };
        var other = new CellRecord { FormId = 3, EditorId = "Other", GridX = -3, GridY = -1 };
        var nearbyWithoutDoor = new CellRecord { FormId = 4, EditorId = "Balmora", GridX = -2, GridY = -1 };

        Assert.Equal((linkedDoor.X, linkedDoor.Y), Tes3LocationMarkers.FindViewTarget(place, [farther, closest, other]));
        var nearWithoutDoor = place with { X = -12_000 };
        Assert.Equal((linkedDoor.X, linkedDoor.Y),
            Tes3LocationMarkers.FindViewTarget(nearWithoutDoor, [nearbyWithoutDoor, closest]));
        Assert.Equal((-61_440f, -4_096f), Tes3LocationMarkers.FindViewTarget(place, [farther]));
        Assert.Null(Tes3LocationMarkers.FindViewTarget(place, [other]));
    }

    /// <summary>
    ///     Only Morrowind reads the marker list: the same place handed to a New Vegas grouping stays out of every
    ///     worldspace (its markers come from its cells), and a Morrowind grouping without the exterior world keeps
    ///     none.
    /// </summary>
    [Fact]
    public void OnlyMorrowindPlacesJoinTheExteriorWorldFromTheMarkerList()
    {
        var world = new WorldspaceRecord { FormId = WorldspaceRecord.Tes3SyntheticExteriorFormId };
        var place = Place(7, "Balmora");

        var morrowind = WorldspaceMarkerGrouping.GroupByWorldspace([world], BethesdaGame.Morrowind, [place]);
        var newVegas = WorldspaceMarkerGrouping.GroupByWorldspace([world], BethesdaGame.FalloutNewVegas, [place]);
        var noWorld = WorldspaceMarkerGrouping.GroupByWorldspace([], BethesdaGame.Morrowind, [place]);

        Assert.Same(place, Assert.Single(morrowind[WorldspaceRecord.Tes3SyntheticExteriorFormId]));
        Assert.Empty(newVegas);
        Assert.Empty(noWorld);
    }

    /// <summary>
    ///     A place the cell walk already found (the same FormID) is kept once: the marker list adds only what is new.
    /// </summary>
    [Fact]
    public void APlaceTheCellWalkFoundIsNotAddedTwice()
    {
        var balmora = Place(7, "Balmora");
        var caldera = Place(8, "Caldera");
        var world = new WorldspaceRecord
        {
            FormId = WorldspaceRecord.Tes3SyntheticExteriorFormId,
            Cells = [new CellRecord { FormId = 0x11, PlacedObjects = [balmora] }]
        };

        var grouped = WorldspaceMarkerGrouping.GroupByWorldspace([world], BethesdaGame.Morrowind, [balmora, caldera]);

        uint[] expected = [7, 8];
        Assert.Equal(expected, grouped[WorldspaceRecord.Tes3SyntheticExteriorFormId].Select(marker => marker.FormId));
    }

    /// <summary>
    ///     A place is a Morrowind map marker with no base record: a New Vegas marker, a Morrowind reference with a base
    ///     and a marker with a base are none (the World inspection panel shows their base rows).
    /// </summary>
    [Fact]
    public void APlaceIsAMorrowindMarkerWithoutABaseRecord()
    {
        var place = Place(7, "Balmora");
        var door = new PlacedReference { FormId = 8, BaseFormId = 0x20, RecordType = "REFR" };

        Assert.True(Tes3LocationMarkers.IsPlace(place, BethesdaGame.Morrowind));
        Assert.False(Tes3LocationMarkers.IsPlace(place, BethesdaGame.FalloutNewVegas));
        Assert.False(Tes3LocationMarkers.IsPlace(door, BethesdaGame.Morrowind));
        Assert.False(Tes3LocationMarkers.IsPlace(place with { BaseFormId = 0x20 }, BethesdaGame.Morrowind));
    }

    /// <summary>
    ///     A Morrowind marker is a "Place" with the settlement glyph and color whatever its stored value; the other
    ///     games keep their tables (Oblivion's 2 is Cave), and Morrowind still has no per-type table of its own. A
    ///     missing value stays "Unknown" (a place always carries one).
    /// </summary>
    [Fact]
    public void AMorrowindMarkerIsAPlaceDrawnWithTheSettlementGlyph()
    {
        var place = MapMarkerCatalog.Resolve(BethesdaGame.Morrowind, (int)MapMarkerType.Settlement);

        Assert.Equal("Place", place.DisplayName);
        Assert.Equal("\uE825", place.Fallback.Glyph);
        Assert.Equal<(int, int, int)>((200, 170, 80), (place.Fallback.R, place.Fallback.G, place.Fallback.B));
        Assert.Equal("Place", MapMarkerCatalog.Resolve(BethesdaGame.Morrowind, 0).DisplayName);
        Assert.Equal("Place", MapMarkerCatalog.Resolve(BethesdaGame.Morrowind, 5).DisplayName);
        Assert.Equal("Unknown", MapMarkerCatalog.Resolve(BethesdaGame.Morrowind, null).DisplayName);
        Assert.Equal("Cave", MapMarkerCatalog.Resolve(BethesdaGame.Oblivion, 2).DisplayName);
        Assert.False(MapMarkerCatalog.HasMarkers(BethesdaGame.Morrowind));
    }

    private static byte[] Exterior(string name, int x, int y, string region)
    {
        return Record("CELL", ("NAME", Z(name)), ("DATA", Join(S32(0), S32(x), S32(y))), ("RGNN", Z(region)));
    }

    private static PlacedReference Place(uint formId, string name)
    {
        return new PlacedReference { FormId = formId, RecordType = "REFR", IsMapMarker = true, MarkerName = name };
    }
}
