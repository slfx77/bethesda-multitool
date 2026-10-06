using Slfx77.Multitool.Core.Assets;
using BethesdaMultitool.Tests.Helpers;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;

/// <summary>An in-memory source that exposes opens and cancellation without allocating declared oversized records.</summary>
internal sealed class Bs6SceneTestSource : IAssetSource
{
    private readonly InMemoryAssetSource _inner = new("bs6-scene-test");

    /// <summary>The number of attempted opens.</summary>
    public int Opens { get; private set; }

    /// <summary>An optional action between entering open and checking its cancellation token.</summary>
    public Action? OnOpen { get; set; }

    /// <summary>The cancellation token passed to the last open.</summary>
    public CancellationToken LastToken { get; private set; }

    /// <summary>Adds actual bytes with optionally different declared length.</summary>
    public AssetEntry Add(string name, byte[] bytes, long? declaredLength = null)
    {
        var entry = _inner.Add(name, bytes);
        return declaredLength is { } length ? new AssetEntry(entry.Reference, length) : entry;
    }

    /// <inheritdoc />
    public string Id => _inner.Id;

    /// <inheritdoc />
    public string DisplayName => _inner.DisplayName;

    /// <inheritdoc />
    public StringComparer PathComparer => _inner.PathComparer;

    /// <inheritdoc />
    public IAsyncEnumerable<AssetEntry> EnumerateAsync(string? prefix = null, CancellationToken cancellationToken = default)
    {
        return _inner.EnumerateAsync(prefix, cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask<Stream> OpenReadAsync(AssetReference reference, CancellationToken cancellationToken = default)
    {
        Opens++;
        LastToken = cancellationToken;
        OnOpen?.Invoke();
        return _inner.OpenReadAsync(reference, cancellationToken);
    }

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        return _inner.DisposeAsync();
    }
}
