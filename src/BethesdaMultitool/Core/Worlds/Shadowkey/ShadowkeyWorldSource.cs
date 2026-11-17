using System.Diagnostics.CodeAnalysis;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Shadowkey;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Shadowkey;

/// <summary>
///     The Shadowkey adapter of the one world viewer (slice S6): the catalog of a Shadowkey application directory's zones,
///     and per zone its map document (the grid's rasters, structured placement, start, arrival, trigger and path markers,
///     legend, cell grid) and its scene document (the zone reader's geometry and one instance per created placement by
///     key, the start pose), sharing one frame (<see cref="ShadowkeyWorldFrame" />).
/// </summary>
/// <remarks>
///     <para>
///         <b>One decode path.</b> Every zone file is read by the BMT Shadowkey readers (<c>Core/Formats/Travels/Shadowkey</c>,
///         <see cref="ShadowkeyWorldZone" />); the rasters are the game-colored floor plan
///         (<c>ShadowkeyZoneFloorPlan</c>, reading the zone's <c>.sur</c>, <c>.ztx</c> and <c>.zlu</c>) and the classic 2D
///         pane's diagnostic layers (<c>ShadowkeyZoneLevel2DSource</c>); and 3D is the zone reader
///         <see cref="ShadowkeyZoneModelReader" />
///         (<c>bmt.shadowkey.zone</c>) over the zone's <c>.zmp</c> as an item of a folder source over the application
///         directory, its companions resolved by Shared's within-source resolver (the files beside it), exactly as
///         <c>mesh info &lt;zone&gt;.zmp</c> reads a zone (<c>BethesdaModelWorkflow.IsSiblingCompanionInput</c>), through
///         <see cref="ShadowkeyZoneModelReader.ReadGeometry(ModelSourceItem, ModelReadContext, ShadowkeyZoneLightRequest, CancellationToken)" />
///         (the terrain and the sky); each placement is the
///         Placement-shape document of its slot, skin and frame from the install's pack
///         (<see cref="ShadowkeyZoneComposition.SlotDocument(ShadowkeyModelPack, AssetReference, int, int, int, CancellationToken)" />),
///         by its key <see cref="ShadowkeyWorldIds.Slot" />, cached up to <see cref="SlotDocumentCacheCapacity" /> documents.
///     </para>
///     <para>
///         <b>Script state</b> (2026-10-28, docs/formats/shadowkey-6r51-script-state-20261028.md). A zone's
///         <see cref="ShadowkeyWorldZoneState" /> (its rows' Init state, its start, the arrivals into it and the loads its
///         trigger labels reach) is built once, on the zone's first map or scene load, from the install's scripts
///         (<see cref="ShadowkeyWorldScripts" />), its pack and <c>stringtable.eng</c>, and kept for the source's
///         generation: a reloaded install is a new source, so a new state (review D-3). The state also holds the effects
///         the zone's level script's Init creates; the install's <c>global.spr</c> is read for them once, and only when a
///         zone's Init holds a call that runs (<see cref="SpritePackRead" />). An effect's model key
///         (<see cref="ShadowkeyWorldIds.Billboard" />) resolves to the one-node billboard document of its creation slot
///         (<see cref="ShadowkeyBillboardDocuments.Build" />), cached up to <see cref="BillboardDocumentCacheCapacity" />
///         documents.
///     </para>
///     <para>
///         <b>Lifetime and threading.</b> <see cref="Open" /> touches nothing but the directory's existence;
///         <see cref="LoadCatalogAsync" /> reads every zone's small files once and builds the catalog once; both views of a
///         zone read those parsed tables back. Loads run one at a time on the thread pool and observe cancellation. The source
///         is immutable for its <see cref="CurrentGeneration" />; a host that reloads the install opens a new source with a
///         new generation.
///     </para>
///     <para>
///         <b>Palette light</b> (palette light adoption 7.3). While a publisher is attached
///         (<see cref="AttachPaletteLights" />: Explore &gt; Maps and the classic capture), a zone's geometry is read with
///         its terrain drawn by the program <see cref="ShadowkeyPaletteLightEnvironment.Program" /> chooses, and the
///         program's environment is published before the document naming it is returned; a source never attached reads the
///         light-row variants, as before.
///     </para>
///     <para>
///         <b>Shared host.</b> <see cref="ShadowkeyWorldDocumentSource" /> presents this source to Shared's
///         <c>WorldViewerHost</c>: <see cref="LoadMapAsync" /> returns the map document a <c>WorldMapPresentation</c>
///         wraps, and <see cref="LoadSceneAsync" /> the scene document a <c>WorldScenePresentation</c> wraps.
///     </para>
/// </remarks>
internal sealed class ShadowkeyWorldSource : IWorldCatalogSource, IAsyncDisposable
{
    // Never disposed: no wait handle is ever requested, and a waiter racing disposal must see ObjectDisposedException
    // from the disposed flag, not from the semaphore.
    private readonly SemaphoreSlim _gate = new(1, 1);
    private volatile ShadowkeyWorldCatalogResult? _catalog;
    private readonly Dictionary<string, ShadowkeyWorldZoneState> _states = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ModelDocument> _slotDocuments = new(StringComparer.Ordinal);
    private readonly Queue<string> _slotOrder = new();
    private readonly Dictionary<string, ModelDocument> _billboardDocuments = new(StringComparer.Ordinal);
    private readonly Queue<string> _billboardOrder = new();
    private readonly List<string> _installNotes = [];
    private bool _disposed;
    private ShadowkeyWorldInstall? _install;
    private volatile Action<ScenePaletteLightEnvironment>? _paletteLights;
    private ShadowkeyWorldScripts? _scripts;
    private ShadowkeyModelPack? _pack;
    private AssetReference? _packReference;
    private bool _packRead;
    private ShadowkeyStringTable? _strings;
    private bool _stringsRead;
    private ShadowkeySpritePack? _sprites;
    private bool _spritesRead;
    private string? _spritesUnavailable;
    private AssetReference? _spritesReference;

