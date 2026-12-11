using BethesdaMultitool.Core.Imaging;
using ImageMagick;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Operations;

namespace BethesdaMultitool.Core.Worlds.MapExport;

/// <summary>Exports the materialized Shadowkey and Travels map presentation without rebuilding game geometry.</summary>
/// <remarks>
///     The caller retains the document's source lease throughout the call. The viewport is in pixels at 96 DPI.
///     WorldMap defaults apply: solid background, grid on, filtering off, default categories, no disabled markers or
///     transient selection. Layer order, marker decisions and coordinate transforms follow the native map view.
///     ImageMagick's reduced-raster filtering, glyph metrics and antialiasing differ from Win2D; this is not a claim
///     of pixel-identical native output. Existing raster rows are never flipped or reinterpreted as game coordinates.
/// </remarks>
internal static class MobileMapPngExport
{
    /// <summary>Maximum output edge; limits both managed output and native drawing surfaces.</summary>
    internal const int MaximumEdge = 4096;

    /// <summary>Renders completely before atomically publishing a PNG; failure preserves an existing destination.</summary>
    public static void Write(MapDocument document, MapViewportState viewport, string outputPath,
        IReadOnlySet<string>? visibleLayerIds = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        var image = Render(document, viewport, visibleLayerIds, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var png = TruecolorPngEncoder.Encode(image.Width, image.Height, image.Pixels.Span, alpha: true);
        cancellationToken.ThrowIfCancellationRequested();
        StagedStreamExport.WriteGeneratedAsync(outputPath,
                (stream, token) => stream.WriteAsync(png, token).AsTask(), overwrite: true,
                cancellationToken: cancellationToken)
            .GetAwaiter().GetResult();
    }

    /// <summary>Renders a bounded, top-left-origin, straight RGBA image using the document's existing layers.</summary>
    internal static DecodedImage Render(MapDocument document, MapViewportState viewport,
        IReadOnlySet<string>? visibleLayerIds = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(viewport);
        cancellationToken.ThrowIfCancellationRequested();
        var width = Dimension(viewport.ViewportWidth);
        var height = Dimension(viewport.ViewportHeight);
        var visible = Visibility(document, visibleLayerIds, cancellationToken);
        var categories = document.Legend.Categories.Where(category => category.VisibleByDefault)
            .Select(category => category.Id).ToHashSet(StringComparer.Ordinal);
        var markers = new List<MapMarkerDrawItem>();
        MapMarkerDrawPlan.Build(document, viewport, visible, categories, false, markers, cancellationToken);
        using var canvas = new MagickImage(MobileMapVectorPainter.Color(MapViewOptions.WorldMap.BackgroundColor),
            (uint)width, (uint)height)
        {
            Density = new Density(96),
            ColorSpace = ColorSpace.sRGB
        };
        canvas.Progress += (_, progress) => progress.Cancel = cancellationToken.IsCancellationRequested;
        var labels = new MobileMapLabelPainter();
        try
        {
            var gridAfter = document.Grid is null ? int.MinValue : GridPosition(document);
            if (gridAfter == -1) MobileMapGridPainter.Draw(canvas, document.Grid!, viewport, labels, cancellationToken);
            var nextMarker = 0;
            for (var index = 0; index < document.Layers.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var layer = document.Layers[index];
                if (visible.Contains(layer.Id))
                {
                    foreach (var raster in layer.Rasters)
                        MobileMapRasterPainter.Draw(canvas, raster, viewport, cancellationToken);
                    foreach (var shape in layer.Shapes)
                        MobileMapVectorPainter.DrawShape(canvas, shape, viewport, cancellationToken);
                }

                while (nextMarker < markers.Count && markers[nextMarker].LayerIndex == index)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    MobileMapVectorPainter.DrawMarker(canvas, markers[nextMarker++], labels, cancellationToken);
                }

                if (index == gridAfter)
                    MobileMapGridPainter.Draw(canvas, document.Grid!, viewport, labels, cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            using var pixels = canvas.GetPixels();
            var rgba = pixels.ToByteArray(PixelMapping.RGBA)
                       ?? throw new InvalidDataException("The mobile map renderer returned no pixels.");
            cancellationToken.ThrowIfCancellationRequested();
            return new DecodedImage(width, height, rgba);
        }
        catch (MagickException) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
    }

    /// <summary>Admits only integral output sizes before native allocation.</summary>
    private static int Dimension(double value)
    {
        if (value < 1 || value > MaximumEdge || value != Math.Truncate(value))
            throw new ArgumentOutOfRangeException(nameof(value), "Map output dimensions must be integers from 1 to 4096.");
        return (int)value;
    }

    /// <summary>Resolves initial radio choices and supersession; an explicit ambiguous choice is an error.</summary>
    private static HashSet<string> Visibility(MapDocument document, IReadOnlySet<string>? requested,
        CancellationToken token)
    {
        var visible = new HashSet<string>(StringComparer.Ordinal);
        var groups = new HashSet<string>(StringComparer.Ordinal);
        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (var layer in document.Layers)
        {
            token.ThrowIfCancellationRequested();
            known.Add(layer.Id);
            // Refuse even hidden unsupported content, so an export never silently loses a source-backed layer.
            if (layer.TileSource is not null || layer.MarkerSource is not null || layer.ShapeSource is not null ||
                layer.ViewRasterSource is not null)
                throw new NotSupportedException($"Map layer '{layer.Id}' has streamed content; this export requires materialized layers.");
            if (!(requested?.Contains(layer.Id) ?? layer.Visible)) continue;
            if (layer.ExclusiveGroupId is { } group && !groups.Add(group))
            {
                if (requested is not null)
                    throw new ArgumentException($"Select at most one layer from map group '{group}'.", nameof(requested));
                continue;
            }

            visible.Add(layer.Id);
        }

        if (requested is not null && requested.Any(id => !known.Contains(id)))
            throw new ArgumentException("A selected map layer does not exist in the document.", nameof(requested));
        var superseded = document.Layers.Where(layer => visible.Contains(layer.Id))
            .SelectMany(layer => layer.SupersedesLayerIds).ToHashSet(StringComparer.Ordinal);
        visible.ExceptWith(superseded);
        return visible;
    }

    /// <summary>Matches NativeMapRenderer: grid over background layers, before marker-bearing foreground layers.</summary>
    private static int GridPosition(MapDocument document)
    {
        var position = -1;
        for (var index = 0; index < document.Layers.Count; index++)
            if (document.Layers[index].ExclusiveGroupId is not null) position = index;
        if (position >= 0) return position;
        while (position + 1 < document.Layers.Count && document.Layers[position + 1].Markers.Count == 0)
            position++;
        return position;
    }
}
