using System.Globalization;
using BethesdaMultitool.CLI.Rendering.Map;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using BethesdaMultitool.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.CLI.Commands.Classic;

/// <summary>
///     Exports the existing Shadowkey and Travels map documents with their catalog framing and overlays, or, for
///     Travels' automap, the in-game map layer alone.
/// </summary>
internal static class MobileWorldMapCommandSupport
{
    private const int MaximumSide = 4096;
    private const int Margin = 32;
    private const string Diagnostic = "diagnostic";

    /// <summary>
    ///     The in-game map's automatic scale: the large in-game map's 5-pixel cell (TRAVELS-3D javap/stormhold/e.txt
    ///     2674-2682; Dawnstar's the same, javap/dawnstar/e.txt 3102-3140).
    /// </summary>
    private const int GameMapScale = 5;

    /// <summary>Writes a selected mobile map through the same document used by the GUI.</summary>
    /// <param name="input">The game install directory, or Stormhold/Dawnstar JAR.</param>
    /// <param name="entryId">An exact catalog identity.</param>
    /// <param name="storey">Refused because these documents have no storey selection.</param>
    /// <param name="colors">
    ///     Textures for the default document; Shadowkey's diagnostic terrain variants; Travels' automap, the in-game map
    ///     layer alone.
    /// </param>
    /// <param name="scale">
    ///     Pixels per tile or cell, from 1 through 32; null uses bounded defaults (Travels' automap: 5, the large
    ///     in-game map's cell).
    /// </param>
    /// <param name="outputDir">The destination directory.</param>
    /// <param name="cancellationToken">Cancels loading, rendering and each staged file publication.</param>
    /// <returns>The complete files published, with their source-layer descriptions.</returns>
    /// <exception cref="InvalidOperationException">The input, entry, mode or scale is unavailable.</exception>
    /// <exception cref="OperationCanceledException">Cancellation was requested.</exception>
    public static IReadOnlyList<ArenaMapRenderer.RenderedLayer> Export(string input, string entryId, string? storey,
        string colors, int? scale, string outputDir, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        ArgumentException.ThrowIfNullOrWhiteSpace(entryId);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDir);
        cancellationToken.ThrowIfCancellationRequested();
        var shadowkey = ShadowkeyWorldIds.TryParseZone(entryId, out _);
        var travels = entryId == TravelsWorldIds.Layout || entryId.StartsWith(TravelsWorldIds.MapPrefix, StringComparison.Ordinal);
        if (!shadowkey && !travels)
        {
            throw new InvalidOperationException("--world-entry requires an exact catalog id shadowkey/zone/NAME, travels/dungeons or travels/dungeon/N.");
        }

        if (storey is not null)
        {
            throw new InvalidOperationException("--storey is not available for a Shadowkey zone or Travels layout.");
        }

        var gameMap = travels && colors == DaggerfallTopViewCommandSupport.AutomapColors;
        if (colors != DaggerfallTopViewCommandSupport.TexturesColors && !(shadowkey && colors == Diagnostic) && !gameMap)
        {
            throw new InvalidOperationException(shadowkey
                ? "Shadowkey --colors takes textures or diagnostic; the requested variant is not available."
                : "Travels --colors takes textures (the colored layout with generated floor plans) or automap (the in-game map alone, in the games' own colors); other variants are not available.");
        }

        if (scale is < 1 or > 32)
        {
            throw new InvalidOperationException("--scale must be from 1 through 32 pixels per Shadowkey tile or Travels cell.");
        }

