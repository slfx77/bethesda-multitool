using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData;

public sealed class MorrowindLocationSquareTests
{
    private const float CellSize = 8192f;

    [Theory]
    [InlineData(4f, 5f, 1f)]
    [InlineData(9f, 5f, 1f)]
    [InlineData(18f, 10f, 2f)]
    public void SquaresUseTheOriginalProportionWithAReadableMinimum(float pixelsPerCell, float side, float line)
    {
        var locations = new MorrowindLocationSquares([Cell("Balmora", 0, 0)], CellSize);
        var center = Assert.Single(locations.Centers(Place(1, "Balmora")));
        var zoom = pixelsPerCell / CellSize;
        var offset = new Vector2(0, pixelsPerCell);
        var square = locations.Bounds(center, zoom, offset);

        Assert.Equal(side, square.Width);
        Assert.Equal(side, square.Height);
        Assert.Equal(line, locations.StrokePixels(zoom));
        Assert.Equal(square.X, MathF.Round(square.X));
        Assert.Equal(square.Y, MathF.Round(square.Y));
        Assert.Equal(0xFFCAA560u, MorrowindLocationSquares.ColorArgb);
        if (pixelsPerCell == 9f) Assert.Equal(new MapMarkerScreenBounds(2, 2, 5, 5), square);
    }

    [Fact]
    public void AllSquaresSelectTheSamePlaceAndAnOverlapSelectsTheNearestVisibleSquare()
    {
        var locations = new MorrowindLocationSquares(
            [Cell("Balmora", 0, 0), Cell("BALMORA", 3, 0), Cell("Caldera", 1, 0)], CellSize);
        var balmora = Place(1, "Balmora");
        var caldera = Place(2, "Caldera");
        PlacedReference[] places = [balmora, caldera];
        var zoom = 1f / CellSize;
        var offset = new Vector2(12, 13);

        Assert.Same(balmora, locations.HitTest(places, new Vector2(12.75f, 12.5f), zoom, offset));
        Assert.Same(caldera, locations.HitTest(places, new Vector2(13.25f, 12.5f), zoom, offset));
        Assert.Same(balmora, locations.HitTest(places, new Vector2(15.5f, 12.5f), zoom, offset));
        Assert.Same(caldera, locations.HitTest([caldera], new Vector2(12.75f, 12.5f), zoom, offset));
        Assert.Null(locations.HitTest(places, new Vector2(13.25f, 22f), zoom, offset));
    }

    [Theory]
    [InlineData(9f)]
    [InlineData(18f)]
    public void ExportIncludesEveryVisibleSquareAndReservesOnlyOneLabelPerPlace(float pixelsPerCell)
    {
        var locations = new MorrowindLocationSquares(
            [Cell("Balmora", 0, 0), Cell("BALMORA", 2, 0), Cell("Caldera", 1, 0), Cell("[1,1]", 1, 1)], CellSize);
        var balmora = Place(1, "Balmora");
        var caldera = Place(2, "Caldera");
        PlacedReference[] places = [balmora, caldera];
        var zoom = pixelsPerCell / CellSize;
        var offset = new Vector2(0, pixelsPerCell);

        var fullBounds = WorldBounds(0, 2);
        var full = locations.ExportInputs(places, zoom, offset, pixelsPerCell * 3f, pixelsPerCell,
            fullBounds, fullBounds);
        Assert.Equal(3, full.Count);
        Assert.Single(full, entry => entry.Name == "Balmora");
        Assert.Single(full, entry => entry.Name == "Caldera");
        Assert.Single(full, entry => entry.Name is null);

        var crop = locations.ExportInputs(places, zoom, offset with { X = -pixelsPerCell * 2f },
            pixelsPerCell, pixelsPerCell, WorldBounds(2, 2), WorldBounds(2, 2));
        var visible = Assert.Single(crop);
        Assert.Equal("Balmora", visible.Name);
        Assert.Equal(CellSize * 2.5f, visible.WorldX);
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(9f)]
    [InlineData(528f)]
    public void TiledExportLabelsThePlaceOnlyInItsChosenCell(float pixelsPerCell)
    {
        var locations = new MorrowindLocationSquares([Cell("Vivec", 0, 0), Cell("Vivec", 1, 0)], CellSize);
        PlacedReference[] places = [Place(1, "Vivec")];
        var zoom = pixelsPerCell / CellSize;
        var westBounds = WorldBounds(0, 0);
        var eastBounds = WorldBounds(1, 1);
        var fullBounds = WorldBounds(0, 1);
        var westOffset = new Vector2(0, pixelsPerCell);
        var eastOffset = new Vector2(-pixelsPerCell, pixelsPerCell);

        var west = locations.ExportInputs(places, zoom, westOffset, pixelsPerCell, pixelsPerCell,
            westBounds, fullBounds);
        var east = locations.ExportInputs(places, zoom, eastOffset, pixelsPerCell, pixelsPerCell,
            eastBounds, fullBounds);

        Assert.Equal(CellSize * 0.5f, Assert.Single(west, item => item.Name == "Vivec").WorldX);
        Assert.Contains(east, item => item.WorldX == CellSize * 1.5f);
        Assert.All(east, item => Assert.Null(item.Name));

        var cropped = locations.ExportInputs(places, zoom, eastOffset, pixelsPerCell, pixelsPerCell,
            eastBounds, eastBounds);

        Assert.Equal(CellSize * 1.5f, Assert.Single(cropped, item => item.Name == "Vivec").WorldX);
    }

    private static WorldMapExportWorldBounds WorldBounds(int minX, int maxX) =>
        WorldMapExportPlan.GetWorldBoundsChecked(minX, maxX, 0, 0, CellSize);

    private static CellRecord Cell(string name, int x, int y) => new() { EditorId = name, GridX = x, GridY = y };

    private static PlacedReference Place(uint id, string name) => new()
    {
        FormId = id, IsMapMarker = true, MarkerName = name, RecordType = "REFR",
        X = CellSize / 2f, Y = CellSize / 2f
    };
}
