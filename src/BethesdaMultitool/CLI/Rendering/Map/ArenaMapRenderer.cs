using BethesdaMultitool.Core.Formats.Bsa.Index;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.CLI.Rendering.Map;

/// <summary>
///     Renders Arena voxel maps (<c>.MIF</c> levels, <c>.RMD</c> wilderness chunks and generated levels) to PNG.
///     <para>
///         <b>Textured top view</b> (owner ruling 2026-10-13; textured 2D maps design, section 10): with the install the
///         map sits in, each level is read as the 3D view reads it (<see cref="ArenaSceneDocuments" />, over the given
///         file's bytes, so a modified copy beside an install is drawn as itself) and painted as
///         <see cref="ArenaTopView" /> paints it: the up-facing front of every surface, highest wins, from the document's own
///         images and UVs, as <c>&lt;stem&gt;[_Lnn]_top.png</c>, one PNG per level at any scale, streamed in
///         <see cref="StripRows" />-row strips through <see cref="TruecolorPngStreamWriter" />. The thin walls (doors,
///         see-through walls, edge plates and diagonals) and the walls over passages are stroked in by default
///         (<see cref="ArenaThinWalls" />, owner decision M2D-2), each a pixel whose center lies within w / 2 of a segment,
///         w = max(1, s / 32) pixels at s pixels a voxel, composited source over in straight 8-bit alpha.
///     </para>
///     <para>
///         <b>Scale.</b> Pixels a voxel, a power of two from 1 to <see cref="ArenaTopView.FinestPixelsPerVoxel" />; when
///         omitted the largest up to 64 that keeps the longer side at most 4,096 pixels (owner decision M2D-10): 64 up to 64
///         voxels (texel-exact for every voxel texture), 32 up to 128. Every coarser scale is the 2 x 2 box reduction of the
///         one above it. The world-space water and lava (one texel a native unit) are texel-exact only at 128; below it the
///         report line says how many of their texels each pixel averages.
///     </para>
///     <para>
///         <b>Diagnostic hues</b> (<c>--colors diagnostic</c>, and every map without an install): the FLOR, MAP1 and MAP2
///         planes, one PNG per plane, each voxel in a stable hue of its id (<see cref="VoxelLayerRasterizer.ColorFor" />),
///         through the rasterizer the Assets pane draws with
///         (<see cref="ArenaMapLevel2DSource.RasterizeAutomap(ushort[], int, int, int)" />), north up and east right. The
///         wilderness block grid (<see cref="RenderGrid" />) holds block numbers and always draws in hues.
///     </para>
///     <para>
///         <b>The game's automap</b> (<c>--colors automap</c>; owner decision 2026-10-14): every level as ACD.EXE's automap
///         draws it, <c>&lt;stem&gt;[_Lnn]_automap.png</c>, each voxel a 3 x 3 cell (<see cref="ArenaAutomapRaster.GameScale" />,
///         the game's; <c>--scale</c> overrides it) in the game's colors (<see cref="ArenaAutomapColors" /> through AUTOMAP.IMG's
///         palette, <see cref="ArenaAutomapPalette" />), every cell seen at full intensity, the cells the game leaves empty
///         transparent: the game's first pass without its parchment background, the player's arrow and the notes, which at
///         that seen value is the whole picture (its smoothing pass changes no pixel, emulated). It needs the install around
///         the map, for AUTOMAP.IMG and the level's .INF, whose ids name the transitions and menu walls.
///     </para>
/// </summary>
internal static class ArenaMapRenderer
{
    /// <summary>The rows the top view renders and streams at a time.</summary>
    public const int StripRows = 512;

    /// <summary>The scale every diagnostic plane takes when none is given, as every other map export does.</summary>
    public const int DiagnosticScale = 4;

    /// <summary>The scale the game's automap takes when none is given: the game's own 3 x 3 cell.</summary>
    public const int AutomapScale = ArenaAutomapRaster.GameScale;

