using System.Globalization;
using BethesdaMultitool.CLI.Rendering.Map;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Core.Worlds.MapExport;
using BethesdaMultitool.Core.Worlds.OblivionMobile;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Operations;
using Spectre.Console;

namespace BethesdaMultitool.CLI.Commands.Classic;

/// <summary>
///     <c>classic map info</c> and <c>classic map export --world-entry oblivion-mobile/level/STEM</c> for The Elder Scrolls
///     Travels: Oblivion (J2ME): the level catalog and the pictures the app's 2D view draws, written as new PNGs.
/// </summary>
/// <remarks>
///     <para>
///         <b>Input.</b> The MIDlet JAR or the folder it was unpacked into, as the classic locator detects them
///         (<see cref="ClassicGameLocator.DetectFromArchive" />, <see cref="ClassicGameLocator.DetectFromDirectory" />),
///         mounted and read once (<see cref="OblivionMobileWorldInstall" />, <see cref="OblivionMobileWorldCatalogBuilder" />).
///     </para>
///     <para>
///         <b>Pictures.</b> <see cref="OblivionMobileLevel2DSource.RenderPlaced" /> of the level, one pixel a screen pixel:
///         Floor (every tile layer but the last), Overlay (the last, the live object layer) and Walls (the passability
///         diamonds in diagnostic colors), each with the screen point of its top-left pixel; and the floor and overlay
///         composed at their own screen origins as Explore &gt; Maps places them (<see cref="Compose" />). A level without
///         an atlas writes the passability only and says why; no empty picture is written as art.
///     </para>
///     <para>
///         <b>Annotated.</b> <c>--colors annotated</c> draws the GUI map document, with its default layers or one
///         <c>--script</c> selection, on its full screen-coordinate bounds at one pixel per unit, reduced only to fit
///         4,096 pixels. This is a diagram with markers, not an original game frame. Raw textures remain unchanged.
///         <c>--scale</c> and <c>--storey</c> are refused. Every output is new; existing files are never overwritten.
///     </para>
/// </remarks>
internal static class OblivionMobileMapCommandSupport
{
    /// <summary>The prefix of every Oblivion mobile world catalog id; the export route takes every id that starts with it.</summary>
    public const string IdPrefix = "oblivion-mobile/";

    /// <summary>The color mode that renders the GUI map layers and script markers.</summary>
    public const string AnnotatedColors = "annotated";

    /// <summary>The composed picture's label.</summary>
    public const string ComposedLabel =
        "Tile art: background and live object layers composed at their screen positions";

    /// <summary>The refusal of an export of an Oblivion mobile install without a level.</summary>
    public const string NeedsWorldEntry =
        "An Oblivion mobile install is exported one level at a time: add --world-entry oblivion-mobile/level/STEM " +
        "(classic map info lists the levels).";

    /// <summary>
    ///     A one-byte atlas document with no entries, which the passability picture is drawn through when the level has no
    ///     atlas, as <see cref="OblivionMobileWorldMapBuilder" /> does.
    /// </summary>
    private static readonly byte[] EmptyAtlas = [0];

