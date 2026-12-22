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
///     <para>
///         Two frames are pinned, as a pinned capture primes before it reads back. The main pass samples the sun shadow
///         map that the previous frame recorded last, and cascades the scene does not refresh every frame hold content
///         from older frames, so a single pinned frame still showed the live clock's poses in its shadows (R0 census,
///         Dec 9: the Goodsprings windmill blades lit in one launch and shadowed in the other). The first pinned frame
///         is the prime frame (<see cref="TakePrime" />): it renders every cascade at the pinned time and records no
///         readback. The second, still pinned, samples those cascades and is the frame read back.
///     </para>
/// </summary>
internal sealed class ProfilerBackBufferClock
{
    private GpuBackBufferReadback12? _request;
    private float _seconds;
    private bool _primeTaken;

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
        _primeTaken = false;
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

    /// <summary>
    ///     Whether the frame that starts now is the armed readback's prime frame: true once, for the first frame after
    ///     <see cref="Arm" />, and false on every other frame and while nothing is armed. Call it after
    ///     <see cref="ForNextFrame" /> for the same frame, which disarms the clock once the readback is recorded.
    /// </summary>
    public bool TakePrime()
    {
        if (_request is null || _primeTaken)
        {
            return false;
        }

        _primeTaken = true;
        return true;
    }
}