        var full = Path.GetFullPath(input);
        var profile = Directory.Exists(full)
            ? ClassicGameLocator.DetectFromDirectory(full)
            : ClassicGameLocator.DetectFromArchive(full);
        cancellationToken.ThrowIfCancellationRequested();
        if (shadowkey)
        {
            if (profile?.Game != BethesdaGame.Shadowkey || !Directory.Exists(full))
            {
                throw new InvalidOperationException("A shadowkey/zone entry requires the Shadowkey application directory.");
            }

            var source = ShadowkeyWorldSource.Open(full);
            try
            {
                var entry = ResolveEntry(source, entryId, cancellationToken);
                var map = source.LoadMapAsync(entry, cancellationToken).AsTask().GetAwaiter().GetResult() ??
                          throw new InvalidOperationException(entryId + " offers no map: " + entry.UnavailableReason);
                return Write(map.Document, entry, colors == Diagnostic, false, scale, outputDir, true, cancellationToken);
            }
            finally
            {
                source.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        }

        if (profile is null || profile.Game is not (BethesdaGame.Stormhold or BethesdaGame.Dawnstar))
        {
            throw new InvalidOperationException("A travels/ entry requires a Stormhold or Dawnstar install directory or JAR.");
        }

        var travelsSource = TravelsWorldSource.Open(TravelsWorldGame.For(profile.Game), full);
        try
        {
            var entry = ResolveEntry(travelsSource, entryId, cancellationToken);
            var map = travelsSource.LoadMapAsync(entry, cancellationToken).AsTask().GetAwaiter().GetResult() ??
                      throw new InvalidOperationException(entryId + " offers no map: " + entry.UnavailableReason);
            return Write(map.Document, entry, false, gameMap, scale, outputDir, false, cancellationToken);
        }
        finally
        {
            travelsSource.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>Resolves the exact catalog identity before any output is opened.</summary>
    private static WorldEntry ResolveEntry(IWorldCatalogSource source, string entryId, CancellationToken token)
    {
        var catalog = source.LoadCatalogAsync(token).AsTask().GetAwaiter().GetResult();
        if (!catalog.TryGetEntry(entryId, out var entry) || entry.Id != entryId)
        {
            throw new InvalidOperationException("The mobile world catalog lists no entry " + entryId + ".");
        }

        return entry;
    }

    /// <summary>
    ///     Plans every terrain selection and viewport before publishing each complete PNG atomically; Travels' automap
    ///     writes the one in-game map PNG instead.
    /// </summary>
    private static List<ArenaMapRenderer.RenderedLayer> Write(MapDocument document, WorldEntry entry,
        bool diagnostics, bool gameMap, int? scale, string outputDir, bool shadowkey, CancellationToken token)
    {
        var viewport = CreateViewport(entry.DefaultFrame ?? document.Bounds, scale, shadowkey,
            gameMap ? GameMapScale : null);
        var stem = string.Concat(entry.Id.Select(static c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.' ? c : '_'));
        if (gameMap)
        {
            return [WriteGameMap(document, entry, viewport, scale, outputDir, stem, token)];
        }

        var defaults = DefaultLayers(document);
        var terrain = shadowkey
            ? document.Layers.Where(layer => layer.ExclusiveGroupId == ShadowkeyWorldMapBuilder.TerrainGroupId).ToArray()
            : [];
        string?[] selected;
        if (diagnostics)
        {
            selected = [ShadowkeyWorldMapBuilder.FloorLayerId, ShadowkeyWorldMapBuilder.SolidLayerId, ShadowkeyWorldMapBuilder.CeilingLayerId];
        }
        else if (shadowkey)
        {
            selected = [terrain.Single(layer => defaults.Contains(layer.Id)).Id];
        }
        else
        {
            selected = [null];
        }
        var plans = selected.Select(id =>
        {
            var visible = new HashSet<string>(defaults, StringComparer.Ordinal);
            var label = shadowkey ? string.Empty : TravelsWorldMapBuilder.ExportLabel(document);
            var suffix = "layout";
            if (id is not null)
            {
                var layer = terrain.Single(layer => layer.Id == id);
                visible.ExceptWith(terrain.Select(static candidate => candidate.Id));
                visible.Add(id);
                label = layer.Label;
                suffix = id[(id.LastIndexOf('.') + 1)..];
            }

            return (Visible: visible, Label: label, Suffix: suffix);
        }).ToArray();
        var results = new List<ArenaMapRenderer.RenderedLayer>(plans.Length);
        foreach (var plan in plans)
        {
            token.ThrowIfCancellationRequested();
            var output = Path.Combine(outputDir, stem + "_" + plan.Suffix + ".png");
            MobileMapPngExport.Write(document, viewport, output, plan.Visible, token);
            var unit = shadowkey ? "tile" : "cell";
            var density = viewport.Scale * (shadowkey ? ShadowkeyWorldFrame.UnitsPerTile : 1);
            var report = string.Create(CultureInfo.InvariantCulture,
                $"{entry.Id}; {density:G9} px per {unit}{(scale is null ? " (automatic)" : string.Empty)}; {plan.Label}; default overlays retained");
            results.Add(new ArenaMapRenderer.RenderedLayer(output, plan.Label, (int)viewport.ViewportWidth,
                (int)viewport.ViewportHeight, 0, report));
        }

        return results;
    }

    /// <summary>
    ///     Writes Travels' automap, <c>&lt;stem&gt;_automap.png</c>: the in-game map layer
    ///     (<see cref="TravelsWorldMapBuilder.GameMapLayerId" />) alone, as Arena's and Daggerfall's automap exports
    ///     write the game's map alone. No overlay is drawn: the object dots would sit on exactly the cells the game
    ///     colors, and the monster dots on cells the game shows white. No grid is drawn either: the export draws a
    ///     document's slot grid whatever is visible, so the layer is drawn from a copy of the document without it. A
    ///     map without a picture (its walls refused) leaves its footprint as the view's background, as the game paints
    ///     nothing there; the layer's label counts it.
    /// </summary>
    private static ArenaMapRenderer.RenderedLayer WriteGameMap(MapDocument document, WorldEntry entry,
        MapViewportState viewport, int? scale, string outputDir, string stem, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var layer = document.Layers.Single(static candidate => candidate.Id == TravelsWorldMapBuilder.GameMapLayerId);
        var drawn = new MapDocument(document.Domain, document.Coordinates, document.Bounds, document.Layers,
            document.Legend);
        var visible = new HashSet<string>(StringComparer.Ordinal) { layer.Id };
        var output = Path.Combine(outputDir, stem + "_" + DaggerfallTopViewCommandSupport.AutomapColors + ".png");
        MobileMapPngExport.Write(drawn, viewport, output, visible, token);
        var report = string.Create(CultureInfo.InvariantCulture,
            $"{entry.Id}; {viewport.Scale:G9} px per cell{(scale is null ? " (automatic)" : string.Empty)}; {layer.Label}; the in-game map alone (no overlays, no grid)");
        return new ArenaMapRenderer.RenderedLayer(output, layer.Label, (int)viewport.ViewportWidth,
            (int)viewport.ViewportHeight, 0, report);
    }

    /// <summary>Uses the GUI's first visible exclusive member and every initially visible independent layer.</summary>
    internal static HashSet<string> DefaultLayers(MapDocument document)
    {
        var visible = new HashSet<string>(StringComparer.Ordinal);
        var groups = new HashSet<string>(StringComparer.Ordinal);
        foreach (var layer in document.Layers)
        {
            if (layer.Visible && (layer.ExclusiveGroupId is not { } group || groups.Add(group)))
            {
                visible.Add(layer.Id);
            }
        }

        return visible;
    }

    /// <summary>
    ///     Frames map coordinates directly at the requested tile/cell density with a 16-pixel margin per edge. An
    ///     omitted scale takes <paramref name="automaticScale" /> when given, else 8 pixels a Shadowkey tile or 4 a
    ///     Travels cell; an omitted scale still shrinks to fit the 4,096-pixel side, and an explicit one past it is
    ///     refused.
    /// </summary>
    internal static MapViewportState CreateViewport(MapRectangle bounds, int? scale, bool shadowkey,
        int? automaticScale = null)
    {
        if (scale is < 1 or > 32)
        {
            throw new InvalidOperationException("--scale must be from 1 through 32.");
        }

        var units = shadowkey ? ShadowkeyWorldFrame.UnitsPerTile : 1;
        var density = (scale ?? automaticScale ?? (shadowkey ? ShadowkeyWorldMapBuilder.RasterScale : 4)) / (double)units;
        var extent = Math.Max(bounds.Width, bounds.Height);
        if (Math.Ceiling(extent * density) + Margin > MaximumSide)
        {
            if (scale is not null)
            {
                throw new InvalidOperationException("The explicit --scale exceeds the 4096-pixel map side limit.");
            }

            density = Math.BitDecrement((MaximumSide - Margin) / extent);
        }

        var width = Math.Ceiling(bounds.Width * density) + Margin;
        var height = Math.Ceiling(bounds.Height * density) + Margin;
        return new MapViewportState(bounds.Center, density, width, height);
    }
}
