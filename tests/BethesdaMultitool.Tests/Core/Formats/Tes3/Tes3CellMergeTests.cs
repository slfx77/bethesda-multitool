using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Tes3;
using BethesdaMultitool.Core.Semantic;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3Bytes;
using static BethesdaMultitool.Tests.Core.Formats.Tes3.Tes3PluginBytes;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     A Morrowind load order folds a later plugin's CELL into the earlier one's by grid and name (inferred), an
///     exterior by its grid and an interior by its name (Tes3CellMerge). Before, each plugin's cells kept their own
///     load-stamped FormIDs and the FormID-keyed merge listed every overridden cell once per plugin: Morrowind.esm,
///     Tribunal.esm and Bloodmoon.esm gave 1,595 exterior cells and 1,340 interiors where the game has 1,559 grids and
///     1,328 names (look 109, D1). The collections are namespaced as the load order namespaces them
///     (<see cref="Tes3LoadOrderNamespacer" />): stamp 0 the first file, 1 and 2 the later ones.
/// </summary>
public sealed class Tes3CellMergeTests
{
    private const uint World = WorldspaceRecord.Tes3SyntheticExteriorFormId;
    private const float CellSize = 8192f;

    /// <summary>
    ///     Tribunal holds an empty copy of Seyda Neen's [-2,-9] (as Tribunal.esm does: 0 references) and a grid of
    ///     the same NAME that Morrowind.esm lacks. The world holds three cells: [-2,-9] once, under Morrowind's FormID
    ///     and with Morrowind's two references (an override without references does not empty the cell), [-3,-9] and
    ///     [-2,-10]. The worldspace lists them without a relink, as the Records tree's Cell Count reads it. Near
    ///     misses: the FormID-only merge (four cells, the worldspace four); an exterior keyed by its NAME (two: the
    ///     two Seyda Neen grids fold).
    /// </summary>
    [Fact]
    public void AnExteriorGridIsOneCellWhicheverPluginsHoldIt()
    {
        var morrowind = Plugin(0,
            Exterior(1, -2, -9, "Seyda Neen") with
            {
                PlacedObjects = [Reference(10, "ex_nord_door_01"), Reference(11, "rock")]
            },
            Exterior(2, -3, -9));
        var tribunal = Plugin(1, Exterior(1, -2, -9, "Seyda Neen"), Exterior(2, -2, -10, "Seyda Neen"));

        var merged = morrowind.MergeWith(tribunal);

        Assert.Equal(3, merged.Cells.Count);
        var seydaNeen = Assert.Single(merged.Cells, cell => cell is { GridX: -2, GridY: -9 });
        Assert.Equal(0x00000001u, seydaNeen.FormId);
        Assert.Equal(2, seydaNeen.PlacedObjects.Count);
        Assert.Single(merged.Cells, cell => cell is { GridX: -2, GridY: -10 });
        Assert.Equal(3, Assert.Single(merged.Worldspaces).Cells.Count);
        Assert.Equal(3, Assert.Single(merged.RelinkWorldspaceCells().Worldspaces).Cells.Count);
    }

