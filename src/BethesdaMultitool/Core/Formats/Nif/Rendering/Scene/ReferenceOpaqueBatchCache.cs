using System.Runtime.CompilerServices;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;

/// <summary>
/// Reuses material classification, pipeline selection and registry lookup while one batch-build
/// advance processes repeated placements. Values are borrowed from the owning batch registry;
/// this cache neither owns GPU resources nor substitutes for their residency pins.
/// </summary>
/// <remarks>
/// Clear at entry and in finally around every advance, including a yielded or failed advance.
/// This prevents reuse across pipeline changes, publication, eviction, reset or disposal.
/// Dynamic material inputs remain part of the key even within an advance because uploads can
/// promote textures while references are being resolved.
/// </remarks>
internal sealed class ReferenceOpaqueBatchCache<TMaterial, TBatch>
    where TMaterial : class
    where TBatch : class
{
    private readonly Dictionary<(TMaterial Material, ReferenceOpaqueBatchRoute Route), TBatch> _routes =
        new(RouteComparer.Instance);

    public TBatch GetOrCreate<TContext>(
        TMaterial material,
        in ReferenceOpaqueBatchRoute route,
        TContext context,
        Func<TMaterial, ReferenceOpaqueBatchRoute, TContext, TBatch> create)
    {
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(create);
        var key = (material, route);
        if (_routes.TryGetValue(key, out var batch))
        {
            return batch;
        }

        // Publish only after construction succeeds. A failed pipeline/registry lookup remains
        // retryable and cannot leave a partially initialized cache entry.
        batch = create(material, route, context)
            ?? throw new InvalidOperationException("Opaque routing did not return a batch.");
        _routes.Add(key, batch);
        return batch;
    }

    /// <summary>Releases borrowed identities while retaining bounded scratch capacity for the next advance.</summary>
    public void Clear() => _routes.Clear();

    /// <summary>Releases scratch capacity when the renderer unloads its world or retires.</summary>
    public void ReleaseScratch()
    {
        _routes.Clear();
        _routes.TrimExcess();
    }

    private sealed class RouteComparer : IEqualityComparer<(TMaterial Material, ReferenceOpaqueBatchRoute Route)>
    {
        public static RouteComparer Instance { get; } = new();

        public bool Equals(
            (TMaterial Material, ReferenceOpaqueBatchRoute Route) x,
            (TMaterial Material, ReferenceOpaqueBatchRoute Route) y) =>
            ReferenceEquals(x.Material, y.Material) && x.Route == y.Route;

        public int GetHashCode((TMaterial Material, ReferenceOpaqueBatchRoute Route) value) =>
            HashCode.Combine(RuntimeHelpers.GetHashCode(value.Material), value.Route);
    }
}
