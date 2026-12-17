using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Magic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     Every reference whose base record has a model gets that model, whatever the record's type, so the maps draw it.
///     Terminals, ingredients, clothes, apparatus, soul gems, scrolls, mines, hazards and placed lists once had none.
/// </summary>
public sealed class PlaceableModelTests
{
    private const uint World = 0x00010000;
    private const uint Cell = 0x00010001;
    private const uint Reference = 0x00020000;

    [Theory]
    [InlineData("TERM", "REFR")]
    [InlineData("INGR", "REFR")]
    [InlineData("CLOT", "REFR")]
    [InlineData("APPA", "REFR")]
    [InlineData("SLGM", "REFR")]
    [InlineData("SCRL", "REFR")]
    [InlineData("TRAP", "REFR")]
    [InlineData("CNCY", "REFR")]
    [InlineData("PROJ", "PGRE")]
    [InlineData("HAZD", "PHZD")]
    public void AReference_HasItsBasesModel(string baseType, string placedType)
    {
        ArgumentNullException.ThrowIfNull(baseType);
        const uint baseFormId = 0x00030001;
        var cell = CellPlacing(placedType, [baseFormId],
            (baseType, [EsmTestFileBuilder.BuildRecord(baseType, baseFormId, 0,
                ("EDID", Text("Thing")), ("MODL", Text(@"Things\Thing.nif")))]));

        Assert.Equal(@"Things\Thing.nif", Assert.Single(cell.AllPlacements()).ModelPath);
    }

    [Fact]
    public void APlacedList_ShowsAnEntryWithoutACondition()
    {
        const uint list = 0x00030001, inner = 0x00030002;
        const uint irradiated = 0x00030010, bush = 0x00030011, otherBush = 0x00030012;
        var cell = CellPlacing("REFR", [list, list, list],
            ("ACTI",
            [
                Model("ACTI", irradiated, "Irradiated.nif"), Model("ACTI", bush, "Bush01.nif"),
                Model("ACTI", otherBush, "Bush02.nif")
            ]),
            ("LVLI",
            [
                EsmTestFileBuilder.BuildRecord("LVLI", list, 0,
                    ("MODL", Text("BushMarker.nif")),
                    ("LVLO", Id(irradiated)), ("CTDA", new byte[32]), ("CTDA", new byte[32]),
                    ("LVLO", Id(bush)), ("LVLO", [1, 0, 0, 0, .. Id(inner), 1, 0, 0, 0])),
                EsmTestFileBuilder.BuildRecord("LVLI", inner, 0, ("LVLO", Id(otherBush)), ("LVLO", Id(list)))
            ]));

        // One reference after the other takes the next of the two.
        Assert.Equal(["Bush01.nif", "Bush02.nif", "Bush01.nif"],
            cell.PlacedObjects.OrderBy(p => p.FormId).Select(p => p.ModelPath));
    }

    [Fact]
    public void AListOfThingsWithoutModels_ShowsItsOwn()
    {
        const uint list = 0x00030001;
        var cell = CellPlacing("REFR", [list],
            ("LVLI", [EsmTestFileBuilder.BuildRecord("LVLI", list, 0, ("MODL", Text("Can.nif")), ("LVLO", Id(0x99)))]));

        Assert.Equal("Can.nif", Assert.Single(cell.PlacedObjects).ModelPath);
    }

    [Fact]
    public void Mines_AreDrawnAndFound()
    {
        var mine = new PlacedReference
        {
            FormId = 0x900,
            BaseFormId = 0xA00,
            RecordType = "PGRE",
            ModelPath = @"Weapons\Mine.nif",
            Scale = 1
        };
        var cell = new CellRecord { FormId = 0x800, PlacedHazards = [mine] };

        Assert.Equal(0x900u, Assert.Single(new WorldRenderCache().GetPlacementList(cell)).FormId);
        Assert.True(PlacedRefIndex.Build([cell]).TryGetEntry(0x900, out var entry));
        Assert.Same(cell, entry.Cell);
    }

    [Fact]
    public void Categories_SayWhatEachOneIs()
    {
        var records = new RecordCollection
        {
            Ingredients = [new IngredientRecord { FormId = 1 }],
            Projectiles = [new ProjectileRecord { FormId = 2 }],
            GenericRecords =
            [
                Generic(3, "LVLI", @"Landscape\Plants\BlackberryBush01.nif"),
                Generic(4, "LVLI", @"Landscape\Rocks\RockMarker.nif"),
                Generic(5, "LVLI", @"Markers\DummyMarkers\DummyMarkerFood01.nif"),
                Generic(6, "SLGM", @"Clutter\SoulGem\SoulGemPetty01.nif"),
                Generic(7, "HAZD", @"Effects\FXFire01.nif")
            ]
        };

        var categories = ObjectBoundsIndex.BuildCombined(records).Categories;

        Assert.Equal(
            [
                PlacedObjectCategory.Item, PlacedObjectCategory.Traps, PlacedObjectCategory.Plants,
                PlacedObjectCategory.Landscape, PlacedObjectCategory.Item, PlacedObjectCategory.Item,
                PlacedObjectCategory.Effects
            ],
            Enumerable.Range(1, 7).Select(id => categories[(uint)id]));
        // The preview model of a list is no model of its references.
        Assert.Equal([6u, 7u], ObjectBoundsIndex.BuildModelPathIndex(records).Keys.Order());
    }

    private static GenericEsmRecord Generic(uint formId, string type, string model)
    {
        return new GenericEsmRecord { FormId = formId, RecordType = type, ModelPath = model };
    }

    private static CellRecord CellPlacing(
        string placedType, uint[] bases, params (string Type, byte[][] Records)[] groups)
    {
        var builder = new EsmTestFileBuilder();
        foreach (var (type, records) in groups)
        {
            builder.AddTopLevelGrup(type, records);
        }

        builder.AddWorldspace(new EsmTestFileBuilder.WorldspaceData
        {
            FormId = World,
            EditorId = "TestWorld",
            ExteriorCells =
            [
                new EsmTestFileBuilder.CellData
                {
                    FormId = Cell,
                    EditorId = "Room",
                    GridX = 1,
                    GridY = 2,
                    TemporaryRefs =
                    [
                        .. bases.Select((formId, i) => new EsmTestFileBuilder.PlacedRefData
                        {
                            RecordType = placedType,
                            FormId = Reference + (uint)i,
                            BaseFormId = formId,
                            X = 4100,
                            Y = 8300,
                            Z = 64
                        })
                    ]
                }
            ]
        });
        var world = Assert.Single(builder.BuildAndAnalyze().Collection.Worldspaces, w => w.FormId == World);
        return Assert.Single(world.Cells, c => c.FormId == Cell);
    }

    private static byte[] Model(string type, uint formId, string path)
    {
        return EsmTestFileBuilder.BuildRecord(type, formId, 0, ("MODL", Text(path)));
    }

    private static byte[] Text(string value)
    {
        return Encoding.ASCII.GetBytes(value + "\0");
    }

    private static byte[] Id(uint formId)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, formId);
        return bytes;
    }
}