    /// <summary>Whether an input is an Oblivion mobile install: its JAR or the folder it was unpacked into.</summary>
    /// <param name="input">The command's input.</param>
    /// <returns>True when the classic locator detects Oblivion mobile there.</returns>
    public static bool IsInstall(string input)
    {
        ArgumentNullException.ThrowIfNull(input);
        string full;
        try
        {
            full = Path.GetFullPath(input);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        var profile = Directory.Exists(full)
            ? ClassicGameLocator.DetectFromDirectory(full)
            : ClassicGameLocator.DetectFromArchive(full);
        return profile?.Game == BethesdaGame.OblivionMobile;
    }

    /// <summary>Prints the level catalog, or with <paramref name="entryName" /> one level's detail (see the type remarks).</summary>
    /// <param name="input">The JAR or the folder (<see cref="IsInstall" />).</param>
    /// <param name="entryName">The <c>-e</c> value: a stem in any case or an exact id; null lists the catalog.</param>
    /// <param name="cancellationToken">Cancels the catalog build.</param>
    /// <exception cref="InvalidOperationException">The <c>-e</c> value names no level.</exception>
    public static void Info(string input, string? entryName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();
        var full = Path.GetFullPath(input);
        using var install = OblivionMobileWorldInstall.Open(full);
        var result = OblivionMobileWorldCatalogBuilder.Build(install, 0, cancellationToken);
        var culture = CultureInfo.InvariantCulture;
        if (entryName is not null)
        {
            var id = LevelId(entryName);
            if (!result.Catalog.TryGetEntry(id, out var entry))
            {
                throw new InvalidOperationException("The Oblivion mobile catalog lists no level " + entryName.Trim() +
                                                    "; it lists " +
                                                    string.Join(", ", result.Catalog.Entries.Select(static e => e.Label)) +
                                                    ".");
            }

            AnsiConsole.WriteLine(entry.Id);
            AnsiConsole.WriteLine(entry.Detail ?? string.Empty);
            if (entry.UnavailableReason is { } reason)
            {
                AnsiConsole.WriteLine("opens nothing: " + reason);
            }

            return;
        }

        var levels = result.Catalog.Entries
            .Select(entry => (entry.Id, Level: result.Levels[entry.Id[OblivionMobileWorldIds.LevelPrefix.Length..]]))
            .ToList();
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(full));
        var withArt = levels.Count(static row => row.Level is { HasMap: true, Atlas: not null });
        AnsiConsole.WriteLine(string.Create(culture,
            $"{name}: Oblivion mobile install, {levels.Count} levels, {withArt} with tile art"));
        foreach (var (id, level) in levels)
        {
            if (level.Map is not { } map)
            {
                AnsiConsole.WriteLine(id + ": opens nothing: " + level.Refusal);
                continue;
            }

            AnsiConsole.WriteLine(string.Create(culture,
                $"{id}: {map.Width} x {map.Height} cells, tile layers {map.TileLayers.Count}, atlas {level.AtlasName ?? "none"}, placed tiles {map.PlacedTileCount}, tile art {(level.Atlas is null ? "no" : "yes")}"));
        }

        if (result.UnreadableScripts.Count > 0)
        {
            AnsiConsole.WriteLine("scripts that do not read: " + string.Join(", ", result.UnreadableScripts));
        }
    }

    /// <summary>Writes a level's pictures (see the type remarks).</summary>
    /// <param name="input">The JAR or the folder.</param>
    /// <param name="entryId">The exact catalog id <c>oblivion-mobile/level/STEM</c>.</param>
    /// <param name="storey">The <c>--storey</c> value: refused unless null.</param>
    /// <param name="colors">Textures for raw pictures, or annotated for the GUI map layers.</param>
    /// <param name="scale">The <c>--scale</c> value: refused unless null.</param>
    /// <param name="outputDir">The output directory.</param>
    /// <param name="cancellationToken">Observed between catalog, rendering, composition, encoding, and publication stages.</param>
    /// <returns>The pictures written, in the order written.</returns>
    /// <exception cref="InvalidOperationException">A usage error, an id the catalog does not list, or a level without a map.</exception>
    /// <exception cref="IOException">An output already exists.</exception>
    public static IReadOnlyList<ArenaMapRenderer.RenderedLayer> Export(string input, string entryId, string? storey,
        string colors, int? scale, string outputDir, CancellationToken cancellationToken = default)
    {
        return Export(input, entryId, storey, colors, scale, outputDir, null, cancellationToken);
    }

