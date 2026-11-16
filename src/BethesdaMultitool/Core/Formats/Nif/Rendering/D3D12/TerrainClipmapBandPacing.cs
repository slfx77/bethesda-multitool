using BethesdaMultitool.Core.Resources;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The per-frame pacing of the Fallout 76 terrain grids' band reads and copies on the render thread (review
///     BEH-1 part b; design r2 3.1: the refill runs "inside a per-frame time budget scaled as TerrainLodRenderer12
///     scales its 2.0 ms"). Only PROGRESSIVE levels (hidden until they switch) are paced: a STRIP level released for a
///     frame is always copied whole in that frame (part C R2), whatever the clock says, so the budget can never hide
///     a drawn level. Pure: <c>TerrainClipmapRenderer12</c> (GUI-gated) asks it before every band.
/// </summary>
internal static class TerrainClipmapBandPacing
{
    /// <summary>
    ///     The wall-clock budget of a frame's progressive band work at 60 frames a second: the near terrain's
    ///     <c>TerrainLodRenderer12.MaxUploadMillisecondsPerFrame</c> (2.0 ms, TerrainLodRenderer12.cs:82-84 at HEAD
    ///     513b9fd84), which the design names for this refill.
    /// </summary>
    public const double ProgressiveMillisecondsPerFrame = 2.0;

    /// <summary>
    ///     The frame's budget, scaled as <c>TerrainLodRenderer12.Update</c> scales its own: the 2.0 ms times
    ///     <see cref="StreamingFrameBudgetScaler.Scale" /> of the smoothed frame time (1 at 60 frames a second or
    ///     faster, at most <see cref="StreamingFrameBudgetScaler.MaxScale" />).
    /// </summary>
    /// <param name="smoothedFrameSeconds">
    ///     <see cref="StreamingFrameBudgetScaler.SmoothFrameSeconds" />' average (0 before the second frame).
    /// </param>
    /// <returns>The budget in milliseconds.</returns>
    public static double BudgetMilliseconds(double smoothedFrameSeconds)
    {
        return ProgressiveMillisecondsPerFrame * StreamingFrameBudgetScaler.Scale(smoothedFrameSeconds);
    }

    /// <summary>
    ///     Whether the frame's band loop stops before a band (it continues next frame): only a band of a PROGRESSIVE
    ///     level ever stops it, when its staging does not fit the ring's reservable bytes, or when the frame's budget
    ///     is spent and no released strip level still waits behind it (bands are served coarsest first, so a strip
    ///     level finer than a progressive one is reached only through the progressive bands; it is completed first).
    /// </summary>
    /// <param name="progressive">Whether the band's level is progressive in the generation in flight.</param>
    /// <param name="stagingBytes">The band's staging bytes.</param>
    /// <param name="reservableBytes">The bytes the store's ring can still serve now.</param>
    /// <param name="budgetSpent">Whether the frame's time budget is spent.</param>
    /// <param name="stripPending">Whether a released strip level still has bands to copy this frame.</param>
    /// <returns>True when the loop stops before this band.</returns>
    public static bool StopsBefore(bool progressive, long stagingBytes, long reservableBytes, bool budgetSpent,
        bool stripPending)
    {
        if (!progressive)
        {
            return false;
        }

        return stagingBytes > reservableBytes || (budgetSpent && !stripPending);
    }
}
