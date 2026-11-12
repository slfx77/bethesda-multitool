namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     The platform-neutral upload decision of the Fallout 4 LUT pass (FO4-IMGSPACE2, section 4, review F2): GPU volumes
///     are keyed by the <see cref="Fallout4ColorLookupTable" /> OBJECT (reference identity), never by path. It remembers
///     the last library instance and the tables uploaded under it. A frame under a different library instance (a new
///     data load, or no library) retires every table uploaded under the previous one, so a different install, load
///     order or mod table with the same name uploads its own volume. The identity volume is not tied to a library: it is
///     uploaded once, on first use, and never retired. Freeing a retired volume is the pass's business (it releases
///     them when it is disposed).
/// </summary>
internal sealed class Fallout4LutUploadPlanner
{
    private readonly HashSet<Fallout4ColorLookupTable> _uploaded = new(ReferenceEqualityComparer.Instance);
    private readonly List<Fallout4ColorLookupTable> _libraryTables = [];
    private Fallout4LutLibrary? _library;
    private bool _hasFrame;

    /// <summary>
    ///     The plan for one frame that binds <paramref name="binding" /> resolved by <paramref name="library" /> (null
    ///     when the target has none): the tables whose volumes must be created and copied now, in slot order without
    ///     repeats (the identity volume when a slot binds it for the first time), and the tables whose volumes the
    ///     library change retires, in upload order.
    /// </summary>
    internal Fallout4LutUploadPlan Plan(Fallout4LutLibrary? library, Fallout4LutBinding binding)
    {
        ArgumentNullException.ThrowIfNull(binding);
        List<Fallout4ColorLookupTable> retired = [];
        if (_hasFrame && !ReferenceEquals(library, _library))
        {
            foreach (var table in _libraryTables)
            {
                _uploaded.Remove(table);
                retired.Add(table);
            }

            _libraryTables.Clear();
        }

        _library = library;
        _hasFrame = true;
        List<Fallout4ColorLookupTable> uploads = [];
        for (var slot = 0; slot < Fallout4LutBlend.SlotCount; slot++)
        {
            var table = binding[slot].BoundTable;
            if (!_uploaded.Add(table))
            {
                continue;
            }

            uploads.Add(table);
            if (!ReferenceEquals(table, Fallout4ColorLookupTable.Identity))
            {
                _libraryTables.Add(table);
            }
        }

        return new Fallout4LutUploadPlan(uploads, retired);
    }
}

/// <summary>
///     One frame's upload decision: <see cref="Uploads" /> are the tables to create volumes for and copy, and
///     <see cref="Retired" /> the tables whose volumes leave use because the library changed.
/// </summary>
internal sealed record Fallout4LutUploadPlan(
    IReadOnlyList<Fallout4ColorLookupTable> Uploads,
    IReadOnlyList<Fallout4ColorLookupTable> Retired);
