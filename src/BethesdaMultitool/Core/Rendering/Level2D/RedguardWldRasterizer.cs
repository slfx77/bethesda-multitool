using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Rendering.Level2D;

/// <summary>One rasterized Redguard WLD layer: RGBA pixels, their size and how many distinct layer values it drew.</summary>
/// <param name="Pixels">Row-major RGBA, four bytes a pixel, row 0 at the top.</param>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
/// <param name="DistinctValues">The distinct layer values the image draws.</param>
internal readonly record struct RedguardWldRaster(byte[] Pixels, int Width, int Height, int DistinctValues);

/// <summary>
///     Draws a Redguard <c>maps\*.WLD</c> terrain's layers as images, one cell per <c>scale</c>-square block,
///     pixel column x showing cell column x and pixel row y showing cell row y (row 0 is the WLD's first row, the high-z
///     edge: <see cref="RedguardWldFile.TryMapWorldToCell" />). <c>classic map export</c> (<c>RedguardMapRenderer</c>) writes
///     these pixels to PNG and the world viewer's Redguard map (<c>RedguardWorldMapBuilder</c>) places them over the
///     terrain, so the exported file and the viewer draw one set of pixels.
/// </summary>
/// <remarks>
///     <para>
///         <b>Height</b>: the 7-bit height index doubled to grey, 128 levels, monotonic in world height (world Y is minus
///         the height table's entry). <b>Surface index</b> and <b>scatter</b>: a stable diagnostic hue per value through
///         <see cref="VoxelLayerRasterizer.ColorFor" />, 0 black. <b>Textured surface</b>: each cell's record of the tile's
///         texture set (TEXTURE.302 on retail), frame 0, through a palette, turned by the cell's quarter turn as the
///         surface sampler turns it (<see cref="RedguardWldFile.RotateTexel" />); a record the file does not hold, or an
///         empty frame, draws opaque red. The composite samples all 64 texels of a record, where RG.EXE's polygon renderer
///         shows texels 1 to 63 (<c>RedguardTerrainMeshBuilder</c>).
///     </para>
///     <para>
///         The colors are diagnostic except the textured surface's, which are the game's texels; none of these is the
///         shaded image the game shows.
///     </para>
/// </remarks>
internal static class RedguardWldRasterizer
{
    /// <summary>The height layer as grey: index x 2.</summary>
    /// <param name="wld">The terrain.</param>
    /// <param name="scale">Pixels per cell edge; values below 1 draw one pixel per cell.</param>
    /// <returns>The image and the distinct height indices it drew.</returns>
    public static RedguardWldRaster Height(RedguardWldFile wld, int scale)
    {
        ArgumentNullException.ThrowIfNull(wld);
        var distinct = new HashSet<int>();
        var (pixels, width, height) = VoxelLayerRasterizer.RasterizeColored(
            RedguardWldFile.MapSize, RedguardWldFile.MapSize, scale,
            (x, z) =>
            {
                var index = wld.HeightIndexAt(x, z);
                distinct.Add(index);
                var v = (byte)(index * 2);
                return (v, v, v);
            });
        return new RedguardWldRaster(pixels, width, height, distinct.Count);
    }

    /// <summary>The surface layer's texture record indices in diagnostic hues.</summary>
    /// <param name="wld">The terrain.</param>
    /// <param name="scale">Pixels per cell edge; values below 1 draw one pixel per cell.</param>
    /// <returns>The image and the distinct record indices it drew.</returns>
    public static RedguardWldRaster SurfaceIndex(RedguardWldFile wld, int scale)
    {
        ArgumentNullException.ThrowIfNull(wld);
        var distinct = new HashSet<int>();
        var (pixels, width, height) = VoxelLayerRasterizer.RasterizeColored(
            RedguardWldFile.MapSize, RedguardWldFile.MapSize, scale,
            (x, z) =>
            {
                var index = wld.SurfaceTextureAt(x, z);
                distinct.Add(index);
                return VoxelLayerRasterizer.ColorFor((ushort)index);
            });
        return new RedguardWldRaster(pixels, width, height, distinct.Count);
    }

