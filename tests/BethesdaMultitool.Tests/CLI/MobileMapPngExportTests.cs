using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Map;
using BethesdaMultitool.Core.Formats.Png;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Portable presentation checks; glyph metrics and edge antialiasing are deliberately not pixel-pinned to Win2D.</summary>
public sealed class MobileMapPngExportTests : IMapShapeSource, IMapMarkerSource, IMapRasterTileSource, IMapViewRasterSource
{
    private static readonly Vector4 Green = new(0, 1, 0, 1);
    private static readonly Vector4 Red = new(1, 0, 0, 1);
    private static readonly byte[] Background = [20, 20, 25, 255];

    [Fact]
    public void EnlargedRasterPreservesRowsChannelsAndClippedSourceCoordinates()
    {
        byte[] pixels = [255, 0, 0, 255, 0, 255, 0, 255, 0, 0, 255, 255, 255, 255, 0, 255];
        var raster = new MapRaster(new DecodedImage(2, 2, pixels), new MapRectangle(-2, -2, 8, 8));
        var image = MobileMapPngExport.Render(Document([new MapLayer("raster", "", [raster], [])]), View(8));
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, Pixel(image, 0, 0));
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, Pixel(image, 3, 0));
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, Pixel(image, 0, 3));
        Assert.Equal(new byte[] { 255, 255, 0, 255 }, Pixel(image, 3, 3));
        Assert.Equal(Background, Pixel(image, 7, 7));
    }

    [Theory]
    [InlineData(MapRasterAlpha.Straight, 255, 128, 138, 10, 12)]
    [InlineData(MapRasterAlpha.Premultiplied, 128, 128, 138, 10, 12)]
    [InlineData(MapRasterAlpha.Opaque, 128, 0, 128, 0, 0)]
    [InlineData(MapRasterAlpha.Straight, 255, 0, 20, 20, 25)]
    public void RasterAlphaCompositesOverBackgroundWithoutMutatingBorrowedPixels(MapRasterAlpha alpha,
        byte red, byte opacity, int expectedRed, int expectedGreen, int expectedBlue)
    {
        byte[] source = [red, 0, 0, opacity];
        var raster = new MapRaster(new DecodedImage(1, 1, source), new MapRectangle(0, 0, 8, 8)) { Alpha = alpha };
        var image = MobileMapPngExport.Render(Document([new MapLayer("raster", "", [raster], [])]), View(8));
        var actual = Pixel(image, 3, 3);
        Assert.InRange(actual[0], expectedRed - 1, expectedRed + 1);
        Assert.InRange(actual[1], expectedGreen - 1, expectedGreen + 1);
        Assert.InRange(actual[2], expectedBlue - 1, expectedBlue + 1);
        Assert.Equal(255, actual[3]);
        Assert.Equal(new byte[] { red, 0, 0, opacity }, source);
    }

    [Fact]
    public void ReducedRasterRetainsColorAndBounds()
    {
        var pixels = Enumerable.Range(0, 64).SelectMany(_ => new byte[] { 255, 0, 0, 255 }).ToArray();
        var raster = new MapRaster(new DecodedImage(8, 8, pixels), new MapRectangle(2, 2, 4, 4));
        var image = MobileMapPngExport.Render(Document([new MapLayer("raster", "", [raster], [])]), View(8));
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, Pixel(image, 3, 3));
        Assert.Equal(Background, Pixel(image, 0, 0));
        Assert.Equal(Background, Pixel(image, 7, 7));
    }

    [Theory]
    [InlineData(MapShapeKind.Rectangle)]
    [InlineData(MapShapeKind.Ellipse)]
    [InlineData(MapShapeKind.Polygon)]
    [InlineData(MapShapeKind.Polyline)]
    public void ShapeVocabularyRetainsGeometryAndColors(MapShapeKind kind)
    {
        MapPoint[] points = kind switch
        {
            MapShapeKind.Polygon => [new(8, 8), new(56, 8), new(32, 56)],
            MapShapeKind.Polyline => [new(8, 32), new(56, 32)],
            _ => [new(8, 8), new(56, 56)]
        };
        var shape = new MapShape(kind, points, Green, kind == MapShapeKind.Polyline ? null : Green, 4);
        var image = MobileMapPngExport.Render(Document([new MapLayer("shape", "", [], [shape])]), View());
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, Pixel(image, 32, 32));
        Assert.Equal(Background, Pixel(image, 1, 1));
    }

    [Fact]
    public void LayersKeepRasterShapeMarkerThenFollowingLayerOrder()
    {
        var raster = new MapRaster(new DecodedImage(1, 1, new byte[] { 0, 0, 255, 255 }), new(0, 0, 64, 64));
        var first = new MapLayer("first", "", [raster], [Rectangle(8, 8, 48, 48, Green)])
        { Markers = [new MapMarker(1, new(32, 32), "")], MarkerStyle = new() { Diameter = 16 } };
        var second = new MapLayer("second", "", [], [Rectangle(28, 28, 8, 8, Red)]);
        var image = MobileMapPngExport.Render(Document([first, second]), View());
        Assert.Equal(new byte[] { 0, 0, 255, 255 }, Pixel(image, 2, 2));
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, Pixel(image, 12, 12));
        Assert.True(Pixel(image, 38, 32)[0] > 100); // White marker above the green shape.
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, Pixel(image, 32, 32));
    }

    [Fact]
    public void ExclusiveDefaultsExplicitChoicesAndSupersessionAreHonored()
    {
        var first = new MapLayer("first", "", [], [Rectangle(0, 0, 64, 64, Red)]) { ExclusiveGroupId = "ground" };
        var second = new MapLayer("second", "", [], [Rectangle(0, 0, 64, 64, Green)]) { ExclusiveGroupId = "ground" };
        var replacement = new MapLayer("replacement", "", [], [], false) { SupersedesLayerIds = ["first"] };
        var document = Document([first, second, replacement]);
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, Pixel(MobileMapPngExport.Render(document, View()), 32, 32));
        Assert.Equal(new byte[] { 0, 255, 0, 255 }, Pixel(MobileMapPngExport.Render(document, View(),
            new HashSet<string> { "second" }), 32, 32));
        Assert.Equal(Background, Pixel(MobileMapPngExport.Render(document, View(),
            new HashSet<string> { "first", "replacement" }), 32, 32));
        Assert.Throws<ArgumentException>(() => MobileMapPngExport.Render(document, View(),
            new HashSet<string> { "first", "second" }));
        Assert.Throws<ArgumentException>(() => MobileMapPngExport.Render(document, View(), new HashSet<string> { "missing" }));
    }

    [Fact]
    public void RotatedFootprintUsesHeadingAndDefaultCategoryAndDisabledFilters()
    {
        var legend = new MapLegend([new("shown", "", Green), new("hidden", "", Red, false)]);
        var layer = new MapLayer("markers", "", [], [])
        {
            Markers = [new(1, new(32, 32), "", 0, Math.PI / 2, new(-20, -8, 20, 8)),
                new(2, new(8, 8), "", 1), new(3, new(56, 56), "", 0, flags: MapMarkerStates.Disabled)],
            MarkerStyle = new() { FootprintMinimumScale = 0 }
        };
        var image = MobileMapPngExport.Render(Document([layer], legend), View());
        Assert.True(Pixel(image, 24, 16)[1] > 100);
        Assert.Equal(Background, Pixel(image, 12, 24));
        Assert.Equal(Background, Pixel(image, 8, 8));
        Assert.Equal(Background, Pixel(image, 56, 56));
    }

    [Fact]
    public void MarkerLabelsUseStrictZoomThresholdAndPerLayerLimitWithLiteralText()
    {
        var layer = new MapLayer("markers", "", [], [])
        {
            Markers = [new(1, new(0, -12), "100% @literal %[width]"), new(2, new(0, 12), "second")],
            MarkerStyle = new() { LabelMinimumScale = 1, MaximumLabels = 1 }
        };
        var document = Document([layer]);
        var hidden = MobileMapPngExport.Render(document, new(new(0, 0), 1, 256, 96));
        var shown = MobileMapPngExport.Render(document, new(new(0, 0), 2, 256, 96));
        Assert.Equal(Background, Pixel(hidden, 142, 36));
        Assert.Contains(Region(shown, 140, 16, 110, 16), value => value != Background[0]);
        Assert.All(Region(shown, 140, 64, 110, 16), value => Assert.Equal(Background[0], value));
    }

    [Fact]
    public void PropertyExpressionInLabelIsLiteralRatherThanImageMetadata()
    {
        static DecodedImage Label(string text) => MobileMapPngExport.Render(Document([
            new MapLayer("marker", "", [], []) { Markers = [new(1, new(-224, 0), text)] }
        ]), new(new(0, 0), 1, 512, 96));
        var literal = Label("%[width]");
        var expanded = Label("512");
        // Compare only the first glyph, away from either pill's right edge: pill width alone cannot pass this test.
        Assert.False(Region(literal, 44, 36, 8, 24).SequenceEqual(Region(expanded, 44, 36, 8, 24)));
    }

    [Fact]
    public void GridIsAboveGroundAndBelowForegroundShapes()
    {
        var ground = new MapLayer("ground", "", [], [Rectangle(0, 0, 64, 64, new(0, 0, 0, 1))])
        { ExclusiveGroupId = "ground" };
        var foreground = new MapLayer("foreground", "", [], [Rectangle(12, 12, 8, 8, Red)]);
        var grid = new MapGrid(new(0, 0), 16, 16, labelMinimumScale: double.PositiveInfinity);
        var image = MobileMapPngExport.Render(Document([ground, foreground], grid: grid), View());
        Assert.True(Pixel(image, 16, 8)[0] > 10);
        Assert.Equal(new byte[] { 255, 0, 0, 255 }, Pixel(image, 16, 16));
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, Pixel(image, 8, 8));
    }

    [Fact]
    public void GridLabelsHonorStrictThresholdAndInvertedCoordinateNumbers()
    {
        var hidden = MobileMapPngExport.Render(Document([], grid: new(new(0, 0), 32, 32, labelMinimumScale: 1)), View());
        var normal = MobileMapPngExport.Render(Document([], grid: new(new(0, 0), 32, 32)), View());
        var inverted = MobileMapPngExport.Render(Document([], grid: new(new(0, 0), 32, 32, true, 0, true)), View());
        Assert.All(Region(hidden, 2, 2, 28, 14), value => Assert.Equal(Background[0], value));
        Assert.Contains(Region(normal, 2, 2, 28, 14), value => value != Background[0]);
        Assert.False(normal.Pixels.Span.SequenceEqual(inverted.Pixels.Span));
    }

    [Theory]
    [InlineData(.5, 32)]
    [InlineData(32, 32.5)]
    [InlineData(4097, 32)]
    [InlineData(32, 4097)]
    public void OutputDimensionsMustBeBoundedIntegers(double width, double height) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => MobileMapPngExport.Render(Document([]), new(new(0, 0), 1, width, height)));

    [Theory]
    [InlineData("shapes")]
    [InlineData("markers")]
    [InlineData("tiles")]
    [InlineData("view")]
    public void EvenHiddenStreamedSourcesAreRejectedBeforeDestinationPublication(string kind)
    {
        var layer = new MapLayer("streamed", "", [], [], false)
        {
            ShapeSource = kind == "shapes" ? this : null,
            MarkerSource = kind == "markers" ? this : null,
            TileSource = kind == "tiles" ? this : null,
            ViewRasterSource = kind == "view" ? this : null
        };
        var directory = Directory.CreateTempSubdirectory("bmt-map-png-");
        try
        {
            var path = Path.Combine(directory.FullName, "map.png");
            File.WriteAllText(path, "keep");
            Assert.Throws<NotSupportedException>(() => MobileMapPngExport.Write(Document([layer]), View(), path));
            Assert.Equal("keep", File.ReadAllText(path));
            Assert.Single(directory.GetFiles());
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void CancellationPreservesExistingDestinationAndCreatesNoStagingFile()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-map-png-");
        try
        {
            var path = Path.Combine(directory.FullName, "map.png");
            File.WriteAllText(path, "keep");
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            Assert.Throws<OperationCanceledException>(() => MobileMapPngExport.Write(Document([]), View(), path,
                cancellationToken: cancellation.Token));
            Assert.Equal("keep", File.ReadAllText(path));
            Assert.Single(directory.GetFiles());
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void PublicationFailurePreservesDestinationDirectoryAndCleansStagingFile()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-map-png-");
        try
        {
            var target = Directory.CreateDirectory(Path.Combine(directory.FullName, "map.png"));
            var sentinel = Path.Combine(target.FullName, "sentinel.txt");
            File.WriteAllText(sentinel, "keep");
            var error = Record.Exception(() => MobileMapPngExport.Write(Document([]), View(1), target.FullName));
            Assert.True(error is IOException or UnauthorizedAccessException, error?.ToString() ?? "Publication unexpectedly succeeded.");
            Assert.Equal("keep", File.ReadAllText(sentinel));
            Assert.Empty(directory.GetFiles());
            Assert.Single(directory.GetDirectories());
        }
        finally { directory.Delete(true); }
    }

    [Fact]
    public void SuccessfulPublicationProducesDecodablePngAndReplacesExistingDestination()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-map-png-");
        try
        {
            var path = Path.Combine(directory.FullName, "map.png");
            File.WriteAllText(path, "old");
            MobileMapPngExport.Write(Document([]), View(1), path);
            var decoded = PngImageDecoder.Decode(File.ReadAllBytes(path));
            Assert.NotNull(decoded);
            Assert.Equal(1, decoded.Width);
            Assert.Equal(1, decoded.Height);
            Assert.Equal(Background, decoded.Pixels);
            Assert.Single(directory.GetFiles());
        }
        finally { directory.Delete(true); }
    }

    private static MapDocument Document(IReadOnlyList<MapLayer> layers, MapLegend? legend = null, MapGrid? grid = null) =>
        new(new InspectionDomain(new object(), 0, new object(), new object(), new object(), 0),
            new MapCoordinateSpace("fixture", null, "cells"), new(0, 0, 64, 64), layers, legend ?? MapLegend.Empty, grid);
    private static MapViewportState View(int edge = 64) => new(new(edge / 2d, edge / 2d), 1, edge, edge);
    private static MapShape Rectangle(double x, double y, double width, double height, Vector4 color) =>
        new(MapShapeKind.Rectangle, [new(x, y), new(x + width, y + height)], color, color, 0);
    private static byte[] Pixel(DecodedImage image, int x, int y) => image.Pixels.Slice((y * image.Width + x) * 4, 4).ToArray();
    private static IEnumerable<byte> Region(DecodedImage image, int x, int y, int width, int height) =>
        Enumerable.Range(y, height).SelectMany(row => Enumerable.Range(x, width).Select(column => Pixel(image, column, row)[0]));

    long IMapShapeSource.Generation => 0;
    long IMapMarkerSource.Generation => 0;
    long IMapRasterTileSource.Generation => 0;
    long IMapViewRasterSource.Generation => 0;
    double IMapMarkerSource.MaximumFootprintRadius => 0;
    IReadOnlyList<MapTileLevel> IMapRasterTileSource.Levels => throw new InvalidOperationException("A refused source must not be queried.");
    int IMapRasterTileSource.SelectLevel(double pixelsPerMapUnit) => throw new InvalidOperationException();
    ValueTask<MapRaster?> IMapRasterTileSource.LoadTileAsync(MapTileKey key, CancellationToken cancellationToken) => throw new InvalidOperationException();
    ValueTask<MapViewRaster?> IMapViewRasterSource.RenderAsync(MapViewRasterRequest request, CancellationToken cancellationToken) => throw new InvalidOperationException();
    void IMapShapeSource.Query(MapRectangle area, double scale, ICollection<MapShape> results, CancellationToken cancellationToken) => throw new InvalidOperationException();
    void IMapMarkerSource.Query(MapRectangle area, ICollection<MapMarker> results, CancellationToken cancellationToken) => throw new InvalidOperationException();
}
