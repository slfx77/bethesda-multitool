using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Rendering.Level2D;

namespace BethesdaMultitool.CLI.Rendering.Map;

/// <summary>
///     Renders Arena voxel maps (<c>.MIF</c> levels and <c>.RMD</c> wilderness chunks) to PNGs, one image per layer, one
///     pixel per voxel.
///     <para>
///         Colors: with the install the map sits in (<see cref="OpenLibrary" />), each voxel is drawn in the average color of
///         the texture it draws with in the 3D view, its level's .INF resolving the slots as the scene readers resolve them
///         (<see cref="ArenaMapTextureColors" />, owner decision 2026-10-09); each layer's label states how its voxels were
///         colored. A voxel whose texture does not resolve keeps its diagnostic hue
///         (<see cref="VoxelLayerRasterizer.ColorFor" />), and without an install every voxel does, as before. The
///         wilderness block grid (<see cref="RenderGrid" />) holds block numbers, not voxels, and stays in diagnostic hues.
///     </para>
///     <para>
///         Each image is the game's automap orientation, north up and east right, through the rasterizer the Explore map
///         pane draws with (<see cref="ArenaMapLevel2DSource.RasterizeAutomap(ushort[], int, int, int)" /> and its colored
///         overload).
///     </para>
/// </summary>
internal static class ArenaMapRenderer
{
    /// <summary>
    ///     Opens the Arena install a map file sits in, or the one around the GLOBAL.BSA an entry was read from: the nearest
    ///     directory at or above it that holds GLOBAL.BSA or PAL.COL (<see cref="ArenaLevelLibrary.FindDataRoot" />).
    /// </summary>
    /// <param name="inputPath">The map file, or the archive the map was read from.</param>
    /// <returns>The library, which the caller disposes, or null when no install is found.</returns>
    public static ArenaLevelLibrary? OpenLibrary(string inputPath)
    {
        ArgumentNullException.ThrowIfNull(inputPath);
        var root = ArenaLevelLibrary.FindDataRoot(inputPath);
        return root is null ? null : ArenaLevelLibrary.Open(root);
    }

    /// <summary>
    ///     The colors of one level: the .INF it resolves its textures through (<see cref="ArenaLevelLibrary.InfFileName" />:
    ///     <paramref name="overrideInf" />, else its own INFO name, else the world's default), read through the library, and
    ///     the images read through it too. An .INF that is missing or does not parse leaves every voxel in its diagnostic hue.
    /// </summary>
    /// <param name="library">The install's library, or null.</param>
    /// <param name="infoName">The level's INFO name, or null.</param>
    /// <param name="kind">The level's world kind.</param>
    /// <param name="overrideInf">An .INF the caller names instead (a generated location's), or null.</param>
    /// <returns>The colors, or null without a library (diagnostic hues).</returns>
    public static ArenaMapTextureColors? ColorsFor(ArenaLevelLibrary? library, string? infoName, ArenaMapKind kind,
        string? overrideInf = null)
    {
        if (library is null)
        {
            return null;
        }

        ArenaInfVoxelTextures? textures;
        try
        {
            textures = library.ResolveTextures(infoName, kind, overrideInf, out _);
        }
        catch (InvalidDataException)
        {
            textures = null;
        }

        return new ArenaMapTextureColors(textures, new ArenaLibraryMapTextures(library));
    }

    /// <summary>Renders every layer of every level in a .MIF.</summary>
    /// <param name="map">The map.</param>
    /// <param name="outputDir">The directory the PNGs are written to.</param>
    /// <param name="scale">Pixels per voxel edge.</param>
    /// <param name="library">The install's library, for texture averages; null draws diagnostic hues.</param>
    /// <returns>The layers written.</returns>
    public static IReadOnlyList<RenderedLayer> RenderMif(ArenaMifFile map, string outputDir, int scale,
        ArenaLevelLibrary? library = null)
    {
        ArgumentNullException.ThrowIfNull(map);

        Directory.CreateDirectory(outputDir);
        var baseName = Path.GetFileNameWithoutExtension(map.Name);
        var written = new List<RenderedLayer>();

        for (var levelIndex = 0; levelIndex < map.Levels.Count; levelIndex++)
        {
            var level = map.Levels[levelIndex];
            var colors = ColorsFor(library, level.InfoFile, ArenaLevelLibrary.KindOf(level));
            foreach (var (layerName, plane, voxels) in EnumerateLayers(level))
            {
                if (voxels.Length == 0)
                {
                    continue;
                }

                var fileName = map.Levels.Count == 1
                    ? $"{baseName}_{layerName}.png"
                    : $"{baseName}_L{levelIndex:D2}_{layerName}.png";
                written.Add(WriteLayer(
                    Path.Combine(outputDir, fileName), layerName, voxels, map.Width, map.Depth, scale,
                    Textured(colors, plane)));
            }
        }

        return written;
    }

