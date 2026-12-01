using System.Globalization;
using BethesdaMultitool.CLI.Rendering.Map;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Operations;

namespace BethesdaMultitool.CLI.Commands.Classic;

/// <summary>
///     <c>classic map export</c> for a Fallout: Brotherhood of Steel level (bos-map-layers, design 3.A.9): the same pictures
///     Explore &gt; Maps streams as the level's raster layers, written as new PNGs.
/// </summary>
/// <remarks>
///     <para>
///         <b>Input.</b> A Brotherhood of Steel install the classic locator detects: the PS2 build folder or the Xbox
///         <c>extracted</c> folder (<see cref="ClassicGameLocator.DetectFromDirectory" />), a disc image the one disc-install
///         rule admits (<see cref="ClassicSourceProbe.TryDetectDiscInstall" />), or a file inside a detected install (a
///         level's <c>.DDF</c> or level <c>.CLP</c>, which names its level, <see cref="BosLevelWorldIds.ForAsset" />). Any
///         other input is not this route's, and the Arena and other readers take it as before.
///     </para>
///     <para>
///         <b>Level.</b> <c>-e</c> names a level by its identity (<c>bos/level/data/c1/bar</c>), its directory code or its
///         long name, ignoring case; exactly one level must match, else the matches (or that none matched) are reported.
///         A level file names its own level when <c>-e</c> is absent.
///     </para>
///     <para>
///         <b>Pictures</b> (<c>--colors</c>): <c>textures</c> (the default) <c>&lt;code&gt;_top.png</c>, <c>lighting</c>
///         <c>&lt;code&gt;_lighting.png</c>, <c>height</c> <c>&lt;code&gt;_height.png</c> (its ramp's range printed),
///         <c>automap</c> <c>&lt;code&gt;_automap.png</c> (the game's own automap at its 0.12 grid, north up), and
///         <c>all</c> the four. The top-view pictures are the ladder level the map's tile sources render (the same set, the
///         same <see cref="TopDownRasterizer" /> paths, the same reduction bound), unpremultiplied, written in strips of
///         <see cref="StripRows" /> rows. Every output is a new file: an existing one refuses the export before any is
///         written. A canceled or failed picture leaves no partial final PNG; earlier completed pictures remain.
///     </para>
///     <para>
///         <b>Height colors</b> (<c>--height-colors gray|amber|green|blue|red|colorful</c>): the height picture's look
///         (<see cref="TopDownHeightLook" />, the World tab's heightmap presets applied to the ramp code before the
///         reduction), gray the default and named <c>&lt;code&gt;_height.png</c>; another look writes
///         <c>&lt;code&gt;_height-&lt;look&gt;.png</c>. Refused when the pictures hold no height.
///     </para>
///     <para>
///         <b>Scale</b> (<c>--scale</c>): pixels per 16 world units, a power of two from the ladder's coarsest level to 64
///         (4 pixels a unit, level 0); automatic: the largest that keeps the longer side within 4,096 pixels
///         (<see cref="BosLevelWorldTopView.AutomaticScale" />). A scale the level's ladder does not hold is refused with the
///         range it does (review D-8).
///     </para>
///     <para>
///         <b>Refused</b> (review D-18), each by name: <c>--colors diagnostic</c> (Arena's hue planes), <c>--location</c>
///         and <c>--weather</c> (Arena's generated cities), <c>--thin-walls off</c> (Arena's strokes).
///     </para>
/// </remarks>
internal static class BosMapCommandSupport
{
    /// <summary>The rows one strip holds.</summary>
    public const int StripRows = 512;

    /// <summary>The <c>--colors</c> value of the textured top view.</summary>
    public const string TexturesColors = "textures";

    /// <summary>The <c>--colors</c> value of the vertex lighting.</summary>
    public const string LightingColors = "lighting";

    /// <summary>The <c>--colors</c> value of the height.</summary>
    public const string HeightColors = "height";

    /// <summary>The <c>--colors</c> value of the game's automap.</summary>
    public const string AutomapColors = "automap";