    /// <summary>Writes raw pictures or an annotated map, optionally selecting one script's starting placements.</summary>
    /// <param name="input">The JAR or unpacked folder.</param>
    /// <param name="entryId">The exact level catalog id.</param>
    /// <param name="storey">Refused unless null.</param>
    /// <param name="colors">Textures or annotated.</param>
    /// <param name="scale">Refused unless null; annotated output is bounded automatically.</param>
    /// <param name="outputDir">The directory for new PNG files.</param>
    /// <param name="scriptName">An annotated script stem or filename, or null for the GUI's default visibility.</param>
    /// <param name="cancellationToken">Cancels loading, rendering and publication.</param>
    /// <returns>The pictures published.</returns>
    public static IReadOnlyList<ArenaMapRenderer.RenderedLayer> Export(string input, string entryId, string? storey,
        string colors, int? scale, string outputDir, string? scriptName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(entryId);
        ArgumentNullException.ThrowIfNull(colors);
        ArgumentNullException.ThrowIfNull(outputDir);
        cancellationToken.ThrowIfCancellationRequested();
        var key = entryId.StartsWith(OblivionMobileWorldIds.LevelPrefix, StringComparison.Ordinal)
            ? entryId[OblivionMobileWorldIds.LevelPrefix.Length..]
            : string.Empty;
        if (key.Length == 0 || key.Contains('/', StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Oblivion mobile --world-entry requires an exact catalog id oblivion-mobile/level/STEM.");
        }

        if (storey is not null)
        {
            throw new InvalidOperationException("--storey is not available for an Oblivion mobile level; a level has no storeys.");
        }

        if (scriptName is not null && colors != AnnotatedColors)
        {
            throw new InvalidOperationException("--script requires --colors annotated.");
        }

        if (colors != AnnotatedColors &&
            !string.Equals(colors, DaggerfallTopViewCommandSupport.TexturesColors, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Oblivion mobile --colors takes textures (the default) or annotated; " + colors +
                                                " is not available.");
        }

        if (scale is not null)
        {
            throw new InvalidOperationException("--scale is not available for an Oblivion mobile level; its pictures are " +
                                                "written one pixel a screen pixel, as the game draws them.");
        }

        if (!IsInstall(input))
        {
            throw new InvalidOperationException("An Oblivion mobile --world-entry reads the game's JAR or the folder it " +
                                                "was unpacked into; " + input + " is neither.");
        }

        using var install = OblivionMobileWorldInstall.Open(Path.GetFullPath(input));
        var catalog = OblivionMobileWorldCatalogBuilder.Build(install, 0, cancellationToken);
        if (!catalog.Targets.TryGetValue(entryId, out var target))
        {
            throw new InvalidOperationException("The Oblivion mobile catalog lists no entry " + entryId + ".");
        }

        if (target.Level is not { Map: { } map } level)
        {
            throw new InvalidOperationException(entryId + " offers no Oblivion mobile map: " + target.UnavailableReason);
        }

        if (colors == AnnotatedColors)
        {
            return ExportAnnotated(level, install, entryId, scriptName, outputDir, cancellationToken);
        }

        var source = OblivionMobileLevel2DSource.ForMap(map,
            level.Atlas ?? OblivionMobileAtlas.Parse(EmptyAtlas, "(no atlas)"), install.Read, level.Stem);
        var floor = level.Atlas is null ? null : source.RenderPlaced(Level2DLayer.Floor);
        cancellationToken.ThrowIfCancellationRequested();
        var overlay = level.Atlas is null ? null : source.RenderPlaced(Level2DLayer.Overlay);
        cancellationToken.ThrowIfCancellationRequested();
        var walls = source.RenderPlaced(Level2DLayer.Walls) ??
                    throw new InvalidOperationException("The level's 2D source drew no passability picture.");
        cancellationToken.ThrowIfCancellationRequested();

        var culture = CultureInfo.InvariantCulture;
        var stem = string.Concat(entryId.Select(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.' ? c : '_'));
        var pictures = new List<(string Path, string Label, OblivionMobilePlacedRender Picture, string Report)>(4);
        if (floor is { } under)
        {
            pictures.Add((Path.Combine(outputDir, stem + "_floor.png"), OblivionMobileWorldMapBuilder.ArtLabel, under,
                string.Create(culture,
                    $"{entryId}; screen origin ({under.ScreenX}, {under.ScreenY}); the background tile layers (.jtm layers 1 to {map.LayerCount - 2}) from {level.AtlasName}")));
        }

        if (overlay is { } live)
        {
            pictures.Add((Path.Combine(outputDir, stem + "_overlay.png"), OblivionMobileWorldMapBuilder.LiveArtLabel, live,
                string.Create(culture,
                    $"{entryId}; screen origin ({live.ScreenX}, {live.ScreenY}); the live object layer (.jtm layer {map.LayerCount - 1}) from {level.AtlasName}")));
        }

        pictures.Add((Path.Combine(outputDir, stem + "_walls.png"), OblivionMobileWorldMapBuilder.PassabilityLabel, walls,
            string.Create(culture,
                $"{entryId}; screen origin ({walls.ScreenX}, {walls.ScreenY}); the passability (.jtm layer 0) in diagnostic colors") +
            Absent(level, map, floor, overlay)));
        if (floor is not null || overlay is not null)
        {
            var composed = Compose(floor, overlay);
            pictures.Add((Path.Combine(outputDir, stem + "_composed.png"), ComposedLabel, composed,
                string.Create(culture,
                    $"{entryId}; screen origin ({composed.ScreenX}, {composed.ScreenY}); the floor and overlay pictures at their own screen origins, transparent where neither draws")));
        }

        foreach (var picture in pictures)
        {
            if (File.Exists(picture.Path))
            {
                throw new IOException("The output exists and is never overwritten: " + picture.Path);
            }
        }

        Directory.CreateDirectory(outputDir);
        var written = new List<ArenaMapRenderer.RenderedLayer>(pictures.Count);
        foreach (var (path, label, picture, report) in pictures)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var render = picture.Render;
            StagedStreamExport.WriteGeneratedAsync(path, async (stream, token) =>
            {
                token.ThrowIfCancellationRequested();
                var encoded = TruecolorPngEncoder.Encode(render.Width, render.Height, render.Rgba, true);
                await stream.WriteAsync(encoded, token).ConfigureAwait(false);
            }, overwrite: false, cancellationToken: cancellationToken).GetAwaiter().GetResult();
            written.Add(new ArenaMapRenderer.RenderedLayer(path, label, render.Width, render.Height, 0, report));
        }

        return written;
    }

    /// <summary>Renders the existing GUI document and publishes one new PNG while its install remains owned.</summary>
    /// <param name="level">The validated catalog level.</param>
    /// <param name="install">The caller-owned mounted install.</param>
    /// <param name="entryId">The exact catalog identity, also used for the safe output stem.</param>
    /// <param name="scriptName">An optional script stem or filename.</param>
    /// <param name="outputDir">The output directory.</param>
    /// <param name="token">Cancels map construction, drawing, encoding and publication.</param>
    /// <returns>The single annotated picture.</returns>
    private static ArenaMapRenderer.RenderedLayer[] ExportAnnotated(OblivionMobileWorldLevel level,
        OblivionMobileWorldInstall install, string entryId, string? scriptName, string outputDir, CancellationToken token)
    {
        var document = OblivionMobileWorldMapBuilder.Build(level, install, install, 0, token).Document;
        var visible = MobileWorldMapExport.DefaultLayers(document);
        if (scriptName is not null)
        {
            var stem = scriptName.Trim();
            if (stem.EndsWith(".scr", StringComparison.OrdinalIgnoreCase))
            {
                stem = stem[..^4];
            }

            if (stem.Length == 0 || stem.Contains('/', StringComparison.Ordinal) || stem.Contains('\\', StringComparison.Ordinal))
            {
                throw new InvalidOperationException("--script requires a script stem or filename from this level.");
            }

            var id = OblivionMobileWorldScriptLayers.LayerIdPrefix + OblivionMobileWorldIds.Key(stem);
            if (!document.Layers.Any(layer => layer.Id == id))
            {
                throw new InvalidOperationException("The level has no starting-placement layer for script " + scriptName + ".");
            }

            visible.RemoveWhere(static id => id.StartsWith(OblivionMobileWorldScriptLayers.LayerIdPrefix, StringComparison.Ordinal));
            visible.Add(id);
        }

        const int margin = 32;
        var bounds = document.Bounds;
        var extent = Math.Max(bounds.Width, bounds.Height);
        if (!double.IsFinite(extent) || extent <= 0)
        {
            throw new InvalidOperationException("The annotated map has no finite nonempty bounds.");
        }

        var scale = Math.Ceiling(extent) + margin <= MobileMapPngExport.MaximumEdge
            ? 1d
            : Math.BitDecrement((MobileMapPngExport.MaximumEdge - margin) / extent);
        var viewport = new MapViewportState(bounds.Center, scale, Math.Ceiling(bounds.Width * scale) + margin,
            Math.Ceiling(bounds.Height * scale) + margin);
        var outputStem = string.Concat(entryId.Select(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.' ? c : '_'));
        var path = Path.Combine(outputDir, outputStem + "_annotated.png");
        if (File.Exists(path))
        {
            throw new IOException("The output exists and is never overwritten: " + path);
        }

        var image = MobileMapPngExport.Render(document, viewport, visible, token);
        token.ThrowIfCancellationRequested();
        var png = TruecolorPngEncoder.Encode(image.Width, image.Height, image.Pixels.Span, alpha: true);
        token.ThrowIfCancellationRequested();
        StagedStreamExport.WriteGeneratedAsync(path, (stream, cancellation) => stream.WriteAsync(png, cancellation).AsTask(),
            overwrite: false, cancellationToken: token).GetAwaiter().GetResult();
        var scripts = document.Layers.Where(layer => visible.Contains(layer.Id) &&
            layer.Id.StartsWith(OblivionMobileWorldScriptLayers.LayerIdPrefix, StringComparison.Ordinal))
            .Select(static layer => layer.Id[OblivionMobileWorldScriptLayers.LayerIdPrefix.Length..] + ".scr");
        var report = string.Create(CultureInfo.InvariantCulture,
            $"{entryId}; {scale:G9} px per screen pixel; scripts: {string.Join(", ", scripts.DefaultIfEmpty("none"))}");
        return [new ArenaMapRenderer.RenderedLayer(path, "Annotated map", image.Width, image.Height, 0, report)];
    }

    /// <summary>
    ///     The floor and the overlay on one canvas spanning both rectangles, each at its own screen origin as Explore &gt;
    ///     Maps places them: the floor copied, the overlay drawn over it with the rule the level pictures are composited
    ///     with (<see cref="OblivionMobileLevel2DSource" />: alpha 0 skipped, 255 copied, else blended and alpha added);
    ///     transparent where neither draws.
    /// </summary>
    /// <param name="floor">The floor picture, or null.</param>
    /// <param name="overlay">The overlay picture, or null.</param>
    /// <returns>The composed picture and its screen origin.</returns>
    /// <exception cref="ArgumentException">Both pictures are null.</exception>
    internal static OblivionMobilePlacedRender Compose(OblivionMobilePlacedRender? floor, OblivionMobilePlacedRender? overlay)
    {
        if (floor is null && overlay is null)
        {
            throw new ArgumentException("There is no picture to compose.", nameof(floor));
        }

        var left = int.MaxValue;
        var top = int.MaxValue;
        var right = int.MinValue;
        var bottom = int.MinValue;
        foreach (var placed in new[] { floor, overlay })
        {
            if (placed is not { } picture)
            {
                continue;
            }

            left = Math.Min(left, picture.ScreenX);
            top = Math.Min(top, picture.ScreenY);
            right = Math.Max(right, picture.ScreenX + picture.Render.Width);
            bottom = Math.Max(bottom, picture.ScreenY + picture.Render.Height);
        }

        var width = right - left;
        var height = bottom - top;
        var rgba = new byte[width * height * 4];
        if (floor is { } under)
        {
            var rowBytes = under.Render.Width * 4;
            for (var row = 0; row < under.Render.Height; row++)
            {
                under.Render.Rgba.AsSpan(row * rowBytes, rowBytes)
                    .CopyTo(rgba.AsSpan(((under.ScreenY - top + row) * width + under.ScreenX - left) * 4));
            }
        }

        if (overlay is { } over)
        {
            var source = over.Render.Rgba;
            for (var row = 0; row < over.Render.Height; row++)
            {
                for (var column = 0; column < over.Render.Width; column++)
                {
                    var from = (row * over.Render.Width + column) * 4;
                    var alpha = source[from + 3];
                    if (alpha == 0)
                    {
                        continue;
                    }

                    var to = ((over.ScreenY - top + row) * width + over.ScreenX - left + column) * 4;
                    if (alpha == 255)
                    {
                        rgba[to] = source[from];
                        rgba[to + 1] = source[from + 1];
                        rgba[to + 2] = source[from + 2];
                        rgba[to + 3] = 255;
                        continue;
                    }

                    rgba[to] = Over(source[from], rgba[to], alpha);
                    rgba[to + 1] = Over(source[from + 1], rgba[to + 1], alpha);
                    rgba[to + 2] = Over(source[from + 2], rgba[to + 2], alpha);
                    rgba[to + 3] = (byte)Math.Min(255, rgba[to + 3] + alpha);
                }
            }
        }

        return new OblivionMobilePlacedRender(new Level2DRender(width, height, rgba), left, top);
    }

    /// <summary>
    ///     The level id a <c>-e</c> value names, a trailing <c>.jtm</c> (any case) dropped first: an exact id as given,
    ///     else the stem's id (any case).
    /// </summary>
    /// <param name="entryName">The <c>-e</c> value.</param>
    /// <returns>The id.</returns>
    /// <exception cref="InvalidOperationException">The value is empty.</exception>
    internal static string LevelId(string entryName)
    {
        ArgumentNullException.ThrowIfNull(entryName);
        var name = entryName.Trim();
        if (name.EndsWith(".jtm", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        if (name.Length == 0)
        {
            throw new InvalidOperationException(
                "-e names no level: give a stem (l01_1) or a catalog id (oblivion-mobile/level/l01_1).");
        }

        return name.StartsWith(OblivionMobileWorldIds.LevelPrefix, StringComparison.Ordinal)
            ? name
            : OblivionMobileWorldIds.Level(name);
    }

    /// <summary>What the export does not write and why, appended to the passability picture's report.</summary>
    private static string Absent(OblivionMobileWorldLevel level, OblivionMobileTileMap map,
        OblivionMobilePlacedRender? floor, OblivionMobilePlacedRender? overlay)
    {
        if (level.Atlas is null)
        {
            return "; no tile art: " + level.ArtReason + "; no floor, overlay or composed picture written";
        }

        var text = string.Empty;
        if (floor is null)
        {
            text += map.TileLayers.Count < 2
                ? "; no floor picture: the .jtm has no background tile layer"
                : "; no floor picture: no background tile resolves to an atlas frame and a sheet";
        }

        if (overlay is null)
        {
            text += "; no overlay picture: no live object tile resolves to an atlas frame and a sheet";
        }

        if (floor is null && overlay is null)
        {
            text += "; no composed picture written";
        }

        return text;
    }

    private static byte Over(byte source, byte destination, byte alpha)
    {
        return (byte)(((source * alpha) + (destination * (255 - alpha))) / 255);
    }
}
