using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm;

/// <summary>
///     The mines, projectiles and hazards a plugin places: each stands in its cell's own list with its record type,
///     base and place, and never among the objects the maps draw.
/// </summary>
public class PlacedHazardTests
{
    private const uint World = 0x00010000;
    private const uint Cell = 0x00010001;

    [Fact]
    public void MinesAndHazards_StandInTheirCellsOwnList()
    {
        var builder = new EsmTestFileBuilder();
        builder.AddWorldspace(new EsmTestFileBuilder.WorldspaceData
        {
            FormId = World,
            EditorId = "TestWorld",
            ExteriorCells =
            [
                new EsmTestFileBuilder.CellData
                {
                    FormId = Cell,
                    EditorId = "MineField",
                    GridX = 1,
                    GridY = 2,
                    TemporaryRefs =
                    [
                        Placed("REFR", 0x00020001, 0x00030001, 4100),
                        Placed("PGRE", 0x00020002, 0x00030002, 4200),
                        Placed("ACHR", 0x00020003, 0x00030003, 4300),
                        Placed("PHZD", 0x00020004, 0x00030004, 4400),
                        Placed("PMIS", 0x00020005, 0x00030005, 4500)
                    ]
                }
            ]
        });

        var world = Assert.Single(builder.BuildAndAnalyze().Collection.Worldspaces, w => w.FormId == World);
        var cell = Assert.Single(world.Cells, c => c.FormId == Cell);

        Assert.Equal([("REFR", 0x00020001u), ("ACHR", 0x00020003u)],
            cell.PlacedObjects.Select(p => (p.RecordType, p.FormId)).Order().Reverse());
        Assert.Equal(
            [("PGRE", 0x00020002u, 0x00030002u, 4200f), ("PHZD", 0x00020004u, 0x00030004u, 4400f),
                ("PMIS", 0x00020005u, 0x00030005u, 4500f)],
            cell.PlacedHazards.Select(p => (p.RecordType, p.FormId, p.BaseFormId, p.X)).Order());
        Assert.All(cell.PlacedHazards, p => Assert.Equal((8300f, 64f), (p.Y, p.Z)));
        Assert.Equal(5, cell.AllPlacements().Count());
    }

    [Fact]
    public void ALaterPlugin_ReplacesAMineAndKeepsTheOthers()
    {
        var master = Records([Hazard(0x900, 1f), Hazard(0x901, 2f)]);
        var plugin = Records([Hazard(0x901, 3f), Hazard(0x902, 4f)]);

        var cell = Assert.Single(master.MergeWith(plugin).Cells);

        Assert.Equal([(0x900u, 1f), (0x901u, 3f), (0x902u, 4f)],
            cell.PlacedHazards.Select(p => (p.FormId, p.X)).Order());
        Assert.Empty(cell.PlacedObjects);
    }

    [Fact]
    public void TheLoadOrderView_KeepsMinesOutOfThePlacedObjects()
    {
        var order = PluginLoadOrder.Create(["A.esm"], false, _ => []);
        var records = new RecordCollection
        {
            Cells =
            [
                new CellRecord
                {
                    FormId = 0x800,
                    Offset = 24,
                    PlacedObjects = [new PlacedReference { FormId = 0x900, BaseFormId = 0xA00, Offset = 72 }],
                    PlacedHazards =
                    [
                        new PlacedReference { FormId = 0x901, BaseFormId = 0xA01, RecordType = "PGRE", Offset = 100 }
                    ]
                }
            ]
        };
        var scan = new EsmRecordScanResult
        {
            MainRecords =
            [
                new DetectedMainRecord("CELL", 20, 0, 0x800, 24, false),
                new DetectedMainRecord("REFR", 20, 0, 0x900, 72, false),
                new DetectedMainRecord("PGRE", 20, 0, 0x901, 100, false)
            ],
            PlacementGroups =
            [
                new GrupHeaderInfo
                {
                    Offset = 48, GroupSize = 80, GroupType = 9, Label = BitConverter.GetBytes(0x800u)
                }
            ]
        };

        var view = LoadOrderSelectionView.FromParsedSources(order, [(order.Entries[0], records, scan)]);

        var cell = Assert.Single(view.Records.Cells);
        Assert.Equal(0x900u, Assert.Single(cell.PlacedObjects).FormId);
        Assert.Equal((0x901u, "PGRE"), Assert.Single(cell.PlacedHazards.Select(p => (p.FormId, p.RecordType))));
        Assert.Equal(2, view.PlacementComponents.Count());
    }

    [Theory]
    [InlineData("REFR", true, false)]
    [InlineData("ACHR", true, false)]
    [InlineData("ACRE", true, false)]
    [InlineData("PGRE", false, true)]
    [InlineData("PHZD", false, true)]
    [InlineData("PMIS", false, true)]
    [InlineData("PARW", false, true)]
    [InlineData("PBEA", false, true)]
    [InlineData("PFLA", false, true)]
    [InlineData("PCBE", false, true)]
    [InlineData("PCON", false, true)]
    [InlineData("PBAR", false, true)]
    [InlineData("PGRD", false, false)]
    [InlineData("LAND", false, false)]
    [InlineData("PROJ", false, false)]
    public void RecordTypes_AreReferencesOrHazards(string signature, bool reference, bool hazard)
    {
        Assert.Equal(reference, PlacedRecordTypes.IsReference(signature));
        Assert.Equal(hazard, PlacedRecordTypes.IsHazard(signature));
        Assert.Equal(reference || hazard, PlacedRecordTypes.IsPlaced(signature));
    }

    private static EsmTestFileBuilder.PlacedRefData Placed(string type, uint formId, uint baseFormId, float x)
    {
        return new EsmTestFileBuilder.PlacedRefData
        {
            RecordType = type,
            FormId = formId,
            BaseFormId = baseFormId,
            X = x,
            Y = 8300,
            Z = 64
        };
    }

    private static RecordCollection Records(List<PlacedReference> hazards)
    {
        return new RecordCollection { Cells = [new CellRecord { FormId = 0x800, PlacedHazards = hazards }] };
    }

    private static PlacedReference Hazard(uint formId, float x)
    {
        return new PlacedReference { FormId = formId, BaseFormId = 0xA00, RecordType = "PGRE", X = x };
    }
}
