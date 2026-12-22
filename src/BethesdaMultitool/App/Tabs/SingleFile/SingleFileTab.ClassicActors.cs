using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using Microsoft.UI.Xaml;

namespace BethesdaMultitool;

/// <summary>
///     The Actors tab's classic-game half. A pre-plugin game has no raw records or meshes archive for the ESM browser
///     beside it to resolve a head, a race and equipment, so it gets its own list source; since the actor view contract
///     of 2026-11-30 it is shown through the same controls the plugin
///     games' half is moving onto: <see cref="ClassicActorView" /> (the list card, the centered preview and the details
///     card), whose <see cref="SpriteActorPreview" /> plays a sprite actor's animations in every direction its game
///     stores, and a Redguard actor's mesh in the scene viewer as before.
///     <para>
///         Each stat is shown under the name its record field gives it; a column no code of the game reads is marked
///         so, "(not read by the game)", rather than dressed up as an attribute.
///     </para>
/// </summary>
public sealed partial class SingleFileTab
{
    /// <summary>The list currently on screen, so a selection can find its actor again.</summary>
    private ClassicActorList? _classicActors;

    /// <summary>The records the list on screen was built from. Asking for the same records again keeps the list.</summary>
    private RecordCollection? _classicActorRecords;

    private bool _classicActorSelectionAttached;
    private FalloutCritterPictures? _falloutCritterPictures;
    private BethesdaSceneViewerControl? _classicActorMeshViewer;
    private RedguardActorAnimationBrowser? _redguardAnimations;

    /// <summary>
    ///     The source of the preview opening in flight or last finished, or null. The tab owns it: whatever removes it
    ///     from this field disposes it (<see cref="ReleaseClassicActorPictureDrawing" />, the tab's disposal).
    /// </summary>
    private CancellationTokenSource? _classicActorPictureCancellation;

    /// <summary>
    ///     Shows the classic actor view when the loaded source is a classic install that synthesizes actors, and hides
    ///     it otherwise. Returns true when it took over the tab.
    /// </summary>
    private bool TryShowClassicActors(AnalysisFileType fileType)
    {
        if (fileType != AnalysisFileType.ClassicGameData)
        {
            HideClassicActorPictures();
            ClassicActorPanel.Visibility = Visibility.Collapsed;
            return false;
        }

        if (!_classicActorSelectionAttached)
        {
            ClassicActorPanel.ActorSelected += (_, _) => ShowSelectedClassicActor();
            _classicActorSelectionAttached = true;
        }

        var records = _session.SemanticResult;
        // The tab's selection, the end of the analysis and the startup view each ask for this list. The same records
        // keep the list, its selected row and the preview in flight: building it again cancelled the preview and
        // went back to the first row.
        if (records is not null && ReferenceEquals(records, _classicActorRecords) && _classicActors is { Actors.Count: > 0 })
        {
            NpcBrowserPlaceholder.Visibility = Visibility.Collapsed;
            NpcBrowserContent.Visibility = Visibility.Collapsed;
            ClassicActorPanel.Visibility = Visibility.Visible;
            return true;
        }

        HideClassicActorPictures();
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var game = records?.Game ?? BethesdaGame.Unknown;
        var list = records is null ? null : ClassicActorLists.For(game, records.GenericRecords);
        if (list is null)
        {
            // A classic game with no actor table: say so plainly rather than showing an empty list.
            ClearClassicActorList();
            ClassicActorPanel.Visibility = Visibility.Collapsed;
            NpcBrowserPlaceholder.Visibility = Visibility.Visible;
            NpcBrowserContent.Visibility = Visibility.Collapsed;
            NpcBrowserStatusText.Text = "This game has no actor table.";
            return true;
        }

        _classicActors = list;
        _classicActorRecords = records;
        NpcBrowserContent.Visibility = Visibility.Collapsed;
        if (list.Actors.Count == 0)
        {
            ClassicActorPanel.ClearList();
            ClassicActorPanel.Visibility = Visibility.Collapsed;
            NpcBrowserPlaceholder.Visibility = Visibility.Visible;
            NpcBrowserStatusText.Text = "No actors were synthesized for this install.";
            return true;
        }

        NpcBrowserPlaceholder.Visibility = Visibility.Collapsed;
        ClassicActorPanel.Visibility = Visibility.Visible;
        // ShowList selects the first row and raises ActorSelected for it whether or not the list raises
        // SelectionChanged (look 83: the row was selected, but no picture followed and nothing was logged).
        ClassicActorPanel.ShowList(list);
        Logger.Instance.Debug("[Actors] classic list shown: game={0} actors={1} in {2:F1} ms.", game, list.Actors.Count,
            timer.Elapsed.TotalMilliseconds);
        return true;
    }

