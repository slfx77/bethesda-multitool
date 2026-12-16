using System.Globalization;
using BethesdaMultitool.CLI.Rendering.Map;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.VanBuren;
using Slfx77.Multitool.Core.Media;

namespace BethesdaMultitool.CLI.Commands.Classic;

/// <summary>
///     Writes the pictures of one Van Buren level through the same source and raster paths as its map: the top view
///     with the roofs off and on, the heights, the developers' area map and the walk grid, as many of the five as the
///     level has.
/// </summary>
internal static class VanBurenTopViewCommandSupport
{
    /// <summary>Writes one level's pictures.</summary>
    /// <param name="input">The install folder.</param>
    /// <param name="entryId">The level's catalog id.</param>
    /// <param name="storey">Refused: a level has one top view.</param>
    /// <param name="colors">Textures, the only value a level takes.</param>
    /// <param name="scale">A density of the map in pixels per world unit; null: the finest within 4,096 pixels.</param>
    /// <param name="outputDir">The destination directory.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The written pictures.</returns>
    /// <exception cref="InvalidOperationException">An option or the entry is not available.</exception>
    public static IReadOnlyList<ArenaMapRenderer.RenderedLayer> Export(string input, string entryId, string? storey,
        string colors, int? scale, string outputDir, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (storey is not null)
        {
            throw new InvalidOperationException("--storey is not available for a Van Buren level.");
        }

        if (colors != DaggerfallTopViewCommandSupport.TexturesColors)
        {
            throw new InvalidOperationException("A Van Buren level takes --colors textures only.");
        }

        return ExportAsync(input, entryId, scale, outputDir, cancellationToken).GetAwaiter().GetResult();
    }

    private static async Task<IReadOnlyList<ArenaMapRenderer.RenderedLayer>> ExportAsync(string input, string entryId,
        int? scale, string outputDir, CancellationToken cancellationToken)
    {
        await using var source = VanBurenWorldSource.Open(input);
        await source.LoadCatalogAsync(cancellationToken).ConfigureAwait(false);
        // The ids are in lower case; a level's name is accepted as the game spells it.
        if (!source.TryGetLevel(entryId.ToLowerInvariant(), out var file))
        {
            throw new InvalidOperationException("The Van Buren catalog lists no level " + entryId +
                                                "; render classic-world <install> --list shows the catalog.");
        }

        var level = await source.LoadLevelAsync(file, cancellationToken).ConfigureAwait(false);
        Directory.CreateDirectory(outputDir);
        var layers = new List<ArenaMapRenderer.RenderedLayer>(5);
        if (level.Scene is not null)
        {
            foreach (var (roofs, suffix, label) in new[]
                     {
                         (VanBurenWorldRoofs.Lifted, "top", "TOP VIEW, ROOFS OFF"),
                         (VanBurenWorldRoofs.On, "roofs", "TOP VIEW, ROOFS ON")
                     })
            {
                var set = await source.LoadSurfacesAsync(file, roofs, cancellationToken).ConfigureAwait(false);
                var at = OblivionPspTopViewCommandSupport.SelectLevel(set.Ladder, scale);
                var path = Output(suffix);
                var (width, height, transparent) = TopDownPngExport.Write(set, at, path, cancellationToken);
                layers.Add(new ArenaMapRenderer.RenderedLayer(path, label, width, height, set.Census.Materials.Count,
                    Report(set, at, scale is null, transparent)));
                if (roofs == VanBurenWorldRoofs.Lifted)
                {
                    layers.Add(WriteHeights(set, at, Output("height"), cancellationToken));
                }
            }
        }

        if (level.AreaMap is { } area)
        {
            layers.Add(WritePicture(area, Output("area"), "AREA MAP", "the developers' own picture"));
        }

        if (level.WalkGrid is { } grid)
        {
            layers.Add(WritePicture(VanBurenWorldMapBuilder.WalkGrid(grid), Output("walk"), "WALK GRID",
                VanBurenMapRenderer.DescribeWalkGrid(grid)));
        }

        return layers.Count > 0
            ? layers
            : throw new InvalidOperationException(file.Stem + " has no scene, area map or walk grid in this build.");

        string Output(string suffix)
        {
            return Path.Combine(outputDir, file.Stem + "_" + suffix + ".png");
        }
    }

    private static string Report(TopDownSurfaceSet set, int level, bool automatic, long transparent)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{set.Ladder.PixelsPerUnit(level)} px per world unit{(automatic ? " (automatic)" : string.Empty)}; " +
            $"{set.Census.TrianglesSeen:N0} triangles, {set.Census.TrianglesKept:N0} drawn; " +
            $"{transparent:N0} transparent pixels");
    }

    private static ArenaMapRenderer.RenderedLayer WriteHeights(TopDownSurfaceSet set, int level, string path,
        CancellationToken cancellationToken)
    {
        var (width, height) = (set.Ladder.PixelWidth(level), set.Ladder.PixelHeight(level));
        var ramp = TopDownHeightRamp.Of(set);
        var pixels = TopDownRasterizer.RenderHeights(set, level, 0, 0, width, height, ramp, cancellationToken);
        TopDownRasterizer.Unpremultiply(pixels);
        PngWriter.SaveRgba(pixels, width, height, path);
        return new ArenaMapRenderer.RenderedLayer(path, "HEIGHT", width, height, 0, ramp.Describe());
    }

    private static ArenaMapRenderer.RenderedLayer WritePicture(DecodedImage picture, string path, string label,
        string report)
    {
        PngWriter.SaveRgba(picture.Pixels.ToArray(), picture.Width, picture.Height, path);
        return new ArenaMapRenderer.RenderedLayer(path, label, picture.Width, picture.Height, 0, report);
    }
}
