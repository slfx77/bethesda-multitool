namespace BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;

/// <summary>
///     Records the unreceipted lookups (<see cref="MeshArchiveObservation" />) one execution flow makes on one
///     <see cref="MeshArchiveSet" /> until it is disposed, the way AssetSelectionSession.CaptureReads records read
///     receipts. Scopes nest: an inner scope's observations also reach the scope it was opened inside. Recording never
///     changes what a lookup returns or throws.
/// </summary>
internal sealed class MeshArchiveObservationScope : IDisposable
{
    private readonly Lock _gate = new();
    private readonly List<MeshArchiveObservation> _items = [];
    private readonly MeshArchiveObservationScope? _parent;
    private readonly AsyncLocal<MeshArchiveObservationScope?> _slot;

    /// <summary>Opens a scope on the calling flow, inside the scope already open there, if any.</summary>
    /// <param name="slot">The owning set's flow-local slot.</param>
    internal MeshArchiveObservationScope(AsyncLocal<MeshArchiveObservationScope?> slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        _slot = slot;
        _parent = slot.Value;
        slot.Value = this;
    }

    /// <summary>The observations recorded so far, in the order they were made.</summary>
    internal IReadOnlyList<MeshArchiveObservation> Observations
    {
        get
        {
            lock (_gate)
            {
                return [.. _items];
            }
        }
    }

    /// <summary>Records one observation here and in every enclosing scope.</summary>
    /// <param name="observation">The lookup and what it found.</param>
    internal void Add(MeshArchiveObservation observation)
    {
        ArgumentNullException.ThrowIfNull(observation);
        lock (_gate)
        {
            _items.Add(observation);
        }

        _parent?.Add(observation);
    }

    /// <summary>Restores the enclosing scope on the calling flow.</summary>
    public void Dispose()
    {
        _slot.Value = _parent;
    }
}
