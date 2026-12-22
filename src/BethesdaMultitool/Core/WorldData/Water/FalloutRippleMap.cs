using System.Numerics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Water;

namespace BethesdaMultitool.Core.WorldData.Water;

/// <summary>
///     The ripple normals of a Fallout 3 or New Vegas water, for the 2D map: water_noise.comp.hlsl's three steps on the
///     CPU (ISNOISESCROLLANDBLEND, ISNOISENORMALMAP and the mip chain), over the WATR's noise texture, layers and noise
///     scale, at clock 0 as the Rendered models overlay pins its water. Every step stores bytes, as the 3D water's
///     R8G8B8A8_UNORM targets do: the rounding of the height is part of the slopes. The water shader's one sample is
///     <see cref="PerturbationAt" />, over world X and Y divided by the WATR's fUVScale.
/// </summary>
internal sealed class FalloutRippleMap
{
    /// <summary>Texels a side of the finest level (kNoiseDimension).</summary>
    internal const int Size = 256;

    private readonly Vector3[][] _levels;
    private readonly float _uvScale;

    private FalloutRippleMap(Vector3[][] levels, float uvScale)
    {
        _levels = levels;
        _uvScale = uvScale;
    }

    /// <summary>The map of <paramref name="surface" />; null without a noise texture or a usable fUVScale.</summary>
    internal static FalloutRippleMap? TryCreate(DecodedTexture? noise, WaterSurfaceParams surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        if (noise is null || noise.Width <= 0 || noise.Height <= 0 ||
            !float.IsFinite(surface.NormalsUvScale) || surface.NormalsUvScale <= 0f)
        {
            return null;
        }

        var levels = new List<Vector3[]> { Normals(Heights(noise, surface), surface.NoiseScale) };
        for (var size = Size / 2; size >= 1; size /= 2)
        {
            levels.Add(Downsample(levels[^1], size));
        }

        return new FalloutRippleMap([.. levels], surface.NormalsUvScale);
    }

    /// <summary>The level of detail of samples <paramref name="unitsPerSample" /> world units apart.</summary>
    internal float LevelFor(float unitsPerSample)
    {
        var texels = unitsPerSample / _uvScale * Size;
        return Math.Clamp(MathF.Log2(MathF.Max(texels, 1f)), 0f, _levels.Length - 1);
    }

    /// <summary>
    ///     The stored normal, -1 to 1 per axis, at a world point: what the water shader adds to +Z after scaling it by
    ///     the depth feather. Wrapped, linear between texels and between the two nearest levels.
    /// </summary>
    internal Vector3 PerturbationAt(float worldX, float worldY, float level)
    {
        var fine = Math.Clamp((int)level, 0, _levels.Length - 1);
        var coarse = Math.Min(fine + 1, _levels.Length - 1);
        var u = worldX / _uvScale;
        var v = worldY / _uvScale;
        return Vector3.Lerp(Bilinear(_levels[fine], Size >> fine, u, v),
            Bilinear(_levels[coarse], Size >> coarse, u, v), Math.Clamp(level - fine, 0f, 1f));
    }

    // mainScrollBlend: layer 0 samples B, layer 1 G, layer 2 R, each at its own whole-number repeat.
    private static float[] Heights(DecodedTexture noise, WaterSurfaceParams surface)
    {
        var heights = new float[Size * Size];
        WaterNoiseLayer[] layers = [surface.Layer1, surface.Layer2, surface.Layer3];
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var sum = 0f;
                for (var i = 0; i < layers.Length; i++)
                {
                    var repeat = FalloutRepeat(layers[i]);
                    var value = Channel(noise, 2 - i, (x + 0.5f) / Size * repeat, (y + 0.5f) / Size * repeat);
                    sum += (value * 2f - 1f) * layers[i].AmpScale;
                }

                heights[y * Size + x] = Stored(sum * 0.5f + 0.5f);
            }
        }

        return heights;
    }

    private static float FalloutRepeat(WaterNoiseLayer layer) => FnvWaterNoiseAnimation.TextureScale(layer.UvScale);

    // mainNormal: the 3 x 3 Sobel pair with the engine's signs, n being the texel at V + 1/256.
    private static Vector3[] Normals(float[] heights, float noiseScale)
    {
        var normals = new Vector3[Size * Size];
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                float At(int dx, int dy) => heights[((y + dy) & (Size - 1)) * Size + ((x + dx) & (Size - 1))];
                var west = 2f * At(-1, 0) + At(-1, 1) + At(-1, -1);
                var east = 2f * At(1, 0) + At(1, 1) + At(1, -1);
                var north = 2f * At(0, 1) + At(-1, 1) + At(1, 1);
                var south = 2f * At(0, -1) + At(-1, -1) + At(1, -1);
                normals[y * Size + x] = StoredNormal(Vector3.Normalize(
                    new Vector3((west - east) * noiseScale, (north - south) * noiseScale, 1f)));
            }
        }

        return normals;
    }

    // mainDownsample: the 2 x 2 mean of the decoded normals, normalised again.
    private static Vector3[] Downsample(Vector3[] finer, int size)
    {
        var level = new Vector3[size * size];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var row = y * 2 * size * 2;
                var next = row + size * 2;
                level[y * size + x] = StoredNormal(Vector3.Normalize(
                    finer[row + x * 2] + finer[row + x * 2 + 1] + finer[next + x * 2] + finer[next + x * 2 + 1]));
            }
        }

        return level;
    }

    private static float Channel(DecodedTexture texture, int channel, float u, float v)
    {
        var (x0, x1, fx) = Texels(u, texture.Width);
        var (y0, y1, fy) = Texels(v, texture.Height);
        var pixels = texture.Pixels;
        float At(int x, int y) => pixels[(y * texture.Width + x) * 4 + channel] / 255f;
        var top = At(x0, y0) + (At(x1, y0) - At(x0, y0)) * fx;
        var bottom = At(x0, y1) + (At(x1, y1) - At(x0, y1)) * fx;
        return top + (bottom - top) * fy;
    }

    private static Vector3 Bilinear(Vector3[] level, int size, float u, float v)
    {
        var (x0, x1, fx) = Texels(u, size);
        var (y0, y1, fy) = Texels(v, size);
        return Vector3.Lerp(Vector3.Lerp(level[y0 * size + x0], level[y0 * size + x1], fx),
            Vector3.Lerp(level[y1 * size + x0], level[y1 * size + x1], fx), fy);
    }

    // The two texels around a wrapped coordinate, texel centres at half.
    private static (int First, int Second, float Fraction) Texels(float coordinate, int size)
    {
        var position = (coordinate - MathF.Floor(coordinate)) * size - 0.5f;
        var floor = MathF.Floor(position);
        var first = ((int)floor % size + size) % size;
        return (first, (first + 1) % size, position - floor);
    }

    private static float Stored(float value) => MathF.Round(Math.Clamp(value, 0f, 1f) * 255f) / 255f;

    private static Vector3 StoredNormal(Vector3 n) => new(Stored(n.X * 0.5f + 0.5f) * 2f - 1f,
        Stored(n.Y * 0.5f + 0.5f) * 2f - 1f, Stored(n.Z * 0.5f + 0.5f) * 2f - 1f);
}
