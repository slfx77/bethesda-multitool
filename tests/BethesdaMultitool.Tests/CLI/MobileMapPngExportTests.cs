using System.Numerics;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Worlds.MapExport;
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

    /// <summary>Measured pills keep the ordinary right placement and fit at each edge without moving the marker.</summary>
    /// <param name="x">The projected marker x coordinate.</param>
    /// <param name="y">The projected marker y coordinate.</param>
    /// <param name="textWidth">The measured text width.</param>
    /// <param name="expectedX">The independently specified text origin x.</param>
    /// <param name="expectedY">The independently specified text origin y.</param>
    [Theory]
    [InlineData(64, 48, 90, 77, 42)]
    [InlineData(252, 48, 90, 149, 42)]
    [InlineData(0, 48, 90, 13, 42)]
    [InlineData(64, 0, 90, 77, 3)]
    [InlineData(64, 96, 90, 77, 81)]
    [InlineData(128, 48, 240, 5, 42)]
    public void MarkerLabelPlacementRetainsMeasuredPaddingAtEdges(double x, double y, double textWidth,
        double expectedX, double expectedY)
    {
        var origin = MobileMapLabelPainter.MarkerOrigin(new(x, y), 5, textWidth, 12, 256, 96);
        Assert.Equal(new MapPoint(expectedX, expectedY), origin);
        Assert.InRange(origin.X - 4, 1, 255 - textWidth - 8);
        Assert.InRange(origin.Y - 2, 1, 95 - 12 - 4);
    }

    /// <summary>The eastmost Dawnstar name's final digit changes actual label pixels inside the exported image.</summary>
    [Fact]
    public void EastmostMarkerRetainsTheNameSuffixWithoutMovingTheMarker()
    {
        static DecodedImage Label(string text) => MobileMapPngExport.Render(Document([
            new MapLayer("marker", "", [], []) { Markers = [new(1, new(252, 48), text)] }
        ]), new(new(128, 48), 1, 256, 96), cancellationToken: TestContext.Current.CancellationToken);

        var original = Label("Ice Tribe Haven 3");
        var changedSuffix = Label("Ice Tribe Haven 8");
        // The old right-only placement put the entire name beyond the image; the marker alone cannot pass this.
        Assert.False(Region(original, 0, 24, 240, 48).SequenceEqual(Region(changedSuffix, 0, 24, 240, 48)));
        Assert.Equal(Pixel(original, 252, 48), Pixel(changedSuffix, 252, 48));
        Assert.NotEqual(Background, Pixel(original, 252, 48));
    }

    /// <summary>Labels larger than the output retain successful clipped drawing instead of adding an export refusal.</summary>
    /// <param name="edge">A supported output edge shorter than the measured label.</param>
    /// <param name="expectedX">The bounded horizontal text origin.</param>
    /// <param name="expectedY">The vertical origin, centered whenever the text height fits.</param>
    [Theory]
    [InlineData(1, .5, .5)]
    [InlineData(2, 1, 1)]
    [InlineData(8, 4, 3)]
    [InlineData(32, 5, 10)]
    public void OversizedMarkerLabelsStillRenderInSmallViewports(int edge, double expectedX, double expectedY)
    {
        var origin = MobileMapLabelPainter.MarkerOrigin(new(edge / 2d, edge / 2d), 5, 200, 12, edge, edge);
        Assert.Equal(new MapPoint(expectedX, expectedY), origin);
        var image = MobileMapPngExport.Render(Document([
            new MapLayer("marker", "", [], []) { Markers = [new(1, new(edge / 2d, edge / 2d), "Ice Tribe Haven 3")] }
        ]), View(edge), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(edge, image.Width);
        Assert.Equal(edge, image.Height);
        Assert.Equal(edge * edge * 4, image.Pixels.Length);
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

    /// <summary>
    ///     The CLI draws what Shared's grid draw plan decides: a unit grid at 1.341 pixels a cell (the fitted 1995
    ///     Daggerfall demo world map) draws no line, so every pixel keeps the background, where the former 401-line
    ///     clamp tinted the whole view; at 5 pixels a cell the vertical line at map x 32 (pixel 32) is drawn.
    /// </summary>
    [Fact]
    public void GridDrawsNoTintBelowFourDipAndLinesAbove()
    {
        var token = TestContext.Current.CancellationToken;
        var grid = new MapGrid(new(0, 0), 1, 1, labelMinimumScale: double.PositiveInfinity);
        var dense = MobileMapPngExport.Render(Document([], grid: grid), new(new(32, 32), 1.341, 64, 64),
            cancellationToken: token);
        var resolved = MobileMapPngExport.Render(Document([], grid: grid), new(new(32, 32), 5, 64, 64),
            cancellationToken: token);
        Assert.All(Region(dense, 0, 0, 64, 64), value => Assert.Equal(Background[0], value));
        Assert.True(Pixel(resolved, 32, 10)[0] > Background[0]);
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
