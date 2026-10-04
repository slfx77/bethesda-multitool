namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>How a reader's textured keys map (cut-1c plan sections 5 and 4, decision D3).</summary>
internal enum XnGineTextureMode
{
    /// <summary>A static <c>.3D</c>: textured keys bind their image, and the portable UVs divide by its size.</summary>
    BindImages,

    /// <summary>
    ///     A Redguard <c>.3DC</c>: its UV encoding is undecoded, so textured keys stay untextured and every primitive keeps the
    ///     64-texel fallback; solid keys still take their color, which needs no UV.
    /// </summary>
    UndecodedUvs
}