    /// <summary>The <c>--colors</c> value of every picture.</summary>
    public const string AllColors = "all";

    /// <summary>The <c>--colors</c> value Arena alone draws.</summary>
    public const string DiagnosticColors = "diagnostic";

    /// <summary>
    ///     The Brotherhood of Steel install an input belongs to (see the type remarks), and the install-relative path of a
    ///     file inside it, or false for an input that is not this route's.
    /// </summary>
    /// <param name="input">The command's input.</param>
    /// <param name="root">The install root: a directory or the disc image.</param>
    /// <param name="relativeFile">A file inside the install, relative to its root, or null.</param>
    /// <returns>True for a Brotherhood of Steel input.</returns>
    public static bool TryResolve(string input, out string root, out string? relativeFile)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        root = string.Empty;
        relativeFile = null;
        string full;
        try
        {
            full = Path.GetFullPath(input);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        if (Directory.Exists(full))
        {
            if (ClassicGameLocator.DetectFromDirectory(full)?.Game != BethesdaGame.FalloutBrotherhoodOfSteel)
            {
                return false;
            }

            root = full;
            return true;
        }

        if (!File.Exists(full))
        {
            return false;
        }

        if (ClassicSourceProbe.TryDetectDiscInstall(full).Profile?.Game == BethesdaGame.FalloutBrotherhoodOfSteel)
        {
            root = full;
            return true;
        }

        if (ClassicGameLocator.DetectRootForFile(full) is not { } hit ||
            hit.Profile.Game != BethesdaGame.FalloutBrotherhoodOfSteel)
        {
            return false;
        }

        root = hit.Root;
        relativeFile = Path.GetRelativePath(hit.Root, full);
        return true;
    }

    /// <summary>Writes a level's pictures (see the type remarks).</summary>
    /// <param name="root">The install root (<see cref="TryResolve" />).</param>
    /// <param name="relativeFile">The level file the input named, or null.</param>
    /// <param name="entryName">The <c>-e</c> value, or null.</param>
    /// <param name="outputDir">The output directory.</param>
    /// <param name="requestedScale">The <c>--scale</c> value, or null for automatic.</param>
    /// <param name="arena">The Arena options, every one of which the route refuses but the defaults.</param>
    /// <param name="location">The <c>--location</c> value, refused.</param>
    /// <param name="weather">The <c>--weather</c> value, refused unless 0.</param>
    /// <param name="heightLook">The <c>--height-colors</c> look, or null for gray; refused without the height picture.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>The pictures written.</returns>
    /// <exception cref="NotSupportedException">
    ///     An option this route refuses, a look without the height picture, a level without a scene, or a scale the ladder
    ///     does not hold.
    /// </exception>
    /// <exception cref="InvalidOperationException">No level, or more than one, matches.</exception>
    /// <exception cref="IOException">An output already exists.</exception>
    public static IReadOnlyList<ArenaMapRenderer.RenderedLayer> Export(string root, string? relativeFile,
        string? entryName, string outputDir, int? requestedScale, ArenaMapExportStyle arena, string? location,
        int weather, TopDownHeightLook? heightLook, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(arena);
        RefuseArenaOptions(arena, location, weather);
        var pictures = Pictures(arena.Colors);
        if (heightLook is not null && !pictures.Contains(BosLevelWorldTopViewPaint.Height))
        {
            throw new NotSupportedException("--height-colors applies to --colors height or all.");
        }

        return ExportAsync(root, relativeFile, entryName, outputDir, requestedScale, pictures, heightLook,
                cancellationToken)
            .GetAwaiter().GetResult();
    }

