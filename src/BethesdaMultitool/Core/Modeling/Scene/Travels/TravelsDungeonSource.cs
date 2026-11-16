using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Travels;

/// <summary>
///     A Stormhold or Dawnstar install seen as a container of MAPS (travels-export): one entry per map of the install's
///     world catalog (the hub and the 36 dungeons of <c>geomin.dat</c>), at the catalog's own id
///     <c>travels/dungeon/&lt;n&gt;</c>, so <c>scene info &lt;JAR&gt; -e travels/dungeon/2</c> and
///     <c>scene convert &lt;folder&gt; --all</c> address maps. The scene shell opens it for the MIDlet JAR or the folder
///     it was unpacked into, recognized by the install markers (<see cref="ClassicGameLocator" />), never by the name.
/// </summary>
/// <remarks>
///     <para>
///         <b>Entries.</b> One per map of the catalog, in id order, at the catalog id; the layout entry
///         (<c>travels/dungeons</c>) is not listed. A map without a 3D view (the install's view pictures do not read) or
///         without cells (the generator refused it) is listed, and its read is refused with the catalog's reason, as the
///         Oblivion PSP zone source lists a zone without a view. <see cref="PathComparer" /> ignores case.
///     </para>
///     <para>
///         <b>Bytes.</b> No file of either game holds a map: an entry's bytes are the
///         <see cref="TravelsDungeonSceneFormat.CellsMagic" /> record of its generated cells
///         (<see cref="TravelsDungeonSceneFormat.Cells" />), taken from the same interiors the model is built from, so the
///         probe and the census read real content and the reader can check the model's digest against them.
///     </para>
///     <para>
///         <b>One document.</b> <see cref="BuildModelAsync" /> returns the world source's
///         <see cref="TravelsWorldSource.LoadModelAsync" /> for the map's plain key: the map's own document,
///         which Explore > Maps draws as it stands where no neighbor is shown and, beside its neighbors, with
///         its open-edge faces left out (a variant under <see cref="TravelsWorldIds.OpenMap" />, which no export
///         reads); built once and cached per source. No second way to build it exists.
///     </para>
///     <para>
///         <b>Lifetime.</b> The catalog and the cells are built on first use under one gate, and a canceled build can be
///         repeated. References carry no occurrence token, and a reference from another source is refused. Disposing the
///         source disposes its world source.
///     </para>
/// </remarks>
internal sealed class TravelsDungeonSource : IAssetSource
{
    /// <summary>The largest entry the source serves and the reader reads: 4,096 bytes (a dungeon's is 1,261).</summary>
    public const int MaximumEntryBytes = 4096;

