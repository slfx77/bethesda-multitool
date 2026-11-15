namespace BethesdaMultitool.Core.Resources;

/// <summary>Identifies actual physical-admission inputs without coupling retries to frame or camera-demand counters.</summary>
/// <param name="Policy">Live policy and actual staging-charge revision.</param>
/// <param name="Ranges">Successful geometry range or copy retirement generation.</param>
/// <param name="Ring">Successful FIFO staging-region release generation.</param>
/// <param name="Backing">Shared's complete physical backing charge.</param>
internal readonly record struct GeometryMemoryAdmissionStamp(ulong Policy, ulong Ranges, ulong Ring, long Backing);

/// <summary>Remembers one exact node's denied payload without keeping evicted decoded geometry alive.</summary>
internal sealed class GeometryMemoryDenial
{
    private WeakReference<object>? _payload;
    private GeometryMemoryAdmissionStamp? _stamp;

    /// <summary>Checks whether the same payload still faces the same physical admission state.</summary>
    /// <param name="payload">Current decoded payload identity, owned by the bounded decoded cache.</param>
    /// <param name="stamp">Current capacity and policy state after any completed cleanup.</param>
    /// <returns>True when another allocation plan would repeat the already-denied work.</returns>
    internal bool IsCurrent(object payload, GeometryMemoryAdmissionStamp stamp) =>
        _stamp == stamp && _payload is { } weak && weak.TryGetTarget(out var previous) &&
        ReferenceEquals(previous, payload);

    /// <summary>Tests a retained denial without keeping a dropped CPU payload alive.</summary>
    /// <param name="stamp">Current physical admission and completed-release revision.</param>
    /// <returns>Whether a still-live payload faces the same denied capacity.</returns>
    internal bool IsCurrent(GeometryMemoryAdmissionStamp stamp) =>
        _stamp == stamp && _payload is { } weak && weak.TryGetTarget(out _);

    /// <summary>Records a completed denial without retaining or mutating the allocator's read-only plan.</summary>
    /// <param name="payload">Exact decoded payload that remains pending.</param>
    /// <param name="stamp">Actual state after the read-only plan.</param>
    internal void Record(object payload, GeometryMemoryAdmissionStamp stamp)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (_payload is null)
        {
            _payload = new WeakReference<object>(payload);
        }
        else
        {
            _payload.SetTarget(payload);
        }
        _stamp = stamp;
    }

    /// <summary>Clears a previous denial after admission succeeds.</summary>
    internal void Clear()
    {
        _payload = null;
        _stamp = null;
    }
}
