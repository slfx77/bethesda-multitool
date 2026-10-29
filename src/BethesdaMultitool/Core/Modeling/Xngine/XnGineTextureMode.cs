namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>How a reader's textured keys map (cut-1c plan sections 5 and 4).</summary>
/// <remarks>
///     A Redguard <c>.3DC</c> binds its images like a static <c>.3D</c> since RG-3DC (2026-10-28): its UV words are
///     recovered from the stored gradients (<c>Redguard3DcUvWords</c>), so the former <c>UndecodedUvs</c> mode, which left
///     its textured keys untextured, is gone.
/// </remarks>
internal enum XnGineTextureMode
{
    /// <summary>Textured keys bind their image, and the portable UVs divide by its size.</summary>
    BindImages
}