    /// <summary>Renders the three layers of a .RMD wilderness chunk, textured through the wilderness default .INF.</summary>
    /// <param name="chunk">The chunk.</param>
    /// <param name="name">Its file name, which names the PNGs.</param>
    /// <param name="outputDir">The directory the PNGs are written to.</param>
    /// <param name="scale">Pixels per voxel edge.</param>
    /// <param name="library">The install's library, for texture averages; null draws diagnostic hues.</param>
    /// <returns>The layers written.</returns>
    public static IReadOnlyList<RenderedLayer> RenderRmd(ArenaRmdFile chunk, string name, string outputDir, int scale,
        ArenaLevelLibrary? library = null)
    {
        ArgumentNullException.ThrowIfNull(chunk);

        Directory.CreateDirectory(outputDir);
        var baseName = Path.GetFileNameWithoutExtension(name);
        var colors = ColorsFor(library, null, ArenaMapKind.Wilderness);
        var layers = new (string Name, ArenaMapPlane Plane, ushort[] Voxels)[]
        {
            ("FLOR", ArenaMapPlane.Floor, chunk.Floor),
            ("MAP1", ArenaMapPlane.Map1, chunk.Map1),
            ("MAP2", ArenaMapPlane.Map2, chunk.Map2)
        };

        return
        [
            .. layers.Select(l => WriteLayer(
                Path.Combine(outputDir, $"{baseName}_{l.Name}.png"),
                l.Name,
                l.Voxels,
                ArenaRmdFile.Width,
                ArenaRmdFile.Depth,
                scale,
                Textured(colors, l.Plane)))
        ];
    }

    /// <summary>
    ///     Renders the three layers of planes in the parsed-level layout, a generated city or
    ///     wilderness window among them (<c>ArenaGeneratedLevel.Planes</c>).
    /// </summary>
    /// <param name="planes">The planes.</param>
    /// <param name="baseName">The stem the PNGs are named by.</param>
    /// <param name="outputDir">The directory the PNGs are written to.</param>
    /// <param name="scale">Pixels per voxel edge.</param>
    /// <param name="colors">The level's colors (<see cref="ColorsFor" />), or null for diagnostic hues.</param>
    /// <returns>The layers written.</returns>
    public static IReadOnlyList<RenderedLayer> RenderPlanes(ArenaLevelPlanes planes, string baseName, string outputDir,
        int scale, ArenaMapTextureColors? colors = null)
    {
        ArgumentNullException.ThrowIfNull(planes);
        ArgumentNullException.ThrowIfNull(baseName);

        Directory.CreateDirectory(outputDir);
        var layers = new (string Name, ArenaMapPlane Plane, ushort[] Voxels)[]
        {
            ("FLOR", ArenaMapPlane.Floor, planes.Floor),
            ("MAP1", ArenaMapPlane.Map1, planes.Map1),
            ("MAP2", ArenaMapPlane.Map2, planes.Map2)
        };

        return
        [
            .. layers.Where(l => l.Voxels.Length > 0).Select(l => WriteLayer(
                Path.Combine(outputDir, $"{baseName}_{l.Name}.png"),
                l.Name,
                l.Voxels,
                planes.Width,
                planes.Depth,
                scale,
                Textured(colors, l.Plane)))
        ];
    }

    /// <summary>Renders one grid of ids (a wilderness block grid, say) as a single image, in diagnostic hues.</summary>
    public static RenderedLayer RenderGrid(ushort[] cells, int width, int depth, string name, string layerName,
        string outputDir, int scale)
    {
        ArgumentNullException.ThrowIfNull(cells);
        Directory.CreateDirectory(outputDir);
        return WriteLayer(Path.Combine(outputDir, $"{name}_{layerName}.png"), layerName, cells, width, depth, scale, null);
    }

    /// <summary>A .MIF level's three planes with their names and kinds.</summary>
    private static IEnumerable<(string Name, ArenaMapPlane Plane, ushort[] Voxels)> EnumerateLayers(ArenaMifLevel level)
    {
        yield return ("FLOR", ArenaMapPlane.Floor, level.Floor);
        yield return ("MAP1", ArenaMapPlane.Map1, level.Map1);
        yield return ("MAP2", ArenaMapPlane.Map2, level.Map2);
    }

    /// <summary>A layer's colors and plane, or null when the layer draws diagnostic hues.</summary>
    private static (ArenaMapTextureColors Colors, ArenaMapPlane Plane)? Textured(ArenaMapTextureColors? colors,
        ArenaMapPlane plane)
    {
        return colors is null ? null : (colors, plane);
    }

    /// <summary>Rasterizes one plane (textured or in diagnostic hues), writes its PNG and labels it.</summary>
    private static RenderedLayer WriteLayer(
        string path,
        string layerName,
        ushort[] voxels,
        int width,
        int depth,
        int scale,
        (ArenaMapTextureColors Colors, ArenaMapPlane Plane)? textured)
    {
        var (pixels, outWidth, outHeight, distinct) = textured is { } layer
            ? ArenaMapLevel2DSource.RasterizeAutomap(voxels, width, depth, scale, layer.Colors.For(layer.Plane))
            : ArenaMapLevel2DSource.RasterizeAutomap(voxels, width, depth, scale);

        PngWriter.SaveRgba(pixels, outWidth, outHeight, path);
        var label = textured is { } colored
            ? layerName + " (" + colored.Colors.CensusOf(colored.Plane).Describe() + ")"
            : layerName;
        return new RenderedLayer(path, label, outWidth, outHeight, distinct);
    }

    /// <summary>One rendered layer image.</summary>
    internal sealed record RenderedLayer(string Path, string Layer, int Width, int Height, int DistinctVoxels);
}
