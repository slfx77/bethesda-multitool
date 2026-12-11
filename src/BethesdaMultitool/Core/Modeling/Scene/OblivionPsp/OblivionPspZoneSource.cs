using System.Globalization;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.OblivionPsp;

/// <summary>What one zone read built: the first-frame export document and the geometry it was built from.</summary>
/// <param name="Document">The zone's document (<see cref="OblivionPspWorldModelBuilder.Build" />).</param>
/// <param name="Geometry">The loaded geometry, which the coverage census classifies the entry's chunks by.</param>
internal sealed record OblivionPspZoneRead(ModelDocument Document, OblivionPspWorldGeometry Geometry);

/// <summary>
///     An Oblivion PSP <c>GR.ARC</c> seen as a container of ZONES (psp-zone-export): one entry per zone of the pack's world
///     catalog (<see cref="OblivionPspWorldCatalogBuilder" />, the pack entries whose class registry declares a
///     <c>CZone</c>: 281 of the 690 entries over the six corpus builds), at the zone's entry name as stored, so
///     <c>scene info GR.ARC -e Rhalta_2</c> and <c>scene convert &lt;build&gt; --all</c> address zones. The scene shell opens
///     it for a <c>GR.ARC</c> file, an extracted UMD tree (or its <c>PSP_GAME</c> or <c>USRDIR</c> folder) or a UMD image
///     (<see cref="OblivionPspWorldInstall.TryOpen" />), in place of the plain archive and disc sources.
/// </summary>
/// <remarks>
///     <para>
///         <b>One document.</b> A zone binds its textures through its whole pack: its own dictionaries, then the persistent
///         streams the table recognizes by the pack's directory SHA-256, then the loose <c>NAME.txd</c>, and a name only
///         another zone holds is drawn untextured as the game draws it (<see cref="OblivionPspTextureChain" />). So the source
///         builds the pack's catalog once (the same <see cref="OblivionPspWorldCatalogBuilder.Build" /> call the world
///         source makes), and <see cref="BuildModel" /> builds the first-frame export from the same geometry:
///         <see cref="OblivionPspWorldSource.LoadGeometry" /> then <see cref="OblivionPspWorldModelBuilder.Build" /> with
///         <see cref="OblivionPspWorldSource.SourceIdentity(OblivionPspWorldInstall, OblivionPspWorldZone)" />. A zone entry
///         read alone (extracted, or inside a plain archive source) would bind fewer textures; the reader refuses it.
///     </para>
///     <para>
///         <b>Entries.</b> One per catalog zone, in the catalog's order (area, then natural name), at the zone's entry name
///         (<see cref="PathComparer" /> ignores case; the catalog keeps the first of two names that differ only by case);
///         length the entry's size; provenance the pack's path and the entry index. Non-zone entries are not listed, so
///         <c>--all</c> converts zones only. A zone without a view is listed, and its read is refused with the zone's
///         reason. <see cref="OpenReadAsync" /> serves the entry's bytes, at most <see cref="MaximumZoneBytes" /> (the retail
///         maximum is 6,363,052, 2006-11-21 Rhalta_2), for the probe and the coverage census.
///     </para>
///     <para>
///         <b>Lifetime.</b> The catalog is built on the first enumeration, read or estimate, under one gate, and a canceled
///         build can be repeated. An install over an image holds the image open until the source is disposed. References
///         carry no occurrence token, and a reference from another source is refused.
///     </para>
/// </remarks>
internal sealed class OblivionPspZoneSource : IAssetSource
{
    /// <summary>The largest zone entry the source serves: 64 MiB (the retail maximum is 6,363,052 bytes).</summary>
    public const long MaximumZoneBytes = 64L * 1024 * 1024;

    // Never disposed: a waiter racing disposal must see ObjectDisposedException from the flag, as the world source does.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly OblivionPspPersistentStreamTable _table;
    private Dictionary<string, OblivionPspWorldZone>? _byPath;
    private OblivionPspWorldCatalogResult? _catalog;
    private bool _disposed;
    private OblivionPspWorldInstall? _install;
    private IReadOnlyList<OblivionPspWorldZone>? _order;

    private OblivionPspZoneSource(OblivionPspWorldInstall install, OblivionPspPersistentStreamTable table)
    {
        _install = install;
        _table = table;
        Id = "bmt-oblivion-psp-zones-" + Guid.NewGuid().ToString("N");
        DisplayName = install.BuildLabel + " (zones)";
    }

    /// <inheritdoc />
    public string Id { get; }

    /// <inheritdoc />
    public string DisplayName { get; }

    /// <inheritdoc />
    public StringComparer PathComparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>The opened install.</summary>
    /// <exception cref="ObjectDisposedException">The source is disposed.</exception>
    internal OblivionPspWorldInstall Install => _install ?? throw new ObjectDisposedException(nameof(OblivionPspZoneSource));

    /// <summary>
    ///     Opens a zone container when the path holds an Oblivion PSP pack (see the type remarks), else answers null so the
    ///     caller keeps its other containers.
    /// </summary>
    /// <param name="path">A <c>GR.ARC</c> file, an extracted UMD tree (or a folder inside it) or a UMD image.</param>
    /// <returns>The source the caller owns and disposes, or null.</returns>
    /// <exception cref="InvalidDataException">The path holds a pack that passes the probe but does not parse.</exception>
    public static OblivionPspZoneSource? TryOpen(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var install = OblivionPspWorldInstall.TryOpen(Path.GetFullPath(path));
        return install is null ? null : new OblivionPspZoneSource(install, OblivionPspPersistentStreamTable.Retail);
    }

