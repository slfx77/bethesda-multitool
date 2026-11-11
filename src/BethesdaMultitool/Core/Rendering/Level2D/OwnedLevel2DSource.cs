using System.Runtime.ExceptionServices;
using Slfx77.Multitool.Core.Lifetime;

namespace BethesdaMultitool.Core.Rendering.Level2D;

/// <summary>A preview that owns the resource its source uses for deferred reads.</summary>
internal sealed class OwnedLevel2DSource : ILevel2DSource, IDisposable
{
    private readonly ILevel2DSource _source;
    private readonly RetiredResourceDisposal _retirement = new();
    private IDisposable? _resource;
    private int _registeredReleases;
    private bool _retired;

    private OwnedLevel2DSource(ILevel2DSource source, IDisposable resource)
    {
        _source = source;
        _resource = resource;
    }

    public IReadOnlyList<Level2DLayer> Layers => _source.Layers;

    public string DisplayName => _source.DisplayName;

    /// <summary>
    ///     Takes ownership of <paramref name="resource" />, releasing it if opening fails or returns
    ///     null. A successful preview keeps it alive until the preview is replaced or discarded.
    /// </summary>
    /// <param name="resource">The privately opened resource to own.</param>
    /// <param name="open">Opens the preview using that resource.</param>
    /// <param name="retainFailedCleanup">The durable session owner for a failed opening cleanup.</param>
    /// <returns>The owned preview, or null when opening declines and cleanup succeeds.</returns>
    public static ILevel2DSource? Create(IDisposable resource, Func<ILevel2DSource?> open,
        Action<IDisposable> retainFailedCleanup)
    {
        ArgumentNullException.ThrowIfNull(resource);
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(retainFailedCleanup);
        ExceptionDispatchInfo? openFailure = null;
        try
        {
            var source = open();
            if (source is not null)
            {
                return new OwnedLevel2DSource(source, resource);
            }
        }
        catch (Exception failure)
        {
            openFailure = ExceptionDispatchInfo.Capture(failure);
        }
        try
        {
            resource.Dispose();
        }
        catch (Exception cleanupFailure)
        {
            retainFailedCleanup(resource);
            if (openFailure is not null)
            {
                throw new AggregateException("Opening the map and releasing its private source failed.",
                    openFailure.SourceException, cleanupFailure);
            }
            // Keep cleanup distinct from the ordinary unsupported/malformed-file null result.
            throw new AggregateException("Releasing the declined map's private source failed.", cleanupFailure);
        }
        openFailure?.Throw();
        return null;
    }

    public Level2DRender? Render(Level2DLayer layer)
    {
        ObjectDisposedException.ThrowIf(_retired, this);
        return _source.Render(layer);
    }

    public void Dispose()
    {
        _retired = true;
        var resource = _resource;
        if (resource is null)
        {
            return;
        }

        // Retain both identities until their releases succeed. A failed inner source may
        // still depend on the private mount, so its prerequisite is a later stage.
        if (_registeredReleases == 0)
        {
            _retirement.Add(_source as IDisposable, "Owned 2D source");
            _registeredReleases = 1;
        }
        if (_registeredReleases == 1)
        {
            _retirement.Add(resource, "Owned 2D source filesystem", stage: 1);
            _registeredReleases = 2;
        }
        _retirement.Dispose();
        if (!_retirement.HasPending)
        {
            _resource = null;
        }
    }
}
