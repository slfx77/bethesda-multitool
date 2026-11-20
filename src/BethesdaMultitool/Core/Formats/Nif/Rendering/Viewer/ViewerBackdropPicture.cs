using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     A decoded Viewer background image, ready to upload: display sRGB bytes R, G, B, A per pixel, rows top to bottom,
///     no padding, opaque (composed over the navy, <see cref="ViewerBackdropImageRules.ComposeOverNavy" />). At most
///     <see cref="ViewerBackdropImageRules.MaxTextureSide" /> on its long side. Its box-filtered mip chain is built
///     here, by whoever makes the picture (the decode task, off the UI thread: fix list N1), so the texture upload on
///     the UI thread only copies.
/// </summary>
internal sealed class ViewerBackdropPicture
{
    /// <summary>Wraps decoded pixels.</summary>
    /// <param name="width">Width in pixels, 1 to <see cref="ViewerBackdropImageRules.MaxTextureSide" />.</param>
    /// <param name="height">Height in pixels, 1 to <see cref="ViewerBackdropImageRules.MaxTextureSide" />.</param>
    /// <param name="rgba">Exactly width x height x 4 bytes; owned by this object from now on.</param>
    /// <param name="version">Distinct for every decoded picture, so a pass uploads each one once.</param>
    /// <exception cref="ArgumentOutOfRangeException">A side is outside 1 to the bound.</exception>
    /// <exception cref="ArgumentException">The byte count is not width x height x 4.</exception>
    internal ViewerBackdropPicture(int width, int height, byte[] rgba, long version)
    {
        ArgumentNullException.ThrowIfNull(rgba);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(width, ViewerBackdropImageRules.MaxTextureSide);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(height, ViewerBackdropImageRules.MaxTextureSide);
        if (rgba.Length != width * height * 4)
        {
            throw new ArgumentException("The pixels are not width x height x 4 bytes.", nameof(rgba));
        }

        Width = width;
        Height = height;
        Rgba = rgba;
        Version = version;
        MipChain = GpuSolidTextureFactory12.BuildMipChain(width, height, rgba);
    }

    /// <summary>Width in pixels.</summary>
    internal int Width { get; }

    /// <summary>Height in pixels.</summary>
    internal int Height { get; }

    /// <summary>The pixels, R, G, B, A.</summary>
    internal byte[] Rgba { get; }

    /// <summary>Level 0 (<see cref="Rgba" /> itself) down to 1 x 1, each level half the one above.</summary>
    internal List<byte[]> MipChain { get; }

    /// <summary>Distinct per decoded picture.</summary>
    internal long Version { get; }
}
