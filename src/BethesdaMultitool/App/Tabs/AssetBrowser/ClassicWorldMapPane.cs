using System.Diagnostics;
using System.Numerics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Core.Worlds.Shadowkey;
using BethesdaMultitool.Core.Worlds.Travels;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Presentation;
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
///         <b>Palette lights.</b> The presenter's draw route factory (<see cref="ClassicWorldDrawRoutes" />) gives a
///         Van Buren level its own route and every other document that of Shared's palette light route factory over the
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
///         as classic screen export rebuilds it from the game's rules, at the game position nearest the 3D eye where
///         the game lets a player stand with the objects in place (<see cref="TravelsGameSnap" />; with the Object cards
///         shown, the place Original Art would open at)
///         (<see cref="ClassicGameScreenPanel" />): one panel reused for every entry, cleared when the source closes.
///     </para>
///     <para>
///         <b>Original Art</b> (the code keeps the name Faithful). For the same entries the host's view selector offers
///         "Original Art" and "2D + Original Art" beside its own three views: the pane registers Original Art as the
///         host's scene cover mode (<see cref="WorldViewerHost.SetSceneCoverMode" />, design d20 4.2), offered for a
///         Stormhold or Dawnstar map entry with a 3D scene while 3D scenes are enabled (<see cref="CoverOffered" />).
///         Original Art covers the 3D view with the game's screen as its written rules draw it, for a walk moved one
///         cell or a quarter turn at a time by the games' step rules (<see cref="ClassicFaithfulWalkView" />,
///         <see cref="TravelsFaithfulWalk" />). The pane hands the view to the host as every offered entry's scene
///         cover (<see cref="WorldViewerHost.SetSceneCover" />), whatever the view, since the host detaches it whenever
///         an entry opens or the source retires; the host shows it while its cover flag is set
///         (<see cref="WorldViewerHost.IsSceneCoverShown" />), moves the keyboard focus into it when Original Art is
///         chosen and into the 3D viewport when it is left. The scene and its camera stay bound under it; the native
///         view keeps drawing, and native captures and exports contain the scene, not the view. Which change moves the
///         walk is <see cref="TravelsCoverSwitch" />'s: chosen from the solo 2D map, the walk takes the cell under the
///         place the map carries (design d20 4.3, P0.3); chosen while the 3D view shows, alone or beside the map (whose
///         compass marks the 3D camera), it begins at the nearest place a player can stand to the 3D eye, whose camera
///         is recorded. The camera follows the walk, and the 2D map's focus with it, and a walk into a map the scene
///         does not show opens that map's entry, where the host keeps the cover. The game screen panel and the Game's
///         frame, Fog and Game lens switches leave the Settings meanwhile. Monsters and people block while the scene's
///         Object cards are shown. Leaving Original Art on the entry it was last shown on, by any view (design d20 4.7
///         and D26, <see cref="TravelsOriginalArtReturn" />): where the walk began the camera is put back exactly;
///         elsewhere it stands in the walk's cell, in the walk's own map's entry; either way in the motion mode the 3D
///         view had. A cover that goes with its entry or its source returns nothing.
///     </para>
///     <para>
///         <b>Game's frame.</b> A Stormhold or Dawnstar scene states the game's view shape, 176 / 156
///         (<see cref="TravelsSceneCamera.PreferredAspectRatio" />), and the presenter frames the 3D picture in it with
///         black bars by default (<see cref="FramesByDefault" />); the choice's "Game's frame" switch turns the frame
///         off and on through the presenter (<see cref="NativeWorldScenePresenter.SetUsePreferredAspectRatio" />) for
///         the app's run. A scene of any other game states no shape and fills the view. The switch is hidden while
///         Original Art shows, whose cover lies over the whole view area, bars included. The frame is the game's shape; the
///         picture inside it is derived.
///     </para>
///     <para>
///         <b>Catalog for Assets.</b> The Assets pane asks whether a file is a listed entry before Maps has ever shown
///         (<see cref="Catalog" />, <see cref="EnsureCatalog" />): the first such question of a source starts ONE catalog
///         load on the thread pool, which the source caches, so the host's own load later returns the same catalog.
///         <see cref="CatalogChanged" /> says when a catalog arrives, from either load. Closing the source or disposing the
///         pane cancels that load and awaits it before the source is disposed.
///     </para>
///     <para>
///         <b>2D + 3D.</b> In the side-by-side layout (Arena's default, <see cref="WorldViewerHost.PreferSplitView" />)
///         the host draws the 3D view as tall as the 2D map's frame, and <see cref="ClassicMapCompass" /> marks the 3D
///         camera on the map: an arrow at the eye pointing the way the camera looks, moved with every camera step and
///         every pan or zoom of the map (owner's card of November 23). It is created with the host, follows each
///         presenter the pane creates (<see cref="WithFog" />) and is disposed before the host.
///     </para>
///     <para>
///         <b>Doorways</b> (design d20 D25; the owner's "wall (but not door) collision in walk mode", 2026-11-30). A
///         Stormhold or Dawnstar scene walks into each map it shows beyond a passage, and no further. In 3D, in Walk
///         mode, outside Original Art and one at a time, near a passage of a walked map that leads where the scene
///         does not walk, the pane opens that map's entry with its own request (<see cref="HandOffAsync" />) and
///         carries the camera moved through the map's place, the motion mode and the split view
///         (<see cref="TravelsWalkHandOff" />, from the scene snapshot's table; <see cref="TravelsLensCarryRules" />
///         applies the carry). The trigger follows the presenter's camera input (<see cref="FollowCameraInput" />,
///         <see cref="CameraInputChanged" />). The 3D view is blank while the entry loads; once the carry is applied
///         the entered scene's viewport takes the keyboard focus, so the walk goes on with the keys. A scene that does
///         not show (the host says so, or it faults before its first frame) sends the view back to the map left, then
///         to its 2D map, and the map that failed is not opened again until the eye has left its doorway. Original Art
///         cannot be chosen until the hand-off, or its fall back to the map left, is over (the cover mode's veto, set in
///         <see cref="EnsureHost" />): its carry takes the 3D camera and the keys once its scene is ready.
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

    /// <summary>
    ///     The Export panel of a Stormhold or Dawnstar entry (<see cref="ClassicTravelsExportPanel" />), created the first
    ///     time the host asks for it and reused for every entry.
    /// </summary>
    private ClassicTravelsExportPanel? _travelsExport;

    /// <summary>The 3D camera's compass on the 2D map in the side-by-side layout, created with the host.</summary>
    private ClassicMapCompass? _compass;

    /// <summary>
    ///     The 3D view's Object cards layer set: while it is shown, monsters and people block Original Art's walk (never
    ///     the 3D walk, where only rock blocks).
    /// </summary>
    private static readonly string MarkersSet = SceneLayerKinds.LayerId(SceneLayerKinds.Markers);

    /// <summary>
    ///     The native presenter whose camera the walk moves and whose state changes are followed: they apply the Game
    ///     lens switch's carry (and a doorway hand-off's), the split view asked again and a pending pose of the walk,
    ///     and follow the camera input the doorway trigger listens to (<see cref="FollowCameraInput" />).
    /// </summary>
    private NativeWorldScenePresenter? _coveredPresenter;
    private ModelDocument? _pspUvDocument;
    private SceneAnimationTimeline? _pspUvTimeline;
    private long _pspUvStarted;

    /// <summary>
    ///     The record of the host's Original Art cover (design d20 4.2, 4.3, 4.7): which change of the host's view or
    ///     cover moves the walk, and how.
    /// </summary>
    private readonly TravelsCoverSwitch _cover = new();

    /// <summary>
    ///     Whether the 3D picture of a scene that states its game's view shape (Stormhold, Dawnstar) opens framed in it:
    ///     true, as the owner wrote ("pillar-boxed by default"); a question on the owner's card.
    /// </summary>
    private const bool FramesByDefault = true;

    /// <summary>
    ///     Whether the Game's frame switch is on, for the app's run: the choice a new presenter is created with, then the
    ///     presenter's own.
    /// </summary>
    private bool _framed = FramesByDefault;

    /// <summary>
    ///     Whether a Stormhold or Dawnstar scene opens with its fog: true (D9 ruling 5); a question on the owner's card.
    /// </summary>
    private const bool FogsByDefault = true;

    /// <summary>
    ///     Whether the Fog switch is on, for the app's run: the choice a new presenter is given, then the presenter's own
    ///     (its faded copy's layer set not turned off).
    /// </summary>
    private bool _fogged = FogsByDefault;

    /// <summary>
    ///     Whether the Game lens switch is on, for the app's run: a Stormhold or Dawnstar source is then opened with the
    ///     game's depth scale at full strength (<c>TravelsGameLens</c>), which is fixed when a scene loads, so the switch
    ///     reopens the install (<see cref="ReopenForLensAsync" />). Off by default: free roam with a true perspective.
    /// </summary>
    private bool _gameLens;

    /// <summary>The user's Fog choice when the Game lens was turned on, restored when it goes off; null otherwise.</summary>
    private bool? _fogBeforeLens;

    /// <summary>
    ///     The user's Game's frame choice when the Game lens was turned on, restored when it goes off; null otherwise.
    /// </summary>
    private bool? _frameBeforeLens;

    /// <summary>
    ///     What the Game lens switch carries across the install's reopen (<see cref="TravelsLensCarryRules" />, design
    ///     d20 D9), or a doorway hand-off into the map it opens (D25, its <see cref="TravelsLensCarry.LeftEntryId" />
    ///     set): applied once the scene is ready on the carried entry, dropped when another entry is ready first,
    ///     another entry opens while no request is pending or the source closes in another way; null otherwise.
    /// </summary>
    private TravelsLensCarry? _lensCarry;

    /// <summary>
    ///     The doorway hand-off's planner (design d20 D25), which keeps a map whose scene failed silent until the eye
    ///     leaves its doorway; replaced on each source close.
    /// </summary>
    private TravelsWalkHandOff _handOff = new();

    /// <summary>The followed presenter's camera input, whose moves the doorway trigger reads, or null.</summary>
    private NativeSceneCameraInput? _handOffInput;

    /// <summary>The presentation whose hand-off table <see cref="_handOffTable" /> holds, or null.</summary>
    private WorldScenePresentation? _handOffPresentation;

    /// <summary>
    ///     The hand-off table of the presentation shown (the scene snapshot's, design d20 D28), read once per
    ///     presentation; null for a scene without one.
    /// </summary>
    private TravelsHandOffTable? _handOffTable;

    /// <summary>
    ///     The last doorway hand-off's forward carry, until it is applied or falls back to the map left: the one carry
    ///     whose application writes the hand-off's time (T2) to the log and gives the entered scene's viewport the
    ///     keyboard focus, and whose entered scene's fault before its first frame falls back
    ///     (<see cref="ApplyLensCarry" />); null otherwise.
    /// </summary>
    private TravelsLensCarry? _handOffCarry;

    /// <summary>Whether a doorway hand-off's entry request, or its fall back to the map left, runs.</summary>
    private bool _handOffInFlight;

    /// <summary>The <see cref="Stopwatch" /> timestamp of the last doorway hand-off (T2).</summary>
    private long _handOffStarted;

    /// <summary>
    ///     What was recorded when Original Art was chosen while the 3D view showed (<see cref="TravelsOriginalArtReturn" />,
    ///     design d20 D26), until it is left; null otherwise, and when it was chosen from the solo 2D map.
    /// </summary>
    private TravelsOriginalArtEntry? _originalArtEntry;

    /// <summary>
    ///     Restores the split when the requested entry's scene is ready. A lens reopen can also restore the map's
    ///     saved centre and scale. A doorway opens its destination at its own framing. Choosing a different entry
    ///     or solo 2D cancels the pending split.
    /// </summary>
    private TravelsSplitView? _pendingSplit;

    /// <summary>The attached session, kept so that the Game lens switch can open its install again.</summary>
    private AssetBrowseSession? _session;

    /// <summary>The walk's matched pose in the scene shown, or null when the scene does not show its map.</summary>
    private CameraPose? _lastPose;

    /// <summary>The walk's last state, or null.</summary>
    private TravelsWalkState? _lastState;

    /// <summary>A pose waiting for the presenter to be ready on the walk's scene.</summary>
    private CameraPose? _pendingPose;

    /// <summary>Whether the pending pose is the return to 3D, which also applies <see cref="_returnMode" />.</summary>
    private bool _pendingReturn;

    /// <summary>The Settings content of a Stormhold or Dawnstar map in 3D, created once.</summary>
    private StackPanel? _travelsSettings;

    /// <summary>The Game's frame, Fog and Game lens switches, created with the Settings content.</summary>
    private ClassicTravelsViewChoice? _viewChoice;

    /// <summary>
    ///     Whether the next applied pose is the return to 3D, which also applies <see cref="_returnMode" />.
    /// </summary>
    private bool _returnOnNextPose;

    /// <summary>The motion mode the return to 3D applies with its pose, or null to leave the mode as it is.</summary>
    private CameraMotionMode? _returnMode;

    /// <summary>The map whose entry the walk opened, until that entry's scene is shown.</summary>
    private int? _walkOpenedMap;

    /// <summary>The map whose scene the walk was last begun or rescened for, or null.</summary>
    private int? _walkSceneMap;

    /// <summary>The Original Art view, created for the first entry it is offered for and reused for every entry.</summary>
    private ClassicFaithfulWalkView? _walkView;

    /// <summary>The chosen height look, for the app's run (owner call O-3).</summary>
    private TopDownHeightLook _heightLook = TopDownHeightLook.Gray;

    /// <summary>Whether the terminal disposal has already detached the pane from the host's panel and document events.</summary>
    private bool _hostPanelDetached;

    private WorldViewerHost? _host;
    private bool _opened;
    private PendingEntry? _pending;
    private int _entryNavigationVersion;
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
        _session = session;
        _source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, ++_generation, _paletteLights);
        if (_gameLens)
        {
            // Before any scene loads; false (and nothing done) for an install that is not Stormhold or Dawnstar.
            _ = _source?.TrySetTravelsGameLens(1.0);
        }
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
    /// <param name="elementId">An optional map marker to select after the entry opens.</param>
    /// <returns>Whether the request was recorded (a source is attached and shown by the world viewer).</returns>
    /// <exception cref="ArgumentException">The entry identity is blank.</exception>
    internal bool OpenEntry(string entryId, WorldViewerMode mode, ulong? elementId = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entryId);
        if (_disposed || _closingSource || _source is null)
        {
            return false;
        }

        _pending = new PendingEntry(entryId, mode, Explicit: true) { ElementId = elementId };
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
        _walkView?.Clear();
        _walkSceneMap = null;
        _walkOpenedMap = null;
        _lastPose = null;
        _lastState = null;
        _pendingPose = null;
        _pendingReturn = false;
        _returnOnNextPose = false;
        _returnMode = null;
        _lensCarry = null;
        _handOffPresentation = null;
        _handOffTable = null;
        _handOffCarry = null;
        _handOff = new TravelsWalkHandOff();
        _originalArtEntry = null;
        _pendingSplit = null;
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

    /// <summary>Hands a source to the host, showing Arena's map and scene together when both are available.</summary>
    /// <param name="source">The attached source.</param>
    private void Open(ClassicWorldSource source)
    {
        _opened = true;
        var host = EnsureHost();
        // One presenter serves every entry and source: the factory returns the host's current one once it exists.
        host.SetScenePresenterFactory(source.OffersScenes && _graphics is { } graphics
            ? _ => host.Scene ??
                WithFog(new NativeWorldScenePresenter(graphics, PresenterOptions(source, _paletteLights, _framed)))
            : null);
        host.PreferSplitView = source.Profile.Game == BethesdaGame.Arena;
        if (source.HiddenLayerSets.Count > 0 && host.Scene is NativeWorldScenePresenter presenter)
        {
            // D9: a Travels source's plain copy is hidden while the Fog switch is on, its faded copy while it is off.
            // The floor and ceiling stay drawn under the Game lens too (design d20 3.7): its lens doors open them as the
            // view eases away from the game's spots.
            _ = HideLayerSetsAsync(presenter, TravelsSceneFog.HiddenSets(source.HiddenLayerSets, _fogged));
        }

        if (_pending?.LensFocus is { } focus)
        {
            focus.Opening = OpenSourceAsync(host, source);
        }
        else
        {
            _ = OpenSourceAsync(host, source);
        }
    }

    /// <summary>
    ///     Uses the source's default-off layers, preserves the unfiltered texture sampling of Daggerfall and Shadowkey,
    ///     whose engines sample every surface point-wise with no mip chain (6r51.app: one texel fetched with no blend,
    ///     0x1005116C and 0x10056288, read 2026-10-27), and of Stormhold and Dawnstar, whose view copies its pictures
    ///     pixel for pixel, never scaled or blended (the view rules as <c>TravelsViewCompositor</c> draws them), and
    ///     draws palette light programs through the pane's registry (see the type remarks), declares a Shadowkey zone's
    ///     effect materials for Shared's display-encoded blend (<see cref="ClassicWorldDisplayBlends" />) and clears every
    ///     Shadowkey zone to its black (<see cref="ShadowkeyDisplayBlends.FrameClear" />), and frames a scene that
    ///     states its game's view shape (Stormhold, Dawnstar) in that shape while the Game's frame switch is on
    ///     (<paramref name="framed" />; <see cref="FramesByDefault" /> at the app's start; a scene that states none
    ///     fills the view whatever the option).
    /// </summary>
    /// <param name="source">The source the presenter is created for.</param>
    /// <param name="paletteLights">The pane's registry, which every source fills.</param>
    /// <param name="framed">The Game's frame switch's state when the presenter is created.</param>
    /// <returns>The settings.</returns>
    private static NativeWorldScenePresenterOptions PresenterOptions(ClassicWorldSource source,
        ClassicPaletteLightRegistry paletteLights, bool framed)
    {
        return new NativeWorldScenePresenterOptions
        {
            HiddenLayerSets = source.HiddenLayerSets,
            FilterDistantTextures = FiltersDistantTextures(source),
            UsePreferredAspectRatio = framed,
            SceneDrawRouteFactory = ClassicWorldDrawRoutes.ForScenes(paletteLights.Resolve),
            DisplayBlendsFactory = ClassicWorldDisplayBlends.Create,
            BackgroundFactory = ShadowkeyDisplayBlends.FrameClear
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

    /// <summary>
    ///     A presenter just created, with the Fog switch's state applied: with the fog off, its faded copy's layer set is
    ///     turned off and its plain copy's on before the first scene it shows (D9 ruling 5). The map's compass follows
    ///     its camera, and the pane its state (<see cref="FollowState" />), from here on (the factory's one place where
    ///     a presenter is created).
    /// </summary>
    /// <param name="presenter">The presenter just created.</param>
    /// <returns>The same presenter.</returns>
    private NativeWorldScenePresenter WithFog(NativeWorldScenePresenter presenter)
    {
        if (!_fogged)
        {
            _ = ApplyFogAsync(presenter, false);
        }

        _compass?.Follow(presenter);
        FollowState(presenter);
        return presenter;
    }

    /// <summary>
    ///     Follows a native presenter's state changes (<see cref="SceneStateChanged" />) and the camera input it binds
    ///     (<see cref="FollowCameraInput" />), once, leaving the presenter followed before: from its creation
    ///     (<see cref="WithFog" />), so that a carry handed over before any Stormhold or Dawnstar entry was shown still
    ///     sees the scene become ready.
    /// </summary>
    /// <param name="native">The presenter.</param>
    private void FollowState(NativeWorldScenePresenter native)
    {
        if (ReferenceEquals(native, _coveredPresenter))
        {
            return;
        }

        if (_coveredPresenter is { } previous)
        {
            previous.StateChanged -= SceneStateChanged;
        }

        native.StateChanged += SceneStateChanged;
        _coveredPresenter = native;
        _pspUvStarted = 0;
        FollowCameraInput();
    }

    /// <summary>
    ///     Follows the camera input the followed presenter binds now, as the map's compass does
    ///     (<see cref="ClassicMapCompass" />): looked up again on every presenter state, since the presenter makes a
    ///     new input for another world up and binds none while a scene loads, so the first input is never kept; the
    ///     input no longer bound is left.
    /// </summary>
    private void FollowCameraInput()
    {
        var input = _disposed ? null : _coveredPresenter?.CameraInput;
        if (ReferenceEquals(input, _handOffInput))
        {
            return;
        }

        if (_handOffInput is { } previous)
        {
            previous.StateChanged -= CameraInputChanged;
        }

        _handOffInput = input;
        if (input is not null)
        {
            input.StateChanged += CameraInputChanged;
        }
    }

    /// <summary>
    ///     The doorway trigger (design d20 D25), on every camera move: in 3D (alone or beside the 2D map), in Walk
    ///     mode, outside Original Art and while no carry or hand-off is pending, asks the planner
    ///     (<see cref="TravelsWalkHandOff.Next" />) with the hand-off table of the presentation shown, read once per
    ///     presentation from its scene snapshot (<see cref="ClassicWorldSource.TryGetTravelsSnapshot" />), and starts
    ///     the hand-off it names (<see cref="HandOffAsync" />). It allocates nothing and opens nothing unless the
    ///     planner names a map; one hand-off or carry at a time (D25). The camera's state is read before its mode,
    ///     since an unbound input reports Orbit. A pose of the walk still pending is not a reason to wait: it targets
    ///     another entry, and the hand-off replaces it.
    /// </summary>
    /// <param name="sender">The camera input.</param>
    /// <param name="args">Unused.</param>
    private void CameraInputChanged(object? sender, EventArgs args)
    {
        if (_disposed || _closingSource || _source is not { } source || _host is not { } host ||
            _coveredPresenter is not { IsReady: true } native || native.Presentation is not { } presentation ||
            presentation.Entry.SourceGeneration != source.CurrentGeneration || _handOffInput is not { } input)
        {
            return;
        }

        if (!ReferenceEquals(presentation, _handOffPresentation))
        {
            _handOffPresentation = presentation;
            _handOffTable = source.TryGetTravelsSnapshot(presentation.Entry.Id, out var snapshot)
                ? snapshot.HandOffs
                : null;
        }

        if (_handOffTable is not { } table || input.State is not { } camera)
        {
            return;
        }

        var walking = (host.Mode == WorldViewerMode.Scene3D || host.IsSplitView) &&
                      input.Mode == CameraMotionMode.Walk;
        var busy = _lensCarry is not null || _handOffInFlight;
        if (_handOff.Next(table, camera.Pose.Position, walking, OriginalArtShown, busy) is { } next)
        {
            _ = HandOffAsync(host, source, presentation.Entry.Id, camera, input.Mode, next);
        }
    }

    /// <summary>
    ///     Opens the map a doorway hand-off names (design d20 D25) with the pane's own request, not
    ///     <see cref="SelectAsync" />, which would fall to that map's 2D view: the carry (the camera left, moved
    ///     through the map's place by <see cref="TravelsHandOff.Translation" />, its motion mode, the split view and
    ///     the lens state) is recorded before the request and applied by <see cref="ApplyLensCarry" /> once the
    ///     presenter is ready on the entered map, which also gives the entered scene's viewport the keyboard focus (the
    ///     viewport the walk had focused retires with the map left, and the host moves no focus). It first leaves the
    ///     camera input's own notification (the host retires the scene that input is bound to), then replaces a walk
    ///     pose still pending, which targets another entry. The failure rule of D25: when the host opens nothing (an
    ///     entry it does not list or without a view) the map left stays and the carry goes; when the entered scene does
    ///     not show (the host says so, or the scene it counts shown, prepared and bound, has already faulted before its
    ///     first frame: <see cref="EnteredSceneFailed" />) the pane falls back to the map left
    ///     (<see cref="FallBackAsync" />); a fault that comes after this request ended falls back the same way from
    ///     <see cref="ApplyLensCarry" />. Every step after an await first checks that the pane, the host and the carry
    ///     are still the hand-off's.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="source">The attached source.</param>
    /// <param name="leftEntryId">The entry of the map left.</param>
    /// <param name="left">The camera in the map left.</param>
    /// <param name="mode">The camera's motion mode.</param>
    /// <param name="handOff">The planner's hand-off.</param>
    private async Task HandOffAsync(WorldViewerHost host, ClassicWorldSource source, string leftEntryId,
        CameraNavigationState left, CameraMotionMode mode, TravelsHandOff handOff)
    {
        var entryId = handOff.EntryId();
        var split = host.IsSplitView;
        var carry = new TravelsLensCarry(entryId, source.CurrentGeneration, _gameLens, left, mode, split, false, null)
        {
            LeftEntryId = leftEntryId,
            Translation = handOff.Translation
        };
        _lensCarry = carry;
        _handOffCarry = carry;
        _pendingSplit = split ? new TravelsSplitView(entryId) : null;
        _handOffInFlight = true;
        _handOffStarted = Stopwatch.GetTimestamp();
        try
        {
            // Out of the camera input's own notification before the host retires the scene that input is bound to.
            await Task.Yield();
            if (_disposed || _closingSource || !ReferenceEquals(host, _host) || !ReferenceEquals(_lensCarry, carry))
            {
                return;
            }

            // A walk pose still pending was tried on this scene and targets another entry: the hand-off replaces it.
            _pendingPose = null;
            _pendingReturn = false;
            _returnOnNextPose = false;
            _returnMode = null;
            var shown = await host.SelectEntryAsync(entryId, WorldViewerMode.Scene3D, CancellationToken.None);
            if (_disposed || _closingSource || !ReferenceEquals(host, _host) || !ReferenceEquals(_lensCarry, carry))
            {
                return;
            }

            // Shown is prepared and bound: the carry waits for the first frame (ApplyLensCarry), unless the entered
            // scene already faulted while the host still counts it shown, which falls back below.
            if (shown && !EnteredSceneFailed(carry))
            {
                return;
            }

            if (!string.Equals(host.CurrentEntry?.Id, entryId, StringComparison.Ordinal))
            {
                if (string.Equals(host.CurrentEntry?.Id, leftEntryId, StringComparison.Ordinal))
                {
                    // The host opened nothing (an entry it does not list, or one without a view): the map left stays.
                    _lensCarry = null;
                    _pendingSplit = null;
                    _handOff.Failed(handOff.MapId);
                    Logger.Instance.Warn("[Maps] {0}: the viewer did not open the map the walk entered.", entryId);
                }

                return;
            }

            await FallBackAsync(host, source, carry, leftEntryId, handOff.MapId);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            if (!_disposed)
            {
                Logger.Instance.Warn("[Maps] The world viewer could not open {0}: {1}", entryId, failure.Message);
            }

            if (ReferenceEquals(_lensCarry, carry))
            {
                _lensCarry = null;
            }
        }
        finally
        {
            _handOffInFlight = false;
        }
    }

    /// <summary>
    ///     D25's fall back when the scene a doorway hand-off entered does not show: the planner keeps the failed map
    ///     silent until the eye has left its doorway (<see cref="TravelsWalkHandOff.Failed" />), and the map left opens
    ///     again in 3D with the untranslated camera, its motion mode and the split view (its own carry, marked by the
    ///     map that failed), else falls to its 2D map (<see cref="SelectAsync" />). The forward carry is forgotten, so
    ///     this runs once per hand-off. Its caller holds <see cref="_handOffInFlight" /> (<see cref="HandOffAsync" />,
    ///     <see cref="FallBackAfterFaultAsync" />).
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="source">The attached source.</param>
    /// <param name="carry">The hand-off's forward carry.</param>
    /// <param name="leftEntryId">The entry of the map left.</param>
    /// <param name="mapId">The map entered.</param>
    private async Task FallBackAsync(WorldViewerHost host, ClassicWorldSource source, TravelsLensCarry carry,
        string leftEntryId, int mapId)
    {
        var entryId = carry.EntryId;
        var split = carry.Split;
        _handOffCarry = null;
        _handOff.Failed(mapId);
        Logger.Instance.Warn("[Maps] {0}: the 3D scene the walk entered could not be shown; opening {1} again: {2}",
            entryId, leftEntryId, host.Scene?.Failure?.Message ?? "the scene did not load");
        var back = new TravelsLensCarry(leftEntryId, source.CurrentGeneration, _gameLens, carry.Camera, carry.Mode,
            split, false, null)
        {
            LeftEntryId = entryId
        };
        _lensCarry = back;
        _pendingSplit = split ? new TravelsSplitView(leftEntryId) : null;
        await SelectAsync(host, leftEntryId, WorldViewerMode.Scene3D);
        if (ReferenceEquals(_lensCarry, back) && host.Mode == WorldViewerMode.Map2D && !host.IsSplitView)
        {
            // The map left fell to its 2D map too: nothing is carried there.
            _lensCarry = null;
            _pendingSplit = null;
        }
    }

    /// <summary>
    ///     D25's fall back for an entered scene the host counted shown (prepared and bound) that faulted before its
    ///     first frame after the hand-off's request ended: <see cref="ApplyLensCarry" /> found it and set
    ///     <see cref="_handOffInFlight" />. It first leaves the presenter's own notification (the host retires the entry
    ///     that presenter shows), then, while the pane, the host, the source and the forward carry are still the
    ///     hand-off's and the entered scene still failed, falls back (<see cref="FallBackAsync" />). The flag clears in
    ///     every case.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="source">The attached source.</param>
    /// <param name="carry">The hand-off's forward carry.</param>
    /// <param name="leftEntryId">The entry of the map left.</param>
    private async Task FallBackAfterFaultAsync(WorldViewerHost host, ClassicWorldSource source,
        TravelsLensCarry carry, string leftEntryId)
    {
        try
        {
            // Out of the presenter's own notification before the host retires the entry it shows.
            await Task.Yield();
            if (_disposed || _closingSource || !ReferenceEquals(host, _host) || !ReferenceEquals(source, _source) ||
                !ReferenceEquals(_lensCarry, carry) || !EnteredSceneFailed(carry) ||
                !TravelsWorldIds.TryParseMap(carry.EntryId, out var mapId))
            {
                return;
            }

            await FallBackAsync(host, source, carry, leftEntryId, mapId);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            if (!_disposed)
            {
                Logger.Instance.Warn("[Maps] The world viewer could not open {0}: {1}", leftEntryId, failure.Message);
            }
        }
        finally
        {
            _handOffInFlight = false;
        }
    }

    /// <summary>
    ///     Whether the scene a doorway hand-off's carry entered failed while the host counts it shown (design d20 D25's
    ///     "not shown"): the host on the carry's entry, and its presenter on that entry of the attached source, not
    ///     ready, with a failure (a native fault before the first frame of a scene already prepared and bound, which
    ///     <see cref="WorldViewerHost.SelectEntryAsync" /> reports as shown).
    /// </summary>
    /// <param name="carry">The hand-off's forward carry.</param>
    /// <returns>True when the entered scene failed.</returns>
    private bool EnteredSceneFailed(TravelsLensCarry carry)
    {
        return _host is { } host && _source is { } source &&
               string.Equals(host.CurrentEntry?.Id, carry.EntryId, StringComparison.Ordinal) &&
               host.Scene is NativeWorldScenePresenter { IsReady: false, Failure: not null } native &&
               native.Presentation?.Entry is { } entry &&
               string.Equals(entry.Id, carry.EntryId, StringComparison.Ordinal) &&
               entry.SourceGeneration == source.CurrentGeneration;
    }

    /// <summary>
    ///     Shows the chosen copy of a Stormhold or Dawnstar scene and hides the other, both calls started before either
    ///     is awaited: each turns its set on or off at once and recomposes, and the second recomposition supersedes the
    ///     first, so no composition with one set changed is adopted; the camera is kept (D9 ruling 15).
    /// </summary>
    /// <param name="presenter">The host's presenter.</param>
    /// <param name="fogged">Whether the fog is on.</param>
    private static async Task ApplyFogAsync(NativeWorldScenePresenter presenter, bool fogged)
    {
        try
        {
            var shown = presenter.SetLayerSetVisibleAsync(TravelsSceneFog.ShownSet(fogged), true);
            var hidden = presenter.SetLayerSetVisibleAsync(TravelsSceneFog.HiddenSet(fogged), false);
            await Task.WhenAll(shown, hidden);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            Logger.Instance.Warn("[Maps] The world viewer could not turn the fog {0}: {1}", fogged ? "on" : "off",
                failure.Message);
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
        host.EntryChanged += HostEntryChanged;
        host.ModeChanged += HostModeChanged;
        host.CoverModeChanged += HostCoverModeChanged;
        // Design d20 4.2: Original Art is the host's named scene cover. Its veto (D25: outside Original Art, one at a
        // time): a doorway hand-off's carry, or its fall back's, takes the 3D camera and the keys once its scene is
        // ready, where a walk begun now would start at the entered scene's start, under the cover.
        host.SetSceneCoverMode(new WorldSceneCoverMode(static () => Strings.Get("ClassicMapFaithful_Faithful"),
            CoverOffered, true, _ => _lensCarry is not { LeftEntryId: not null }));
        _compass = new ClassicMapCompass(host);
        NativeResourcesRetired = false;
        host.SetPresentationActive(_active);
        _host = host;
        _slot.Content = host;
        return host;
    }

    /// <summary>
    ///     The Game's frame, Fog and Game lens switches with the game screen panel for a Stormhold or Dawnstar map in
    ///     3D, and the Height
    ///     colors dropdown for a map of a game
    ///     that offers it (see the type remarks), and the Export panel of a Stormhold or Dawnstar entry
    ///     (<see cref="ClassicTravelsExportPanel" />), each one instance for every entry; nothing in any other case.
    /// </summary>
    /// <param name="slot">The side panel slot.</param>
    /// <param name="mode">The view.</param>
    /// <param name="entry">The open entry.</param>
    /// <returns>The panel, or null.</returns>
    public Microsoft.UI.Xaml.FrameworkElement? GetPanel(WorldViewerPanelSlot slot, WorldViewerMode mode,
        WorldEntry? entry)
    {
        if (slot == WorldViewerPanelSlot.Export && entry is not null && _source is { } exportSource &&
            TravelsExportActions.IsOfferedFor(exportSource.Profile.Game, entry.Id))
        {
            // The owner's ruling of November 24: GUI export, the command line's own routes (TravelsExportActions).
            _travelsExport ??= new ClassicTravelsExportPanel(() => _gameScreen?.ShownPlace);
            _travelsExport.Show(exportSource.InstallRoot, entry.Id, mode);
            return _travelsExport;
        }

        if (slot == WorldViewerPanelSlot.Settings && mode == WorldViewerMode.Scene3D && entry is not null &&
            _source is { } screenSource && TravelsScreenFollower.IsOfferedFor(screenSource.Profile.Game, entry.Id))
        {
            _gameScreen ??= new ClassicGameScreenPanel(() => _host?.Scene?.CaptureCamera());
            _gameScreen.Show(screenSource.Profile.Game, screenSource.InstallRoot, screenSource.CurrentGeneration,
                entry.Id);
            return TravelsSettings();
        }

        if (slot != WorldViewerPanelSlot.Settings || mode != WorldViewerMode.Map2D || entry is null ||
            _source is not { } source || !TopDownHeightLook.IsOfferedFor(source.Profile.Game))
        {
            return null;
        }

        return _heightColors ??= new ClassicHeightColorsPanel(_heightLook, HeightLookChosen);
    }

    /// <summary>
    ///     The Settings content for a Stormhold or Dawnstar map in 3D (Shared's design BML1): the "Camera and display"
    ///     group with the Game's frame, Game lens and Fog checks and the "Game screen" group under it, or, while Original
    ///     Art shows, the "Original Art" group naming the walk's keys (<see cref="ClassicTravelsViewChoice" />); one
    ///     instance for every entry.
    /// </summary>
    /// <returns>The content.</returns>
    private StackPanel TravelsSettings()
    {
        if (_travelsSettings is null)
        {
            _viewChoice = new ClassicTravelsViewChoice(_framed, FrameChosen);
            _viewChoice.SetFogChosen(FogChosen);
            _viewChoice.SetLensChosen(LensChosen);
            _travelsSettings = new StackPanel();
            _travelsSettings.Children.Add(_viewChoice);
        }

        if (_host?.Scene is NativeWorldScenePresenter native)
        {
            // The switch shows the presenter's own choice (one retained for the next scene included).
            _framed = native.UsePreferredAspectRatio;
            // The Fog switch shows the presenter's own state: the faded copy's set turned off means the fog is off.
            _fogged = !native.HiddenLayerSets.Contains(TravelsSceneFog.FadedSet);
        }

        _viewChoice?.SetFramed(_framed);
        _viewChoice?.SetFogged(_fogged);
        _viewChoice?.SetLens(_gameLens);
        UpdateTravelsSettings();
        return _travelsSettings;
    }

    /// <summary>
    ///     Shows the checks and the game screen panel's group under them while the 3D view shows, and the walk's keys in
    ///     their place while Original Art covers it (the host's cover flag): the game screen group leaves the tree then,
    ///     so the panel stops reading the 3D eye. The host asks for the Settings content once per entry and view, so the
    ///     pane also calls this on every settled cover change.
    /// </summary>
    private void UpdateTravelsSettings()
    {
        var covered = OriginalArtShown;
        if (_gameScreen is { } panel)
        {
            // The group's heading names the panel: its own heading would say it twice.
            panel.UseGroupHeading();
            _viewChoice?.SetGameScreen(panel);
        }

        _viewChoice?.SetCovered(covered);
    }

    /// <summary>
    ///     Creates the Original Art view once, for every entry. It needs no presenter: the one whose camera the walk
    ///     moves is followed from its creation (<see cref="WithFog" />).
    /// </summary>
    /// <returns>The view.</returns>
    private ClassicFaithfulWalkView EnsureWalkView()
    {
        if (_walkView is null)
        {
            _walkView = new ClassicFaithfulWalkView(ObjectsShown);
            _walkView.Presented += WalkPresented;
        }

        return _walkView;
    }

    /// <summary>
    ///     Hands the Original Art view to the host as the open entry's scene cover
    ///     (<see cref="WorldViewerHost.SetSceneCover" />), shown (it starts collapsed, and the host focuses it when
    ///     Original Art is chosen): the host shows it over the 3D view while its cover flag is set and detaches it
    ///     whenever an entry opens or the source retires, so it is handed over again for every offered entry. The view
    ///     is never added to a panel of the pane (the host takes only an unparented element); the view it already
    ///     holds returns at once.
    /// </summary>
    private void AttachCover()
    {
        if (_host is { } host && !_disposed && !_closingSource)
        {
            var view = EnsureWalkView();
            view.Visibility = Visibility.Visible;
            host.SetSceneCover(view);
        }
    }

    /// <summary>
    ///     Takes the Faithful view back from the host; the host never disposes it. Never after the host's panel was
    ///     detached in disposal, when the host may already refuse calls.
    /// </summary>
    private void DetachCover()
    {
        if (_host is { } host && !_hostPanelDetached)
        {
            host.SetSceneCover(null);
        }
    }

    /// <summary>
    ///     The cover mode's offer: a Stormhold or Dawnstar map entry (<see cref="TravelsFaithfulWalk.IsOfferedFor" />)
    ///     with a 3D scene, while 3D scenes are enabled (the D3D12 graphics the host's 3D presenter is created with). It
    ///     never asks for the host's presenter (design d20 D12).
    /// </summary>
    /// <param name="entry">The entry, or null.</param>
    /// <returns>Whether Original Art is offered for it.</returns>
    private bool CoverOffered(WorldEntry? entry)
    {
        return entry is { HasScene3D: true } && !_disposed && _graphics is not null && _source is { } source &&
               TravelsFaithfulWalk.IsOfferedFor(source.Profile.Game, entry.Id) &&
               TravelsWorldIds.TryParseMap(entry.Id, out _);
    }

    /// <summary>Whether the host shows Original Art now (its cover flag).</summary>
    private bool OriginalArtShown => _host?.IsSceneCoverShown == true;

    /// <summary>
    ///     Whether the 3D view of an entry Original Art is offered for shows, alone or beside the map: the walk's scene.
    /// </summary>
    /// <param name="sceneMapId">The entry's map, or 0.</param>
    /// <returns>Whether it shows.</returns>
    private bool WalkSceneShown(out int sceneMapId)
    {
        sceneMapId = 0;
        return !_closingSource && _host is { CurrentEntry: { } entry } host &&
               (host.Mode == WorldViewerMode.Scene3D || host.IsSplitView) && CoverOffered(entry) &&
               TravelsWorldIds.TryParseMap(entry.Id, out sceneMapId);
    }

    /// <summary>
    ///     For an entry the host opened, or a view it switched to, while Original Art shows: begins the walk at a new
    ///     scene's start (an entry the user opened in 3D, where the host keeps the cover), keeps the walk in a map it
    ///     opened, or puts the 3D camera back at the walk's pose when the walk's own entry is shown again. While Original
    ///     Art does not show, a scene the return opened takes the walk's pose. Nothing is shown or hidden here: the host
    ///     shows the cover by its flag. Keyboard focus moves into the view only for an entry the walk opened (the host
    ///     keeps the cover across it and moves no focus).
    /// </summary>
    private void SyncFaithful()
    {
        if (!WalkSceneShown(out var sceneMapId) || _walkView is not { } view || _source is not { } source)
        {
            return;
        }

        if (!OriginalArtShown)
        {
            if (_returnOnNextPose && _walkOpenedMap == sceneMapId)
            {
                // The return to 3D opened the walk's own map: its pose there, with the planned mode, once ready.
                view.Rescene(sceneMapId);
                _walkSceneMap = sceneMapId;
                _walkOpenedMap = null;
            }

            return;
        }

        // An entry or a view the user chose keeps the user's keyboard focus; a map the walk opened takes it.
        var walkOpened = _walkOpenedMap == sceneMapId;
        if (_walkSceneMap != sceneMapId)
        {
            if (walkOpened)
            {
                view.Rescene(sceneMapId);
            }
            else
            {
                // Another entry opened in 3D while Original Art shows: the walk begins where that scene starts.
                BeginWalk(view, source, sceneMapId, null, -Vector3.UnitZ);
            }

            _walkSceneMap = sceneMapId;
            _walkOpenedMap = null;
        }
        else if (_lastPose is { } pose)
        {
            // The walk's own entry shown again (opened again, or back from 2D): the scene may have reloaded at its
            // start, so the camera goes back to the walk's pose once the presenter is ready on it.
            ApplyWalkCamera(pose, false);
        }

        if (walkOpened)
        {
            // Best effort: the host moves no focus.
            _ = view.Focus(FocusState.Programmatic);
        }
    }

    /// <summary>
    ///     Begins the walk in a scene, forgetting the last walk's state, pose and pending camera. The walk's poses follow
    ///     the source's Game lens (set at <see cref="Attach" />, fixed until the switch opens the install again): level
    ///     and unturned under the lens, as the scene's start, so the camera the walk hands back shows no side art on
    ///     the walls ahead.
    /// </summary>
    /// <param name="view">The Faithful view.</param>
    /// <param name="source">The attached source.</param>
    /// <param name="sceneMapId">The map whose scene is shown.</param>
    /// <param name="eye">The 3D eye's position, or null for the scene's start.</param>
    /// <param name="forward">The 3D eye's forward direction.</param>
    private void BeginWalk(ClassicFaithfulWalkView view, ClassicWorldSource source, int sceneMapId, Vector3? eye,
        Vector3 forward)
    {
        _lastState = null;
        _lastPose = null;
        _pendingPose = null;
        _pendingReturn = false;
        _returnOnNextPose = false;
        _returnMode = null;
        view.Begin(source.Profile.Game, source.InstallRoot, source.CurrentGeneration, _gameLens, sceneMapId, eye,
            forward);
    }

    /// <summary>
    ///     Original Art chosen from the solo 2D map (design d20 4.3, P0.3): the walk takes the nearest cell a player can
    ///     stand in to the place the map carried, facing as the 3D camera does, else keeps its place in the scene shown,
    ///     or begins where that scene starts. Nothing is recorded: leaving stands the 3D camera at the walk's pose (D26).
    /// </summary>
    /// <param name="place">The carried place in the scene's frame (<see cref="CarriedPlace" />), or null.</param>
    private void EnterFromMap(Vector3? place)
    {
        if (!WalkSceneShown(out var sceneMapId) || _walkView is not { } view || _source is not { } source)
        {
            return;
        }

        _originalArtEntry = null;
        if (place is not { } eye)
        {
            KeepWalk(view, source, sceneMapId);
            return;
        }

        BeginWalk(view, source, sceneMapId, eye, SceneCamera(sceneMapId)?.Pose.Forward ?? -Vector3.UnitZ);
        _walkSceneMap = sceneMapId;
        _walkOpenedMap = null;
    }

    /// <summary>
    ///     Original Art chosen while the 3D view shows, alone or beside the map (design d20 D26, entered from 3D): records
    ///     the 3D camera and its motion mode and begins the walk at the nearest place a player can stand to the 3D eye;
    ///     with no scene ready to read the eye from, keeps the walk's place in the scene shown, or begins where it starts.
    /// </summary>
    private void EnterFromScene()
    {
        if (!WalkSceneShown(out var sceneMapId) || _walkView is not { } view || _source is not { } source)
        {
            return;
        }

        if (SceneCamera(sceneMapId) is not { } camera)
        {
            _originalArtEntry = null;
            KeepWalk(view, source, sceneMapId);
            return;
        }

        _originalArtEntry = new TravelsOriginalArtEntry(camera, ModeOf(_coveredPresenter), sceneMapId, null);
        BeginWalk(view, source, sceneMapId, camera.Pose.Position, camera.Pose.Forward);
        _walkSceneMap = sceneMapId;
        _walkOpenedMap = null;
    }

    /// <summary>Keeps the walk's place in a scene (its pose applied again), or begins the walk where the scene starts.</summary>
    /// <param name="view">The Original Art view.</param>
    /// <param name="source">The attached source.</param>
    /// <param name="sceneMapId">The map whose scene is shown.</param>
    private void KeepWalk(ClassicFaithfulWalkView view, ClassicWorldSource source, int sceneMapId)
    {
        if (_walkSceneMap != sceneMapId)
        {
            BeginWalk(view, source, sceneMapId, null, -Vector3.UnitZ);
            _walkSceneMap = sceneMapId;
            _walkOpenedMap = null;
        }
        else if (_lastPose is { } pose)
        {
            ApplyWalkCamera(pose, false);
        }
    }

    /// <summary>
    ///     The cover's change settled after <see cref="HostModeChanged" /> moved the walk: its pose again, since the
    ///     host's own focus may have moved the camera under the cover since.
    /// </summary>
    private void ReapplyWalk()
    {
        if (WalkSceneShown(out var sceneMapId) && _walkSceneMap == sceneMapId && _lastPose is { } pose)
        {
            ApplyWalkCamera(pose, false);
        }
    }

    /// <summary>The 3D camera when the presenter is ready on a map's scene, else null.</summary>
    /// <param name="sceneMapId">The map.</param>
    /// <returns>The camera, or null.</returns>
    private CameraNavigationState? SceneCamera(int sceneMapId)
    {
        return _coveredPresenter is { IsReady: true } native &&
               string.Equals(native.Presentation?.Entry.Id, TravelsWorldIds.Map(sceneMapId), StringComparison.Ordinal)
            ? native.CaptureCamera()
            : null;
    }

    /// <summary>
    ///     The place the solo 2D map carries into the 3D view, Shared's own capture
    ///     (<see cref="WorldFocusTransfer.FromMapView" />: the 2D view's center clamped into the entry's frame, once the
    ///     view has moved off its home or an element is selected), in the scene's frame; null when it carries none.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <returns>The place, or null.</returns>
    private static Vector3? CarriedPlace(WorldViewerHost host)
    {
        if (host.CurrentEntry is not { } entry || host.MapPresentation is not { } map ||
            !string.Equals(map.Entry.Id, entry.Id, StringComparison.Ordinal))
        {
            return null;
        }

        var focus = WorldFocusTransfer.FromMapView(entry, map.Document, host.Map.ViewState, host.SelectedElementId);
        return focus is not null && focus.Coordinates.TryToWorld(focus.Point, out var place) ? place : null;
    }

    /// <summary>
    ///     The user left Original Art on the entry it was last shown on, by any view (design d20 4.7 and D26,
    ///     <see cref="TravelsOriginalArtReturn" />): back where the walk began, in the scene it began in, the recorded
    ///     camera exactly; else the 3D camera at the walk's pose, first opening the walk's own map's entry when the
    ///     scene shown is another map's and a 3D view shows (the solo 2D map keeps the entry the user looks at). Either
    ///     way the recorded mode comes back (Fly stays Fly), never a forced Walk. The host has already moved the
    ///     keyboard focus. The entry opens one dispatcher turn later (<see cref="OpenWalkMapAsync" />).
    /// </summary>
    private void ReturnFromOriginalArt()
    {
        var plan = TravelsOriginalArtReturn.Plan(_originalArtEntry, _lastState, _walkSceneMap);
        _originalArtEntry = null;
        if (plan.Camera is { } recorded && _coveredPresenter is { IsReady: true } native &&
            _walkSceneMap is { } shownMap &&
            string.Equals(native.Presentation?.Entry.Id, TravelsWorldIds.Map(shownMap), StringComparison.Ordinal) &&
            native.TryApplyCamera(recorded))
        {
            // Back where the walk began: the 3D camera as it was, in its own mode; no walk pose stays pending.
            _pendingPose = null;
            _pendingReturn = false;
            _returnOnNextPose = false;
            _returnMode = null;
            ApplyMode(native, plan.Mode);
            return;
        }

        _returnMode = plan.Mode;
        if (_lastState is { } state && state.MapId != _walkSceneMap && _host is { } host)
        {
            if (host is { Mode: WorldViewerMode.Map2D, IsSplitView: false })
            {
                // Left for the solo 2D map: the entry the user looks at stays, and so does the camera's mode.
                _returnMode = null;
                return;
            }

            // The walk's pose needs the walk's own map: open its entry; the pose follows once that scene is ready.
            _returnOnNextPose = true;
            _walkOpenedMap = state.MapId;
            _pendingSplit = host.IsSplitView ? new TravelsSplitView(TravelsWorldIds.Map(state.MapId)) : null;
            _ = OpenWalkMapAsync(host, state.MapId);
            return;
        }

        if (_lastPose is { } pose)
        {
            ApplyWalkCamera(pose, true);
        }
    }

    /// <summary>
    ///     Opens the walk's own map's entry in 3D for the return, one dispatcher turn after the host's
    ///     <c>CoverModeChanged</c>, which can run inside the host's own request; nothing when the pane, the host or the
    ///     return changed meanwhile.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="mapId">The walk's map.</param>
    private async Task OpenWalkMapAsync(WorldViewerHost host, int mapId)
    {
        await Task.Yield();
        if (_disposed || _closingSource || !ReferenceEquals(host, _host) || !_returnOnNextPose ||
            _walkOpenedMap != mapId)
        {
            return;
        }

        await SelectAsync(host, TravelsWorldIds.Map(mapId), WorldViewerMode.Scene3D);
    }

    /// <summary>
    ///     Applies the user's Game's frame switch to the native presenter and shows the presenter's resulting choice
    ///     (the presenter keeps a choice for the next scene when none is bound, and keeps its old framing when the
    ///     camera cannot be bound again).
    /// </summary>
    /// <param name="framed">Whether the 3D picture is framed in the game's view shape.</param>
    private void FrameChosen(bool framed)
    {
        _framed = framed;
        if (_host?.Scene is not NativeWorldScenePresenter native)
        {
            return;
        }

        // False means retained for the next scene, or a failed camera rebind that kept the old framing: read it back.
        _ = native.SetUsePreferredAspectRatio(framed);
        _framed = native.UsePreferredAspectRatio;
        _viewChoice?.SetFramed(_framed);
    }

    /// <summary>
    ///     Applies the user's Fog switch to the native presenter: the faded copy with the fog, the plain copy without,
    ///     the camera kept; with no presenter yet, the choice waits for the next one (<see cref="WithFog" />).
    /// </summary>
    /// <param name="fogged">Whether the fog is on.</param>
    private void FogChosen(bool fogged)
    {
        _fogged = fogged;
        if (_host?.Scene is NativeWorldScenePresenter native)
        {
            _ = ApplyFogAsync(native, fogged);
        }
    }

    /// <summary>
    ///     Applies the user's Game lens switch: the install is opened again with the game's depth scale at full strength
    ///     (on) or without it (off), and the map shown opens again in 3D with its camera carried (design d20 D9,
    ///     <see cref="ReopenForLensAsync" />): on, at the lens spot nearest the 3D eye, a spot the game puts the player
    ///     (47 units behind a cell's middle, level, facing a side); off, at the exact camera. While the switch is on,
    ///     the Fog and Game's
    ///     frame switches are on and cannot be changed: the scale draws through the fog's faded copy only
    ///     (<c>TravelsGameLens</c>; <c>render classic-world</c> refuses <c>--game-lens</c> with <c>--no-fog</c>), and the
    ///     game's background is the 176 x 156 view, which only the frame shows in its own shape. Turning the lens on
    ///     records the user's own Fog and frame choices before forcing them; turning it off restores them through the
    ///     same switches: this app's reading of the owner's "just a toggle" (2026-11-30; design d20 D10).
    /// </summary>
    /// <param name="lens">Whether the switch is on.</param>
    private void LensChosen(bool lens)
    {
        if (_gameLens == lens)
        {
            return;
        }

        _gameLens = lens;

        // D9: what the reopened scene takes back, read before the Fog and frame switches below rebind the camera (a
        // fog change cancels the camera's binding at once, so a later read would find no camera); a carry still
        // waiting for the last reopen's scene is carried on, since that scene never gave its own camera. A doorway
        // hand-off's carry is usable only after the walk enters its target. A lens reopen can still be on the
        // provisional catalog entry while its own target waits. Capture the split map before any rebind.
        var shownEntryId = _host?.CurrentEntry?.Id;
        var carry = _source is { } open
            ? _lensCarry?.ForLensReopen(shownEntryId, _pending?.EntryId, open.CurrentGeneration)
            : null;
        carry ??= CarryFor(shownEntryId);
        if (carry is { Split: true } && _host is { IsSplitView: true } host &&
            TravelsSplitView.ViewFor(carry.EntryId, carry.FromGeneration, host.MapPresentation?.Entry,
                host.Map.ViewState) is { } mapView)
        {
            carry = carry with { MapView = mapView };
        }

        if (lens)
        {
            _fogBeforeLens = _fogged;
            _frameBeforeLens = _framed;
            if (!_fogged)
            {
                FogChosen(true);
            }

            if (!_framed)
            {
                FrameChosen(true);
            }
        }
        else
        {
            if (_fogBeforeLens is { } fogged && fogged != _fogged)
            {
                FogChosen(fogged);
            }

            if (_frameBeforeLens is { } framed && framed != _framed)
            {
                FrameChosen(framed);
            }

            _fogBeforeLens = null;
            _frameBeforeLens = null;
        }

        _viewChoice?.SetFogged(_fogged);
        _viewChoice?.SetFramed(_framed);
        _viewChoice?.SetLens(lens);
        _ = ReopenForLensAsync(carry);
    }

    /// <summary>
    ///     Reopens the install with the current Game lens setting and requests the carried entry in 3D, or the
    ///     visible entry when there is no carry. A repeat toggle can retain the pending target while the catalog
    ///     shows a provisional entry. The new source receives the saved scene and split state after attachment.
    /// </summary>
    /// <param name="carry">What the reopened scene takes back, or null.</param>
    private async Task ReopenForLensAsync(TravelsLensCarry? carry)
    {
        if (_disposed || _closingSource || _session is not { } session || _source is null)
        {
            return;
        }

        var entryId = carry?.EntryId ?? _host?.CurrentEntry?.Id;
        using var focus = _viewChoice?.ObserveLensFocus(_travelsSettings, _host?.Scene?.SettingsPanel);
        var closing = CloseSourceAsync();
        focus?.CaptureFallback();
        await closing;
        if (_disposed || _source is not null || !ReferenceEquals(_session, session))
        {
            return;
        }

        Attach(session);
        if (entryId is not null)
        {
            _pending = new PendingEntry(entryId, WorldViewerMode.Scene3D, Explicit: true)
            {
                LensFocus = _shown ? focus : null
            };
        }

        _lensCarry = carry is null ? null : carry with { LensOn = _gameLens };
        _pendingSplit = carry is { Split: true } ? new TravelsSplitView(carry.EntryId, carry.MapView) : null;
        SetShown(_shown);
        if (focus?.Opening is { } opening)
        {
            await opening;
            if (focus.Selection is { } selection)
            {
                await selection;
            }
        }
    }

    /// <summary>
    ///     What the Game lens switch carries for the entry shown (design d20 D9): the attached source's generation, the
    ///     switch's new state, the 3D camera and its motion mode when the presenter is ready on that entry, and whether
    ///     the split view is shown; null without an entry or a source. Original Art and the walk's state are recorded
    ///     as they are, though the switch is hidden in Original Art (its walk would keep its own camera).
    /// </summary>
    /// <param name="entryId">The entry shown, or null.</param>
    /// <returns>The carry, or null.</returns>
    private TravelsLensCarry? CarryFor(string? entryId)
    {
        if (entryId is null || _source is not { } source)
        {
            return null;
        }

        CameraNavigationState? camera = null;
        CameraMotionMode? mode = null;
        if (_host?.Scene is NativeWorldScenePresenter { IsReady: true } native &&
            string.Equals(native.Presentation?.Entry.Id, entryId, StringComparison.Ordinal))
        {
            camera = native.CaptureCamera();
            mode = ModeOf(native);
        }

        return new TravelsLensCarry(entryId, source.CurrentGeneration, _gameLens, camera, mode,
            _host?.IsSplitView == true, OriginalArtShown, _lastState);
    }

    /// <summary>
    ///     Applies the Game lens switch's or a doorway hand-off's carry (<see cref="TravelsLensCarryRules.Decide" />)
    ///     to the presenter's current state: nothing while it waits; once applied or dropped it is forgotten. Applied:
    ///     the camera it decides and the carried motion mode (the switch is hidden in Original Art, whose walk moves
    ///     the camera, so a carry from it would keep the walk's camera). The hand-off's forward carry also gives the
    ///     entered scene's viewport the keyboard focus (the one the walk had focused retired with the map left) and
    ///     writes the time from the hand-off to the walk going on (T2, design d20 6.2); the carry back into the map
    ///     left after a failed hand-off focuses that map's viewport and says so instead. A forward carry whose entered
    ///     scene the host counted shown but which faulted before its first frame (<see cref="EnteredSceneFailed" />)
    ///     would wait for good, holding the trigger busy: once no hand-off request runs, it falls back to the map left
    ///     (<see cref="FallBackAfterFaultAsync" />, D25's failure rule).
    /// </summary>
    private void ApplyLensCarry()
    {
        if (_lensCarry is not { } carry || _disposed || _closingSource || _source is not { } source ||
            _host?.Scene is not NativeWorldScenePresenter native)
        {
            return;
        }

        if (!_handOffInFlight && ReferenceEquals(carry, _handOffCarry) && carry.LeftEntryId is { } left &&
            _host is { } host && EnteredSceneFailed(carry))
        {
            // D25: the entered scene faulted before its first frame, after the host reported it shown; out of this
            // notification, the walk goes back to the map left.
            _handOffInFlight = true;
            _ = FallBackAfterFaultAsync(host, source, carry, left);
            return;
        }

        var entry = native.Presentation?.Entry;
        var ready = native.IsReady;
        TravelsSceneSnapshot? snapshot = null;
        if (ready && carry.LensOn && entry is not null)
        {
            _ = source.TryGetTravelsSnapshot(entry.Id, out snapshot);
        }

        var decision = TravelsLensCarryRules.Decide(carry, ready, entry?.Id, entry?.SourceGeneration ?? -1,
            source.CurrentGeneration, snapshot, ready ? native.CaptureCamera() : null);
        if (decision.Verdict == TravelsCarryVerdict.Wait)
        {
            return;
        }

        _lensCarry = null;
        if (decision.Verdict == TravelsCarryVerdict.Drop)
        {
            return;
        }

        if (!carry.OriginalArt && decision.Camera is { } camera && !native.TryApplyCamera(camera))
        {
            Logger.Instance.Warn(carry.LeftEntryId is null
                ? "[Maps] The 3D camera could not be carried across the Game lens switch."
                : "[Maps] The 3D camera could not be carried through the doorway.");
        }

        ApplyMode(native, carry.Mode);
        if (ReferenceEquals(carry, _handOffCarry))
        {
            // T2 of P0's GUI look: from the hand-off to the walk going on in the entered map, whose mounted viewport
            // takes the camera's keys (the host moves no focus).
            _handOffCarry = null;
            _ = (native.SceneView.Content as Control)?.Focus(FocusState.Programmatic);
            Logger.Instance.Info("[Maps] Doorway hand-off into {0}: the walk goes on after {1:N0} ms", carry.EntryId,
                Stopwatch.GetElapsedTime(_handOffStarted).TotalMilliseconds);
        }
        else if (carry.LeftEntryId is { } failed)
        {
            // The walk goes on in the map left, from its own mounted viewport.
            _ = (native.SceneView.Content as Control)?.Focus(FocusState.Programmatic);
            Logger.Instance.Info("[Maps] Back in {0} after the doorway hand-off into {1} failed", carry.EntryId,
                failed);
        }
    }

    /// <summary>
    ///     Shows the split view again on <see cref="_pendingSplit" /> once the presenter is ready on that entry of the
    ///     attached source.
    /// </summary>
    private void Resplit()
    {
        if (_pendingSplit is not { } split || _host is not { } host || _source is not { } source ||
            host.Scene is not NativeWorldScenePresenter { IsReady: true } native ||
            native.Presentation?.Entry is not { } entry ||
            !string.Equals(entry.Id, split.EntryId, StringComparison.Ordinal) ||
            entry.SourceGeneration != source.CurrentGeneration)
        {
            return;
        }

        _pendingSplit = null;
        if (!host.IsSplitView && !host.TrySetSplitView())
        {
            return;
        }

        if (TravelsSplitView.ViewFor(split.EntryId, source.CurrentGeneration, host.MapPresentation?.Entry,
                split.MapView) is { } view)
        {
            _ = host.Map.TrySetView(view.Center, view.Scale);
        }
    }

    /// <summary>The presenter's camera motion mode, or null without a bound camera input.</summary>
    /// <param name="native">The presenter, or null.</param>
    /// <returns>The mode, or null.</returns>
    private static CameraMotionMode? ModeOf(NativeWorldScenePresenter? native)
    {
        try
        {
            return native?.CameraInput?.Mode;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    ///     Puts the 3D camera in a motion mode: nothing for no mode, and Walk only where the scene can walk. A refusal
    ///     is logged and the mode stays.
    /// </summary>
    /// <param name="native">The presenter.</param>
    /// <param name="mode">The mode, or null.</param>
    private static void ApplyMode(NativeWorldScenePresenter native, CameraMotionMode? mode)
    {
        if (mode is not { } wanted || (wanted == CameraMotionMode.Walk && !native.CanWalk) ||
            native.CameraInput is not { } input)
        {
            return;
        }

        try
        {
            input.SetMode(wanted);
        }
        catch (Exception failure) when (failure is NotSupportedException or InvalidOperationException or
                                            OperationCanceledException or AggregateException)
        {
            Logger.Instance.Warn("[Maps] The 3D camera could not take its motion mode: {0}", failure.Message);
        }
    }

    /// <summary>
    ///     Follows the walk with the 3D camera while Original Art shows (so the 2D map's focus follows it too), and
    ///     opens the entry of a map the scene shown does not show; otherwise only the return moves the camera.
    /// </summary>
    /// <param name="sender">The Original Art view.</param>
    /// <param name="update">The update shown.</param>
    private void WalkPresented(object? sender, TravelsFaithfulUpdate update)
    {
        if (_disposed || _closingSource || update.State is not { } state)
        {
            return;
        }

        var previousState = _lastState;
        _lastState = state;
        _lastPose = update.Pose;
        var covered = OriginalArtShown;
        if (covered && _originalArtEntry is { Start: null } entry)
        {
            // D26: the place the walk began at, which the return to 3D compares with where it ends.
            _originalArtEntry = entry with { Start = state };
        }

        if (!covered && !_returnOnNextPose)
        {
            // In 3D the camera is the user's: an update of the hidden walk moves nothing.
            return;
        }

        if (covered && update.MapToOpen(_walkSceneMap, previousState) is { } mapId && _host is { } host)
        {
            if (_walkOpenedMap != mapId)
            {
                // Select the entered map even if the old scene can draw its side of the doorway.
                _walkOpenedMap = mapId;
                var entryId = TravelsWorldIds.Map(mapId);
                _pendingSplit = host.IsSplitView ? new TravelsSplitView(entryId) : null;
                _ = SelectAsync(host, entryId, WorldViewerMode.Scene3D);
            }

            return;
        }

        if (update.Pose is { } pose)
        {
            ApplyWalkCamera(pose, _returnOnNextPose);
        }
    }

    /// <summary>
    ///     Puts the 3D camera at a pose of the walk (<see cref="TravelsFaithfulWalk.Camera" />) once the presenter is
    ///     ready on the walk's scene, else keeps the pose pending; for <paramref name="returning" /> (the return to 3D)
    ///     also applies the planned motion mode (<see cref="_returnMode" />). A refused pose is not retried: the next
    ///     step brings a new one.
    /// </summary>
    /// <param name="pose">The walk's pose in the scene.</param>
    /// <param name="returning">Whether the pose is the return to 3D.</param>
    private void ApplyWalkCamera(CameraPose pose, bool returning)
    {
        if (_coveredPresenter is not { IsReady: true } native || _walkSceneMap is not { } sceneMap ||
            !string.Equals(native.Presentation?.Entry.Id, TravelsWorldIds.Map(sceneMap), StringComparison.Ordinal) ||
            native.CaptureCamera() is not { } current)
        {
            _pendingPose = pose;
            _pendingReturn |= returning;
            return;
        }

        returning |= _pendingReturn;
        _pendingPose = null;
        _pendingReturn = false;
        CameraNavigationState camera;
        try
        {
            camera = TravelsFaithfulWalk.Camera(pose, current);
        }
        catch (ArgumentOutOfRangeException failure)
        {
            Logger.Instance.Warn("[Maps] The 3D camera could not follow the walk: {0}", failure.Message);
            return;
        }

        if (!native.TryApplyCamera(camera) || !returning)
        {
            return;
        }

        _returnOnNextPose = false;
        var mode = _returnMode;
        _returnMode = null;
        ApplyMode(native, mode);
    }

    /// <summary>
    ///     When the presenter reports a new state (it may be ready now, or bind another camera input): follows its
    ///     camera input for the doorway trigger, applies the Game lens switch's or a doorway hand-off's carry, shows
    ///     the split view again where asked, and applies a pending pose of the walk.
    /// </summary>
    /// <param name="sender">The presenter.</param>
    /// <param name="args">Unused.</param>
    private void SceneStateChanged(object? sender, EventArgs args)
    {
        if (_disposed || _closingSource)
        {
            return;
        }

        FollowCameraInput();
        ApplyLensCarry();
        Resplit();
        if (_pendingPose is { } pose)
        {
            ApplyWalkCamera(pose, false);
        }

        SyncPspUvPlayback();
    }

    private void SyncPspUvPlayback()
    {
        if (_source?.Profile.Game != BethesdaGame.OblivionPsp ||
            _coveredPresenter is not { IsReady: true } presenter ||
            presenter.SceneView.Snapshot is not { IsSourceCurrent: true, CanPlay: true, Document: { } document } snapshot)
        {
            _pspUvStarted = 0;
            return;
        }

        if (!ReferenceEquals(document, _pspUvDocument))
        {
            _pspUvDocument = document;
            _pspUvTimeline = OblivionPspUvPlayback.Timeline(document);
            _pspUvStarted = 0;
        }

        if (_pspUvTimeline is { } timeline && _pspUvStarted != snapshot.RequestIdentity)
        {
            _pspUvStarted = snapshot.RequestIdentity;
            presenter.SceneView.PlayTimeline(timeline);
        }
    }

    /// <summary>
    ///     Hands the Original Art view to the host again for an entry it is offered for, whatever the view (the host
    ///     detached it from the entry that retired), moves the cover's record to that entry when it opens in 3D
    ///     (<see cref="TravelsCoverSwitch.EntryChanged" />, design d20 4.7), and follows the walk
    ///     (<see cref="SyncFaithful" />); another entry opened while no request of the pane is pending gives up the Game
    ///     lens switch's carry and the split view asked for another entry.
    /// </summary>
    /// <param name="sender">The host.</param>
    /// <param name="args">The entry and the view it opens in.</param>
    private void HostEntryChanged(object? sender, WorldEntryChangedEventArgs args)
    {
        if (_pending is null && _host?.CurrentEntry?.Id is { } shown)
        {
            // Another entry opened (not the reopen's own pending one): the carry and the split view asked for one entry
            // give way to the user's choice.
            if (_lensCarry is { } carry && !string.Equals(carry.EntryId, shown, StringComparison.Ordinal))
            {
                _lensCarry = null;
            }

            if (_pendingSplit is { } split && !string.Equals(split.EntryId, shown, StringComparison.Ordinal))
            {
                _pendingSplit = null;
            }
        }

        var offered = CoverOffered(args.Entry);
        _cover.EntryChanged(args.Entry?.Id, offered, args.Mode == WorldViewerMode.Scene3D);
        if (offered)
        {
            AttachCover();
        }

        SyncFaithful();
        SyncPspUvPlayback();
    }

    /// <summary>
    ///     A switch of the host's view: Original Art chosen from the solo 2D map (design d20 4.3, P0.3: the 3D view alone,
    ///     a solo switch by <see cref="WorldViewerHost.LastSwitchTransfersFocus" />, which is fresh only here, and the
    ///     cover flag set before this event) moves the walk to the place the map carried
    ///     (<see cref="TravelsCoverSwitch.ModeChanged" />); any other switch follows the walk
    ///     (<see cref="SyncFaithful" />). 2D chosen gives up the split view asked for an entry.
    /// </summary>
    /// <param name="sender">The host.</param>
    /// <param name="args">Unused.</param>
    private void HostModeChanged(object? sender, EventArgs args)
    {
        if (_host is not { } host)
        {
            return;
        }

        if (host is { Mode: WorldViewerMode.Map2D, IsSplitView: false })
        {
            // The user chose 2D: the split view asked again for an entry gives way.
            _pendingSplit = null;
        }

        if (_disposed || _closingSource)
        {
            return;
        }

        var place = CarriedPlace(host);
        var action = _cover.ModeChanged(host.Mode == WorldViewerMode.Scene3D, host.IsSplitView,
            host.LastSwitchTransfersFocus, host.IsSceneCoverShown, place is not null);
        if (action is TravelsCoverAction.EnterFromMap or TravelsCoverAction.KeepFromMap)
        {
            EnterFromMap(place);
            return;
        }

        SyncFaithful();
    }

    /// <summary>
    ///     A settled change of the host's Original Art cover (design d20 4.2 and 4.7), after the host resolved its own
    ///     camera focus: the walk does what <see cref="TravelsCoverSwitch.CoverChanged" /> says (entered from the 3D
    ///     view, its pose applied again after <see cref="HostModeChanged" /> moved it, the return, or the record
    ///     dropped with its entry or source), and the Settings follow the cover.
    /// </summary>
    /// <param name="sender">The host.</param>
    /// <param name="args">Unused.</param>
    private void HostCoverModeChanged(object? sender, EventArgs args)
    {
        if (_disposed || _host is not { } host)
        {
            return;
        }

        switch (_cover.CoverChanged(host.IsSceneCoverShown, host.CurrentEntry?.Id, _closingSource))
        {
            case TravelsCoverAction.EnterFromScene:
                EnterFromScene();
                break;
            case TravelsCoverAction.Reapply:
                ReapplyWalk();
                break;
            case TravelsCoverAction.Return:
                ReturnFromOriginalArt();
                break;
            case TravelsCoverAction.Drop:
                _originalArtEntry = null;
                break;
        }

        UpdateTravelsSettings();
    }

    /// <summary>Whether the 3D view shows its Object cards (before any native presenter: shown, the default).</summary>
    /// <returns>True while the Object cards are shown.</returns>
    private bool ObjectsShown()
    {
        return _coveredPresenter is not { } native || !native.HiddenLayerSets.Contains(MarkersSet);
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
    ///     activates its requested view while retaining the source's preferred split layout.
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

        if (pending.Mode is null &&
            string.Equals(host.CurrentEntry?.Id, pending.EntryId, StringComparison.Ordinal))
        {
            return;
        }

        var version = ++_entryNavigationVersion;
        if (pending.LensFocus is { } focus)
        {
            var source = _source;
            focus.Selection = SelectAsync(host, pending.EntryId, pending.Mode, () => focus.RestoreAsync(() =>
                !_disposed && !_closingSource && _active && _shown && ReferenceEquals(source, _source) &&
                ReferenceEquals(host, _host) && host.Mode == WorldViewerMode.Scene3D &&
                string.Equals(host.CurrentEntry?.Id, pending.EntryId, StringComparison.Ordinal)));
        }
        else if (pending.ElementId is { } elementId)
        {
            var source = _source;
            _ = SelectAsync(host, pending.EntryId, pending.Mode, () =>
            {
                if (!_disposed && !_closingSource && _shown && version == _entryNavigationVersion &&
                    ReferenceEquals(source, _source) && ReferenceEquals(host, _host) &&
                    host.Mode == WorldViewerMode.Map2D && host.CurrentEntry?.Id == pending.EntryId)
                {
                    host.NavigateToElement(elementId);
                }
                return Task.CompletedTask;
            });
        }
        else
        {
            _ = SelectAsync(host, pending.EntryId, pending.Mode);
        }
    }

    /// <summary>
    ///     Opens an entry; the host reports a failed load in its status line and returns false, silently, for an entry its
    ///     catalog does not list. When a 3D request fails while the entry stays open and offers a map, the map is shown
    ///     instead and the reason is logged.
    /// </summary>
    /// <param name="host">The host.</param>
    /// <param name="entryId">The entry identity.</param>
    /// <param name="mode">The requested view, or null for the host's choice.</param>
    /// <param name="onShown">An optional action for a successful request.</param>
    private async Task SelectAsync(WorldViewerHost host, string entryId, WorldViewerMode? mode, Func<Task>? onShown = null)
    {
        try
        {
            // The host cancels the load when another entry opens or its source goes, so the pane passes no token.
            var shown = await host.SelectEntryAsync(entryId, mode, CancellationToken.None);
            if (shown && onShown is not null)
            {
                await onShown();
            }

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
    private sealed record PendingEntry(string EntryId, WorldViewerMode? Mode, bool Explicit)
    {
        internal ClassicTravelsViewChoice.LensFocusRequest? LensFocus { get; init; }
        internal ulong? ElementId { get; init; }
    }

    /// <summary>Drains the host first, retaining any unsuccessful host or source for a later explicit retry.</summary>
    private async Task DisposeCoreAsync()
    {
        await Task.Yield();
        _closingSource = true;
        _opened = false;
        _pending = null;
        _gameScreen?.Dispose();
        _gameScreen = null;
        _travelsExport?.Dispose();
        _travelsExport = null;
        if (_walkView is { } walkView)
        {
            walkView.Presented -= WalkPresented;
            // Back from the host before the view goes; the host itself is disposed below.
            DetachCover();
        }

        _walkView?.Dispose();
        _walkView = null;
        if (_handOffInput is { } handOffInput)
        {
            handOffInput.StateChanged -= CameraInputChanged;
            _handOffInput = null;
        }

        if (_coveredPresenter is { } covered)
        {
            covered.StateChanged -= SceneStateChanged;
            _coveredPresenter = null;
        }

        _pspUvDocument = null;
        _pspUvTimeline = null;
        _pspUvStarted = 0;

        _viewChoice?.Dispose();
        _viewChoice = null;
        _travelsSettings = null;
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
                host.EntryChanged -= HostEntryChanged;
                host.ModeChanged -= HostModeChanged;
                host.CoverModeChanged -= HostCoverModeChanged;
                // The compass gives the map's viewport cover back while the host still takes calls.
                _compass?.Dispose();
                _compass = null;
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
