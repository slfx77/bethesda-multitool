using System.Diagnostics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Worlds.Travels;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Worlds;
using Slfx77.Multitool.WinUI.Direct3D12;
using Slfx77.Multitool.WinUI.Direct3D12.Scenes;
using Slfx77.Multitool.WinUI.Direct3D12.Worlds;
using Slfx77.Multitool.WinUI.Worlds;

namespace BethesdaMultitool;

/// <summary>
///     Explore &gt; Maps for a classic source whose game has a registered world adapter (slice S5 of the one world viewer;
///     Arena, Daggerfall, Battlespire, Redguard, Shadowkey, Brotherhood of Steel, Oblivion PSP, Fallout 1 and 2, Fallout
///     Tactics, Stormhold, Dawnstar and Oblivion mobile, see <see cref="ClassicWorldAdapters" />): the Shared
///     <see cref="WorldViewerHost" /> with the source's catalog, its 2D maps and, for a 3D game, its scenes through the
///     shared default presenter. Every other source keeps the classic 2D map pane.
/// </summary>
/// <remarks>
///     <para>
///         <b>Lifetimes.</b> The host is created the first time Maps shows such a source and is kept for later ones. A
///         source's <see cref="ClassicWorldSource" /> is created when the Explore source attaches, reads nothing then, and is
///         handed to the host the first time Maps shows it, so opening an install never pays for a catalog nobody looks at.
///         The host loads on the thread pool and reports every failure in its own status line. Closing the Explore source
///         clears the host, which cancels its loads, and then disposes the world source, releasing its files before the next
///         source attaches. Each attached source gets a new generation, so nothing loaded for an earlier one is shown.
///     </para>
///     <para>
///         <b>Native resources.</b> The 3D presenter borrows the window's <see cref="Direct3D12Graphics" />
///         (<see cref="EnableScenes" />); a two-dimensional game gets no presenter at all
///         (<see cref="ClassicWorldSource.OffersScenes" />). <see cref="NativeResourcesRetired" /> is false from the host's
///         creation until <see cref="DisposeAsync" /> has awaited the host, which awaits its presenter's native retirement,
///         and the window keeps its graphics until then.
///     </para>
///     <para>
///         <b>Default-off layer sets.</b> A source's adapter may name layer sets its scenes open with turned off
///         (<see cref="ClassicWorldSource.HiddenLayerSets" />: a Brotherhood of Steel level's collision terraces). A new
///         presenter is created with them turned off; the presenter an earlier source created is told to turn them off when
///         the source opens. Either way the viewer's Layers settings can turn them on again.
///     </para>
///     <para>
///         <b>Palette lights.</b> The presenter's draw route factory is Shared's palette light route factory over the
///         pane's one <see cref="ClassicPaletteLightRegistry" />, for EVERY source, lit or not: the presenter is built once,
///         from the first source that opens a scene, and its options are fixed then, so a factory set only for lit sources
///         would depend on the order the sources are opened (a lit source shown after an unlit one would fail pose
///         admission). Each source is opened over that registry (<see cref="ClassicWorldAdapters.TryOpen" />) and retires
///         its generation's environments when it is disposed; a document without programs gets an empty route, which draws
///         every primitive on the stock path.
///     </para>
///     <para>
///         <b>Assets.</b> A map file selected in Assets (an Arena .MIF or .RMD) opens its catalog entry the next time Maps
///         shows, as the classic pane followed the Assets selection, but only when the shown catalog lists it, so a file
///         whose name only looks like an entry (an Oblivion PSP pack member that is no zone) never disturbs Maps; an entry
///         chosen in the catalog stays until then. Open in Map Viewer (<see cref="OpenEntry" />) is an explicit request,
///         applied with its view: 3D first, and the map when the 3D scene cannot be shown.
///     </para>
///     <para>
///         <b>Height colors.</b> For a game whose height layer streams (<see cref="TopDownHeightLook.IsOfferedFor" />:
///         Brotherhood of Steel) the pane is the host's panel provider and puts a "Height colors" dropdown
///         (<see cref="ClassicHeightColorsPanel" />) in the side panel's Settings for a map. The choice lives in the pane
///         for the app's run (owner call O-3: every entry, view and source, Gray at each start, never saved); it is applied
///         to every map document the host installs (<see cref="TopDownHeightLook.ApplyTo" />), and choosing one also shows
///         the Height layer (owner call O-2).
///     </para>
///     <para>
///         <b>Game screen.</b> For a Stormhold or Dawnstar map in 3D
///         (<see cref="TravelsScreenFollower.IsOfferedFor" />) the side panel's Settings also shows the game's screen
///         as classic screen export rebuilds it from the game's rules, for the cell the 3D eye stands in
///         (<see cref="ClassicGameScreenPanel" />): one panel reused for every entry, cleared when the source closes.
///     </para>
///     <para>
///         <b>Catalog for Assets.</b> The Assets pane asks whether a file is a listed entry before Maps has ever shown
///         (<see cref="Catalog" />, <see cref="EnsureCatalog" />): the first such question of a source starts ONE catalog
///         load on the thread pool, which the source caches, so the host's own load later returns the same catalog.
///         <see cref="CatalogChanged" /> says when a catalog arrives, from either load. Closing the source or disposing the
///         pane cancels that load and awaits it before the source is disposed.
///     </para>
///     Use on the UI thread.
/// </remarks>
internal sealed class ClassicWorldMapPane : IAsyncDisposable, IWorldViewerPanelProvider
{
    /// <summary>Every attached source's palette light environments, which the presenter's route factory resolves.</summary>
    private readonly ClassicPaletteLightRegistry _paletteLights = new();

