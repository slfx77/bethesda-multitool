using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Rendering.TopDown;
using Slfx77.Multitool.Core.Operations;

namespace BethesdaMultitool.CLI.Rendering.Map;

/// <summary>
///     Writes one level of a top view's ladder to a PNG, streamed in <see cref="StripRows" />-row strips: each strip is
///     <see cref="TopDownRasterizer.Render" /> over the set (premultiplied, as a map tile is
///     <see cref="TopDownRasterizer.RenderInto" /> over the same set), turned straight
///     (<see cref="TopDownRasterizer.Unpremultiply" />) and fed to <see cref="TruecolorPngStreamWriter" />, the loop of
///     Arena's top view export, so a strip equals a GUI tile of the same set and level, byte for byte, once both are straight.
/// </summary>
internal static class TopDownPngExport
{
    /// <summary>The rows of one rendered strip.</summary>
    public const int StripRows = 256;

    /// <summary>Publishes a complete PNG, replacing an existing image only after generation succeeds.</summary>
    /// <param name="set">The surface set.</param>
    /// <param name="level">The ladder level, 0 the finest.</param>
    /// <param name="path">The PNG's path; its directory is created.</param>
    /// <param name="cancellationToken">Cancels rendering and the final prepublication boundary.</param>
    /// <returns>The image's size and how many of its pixels are fully transparent (no surface).</returns>
    public static (int Width, int Height, long TransparentPixels) Write(TopDownSurfaceSet set, int level, string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var width = set.Ladder.PixelWidth(level);
        var height = set.Ladder.PixelHeight(level);
        long transparent = 0;
        StagedStreamExport.WriteGeneratedAsync(path, (file, token) =>
        {
            using var png = new TruecolorPngStreamWriter(file, width, height);
            for (var first = 0; first < height; first += StripRows)
            {
                var rows = Math.Min(StripRows, height - first);
                var pixels = TopDownRasterizer.Render(set, level, 0, first, width, rows, token);
                TopDownRasterizer.Unpremultiply(pixels);
                for (var offset = 3; offset < pixels.Length; offset += 4)
                {
                    if (pixels[offset] == 0)
                    {
                        transparent++;
                    }
                }

                png.WriteRows(pixels);
            }

            png.Complete();
            return Task.CompletedTask;
        }, overwrite: true, cancellationToken: cancellationToken).GetAwaiter().GetResult();

        return (width, height, transparent);
    }
}
