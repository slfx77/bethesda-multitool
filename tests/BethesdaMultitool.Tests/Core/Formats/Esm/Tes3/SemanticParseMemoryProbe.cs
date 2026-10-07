using BethesdaMultitool.Core.Formats.Esm.Runtime;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;

/// <summary>Observes borrowed reads and injects cancellation at a source-read boundary.</summary>
internal sealed class SemanticParseMemoryProbe(byte[] data, Action? onRead = null) : IMemoryAccessor, IDisposable
{
    private readonly ByteArrayMemoryAccessor _inner = new(data);
    private readonly Action? _onRead = onRead;

    /// <summary>Gets the number of attempted source reads.</summary>
    internal int ReadCount { get; private set; }

    /// <summary>Gets whether a caller disposed this borrowed source.</summary>
    internal bool IsDisposed { get; private set; }

    /// <summary>Reads original fixture bytes, then invokes the optional boundary action.</summary>
    public int ReadArray(long position, byte[] array, int offset, int count)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        ReadCount++;
        var read = _inner.ReadArray(position, array, offset, count);
        _onRead?.Invoke();
        return read;
    }

    /// <summary>Marks the probe disposed without owning an external resource.</summary>
    public void Dispose()
    {
        IsDisposed = true;
    }
}