    private ShadowkeyWorldSource(string root, long generation)
    {
        Root = root;
        CurrentGeneration = generation;
        Content = new ShadowkeyWorldSceneContent(this);
    }

    /// <summary>The Shadowkey application directory (<c>system\apps\6R51</c>).</summary>
    public string Root { get; }

    /// <summary>
    ///     The most Placement-shape documents the source keeps (the oldest is dropped first). Retail needs 246 (slot, skin)
    ///     pairs plus 2 frame variants over all 21 zones.
    /// </summary>
    public const int SlotDocumentCacheCapacity = 512;

    /// <summary>
    ///     The most billboard documents the source keeps (the oldest is dropped first). Retail needs 9: five distinct sizes
    ///     in crypt1 and four in twilite.
    /// </summary>
    public const int BillboardDocumentCacheCapacity = 64;

    /// <summary>
    ///     The most pixels (width x height) of a sprite a billboard document is built from: 1,048,576. Retail's largest
    ///     sprite is 176 x 208 (36,608). A larger slot loads no document.
    /// </summary>
    public const int MaximumBillboardSpritePixels = 1024 * 1024;

    /// <inheritdoc />
    public long CurrentGeneration { get; }

    /// <summary>The provider every scene document of this source resolves its model key through.</summary>
    public IWorldSceneContentProvider Content { get; }

    /// <summary>Whether a palette light publisher is attached, so the zones' terrain draws a palette light program.</summary>
    internal bool DrawsPaletteLights => _paletteLights is not null;

    /// <summary>The built catalog with every entry's target, or null before <see cref="LoadCatalogAsync" /> completes.</summary>
    internal ShadowkeyWorldCatalogResult? CatalogResult => _catalog;

    /// <summary>
    ///     Whether the install's <c>global.spr</c> has been asked for: only a zone whose level script's Init holds a call
    ///     that runs reads it.
    /// </summary>
    internal bool SpritePackRead => _spritesRead;

    /// <summary>Opens a source over a Shadowkey application directory; nothing is read until the catalog loads.</summary>
    /// <param name="root">The directory holding <c>6R51.APP</c>, the zone files and the packs.</param>
    /// <param name="generation">The nonnegative source generation every entry and document carries.</param>
    /// <returns>The source, which the caller disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">The directory does not exist.</exception>
    public static ShadowkeyWorldSource Open(string root, long generation = 0)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        var full = Path.GetFullPath(root);
        if (!Directory.Exists(full))
        {
            throw new DirectoryNotFoundException("The Shadowkey application directory does not exist: " + root);
        }

