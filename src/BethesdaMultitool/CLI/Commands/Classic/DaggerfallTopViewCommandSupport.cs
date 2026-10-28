using System.Globalization;
using System.Numerics;
using System.Text;
using BethesdaMultitool.CLI.Rendering.Map;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Operations;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.CLI.Commands.Classic;

/// <summary>
///     <c>classic map export &lt;DF root&gt; --world-entry &lt;catalog id&gt;</c>: the picture a Daggerfall world entry's 2D
///     map draws, written from the very surface sets its tile sources build
///     (<see cref="DaggerfallWorldSource.BuildTopViewsAsync" />, the same gated builds): an exterior's or a wilderness's
///     textured top view, a dungeon's "All" and one slice per offered storey (<c>--storey</c>); or, for an exterior,
///     FALL.EXE's town automap colors (<c>--colors automap</c>) or the diagnostic hues (<c>--colors diagnostic</c>).
/// </summary>
/// <remarks>
///     <para>
///         <b>Ids.</b> The world catalog's own (as <c>render classic-world -e</c> takes them):
///         <c>daggerfall/location/R/I/exterior</c>, <c>.../dungeon</c> or <c>.../wilderness</c>; an unknown id is refused
///         with the nearest ones. The input is the install (the directory holding ARENA2, or ARENA2).
///     </para>
///     <para>
///         <b>Scale.</b> Pixels a cell (an exterior's or a wilderness's ground tile of 256 block units, a dungeon's 256-unit
///         cell), a power of two from 1 to the ladder's finest (64, 128 for a dungeon); automatic when omitted: the largest
///         that keeps the longer side at most 4,096 pixels (<see cref="TopDownLevelLadder.LargestCellPixels" />). The game's
///         automap and the hues are written at their own size (one pixel an automap pixel, 64 a block).
///     </para>
///     <para>
///         <b>Memory.</b> Only the pictures <c>--storey</c> selects are cut, one at a time: each slice is cut from the "All"
///         set when it is written and released after (<see cref="DaggerfallTopViewPicture.CreateSet" />; package review
///         PB-S3), so at most the "All" set and one slice are held at once.
///     </para>
///     <para>
///         <b>Failure.</b> A set with a failed instance is refused, naming every key and reason, as the 2D map's tile source
///         refuses it (design review DR-M1): the CLI never writes a picture the GUI would not show.
///     </para>
/// </remarks>
internal static class DaggerfallTopViewCommandSupport
{
    /// <summary>The <c>--storey</c> value that writes "All" and every offered storey (the default).</summary>
    public const string EveryStorey = "every";

    /// <summary>The <c>--storey</c> value that writes "All" only.</summary>
    public const string AllStoreys = "all";

    /// <summary>The <c>--storey</c> value that writes the start storey's slice.</summary>
    public const string StartStorey = "start";

    /// <summary>The <c>--colors</c> value for the textured top view.</summary>
    public const string TexturesColors = "textures";

    /// <summary>The <c>--colors</c> value for FALL.EXE's town automap colors.</summary>
    public const string AutomapColors = "automap";

    /// <summary>The <c>--colors</c> value for the diagnostic hues.</summary>
    public const string DiagnosticColors = "diagnostic";

    /// <summary>The id prefix of every Daggerfall world entry.</summary>
    private const string DaggerfallPrefix = "daggerfall/";

