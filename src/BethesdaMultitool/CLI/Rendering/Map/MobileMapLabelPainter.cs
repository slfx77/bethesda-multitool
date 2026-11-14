using System.Numerics;
using ImageMagick;
using ImageMagick.Drawing;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.CLI.Rendering.Map;

/// <summary>Draws explicit installed fonts; never changes ImageMagick's process-wide font configuration.</summary>
internal sealed class MobileMapLabelPainter
{
    private string? _markerFont;
    private string? _gridFont;

    /// <summary>Draws a ten-pixel label centered in the native marker's padded dark pill.</summary>
    internal void Marker(MagickImage canvas, string text, MapPoint center, double halfWidth, double opacity,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var draw = TextStyle(false);
        var metrics = draw.FontTypeMetrics(text, false)
                      ?? throw new InvalidDataException("The marker font returned no text metrics.");
        var left = center.X + halfWidth + 8;
        var top = center.Y - metrics.TextHeight / 2;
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