    private readonly ContentControl _slot;

    /// <summary>Whether Explore presents Maps; it says so on every presentation change, and nothing presents before.</summary>
    private bool _active;

    private WorldCatalog? _catalog;
    private CancellationTokenSource? _catalogCancellation;
    private Task _catalogLoad = Task.CompletedTask;
    private long _catalogLoadGeneration = -1;
    private Task? _disposal;
    private Task? _sourceClose;
    private bool _closingSource;
    private bool _disposed;
    private long _generation;
    private Direct3D12Graphics? _graphics;

    /// <summary>The Height colors dropdown, created the first time the host asks for it and reused for every entry.</summary>
    private ClassicHeightColorsPanel? _heightColors;

    /// <summary>The game screen panel, created the first time the host asks for it and reused for every entry.</summary>
    private ClassicGameScreenPanel? _gameScreen;

    /// <summary>The chosen height look, for the app's run (owner call O-3).</summary>
    private TopDownHeightLook _heightLook = TopDownHeightLook.Gray;

    /// <summary>Whether the terminal disposal has already detached the pane from the host's panel and document events.</summary>
    private bool _hostPanelDetached;

    private WorldViewerHost? _host;
    private bool _opened;
    private PendingEntry? _pending;
    private bool _shown;
    private ClassicWorldSource? _source;

    /// <summary>Borrows the slot the host is placed in; creates nothing yet.</summary>
    /// <param name="slot">The Maps surface's content slot.</param>
    internal ClassicWorldMapPane(ContentControl slot)
    {
        ArgumentNullException.ThrowIfNull(slot);
        _slot = slot;
    }

    /// <summary>Whether the attached source is shown in the world viewer instead of the classic 2D map pane.</summary>
    internal bool IsActive => !_closingSource && _source is not null;

    /// <summary>The attached source while the world viewer shows it (<see cref="IsActive" />), else null.</summary>
    internal ClassicWorldSource? Source => IsActive ? _source : null;

    /// <summary>
    ///     The attached source's catalog when one is known: the host's once Maps has loaded it, else the one the Assets pane's
    ///     background load brought (<see cref="EnsureCatalog" />); null before either, and never another source's.
    /// </summary>
    internal WorldCatalog? Catalog
    {
        get
        {
            if (Source is not { } source)
            {
                return null;
            }

            if (_opened && _host?.Catalog is { } shown && shown.SourceGeneration == source.CurrentGeneration)
            {
                return shown;
            }

            return _catalog is { } loaded && loaded.SourceGeneration == source.CurrentGeneration ? loaded : null;
        }
    }

    /// <summary>Raised on the UI thread when a catalog of the attached source arrives, from the host or the background load.</summary>
    internal event EventHandler? CatalogChanged;

    /// <summary>True until the host exists, and again only after its asynchronous retirement succeeded.</summary>
    internal bool NativeResourcesRetired { get; private set; } = true;