    /// <summary>Writes an entry's pictures (see the type remarks).</summary>
    /// <param name="input">The install root, or ARENA2.</param>
    /// <param name="entryId">The world catalog id.</param>
    /// <param name="storey">The <c>--storey</c> value, or null.</param>
    /// <param name="colors">The <c>--colors</c> value.</param>
    /// <param name="scale">The <c>--scale</c> value, or null for automatic.</param>
    /// <param name="outputDir">The output directory.</param>
    /// <param name="cancellationToken">Cancels the builds and the renders.</param>
    /// <returns>The images written.</returns>
    /// <exception cref="InvalidOperationException">A usage error, or the entry has no such picture.</exception>
    /// <exception cref="InvalidDataException">The top view has a failed instance.</exception>
    public static IReadOnlyList<ArenaMapRenderer.RenderedLayer> Export(string input, string entryId, string? storey,
        string colors, int? scale, string outputDir, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(entryId);
        ArgumentNullException.ThrowIfNull(colors);
        ArgumentNullException.ThrowIfNull(outputDir);
        if (!entryId.StartsWith(DaggerfallPrefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "--world-entry reads a Daggerfall install's world catalog (ids daggerfall/location/R/I/exterior, " +
                ".../dungeon or .../wilderness); other games' world entries are not routed yet.");
        }

        if (!Directory.Exists(input))
        {
            throw new DirectoryNotFoundException("--world-entry takes the Daggerfall install directory: " + input);
        }

        DaggerfallWorldInstall install;
        try
        {
            install = DaggerfallWorldInstall.Locate(Path.GetFullPath(input));
        }
        catch (FileNotFoundException error)
        {
            throw new InvalidOperationException(
                "--world-entry reads a Daggerfall install; " + input + " is not one: " + error.Message, error);
        }

        var source = DaggerfallWorldSource.Open(input);
        try
        {
            var catalog = source.LoadCatalogAsync(cancellationToken).AsTask().GetAwaiter().GetResult();
            if (!catalog.TryGetEntry(entryId, out var entry))
            {
                throw new InvalidOperationException("The Daggerfall catalog lists no entry " + entryId +
                                                    Nearest(catalog, entryId) + ".");
            }

            if (!source.TryGetTarget(entryId, out var target) || target.Document is not { } document)
            {
                throw new InvalidOperationException(entryId + " opens no view: " +
                                                    (entry.UnavailableReason ?? "no document") + ".");
            }

            if (!string.Equals(colors, TexturesColors, StringComparison.Ordinal))
            {
                if (storey is not null)
                {
                    throw new InvalidOperationException("--storey applies to a dungeon's textured top view only.");
                }

                if (scale is not null)
                {
                    throw new InvalidOperationException(
                        "--scale applies to the textured top view; the automap is written at its own size (one pixel an " +
                        "automap pixel, 64 a block).");
                }

                return [Automap(source, install, document, colors, Stem(entryId), outputDir, cancellationToken)];
            }

            if (storey is not null && document.Kind != DaggerfallWorldDocumentKind.Dungeon)
            {
                throw new InvalidOperationException("--storey applies to a dungeon entry only; " + entryId +
                                                    " has one top view.");
            }

            var pictures = source.BuildTopViewsAsync(entry, cancellationToken).AsTask().GetAwaiter().GetResult();
            var chosen = Choose(pictures, storey ?? EveryStorey, entryId);
            var layers = new List<ArenaMapRenderer.RenderedLayer>(chosen.Count);
            foreach (var picture in chosen)
            {
                layers.Add(Write(picture, scale, Stem(entryId), outputDir, cancellationToken));
            }

            return layers;
        }
        finally
        {
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>The file name of a picture (see the type remarks): the entry's stem, a storey's index, <c>_top.png</c>.</summary>
    /// <param name="stem">The entry's stem (<see cref="Stem" />).</param>
    /// <param name="storey">A dungeon slice's storey, or null.</param>
    /// <returns>The name, a negative storey written with a leading <c>m</c> (<c>storeym2</c>).</returns>
    public static string FileName(string stem, int? storey)
    {
        if (storey is not { } value)
        {
            return stem + "_top.png";
        }

        var index = value < 0
            ? "m" + (-(long)value).ToString(CultureInfo.InvariantCulture)
            : value.ToString(CultureInfo.InvariantCulture);
        return stem + "_storey" + index + "_top.png";
    }

    /// <summary>An entry id as a file stem: every '/' as '_'.</summary>
    /// <param name="entryId">The id.</param>
    /// <returns>The stem.</returns>
    public static string Stem(string entryId)
    {
        ArgumentNullException.ThrowIfNull(entryId);
        return entryId.Replace('/', '_');
    }

    /// <summary>The pictures a <c>--storey</c> value selects.</summary>
    private static List<DaggerfallTopViewPicture> Choose(IReadOnlyList<DaggerfallTopViewPicture> pictures, string storey,
        string entryId)
    {
        if (string.Equals(storey, EveryStorey, StringComparison.Ordinal))
        {
            return [.. pictures];
        }

        if (string.Equals(storey, AllStoreys, StringComparison.Ordinal))
        {
            return [pictures[0]];
        }

        var slices = pictures.Where(static picture => picture.Storey is not null).ToList();
        if (string.Equals(storey, StartStorey, StringComparison.Ordinal))
        {
            var start = slices.FirstOrDefault(static picture => picture.IsDefault) ??
                        throw new InvalidOperationException(entryId +
                                                            " has no start marker storey (its map opens on \"All\").");
            return [start];
        }

        if (!int.TryParse(storey, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var index))
        {
            throw new InvalidOperationException("--storey takes all, start, every or a storey index; got " + storey + ".");
        }

        var match = slices.FirstOrDefault(picture => picture.Storey == index) ??
                    throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                        $"{entryId} offers no storey {index}; it offers {Offered(slices)}."));
        return [match];
    }

