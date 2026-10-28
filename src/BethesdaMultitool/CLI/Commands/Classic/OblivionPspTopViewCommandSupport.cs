using System.Globalization;
using BethesdaMultitool.CLI.Rendering.Map;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Operations;

namespace BethesdaMultitool.CLI.Commands.Classic;

/// <summary>
///     Writes an exact Oblivion PSP catalog entry's default top view, or its explicitly selected stored-color world
///     picture, through the same source and raster paths as the map. The source owns the directory or mounted disc
///     until publication completes; disposal also retires any lazy tile source the stored-picture load creates.
/// </summary>
internal static class OblivionPspTopViewCommandSupport
{
    /// <summary>The explicit alternative picture: the world's stored-color raster, without placed objects or markers.</summary>
    public const string StoredColors = "stored";

    /// <summary>Writes one catalog entry's map picture; no missing or unsupported mode silently falls back.</summary>
    /// <param name="input">The extracted UMD tree, or ISO/CHD image.</param>
    /// <param name="entryId">The exact catalog identity.</param>
    /// <param name="storey">Refused: PSP zones have no storey selection.</param>
    /// <param name="colors">Textures (the default) or stored.</param>
    /// <param name="scale">An available integer density in pixels per world unit; null chooses a bounded map level.</param>
    /// <param name="outputDir">The destination directory.</param>
    /// <param name="cancellationToken">Cancels loading, rendering and staged publication.</param>
    /// <returns>The one published picture and its report.</returns>
    /// <exception cref="InvalidOperationException">An option or entry is unavailable.</exception>
    /// <exception cref="InvalidDataException">A scene instance cannot be drawn.</exception>
    public static IReadOnlyList<ArenaMapRenderer.RenderedLayer> Export(string input, string entryId, string? storey,
        string colors, int? scale, string outputDir, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!OblivionPspWorldIds.TryParseZone(entryId, out _))
        {
            throw new InvalidOperationException("Oblivion PSP --world-entry requires an exact catalog id oblivion-psp/zone/NAME.");
        }

        if (storey is not null)
        {
            throw new InvalidOperationException("--storey is not available for an Oblivion PSP zone; it has one top view.");
        }

        if (colors is not (DaggerfallTopViewCommandSupport.TexturesColors or StoredColors))
        {
            throw new InvalidOperationException("Oblivion PSP --colors takes textures or stored; " + colors + " is not available.");
        }

        if (colors == StoredColors && scale is not null)
        {
            throw new InvalidOperationException("--scale applies to the textured top view; the stored-color picture keeps its own size.");
        }

        var source = OblivionPspWorldSource.Open(input);
        try
        {
            var catalog = source.LoadCatalogAsync(cancellationToken).AsTask().GetAwaiter().GetResult();
            if (!catalog.TryGetEntry(entryId, out var entry))
            {
                throw new InvalidOperationException("The Oblivion PSP catalog lists no entry " + entryId + ".");
            }

            // The catalog identity remains in the report; only the file stem is made portable across host filesystems.
            var stem = string.Concat(entryId.Select(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.' ? c : '_'));
            if (colors == StoredColors)
            {
                var map = source.LoadMapAsync(entry, cancellationToken).AsTask().GetAwaiter().GetResult() ??
                          throw new InvalidOperationException(entryId + " offers no Oblivion PSP map.");
                var image = map.Picture.Image;
                var path = Path.Combine(outputDir, stem + "_stored.png");
                StagedStreamExport.WriteGeneratedAsync(path, async (stream, token) =>
                {
                    token.ThrowIfCancellationRequested();
                    var encoded = TruecolorPngEncoder.Encode(image.Width, image.Height, image.Pixels.Span, true);
                    await stream.WriteAsync(encoded, token).ConfigureAwait(false);
                }, overwrite: true, cancellationToken: cancellationToken).GetAwaiter().GetResult();
                var label = map.Zone.World?.IsPrelit == true
                    ? OblivionPspWorldMapBuilder.PrelitLabel
                    : OblivionPspWorldMapBuilder.ShadedLabel;
                return [new ArenaMapRenderer.RenderedLayer(path, label, image.Width, image.Height, 0,
                    entryId + "; stored-color world picture; no placed objects or markers")];
            }

            var set = source.BuildTopViewAsync(entry, cancellationToken).GetAwaiter().GetResult();
            if (set.Census.FailedInstances.Count > 0)
            {
                throw new InvalidDataException("The top view of " + entryId + " has failed instance(s), which the 2D map refuses too: " +
                                               string.Join("; ", set.Census.FailedInstances.Select(static failure =>
                                                   failure.ModelKey + ": " + failure.Reason)));
            }

            var level = SelectLevel(set.Ladder, scale);
            var output = Path.Combine(outputDir, stem + "_top.png");
            var (width, height, transparent) = TopDownPngExport.Write(set, level, output, cancellationToken);
            var report = string.Create(CultureInfo.InvariantCulture,
                $"{entryId}; {set.Ladder.PixelsPerUnit(level)} px per world unit{(scale is null ? " (automatic)" : string.Empty)}; level {level}; {set.Census.Instances} instance(s); {set.Census.TrianglesKept} triangle(s); {transparent} transparent pixel(s); the map's default layer");
            return [new ArenaMapRenderer.RenderedLayer(output, OblivionPspTopView.TopLayerLabel, width, height,
                set.Census.Materials.Count, report)];
        }
        finally
        {
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>Selects an existing map level: explicit density, or the finest within the CLI's maximum side.</summary>
    /// <param name="ladder">The very ladder built for this map.</param>
    /// <param name="scale">Pixels per world unit, or null for automatic.</param>
    /// <returns>The existing level index; no resampling or invented extra level.</returns>
    internal static int SelectLevel(TopDownLevelLadder ladder, int? scale)
    {
        for (var level = 0; level < ladder.LevelCount; level++)
        {
            if (scale is { } requested
                    ? ladder.PixelsPerUnit(level) == requested
                    : Math.Max(ladder.PixelWidth(level), ladder.PixelHeight(level)) <= TopDownLevelLadder.CliMaximumSidePixels)
            {
                return level;
            }
        }

        var available = string.Join(", ", Enumerable.Range(0, ladder.LevelCount)
            .Select(level => ladder.PixelsPerUnit(level).ToString(CultureInfo.InvariantCulture)));
        throw new InvalidOperationException("--scale must name an available map density in pixels per world unit; this zone offers " +
                                            available + ".");
    }
}