    /// <summary>
    ///     The scale a top view renders at: the given one when it is a power of two from 1 to the finest density, else
    ///     refused; the automatic one (<see cref="ArenaTopView.AutomaticScale" />) when none is given.
    /// </summary>
    /// <param name="scale">The <c>--scale</c> value, or null.</param>
    /// <param name="width">The level's width in voxels.</param>
    /// <param name="depth">The level's depth in voxels.</param>
    /// <returns>The scale in pixels a voxel.</returns>
    /// <exception cref="InvalidOperationException">The given scale is not one the top view renders.</exception>
    public static int TopViewScale(int? scale, int width, int depth)
    {
        if (scale is not { } given)
        {
            return ArenaTopView.AutomaticScale(width, depth);
        }

        if (!ArenaTopView.IsScale(given))
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"--scale for the Arena top view is a power of two from 1 to {ArenaTopView.FinestPixelsPerVoxel} pixels a " +
                $"voxel; got {given}."));
        }

        return given;
    }

    /// <summary>The top view of every level of a .MIF over its bytes, through the install at a data root.</summary>
    /// <param name="bytes">The map's bytes.</param>
    /// <param name="fileName">The map's file name; its stem names the PNGs.</param>
    /// <param name="dataRoot">The ARENA data directory the companions resolve through.</param>
    /// <param name="outputDir">The directory the PNGs are written to.</param>
    /// <param name="scale">Pixels a voxel, or null for the automatic scale.</param>
    /// <param name="thinWalls">Whether the thin walls and passage outlines are stroked in.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>The images written, and a note per level that builds none.</returns>
    public static IReadOnlyList<RenderedLayer> RenderMifTopView(byte[] bytes, string fileName, string dataRoot,
        string outputDir, int? scale, bool thinWalls, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);
        var map = ArenaMifSceneSource.Read(bytes, fileName, cancellationToken).Map;
        var stem = Path.GetFileNameWithoutExtension(fileName);
        return WithCompanions(dataRoot, companions =>
        {
            var layers = new List<RenderedLayer>(map.Levels.Count);
            for (var index = 0; index < map.Levels.Count; index++)
            {
                var levelIndex = index;
                var name = map.Levels.Count == 1
                    ? stem + "_top.png"
                    : string.Create(CultureInfo.InvariantCulture, $"{stem}_L{levelIndex:D2}_top.png");
                layers.Add(TopView(Path.Combine(outputDir, name), ArenaWorldIds.MifLevel(fileName, levelIndex), scale,
                    thinWalls, () => ArenaSceneDocuments.ReadMifLevelAsync(companions,
                        Occurrence(fileName, bytes), fileName, bytes, levelIndex, cancellationToken),
                    cancellationToken));
            }

            return layers;
        });
    }

    /// <summary>The top view of a .RMD chunk over its bytes, textured through the wilderness default .INF.</summary>
    /// <param name="bytes">The chunk's bytes.</param>
    /// <param name="fileName">The chunk's file name; its stem names the PNG.</param>
    /// <param name="dataRoot">The ARENA data directory.</param>
    /// <param name="outputDir">The output directory.</param>
    /// <param name="scale">Pixels a voxel, or null for the automatic scale.</param>
    /// <param name="thinWalls">Whether the thin walls are stroked in.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>The image written.</returns>
    public static IReadOnlyList<RenderedLayer> RenderRmdTopView(byte[] bytes, string fileName, string dataRoot,
        string outputDir, int? scale, bool thinWalls, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);
        var path = Path.Combine(outputDir, Path.GetFileNameWithoutExtension(fileName) + "_top.png");
        var layer = WithCompanions(dataRoot, companions => TopView(path, ArenaWorldIds.Rmd(fileName), scale, thinWalls,
            () => ArenaSceneDocuments.ReadRmdChunkAsync(companions, Occurrence(fileName, bytes), fileName, bytes,
                cancellationToken), cancellationToken));
        return [layer];
    }

    /// <summary>The top view of a generated level (a city from <c>--location</c>), read over its planes.</summary>
    /// <param name="level">The generated level as its scene read names it.</param>
    /// <param name="stem">The stem the PNG is named by.</param>
    /// <param name="dataRoot">The ARENA data directory.</param>
    /// <param name="outputDir">The output directory.</param>
    /// <param name="scale">Pixels a voxel, or null for the automatic scale.</param>
    /// <param name="thinWalls">Whether the thin walls are stroked in.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>The image written.</returns>
    public static RenderedLayer RenderGeneratedTopView(ArenaSceneGeneratedLevel level, string stem, string dataRoot,
        string outputDir, int? scale, bool thinWalls, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(stem);
        var bytes = ArenaSceneDocuments.PlaneBytes(level.Planes);
        return WithCompanions(dataRoot, companions => TopView(Path.Combine(outputDir, stem + "_top.png"),
            level.DocumentId, scale, thinWalls,
            () => ArenaSceneDocuments.ReadGeneratedAsync(companions, Occurrence("generated/" + stem, bytes), bytes, level,
                cancellationToken), cancellationToken));
    }

    /// <summary>Every level of a .MIF in the game's automap colors (see the type remarks), through the install at a data root.</summary>
    /// <param name="bytes">The map's bytes.</param>
    /// <param name="fileName">The map's file name; its stem names the PNGs.</param>
    /// <param name="dataRoot">The ARENA data directory AUTOMAP.IMG and the .INF files resolve through.</param>
    /// <param name="outputDir">The directory the PNGs are written to.</param>
    /// <param name="scale">Pixels a voxel, or null for the game's 3.</param>
    /// <returns>The images written, and a note per level whose .INF does not resolve.</returns>
    /// <exception cref="InvalidOperationException">The install holds no readable AUTOMAP.IMG, or the scale is below 1.</exception>
    public static IReadOnlyList<RenderedLayer> RenderMifAutomap(byte[] bytes, string fileName, string dataRoot,
        string outputDir, int? scale)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);
        var map = ArenaMifFile.Parse(bytes, fileName);
        var stem = Path.GetFileNameWithoutExtension(fileName);
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, dataRoot);
        var palette = RequireAutomapPalette(library);
        var layers = new List<RenderedLayer>(map.Levels.Count);
        for (var index = 0; index < map.Levels.Count; index++)
        {
            var level = map.Levels[index];
            var name = map.Levels.Count == 1
                ? stem + "_automap.png"
                : string.Create(CultureInfo.InvariantCulture, $"{stem}_L{index:D2}_automap.png");
            var kind = ArenaLevelLibrary.KindOf(level);
            var label = map.Levels.Count == 1
                ? fileName
                : string.Create(CultureInfo.InvariantCulture, $"{fileName} level {index}");
            layers.Add(Automap(Path.Combine(outputDir, name), label, ArenaLevelPlanes.FromMifLevel(level), kind,
                ArenaLevelLibrary.InfFileName(level.InfoFile, kind, null), library, palette, scale));
        }

        return layers;
    }

    /// <summary>A .RMD chunk in the game's automap colors, through the wilderness default .INF.</summary>
    /// <param name="bytes">The chunk's bytes.</param>
    /// <param name="fileName">The chunk's file name; its stem names the PNG.</param>
    /// <param name="dataRoot">The ARENA data directory.</param>
    /// <param name="outputDir">The output directory.</param>
    /// <param name="scale">Pixels a voxel, or null for the game's 3.</param>
    /// <returns>The image written.</returns>
    /// <exception cref="InvalidOperationException">The install holds no readable AUTOMAP.IMG, or the scale is below 1.</exception>
    public static IReadOnlyList<RenderedLayer> RenderRmdAutomap(byte[] bytes, string fileName, string dataRoot,
        string outputDir, int? scale)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentNullException.ThrowIfNull(fileName);
        var chunk = ArenaRmdFile.Parse(bytes, fileName);
        using var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, dataRoot);
        var palette = RequireAutomapPalette(library);
        var path = Path.Combine(outputDir, Path.GetFileNameWithoutExtension(fileName) + "_automap.png");
        return
        [
            Automap(path, fileName, ArenaLevelPlanes.FromRmd(chunk), ArenaMapKind.Wilderness,
                ArenaLevelLibrary.InfFileName(null, ArenaMapKind.Wilderness, null), library, palette, scale)
        ];
    }

    /// <summary>A generated level (a city from <c>--location</c>) in the game's automap colors, through its chosen .INF.</summary>
    /// <param name="level">The generated level.</param>
    /// <param name="stem">The stem the PNG is named by.</param>
    /// <param name="library">The install's library (the generator's).</param>
    /// <param name="outputDir">The output directory.</param>
    /// <param name="scale">Pixels a voxel, or null for the game's 3.</param>
    /// <returns>The image written.</returns>
    /// <exception cref="InvalidOperationException">The install holds no readable AUTOMAP.IMG, or the scale is below 1.</exception>
    public static RenderedLayer RenderGeneratedAutomap(ArenaGeneratedLevel level, string stem, ArenaLevelLibrary library,
        string outputDir, int? scale)
    {
        ArgumentNullException.ThrowIfNull(level);
        ArgumentNullException.ThrowIfNull(stem);
        ArgumentNullException.ThrowIfNull(library);
        return Automap(Path.Combine(outputDir, stem + "_automap.png"), level.Name, level.Planes, level.Kind,
            ArenaLevelLibrary.InfFileName(null, level.Kind, level.InfName), library, RequireAutomapPalette(library),
            scale);
    }

    /// <summary>Renders the three planes of every level in a .MIF in diagnostic hues.</summary>
    /// <param name="map">The map.</param>
    /// <param name="outputDir">The directory the PNGs are written to.</param>
    /// <param name="scale">Pixels per voxel edge.</param>
    /// <returns>The layers written.</returns>
    public static IReadOnlyList<RenderedLayer> RenderMif(ArenaMifFile map, string outputDir, int scale)
    {
        ArgumentNullException.ThrowIfNull(map);

        Directory.CreateDirectory(outputDir);
        var baseName = Path.GetFileNameWithoutExtension(map.Name);
        var written = new List<RenderedLayer>();

        for (var levelIndex = 0; levelIndex < map.Levels.Count; levelIndex++)
        {
            var level = map.Levels[levelIndex];
            foreach (var (layerName, voxels) in EnumerateLayers(level))
            {
                if (voxels.Length == 0)
                {
                    continue;
                }

                var fileName = map.Levels.Count == 1
                    ? $"{baseName}_{layerName}.png"
                    : $"{baseName}_L{levelIndex:D2}_{layerName}.png";
                written.Add(WriteLayer(Path.Combine(outputDir, fileName), layerName, voxels, map.Width, map.Depth,
                    scale));
            }
        }

        return written;
    }

    /// <summary>Renders the three planes of a .RMD wilderness chunk in diagnostic hues.</summary>
    /// <param name="chunk">The chunk.</param>
    /// <param name="name">Its file name, which names the PNGs.</param>
    /// <param name="outputDir">The directory the PNGs are written to.</param>
    /// <param name="scale">Pixels per voxel edge.</param>
    /// <returns>The layers written.</returns>
    public static IReadOnlyList<RenderedLayer> RenderRmd(ArenaRmdFile chunk, string name, string outputDir, int scale)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        return RenderPlanes(ArenaLevelPlanes.FromRmd(chunk), Path.GetFileNameWithoutExtension(name), outputDir, scale);
    }

    /// <summary>
    ///     Renders the three planes of planes in the parsed-level layout, a generated city or wilderness window among them
    ///     (<c>ArenaGeneratedLevel.Planes</c>), in diagnostic hues.
    /// </summary>
    /// <param name="planes">The planes.</param>
    /// <param name="baseName">The stem the PNGs are named by.</param>
    /// <param name="outputDir">The directory the PNGs are written to.</param>
    /// <param name="scale">Pixels per voxel edge.</param>
    /// <returns>The layers written.</returns>
    public static IReadOnlyList<RenderedLayer> RenderPlanes(ArenaLevelPlanes planes, string baseName, string outputDir,
        int scale)
    {
        ArgumentNullException.ThrowIfNull(planes);
        ArgumentNullException.ThrowIfNull(baseName);

        Directory.CreateDirectory(outputDir);
        var layers = new (string Name, ushort[] Voxels)[]
        {
            ("FLOR", planes.Floor),
            ("MAP1", planes.Map1),
            ("MAP2", planes.Map2)
        };

        return
        [
            .. layers.Where(l => l.Voxels.Length > 0).Select(l => WriteLayer(
                Path.Combine(outputDir, $"{baseName}_{l.Name}.png"), l.Name, l.Voxels, planes.Width, planes.Depth,
                scale))
        ];
    }

    /// <summary>Renders one grid of ids (a wilderness block grid, say) as a single image, in diagnostic hues.</summary>
    /// <param name="cells">The ids, row-major.</param>
    /// <param name="width">Columns.</param>
    /// <param name="depth">Rows.</param>
    /// <param name="name">The stem the PNG is named by.</param>
    /// <param name="layerName">The layer's name.</param>
    /// <param name="outputDir">The directory the PNG is written to.</param>
    /// <param name="scale">Pixels per cell edge.</param>
    /// <returns>The layer written.</returns>
    public static RenderedLayer RenderGrid(ushort[] cells, int width, int depth, string name, string layerName,
        string outputDir, int scale)
    {
        ArgumentNullException.ThrowIfNull(cells);
        Directory.CreateDirectory(outputDir);
        return WriteLayer(Path.Combine(outputDir, $"{name}_{layerName}.png"), layerName, cells, width, depth, scale);
    }

    /// <summary>
    ///     Reads one level, builds its top view and streams it to a PNG (see the type remarks); a level that builds no voxel
    ///     face writes nothing and is reported.
    /// </summary>
    private static RenderedLayer TopView(string path, string documentId, int? scale, bool thinWalls,
        Func<Task<ArenaSceneRead>> read, CancellationToken cancellationToken)
    {
        ArenaSceneRead scene;
        try
        {
            scene = read().GetAwaiter().GetResult();
        }
        catch (NotSupportedException error)
        {
            return new RenderedLayer(path, "top view", 0, 0, 0, "not written: " + error.Message);
        }

        var result = scene.Levels[0];
        var planes = result.Level.Planes;
        var kind = result.Level.Kind;
        var pixelsPerVoxel = TopViewScale(scale, planes.Width, planes.Depth);
        var set = ArenaTopView.BuildAsync(scene.Document, documentId, planes.Width, planes.Depth, cancellationToken)
            .GetAwaiter().GetResult();
        var census = ArenaTopView.Classify(set, planes, kind);
        var walls = thinWalls ? ArenaThinWalls.Build(planes, kind, result.Inf.Textures.Ceiling.FogInterior) : null;
        var level = ArenaTopView.LevelOf(pixelsPerVoxel);
        var width = set.Ladder.PixelWidth(level);
        var height = set.Ladder.PixelHeight(level);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".");
        using (var file = File.Create(path))
        using (var png = new TruecolorPngStreamWriter(file, width, height))
        {
            for (var first = 0; first < height; first += StripRows)
            {
                var rows = Math.Min(StripRows, height - first);
                var pixels = TopDownRasterizer.Render(set, level, 0, first, width, rows, cancellationToken);
                TopDownRasterizer.Unpremultiply(pixels);
                if (walls is not null)
                {
                    StrokeWalls(pixels, width, first, rows, walls, pixelsPerVoxel);
                }

                png.WriteRows(pixels);
            }

            png.Complete();
        }

        var label = string.Create(CultureInfo.InvariantCulture, $"top view of {result.Level.Label}");
        return new RenderedLayer(path, label, width, height, set.Census.Materials.Count,
            DescribeLayer(set, census, walls, pixelsPerVoxel, scale is null));
    }

    /// <summary>
    ///     Strokes a strip's thin walls and passage outlines (see the type remarks): doors, then see-through walls, then
    ///     edges and diagonals, then the outlines, each style composited once over the pixels its segments cover.
    /// </summary>
    internal static void StrokeWalls(Span<byte> strip, int width, int firstRow, int rows, ArenaThinWallSet walls,
        int pixelsPerVoxel)
    {
        ArgumentNullException.ThrowIfNull(walls);
        var density = pixelsPerVoxel / (double)ArenaWorldFrame.UnitsPerVoxel;
        var strokeWidth = Math.Max(1.0, pixelsPerVoxel / 32.0);
        foreach (var style in Enum.GetValues<ArenaThinWallStyle>())
        {
            var segments = new List<TopDownStrokeSegment>();
            foreach (var segment in walls.Segments)
            {
                if (segment.Style == style)
                {
                    segments.Add(new TopDownStrokeSegment(segment.Start.X * density, segment.Start.Y * density,
                        segment.End.X * density, segment.End.Y * density));
                }
            }

            var color = ArenaThinWalls.Color(style);
            TopDownStrokeRasterizer.Composite(strip, width, firstRow, rows, segments, strokeWidth,
                (TopDownImage.RoundToByte(color.X * 255), TopDownImage.RoundToByte(color.Y * 255),
                    TopDownImage.RoundToByte(color.Z * 255), TopDownImage.RoundToByte(color.W * 255)));
        }
    }

    /// <summary>
    ///     The report line of a top view (design section 10): the scale and whether it was chosen automatically, how many
    ///     water and lava texels each pixel box-averages below the finest scale, the background and passage voxels, the
    ///     stand-in caps by kind, the white (missing-texture) pixels by material, the distinct materials and the thin-wall
    ///     shapes.
    /// </summary>
    private static string DescribeLayer(TopDownSurfaceSet set, ArenaTopViewCensus census, ArenaThinWallSet? walls,
        int pixelsPerVoxel, bool automatic)
    {
        var culture = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        text.Append(culture, $"{pixelsPerVoxel} px a voxel");
        if (automatic)
        {
            text.Append(pixelsPerVoxel < ArenaTopView.MaximumAutomaticPixelsPerVoxel
                ? " (automatic; --scale 64 for texel-exact voxel textures)"
                : " (automatic)");
        }

        if (pixelsPerVoxel < ArenaTopView.FinestPixelsPerVoxel && census.WorldSpaceSurfaces > 0)
        {
            // Water and lava are mapped at one texel a native unit, so only the finest scale shows them texel for texel.
            var texels = ArenaTopView.FinestPixelsPerVoxel / pixelsPerVoxel;
            text.Append(culture, $"; water/lava {texels} x {texels} texels a pixel, box-averaged ");
            text.Append(culture, $"(--scale {ArenaTopView.FinestPixelsPerVoxel} for texel-exact)");
        }

        text.Append("; ").Append(census.Describe());
        var pixelsPerTop = (long)pixelsPerVoxel * pixelsPerVoxel;
        if (census.WhiteTops.Count > 0)
        {
            text.Append("; white (missing-texture) pixels: ").Append(string.Join(", ", census.WhiteTops
                .OrderBy(static pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => string.Create(culture, $"{pair.Key} {pair.Value * pixelsPerTop:N0}"))));
        }

        text.Append(culture, $"; {set.Census.Materials.Count} material(s)");
        text.Append(walls is null
            ? "; thin walls off"
            : string.Create(culture,
                $"; {walls.ThinWalls.Count:N0} thin-wall shape(s), {walls.Outlines.Count:N0} passage outline(s)"));
        if (!set.HasDirectPath)
        {
            text.Append(culture, $"; rendered by reduction ({set.Census.DirectPathReason})");
        }

        return text.ToString();
    }

    /// <summary>
    ///     Draws one level in the game's automap colors and writes its PNG (see the type remarks), or reports why not: its
    ///     .INF is missing or does not parse.
    /// </summary>
    private static RenderedLayer Automap(string path, string label, ArenaLevelPlanes planes, ArenaMapKind kind,
        string infName, ArenaLevelLibrary library, ArenaAutomapPalette palette, int? scale)
    {
        var pixelsPerVoxel = scale ?? AutomapScale;
        if (pixelsPerVoxel < 1)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"--scale for the game's automap is at least 1 pixel a voxel; got {pixelsPerVoxel}."));
        }

        var layerLabel = "automap of " + label;
        ArenaInfFile? inf;
        try
        {
            inf = library.ResolveInf(infName);
        }
        catch (InvalidDataException error)
        {
            return new RenderedLayer(path, layerLabel, 0, 0, 0,
                "not written: " + infName + " does not parse: " + error.Message);
        }

        if (inf is null)
        {
            return new RenderedLayer(path, layerLabel, 0, 0, 0,
                "not written: the install holds no " + infName + ", whose ids name the level's transitions and menu walls");
        }

        var ids = ArenaAutomapIds.FromInf(ArenaInfVoxelTextures.FromInf(inf), ArenaFlatItems.FromInf(inf));
        var plane = ArenaAutomapColors.IndexPlane(planes, kind, ids);
        var pixels = ArenaAutomapRaster.Pixels(plane, planes.Width, planes.Depth, palette, pixelsPerVoxel);
        var width = planes.Width * pixelsPerVoxel;
        var height = planes.Depth * pixelsPerVoxel;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".");
        PngWriter.SaveRgba(pixels, width, height, path);
        var census = ArenaAutomapColors.Census(plane);
        var drawn = census.Keys.Count(static value => value != ArenaAutomapColors.Undrawn);
        return new RenderedLayer(path, layerLabel, width, height, drawn,
            DescribeAutomap(census, kind, infName, palette, pixelsPerVoxel, scale is null));
    }

    /// <summary>
    ///     The report line of a game automap: the scale, the reader, the .INF, where the palette was read and the cells of
    ///     each color, then those left empty.
    /// </summary>
    private static string DescribeAutomap(SortedDictionary<byte, int> census, ArenaMapKind kind, string infName,
        ArenaAutomapPalette palette, int pixelsPerVoxel, bool automatic)
    {
        var culture = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        text.Append(culture, $"{pixelsPerVoxel} px a voxel");
        if (automatic)
        {
            text.Append(" (the game's automap cell)");
        }

        text.Append(kind == ArenaMapKind.Wilderness
            ? "; ACD.EXE's wilderness reader 0000:3161 (no fog)"
            : "; ACD.EXE's interior and city reader 0000:303C, every cell seen at 0x15 (fully explored)");
        text.Append(culture, $"; ids from {infName}; {ArenaAutomapPalette.FileName}'s palette (");
        text.Append(palette.FromArchive ? ArenaLevelLibrary.GlobalArchiveName : "loose").Append(')');
        var colors = census.Where(static pair => pair.Key != ArenaAutomapColors.Undrawn)
            .Select(pair => string.Create(culture, $"0x{pair.Key:X2} {pair.Value:N0}")).ToList();
        text.Append("; ").Append(colors.Count == 0 ? "no cell drawn" : string.Join(", ", colors));
        text.Append(culture, $"; {census.GetValueOrDefault(ArenaAutomapColors.Undrawn):N0} not drawn (transparent)");
        return text.ToString();
    }

    /// <summary>AUTOMAP.IMG's palette from the install, or the reason the game's automap cannot be drawn.</summary>
    private static ArenaAutomapPalette RequireAutomapPalette(ArenaLevelLibrary library)
    {
        return ArenaAutomapPalette.TryRead(library, out var reason) ??
               throw new InvalidOperationException("--colors automap draws the game's own colors, which need " +
                                                   ArenaAutomapPalette.FileName + ": " + reason + ".");
    }

    /// <summary>Runs work with the classic companions over a data root, disposed afterwards.</summary>
    private static T WithCompanions<T>(string dataRoot, Func<ClassicModelCompanions, T> work)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        var companions = ClassicModelCompanions.OpenDataRoots([dataRoot], Bs6SceneMemory.MeshCompanionAllowance);
        try
        {
            return work(companions);
        }
        finally
        {
            companions.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>The one-entry occurrence a scene read names over the given bytes.</summary>
    private static ModelSourceItem Occurrence(string path, byte[] bytes)
    {
        var asset = new ArenaWorldAssetSource(path, bytes);
        return new ModelSourceItem(asset, asset.Entry);
    }

    /// <summary>A .MIF level's three planes with their names.</summary>
    private static IEnumerable<(string Name, ushort[] Voxels)> EnumerateLayers(ArenaMifLevel level)
    {
        yield return ("FLOR", level.Floor);
        yield return ("MAP1", level.Map1);
        yield return ("MAP2", level.Map2);
    }

    /// <summary>Rasterizes one plane in diagnostic hues, writes its PNG and labels it.</summary>
    private static RenderedLayer WriteLayer(string path, string layerName, ushort[] voxels, int width, int depth,
        int scale)
    {
        var (pixels, outWidth, outHeight, distinct) =
            ArenaMapLevel2DSource.RasterizeAutomap(voxels, width, depth, scale);
        PngWriter.SaveRgba(pixels, outWidth, outHeight, path);
        return new RenderedLayer(path, layerName, outWidth, outHeight, distinct);
    }

    /// <summary>
    ///     One rendered image: its path, its label, its size, the distinct voxel ids its plane uses (or, for a top view, the
    ///     distinct materials it paints), and a top view's report line (null for a diagnostic plane).
    /// </summary>
    /// <param name="Path">The image's path.</param>
    /// <param name="Layer">Its label.</param>
    /// <param name="Width">Its width in pixels.</param>
    /// <param name="Height">Its height in pixels.</param>
    /// <param name="DistinctVoxels">The distinct voxel ids, or a top view's distinct materials.</param>
    /// <param name="Report">A top view's report line, or null.</param>
    internal sealed record RenderedLayer(
        string Path,
        string Layer,
        int Width,
        int Height,
        int DistinctVoxels,
        string? Report = null);
}
