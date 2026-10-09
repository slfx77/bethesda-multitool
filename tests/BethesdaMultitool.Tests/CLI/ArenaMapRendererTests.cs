using BethesdaMultitool.CLI.Rendering.Map;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Tests.Core.Worlds.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     <c>classic map export</c>'s Arena renderer (<see cref="ArenaMapRenderer" />) over the world tests' synthetic install
///     (<see cref="ArenaWorldTestData.CreateInstall" />: START.MIF loose, TEST.INF and WALL.IMG in GLOBAL.BSA, PAL.COL
///     beside them): with the install found around the map, the wall is drawn in WALL.IMG's average color and the layer's
///     label says so; without it, the wall keeps its diagnostic hue, as before.
/// </summary>
public sealed class ArenaMapRendererTests : IDisposable
{
    /// <summary>
    ///     WALL.IMG's average through the fixture PAL.COL, worked out by hand: its texel (x, y) is 70 + x + y (70 to 196) and
    ///     palette entry i is (i, 255 - i, i / 2), so the mean is (133, 122, 66.25), rounded half up to (133, 122, 66).
    /// </summary>
    private static readonly (byte R, byte G, byte B) WallAverage = (133, 122, 66);

    private readonly string _output = Directory.CreateTempSubdirectory("bmt-arena-map-export-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            Directory.Delete(_output, true);
        }
        catch (IOException)
        {
            // A leftover temporary directory is harmless; the test result stands.
        }
    }

    /// <summary>
    ///     START.MIF (4 x 3, one MAP1 wall 0x0202 at column 0, row 0) renders its MAP1 layer with the wall at the right end
    ///     of the top row, in WALL.IMG's average, the label counting 1 textured and 11 empty voxels. Control: the same map
    ///     without the install draws the wall in its diagnostic hue under the bare label.
    /// </summary>
    [Fact]
    public void RenderMif_DrawsTextureAveragesWithTheInstall_AndDiagnosticHuesWithout()
    {
        using var install = ArenaWorldTestData.CreateInstall();
        var path = Path.Combine(install.Root, "START.MIF");
        var map = ArenaMifFile.Parse(File.ReadAllBytes(path), "START.MIF");

        IReadOnlyList<ArenaMapRenderer.RenderedLayer> textured;
        using (var library = ArenaMapRenderer.OpenLibrary(path))
        {
            Assert.NotNull(library);
            textured = ArenaMapRenderer.RenderMif(map, Path.Combine(_output, "textured"), 1, library);
        }

        var plain = ArenaMapRenderer.RenderMif(map, Path.Combine(_output, "plain"), 1);

        var wall = Assert.Single(textured);
        Assert.StartsWith("MAP1 (texture averages: 1 textured, 11 empty, 0 unresolved", wall.Layer, StringComparison.Ordinal);
        Assert.Equal(WallAverage, Pixel(wall.Path, 3, 0));
        Assert.Equal((0, 0, 0), ToInts(Pixel(wall.Path, 0, 0)));
        var bare = Assert.Single(plain);
        Assert.Equal("MAP1", bare.Layer);
        Assert.Equal(VoxelLayerRasterizer.ColorFor(0x0202), Pixel(bare.Path, 3, 0));
        Assert.NotEqual(WallAverage, Pixel(bare.Path, 3, 0));
    }

    private static (int R, int G, int B) ToInts((byte R, byte G, byte B) color)
    {
        return (color.R, color.G, color.B);
    }

    private static (byte R, byte G, byte B) Pixel(string png, int x, int y)
    {
        var image = PngImageDecoder.Decode(File.ReadAllBytes(png));
        var offset = (y * image.Width + x) * 4;
        return (image.Pixels[offset], image.Pixels[offset + 1], image.Pixels[offset + 2]);
    }
}
