using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The Arena top view over synthetic levels (<see cref="ArenaSceneTestData" />): each level is read by the real scene
///     reader with decoded textures (<see cref="ModelReadPurpose.Preview" />, the document the 3D view draws) and built
///     through <see cref="ArenaTopView" />, so the pixels a test pins are the assembler's own UVs, images and heights.
/// </summary>
internal static class ArenaTopViewTestData
{
    /// <summary>The document identity every synthetic level is built under.</summary>
    public const string DocumentId = "arena-top-view-test";

    /// <summary>A .MIF level's .INF for a city (no INFO chunk): the default city .INF.</summary>
    public const string CityInfName = ArenaLevelLibrary.DefaultCityInf;

    /// <summary>A chunk's .INF: the default wilderness .INF.</summary>
    public const string WildernessInfName = ArenaLevelLibrary.DefaultWildernessInf;

    /// <summary>Reads a one-level .MIF and builds its top view.</summary>
    /// <param name="map">The map's bytes.</param>
    /// <param name="companions">The .INF, images, PAL.COL and surface files beside it.</param>
    /// <param name="options">Options other than Arena's own (a near miss), or null.</param>
    /// <returns>The level.</returns>
    public static async Task<BuiltLevel> BuildMifAsync(byte[] map, IReadOnlyDictionary<string, byte[]> companions,
        TopDownBuildOptions? options = null)
    {
        var document = ArenaSceneTestData.Read(map, companions: companions, purpose: ModelReadPurpose.Preview)
            .Document;
        var level = ArenaMifFile.Parse(map, ArenaSceneTestData.MapName).Levels[0];
        var planes = ArenaLevelPlanes.FromMifLevel(level);
        return new BuiltLevel(document, planes, ArenaLevelLibrary.KindOf(level),
            await BuildAsync(document, planes, options));
    }

    /// <summary>Reads a .RMD chunk and builds its top view (a wilderness level).</summary>
    /// <param name="chunk">The chunk's bytes.</param>
    /// <param name="name">The chunk's file name.</param>
    /// <param name="companions">The .INF, images and PAL.COL beside it.</param>
    /// <param name="options">Options other than Arena's own (a near miss), or null.</param>
    /// <returns>The level.</returns>
    public static async Task<BuiltLevel> BuildRmdAsync(byte[] chunk, string name,
        IReadOnlyDictionary<string, byte[]> companions, TopDownBuildOptions? options = null)
    {
        var document = ArenaSceneTestData.Read(chunk, name, companions, ModelReadPurpose.Preview).Document;
        var planes = ArenaLevelPlanes.FromRmd(ArenaRmdFile.Parse(chunk, name));
        return new BuiltLevel(document, planes, ArenaMapKind.Wilderness, await BuildAsync(document, planes, options));
    }

    /// <summary>
    ///     A level's top view: Arena's own (<see cref="ArenaTopView.BuildAsync" />), or the same scene through other
    ///     options.
    /// </summary>
    /// <param name="document">The level's Preview document.</param>
    /// <param name="planes">Its planes.</param>
    /// <param name="options">Other options, or null for Arena's.</param>
    /// <returns>The surface set.</returns>
    public static Task<TopDownSurfaceSet> BuildAsync(ModelDocument document, ArenaLevelPlanes planes,
        TopDownBuildOptions? options = null)
    {
        var token = TestContext.Current.CancellationToken;
        return options is null
            ? ArenaTopView.BuildAsync(document, DocumentId, planes.Width, planes.Depth, token)
            : WorldTopDown.BuildAsync(ArenaTopView.Scene(DocumentId, planes.Width, planes.Depth),
                (_, _) => ValueTask.FromResult<ModelDocument?>(document), options, token);
    }

