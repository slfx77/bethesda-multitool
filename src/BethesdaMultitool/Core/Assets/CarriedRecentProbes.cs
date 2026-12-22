namespace BethesdaMultitool.Core.Assets;

/// <summary>
///     The last <see cref="AssetProbeFreshness.Recent" /> probe of each path, kept across revalidation epochs. An
///     archive answers a path the same way for as long as it passes its check, so a later epoch confirms a kept probe
///     by checking each archive once and asking only the mounts whose answer can change under a path.
/// </summary>
/// <remarks>
///     Two generations bound what is kept. A full young generation becomes the old one and the old one is dropped; a
///     probe found in the old generation moves to the young one, so a path that is still asked for survives.
/// </remarks>
/// <param name="generationCapacity">The most probes one generation holds.</param>
internal sealed class CarriedRecentProbes(int generationCapacity = CarriedRecentProbes.DefaultGenerationCapacity)
{
    /// <summary>Room for the models and textures of a whole streamed radius; a probe is a few hundred bytes.</summary>
    internal const int DefaultGenerationCapacity = 65536;

    private readonly Lock _gate = new();
    private Dictionary<string, AssetSelectionReceipt> _young = new(StringComparer.Ordinal);
    private Dictionary<string, AssetSelectionReceipt> _old = new(StringComparer.Ordinal);

    /// <summary>The kept probe of exactly this normalized spelling, or null.</summary>
    /// <param name="path">A path that has passed the session's normalization.</param>
    /// <returns>The kept probe, or null when none is kept.</returns>
    internal AssetSelectionReceipt? Find(string path)
    {
        lock (_gate)
        {
            if (_young.TryGetValue(path, out var probe))
            {
                return probe;
            }

            if (!_old.Remove(path, out probe))
            {
                return null;
            }

            Add(probe);
            return probe;
        }
    }

    /// <summary>Keeps <paramref name="probe" /> as the last probe of its path.</summary>
    /// <param name="probe">A probe every mount answered: one without attempts.</param>
    internal void Keep(AssetSelectionReceipt probe)
    {
        lock (_gate)
        {
            _old.Remove(probe.RequestedPath);
            Add(probe);
        }
    }

    /// <summary>Drops the kept probe of <paramref name="path" />, so its next recent probe asks every mount.</summary>
    /// <param name="path">The normalized path.</param>
    internal void Forget(string path)
    {
        lock (_gate)
        {
            _young.Remove(path);
            _old.Remove(path);
        }
    }

    private void Add(AssetSelectionReceipt probe)
    {
        if (_young.Count >= generationCapacity && !_young.ContainsKey(probe.RequestedPath))
        {
            _old = _young;
            _young = new Dictionary<string, AssetSelectionReceipt>(StringComparer.Ordinal);
        }

        _young[probe.RequestedPath] = probe;
    }
}