    /// <summary>The pictures a <c>--colors</c> value names, in the order they are written.</summary>
    /// <param name="colors">The value.</param>
    /// <returns>The pictures; the automap as null.</returns>
    /// <exception cref="NotSupportedException">The value is Arena's.</exception>
    internal static IReadOnlyList<BosLevelWorldTopViewPaint?> Pictures(string colors)
    {
        return colors switch
        {
            TexturesColors => [BosLevelWorldTopViewPaint.Textured],
            LightingColors => [BosLevelWorldTopViewPaint.Lighting],
            HeightColors => [BosLevelWorldTopViewPaint.Height],
            AutomapColors => [null],
            AllColors => [BosLevelWorldTopViewPaint.Textured, BosLevelWorldTopViewPaint.Lighting,
                BosLevelWorldTopViewPaint.Height, null],
            _ => throw new NotSupportedException(
                "--colors " + colors + " is Arena's: a Brotherhood of Steel level takes textures, lighting, height, " +
                "automap or all.")
        };
    }

    /// <summary>The level an <c>-e</c> value or a level file names (see the type remarks).</summary>
    /// <param name="levels">The catalog's levels.</param>
    /// <param name="entryName">The <c>-e</c> value, or null.</param>
    /// <param name="relativeFile">The level file the input named, or null.</param>
    /// <returns>The level.</returns>
    /// <exception cref="InvalidOperationException">No level, or more than one, matches.</exception>
    internal static BosLevelWorldSummary ResolveLevel(IReadOnlyCollection<BosLevelWorldSummary> levels,
        string? entryName, string? relativeFile)
    {
        ArgumentNullException.ThrowIfNull(levels);
        if (string.IsNullOrWhiteSpace(entryName))
        {
            var id = relativeFile is null ? null : BosLevelWorldIds.ForAsset(relativeFile);
            if (id is null)
            {
                throw new InvalidOperationException(
                    "A Brotherhood of Steel install needs -e <level>: a level identity (bos/level/data/c1/bar), " +
                    "directory code or long name.");
            }

            return levels.FirstOrDefault(level => string.Equals(level.Id, id, StringComparison.Ordinal)) ??
                   throw new InvalidOperationException("The install's catalog holds no level " + id + ".");
        }

        var name = entryName.Trim();
        var matches = levels.Where(level =>
                string.Equals(level.Id, name, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(level.Directory.Code, name, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(level.LongName, name, StringComparison.OrdinalIgnoreCase))
            .OrderBy(static level => level.Id, StringComparer.Ordinal)
            .ToList();
        return matches.Count switch
        {
            1 => matches[0],
            0 => throw new InvalidOperationException("No Brotherhood of Steel level is named " + name +
                                                     " (an identity, directory code or long name, ignoring case)."),
            _ => throw new InvalidOperationException("More than one Brotherhood of Steel level is named " + name + ": " +
                                                     string.Join(", ", matches.Select(static level => level.Id)) +
                                                     "; name one by its identity.")
        };
    }

    private static void RefuseArenaOptions(ArenaMapExportStyle arena, string? location, int weather)
    {
        if (location is not null)
        {
            throw new NotSupportedException(
                "--location generates an Arena city; a Brotherhood of Steel level is read from its install.");
        }

        if (weather != 0)
        {
            throw new NotSupportedException("--weather is Arena's (--location); a Brotherhood of Steel level has none.");
        }

        if (!arena.ThinWalls)
        {
            throw new NotSupportedException(
                "--thin-walls is Arena's top view; a Brotherhood of Steel top view strokes no thin walls.");
        }

        if (string.Equals(arena.Colors, DiagnosticColors, StringComparison.Ordinal))
        {
            throw new NotSupportedException(
                "--colors diagnostic draws Arena's plane hues; a Brotherhood of Steel level takes textures, lighting, " +
                "height, automap or all.");
        }
    }

    private static async Task<IReadOnlyList<ArenaMapRenderer.RenderedLayer>> ExportAsync(string root,
        string? relativeFile, string? entryName, string outputDir, int? requestedScale,
        IReadOnlyList<BosLevelWorldTopViewPaint?> pictures, TopDownHeightLook? heightLook,
        CancellationToken cancellationToken)
    {
        await using var source = BosLevelWorldSource.Open(root);
        var catalog = await source.LoadCatalogResultAsync(cancellationToken).ConfigureAwait(false);
        var summary = ResolveLevel([.. catalog.Levels.Values], entryName, relativeFile);
        if (!summary.HasScene)
        {
            throw new NotSupportedException(summary.Label + " has no scene to draw a top view of: " + summary.Refusal);
        }

        var export = await source.PrepareExportAsync(summary, cancellationToken).ConfigureAwait(false);
        var ladder = export.Ladder;
        var scale = requestedScale ?? BosLevelWorldTopView.AutomaticScale(ladder);
        var level = BosLevelWorldTopView.LevelOfScale(ladder, scale) ??
                    throw new NotSupportedException(BosLevelWorldTopView.ScaleRefusal(ladder, scale));
        var code = summary.Directory.Code;
        var paths = pictures.Select(picture => Path.Combine(outputDir, code + "_" + Suffix(picture, heightLook) + ".png"))
            .ToList();
        foreach (var path in paths)
        {
            if (File.Exists(path))
            {
                throw new IOException("The output exists and is never overwritten: " + path);
            }
        }

        Directory.CreateDirectory(outputDir);
        var written = new List<ArenaMapRenderer.RenderedLayer>(pictures.Count);
        for (var i = 0; i < pictures.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (pictures[i] is not { } picture)
            {
                written.Add(WriteAutomap(paths[i], export, cancellationToken));
                continue;
            }

            var set = await source.LoadSurfacesAsync(summary, picture, ladder, cancellationToken)
                .ConfigureAwait(false);
            written.Add(WriteTopView(paths[i], picture, set, level, scale, requestedScale is null,
                picture == BosLevelWorldTopViewPaint.Height ? heightLook : null, cancellationToken,
                picture == BosLevelWorldTopViewPaint.Textured
                    ? BosLevelWorldTopView.DisplayRamp(export.Level.World.Platform)
                    : null));
        }

        return written;
    }

    /// <summary>
    ///     A picture's file name suffix: top, lighting, automap, and height, or height-&lt;look&gt; for a look other than gray
    ///     (so a gray and a colored export never share a name, and a gray one keeps its former name).
    /// </summary>
    /// <param name="picture">The picture; null for the automap.</param>
    /// <param name="heightLook">The height picture's look, or null for gray.</param>
    /// <returns>The suffix.</returns>
    private static string Suffix(BosLevelWorldTopViewPaint? picture, TopDownHeightLook? heightLook)
    {
        return picture switch
        {
            BosLevelWorldTopViewPaint.Textured => "top",
            BosLevelWorldTopViewPaint.Lighting => "lighting",
            BosLevelWorldTopViewPaint.Height => heightLook is null || ReferenceEquals(heightLook, TopDownHeightLook.Gray)
                ? "height"
                : "height-" + heightLook.Id,
            _ => "automap"
        };
    }

    /// <summary>Stages one top-view picture and publishes it only when complete, without replacing an existing file.</summary>
    /// <param name="path">The new output path.</param>
    /// <param name="picture">The top-view paint.</param>
    /// <param name="set">The measured surfaces.</param>
    /// <param name="level">The selected ladder level.</param>
    /// <param name="scale">The selected scale, for the report.</param>
    /// <param name="automatic">Whether scale was selected automatically.</param>
    /// <param name="heightLook">The height picture's look, or null for gray; only the height picture takes one.</param>
    /// <param name="cancellationToken">Cancels generation and the final publication boundary.</param>
    /// <param name="display">
    ///     The textured picture's display ramp (<see cref="BosLevelWorldTopView.DisplayRamp" />: the Xbox's gamma ramp), or
    ///     null; applied to the straight rows after every render, as the map's tiles apply it.
    /// </param>
    /// <returns>The completed picture's description.</returns>
    /// <exception cref="ArgumentException">A look for a picture other than the height, or a ramp for another than the textured.</exception>
    internal static ArenaMapRenderer.RenderedLayer WriteTopView(string path, BosLevelWorldTopViewPaint picture,
        TopDownSurfaceSet set, int level, int scale, bool automatic, TopDownHeightLook? heightLook,
        CancellationToken cancellationToken, TopDownDisplayRamp? display = null)
    {
        if (heightLook is not null && picture != BosLevelWorldTopViewPaint.Height)
        {
            throw new ArgumentException("Only the height picture takes a look.", nameof(heightLook));
        }

        if (display is not null && picture != BosLevelWorldTopViewPaint.Textured)
        {
            throw new ArgumentException("Only the textured picture takes a display ramp.", nameof(display));
        }

        var width = set.Ladder.PixelWidth(level);
        var height = set.Ladder.PixelHeight(level);
        TopDownHeightRamp? ramp = picture == BosLevelWorldTopViewPaint.Height
            ? BosLevelWorldTopView.HeightRamp(set) with { Look = heightLook }
            : null;
        StagedStreamExport.WriteGeneratedAsync(path, (file, token) =>
        {
            using var png = new TruecolorPngStreamWriter(file, width, height);
            for (var first = 0; first < height; first += StripRows)
            {
                var rows = Math.Min(StripRows, height - first);
                var pixels = ramp is { } heights
                    ? TopDownRasterizer.RenderHeights(set, level, 0, first, width, rows, heights, token)
                    : TopDownRasterizer.Render(set, level, 0, first, width, rows, token);
                TopDownRasterizer.Unpremultiply(pixels);
                display?.ApplyStraight(pixels);
                png.WriteRows(pixels);
            }

            png.Complete();
            return Task.CompletedTask;
        }, overwrite: false, cancellationToken: cancellationToken).GetAwaiter().GetResult();

        var culture = CultureInfo.InvariantCulture;
        var label = picture switch
        {
            BosLevelWorldTopViewPaint.Textured => BosLevelWorldTopView.TopLayerLabel,
            BosLevelWorldTopViewPaint.Lighting => BosLevelWorldTopView.LightingLayerLabel,
            _ => BosLevelWorldTopView.HeightLayerLabel
        };
        var report = string.Create(culture,
            $"level {level} of {set.Ladder.LevelCount}, {scale} px per 16 world units{(automatic ? " (automatic)" : string.Empty)}, " +
            $"reduction bounded at {BosLevelWorldTopView.ReductionSteps} steps; {set.Census.TrianglesKept} of " +
            $"{set.Census.TrianglesSeen} triangles kept");
        report += picture switch
        {
            BosLevelWorldTopViewPaint.Height => "; ramp " + ramp!.Value.Describe() + ", colors " +
                                                (heightLook ?? TopDownHeightLook.Gray).Id,
            BosLevelWorldTopViewPaint.Lighting => "; " + BosLevelWorldTopView.LightingNote,
            _ => "; " + BosLevelWorldTopView.ActorsNote
        };
        if (display is not null)
        {
            report += "; " + BosLevelWorldTopView.XboxDisplayNote;
        }

        return new ArenaMapRenderer.RenderedLayer(path, label, width, height, set.Census.Materials.Count, report);
    }

    /// <summary>Stages the game's automap and publishes it only when complete, without replacing an existing file.</summary>
    /// <param name="path">The new output path.</param>
    /// <param name="export">The prepared level and automap.</param>
    /// <param name="cancellationToken">Cancels generation and the final publication boundary.</param>
    /// <returns>The completed picture's description.</returns>
    internal static ArenaMapRenderer.RenderedLayer WriteAutomap(string path, BosLevelWorldMapExport export,
        CancellationToken cancellationToken)
    {
        var automap = export.Automap;
        StagedStreamExport.WriteGeneratedAsync(path, async (file, token) =>
        {
            token.ThrowIfCancellationRequested();
            var png = TruecolorPngEncoder.Encode(automap.Width, automap.Height,
                BosLevelWorldMapBuilder.NorthUp(automap), true);
            await file.WriteAsync(png, token).ConfigureAwait(false);
        }, overwrite: false, cancellationToken: cancellationToken).GetAwaiter().GetResult();

        return new ArenaMapRenderer.RenderedLayer(path, BosLevelWorldMapBuilder.AutomapLabel(automap.Platform),
            automap.Width, automap.Height, 0,
            "the game's own automap at its 0.12 texels a unit, north up; " + BosLevelWorldMapBuilder.StaticNote);
    }
}