    /// <summary>
    ///     Shows the selected actor's details and starts its preview: its mesh for a Redguard actor or an Oblivion PSP
    ///     character, else its sprite source (<see cref="ClassicActorSpriteSources" />), opened off the UI thread.
    /// </summary>
    private void ShowSelectedClassicActor()
    {
        HideClassicActorPictures();
        var index = ClassicActorPanel.SelectedActorIndex;
        if (_classicActors is null || index < 0 || index >= _classicActors.Actors.Count)
        {
            ClassicActorPanel.ShowDetails(null);
            return;
        }

        var selected = _classicActors.Actors[index];
        ClassicActorPanel.ShowDetails(selected);
        Logger.Instance.Debug("[Actors] classic actor selected: row={0} id=0x{1:X8} picture={2} mesh={3} root={4}.",
            index, selected.FormId, selected.Picture is not null,
            selected.RedguardModel is not null || selected.OblivionPspModel is not null,
            _session.FilePath is { Length: > 0 });

        if (selected.RedguardModel is { } model && _session.FilePath is { Length: > 0 } install)
        {
            _ = RunPaneOperationAsync(() => ShowClassicActorMeshAsync(model.UnavailableReason,
                token => Task.FromResult(RedguardActorPreviewSource.Load(install, model, token)),
                (viewer, scene, token) => _redguardAnimations = new RedguardActorAnimationBrowser(viewer, scene, install,
                    model, token, RunPaneOperationAsync)));
            return;
        }

        if (selected.OblivionPspModel is { } character && _session.FilePath is { Length: > 0 } pack)
        {
            _ = RunPaneOperationAsync(() => ShowClassicActorMeshAsync(character.UnavailableReason,
                token => OblivionPspActorPreviewSource.LoadAsync(pack, selected.Name, character, token), null));
            return;
        }

        if (selected.Picture is { } picture && _session.FilePath is { Length: > 0 } root)
        {
            if (_session.SemanticResult is { Game: BethesdaGame.Fallout1 or BethesdaGame.Fallout2 } records)
            {
                _falloutCritterPictures ??= new FalloutCritterPictures(records.Game, root);
            }

            _ = ShowClassicActorSpriteAsync(root, picture);
            return;
        }

        ClassicActorPanel.ShowPreviewMessage("No art is linked to this actor.");
    }

