using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The per-item cache scope <see cref="NifModelReader" /> requires. The operation creates one per item and disposes
///     it after the read and all companion work; it retains nothing across items, so the first read binds it to its
///     occurrence and a read of another occurrence is refused. It holds nothing yet: encoded texture bytes and DDX
///     relayout outputs, under a byte budget, arrive with the texture slice (plan section 6, slice 6).
/// </summary>
public sealed class NifModelReadCache : IModelReadCacheScope
{
    private AssetReference? _owner;
    private bool _disposed;

    /// <summary>The occurrence this scope serves, once a read has bound it; null before the first read.</summary>
    public AssetReference? Owner => _owner;

    /// <summary>Releases this scope; later reads through it are refused.</summary>
    public ValueTask DisposeAsync()
    {
        _disposed = true;
        _owner = null;
        return ValueTask.CompletedTask;
    }

    /// <summary>Binds the scope to the occurrence being read, or confirms it is the one already bound.</summary>
    /// <exception cref="ObjectDisposedException">The scope was disposed.</exception>
    /// <exception cref="ArgumentException">The scope already served another occurrence.</exception>
    internal void Bind(AssetReference reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_owner is null)
        {
            _owner = reference;
            return;
        }

        if (!_owner.Equals(reference))
        {
            throw new ArgumentException(
                "This NIF read cache already served another item; the operation must create one per item.",
                nameof(reference));
        }
    }
}
