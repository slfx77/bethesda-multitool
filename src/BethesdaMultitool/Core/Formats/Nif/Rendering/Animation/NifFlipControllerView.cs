namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

/// <summary>
///     An NiFlipController's own fields at 10.1.0.104 and later (nif.xml NiFlipController over NiFloatInterpController):
///     NiInterpController's Manager Controlled bool where the version stores one (10.1.0.104 through 10.1.0.108, between
///     the NiTimeController header and the Interpolator), the Interpolator ref of the single-interpolator header, Texture
///     Slot (TexType, u32; 0 = base map), and the Num Sources NiSourceTexture refs, all as stored. Read by
///     <see cref="NifPropertyControllerReader.TryReadFlipView" />.
/// </summary>
/// <param name="InterpolatorRef">The NiFloatInterpolator block, or a negative/out-of-range ref as stored.</param>
/// <param name="TextureSlot">The texturing property map the flip binds (0 base, 4 glow, as stored).</param>
/// <param name="SourceRefs">One NiSourceTexture ref per frame, in stored order.</param>
/// <param name="ManagerControlled">
///     The stored Manager Controlled bool (any nonzero byte is true), or null when the stream's version stores none.
/// </param>
internal readonly record struct NifFlipControllerView(
    int InterpolatorRef,
    uint TextureSlot,
    int[] SourceRefs,
    bool? ManagerControlled = null);
