using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

/// <summary>The objects of a pack-in stand where its reference does, turned and scaled with it.</summary>
public sealed class PackInCatalogTests
{
    private const uint PackIn = 0x100;
    private const uint Outer = 0x101;
    private const uint Wall = 0x200;
    private const uint Lamp = 0x201;

    [Fact]
    public void AGroupsObjects_StandWhereTheGroupDoes()
    {
        var group = Placed(0x900, PackIn) with { X = 100, Y = 200, Z = 300, RotZ = MathF.PI / 2, Scale = 2 };
        var map = Cell(0x800, group, Placed(0x901, Wall, "Door.nif"));
        var storage = Cell(0x801, Placed(0x910, Wall, "Wall.nif") with { X = 10, Scale = 3 },
            Placed(0x911, 0x202, @"Markers\StaticCollectionPivotDummy.nif"));

        var drawn = Cache(Catalog([map, storage], (PackIn, 0x801u))).GetPlacementList(map);

        Assert.Equal(["Door.nif", "Wall.nif"], drawn.Select(r => r.ModelPath).Order());
        var wall = drawn.Single(r => r.ModelPath == "Wall.nif");
        // The piece answers to the reference on the map.
        Assert.Equal(0x900u, wall.FormId);
        // A piece of the group stands where the same point of the turned and enlarged group is.
        var expected = Vector3.Transform(new Vector3(10, 0, 0),
            PlacedReferenceTransform.ComposeWorldMatrix(100, 200, 300, 0, 0, MathF.PI / 2, 2));
        Near(expected, wall.WorldMatrix.Translation);
        Near(new Vector3(100, 180, 300), wall.WorldMatrix.Translation);
        Assert.Equal(6f, new Vector3(wall.WorldMatrix.M11, wall.WorldMatrix.M12, wall.WorldMatrix.M13).Length(), 3);
    }

    [Fact]
    public void AGroupInsideAGroup_IsOpenedToo()
    {
        var map = Cell(0x800, Placed(0x900, Outer) with { X = 1000 });
        var outer = Cell(0x801, Placed(0x910, PackIn) with { X = 100 });
        var inner = Cell(0x802, Placed(0x920, Wall, "Wall.nif") with { X = 10 });

        var wall = Assert.Single(
            Cache(Catalog([map, outer, inner], (Outer, 0x801u), (PackIn, 0x802u))).GetPlacementList(map));

        Near(new Vector3(1110, 0, 0), wall.WorldMatrix.Translation);
        Assert.Equal(0x900u, wall.FormId);
    }

    [Fact]
    public void AGroupThatHoldsItself_Ends()
    {
        var map = Cell(0x800, Placed(0x900, PackIn));
        var storage = Cell(0x801, Placed(0x910, PackIn), Placed(0x911, Wall, "Wall.nif"));

        Assert.Equal(8, Cache(Catalog([map, storage], (PackIn, 0x801u))).GetPlacementList(map).Length);
    }

    [Fact]
    public void ADisabledGroup_HidesItsObjects()
    {
        var map = Cell(0x800, Placed(0x900, PackIn) with { IsInitiallyDisabled = true }, Placed(0x901, PackIn),
            Placed(0x902, PackIn));
        var storage = Cell(0x801, Placed(0x910, Wall, "Wall.nif"));
        var cache = Cache(Catalog([map, storage], (PackIn, 0x801u)));
        cache.XespDisabledRefs = new HashSet<uint> { 0x901 };

        Assert.Equal([(0x900u, true), (0x901u, true), (0x902u, false)],
            cache.GetPlacementList(map).Select(r => (r.FormId, r.IsInitiallyDisabled)).Order());
    }

    [Fact]
    public void AGroupsLamp_LightsTheRoom()
    {
        var map = Cell(0x800, Placed(0x900, PackIn) with { X = 100, Scale = 2 });
        var storage = Cell(0x801, Placed(0x910, Lamp) with { Z = 5 });
        var cache = Cache(Catalog([map, storage], (PackIn, 0x801u)));
        cache.LightIndex = new Dictionary<uint, LightRecord>
        {
            [Lamp] = new() { FormId = Lamp, Radius = 64, Color = 0xFFFFFF }
        };

        var lamp = Assert.Single(cache.GetPlacedLights(map));

        Near(new Vector3(100, 0, 10), lamp.Position);
        Assert.Equal((0x900u, 128f), (lamp.FormId, lamp.Radius));
    }

    [Fact]
    public void ALoadWithoutPackIns_HasNoCatalog()
    {
        Assert.Null(PackInCatalog.Build(new RecordCollection { Cells = [Cell(0x800)] }));
        // A pack-in whose storage cell is not loaded leaves its reference as it is.
        Assert.Null(PackInCatalog.Build(new RecordCollection
        {
            Cells = [Cell(0x800)],
            PackInCellFormIds = new Dictionary<uint, uint> { [PackIn] = 0x801 }
        }));
    }

    [Fact]
    public void TheParser_ReadsTheStorageCell()
    {
        var id = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(id, 0x00030002);
        var builder = new EsmTestFileBuilder();
        builder.AddTopLevelGrup("PKIN",
            EsmTestFileBuilder.BuildRecord("PKIN", 0x00030001, 0, ("EDID", Encoding.ASCII.GetBytes("Walls\0")),
                ("CNAM", id)));

        Assert.Equal([new KeyValuePair<uint, uint>(0x00030001, 0x00030002)],
            builder.BuildAndAnalyze().Collection.PackInCellFormIds);
    }

    private static WorldRenderCache Cache(PackInCatalog packIns)
    {
        return new WorldRenderCache { PackIns = packIns };
    }

    private static PackInCatalog Catalog(List<CellRecord> cells, params (uint PackIn, uint Cell)[] packIns)
    {
        var catalog = PackInCatalog.Build(new RecordCollection
        {
            Cells = cells,
            PackInCellFormIds = packIns.ToDictionary(p => p.PackIn, p => p.Cell)
        });
        Assert.NotNull(catalog);
        return catalog;
    }

    private static CellRecord Cell(uint formId, params PlacedReference[] placed)
    {
        return new CellRecord { FormId = formId, PlacedObjects = [.. placed] };
    }

    private static PlacedReference Placed(uint formId, uint baseFormId, string? model = null)
    {
        return new PlacedReference
        {
            FormId = formId,
            BaseFormId = baseFormId,
            RecordType = "REFR",
            ModelPath = model,
            Scale = 1
        };
    }

    private static void Near(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) < 0.01f, $"expected {expected}, was {actual}");
    }
}