    /// <summary>A whole level rendered at a scale, premultiplied RGBA (every Arena top is opaque, so straight too).</summary>
    /// <param name="set">The level's top view.</param>
    /// <param name="pixelsPerVoxel">The scale, a power of two from 1 to 128.</param>
    /// <returns>The pixels, <c>W x scale</c> wide.</returns>
    public static byte[] Render(TopDownSurfaceSet set, int pixelsPerVoxel)
    {
        var level = ArenaTopView.LevelOf(pixelsPerVoxel);
        return TopDownRasterizer.Render(set, level, 0, 0, set.Ladder.PixelWidth(level), set.Ladder.PixelHeight(level),
            TestContext.Current.CancellationToken);
    }

    /// <summary>One voxel's block at 64 pixels a voxel: its 4,096 pixels, row-major, from its north-west corner.</summary>
    /// <param name="set">The level's top view.</param>
    /// <param name="column">The voxel column (0 is the east edge).</param>
    /// <param name="row">The voxel row (0 is the north edge).</param>
    /// <returns>The pixels, 64 x 64.</returns>
    public static byte[] Block64(TopDownSurfaceSet set, int column, int row)
    {
        var level = ArenaTopView.LevelOf(64);
        var width = (int)Math.Round(set.Ladder.Width / ArenaWorldFrame.UnitsPerVoxel);
        return TopDownRasterizer.Render(set, level, 64 * (width - 1 - column), 64 * row, 64, 64,
            TestContext.Current.CancellationToken);
    }

    /// <summary>One pixel's channel of a render.</summary>
    /// <param name="pixels">The render.</param>
    /// <param name="width">Its width.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <param name="channel">0 red, 1 green, 2 blue, 3 alpha.</param>
    /// <returns>The byte.</returns>
    public static byte Channel(byte[] pixels, int width, int x, int y, int channel = 0)
    {
        return pixels[(y * width + x) * 4 + channel];
    }

    /// <summary>
    ///     A surface file of five 320 x 100 frames (WATERANI.RCI, LAVAANI.RCI): texel i of the file is 1 + i mod 251, so no
    ///     texel is 0 and every row of frame 0 differs.
    /// </summary>
    /// <returns>The file.</returns>
    public static byte[] Rci()
    {
        var bytes = new byte[5 * 320 * 100];
        for (var i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(1 + i % 251);
        }

        return bytes;
    }

    /// <summary>The value of <see cref="Rci" />'s frame 0 at (x, y).</summary>
    /// <param name="x">The frame column, 0 to 319.</param>
    /// <param name="y">The frame row, 0 to 99.</param>
    /// <returns>The value.</returns>
    public static byte RciTexel(int x, int y)
    {
        return (byte)(1 + (y * 320 + x) % 251);
    }

    /// <summary>The mirrored-repeat index: m = t mod 2N, then m when m &lt; N, else 2N - 1 - m.</summary>
    /// <param name="t">The whole texel coordinate.</param>
    /// <param name="size">N, the image's size along the axis.</param>
    /// <returns>The texel.</returns>
    public static int Mirrored(int t, int size)
    {
        var period = 2 * size;
        var m = ((t % period) + period) % period;
        return m < size ? m : period - 1 - m;
    }

    /// <summary>A level as the tests build it: its Preview document, planes, kind and top view.</summary>
    /// <param name="Document">The Preview document.</param>
    /// <param name="Planes">The planes.</param>
    /// <param name="Kind">The world kind.</param>
    /// <param name="Set">The top view.</param>
    internal sealed record BuiltLevel(ModelDocument Document, ArenaLevelPlanes Planes, ArenaMapKind Kind,
        TopDownSurfaceSet Set)
    {
        /// <summary>The level's census (<see cref="ArenaTopView.Classify" />).</summary>
        public ArenaTopViewCensus Census => ArenaTopView.Classify(Set, Planes, Kind);

        /// <summary>The topmost surface at a voxel's center.</summary>
        /// <param name="column">The voxel column.</param>
        /// <param name="row">The voxel row.</param>
        /// <returns>The hit, or null for the background.</returns>
        public TopDownHit? TopAt(int column, int row)
        {
            return Set.TopAt(ArenaWorldFrame.VoxelCenter(Planes.Width, column, row));
        }
    }
}