    /// <summary>
    ///     "Vivec, High Fane" in both files (Tribunal spelling it in lower case) is one interior with both files'
    ///     references, under Morrowind's FormID and Tribunal's NAME (the later file's header). An interior named
    ///     "Ebonheart" stays apart from the exterior Ebonheart: four cells, three of them interiors. Near misses: an
    ///     exact-name key (two High Fanes: five cells, four interiors); one name key over interiors and exteriors (the
    ///     two Ebonheart cells fold: three cells).
    /// </summary>
    [Fact]
    public void AnInteriorIsOneCellByItsNameIgnoringCase()
    {
        var morrowind = Plugin(0,
            Interior(5, "Vivec, High Fane") with { PlacedObjects = [Reference(20, "furn_6th_ashaltar")] },
            Interior(6, "Ebonheart"),
            Exterior(7, 1, -13, "Ebonheart"));
        var tribunal = Plugin(1,
            Interior(5, "vivec, high fane") with { PlacedObjects = [Reference(21, "teleport_enabler")] },
            Interior(8, "Ebonheart, Grand Council Chambers"));

        var merged = morrowind.MergeWith(tribunal);

        Assert.Equal(4, merged.Cells.Count);
        Assert.Equal(3, merged.Cells.Count(cell => cell.IsInterior));
        var fane = Assert.Single(merged.Cells, cell => cell.IsInterior &&
            string.Equals(cell.FullName, "Vivec, High Fane", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(0x00000005u, fane.FormId);
        Assert.Equal("vivec, high fane", fane.FullName);
        Assert.Equal(2, fane.PlacedObjects.Count);
        Assert.Single(merged.Cells, cell => !cell.IsInterior && cell.EditorId == "Ebonheart");
    }

    /// <summary>
    ///     A response's Cell condition and a travel destination link a cell by its name (Tes3IdIndex). After the
    ///     fold "Vivec, High Fane" names one cell, the folded one, and its link reads the name alone. Near miss: the
    ///     FormID-only merge, where it names two cells and reads "Vivec, High Fane (2 cells of this name)".
    /// </summary>
    [Fact]
    public void ACellLinkNamesTheFoldedCellOnce()
    {
        var morrowind = Plugin(0, Interior(5, "Vivec, High Fane"));
        var tribunal = Plugin(1, Interior(5, "Vivec, High Fane"));

        var merged = tribunal.MergeWith(morrowind);
        var index = Tes3IdIndex.For(merged);
        var resolution = index.Resolve("vivec, high fane", Tes3ReferenceFields.Cells);

        Assert.Equal(0x00000005u, resolution.FormId);
        Assert.Equal(1, resolution.Definitions);
        Assert.Equal("Vivec, High Fane", index.Display(resolution));
    }

    /// <summary>
    ///     The later file is the higher load stamp, on either side of the merge: Explore &gt; Maps merges the Load
    ///     Order over the opened file, the Records and Dialogue tabs under it. Both give Tribunal's region and land
    ///     under Morrowind's FormID, and Tribunal's interior water level (an exterior stores none: the parser keeps a
    ///     level only on an interior, Tes3CellWater). Bloodmoon then stores neither region nor a level: Tribunal's
    ///     stay, as the engine's Load leaves an earlier level when a later record has no INTV or WHGT (0x4dcbb0).
    ///     Near miss: the merge's position deciding (the overlay winning), which gives the Records order Morrowind's
    ///     region, water 10 and land 1.
    /// </summary>
    [Fact]
    public void TheLaterStampWinsTheHeaderOnEitherSideOfTheMerge()
    {
        const string canalworks = "Vivec, Arena Canalworks";
        var morrowind = Plugin(0,
            Exterior(1, -2, 6, "Ald-ruhn") with { FullName = "West Gash Region", Heightmap = Land(1f) },
            Interior(5, canalworks) with { Flags = 0x03, WaterHeight = 10f });
        var tribunal = Plugin(1,
            Exterior(1, -2, 6, "Ald-ruhn") with { FullName = "Ashlands Region", Heightmap = Land(2f) },
            Interior(5, canalworks) with { Flags = 0x03, WaterHeight = 20f });
        var bloodmoon = Plugin(2, Exterior(1, -2, 6, "Ald-ruhn"), Interior(5, canalworks) with { Flags = 0x03 });

        var maps = morrowind.MergeWith(tribunal).Cells;
        var records = tribunal.MergeWith(morrowind).Cells;
        var three = morrowind.MergeWith(tribunal).MergeWith(bloodmoon).Cells;

        foreach (var cells in new[] { maps, records, three })
        {
            var cell = Assert.Single(cells, c => !c.IsInterior);
            Assert.Equal(0x00000001u, cell.FormId);
            Assert.Equal("Ashlands Region", cell.FullName);
            Assert.Null(cell.WaterHeight);
            Assert.Equal(2f, cell.Heightmap!.HeightOffset);

            var interior = Assert.Single(cells, c => c.IsInterior);
            Assert.Equal(20f, interior.WaterHeight);
        }
    }

    /// <summary>
    ///     A Tribunal door that leads to Tribunal's own copy of [-2,-9] leads, after the fold, to the cell kept under
    ///     Morrowind's FormID, in both merge orders; Morrowind's own door is unchanged. Near miss: the door left as it
    ///     was, leading to 0x01000001, which no merged cell holds.
    /// </summary>
    [Fact]
    public void ADoorToALaterPluginsCopyLeadsToTheKeptCell()
    {
        var morrowind = Plugin(0,
            Exterior(1, -2, -9, "Seyda Neen"),
            Interior(2, "Seyda Neen, Fargoth's House") with { PlacedObjects = [Door(3, 1)] });
        var tribunal = Plugin(1,
            Exterior(1, -2, -9, "Seyda Neen"),
            Interior(2, "Seyda Neen, Tribunal Shack") with { PlacedObjects = [Door(3, 1)] });

        foreach (var merged in new[] { morrowind.MergeWith(tribunal), tribunal.MergeWith(morrowind) })
        {
            var doors = merged.Cells.SelectMany(cell => cell.PlacedObjects).ToList();
            Assert.Equal(2, doors.Count);
            Assert.All(doors, door => Assert.Equal(0x00000001u, door.DestinationCellFormId));
            Assert.Contains(merged.Cells, cell => cell.FormId == 0x00000001u);
            Assert.DoesNotContain(merged.Cells, cell => cell.FormId == 0x01000001u);
        }
    }

    /// <summary>
    ///     The Load Order merged first (Tribunal then Bloodmoon, as LoadOrder.BuildMergedRecordsFrom merges its
    ///     entries), then the opened Morrowind.esm over it (Maps) or under it (Records), and the three files merged one
    ///     by one (SemanticSourceSet): each gives one Khuul cell under Morrowind's FormID with the three references of
    ///     Morrowind and Tribunal, and Bloodmoon's door, which led to Bloodmoon's own copy, leads to it. Near misses: a
    ///     fold that kept only the later file's references (fewer than three), or kept Tribunal's FormID on the
    ///     Records order (the door would lead to 0x01000001).
    /// </summary>
    [Fact]
    public void EveryMergeOrderFoldsTheThreeFilesAlike()
    {
        var morrowind = Plugin(0, Exterior(1, -9, 17, "Khuul") with
        {
            PlacedObjects = [Reference(10, "flora_ash_grass"), Reference(11, "rock")]
        });
        var tribunal = Plugin(1,
            Exterior(1, -9, 17, "Khuul") with { PlacedObjects = [Reference(10, "teleport_enabler")] });
        var bloodmoon = Plugin(2,
            Exterior(1, -9, 17, "Khuul"),
            Interior(2, "Khuul, Ship Cabin") with { PlacedObjects = [Door(3, 1)] });

        var loadOrder = tribunal.MergeWith(bloodmoon);
        var orders = new[]
        {
            morrowind.MergeWith(loadOrder),
            loadOrder.MergeWith(morrowind),
            morrowind.MergeWith(tribunal).MergeWith(bloodmoon)
        };

        foreach (var merged in orders)
        {
            Assert.Equal(2, merged.Cells.Count);
            var khuul = Assert.Single(merged.Cells, cell => cell is { GridX: -9, GridY: 17 });
            Assert.Equal(0x00000001u, khuul.FormId);
            Assert.Equal(3, khuul.PlacedObjects.Count(reference => reference.DestinationCellFormId is null));
            var door = Assert.Single(merged.Cells.SelectMany(cell => cell.PlacedObjects),
                reference => reference.DestinationCellFormId is not null);
            Assert.Equal(khuul.FormId, door.DestinationCellFormId);
        }
    }

    /// <summary>
    ///     A fold may keep a cell that is itself folded into a lower stamp in the same merge. The base holds Tribunal's
    ///     [0,0]; the overlay, a collection built by hand from two stamps, holds Bloodmoon's copy of it and then
    ///     Morrowind's. Bloodmoon's copy folds into Tribunal's cell, kept under Tribunal's FormID, which then folds
    ///     into Morrowind's: Bloodmoon's door, which led to its own copy, leads to Morrowind's cell. Near miss: one
    ///     step of the folded-away map (the door leads to Tribunal's 0x01000001, no longer a cell).
    /// </summary>
    [Fact]
    public void AFoldChainLeadsEveryDoorToTheEarliestCell()
    {
        var tribunal = Plugin(1, Exterior(1, 0, 0, "Vivec"));
        var bloodmoon = Plugin(2,
            Exterior(1, 0, 0, "Vivec"),
            Interior(2, "Vivec, Cabin") with { PlacedObjects = [Door(3, 1)] });
        var morrowind = Plugin(0, Exterior(1, 0, 0, "Vivec"));
        var overlay = new RecordCollection
        {
            IsTes3 = true,
            Cells = [.. bloodmoon.Cells, .. morrowind.Cells]
        };

        var merged = tribunal.MergeWith(overlay);

        Assert.Equal(2, merged.Cells.Count);
        var vivec = Assert.Single(merged.Cells, cell => !cell.IsInterior);
        Assert.Equal(0x00000001u, vivec.FormId);
        var door = Assert.Single(merged.Cells.SelectMany(cell => cell.PlacedObjects));
        Assert.Equal(0x00000001u, door.DestinationCellFormId);
    }

    /// <summary>
    ///     Each plugin synthesizes a marker for every named location it holds, so Tribunal's copy of one Ald-ruhn grid
    ///     gave a second "Ald-ruhn" label, at that grid's center. The merged load holds one, under Morrowind's marker
    ///     FormID, at the mean of the merged cells' centers, in both merge orders. Near misses: the FormID-keyed marker
    ///     merge (two markers); Tribunal's marker kept as it was (X -12288 instead of -8192).
    /// </summary>
    [Fact]
    public void ATownMarkerIsDerivedOnceFromTheMergedCells()
    {
        var morrowind = Plugin(0, Exterior(1, -2, 6, "Ald-ruhn"), Exterior(2, -1, 6, "Ald-ruhn"));
        var tribunal = Plugin(1, Exterior(1, -2, 6, "Ald-ruhn"));

        foreach (var merged in new[] { morrowind.MergeWith(tribunal), tribunal.MergeWith(morrowind) })
        {
            var marker = Assert.Single(merged.MapMarkers);
            Assert.Equal(0x00000064u, marker.FormId);
            Assert.Equal("Ald-ruhn", marker.MarkerName);
            Assert.Equal(-8192f, marker.X);
            Assert.Equal(6 * CellSize + CellSize / 2f, marker.Y);
        }
    }

    /// <summary>
    ///     The synthesis the parser keeps: one marker per exterior NAME ignoring case (the first spelling), at the mean
    ///     of its cells' centers, numbered from the next FormID; an unnamed exterior ("[x,y]") and an interior give
    ///     none. Near miss: a case-sensitive grouping (two Balmora markers).
    /// </summary>
    [Fact]
    public void BuildPlacesOneMarkerANameAtTheMeanOfItsCells()
    {
        List<CellRecord> cells =
        [
            Exterior(1, -3, -2, "Balmora"),
            Exterior(2, -4, -2, "Balmora"),
            Exterior(3, -3, -3, "BALMORA"),
            Exterior(4, 1, 1),
            Interior(5, "Balmora, Guild of Mages")
        ];
        var next = 40u;

        var markers = Tes3LocationMarkers.Build(cells, ref next);

        var marker = Assert.Single(markers);
        Assert.Equal(40u, marker.FormId);
        Assert.Equal(41u, next);
        Assert.Equal("Balmora", marker.MarkerName);
        Assert.True(marker.IsMapMarker);
        // The cells' centers: x -20480, -28672, -20480; y -12288, -12288, -20480.
        Assert.Equal((float)((-20480.0 - 28672.0 - 20480.0) / 3.0), marker.X);
        Assert.Equal((float)((-12288.0 - 12288.0 - 20480.0) / 3.0), marker.Y);
    }

    /// <summary>
    ///     Two plugins written to the TES3 layout, parsed by the real loader and merged as a Data Files folder
    ///     (SemanticSourceSet: source i stamped i): the exterior world holds the shared grid once beside the second
    ///     file's new grid, and the interior both files name is one cell. Near miss: the FormID-only merge (three
    ///     exterior cells, two interiors).
    /// </summary>
    [Fact]
    public async Task TwoParsedPluginsFoldTheirSharedCells()
    {
        var first = await LoadAsync(
            CellRecordBytes("Seyda Neen", 0, -2, -9),
            CellRecordBytes("Seyda Neen, Census and Excise Office", 1, 0, 0));
        var second = await LoadAsync(
            CellRecordBytes("Seyda Neen", 0, -2, -9),
            CellRecordBytes("", 0, -2, -8),
            CellRecordBytes("seyda neen, census and excise office", 1, 0, 0));
        var sources = new List<SemanticSource>
        {
            Source("Morrowind.esm", first.Records, first.Resolver),
            Source("Tribunal.esm", second.Records, second.Resolver)
        };

        var merged = new SemanticSourceSet(sources).BuildMergedRecords();

        Assert.NotNull(merged);
        Assert.Equal(2, Assert.Single(merged.Worldspaces).Cells.Count);
        Assert.Single(merged.Cells, cell => cell.IsInterior);
        Assert.Single(merged.Cells, cell => cell is { GridX: -2, GridY: -9 });
    }

    private static RecordCollection Plugin(int stamp, params CellRecord[] cells)
    {
        var list = cells.ToList();
        var next = 100u;
        var records = new RecordCollection
        {
            IsTes3 = true,
            Cells = list,
            Worldspaces = Tes3RecordParser.BuildWorldspaces(list, World),
            MapMarkers = Tes3LocationMarkers.Build(list, ref next)
        };
        return Tes3LoadOrderNamespacer.Namespaced(records, stamp);
    }

    private static CellRecord Exterior(uint formId, int x, int y, string? name = null)
    {
        return new CellRecord
        {
            FormId = formId,
            EditorId = name ?? $"[{x},{y}]",
            GridX = x,
            GridY = y,
            Flags = 0,
            WorldspaceFormId = World,
            CellWorldSize = CellSize
        };
    }

    private static CellRecord Interior(uint formId, string name)
    {
        return new CellRecord
        {
            FormId = formId,
            EditorId = name,
            FullName = name,
            Flags = 0x01
        };
    }

    private static PlacedReference Reference(uint formId, string baseId)
    {
        return new PlacedReference { FormId = formId, RecordType = "REFR", BaseEditorId = baseId };
    }

    private static PlacedReference Door(uint formId, uint destinationCellFormId)
    {
        return new PlacedReference
        {
            FormId = formId,
            RecordType = "REFR",
            BaseEditorId = "ex_nord_door_01",
            DestinationCellFormId = destinationCellFormId
        };
    }

    private static LandHeightmap Land(float offset)
    {
        return new LandHeightmap { HeightOffset = offset, HeightDeltas = new sbyte[33 * 33] };
    }

    /// <summary>A CELL of NAME and DATA (flags, grid x, grid y): flags 1 is an interior.</summary>
    private static byte[] CellRecordBytes(string name, int flags, int x, int y)
    {
        return Record("CELL", ("NAME", Z(name)), ("DATA", Join(S32(flags), S32(x), S32(y))));
    }

    private static SemanticSource Source(string fileName, RecordCollection records, FormIdResolver resolver)
    {
        return new SemanticSource
        {
            FilePath = fileName,
            FileType = AnalysisFileType.EsmFile,
            Records = records,
            Resolver = resolver
        };
    }
}
