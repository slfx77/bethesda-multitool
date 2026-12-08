using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Formats.Dds;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     Bakes the FO3/FNV hair LayerMap (texture-set slot 2, <c>_hl</c>) into the base map as SM3002 and SM3003 layer
///     it: rgb = lerp(Base.rgb, Layer.rgb, Layer.a) and alpha = Base.a (SM3003.pso:249-251, 263; SM3002.pso:155-158,
///     171). The prepared material that both export writers read and the CPU and GPU sprites sample the result; the
///     tint stays a separate, later step. Each bake is kept in memory only, beside the decoded base and layer it came
///     from, so a crowd of NPCs sharing one hair bakes it once while the resolver keeps those two textures; nothing is
///     cached on disk.
/// </summary>
internal static class FalloutHairLayerBaker
{
    // Base, then layer, to the layered base map. Both keys are the resolver's decoded instances, which nothing
    // modifies. An entry lives only while both keys are reachable, so trimming the resolver's cache frees it once
    // no draw or export still holds the base or the layer.
    private static readonly ConditionalWeakTable<DecodedTexture, ConditionalWeakTable<DecodedTexture, DecodedTexture>>
        Baked = new();

    /// <summary>Returns the layered base map, or <paramref name="baseTexture" /> when there is no layer.</summary>
    /// <param name="submesh">Borrowed submesh; only its <see cref="RenderableSubmesh.FalloutHair" /> is read.</param>
    /// <param name="baseTexture">Borrowed decoded base map, or null.</param>
    /// <param name="textureResolver">Resolver that loads the LayerMap; its cache owns the decoded layer.</param>
    /// <returns>
    ///     A shared, read-only texture with a full mip chain when the submesh is FO3/FNV hair with a resolvable
    ///     LayerMap (the same instance for the same decoded base and layer); otherwise the input, which stays
    ///     unmodified in every case.
    /// </returns>
    /// <remarks>Linear in the base texel count; the layer is resampled bilinearly (wrap) to the base size.</remarks>
    internal static DecodedTexture? Bake(
        RenderableSubmesh submesh,
        DecodedTexture? baseTexture,
        NifTextureResolver textureResolver)
    {
        ArgumentNullException.ThrowIfNull(submesh);
        ArgumentNullException.ThrowIfNull(textureResolver);
        if (baseTexture is not { } layeredBase ||
            submesh.FalloutHair is not { LayerTexturePath: { Length: > 0 } layerPath } ||
            !HasRgbaBase(layeredBase) ||
            textureResolver.GetTexture(layerPath) is not { } layer ||
            !HasRgbaBase(layer))
        {
            return baseTexture;
        }

        var byLayer = Baked.GetValue(layeredBase,
            static _ => new ConditionalWeakTable<DecodedTexture, DecodedTexture>());
        return byLayer.GetValue(layer, layerTexture => Layer(layeredBase, layerTexture));
    }

    private static DecodedTexture Layer(DecodedTexture baseTexture, DecodedTexture layer)
    {
        var width = baseTexture.Width;
        var height = baseTexture.Height;
        var source = baseTexture.Pixels;
        var layered = new byte[source.Length];
        for (var y = 0; y < height; y++)
        {
            var v = (y + 0.5f) / height;
            for (var x = 0; x < width; x++)
            {
                var u = (x + 0.5f) / width;
                var (lr, lg, lb, la) = SampleBilinearWrap(layer, u, v);
                var index = (y * width + x) * 4;
                var weight = la / 255f;
                layered[index] = Lerp(source[index], lr, weight);
                layered[index + 1] = Lerp(source[index + 1], lg, weight);
                layered[index + 2] = Lerp(source[index + 2], lb, weight);
                // Coverage stays the base map's alpha (SM3003.pso:263); the layer alpha is only the blend weight.
                layered[index + 3] = source[index + 3];
            }
        }

        return DecodedTexture.FromBaseLevel(layered, width, height);
    }

    private static bool HasRgbaBase(DecodedTexture texture) =>
        texture.Width > 0 && texture.Height > 0 &&
        texture.Pixels.Length >= texture.Width * texture.Height * 4;

    private static byte Lerp(byte from, float to, float weight) =>
        (byte)Math.Clamp(MathF.Round(from + (to - from) * weight), 0f, 255f);

    private static (float R, float G, float B, float A) SampleBilinearWrap(DecodedTexture texture, float u, float v)
    {
        var width = texture.Width;
        var height = texture.Height;
        var pixels = texture.Pixels;
        var fx = u * width - 0.5f;
        var fy = v * height - 0.5f;
        var x0 = (int)MathF.Floor(fx);
        var y0 = (int)MathF.Floor(fy);
        var tx = fx - x0;
        var ty = fy - y0;
        var x1 = Wrap(x0 + 1, width);
        var y1 = Wrap(y0 + 1, height);
        x0 = Wrap(x0, width);
        y0 = Wrap(y0, height);

        float Channel(int channel)
        {
            var top = pixels[(y0 * width + x0) * 4 + channel] * (1f - tx) +
                      pixels[(y0 * width + x1) * 4 + channel] * tx;
            var bottom = pixels[(y1 * width + x0) * 4 + channel] * (1f - tx) +
                         pixels[(y1 * width + x1) * 4 + channel] * tx;
            return top * (1f - ty) + bottom * ty;
        }

        return (Channel(0), Channel(1), Channel(2), Channel(3));
    }

    private static int Wrap(int value, int size)
    {
        var wrapped = value % size;
        return wrapped < 0 ? wrapped + size : wrapped;
    }
}