    private static string Offered(List<DaggerfallTopViewPicture> slices)
    {
        return slices.Count == 0
            ? "none"
            : string.Join(", ", slices.Select(static picture => picture.Storey!.Value.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>Renders one picture at the asked or automatic scale and writes it (see the type remarks).</summary>
    private static ArenaMapRenderer.RenderedLayer Write(DaggerfallTopViewPicture picture, int? scale, string stem,
        string outputDir, CancellationToken cancellationToken)
    {
        var set = picture.CreateSet(cancellationToken);
        if (set.Census.FailedInstances.Count > 0)
        {
            throw new InvalidDataException("The top view (" + picture.Label + ") has " +
                                           set.Census.FailedInstances.Count.ToString(CultureInfo.InvariantCulture) +
                                           " failed instance(s), which the 2D map refuses too: " + string.Join("; ",
                                               set.Census.FailedInstances.Select(static failure =>
                                                   failure.ModelKey + ": " + failure.Reason)));
        }

        var finest = picture.FinestPixelsPerCell;
        var ladder = set.Ladder;
        var cells = (int)Math.Ceiling(Math.Max(ladder.Width, ladder.Height) * ladder.FinestPixelsPerUnit / finest - 1e-9);
        var pixelsPerCell = scale ?? TopDownLevelLadder.LargestCellPixels(Math.Max(1, cells), finest,
            TopDownLevelLadder.CliMaximumSidePixels);
        if (!TopDownLevelLadder.IsPowerOfTwo(pixelsPerCell) || pixelsPerCell > finest)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"--scale takes a power of two from 1 to {finest} pixels a cell for this top view; got {pixelsPerCell}."));
        }

        var level = BitOperations.Log2((uint)(finest / pixelsPerCell));
        var path = Path.Combine(outputDir, FileName(stem, picture.Storey));
        var (width, height, transparent) = TopDownPngExport.Write(set, level, path, cancellationToken);
        return new ArenaMapRenderer.RenderedLayer(path, picture.Label, width, height, set.Census.Materials.Count,
            Report(picture, set.Census, pixelsPerCell, scale is null, level, transparent));
    }

    /// <summary>
    ///     The report line: scale and whether automatic, level, instances, triangles kept, minified, outside the ladder, a
    ///     slice's cut counts, transparent pixels, and whether this is the layer the map opens on.
    /// </summary>
    private static string Report(DaggerfallTopViewPicture picture, TopDownCensus census, int pixelsPerCell,
        bool automatic, int level, long transparent)
    {
        var culture = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        var unit = picture.FinestPixelsPerCell == DaggerfallDungeonTopView.FinestPixelsPerCell ? "256-unit cell" : "ground tile";
        text.Append(culture, $"{pixelsPerCell} px a {unit}");
        if (automatic)
        {
            text.Append(" (automatic)");
        }

        text.Append(culture, $"; level {level}; {census.Instances} instance(s)");
        text.Append(culture,
            $"; {census.TrianglesKept} triangle(s) kept, {census.MinifiedTriangles} minified, {census.TrianglesOutsideLadder} outside the ladder");
        if (picture.Storey is not null)
        {
            text.Append(culture, $"; cut: {census.TrianglesAboveCut} above, {census.TrianglesClipped} clipped");
        }

        text.Append(culture, $"; {transparent} transparent pixel(s)");
        if (picture.IsDefault)
        {
            text.Append("; the map's default layer");
        }

        return text.ToString();
    }

