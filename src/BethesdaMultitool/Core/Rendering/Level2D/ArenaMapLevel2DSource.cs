using BethesdaMultitool.Core.Formats.Arena;

namespace BethesdaMultitool.Core.Rendering.Level2D;

/// <summary>
///     Shows one Arena level as a picture: its three voxel planes, rasterized in memory.
///     <para>
///         An Arena <c>.MIF</c> level and an <c>.RMD</c> wilderness chunk are both plain grids, so
///         this is the original view of them rather than a derived one. A plane the level did not
///         author comes back as null — a caller must render nothing, not an error, because most
///         levels leave <c>MAP2</c> empty.
///     </para>
///     <para>
///         Drawn as the game's automap shows it: north up, EAST RIGHT (see
///         <see cref="RasterizeAutomap(ushort[], int, int, int)" />).
///     </para>
///     <para>
///         This source, the Assets 2D pane's, draws the planes in their diagnostic hues
///         (<see cref="VoxelLayerRasterizer.ColorFor" />): it has no route to the install's .INF and images yet. Explore
///         &gt; Maps and <c>classic map export</c> draw each voxel in its texture's average color instead
///         (<see cref="ArenaMapTextureColors" />), through the overload of <c>RasterizeAutomap</c> that takes a
///         color.
///     </para>
/// </summary>
internal sealed class ArenaMapLevel2DSource : ILevel2DSource
{
    private static readonly Level2DLayer[] LayerOrder =
        [Level2DLayer.Floor, Level2DLayer.Walls, Level2DLayer.Ceiling];

    private readonly int _depth;
    private readonly Dictionary<Level2DLayer, ushort[]> _planes = [];
    private readonly int _scale;
    private readonly int _width;

    private ArenaMapLevel2DSource(string displayName, int width, int depth, int scale)
    {
        DisplayName = displayName;
        _width = width;
        _depth = depth;
        _scale = Math.Max(1, scale);
    }

    /// <inheritdoc />
    public string DisplayName { get; }

    /// <inheritdoc />
    public IReadOnlyList<Level2DLayer> Layers =>
        [.. LayerOrder.Where(layer => _planes.TryGetValue(layer, out var plane) && plane.Length > 0)];

    /// <inheritdoc />
    public Level2DRender? Render(Level2DLayer layer)
    {
        if (!_planes.TryGetValue(layer, out var voxels) || voxels.Length == 0)
        {
            return null;
        }

        var (pixels, width, height, _) = RasterizeAutomap(voxels, _width, _depth, _scale);
        return new Level2DRender(width, height, pixels);
    }

    /// <summary>
    ///     Rasterizes one Arena plane (a MIF level, an RMD chunk, generated planes or a wilderness block grid) the way
    ///     the game's automap shows it: north up and east right.
    /// </summary>
    /// <remarks>
    ///     A plane column (<c>x &gt;&gt; 7</c>) runs EAST TO WEST and a row (<c>z &gt;&gt; 7</c>) north to south, read
    ///     from ACD.EXE v1.07 and checked on v1.06 and v1.04: the automap at 0000:2F6D draws column c at screen x =
    ///     25 + 3(A880 + 59 - c) and row r at screen y = 40 + 3(r - A882)
    ///     (<c>docs/formats/arena-orientation-20261007.md</c>). So image column x shows plane column
    ///     <c>width - 1 - x</c> and image row y shows plane row y. Until 2026-10-08 every Arena map PNG and the
    ///     Explore map pane drew column 0 on the LEFT, the game's mirror image (east on the left).
    /// </remarks>
    /// <param name="voxels">The plane, row-major, <paramref name="width" /> ids per row.</param>
    /// <param name="width">Columns.</param>
    /// <param name="depth">Rows.</param>
    /// <param name="scale">Pixels per voxel edge.</param>
    /// <returns>The RGBA pixels, the image size and the number of distinct ids the plane uses.</returns>
    public static (byte[] Pixels, int Width, int Height, int DistinctVoxels) RasterizeAutomap(
        ushort[] voxels, int width, int depth, int scale)
    {
        ArgumentNullException.ThrowIfNull(voxels);
        return VoxelLayerRasterizer.Rasterize(
            width, depth, scale, (x, z) => ArenaMifLevel.VoxelAt(voxels, width, width - 1 - x, z));
    }

