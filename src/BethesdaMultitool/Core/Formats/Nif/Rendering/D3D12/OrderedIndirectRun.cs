namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
/// Tracks adjacent same-state commands in a bounded, append-only recording. Completing a run
/// never reuses its argument storage; only a new fence-protected recording may reset it.
/// </summary>
internal sealed class OrderedIndirectRun<TState>(int capacity) where TState : class
{
    private ulong _generation;
    private int _frameIndex = -1;

    internal int Written { get; private set; }
    internal int Start { get; private set; }
    internal int Count { get; private set; }
    internal TState? State { get; private set; }

    /// <summary>The caller must establish the recorder's frame-slot fence before changing identity.</summary>
    internal void BeginRecording(ulong generation, int frameIndex)
    {
        if (_generation == generation && _frameIndex == frameIndex)
        {
            return;
        }
        if (Count != 0)
        {
            throw new InvalidOperationException("An indirect run must finish before changing recordings.");
        }
        _generation = generation;
        _frameIndex = frameIndex;
        Written = 0;
    }

    /// <summary>Refuses a boundary or exhausted capacity without consuming the next draw.</summary>
    internal bool TryAppend(TState state, out int index)
    {
        index = -1;
        if (Written >= capacity || (Count != 0 && !ReferenceEquals(State, state)))
        {
            return false;
        }
        if (Count == 0)
        {
            Start = Written;
            State = state;
        }
        index = Written++;
        Count++;
        return true;
    }

    /// <summary>Separates water/direct draws or a PSO transition without rewinding uploaded commands.</summary>
    internal void CompleteRun()
    {
        State = null;
        Count = 0;
    }
}
