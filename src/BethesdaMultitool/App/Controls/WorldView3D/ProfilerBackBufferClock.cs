using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

namespace BethesdaMultitool;

/// <summary>
///     The profiler's pinned animation clock for the live frame it reads back (renderer design v3, R0 instrument 5;
///     BethesdaRendererProfiler <c>--profile-end-backbuffer-clock</c>). Armed together with a back-buffer readback, it
///     gives the frame that records that readback one fixed animation time, so the reference animation and wind, the
///     sky and clouds and the water of the read-back frame are drawn as a pinned capture draws them and no longer
///     depend on how long the launch ran. Eye adaptation keeps its live history, as in a pinned capture: the tonemap on
///     screen divides by a running adapted average, and a settled static view has converged. Ordinary frames are not
///     touched: with nothing armed every frame gets null and runs the live clocks.
/// </summary>
internal sealed class ProfilerBackBufferClock
{
    private GpuBackBufferReadback12? _request;
    private float _seconds;

    /// <summary>The pinned time while a readback is armed with one; null otherwise.</summary>
    public float? PinnedSeconds => _request is null ? null : _seconds;

    /// <summary>Pins the animation clock of the frame that will record <paramref name="request" />.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The time is negative or not finite.</exception>
    public void Arm(GpuBackBufferReadback12 request, float seconds)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (seconds < 0f || !float.IsFinite(seconds))
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), seconds, "Animation time must be finite and >= 0.");
        }

        _request = request;
        _seconds = seconds;
    }

    /// <summary>
    ///     The animation time of a frame that starts now: the pinned time while the armed request is still the pending
    ///     readback and no frame has recorded it; otherwise null, and the clock disarms itself.
    /// </summary>
    public float? ForNextFrame(GpuBackBufferReadback12? pending)
    {
        if (_request is null)
        {
            return null;
        }

        if (!ReferenceEquals(pending, _request) || pending.IsRecorded)
        {
            _request = null;
            return null;
        }

        return _seconds;
    }
}