    /// <summary>Borrows the window's graphics for the 3D presenter; without them the viewer is 2D only.</summary>
    /// <param name="graphics">Window-owned graphics, kept until <see cref="NativeResourcesRetired" /> is true again.</param>
    /// <exception cref="ArgumentNullException">The graphics are null.</exception>
    /// <exception cref="ObjectDisposedException">The pane was disposed.</exception>
    /// <exception cref="InvalidOperationException">Graphics were already borrowed.</exception>
    internal void EnableScenes(Direct3D12Graphics graphics)
    {
        ArgumentNullException.ThrowIfNull(graphics);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_graphics is not null)
        {
            throw new InvalidOperationException("The world viewer's 3D scenes are already enabled.");
        }

        _graphics = graphics;
    }

    /// <summary>
    ///     Takes a newly attached Explore source: the world viewer shows it (<see cref="IsActive" />) when its game has a
    ///     world adapter. Nothing is read until Maps shows it (<see cref="SetShown" />).
    /// </summary>
    /// <param name="session">The attached asset session (its profile and install root).</param>
    /// <exception cref="ArgumentNullException">The session is null.</exception>
    /// <exception cref="ObjectDisposedException">The pane was disposed.</exception>
    /// <exception cref="InvalidOperationException">The previous source was not closed.</exception>
    internal void Attach(AssetBrowseSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_closingSource || _source is not null)
        {
            throw new InvalidOperationException("Close the world viewer's previous source before attaching another.");
        }

        _sourceClose = null;
        _closingSource = false;
        _source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, ++_generation, _paletteLights);
    }

    /// <summary>Notes whether Maps shows the world viewer; the first showing of a source loads its catalog.</summary>
    /// <param name="shown">Whether the world viewer's surface is visible.</param>
    internal void SetShown(bool shown)
    {
        _shown = shown;
        if (!shown || _disposed || _closingSource || _source is not { } source)
        {
            return;
        }

        if (_opened)
        {
            ApplyPendingEntry();
        }
        else
        {
            Open(source);
        }
    }

    /// <summary>Starts or stops the viewer's presentation while Explore shows or hides it, keeping what is loaded.</summary>
    /// <param name="active">Whether Explore presents the Maps surface.</param>
    internal void SetPresentationActive(bool active)
    {
        _active = active;
        if (!_disposed && !_closingSource)
        {
            _host?.SetPresentationActive(active);
        }
    }

    /// <summary>
    ///     Remembers the catalog entry of a map file selected in Assets, opened when Maps next shows if the shown catalog
    ///     lists it (an implicit follow: no status, no log).
    /// </summary>
    /// <param name="node">The selected asset.</param>
    internal void ShowAsset(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (_disposed || _closingSource || _source is not { } source || node.Kind == AssetNodeKind.Folder ||
            source.EntryForAsset(node.VirtualPath, node.Source) is not { } entryId)
        {
            return;
        }

        _pending = new PendingEntry(entryId, null, Explicit: false);
        if (_shown && _opened)
        {
            ApplyPendingEntry();
        }
    }

    /// <summary>
    ///     Open in Map Viewer: an explicit request to open an entry in a view, applied when Maps next shows (at once if it
    ///     shows already). A 3D request falls back to the entry's map when its scene cannot be shown.
    /// </summary>
    /// <param name="entryId">The catalog entry.</param>
    /// <param name="mode">The view to open in.</param>
    /// <returns>Whether the request was recorded (a source is attached and shown by the world viewer).</returns>
    /// <exception cref="ArgumentException">The entry identity is blank.</exception>
    internal bool OpenEntry(string entryId, WorldViewerMode mode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entryId);
        if (_disposed || _closingSource || _source is null)
        {
            return false;
        }

        _pending = new PendingEntry(entryId, mode, Explicit: true);
        if (_shown && _opened)
        {
            ApplyPendingEntry();
        }

        return true;
    }

    /// <summary>
    ///     Starts the attached source's one background catalog load, unless a catalog is known or this source's load has
    ///     already started (a failed load is not retried until the next source). The Assets pane calls it the first time a
    ///     file maps to an entry while no catalog is known.
    /// </summary>
    internal void EnsureCatalog()
    {
        if (_disposed || Source is not { } source || Catalog is not null ||
            _catalogLoadGeneration == source.CurrentGeneration)
        {
            return;
        }

        _catalogLoadGeneration = source.CurrentGeneration;
        var cancellation = new CancellationTokenSource();
        _catalogCancellation = cancellation;
        _catalogLoad = LoadCatalogInBackgroundAsync(source, cancellation.Token);
    }

    /// <summary>Stops presentation and retires the original source; a failed close remains retryable.</summary>
    internal Task CloseSourceAsync()
    {
        if (_disposed) return _disposal ?? Task.CompletedTask;
        if (_sourceClose is { IsCompletedSuccessfully: true } completed)
        {
            return completed;
        }
        _closingSource = true;
        _opened = false;
        _pending = null;
        _host?.ClearSource();
        _gameScreen?.Clear();
        CancelCatalogLoad();
        if (_sourceClose is null || _sourceClose.IsFaulted || _sourceClose.IsCanceled)
            _sourceClose = CloseSourceCoreAsync();
        return _sourceClose;
    }

    private async Task CloseSourceCoreAsync()
    {
        await Task.Yield();
        // The background catalog load still reads the source: it is canceled above and drained before the source goes.
        await DrainCatalogLoadAsync();
        if (_host is { } host) await host.ClearSourceAsync();
        if (_source is { } source)
        {
            await source.DisposeAsync();
            _source = null;
        }
        _closingSource = false;
    }

    /// <summary>Retires the host and source, retrying only owners retained after a failed terminal attempt.</summary>
    public ValueTask DisposeAsync()
    {
        _disposed = true;
        if (_disposal is null || _disposal.IsFaulted || _disposal.IsCanceled)
            _disposal = DisposeCoreAsync();
        return new ValueTask(_disposal);
    }

    /// <summary>Hands a source to the host, with a 3D presenter for a three-dimensional game.</summary>
    /// <param name="source">The attached source.</param>
    private void Open(ClassicWorldSource source)
    {
        _opened = true;
        var host = EnsureHost();
        // One presenter serves every entry and source: the factory returns the host's current one once it exists.
        host.SetScenePresenterFactory(source.OffersScenes && _graphics is { } graphics
            ? _ => host.Scene ?? new NativeWorldScenePresenter(graphics, PresenterOptions(source, _paletteLights))
            : null);
        if (source.HiddenLayerSets.Count > 0 && host.Scene is NativeWorldScenePresenter presenter)
        {
            _ = HideLayerSetsAsync(presenter, source.HiddenLayerSets);
        }

        _ = OpenSourceAsync(host, source);
    }

    /// <summary>
    ///     Uses the source's default-off layers, preserves the unfiltered texture sampling of Daggerfall and Shadowkey,
    ///     whose engines sample every surface point-wise with no mip chain (6r51.app: one texel fetched with no blend,
    ///     0x1005116C and 0x10056288, read 2026-10-27), and of Stormhold and Dawnstar, whose view copies its pictures
    ///     pixel for pixel, never scaled or blended (the view rules as <c>TravelsViewCompositor</c> draws them), and
    ///     draws palette light programs through the pane's registry (see the type remarks).
    /// </summary>
    /// <param name="source">The source the presenter is created for.</param>
    /// <param name="paletteLights">The pane's registry, which every source fills.</param>
    /// <returns>The settings.</returns>
    private static NativeWorldScenePresenterOptions PresenterOptions(ClassicWorldSource source,
        ClassicPaletteLightRegistry paletteLights)
    {
        return new NativeWorldScenePresenterOptions
        {
            HiddenLayerSets = source.HiddenLayerSets,
            FilterDistantTextures = FiltersDistantTextures(source),
            DrawRouteFactory = ScenePaletteLightRouteFactory.Create(paletteLights.Resolve)
        };
    }

    /// <summary>
    ///     Whether a source's scenes open with distant filtering: every classic world but Daggerfall's, Shadowkey's,
    ///     Stormhold's and Dawnstar's.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <returns>True when the presenter filters distant textures for it.</returns>
    private static bool FiltersDistantTextures(ClassicWorldSource source)
    {
        return source.Profile.Game is not (BethesdaGame.Daggerfall or BethesdaGame.Shadowkey or BethesdaGame.Stormhold
            or BethesdaGame.Dawnstar);
    }

    /// <summary>Turns a source's default-off layer sets off on the presenter an earlier source created.</summary>
    /// <param name="presenter">The host's presenter.</param>
    /// <param name="setIds">The sets to turn off.</param>
    private static async Task HideLayerSetsAsync(NativeWorldScenePresenter presenter, IReadOnlyList<string> setIds)
    {
        try
        {
            foreach (var setId in setIds)
            {
                await presenter.SetLayerSetVisibleAsync(setId, false);
            }
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            Logger.Instance.Warn("[Maps] The world viewer could not turn a default-off layer set off: {0}", failure.Message);
        }
    }

    /// <summary>Creates the host once and places it in the slot.</summary>
    /// <returns>The host.</returns>
    private WorldViewerHost EnsureHost()
    {
        if (_host is { } existing)
        {
            return existing;
        }

        var host = new WorldViewerHost();
        host.SetCatalogThumbnailProviderFactory(static source =>
            source is ClassicWorldSource classic && classic.Profile.Game == BethesdaGame.OblivionPsp
                ? new ClassicWorldThumbnailProvider(classic)
                : null);
        host.SetPanelProvider(this);
        host.Map.DocumentChanged += MapDocumentChanged;
        NativeResourcesRetired = false;
        host.SetPresentationActive(_active);
        _host = host;
        _slot.Content = host;
        return host;
    }

    /// <summary>
    ///     The game screen panel for a Stormhold or Dawnstar map in 3D, and the Height colors dropdown for a map of a game
    ///     that offers it (see the type remarks), each one instance for every entry; nothing for the export slot or any
    ///     other case.
    /// </summary>
    /// <param name="slot">The side panel slot.</param>
    /// <param name="mode">The view.</param>
    /// <param name="entry">The open entry.</param>
    /// <returns>The panel, or null.</returns>
    public Microsoft.UI.Xaml.FrameworkElement? GetPanel(WorldViewerPanelSlot slot, WorldViewerMode mode,
        WorldEntry? entry)
    {
        if (slot == WorldViewerPanelSlot.Settings && mode == WorldViewerMode.Scene3D && entry is not null &&
            _source is { } screenSource && TravelsScreenFollower.IsOfferedFor(screenSource.Profile.Game, entry.Id))
        {
            _gameScreen ??= new ClassicGameScreenPanel(() => _host?.Scene?.CaptureCamera());
            _gameScreen.Show(screenSource.Profile.Game, screenSource.InstallRoot, screenSource.CurrentGeneration,
                entry.Id);
            return _gameScreen;
        }

        if (slot != WorldViewerPanelSlot.Settings || mode != WorldViewerMode.Map2D || entry is null ||
            _source is not { } source || !TopDownHeightLook.IsOfferedFor(source.Profile.Game))
        {
            return null;
        }

        return _heightColors ??= new ClassicHeightColorsPanel(_heightLook, HeightLookChosen);
    }

    /// <summary>No inspection content of the pane's own: the host's shared card.</summary>
    /// <param name="selection">The selection.</param>
    /// <returns>Null.</returns>
    public Microsoft.UI.Xaml.FrameworkElement? GetInspectionContent(WorldViewerSelectionEventArgs selection)
    {
        return null;
    }

    /// <summary>Applies the chosen height look to the map document the host just installed (see the type remarks).</summary>
    /// <param name="sender">The host's map.</param>
    /// <param name="args">Unused.</param>
    private void MapDocumentChanged(object? sender, EventArgs args)
    {
        ApplyHeightLook();
    }

    /// <summary>Keeps a choice from the Height colors dropdown, applies it, and shows the Height layer (owner call O-2).</summary>
    /// <param name="look">The chosen look.</param>
    private void HeightLookChosen(TopDownHeightLook look)
    {
        _heightLook = look;
        ApplyHeightLook();
        if (_host is not { } host || host.Map.Document is not { } document ||
            !document.Layers.Any(static layer =>
                string.Equals(layer.Id, BosLevelWorldTopView.HeightLayerId, StringComparison.Ordinal)))
        {
            return;
        }

        try
        {
            host.Map.SetLayerVisibility(BosLevelWorldTopView.HeightLayerId, true);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            Logger.Instance.Warn("[Maps] The world viewer could not show the height layer: {0}", failure.Message);
        }
    }

    /// <summary>Sets the chosen look on the shown map document's height tile sources.</summary>
    private void ApplyHeightLook()
    {
        try
        {
            TopDownHeightLook.ApplyTo(_host?.Map.Document, _heightLook);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            Logger.Instance.Warn("[Maps] The world viewer could not apply the height colors: {0}", failure.Message);
        }
    }

    /// <summary>Loads the catalog through the host, then opens an entry Assets asked for meanwhile.</summary>
    /// <param name="host">The host.</param>
    /// <param name="source">The source.</param>
    private async Task OpenSourceAsync(WorldViewerHost host, ClassicWorldSource source)
    {
        try
        {
            // A presenter survives source replacement. Apply the new source's default once, before loading its first
            // entry; subsequent entry changes and pane switches retain the owner's filtering choice.
            if (host.Scene is NativeWorldScenePresenter presenter)
            {
                await presenter.SetFilterDistantTexturesAsync(FiltersDistantTextures(source));
            }
            if (_disposed || _closingSource || !ReferenceEquals(source, _source))
            {
                return;
            }

            // The host shows the catalog and opens its first entry with a view; a failed load is in its status line. It
            // cancels the load itself when the source is cleared or replaced, so the pane passes no token of its own.
            await host.SetSourceAsync(source, CancellationToken.None);
            if (!_disposed && !_closingSource && ReferenceEquals(source, _source))
            {
                ApplyPendingEntry();
                if (host.Catalog is not null)
                {
                    CatalogChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            // What reaches here is retirement racing the load (the host, or this source, disposed meanwhile).
            if (!_disposed && !_closingSource && ReferenceEquals(source, _source))
            {
                Logger.Instance.Warn("[Maps] The world viewer could not open its source: {0}", failure.Message);
            }
        }
    }

    /// <summary>
    ///     Opens the entry Assets asked for once the catalog is shown: an implicit one only when the catalog lists it, an
    ///     explicit one (Open in Map Viewer) always, with its view. An entry already open is not reloaded; an explicit request
    ///     switches it to its view when the entry offers it.
    /// </summary>
    private void ApplyPendingEntry()
    {
        if (_host is not { Catalog: { } catalog } host || _pending is not { } pending)
        {
            return;
        }

        _pending = null;
        if (!pending.Explicit && !catalog.TryGetEntry(pending.EntryId, out _))
        {
            return;
        }

        if (string.Equals(host.CurrentEntry?.Id, pending.EntryId, StringComparison.Ordinal))
        {
            if (pending.Mode is { } mode)
            {
                host.TrySetMode(mode);
            }

            return;
        }

        _ = SelectAsync(host, pending.EntryId, pending.Mode);
    }

    /// <summary>
    ///     Opens an entry; the host reports a failed load in its status line and returns false, silently, for an entry its
    ///     catalog does not list. When a 3D request fails while the entry stays open and offers a map, the map is shown
    ///     instead and the reason is logged.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="entryId">The entry identity.</param>
    /// <param name="mode">The requested view, or null for the host's choice.</param>
    private async Task SelectAsync(WorldViewerHost host, string entryId, WorldViewerMode? mode)
    {
        try
        {
            // The host cancels the load when another entry opens or its source goes, so the pane passes no token.
            var shown = await host.SelectEntryAsync(entryId, mode, CancellationToken.None);
            if (!shown && mode == WorldViewerMode.Scene3D && !_disposed && !_closingSource &&
                ReferenceEquals(host, _host) && host.Mode == WorldViewerMode.Scene3D &&
                host.CurrentEntry is { HasMap2D: true } entry &&
                string.Equals(entry.Id, entryId, StringComparison.Ordinal) && host.TrySetMode(WorldViewerMode.Map2D))
            {
                Logger.Instance.Warn("[Maps] {0}: the 3D scene could not be shown; showing its map: {1}", entryId,
                    host.Scene?.Failure?.Message ?? "the scene did not load");
            }
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            if (!_disposed)
            {
                Logger.Instance.Warn("[Maps] The world viewer could not open {0}: {1}", entryId, failure.Message);
            }
        }
    }

    /// <summary>
    ///     Loads the source's catalog on the thread pool for the Assets pane; on the UI thread, keeps it and raises
    ///     <see cref="CatalogChanged" /> if the source is still attached, and logs how long it took. A failure is logged and
    ///     not retried for this source.
    /// </summary>
    /// <param name="source">The attached source.</param>
    /// <param name="token">Canceled when the source closes or the pane is disposed.</param>
    /// <returns>The load; it never faults.</returns>
    private async Task LoadCatalogInBackgroundAsync(ClassicWorldSource source, CancellationToken token)
    {
        // Never completes inside EnsureCatalog: CatalogChanged routes the previewed file again, and EnsureCatalog runs
        // while that file is being routed.
        await Task.Yield();
        var started = Stopwatch.GetTimestamp();
        try
        {
            var catalog = await Task.Run(() => source.LoadCatalogAsync(token).AsTask(), token);
            if (_disposed || _closingSource || !ReferenceEquals(source, _source) ||
                catalog.SourceGeneration != source.CurrentGeneration)
            {
                return;
            }

            _catalog = catalog;
            Logger.Instance.Info("[Maps] Catalog of {0} loaded in the background in {1:N0} ms ({2:N0} entries)",
                source.Profile.Game, Stopwatch.GetElapsedTime(started).TotalMilliseconds, catalog.Entries.Count);
            CatalogChanged?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The source closed or the pane retired: nothing is published for it.
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            if (!_disposed && !_closingSource && ReferenceEquals(source, _source))
            {
                Logger.Instance.Warn("[Maps] The background catalog of {0} could not be loaded: {1}", source.Profile.Game,
                    failure.Message);
            }
        }
    }

    /// <summary>Cancels the background catalog load, if one is running; its drain follows before the source is disposed.</summary>
    private void CancelCatalogLoad()
    {
        _catalogCancellation?.Cancel();
    }

    /// <summary>Awaits the canceled background catalog load and forgets its catalog; the load itself never faults.</summary>
    /// <returns>The drain.</returns>
    private async Task DrainCatalogLoadAsync()
    {
        await _catalogLoad;
        _catalogLoad = Task.CompletedTask;
        _catalog = null;
        _catalogCancellation?.Dispose();
        _catalogCancellation = null;
    }

    /// <summary>An entry Assets asked Maps to open.</summary>
    /// <param name="EntryId">The catalog entry.</param>
    /// <param name="Mode">The view an explicit request asks for, or null.</param>
    /// <param name="Explicit">True for Open in Map Viewer; false for a selection Maps follows.</param>
    private sealed record PendingEntry(string EntryId, WorldViewerMode? Mode, bool Explicit);

    /// <summary>Drains the host first, retaining any unsuccessful host or source for a later explicit retry.</summary>
    private async Task DisposeCoreAsync()
    {
        await Task.Yield();
        _closingSource = true;
        _opened = false;
        _pending = null;
        _gameScreen?.Dispose();
        _gameScreen = null;
        CancelCatalogLoad();
        if (_sourceClose is { IsCompleted: false } close)
        {
            // A concurrent close must finish before a terminal attempt retries its retained owner.
            try { await close; }
            catch (Exception failure) when (failure is not OutOfMemoryException)
            {
                // The same source remains retained below, so this terminal attempt retries it.
                Logger.Instance.Warn("[Maps] An earlier world viewer close failed; retrying it: {0}", failure.Message);
            }
        }
        if (_host is { } host)
        {
            if (!_hostPanelDetached)
            {
                // Once only: a retried terminal attempt finds a host that may already refuse calls.
                _hostPanelDetached = true;
                host.Map.DocumentChanged -= MapDocumentChanged;
                host.SetPanelProvider(null);
            }

            await host.ClearSourceAsync();
            await host.DisposeAsync();
            _slot.Content = null;
            _host = null;
            NativeResourcesRetired = true;
        }
        // A failed host may still use the source, so do not release that source until host drainage succeeds; the
        // background catalog load reads it too, and was canceled above.
        await DrainCatalogLoadAsync();
        if (_source is { } source)
        {
            await source.DisposeAsync();
            _source = null;
        }
        _graphics = null;
    }
}