    /// <summary>The surface layer composited from its texture records through a palette (see the type remarks).</summary>
    /// <param name="wld">The terrain.</param>
    /// <param name="textures">The tile's texture set.</param>
    /// <param name="palette">The palette the world draws through.</param>
    /// <param name="scale">Pixels per cell edge; values below 1 draw one pixel per cell.</param>
    /// <returns>The image and the distinct record indices it drew.</returns>
    public static RedguardWldRaster SurfaceTextured(RedguardWldFile wld, DaggerfallTextureFile textures,
        Palette palette, int scale)
    {
        ArgumentNullException.ThrowIfNull(wld);
        ArgumentNullException.ThrowIfNull(textures);
        ArgumentNullException.ThrowIfNull(palette);
        scale = Math.Max(1, scale);
        var size = RedguardWldFile.MapSize * scale;
        var pixels = new byte[size * size * 4];
        var rgba = palette.Rgba.ToArray();
        var distinct = new HashSet<int>();
        var records = textures.Records;

        for (var cz = 0; cz < RedguardWldFile.MapSize; cz++)
        {
            for (var cx = 0; cx < RedguardWldFile.MapSize; cx++)
            {
                var index = wld.SurfaceTextureAt(cx, cz);
                var rotation = wld.SurfaceRotationAt(cx, cz);
                distinct.Add(index);
                var frame = index < records.Count && records[index].Frames.Count > 0 ? records[index].Frames[0] : null;

                for (var py = 0; py < scale; py++)
                {
                    var row = (cz * scale + py) * size;
                    for (var px = 0; px < scale; px++)
                    {
                        var dst = (row + cx * scale + px) * 4;
                        if (frame is null || frame.Width == 0 || frame.Height == 0)
                        {
                            pixels[dst] = 255;
                            pixels[dst + 3] = 255;
                            continue;
                        }

                        var u = px * frame.Width / scale;
                        var v = py * frame.Height / scale;
                        var (ru, rv) = RedguardWldFile.RotateTexel(u, v, rotation, frame.Width);
                        var colour = frame.Indices[rv * frame.Width + ru] * 4;
                        pixels[dst] = rgba[colour];
                        pixels[dst + 1] = rgba[colour + 1];
                        pixels[dst + 2] = rgba[colour + 2];
                        pixels[dst + 3] = 255;
                    }
                }
            }
        }

        return new RedguardWldRaster(pixels, size, size, distinct.Count);
    }

    /// <summary>The scatter layer's flat kinds (bits 2-7 of layer 1) in diagnostic hues.</summary>
    /// <param name="wld">The terrain.</param>
    /// <param name="scale">Pixels per cell edge; values below 1 draw one pixel per cell.</param>
    /// <returns>The image and the distinct kinds it drew.</returns>
    public static RedguardWldRaster Scatter(RedguardWldFile wld, int scale)
    {
        ArgumentNullException.ThrowIfNull(wld);
        var distinct = new HashSet<int>();
        var (pixels, width, height) = VoxelLayerRasterizer.RasterizeColored(
            RedguardWldFile.MapSize, RedguardWldFile.MapSize, scale,
            (x, z) =>
            {
                var kind = wld.ScatterKindAt(x, z);
                distinct.Add(kind);
                return VoxelLayerRasterizer.ColorFor((ushort)kind);
            });
        return new RedguardWldRaster(pixels, width, height, distinct.Count);
    }

    /// <summary>Whether the scatter layer holds any byte at all (never on retail); only then is it worth drawing.</summary>
    /// <param name="wld">The terrain.</param>
    /// <returns>True when a byte of layer 1 is not zero.</returns>
    public static bool HasScatter(RedguardWldFile wld)
    {
        ArgumentNullException.ThrowIfNull(wld);
        return wld.ScatterLayer.Indices.Any(static b => b != 0);
    }
}
