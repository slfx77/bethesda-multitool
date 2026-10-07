namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     What RG.EXE sizes an <c>MPSF</c> flat from (RG-F1, 2026-10-06; capstone and unicorn on the shipped executable),
///     plus what the flat's texture coordinates span: the TEXTURE.nnn record descriptor's width (+4) and height (+6) in
///     texels and its signed scale word at +0x18, and the pixel size of the image the material resolves to.
/// </summary>
/// <param name="Width">Descriptor +4, in texels.</param>
/// <param name="Height">Descriptor +6, in texels.</param>
/// <param name="Scale">
///     Descriptor +0x18 (<c>DaggerfallTextureRecordHeader.ScaleX</c>), the i16 RG.EXE adds to 256 for BOTH axes
///     (<c>add bp, [rec+0x18]</c> at 0x34D84F); +0x1A is never read on the flat path.
/// </param>
/// <param name="ImageWidth">Pixel width of the image the material resolves to, which the quad's texel UVs span.</param>
/// <param name="ImageHeight">Pixel height of that image.</param>
internal readonly record struct RedguardFlatTexture(int Width, int Height, short Scale, int ImageWidth, int ImageHeight)
{
    /// <summary>
    ///     Native units (1/256 world unit) per texel on both axes, exactly as RG.EXE forms them:
    ///     <c>(256 + Scale) &amp; 0xFFFF</c> (0x34D846..0x34D87E). A sum that is not positive wraps the way the engine's
    ///     16-bit arithmetic wraps it: 0 draws nothing, a negative sum draws a very large quad.
    /// </summary>
    public int NativeUnitsPerTexel => (256 + Scale) & 0xFFFF;

    /// <summary>True when <c>256 + Scale</c> is not positive, the case only the engine's 16-bit wrap decides.</summary>
    public bool ScaleWraps => 256 + Scale <= 0;

    /// <summary>
    ///     Half the quad's width in native units, <c>(Width x units) &gt;&gt; 1</c>: the type-1 handler halves the
    ///     32-bit product with a logical shift (0x34D8E1), so an odd product loses one native unit.
    /// </summary>
    public uint HalfWidthNative => (uint)Width * (uint)NativeUnitsPerTexel >> 1;

    /// <summary>Half the quad's height in native units, <c>(Height x units) &gt;&gt; 1</c> (logical shift at 0x34D8E4).</summary>
    public uint HalfHeightNative => (uint)Height * (uint)NativeUnitsPerTexel >> 1;
}