        return new ShadowkeyWorldSource(full, generation);
    }

    /// <summary>
    ///     Attaches the palette light publisher (see the type remarks); the first attachment wins, so the registry a
    ///     source opened under keeps resolving its environments.
    /// </summary>
    /// <param name="publish">Registers one environment; thread-safe.</param>
    internal void AttachPaletteLights(Action<ScenePaletteLightEnvironment> publish)
    {
        ArgumentNullException.ThrowIfNull(publish);
        Interlocked.CompareExchange(ref _paletteLights, publish, null);
    }

    /// <inheritdoc />
    public async ValueTask<WorldCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
    {
        var result = await LoadCatalogResultAsync(cancellationToken).ConfigureAwait(false);
        return result.Catalog;
    }

    /// <summary>Builds the catalog once (see the type remarks) and returns it with every entry's target.</summary>
    /// <param name="cancellationToken">Cancels the build; a canceled build can be repeated.</param>
    /// <returns>The catalog result.</returns>
    internal async ValueTask<ShadowkeyWorldCatalogResult> LoadCatalogResultAsync(
        CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_catalog is { } cached)
            {
                return cached;
            }

            var built = await Task.Run(() =>
            {
                var install = _install ??= ShadowkeyWorldInstall.Open(Root);
                return ShadowkeyWorldCatalogBuilder.Build(install, CurrentGeneration, cancellationToken);
            }, cancellationToken).ConfigureAwait(false);
            _catalog = built;
            return built;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>What an entry of the loaded catalog opens, or why it opens nothing.</summary>
    /// <param name="entryId">The entry identity.</param>
    /// <param name="target">The target when the entry is in the loaded catalog.</param>
    /// <returns>False before the catalog loads, or for an identity it does not hold.</returns>
    public bool TryGetTarget(string entryId, [NotNullWhen(true)] out ShadowkeyWorldTarget? target)
    {
        ArgumentNullException.ThrowIfNull(entryId);
        target = null;
        return _catalog is { } catalog && catalog.Targets.TryGetValue(entryId, out target);
    }

    /// <summary>Loads the map of an entry of the loaded catalog.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The map, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    public async ValueTask<ShadowkeyWorldMapResult?> LoadMapAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var zone = Resolve(entry, WorldCapabilities.Map2D);
        if (zone is null)
        {
            return null;
        }

        var install = _install ?? throw new InvalidOperationException("The Shadowkey world catalog has not been loaded.");
        return await RunAsync(
            token => ShadowkeyWorldMapBuilder.Build(zone, State(zone, token), install, this, CurrentGeneration, token),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Loads the scene of an entry of the loaded catalog; its geometry loads later, through <see cref="Content" />.
    /// </summary>
    /// <param name="entry">The entry.</param>
    /// <param name="cancellationToken">Cancels the load.</param>
    /// <returns>The scene, or null when the entry offers none.</returns>
    /// <exception cref="ArgumentException">The entry is stale or not in the loaded catalog.</exception>
    public async ValueTask<ShadowkeyWorldSceneResult?> LoadSceneAsync(WorldEntry entry,
        CancellationToken cancellationToken = default)
    {
        var zone = Resolve(entry, WorldCapabilities.Scene3D);
        if (zone is null)
        {
            return null;
        }

        return await RunAsync(token => ShadowkeyWorldSceneBuilder.Build(zone, State(zone, token), Content),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     Builds the model document a scene's model key names: for a zone identity the zone's geometry by the zone reader
    ///     (<see cref="ShadowkeyZoneModelReader.ReadGeometry(ModelSourceItem, ModelReadContext, ShadowkeyZoneLightRequest, CancellationToken)" />,
    ///     with decoded textures, <see cref="ModelReadPurpose.Preview" />),
    ///     for a slot key (<see cref="ShadowkeyWorldIds.TryParseSlot" />) the Placement-shape document of that slot, skin and
    ///     frame from the install's pack, for a billboard key (<see cref="ShadowkeyWorldIds.TryParseBillboard" />) the
    ///     one-node billboard document of that <c>global.spr</c> slot, size and blend.
    /// </summary>
    /// <param name="modelKey">A zone identity, a slot key or a billboard key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    ///     The model, or null for a key the loaded catalog does not hold as a zone with a 3D view, or a slot the pack does not
    ///     hold, or a skin or frame past its record, or a sprite slot <c>global.spr</c> does not hold, that is empty or that
    ///     is past the pixel bound.
    /// </returns>
    internal async ValueTask<ModelDocument?> LoadModelAsync(string modelKey, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelKey);
        if (_catalog is not { } catalog)
        {
            return null;
        }

        if (ShadowkeyWorldIds.TryParseSlot(modelKey, out var slot, out var skin, out var frame))
        {
            return await RunAsync(token => SlotModel(modelKey, slot, skin, frame, token), cancellationToken)
                .ConfigureAwait(false);
        }

        if (ShadowkeyWorldIds.TryParseBillboard(modelKey, out var spriteSlot, out var halfWidth, out var halfHeight,
                out var blend))
        {
            return await RunAsync(token => BillboardModel(modelKey, spriteSlot, halfWidth, halfHeight, blend, token),
                cancellationToken).ConfigureAwait(false);
        }

        if (!ShadowkeyWorldIds.TryParseZone(modelKey, out var key) || !catalog.Zones.TryGetValue(key, out var zone) ||
            !zone.HasScene)
        {
            return null;
        }

        return await RunTaskAsync(token => ReadModelAsync(zone, token), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    ///     The script state of a zone (see the type remarks), built on first need; the caller holds the gate (every load
    ///     runs under it).
    /// </summary>
    /// <param name="zone">The zone, which shows a map.</param>
    /// <param name="cancellationToken">Cancels the first build.</param>
    /// <returns>The state.</returns>
    internal ShadowkeyWorldZoneState State(ShadowkeyWorldZone zone, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (_states.TryGetValue(zone.Key, out var cached))
        {
            return cached;
        }

        var install = _install ?? throw new InvalidOperationException("The Shadowkey world catalog has not been loaded.");
        _scripts ??= new ShadowkeyWorldScripts(install);
        var pack = Pack(install);
        var strings = Strings(install);
        var notes = _installNotes.Concat(install.ScriptNotes).Concat(_scripts.Notes).ToList().AsReadOnly();
        var state = ShadowkeyWorldZoneState.Build(zone, pack, _scripts, strings, notes, () => Sprites(install),
            cancellationToken);
        _states[zone.Key] = state;
        return state;
    }

    /// <summary>The install's model pack, parsed once; null when the install holds none or it does not read (noted).</summary>
    private ShadowkeyModelPack? Pack(ShadowkeyWorldInstall install)
    {
        if (_packRead)
        {
            return _pack;
        }

        _packRead = true;
        try
        {
            var index = install.Read(ShadowkeyWorldInstall.PackIndexFileName);
            var huge = install.Read(ShadowkeyWorldInstall.PackFileName);
            if (index is null || huge is null)
            {
                _installNotes.Add("the install holds no " + ShadowkeyWorldInstall.PackIndexFileName + " and " +
                                  ShadowkeyWorldInstall.PackFileName + "; no placement state resolves a mesh");
                return null;
            }

            var names = install.Read("models.txt");
            _pack = ShadowkeyModelPack.Parse(index, huge, names is null ? null : Encoding.Latin1.GetString(names),
                ShadowkeyWorldInstall.PackFileName);
            var folder = new FolderAssetSource(Root);
            try
            {
                _packReference = new AssetReference(folder.Id,
                    Path.GetFileName(install.Find(ShadowkeyWorldInstall.PackFileName)) ?? ShadowkeyWorldInstall.PackFileName);
            }
            finally
            {
                folder.DisposeAsync().AsTask().GetAwaiter().GetResult();
            }
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            _installNotes.Add(ShadowkeyWorldInstall.PackFileName + " does not read: " + error.Message);
            _pack = null;
        }

        return _pack;
    }

    /// <summary>The install's <c>stringtable.eng</c> (owner call O6), parsed once; null when absent or unreadable (noted).</summary>
    private ShadowkeyStringTable? Strings(ShadowkeyWorldInstall install)
    {
        if (_stringsRead)
        {
            return _strings;
        }

        _stringsRead = true;
        try
        {
            if (install.Read(ShadowkeyZoneSet.StringTableFileName) is { } bytes)
            {
                _strings = ShadowkeyStringTable.Parse(bytes, ShadowkeyZoneSet.StringTableFileName);
            }
            else
            {
                _installNotes.Add("the install holds no " + ShadowkeyZoneSet.StringTableFileName + "; no in-game name is read");
            }
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            _installNotes.Add(ShadowkeyZoneSet.StringTableFileName + " does not read: " + error.Message);
        }

        return _strings;
    }

    /// <summary>
    ///     The install's <c>global.spr</c>, parsed once on first need, or null with why (absent, or it does not read); the
    ///     reason goes to the effects it leaves unresolved, not to the install notes.
    /// </summary>
    private (ShadowkeySpritePack? Pack, string? Unavailable) Sprites(ShadowkeyWorldInstall install)
    {
        if (_spritesRead)
        {
            return (_sprites, _spritesUnavailable);
        }

        _spritesRead = true;
        try
        {
            if (install.Read(ShadowkeyWorldInstall.SpritePackFileName) is { } bytes)
            {
                _sprites = ShadowkeySpritePack.Parse(bytes, ShadowkeyWorldInstall.SpritePackFileName);
                var folder = new FolderAssetSource(Root);
                try
                {
                    _spritesReference = new AssetReference(folder.Id,
                        Path.GetFileName(install.Find(ShadowkeyWorldInstall.SpritePackFileName)) ??
                        ShadowkeyWorldInstall.SpritePackFileName);
                }
                finally
                {
                    folder.DisposeAsync().AsTask().GetAwaiter().GetResult();
                }
            }
            else
            {
                _spritesUnavailable = "the install holds no " + ShadowkeyWorldInstall.SpritePackFileName;
            }
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            _sprites = null;
            _spritesUnavailable = ShadowkeyWorldInstall.SpritePackFileName + " does not read: " + error.Message;
        }

        return (_sprites, _spritesUnavailable);
    }

    /// <summary>
    ///     The cached billboard document of a billboard key, or null when the install holds no readable <c>global.spr</c>
    ///     or the slot is outside it, empty, unreadable, of no size or of more than
    ///     <see cref="MaximumBillboardSpritePixels" /> pixels (see <see cref="LoadModelAsync" />).
    /// </summary>
    private ModelDocument? BillboardModel(string key, int slot, int halfWidth, int halfHeight,
        ShadowkeyBillboardBlend blend, CancellationToken cancellationToken)
    {
        if (_billboardDocuments.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var install = _install ?? throw new InvalidOperationException("The Shadowkey world catalog has not been loaded.");
        if (Sprites(install).Pack is not { } pack || slot >= pack.Count)
        {
            return null;
        }

        ShadowkeySprite? sprite;
        try
        {
            sprite = pack.GetSprite(slot);
        }
        catch (InvalidDataException)
        {
            return null;
        }

        if (sprite is null || sprite.Width == 0 || sprite.Height == 0 ||
            (long)sprite.Width * sprite.Height > MaximumBillboardSpritePixels)
        {
            return null;
        }

        var document = ShadowkeyBillboardDocuments.Build(sprite, _spritesReference, pack.GetEntryOffset(slot),
            pack.GetEntryBytes(slot).Span, halfWidth, halfHeight, blend, declareLayerSet: true, cancellationToken);
        if (_billboardDocuments.Count >= BillboardDocumentCacheCapacity && _billboardOrder.TryDequeue(out var oldest))
        {
            _billboardDocuments.Remove(oldest);
        }

        _billboardDocuments[key] = document;
        _billboardOrder.Enqueue(key);
        return document;
    }

    /// <summary>The cached Placement-shape document of a slot key, or null (see <see cref="LoadModelAsync" />).</summary>
    private ModelDocument? SlotModel(string key, int slot, int skin, int frame, CancellationToken cancellationToken)
    {
        if (_slotDocuments.TryGetValue(key, out var cached))
        {
            return cached;
        }

        var install = _install ?? throw new InvalidOperationException("The Shadowkey world catalog has not been loaded.");
        if (Pack(install) is not { } pack || _packReference is not { } reference || slot >= pack.Count ||
            pack.Entries[slot].IsEmpty || pack.GetMesh(slot) is not { } mesh || skin >= mesh.Textures.Skins.Count ||
            frame >= Math.Max(mesh.FrameCount, 1))
        {
            return null;
        }

        var document = ShadowkeyZoneComposition.SlotDocument(pack, reference, slot, skin, frame, cancellationToken);
        if (_slotDocuments.Count >= SlotDocumentCacheCapacity && _slotOrder.TryDequeue(out var oldest))
        {
            _slotDocuments.Remove(oldest);
        }

        _slotDocuments[key] = document;
        _slotOrder.Enqueue(key);
        return document;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _disposed = true;
        }
        finally
        {
            _gate.Release();
        }
    }

    private ShadowkeyWorldZone? Resolve(WorldEntry entry, WorldCapabilities capability)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (entry.SourceGeneration != CurrentGeneration)
        {
            throw new ArgumentException("The entry belongs to another source generation.", nameof(entry));
        }

        if (!TryGetTarget(entry.Id, out var target))
        {
            throw new ArgumentException("The entry is not part of this source's loaded catalog.", nameof(entry));
        }

        return (entry.Capabilities & capability) == 0 ? null : target.Zone;
    }

    private async ValueTask<T> RunAsync<T>(Func<CancellationToken, T> work, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return await Task.Run(() => work(cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async ValueTask<T> RunTaskAsync<T>(Func<CancellationToken, Task<T>> work,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return await Task.Run(() => work(cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    ///     Reads one zone's geometry for a scene (<see cref="ReadGeometryAsync" />), its terrain drawn by the program
    ///     <see cref="ShadowkeyPaletteLightEnvironment.Request" /> asks for while a publisher is attached, whose environment
    ///     is published before the document naming it is returned.
    /// </summary>
    private async Task<ModelDocument> ReadModelAsync(ShadowkeyWorldZone zone, CancellationToken cancellationToken)
    {
        var publish = _paletteLights;
        var geometry = await ReadGeometryAsync(zone, publish is null ? null : ShadowkeyPaletteLightEnvironment.Request(),
            cancellationToken).ConfigureAwait(false);
        if (geometry.Environment is { } environment)
        {
            publish?.Invoke(environment);
        }

        return geometry.Document;
    }

    /// <summary>
    ///     Reads one zone's geometry through the zone reader
    ///     (<see cref="ShadowkeyZoneModelReader.ReadGeometry(ModelSourceItem, ModelReadContext, ShadowkeyZoneLightRequest, CancellationToken)" />):
    ///     the zone's <c>.zmp</c> as the item of a folder source over the application directory, Shared's within-source
    ///     companion resolution (the <c>.zmp</c>'s siblings), and a fresh cache scope, its terrain drawn by
    ///     <paramref name="light" />'s program or, with none, by the light-row variants. Publishes nothing; the scene path
    ///     calls it through <see cref="LoadModelAsync" />'s one-at-a-time gate, and the retail tests call it directly to
    ///     read one zone under both programs.
    /// </summary>
    /// <param name="zone">A catalog zone with a 3D view.</param>
    /// <param name="light">The palette light request, or null for the variants.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The geometry and, when its terrain is programmed, the environment.</returns>
    /// <exception cref="InvalidOperationException">The catalog has not been loaded, or the zone has no grid file.</exception>
    internal async Task<ShadowkeyZoneGeometry> ReadGeometryAsync(ShadowkeyWorldZone zone,
        ShadowkeyZoneLightRequest? light, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var install = _install ?? throw new InvalidOperationException("The Shadowkey world catalog has not been loaded.");
        var name = zone.GridFileName ?? throw new InvalidOperationException("The zone has no grid file.");
        var path = install.Find(name) ?? throw new FileNotFoundException("The install no longer holds " + name + ".");
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        var folder = new FolderAssetSource(Root);
        await using (folder.ConfigureAwait(false))
        {
            var entry = new AssetEntry(new AssetReference(folder.Id, Path.GetFileName(path)), bytes.Length,
                Provenance: path);
            var item = new ModelSourceItem(folder, entry);
            var cache = BethesdaModelRegistration.CreateCache();
            try
            {
                using var input = new MemoryStream(bytes, false);
                var context = new ModelReadContext(item, input, cache, ModelNativeDetail.Metadata, null, null,
                    ModelReadPurpose.Preview);
                return ShadowkeyZoneModelReader.ReadGeometry(item, context, light, cancellationToken);
            }
            finally
            {
                await cache.DisposeAsync().ConfigureAwait(false);
            }
        }
    }
}
