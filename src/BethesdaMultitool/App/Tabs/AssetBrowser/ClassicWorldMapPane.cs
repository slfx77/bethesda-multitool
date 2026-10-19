using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Worlds;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.WinUI.Direct3D12;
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
///         <b>Assets.</b> A map file selected in Assets (an Arena .MIF or .RMD) opens its catalog entry the next time Maps
///         shows, as the classic pane followed the Assets selection; an entry chosen in the catalog stays until then.
///     </para>
///     Use on the UI thread.
/// </remarks>
internal sealed class ClassicWorldMapPane : IAsyncDisposable
{
    private readonly ContentControl _slot;

    /// <summary>Whether Explore presents Maps; it says so on every presentation change, and nothing presents before.</summary>
    private bool _active;

    private Task? _disposal;
    private Task? _sourceClose;
    private bool _closingSource;
    private bool _disposed;
    private long _generation;
    private Direct3D12Graphics? _graphics;
    private WorldViewerHost? _host;
    private bool _opened;
    private string? _pendingEntryId;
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
        _source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, ++_generation);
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

    /// <summary>Remembers the catalog entry of a map file selected in Assets, opened when Maps next shows.</summary>
    /// <param name="node">The selected asset.</param>
    internal void ShowAsset(AssetNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (_disposed || _closingSource || _source is not { } source || node.Kind == AssetNodeKind.Folder ||
            source.EntryForAsset(node.VirtualPath) is not { } entryId)
        {
            return;
        }

        _pendingEntryId = entryId;
        if (_shown && _opened)
        {
            ApplyPendingEntry();
        }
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
        _pendingEntryId = null;
        _host?.ClearSource();
        if (_sourceClose is null || _sourceClose.IsFaulted || _sourceClose.IsCanceled)
            _sourceClose = CloseSourceCoreAsync();
        return _sourceClose;
    }

    private async Task CloseSourceCoreAsync()
    {
        await Task.Yield();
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
            ? _ => host.Scene ?? new NativeWorldScenePresenter(graphics, PresenterOptions(source))
            : null);
        if (source.HiddenLayerSets.Count > 0 && host.Scene is NativeWorldScenePresenter presenter)
        {
            _ = HideLayerSetsAsync(presenter, source.HiddenLayerSets);
        }

        _ = OpenSourceAsync(host, source);
    }

    /// <summary>A new presenter's settings: the World tab defaults with the source's default-off layer sets turned off.</summary>
    /// <param name="source">The source the presenter is created for.</param>
    /// <returns>The settings.</returns>
    private static NativeWorldScenePresenterOptions PresenterOptions(ClassicWorldSource source)
    {
        return new NativeWorldScenePresenterOptions { HiddenLayerSets = source.HiddenLayerSets };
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
        NativeResourcesRetired = false;
        host.SetPresentationActive(_active);
        _host = host;
        _slot.Content = host;
        return host;
    }

    /// <summary>Loads the catalog through the host, then opens an entry Assets asked for meanwhile.</summary>
    /// <param name="host">The host.</param>
    /// <param name="source">The source.</param>
    private async Task OpenSourceAsync(WorldViewerHost host, ClassicWorldSource source)
    {
        try
        {
            // The host shows the catalog and opens its first entry with a view; a failed load is in its status line.
            await host.SetSourceAsync(source);
            if (!_disposed && !_closingSource && ReferenceEquals(source, _source))
            {
                ApplyPendingEntry();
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

    /// <summary>Opens the entry Assets asked for once the catalog is shown, unless it is already open.</summary>
    private void ApplyPendingEntry()
    {
        if (_host is not { Catalog: not null } host || _pendingEntryId is not { } entryId)
        {
            return;
        }

        _pendingEntryId = null;
        if (!string.Equals(host.CurrentEntry?.Id, entryId, StringComparison.Ordinal))
        {
            _ = SelectAsync(host, entryId);
        }
    }

    /// <summary>Opens an entry; the host reports an unknown entry or a failed load in its status line.</summary>
    /// <param name="host">The host.</param>
    /// <param name="entryId">The entry identity.</param>
    private async Task SelectAsync(WorldViewerHost host, string entryId)
    {
        try
        {
            await host.SelectEntryAsync(entryId);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            if (!_disposed)
            {
                Logger.Instance.Warn("[Maps] The world viewer could not open {0}: {1}", entryId, failure.Message);
            }
        }
    }

    /// <summary>Drains the host first, retaining any unsuccessful host or source for a later explicit retry.</summary>
    private async Task DisposeCoreAsync()
    {
        await Task.Yield();
        _closingSource = true;
        _opened = false;
        _pendingEntryId = null;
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
            await host.DisposeAsync();
            _slot.Content = null;
            _host = null;
            NativeResourcesRetired = true;
        }
        // A failed host may still use the source, so do not release that source until host drainage succeeds.
        if (_source is { } source)
        {
            await source.DisposeAsync();
            _source = null;
        }
        _graphics = null;
    }
}
