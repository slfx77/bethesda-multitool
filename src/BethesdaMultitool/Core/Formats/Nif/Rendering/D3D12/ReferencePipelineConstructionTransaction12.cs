namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>Owns unpublished fixed pipelines and empty route owners until factory construction commits.</summary>
/// <remarks>This preserves reverse creation-order rollback. If rollback itself fails, the throwing factory
/// constructor cannot publish an owner for a later retry; runtime retirement uses retained staged releases.</remarks>
internal sealed class ReferencePipelineConstructionTransaction12 : IDisposable
{
    private readonly List<IDisposable> _creationOrder = new(48);
    private readonly HashSet<IDisposable> _owned = new(48, ReferenceEqualityComparer.Instance);

    /// <summary>Records one unpublished allocation, deduplicating aliases by reference identity.</summary>
    /// <param name="resource">Application-owned fixed pipeline or empty Shared-route owner.</param>
    internal void Track(IDisposable resource)
    {
        if (_owned.Add(resource)) { _creationOrder.Add(resource); }
    }

    /// <summary>Removes a fixed pipeline whose optional construction path will release it directly.</summary>
    /// <param name="resource">Previously tracked allocation being abandoned before publication.</param>
    internal void Forget(IDisposable resource) => _owned.Remove(resource);

    /// <summary>Transfers all completed resources to the factory's runtime fields without releasing them.</summary>
    internal void Commit()
    {
        _owned.Clear();
        _creationOrder.Clear();
    }

    /// <summary>Releases still-owned unpublished resources in reverse creation order.</summary>
    public void Dispose()
    {
        for (var index = _creationOrder.Count - 1; index >= 0; index--)
        {
            var resource = _creationOrder[index];
            if (_owned.Remove(resource)) { resource.Dispose(); }
        }
        _creationOrder.Clear();
    }
}
