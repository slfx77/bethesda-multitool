namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>
///     The sky's frame counter: RG.EXE's <c>sky_frame</c> [0x3AADAE], incremented once per sky draw by its only writer
///     (the dispatcher, 0xA2253), starting at 0 and never reset ([V] 17, A2); the band reads it after the increment, so
///     the first frame drawn is 1.
/// </summary>
/// <remarks>
///     How many frames a second RG.EXE draws in play was not traced (its pacing is a smoothed speed divisor clamped to 6 to
///     300 frames a second, docs/formats/redguard-rg-exe-scape-shading-20261010.md section 6), so a live view advances the
///     counter at <see cref="FramesPerSecond" />, an Assumed rate: SYSTEM.INI ships <c>normal_frame_rate=12</c>, which is
///     not read, so an unread key never looks engine-read. A capture names its frame, and the golden frames are frame 1.
/// </remarks>
internal static class RedguardSkyClock
{
    /// <summary>The Assumed rate a live view advances the counter at (SYSTEM.INI's unread <c>normal_frame_rate</c>).</summary>
    public const double FramesPerSecond = 12;

    /// <summary>The counter of the first frame RG.EXE draws: <c>sky_frame</c> after its first increment.</summary>
    public const long FirstFrame = 1;

    /// <summary>The 32-bit <c>sky_frame</c> word a host's frame counter stands for: its low 32 bits, as the word wraps.</summary>
    /// <param name="frame">The host's counter, nonnegative.</param>
    /// <returns>n, the band's drift input.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The counter is negative.</exception>
    public static uint Counter(long frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        return unchecked((uint)frame);
    }
}
