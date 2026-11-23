namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Water;

/// <summary>
/// Reuses below-water classification across the passes of one recording. Unversioned or mutable
/// probes are always queried. Above-all-water classification remains specific to each pass.
/// </summary>
internal sealed class WaterTransparencyClassificationCache
{
    private struct Entry
    {
        internal bool Ready;
        internal bool Below;
        internal float X;
        internal float Y;
        internal float Top;
        internal float Surface;
    }

    private Entry[] _entries = [];
    private object? _draws;
    private IWaterHeightProbe? _probe;
    private ulong _recording;
    private long? _revision;
    private float _cameraZ;
    private int _count;

    /// <summary>Starts a pass over the supplied draw list and exact recording.</summary>
    internal void Begin(object draws, ulong recording, IWaterHeightProbe probe, float cameraZ, int count)
    {
        ArgumentNullException.ThrowIfNull(draws);
        ArgumentNullException.ThrowIfNull(probe);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var revision = (probe as IRevisionedWaterHeightProbe)?.WaterHeightRevision;
        var reusable = revision.HasValue && revision == _revision && _recording == recording &&
                       ReferenceEquals(_draws, draws) && ReferenceEquals(_probe, probe) &&
                       _cameraZ.Equals(cameraZ) && _count == count;
        if (!reusable)
        {
            if (_entries.Length < count && revision.HasValue)
            {
                // Streaming may add only one draw at a time. Retain geometric capacity rather
                // than allocating another large array at every publication's new high-water mark.
                var capacity = (int)Math.Min(Array.MaxLength, Math.Max(16L, _entries.Length * 2L));
                _entries = new Entry[Math.Max(count, capacity)];
            }
            else
            {
                Array.Clear(_entries);
            }
        }
        _draws = draws;
        _probe = probe;
        _recording = recording;
        _revision = revision;
        _cameraZ = cameraZ;
        _count = count;
    }

    /// <summary>Classifies the actual draw bounds, retaining the same surface for telemetry.</summary>
    internal bool IsWhollyBelow(int index, float x, float y, float top, out float surface)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)_count, nameof(index));
        var probe = _probe ?? throw new InvalidOperationException("A water classification pass has not begun.");
        var revision = (probe as IRevisionedWaterHeightProbe)?.WaterHeightRevision;
        if (_revision.HasValue && revision != _revision)
        {
            // A probe can change even during a pass. No entry from the earlier domain survives.
            Array.Clear(_entries);
            _revision = null;
        }
        if (_revision.HasValue)
        {
            ref var cached = ref _entries[index];
            if (cached.Ready && cached.X.Equals(x) && cached.Y.Equals(y) && cached.Top.Equals(top))
            {
                surface = cached.Surface;
                return cached.Below;
            }
        }

        var below = WaterTransparencyPartition.IsWhollyBelow(probe, x, y, top, _cameraZ, out surface);
        if (_revision.HasValue &&
            (probe as IRevisionedWaterHeightProbe)?.WaterHeightRevision == _revision)
        {
            _entries[index] = new Entry
            {
                Ready = true,
                Below = below,
                X = x,
                Y = y,
                Top = top,
                Surface = surface,
            };
        }
        else if (_revision.HasValue)
        {
            Array.Clear(_entries);
            _revision = null;
        }
        return below;
    }

    /// <summary>Releases retained owners and classification storage on renderer retirement.</summary>
    internal void Clear()
    {
        _entries = [];
        _draws = null;
        _probe = null;
        _revision = null;
        _count = 0;
    }
}