    // Never disposed: a waiter racing disposal must see ObjectDisposedException from the flag, as the world source
    // does.
    [SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed",
        Justification = "The managed-only gate remains available to disposal-racing waiters; AvailableWaitHandle is never requested.")]
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly TravelsWorldSource _world;
    private Dictionary<string, MapEntry>? _byPath;
    private bool _disposed;
    private IReadOnlyList<MapEntry>? _order;

    private TravelsDungeonSource(TravelsWorldSource world)
    {
        _world = world;
        Id = "bmt-travels-maps-" + Guid.NewGuid().ToString("N");
        DisplayName = Path.GetFileName(Path.TrimEndingDirectorySeparator(world.Root)) + " (maps)";
    }

    /// <inheritdoc />
    public string Id { get; }

    /// <inheritdoc />
    public string DisplayName { get; }

    /// <inheritdoc />
    public StringComparer PathComparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>The game.</summary>
    public TravelsWorldGame Game => _world.Game;

    /// <summary>The install: the JAR's full path, or the full path of the folder it was unpacked into.</summary>
    public string Root => _world.Root;

    /// <summary>
    ///     Opens a map container when the path is a Stormhold or Dawnstar install (see the type remarks), else answers
    ///     null so the caller keeps its other containers. Nothing but the detection is read.
    /// </summary>
    /// <param name="path">A MIDlet JAR or the folder it was unpacked into.</param>
    /// <returns>The source the caller owns and disposes, or null.</returns>
    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
        Justification = "The returned container owns the unloaded world source and disposes it from DisposeAsync.")]
    public static TravelsDungeonSource? TryOpen(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var full = Path.GetFullPath(path);
        return Detect(full) is { } game ? new TravelsDungeonSource(TravelsWorldSource.Open(game, full)) : null;
    }

    /// <summary>Whether a file is a Stormhold or Dawnstar MIDlet JAR, by its install markers.</summary>
    /// <param name="fullPath">The file's full path.</param>
    /// <returns>True for such a JAR.</returns>
    public static bool IsInstallFile(string fullPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        return File.Exists(fullPath) && Detect(fullPath) is not null;
    }

    /// <summary>Whether a directory is the folder a Stormhold or Dawnstar JAR was unpacked into (its markers).</summary>
    /// <param name="fullPath">The directory's full path.</param>
    /// <returns>True for such a folder.</returns>
    public static bool IsInstallDirectory(string fullPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        return Directory.Exists(fullPath) && Detect(fullPath) is not null;
    }

    /// <summary>
    ///     Refuses an entry the scene commands do not name a map by (travels-export: one spelling,
    ///     <c>travels/dungeon/&lt;n&gt;</c>, as the map commands and <c>render classic-world</c> spell it).
    /// </summary>
    /// <param name="entry">The <c>--entry</c> value; it is normalized as the workflow normalizes it.</param>
    /// <param name="cancellationToken">Cancels the catalog build.</param>
    /// <returns>A task that completes when the entry names a listed map.</returns>
    /// <exception cref="SceneUsageException">
    ///     The entry does not start with <c>travels/dungeon/</c> (ignoring case); the message names the right spelling.
    /// </exception>
    /// <exception cref="FileNotFoundException">
    ///     The entry starts with <c>travels/dungeon/</c> but names no listed map.
    /// </exception>
    /// <exception cref="InvalidDataException">The install's maps do not open.</exception>
    internal async ValueTask RequireEntryAsync(string entry, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entry);
        var maps = await MapsAsync(cancellationToken).ConfigureAwait(false);
        var wanted = AssetPath.Normalize(entry.Replace('\\', '/'));
        var byPath = _byPath ?? throw new ObjectDisposedException(nameof(TravelsDungeonSource));
        if (byPath.ContainsKey(wanted))
        {
            return;
        }

        // The full catalog paths, travels/dungeon/1 and travels/dungeon/37: the world interiors hold 37 maps always.
        var first = maps[0].Path;
        var last = maps[^1].Path;
        var culture = CultureInfo.InvariantCulture;
        if (wanted.StartsWith(TravelsWorldIds.MapPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new FileNotFoundException(string.Create(culture,
                $"The {Game.Title} install has no map '{wanted}': its maps are {first} to {last}."), Root);
        }

        var slash = wanted.LastIndexOf('/');
        var tail = slash >= 0 ? wanted[(slash + 1)..] : wanted;
        string? suggested = null;
        if (int.TryParse(tail, NumberStyles.None, culture, out var id) && id >= 1 &&
            byPath.ContainsKey(TravelsWorldIds.Map(id)))
        {
            suggested = TravelsWorldIds.Map(id);
        }

        var text = string.Create(culture,
            $"{Game.Title} maps are named {first} to {last} in the scene commands, " +
            $"as in classic map export and render classic-world; '{wanted}' is not such a name");
        if (suggested is not null)
        {
            text += string.Create(culture, $" (use -e {suggested})");
        }

        throw new SceneUsageException(text + ".");
    }

    /// <summary>Builds a map's document, the one Explore > Maps draws (see the type remarks).</summary>
    /// <param name="entryPath">The map's path as listed.</param>
    /// <param name="cancellationToken">Cancels the catalog build and the model build.</param>
    /// <returns>The document.</returns>
    /// <exception cref="FileNotFoundException">The path names no map of this install.</exception>
    /// <exception cref="NotSupportedException">
    ///     The map offers no 3D model (the install's view pictures do not read).
    /// </exception>
    /// <exception cref="InvalidDataException">
    ///     A map has no interior, or the pictures do not cut (passed through from the world source).
    /// </exception>
    internal async ValueTask<ModelDocument> BuildModelAsync(string entryPath, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entryPath);
        await MapsAsync(cancellationToken).ConfigureAwait(false);
        var map = Find(entryPath);
        var culture = CultureInfo.InvariantCulture;
        if (!map.HasScene3D)
        {
            throw new NotSupportedException(string.Create(culture,
                $"The {Game.Title} map {map.Path} offers no 3D model: its catalog entry says the install's view " +
                $"pictures do not read ({map.Detail})."));
        }

        // The catalog's own id, never the typed spelling: the world source's key parse is ordinal.
        return await _world.LoadModelAsync(map.Path, cancellationToken).ConfigureAwait(false) ??
               throw new NotSupportedException(string.Create(culture,
                   $"The {Game.Title} map {map.Path} offers no 3D model."));
    }

    /// <inheritdoc />
    public async IAsyncEnumerable<AssetEntry> EnumerateAsync(string? prefix = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        var maps = await MapsAsync(cancellationToken).ConfigureAwait(false);
        var normalized = prefix is null ? null : AssetPath.Normalize(prefix);
        foreach (var map in maps)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var reference = new AssetReference(Id, map.Path);
            if (normalized is null || AssetPath.IsWithin(reference.Path, normalized, PathComparer))
            {
                yield return new AssetEntry(reference, map.Bytes.Length, Provenance: map.Provenance);
            }
        }
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentException">
    ///     The reference belongs to another source or carries an occurrence token.
    /// </exception>
    /// <exception cref="FileNotFoundException">The path names no map.</exception>
    public async ValueTask<Stream> OpenReadAsync(AssetReference reference,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(reference.SourceId, Id, StringComparison.Ordinal) || reference.OccurrenceId is not null)
        {
            throw new ArgumentException("The reference was not issued by this map source.", nameof(reference));
        }

        await MapsAsync(cancellationToken).ConfigureAwait(false);
        var map = Find(reference.Path);
        return new MemoryStream(map.Bytes, writable: false);
    }

    /// <summary>Drops the maps and disposes the world source; later calls are refused.</summary>
    /// <returns>A task that completes when the world source is disposed.</returns>
    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _disposed = true;
            _order = null;
            _byPath = null;
        }
        finally
        {
            _gate.Release();
        }

        await _world.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>The game an install path holds, by the install markers the CLI recognizes, or null.</summary>
    private static TravelsWorldGame? Detect(string fullPath)
    {
        GameProfile? profile = null;
        if (Directory.Exists(fullPath))
        {
            profile = ClassicGameLocator.DetectFromDirectory(fullPath);
        }
        else if (File.Exists(fullPath))
        {
            profile = ClassicGameLocator.DetectFromArchive(fullPath);
        }

        return profile is { Game: BethesdaGame.Stormhold or BethesdaGame.Dawnstar }
            ? TravelsWorldGame.For(profile.Game)
            : null;
    }

    /// <summary>
    ///     The maps in catalog order with their cells, built once under the gate from the catalog and the layout map's
    ///     interiors (the same object the model load builds from).
    /// </summary>
    private async ValueTask<IReadOnlyList<MapEntry>> MapsAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_order is { } built)
            {
                return built;
            }

            var catalog = await _world.LoadCatalogResultAsync(cancellationToken).ConfigureAwait(false);
            if (!catalog.Catalog.TryGetEntry(TravelsWorldIds.Layout, out var layout) ||
                catalog.Layout is not { IsPlaced: true } || !layout.HasMap2D)
            {
                throw Unopened(layout?.UnavailableReason);
            }

            var map = await _world.LoadMapAsync(layout, cancellationToken).ConfigureAwait(false) ??
                      throw Unopened(layout.UnavailableReason);
            var list = new List<MapEntry>(map.Interiors.Maps.Count);
            var byPath = new Dictionary<string, MapEntry>(PathComparer);
            foreach (var entry in catalog.Catalog.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!TryParseMapId(entry.Id, out var id))
                {
                    continue;
                }

                var interior = map.Interiors.Map(id);
                var bytes = TravelsDungeonSceneFormat.Cells(Game.Game, id, interior.Grid);
                var provenance = Provenance(id, entry.Label, interior.Grid?.Size, interior.Provenance.Refusal);
                var mapEntry = new MapEntry(entry.Id, id, entry.Label, entry.HasScene3D, entry.Detail ?? string.Empty,
                    bytes, provenance);
                if (byPath.TryAdd(AssetPath.Normalize(entry.Id), mapEntry))
                {
                    list.Add(mapEntry);
                }
            }

            _order = list.AsReadOnly();
            _byPath = byPath;
            return _order;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The listed map of a path.</summary>
    private MapEntry Find(string path)
    {
        var normalized = AssetPath.Normalize(path);
        if (_byPath is null || !_byPath.TryGetValue(normalized, out var map))
        {
            throw new FileNotFoundException("The path names no map of this Stormhold or Dawnstar install.", path);
        }

        return map;
    }

    /// <summary>The refusal of an install whose map tables do not read or whose layout does not place.</summary>
    private InvalidDataException Unopened(string? reason)
    {
        var text = (reason ?? "the map tables do not read").TrimEnd('.');
        return new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
            $"The {Game.Title} install's maps do not open: {text}."));
    }

    /// <summary>A map entry's provenance: the install, the geomin.dat row, and how its cells were made.</summary>
    private string Provenance(int id, string label, int? size, string? refusal)
    {
        var culture = CultureInfo.InvariantCulture;
        if (size is { } cells)
        {
            return string.Create(culture,
                $"{Root}|geomin.dat row {id}|{Game.Title} map {id} ({label}), {cells} x {cells} cells " +
                $"generated as the game generates them; no file holds them");
        }

        return string.Create(culture,
            $"{Root}|geomin.dat row {id}|{Game.Title} map {id} ({label}), not generated: {refusal}");
    }

    /// <summary>The map id of a map entry's identity (<c>travels/dungeon/N</c>), or false (the layout).</summary>
    private static bool TryParseMapId(string id, out int mapId)
    {
        mapId = 0;
        return id.StartsWith(TravelsWorldIds.MapPrefix, StringComparison.Ordinal) &&
               int.TryParse(id.AsSpan(TravelsWorldIds.MapPrefix.Length), NumberStyles.None,
                   CultureInfo.InvariantCulture, out mapId) && mapId >= 1;
    }

    /// <summary>One listed map.</summary>
    /// <param name="Path">The catalog id, the entry's path.</param>
    /// <param name="Id">The 1-based map id.</param>
    /// <param name="Label">The catalog label.</param>
    /// <param name="HasScene3D">Whether the catalog entry offers a 3D view.</param>
    /// <param name="Detail">The catalog entry's detail (empty when it has none).</param>
    /// <param name="Bytes">The entry's bytes: the cells record.</param>
    /// <param name="Provenance">The entry's provenance.</param>
    private sealed record MapEntry(string Path, int Id, string Label, bool HasScene3D, string Detail, byte[] Bytes,
        string Provenance);
}
