using System.Numerics;
using ImageMagick;
using ImageMagick.Drawing;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.MapExport;

/// <summary>Draws explicit installed fonts; never changes ImageMagick's process-wide font configuration.</summary>
internal sealed class MobileMapLabelPainter
{
    private string? _markerFont;
    private string? _gridFont;

    /// <summary>Draws a ten-pixel label beside its marker, keeping fitting padded pills inside the image.</summary>
    internal void Marker(MagickImage canvas, string text, MapPoint center, double halfWidth, double opacity,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var draw = TextStyle(false);
        var metrics = draw.FontTypeMetrics(text, false)
                      ?? throw new InvalidDataException("The marker font returned no text metrics.");
        var origin = MarkerOrigin(center, halfWidth, metrics.TextWidth, metrics.TextHeight, canvas.Width, canvas.Height);
        var left = origin.X;
        var top = origin.Y;
        new Drawables()
            .FillColor(MobileMapVectorPainter.Color(new Vector4(0, 0, 0, 200 / 255f), opacity))
            .StrokeColor(MobileMapVectorPainter.Color(new Vector4(1, 1, 1, 90 / 255f), opacity))
            .StrokeWidth(.5).RoundRectangle(left - 4, top - 2, left + metrics.TextWidth + 4,
                top + metrics.TextHeight + 2, 3, 3).Draw(canvas);
        token.ThrowIfCancellationRequested();
        draw.FillColor(MobileMapVectorPainter.Color(MapViewOptions.WorldMap.MarkerLabelColor, opacity))
            .Text(left, top + metrics.Ascent, text).Draw(canvas);
        token.ThrowIfCancellationRequested();
    }

    /// <summary>Places measured marker text right, then left, then clamps its padded pill to the image.</summary>
    /// <param name="center">The unchanged projected marker center.</param>
    /// <param name="halfWidth">The existing marker radius or footprint label offset.</param>
    /// <param name="textWidth">The installed font's measured text width.</param>
    /// <param name="textHeight">The installed font's measured text height.</param>
    /// <param name="width">The output image width in pixels.</param>
    /// <param name="height">The output image height in pixels.</param>
    /// <returns>The text's top-left origin; the original baseline calculation remains unchanged.</returns>
    /// <remarks>O(1) time and space. Padding plus one pixel contains the pill's stroke and edge antialiasing.
    /// This changes presentation placement only; marker coordinates, text, font size and map framing are retained.
    /// Oversized labels keep the existing successful clipped rendering at a bounded origin.</remarks>
    internal static MapPoint MarkerOrigin(MapPoint center, double halfWidth, double textWidth, double textHeight,
        double width, double height)
    {
        var minimumX = Math.Min(5, width / 2);
        var minimumY = Math.Min(3, height / 2);
        var maximumX = Math.Max(minimumX, width - 5 - textWidth);
        var maximumY = Math.Max(minimumY, height - 3 - textHeight);

        var left = center.X + halfWidth + 8;
        if (left > maximumX)
        {
            left = center.X - halfWidth - 8 - textWidth;
        }
        return new MapPoint(Math.Clamp(left, minimumX, maximumX),
            Math.Clamp(center.Y - textHeight / 2, minimumY, maximumY));
    }

    /// <summary>Draws a grid label only when its font metrics fit the projected inset.</summary>
    internal void Grid(MagickImage canvas, string text, double x, double y, double availableWidth,
        double availableHeight, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var draw = TextStyle(true);
        var metrics = draw.FontTypeMetrics(text, false)
                      ?? throw new InvalidDataException("The grid font returned no text metrics.");
        if (metrics.TextWidth > availableWidth || metrics.TextHeight > availableHeight) return;
        draw.FillColor(MobileMapVectorPainter.Color(new Vector4(1, 1, 1, 100 / 255f)))
            .Text(x, y + metrics.Ascent, text).Draw(canvas);
        token.ThrowIfCancellationRequested();
    }

    /// <summary>ImageMagick sizes fonts in points: 7.5 points at 96 DPI equals the native ten-DIP labels.</summary>
    private Drawables TextStyle(bool grid)
    {
        var font = grid ? _gridFont ??= FindFont(true) : _markerFont ??= FindFont(false);
        var draw = new Drawables();
        draw.Density(96).Font(font).FontPointSize(7.5).StrokeColor(MagickColors.Transparent)
            .StrokeWidth(0).EnableTextAntialias();
        return draw;
    }

    /// <summary>Chooses only the named Windows fonts or their Linux DejaVu counterparts; missing fonts are an error.</summary>
    private static string FindFont(bool grid)
    {
        string[] candidates;
        string name;
        if (OperatingSystem.IsWindows())
        {
            name = grid ? "Consolas" : "Segoe UI";
            candidates = [Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts),
                grid ? "consola.ttf" : "segoeui.ttf")];
        }
        else if (OperatingSystem.IsLinux())
        {
            name = grid ? "DejaVu Sans Mono" : "DejaVu Sans";
            var file = grid ? "DejaVuSansMono.ttf" : "DejaVuSans.ttf";
            candidates = ["/usr/share/fonts/truetype/dejavu/" + file, "/usr/share/fonts/dejavu/" + file];
        }
        else throw new PlatformNotSupportedException("Mobile map labels require Windows Segoe UI/Consolas or Linux DejaVu fonts.");

        return candidates.FirstOrDefault(File.Exists)
               ?? throw new FileNotFoundException($"Mobile map labels require the installed {name} font. Expected: " +
                                                   string.Join(" or ", candidates));
    }
}
