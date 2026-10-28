namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     The clock a Battlespire environment background samples GAME.EXE's render clock with
///     (docs/formats/battlespire-game-exe-sky-water-20261027.md section 7; owner call O-3 (a), 2026-10-27): the host's
///     background frame counter n stands for the render clock c = (n mod 2,000) x 50 ms.
/// </summary>
/// <remarks>
///     <para>
///         GAME.EXE's clock [0x421FBC] counts milliseconds (+5 per 200 Hz tick), and during the render it is taken mod
///         100,000 (0x3D3A6..0x3D3BC, C-1), so every clock-driven choice inside the render, the sky sheet's scroll step and a
///         texture's frame, sees clock mod 100,000. Each clock value this type gives is one GAME.EXE can show; the sampling
///         rate (20 a second, so the sky's 100 ms steps land on samples and the water's 142 ms frames within 50 ms of
///         theirs) and the origin (frame 1 = 50 ms) are Assumed.
///     </para>
///     <para>
///         <see cref="FirstFrame" /> is <see cref="ClassicSolidScreenBackground.FirstFrameNumber" /> (1), the frame the solid
///         clears and the Redguard sky declare, so a Maps pane that shows a Battlespire sky or water level first seeds its
///         background counter where a Redguard sky starts.
///     </para>
/// </remarks>
internal static class BattlespireEnvironmentClock
{
    /// <summary>How many times a second a host advances the counter while an animated environment is shown (Assumed).</summary>
    public const double FramesPerSecond = 20;

    /// <summary>The render clock's step per counter frame, in milliseconds.</summary>
    public const int MillisecondsPerFrame = 50;

    /// <summary>The frame a host that never advanced its counter draws: 1, the render clock 50 ms.</summary>
    public const long FirstFrame = ClassicSolidScreenBackground.FirstFrameNumber;

    /// <summary>The period the render clock is taken modulo during the render: 100,000 ms (C-1).</summary>
    public const int RenderPeriod = 100_000;

    /// <summary>The counter frames in one render period: 2,000.</summary>
    public const int FramesPerPeriod = RenderPeriod / MillisecondsPerFrame;

    /// <summary>The render clock a counter frame stands for: (n mod 2,000) x 50, 0 to 99,950 ms.</summary>
    /// <param name="frame">The host's background frame counter, nonnegative.</param>
    /// <returns>The render clock in milliseconds.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The frame is negative.</exception>
    public static int RenderClock(long frame)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(frame);
        return (int)(frame % FramesPerPeriod) * MillisecondsPerFrame;
    }
}