    /// <summary>Opens a zone container over a root whose pack a test's table recognizes.</summary>
    /// <param name="root">A <c>GR.ARC</c> file, a tree or a UMD image (<see cref="OblivionPspWorldInstall.Open" />).</param>
    /// <param name="table">The builds whose persistent stream lists are read.</param>
    /// <returns>The source the caller owns and disposes.</returns>
    internal static OblivionPspZoneSource Open(string root, OblivionPspPersistentStreamTable table)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentNullException.ThrowIfNull(table);
        return new OblivionPspZoneSource(OblivionPspWorldInstall.Open(Path.GetFullPath(root)), table);
    }

    /// <summary>The pack's catalog, built once (see the type remarks).</summary>
    /// <param name="cancellationToken">Cancels the build; a canceled build can be repeated.</param>
    /// <returns>The catalog.</returns>
    internal OblivionPspWorldCatalogResult Catalog(CancellationToken cancellationToken)
    {
        _gate.Wait(cancellationToken);
        try
        {
            return CatalogLocked(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Builds a zone's document, the one the 3D view draws (see the type remarks).</summary>
    /// <param name="entryPath">The zone's path as listed.</param>
    /// <param name="cancellationToken">Cancels the catalog build and the read.</param>
    /// <returns>The document and its geometry.</returns>
    /// <exception cref="FileNotFoundException">The path names no zone of this pack.</exception>
    /// <exception cref="NotSupportedException">The zone offers no view, or its entry exceeds the source's bound.</exception>
    internal OblivionPspZoneRead BuildModel(string entryPath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entryPath);
        _gate.Wait(cancellationToken);
        try
        {
            var catalog = CatalogLocked(cancellationToken);
            var zone = Find(entryPath);
            RequireBounded(zone);
            if (!zone.HasView)
            {
                throw new NotSupportedException("The Oblivion PSP zone '" + zone.EntryName + "' offers no 3D view: " +
                                                (zone.Refusal ?? "its world does not read") + ".");
            }

            var install = Install;
            var geometry = OblivionPspWorldSource.LoadGeometry(install, catalog, zone, cancellationToken);
            var document = OblivionPspWorldModelBuilder.Build(geometry,
                OblivionPspWorldSource.SourceIdentity(install, zone), cancellationToken);
            return new OblivionPspZoneRead(document, geometry);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<AssetEntry> EnumerateAsync(string? prefix = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        await Task.Run(() => Catalog(cancellationToken), cancellationToken).ConfigureAwait(false);
        var normalized = prefix is null ? null : AssetPath.Normalize(prefix);
        foreach (var zone in _order ?? [])
        {
            cancellationToken.ThrowIfCancellationRequested();
            var reference = new AssetReference(Id, zone.EntryName);
            if (normalized is null || AssetPath.IsWithin(reference.Path, normalized, PathComparer))
            {
                yield return new AssetEntry(reference, zone.Entry.Size, Provenance: Provenance(zone));
            }
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">The reference belongs to another source or carries an occurrence token.</exception>
    /// <exception cref="FileNotFoundException">The path names no zone.</exception>
    /// <exception cref="NotSupportedException">The zone's entry exceeds <see cref="MaximumZoneBytes" />.</exception>
    public async ValueTask<Stream> OpenReadAsync(AssetReference reference, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(reference.SourceId, Id, StringComparison.Ordinal) || reference.OccurrenceId is not null)
        {
            throw new ArgumentException("The reference was not issued by this zone source.", nameof(reference));
        }

        await Task.Run(() => Catalog(cancellationToken), cancellationToken).ConfigureAwait(false);
        var zone = Find(reference.Path);
        RequireBounded(zone);
        var install = Install;
        var bytes = await Task.Run(() => install.Read(zone.Entry), cancellationToken).ConfigureAwait(false);
        return new MemoryStream(bytes, writable: false);
    }

    /// <summary>Closes the install (and the image an image install holds); later calls are refused.</summary>
    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _disposed = true;
            _install?.Dispose();
            _install = null;
            _catalog = null;
            _order = null;
            _byPath = null;
        }
        finally
        {
            _gate.Release();
        }
    }

    private OblivionPspWorldCatalogResult CatalogLocked(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_catalog is { } cached)
        {
            return cached;
        }

        var built = OblivionPspWorldCatalogBuilder.Build(Install, 0, _table, cancellationToken);
        var order = new List<OblivionPspWorldZone>(built.Zones.Count);
        var byPath = new Dictionary<string, OblivionPspWorldZone>(PathComparer);
        foreach (var entry in built.Catalog.Entries)
        {
            if (OblivionPspWorldIds.TryParseZone(entry.Id, out var key) && built.Zones.TryGetValue(key, out var zone) &&
                byPath.TryAdd(new AssetReference(Id, zone.EntryName).Path, zone))
            {
                order.Add(zone);
            }
        }

        _order = order.AsReadOnly();
        _byPath = byPath;
        _catalog = built;
        return built;
    }

    private OblivionPspWorldZone Find(string path)
    {
        var normalized = AssetPath.Normalize(path);
        if (_byPath is null || !_byPath.TryGetValue(normalized, out var zone))
        {
            throw new FileNotFoundException("The path names no zone of this Oblivion PSP pack.", path);
        }

        return zone;
    }

    private static void RequireBounded(OblivionPspWorldZone zone)
    {
        if (zone.Entry.Size > MaximumZoneBytes)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"The Oblivion PSP zone '{zone.EntryName}' is {zone.Entry.Size} bytes, more than the scene reader's " +
                $"{MaximumZoneBytes}-byte bound."));
        }
    }

    private string Provenance(OblivionPspWorldZone zone)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"{Install.PackPath}|{OblivionPspWorldInstall.PackFileName} entry {zone.Entry.Index} at {zone.Entry.Offset}+{zone.Entry.Size}");
    }
}
