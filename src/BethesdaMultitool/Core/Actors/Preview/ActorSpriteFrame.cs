using BethesdaMultitool.Core.Formats.Dds;

namespace BethesdaMultitool.Core.Actors.Preview;

/// <summary>
///     One decoded frame of a sprite actor, as its game's own decode route produced it: straight (not premultiplied)
///     RGBA, rows top to bottom, a palette index the game draws see-through already at alpha 0.
/// </summary>
internal sealed class ActorSpriteFrame
{
    /// <summary>Wraps decoded pixels.</summary>
    /// <param name="width">The width in pixels, 1 or more.</param>
    /// <param name="height">The height in pixels, 1 or more.</param>
    /// <param name="rgba">Exactly width x height x 4 bytes; the frame keeps the array, it does not copy it.</param>
    /// <exception cref="ArgumentOutOfRangeException">The width or height is below 1.</exception>
    /// <exception cref="ArgumentException">The pixels are not width x height x 4 bytes.</exception>
    internal ActorSpriteFrame(int width, int height, byte[] rgba)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1);
        ArgumentNullException.ThrowIfNull(rgba);
        if (rgba.LongLength != 4L * width * height)
        {
            throw new ArgumentException("The pixels are not 4 bytes for each of width x height pixels.", nameof(rgba));
        }

        Width = width;
        Height = height;
        Rgba = rgba;
    }

    /// <summary>The width in pixels.</summary>
    internal int Width { get; }

    /// <summary>The height in pixels.</summary>
    internal int Height { get; }

    /// <summary>Straight RGBA, rows top to bottom.</summary>
    internal byte[] Rgba { get; }

    /// <summary>The bytes the frame holds (for the clip budget).</summary>
    internal long ByteCount => Rgba.LongLength;

    /// <summary>The first level of a decoded texture as a frame.</summary>
    /// <param name="texture">A texture from the game's decode route (a palette or the shared sprite pipeline).</param>
    /// <returns>The frame; it shares the texture's pixel array.</returns>
    internal static ActorSpriteFrame From(DecodedTexture texture)
    {
        ArgumentNullException.ThrowIfNull(texture);
        return new ActorSpriteFrame(texture.Width, texture.Height, texture.Pixels);
    }
}