    /// <summary>
    ///     <see cref="RasterizeAutomap(ushort[], int, int, int)" /> with each voxel in the color
    ///     <paramref name="colorOf" /> gives its word: the texture averages of <see cref="ArenaMapTextureColors" />
    ///     (<see cref="ArenaMapTextureColors.For" />), the one color rule Explore &gt; Maps and <c>classic map export</c>
    ///     draw Arena planes with. The placement is the same: image column x shows plane column <c>width - 1 - x</c>.
    /// </summary>
    /// <param name="voxels">The plane, row-major, <paramref name="width" /> ids per row.</param>
    /// <param name="width">Columns.</param>
    /// <param name="depth">Rows.</param>
    /// <param name="scale">Pixels per voxel edge.</param>
    /// <param name="colorOf">The color of a voxel word, asked once per voxel.</param>
    /// <returns>The RGBA pixels, the image size and the number of distinct ids the plane uses.</returns>
    public static (byte[] Pixels, int Width, int Height, int DistinctVoxels) RasterizeAutomap(
        ushort[] voxels, int width, int depth, int scale, Func<ushort, (byte R, byte G, byte B)> colorOf)
    {
        ArgumentNullException.ThrowIfNull(voxels);
        ArgumentNullException.ThrowIfNull(colorOf);
        var distinct = new HashSet<ushort>();
        var (pixels, outWidth, outHeight) = VoxelLayerRasterizer.RasterizeColored(width, depth, scale, (x, z) =>
        {
            var voxel = ArenaMifLevel.VoxelAt(voxels, width, width - 1 - x, z);
            distinct.Add(voxel);
            return colorOf(voxel);
        });

        return (pixels, outWidth, outHeight, distinct.Count);
    }

    /// <summary>Wraps one level of a <c>.MIF</c>.</summary>
    public static ArenaMapLevel2DSource ForMifLevel(ArenaMifFile map, int levelIndex, int scale = 1)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentOutOfRangeException.ThrowIfNegative(levelIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(levelIndex, map.Levels.Count);

        var level = map.Levels[levelIndex];
        var name = Path.GetFileNameWithoutExtension(map.Name);
        var source = new ArenaMapLevel2DSource(
            map.Levels.Count == 1 ? name : $"{name} L{levelIndex:D2}", map.Width, map.Depth, scale);
        source.Add(Level2DLayer.Floor, level.Floor);
        source.Add(Level2DLayer.Walls, level.Map1);
        source.Add(Level2DLayer.Ceiling, level.Map2);
        return source;
    }

    /// <summary>Wraps an <c>.RMD</c> wilderness chunk, whose grid size is fixed by the format.</summary>
    public static ArenaMapLevel2DSource ForRmd(ArenaRmdFile chunk, string name, int scale = 1)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        ArgumentNullException.ThrowIfNull(name);

        var source = new ArenaMapLevel2DSource(
            Path.GetFileNameWithoutExtension(name), ArenaRmdFile.Width, ArenaRmdFile.Depth, scale);
        source.Add(Level2DLayer.Floor, chunk.Floor);
        source.Add(Level2DLayer.Walls, chunk.Map1);
        source.Add(Level2DLayer.Ceiling, chunk.Map2);
        return source;
    }

    /// <summary>
    ///     Wraps planes in the row-major layout a parsed level uses (<see cref="ArenaLevelPlanes" />):
    ///     the adapter a generated city or wilderness window
    ///     (<c>Generation.ArenaGeneratedLevel.Planes</c>) reaches this view through, the same planes
    ///     <see cref="ArenaSceneAssembler" /> builds its mesh from.
    /// </summary>
    public static ArenaMapLevel2DSource ForPlanes(ArenaLevelPlanes planes, string name, int scale = 1)
    {
        ArgumentNullException.ThrowIfNull(planes);
        ArgumentNullException.ThrowIfNull(name);

        var source = new ArenaMapLevel2DSource(name, planes.Width, planes.Depth, scale);
        source.Add(Level2DLayer.Floor, planes.Floor);
        source.Add(Level2DLayer.Walls, planes.Map1);
        source.Add(Level2DLayer.Ceiling, planes.Map2);
        return source;
    }

    private void Add(Level2DLayer layer, ushort[] voxels)
    {
        _planes[layer] = voxels;
    }
}
