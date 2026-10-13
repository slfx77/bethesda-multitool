using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Every pixel operation the BoS level scene reader performs: decoding a world texture from its pack chunk
///     (<see cref="BosWorldTextureCodec" />), decoding the slot-7 water texture (<see cref="BosTexture" /> on the PS2,
///     <see cref="BosXboxTexture" /> on the Xbox), writing indices plus a palette as an indexed PNG, and writing a lit
///     element's baked texels as a truecolor PNG (slice S11). The reader calls
///     it only on a conversion read; an inspection read builds every image from descriptors and headers alone, and the
///     seam lets a test prove that with a spy.
/// </summary>
internal interface IBosLevelSceneTextureCodec
{
    /// <summary>Decodes one world texture descriptor of a chunk, reporting why rather than throwing.</summary>
    /// <param name="chunk">The descriptor's chunk.</param>
    /// <param name="descriptor">The descriptor.</param>
    /// <param name="image">The decoded index image and its logical palette.</param>
    /// <param name="error">Why it does not decode.</param>
    /// <returns>True when it decodes.</returns>
    bool TryDecodeWorldTexture(BosWorldTextureChunk chunk, BosWorldTextureDescriptor descriptor,
        out BosWorldTextureImage image, out string error);

    /// <summary>Parses (and so decodes) a PS2 <c>.tex</c> section, reporting why rather than throwing.</summary>
    /// <param name="section">The section's bytes.</param>
    /// <param name="name">A name for messages.</param>
    /// <param name="texture">The texture.</param>
    /// <param name="error">Why it does not parse.</param>
    /// <returns>True when it parses.</returns>
    bool TryDecodeTexture(byte[] section, string name, out BosTexture texture, out string error);

    /// <summary>Parses (and so decodes) an Xbox P8 texture section, reporting why rather than throwing.</summary>
    /// <param name="section">The section's bytes.</param>
    /// <param name="name">A name for messages.</param>
    /// <param name="texture">The texture.</param>
    /// <param name="error">Why it does not parse.</param>
    /// <returns>True when it parses.</returns>
    bool TryDecodeXboxTexture(byte[] section, string name, out BosXboxTexture texture, out string error);

    /// <summary>An indexed PNG (color type 3, 8-bit) of the indices, with the palette's RGB triples as PLTE.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="indices">Row-major palette indices.</param>
    /// <param name="paletteRgb">The palette as RGB triples.</param>
    /// <param name="transparency">The tRNS alpha bytes, or empty for none.</param>
    /// <returns>The PNG.</returns>
    byte[] EncodeIndexedPng(int width, int height, byte[] indices, byte[] paletteRgb, byte[] transparency);

    /// <summary>A truecolor PNG (8-bit, color type 2 or 6) of RGB or RGBA pixels.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="pixels">Row-major RGB triples, or RGBA quadruples with <paramref name="alpha" />.</param>
    /// <param name="alpha">True for RGBA.</param>
    /// <returns>The PNG.</returns>
    byte[] EncodeTruecolorPng(int width, int height, byte[] pixels, bool alpha);
}
