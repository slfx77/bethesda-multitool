using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>Lifetime witness over the existing literal in-memory file system, without replacing BMT resolution.</summary>
internal sealed class NifHalfFixtureFileSystem : IGameFileSystem
{
    private readonly MemoryGameFileSystem _inner;

    /// <summary>Retains the two caller-owned arrays behind the existing test filesystem implementation.</summary>
    internal NifHalfFixtureFileSystem(params (string Path, byte[] Bytes)[] files)
    {
        _inner = new MemoryGameFileSystem("half-native-literal-layer", files);
    }

    /// <summary>Whether the resolver ended its ownership before writing.</summary>
    internal bool IsDisposed { get; private set; }

    /// <summary>Successful bounded original reads, retained after disposal.</summary>
    internal int Reads => _inner.Reads;

    /// <summary>Every attempted operation after disposal, including a swallowed failed read.</summary>
    internal int AfterDisposalCalls { get; private set; }

    /// <inheritdoc />
    public string Label => _inner.Label;

    /// <inheritdoc />
    public bool Exists(string path)
    {
        RequireLive();
        return _inner.Exists(path);
    }

    /// <inheritdoc />
    public GameFileEntry? TryStat(string path)
    {
        RequireLive();
        return _inner.TryStat(path);
    }

    /// <inheritdoc />
    public byte[]? TryReadAllBytes(string path)
    {
        RequireLive();
        return _inner.TryReadAllBytes(path);
    }

    /// <inheritdoc />
    public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
    {
        RequireLive();
        return _inner.TryReadAllBytesBounded(path, maximumBytes);
    }

    /// <inheritdoc />
    public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null)
    {
        RequireLive();
        return _inner.EnumerateFiles(prefix);
    }

    /// <inheritdoc />
    public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries)
    {
        RequireLive();
        return _inner.EnumerateFilesBounded(prefix, maximumEntries);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        IsDisposed = true;
        _inner.Dispose();
    }

    /// <summary>Refuses late operations and preserves their evidence even if a caller catches the exception.</summary>
    private void RequireLive()
    {
        if (IsDisposed)
        {
            AfterDisposalCalls++;
            throw new ObjectDisposedException(nameof(NifHalfFixtureFileSystem));
        }
    }
}
