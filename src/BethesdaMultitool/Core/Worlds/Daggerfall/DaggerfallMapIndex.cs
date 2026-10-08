using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;

namespace BethesdaMultitool.Core.Worlds.Daggerfall;

/// <summary>
///     The marker bridge and marker lookup of one built Daggerfall map document, made once per document: the world map's
///     15,251 markers are numbered once however many entries (the world, a region, a location) open it.
/// </summary>
internal sealed class DaggerfallMapIndex
{
    private readonly Dictionary<ulong, MapMarker> _markers = [];

    /// <summary>Numbers the document's materialized markers in drawing order (the host's own default).</summary>
    /// <param name="document">The map document.</param>
    public DaggerfallMapIndex(MapDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Elements = new MaterializedMarkerTargets(document.Domain, document.Layers);
        foreach (var marker in document.Layers.SelectMany(static layer => layer.Markers))
        {
            _markers[marker.Id] = marker;
        }
    }

    /// <summary>The element bridge every presentation of the document names.</summary>
    public MaterializedMarkerTargets Elements { get; }

    /// <summary>The number of markers indexed.</summary>
    public int Count => _markers.Count;

    /// <summary>A marker by its element identity.</summary>
    /// <param name="elementId">The identity.</param>
    /// <param name="marker">The marker on success.</param>
    /// <returns>True when the document holds a marker with that identity.</returns>
    public bool TryGetMarker(ulong elementId, out MapMarker marker)
    {
        return _markers.TryGetValue(elementId, out marker);
    }

    /// <summary>The marker an occurrence of the document's domain names.</summary>
    /// <param name="target">The occurrence.</param>
    /// <returns>The marker.</returns>
    /// <exception cref="ArgumentException">The occurrence is not a marker of this document.</exception>
    public MapMarker Marker(InspectionTarget target)
    {
        if (Elements.TryGetElementId(target, out var id) && _markers.TryGetValue(id, out var marker))
        {
            return marker;
        }

        throw new ArgumentException("The occurrence is not a marker of this Daggerfall map.", nameof(target));
    }
}