    /// <summary>An exterior's game automap or diagnostic hues as a PNG (see the type summary).</summary>
    private static ArenaMapRenderer.RenderedLayer Automap(DaggerfallWorldSource source, DaggerfallWorldInstall install,
        DaggerfallWorldDocument document, string colors, string stem, string outputDir,
        CancellationToken cancellationToken)
    {
        if (document.Kind == DaggerfallWorldDocumentKind.Dungeon)
        {
            throw new InvalidOperationException("--colors " + colors +
                                                " draws a town automap; FALL.EXE's dungeon automap is not read, so a dungeon has only its textured top view.");
        }

        if (document.Kind != DaggerfallWorldDocumentKind.Exterior)
        {
            throw new InvalidOperationException("--colors " + colors +
                                                " draws a town automap; a wilderness has only its textured top view.");
        }

        var level = source.LoadExteriorAsync(document.Id, cancellationToken).AsTask().GetAwaiter().GetResult() ??
                    throw new InvalidOperationException(document.Id + " does not load as an exterior.");
        MapRaster raster;
        string label;
        if (string.Equals(colors, AutomapColors, StringComparison.Ordinal))
        {
            if (!DaggerfallExteriorAutomap.IsShownInGame(level.Location))
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"FALL.EXE opens no town automap for location type {level.Location.HeaderByte105} (record header byte 105), so it has no game colors."));
            }

            var path = install.FindFile(DaggerfallPalRaw.FileName) ??
                       throw new InvalidOperationException("The game's automap colors need " + DaggerfallPalRaw.FileName +
                                                           ", which the install does not hold.");
            raster = DaggerfallExteriorAutomap.GameColorRaster(level,
                DaggerfallPalRaw.Parse(File.ReadAllBytes(path), Path.GetFileName(path)));
            label = DaggerfallExteriorMapBuilder.GameColorsLabel;
        }
        else
        {
            raster = DaggerfallExteriorAutomap.Raster(level);
            label = DaggerfallExteriorMapBuilder.AutomapLabel;
        }

        var image = raster.Image;
        var output = Path.Combine(outputDir, stem + "_" + colors + ".png");
        StagedStreamExport.WriteGeneratedAsync(output, async (stream, token) =>
        {
            token.ThrowIfCancellationRequested();
            var encoded = TruecolorPngEncoder.Encode(image.Width, image.Height, image.Pixels.Span, true);
            await stream.WriteAsync(encoded, token).ConfigureAwait(false);
        }, overwrite: true, cancellationToken: cancellationToken).GetAwaiter().GetResult();
        return new ArenaMapRenderer.RenderedLayer(output, label, image.Width, image.Height, 0,
            "one pixel an automap pixel, 64 a block");
    }

    /// <summary>Up to five catalog ids nearest an unknown one (the longest shared prefix), for the refusal.</summary>
    private static string Nearest(WorldCatalog catalog, string entryId)
    {
        var scored = catalog.Entries
            .Select(entry => (entry.Id, Shared: SharedPrefix(entry.Id, entryId)))
            .Where(static pair => pair.Shared > DaggerfallPrefix.Length)
            .OrderByDescending(static pair => pair.Shared)
            .ThenBy(static pair => pair.Id, StringComparer.Ordinal)
            .Take(5)
            .Select(static pair => pair.Id)
            .ToList();
        return scored.Count == 0 ? string.Empty : "; nearest: " + string.Join(", ", scored);
    }

    private static int SharedPrefix(string left, string right)
    {
        var length = Math.Min(left.Length, right.Length);
        var shared = 0;
        while (shared < length && left[shared] == right[shared])
        {
            shared++;
        }

        return shared;
    }
}