    /// <summary>
    ///     Opens an actor's sprite source on the thread pool and shows it in the centered preview unless a newer
    ///     selection replaced this one; the preview then reads each clip itself. A failure is stated in the preview card
    ///     and logged. The opening never disposes its cancellation source: the field keeps it until
    ///     <see cref="ReleaseClassicActorPictureDrawing" /> or the tab's disposal removes and disposes it.
    /// </summary>
    /// <param name="root">The install root.</param>
    /// <param name="picture">The actor's picture description.</param>
    /// <returns>The opening; it faults only when memory runs out.</returns>
    private async Task ShowClassicActorSpriteAsync(string root, ClassicActorPicture picture)
    {
        ReleaseClassicActorPictureDrawing();
        var cancellation = new CancellationTokenSource();
        _classicActorPictureCancellation = cancellation;
        var token = cancellation.Token;
        var fallout = _falloutCritterPictures;
        ClassicActorPanel.ShowPreview(sprite: true, mesh: false);
        ClassicActorPanel.Preview.ShowLoading();
        try
        {
            var source = await Task.Run(() => ClassicActorSpriteSources.Open(root, picture, fallout, token), token);
            if (ReferenceEquals(cancellation, _classicActorPictureCancellation))
            {
                ClassicActorPanel.Preview.Show(source);
                UpdatePresentationActivity();
                Logger.Instance.Debug("[Actors] classic preview shown: key={0} clips={1}", picture.Key,
                    source.Catalog.Clips.Count);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A newer selection replaced this one.
            Logger.Instance.Debug("[Actors] classic preview cancelled: key={0}", picture.Key);
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            if (ReferenceEquals(cancellation, _classicActorPictureCancellation))
            {
                ClassicActorPanel.Preview.ShowMessage(failure.Message);
            }

            Logger.Instance.Warn("[Actors] The actor preview could not be opened: {0}", failure.Message);
        }
    }

    /// <summary>
    ///     Loads an actor's scene on the thread pool and shows it in the mesh viewer unless a newer selection replaced
    ///     this one; a reason or a failure is stated in the preview card.
    /// </summary>
    /// <param name="unavailableReason">Why the actor has no mesh, or null.</param>
    /// <param name="load">Loads the scene.</param>
    /// <param name="shown">Runs once the viewer holds the scene, or null.</param>
    /// <returns>The loading; it faults only when memory runs out.</returns>
    private async Task ShowClassicActorMeshAsync(string? unavailableReason,
        Func<CancellationToken, Task<BethesdaViewerScene>> load,
        Action<BethesdaSceneViewerControl, BethesdaViewerScene, CancellationToken>? shown)
    {
        if (unavailableReason is { } reason)
        {
            ClassicActorPanel.ShowPreviewMessage(reason);
            return;
        }

        var cancellation = new CancellationTokenSource();
        _classicActorPictureCancellation = cancellation;
        var token = cancellation.Token;
        try
        {
            var scene = await Task.Run(() => load(token), token);
            if (!ReferenceEquals(_classicActorPictureCancellation, cancellation)) return;
            if (_classicActorMeshViewer is null)
            {
                _classicActorMeshViewer = new BethesdaSceneViewerControl();
                try
                {
                    _classicActorMeshViewer.AttachRenderSession(new BethesdaViewerRenderSession12());
                    ClassicActorPanel.MeshHost.Children.Add(_classicActorMeshViewer);
                }
                catch
                {
                    DisposeClassicActorMeshViewer();
                    throw;
                }
            }

            _classicActorMeshViewer.SetScene(scene);
            shown?.Invoke(_classicActorMeshViewer, scene, token);
            ClassicActorPanel.ShowPreview(sprite: false, mesh: true);
            UpdatePresentationActivity();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The selected actor or source changed.
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            if (!ReferenceEquals(_classicActorPictureCancellation, cancellation)) return;
            ClassicActorPanel.ShowPreviewMessage(failure.Message);
            Logger.Instance.Warn("[Actors] The actor mesh could not be displayed: {0}", failure.Message);
        }
    }

    private void ClearClassicActorMesh()
    {
        _redguardAnimations?.Detach();
        _redguardAnimations = null;
        if (_classicActorMeshViewer is null || _npcViewerDisposed) return;
        _classicActorMeshViewer.SetPresentationActive(false);
        _classicActorMeshViewer.ClearScene();
        ClassicActorPanel.ShowPreview(sprite: false, mesh: false);
    }

    private void DisposeClassicActorMeshViewer()
    {
        if (_classicActorMeshViewer is null) return;
        _classicActorMeshViewer.Dispose();
        if (!_classicActorMeshViewer.NativeResourcesRetired)
            throw new InvalidOperationException("The classic actor viewer still owns native render resources.");
        ClassicActorPanel.MeshHost.Children.Clear();
        _classicActorMeshViewer = null;
    }

    private void ReleaseClassicActorSource()
    {
        ReleaseClassicActorPictureDrawing();
        ClearClassicActorMesh();
        ClassicActorPanel.Preview.Clear();
        _falloutCritterPictures?.Dispose();
        _falloutCritterPictures = null;
        ClearClassicActorList();
    }

    /// <summary>
    ///     Forgets the list and empties its rows. The rows belong to the source they were read from: a list left on
    ///     screen after its source was released would select nothing and draw nothing.
    /// </summary>
    private void ClearClassicActorList()
    {
        _classicActors = null;
        _classicActorRecords = null;
        ClassicActorPanel.ClearList();
    }

    /// <summary>Cancels a running opening, stops the preview and hides the mesh and the preview message.</summary>
    private void HideClassicActorPictures()
    {
        ReleaseClassicActorPictureDrawing();
        ClearClassicActorMesh();
        ClassicActorPanel.Preview.Clear();
        ClassicActorPanel.ShowPreview(sprite: false, mesh: false);
        ClassicActorPanel.ShowPreviewMessage(string.Empty);
    }

    /// <summary>
    ///     Cancels the opening whose source the field holds, then disposes that source and clears the field: a source is
    ///     disposed here or at the tab's disposal, once, and never canceled after it is disposed.
    /// </summary>
    private void ReleaseClassicActorPictureDrawing()
    {
        if (_classicActorPictureCancellation is null)
        {
            return;
        }

        _classicActorPictureCancellation.Cancel();
        _classicActorPictureCancellation.Dispose();
        _classicActorPictureCancellation = null;
    }
}
