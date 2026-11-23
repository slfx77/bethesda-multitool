using System.Globalization;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Worlds.Travels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>
///     The Actors tab's classic-game half.
///     <para>
///         The ESM actor browser beside this one needs raw records plus a meshes archive to resolve
///         a head, a race and equipment. A pre-plugin game has none of those, so it gets this small
///         dedicated list rather than a reuse that could only fail — which is the plan's own
///         conclusion and the same reasoning that keeps classic games off the worldspace pipeline.
///     </para>
///     <para>
///         Each stat is shown under the name its record field gives it; a column no code of the game reads is marked
///         so, "(not read by the game)", rather than dressed up as an attribute.
///     </para>
/// </summary>
public sealed partial class SingleFileTab
{
    /// <summary>The list currently on screen, so a selection can find its actor again.</summary>
    private ClassicActorList? _classicActors;
    private FalloutCritterPictures? _falloutCritterPictures;
    private BethesdaSceneViewerControl? _classicActorMeshViewer;
    private RedguardActorAnimationBrowser? _redguardAnimations;

    /// <summary>
    ///     The source of the picture drawing in flight or last finished, or null. The tab owns it: whatever removes it
    ///     from this field disposes it (<see cref="ReleaseClassicActorPictureDrawing" />, the tab's disposal).
    /// </summary>
    private CancellationTokenSource? _classicActorPictureCancellation;

    /// <summary>
    ///     Shows the classic actor list when the loaded source is a classic install that
    ///     synthesizes actors, and hides it otherwise. Returns true when it took over the tab.
    /// </summary>
    private bool TryShowClassicActors(AnalysisFileType fileType)
    {
        HideClassicActorPictures();
        if (fileType != AnalysisFileType.ClassicGameData)
        {
            ClassicActorPanel.Visibility = Visibility.Collapsed;
            return false;
        }

        var records = _session.SemanticResult;
        var game = records?.Game ?? BethesdaGame.Unknown;
        var list = records is null ? null : ClassicActorLists.For(game, records.GenericRecords);
        if (list is null)
        {
            // A classic game with no actor table: say so plainly rather than showing an empty grid.
            ClassicActorPanel.Visibility = Visibility.Collapsed;
            NpcBrowserPlaceholder.Visibility = Visibility.Visible;
            NpcBrowserContent.Visibility = Visibility.Collapsed;
            NpcBrowserStatusText.Text = "This game has no actor table.";
            return true;
        }

        _classicActors = list;

        ClassicActorList.Items.Clear();
        ClassicActorStats.Items.Clear();
        foreach (var actor in _classicActors.Actors)
        {
            ClassicActorList.Items.Add(actor.Name);
        }

        ClassicActorHeading.Text = string.Create(
            CultureInfo.InvariantCulture, $"{_classicActors.GameName} actors ({_classicActors.Actors.Count:N0})");

        NpcBrowserPlaceholder.Visibility = _classicActors.Actors.Count > 0
            ? Visibility.Collapsed
            : Visibility.Visible;
        NpcBrowserContent.Visibility = Visibility.Collapsed;
        ClassicActorPanel.Visibility = _classicActors.Actors.Count > 0
            ? Visibility.Visible
            : Visibility.Collapsed;

        if (_classicActors.Actors.Count == 0)
        {
            NpcBrowserStatusText.Text = "No actors were synthesized for this install.";
        }
        else
        {
            ClassicActorList.SelectedIndex = 0;
        }

        return true;
    }

    private void ClassicActorList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        ClassicActorStats.Items.Clear();
        HideClassicActorPictures();

        var index = ClassicActorList.SelectedIndex;
        if (_classicActors is null || index < 0 || index >= _classicActors.Actors.Count)
        {
            return;
        }

        foreach (var stat in _classicActors.Actors[index].Stats)
        {
            // A column no code of the game reads is marked so, rather than being dressed up as an attribute.
            var label = stat.IsNamed ? stat.Name : stat.Name + " (not read by the game)";
            ClassicActorStats.Items.Add(
                string.Create(CultureInfo.InvariantCulture, $"{label}: {stat.Value}"));
        }

        if (_classicActors.Actors[index].RedguardModel is { } model && _session.FilePath is { Length: > 0 } install)
        {
            _ = RunPaneOperationAsync(() => ShowRedguardActorMeshAsync(install, model));
            return;
        }

        // An actor's pictures are drawn off the UI thread; a newer selection drops the drawing.
        if (_classicActors.Actors[index].Picture is { } picture && _session.FilePath is { Length: > 0 } root)
        {
            if (_session.SemanticResult is { Game: BethesdaGame.Fallout1 or BethesdaGame.Fallout2 } records)
            {
                _falloutCritterPictures ??= new FalloutCritterPictures(records.Game, root);
            }
            _ = ShowClassicActorPicturesAsync(root, picture);
        }
    }

    /// <summary>
    ///     Draws an actor's pictures on the thread pool (<see cref="ClassicActorPictureSource.Draw" />) and shows them
    ///     unless a newer selection replaced this one; a failure that the drawing does not state in its caption is logged.
    ///     The drawing never disposes its source: the source stays in the field until
    ///     <see cref="ReleaseClassicActorPictureDrawing" /> or the tab's disposal removes and disposes it. Nothing awaits
    ///     between the release of the previous source and the store of this one, so a second selection cannot interleave
    ///     there.
    /// </summary>
    /// <param name="root">The install root: the JAR, or the folder it was unpacked into.</param>
    /// <param name="picture">The actor's picture description.</param>
    /// <returns>The drawing; it faults only when memory runs out.</returns>
    private async Task ShowClassicActorPicturesAsync(string root, ClassicActorPicture picture)
    {
        ReleaseClassicActorPictureDrawing();
        var cancellation = new CancellationTokenSource();
        _classicActorPictureCancellation = cancellation;
        var token = cancellation.Token;
        var fallout = _falloutCritterPictures;
        try
        {
            var pictures = await Task.Run(() => ClassicActorPictureSource.Draw(root, picture, token, fallout), token);
            if (ReferenceEquals(cancellation, _classicActorPictureCancellation))
            {
                PresentClassicActorPictures(pictures);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A newer selection replaced this one.
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            Logger.Instance.Warn("[Actors] The actor pictures could not be drawn: {0}", failure.Message);
        }
    }

    /// <summary>
    ///     Shows the caption and each drawn picture side by side at the largest whole scale, at most 4, at which they fit
    ///     the stats column's width in device pixels, enlarged point-sampled, each at its own top offset
    ///     (<see cref="ClassicActorFrame.TopOffset" />) with its accessible name; a frame without a picture is collapsed.
    ///     The four images serve Oblivion mobile's four facings and the near, middle and far pictures alike, by index.
    /// </summary>
    /// <param name="pictures">The pictures.</param>
    private void PresentClassicActorPictures(ClassicActorPictureSet pictures)
    {
        ClassicActorPictureCaption.Text = pictures.Caption;
        ClassicActorPictureCaption.Visibility = Visibility.Visible;

        var drawn = pictures.Frames.Where(static frame => frame.Rgba is not null).ToList();
        if (drawn.Count == 0)
        {
            ClassicActorPictures.Visibility = Visibility.Collapsed;
            return;
        }

        var scale = XamlRoot?.RasterizationScale ?? 1.0;
        var needed = drawn.Sum(static frame => frame.Width) + 8.0 * (drawn.Count - 1) * scale;
        var available = ClassicActorStats.ActualWidth * scale;
        var factor = available > 0 && needed > 0 ? (int)Math.Clamp(Math.Floor(available / needed), 1, 4) : 1;
        var images = ClassicActorPictureImages();
        for (var i = 0; i < images.Length; i++)
        {
            var image = images[i];
            if (i >= pictures.Frames.Count || pictures.Frames[i] is not { Rgba: { } rgba } frame)
            {
                image.Source = null;
                image.Visibility = Visibility.Collapsed;
                continue;
            }

            var width = frame.Width * factor;
            var height = frame.Height * factor;
            var scaled = TravelsScreenPlaces.Scale(rgba, frame.Width, frame.Height, factor);
            image.Source = AssetBitmapFactory.FromPremultipliedBgra(width, height, PremultipliedBgra.FromRgba(scaled));
            image.Width = width / scale;
            image.Height = height / scale;
            image.Margin = new Thickness(0, frame.TopOffset * factor / scale, 0, 0);
            AutomationProperties.SetName(image, frame.AccessibleName);
            image.Visibility = Visibility.Visible;
        }

        ClassicActorPictures.Visibility = Visibility.Visible;
    }

    private async Task ShowRedguardActorMeshAsync(string install, RedguardActorModel model)
    {
        if (model.UnavailableReason is { } reason)
        {
            ClassicActorPictureCaption.Text = reason;
            ClassicActorPictureCaption.Visibility = Visibility.Visible;
            return;
        }

        var cancellation = new CancellationTokenSource();
        _classicActorPictureCancellation = cancellation;
        var token = cancellation.Token;
        try
        {
            var scene = await Task.Run(() => RedguardActorPreviewSource.Load(install, model, token), token);
            if (!ReferenceEquals(_classicActorPictureCancellation, cancellation)) return;
            if (_classicActorMeshViewer is null)
            {
                _classicActorMeshViewer = new BethesdaSceneViewerControl();
                try
                {
                    _classicActorMeshViewer.AttachRenderSession(new BethesdaViewerRenderSession12());
                    ClassicActorMeshHost.Children.Add(_classicActorMeshViewer);
                }
                catch
                {
                    DisposeClassicActorMeshViewer();
                    throw;
                }
            }

            _classicActorMeshViewer.SetScene(scene);
            _redguardAnimations = new RedguardActorAnimationBrowser(_classicActorMeshViewer, scene, install, model,
                token, RunPaneOperationAsync);
            ClassicActorMeshRow.Height = new GridLength(1, GridUnitType.Star);
            ClassicActorStatsRow.Height = GridLength.Auto;
            ClassicActorMeshHost.Visibility = Visibility.Visible;
            UpdatePresentationActivity();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // The selected actor or source changed.
        }
        catch (Exception failure) when (failure is not OutOfMemoryException)
        {
            if (!ReferenceEquals(_classicActorPictureCancellation, cancellation)) return;
            ClassicActorPictureCaption.Text = failure.Message;
            ClassicActorPictureCaption.Visibility = Visibility.Visible;
            Logger.Instance.Warn("[Actors] The Redguard actor mesh could not be displayed: {0}", failure.Message);
        }
    }

    private void ClearClassicActorMesh()
    {
        _redguardAnimations?.Detach();
        _redguardAnimations = null;
        if (_classicActorMeshViewer is null || _npcViewerDisposed) return;
        _classicActorMeshViewer.SetPresentationActive(false);
        _classicActorMeshViewer.ClearScene();
        ClassicActorMeshHost.Visibility = Visibility.Collapsed;
        ClassicActorMeshRow.Height = new GridLength(0);
        ClassicActorStatsRow.Height = new GridLength(1, GridUnitType.Star);
    }

    private void DisposeClassicActorMeshViewer()
    {
        if (_classicActorMeshViewer is null) return;
        _classicActorMeshViewer.Dispose();
        if (!_classicActorMeshViewer.NativeResourcesRetired)
            throw new InvalidOperationException("The classic actor viewer still owns native render resources.");
        ClassicActorMeshHost.Children.Clear();
        _classicActorMeshViewer = null;
    }

    private void ReleaseClassicActorSource()
    {
        ReleaseClassicActorPictureDrawing();
        ClearClassicActorMesh();
        _falloutCritterPictures?.Dispose();
        _falloutCritterPictures = null;
        _classicActors = null;
    }

    /// <summary>Cancels a running drawing and hides the pictures and their caption.</summary>
    private void HideClassicActorPictures()
    {
        ReleaseClassicActorPictureDrawing();
        ClearClassicActorMesh();
        foreach (var image in ClassicActorPictureImages())
        {
            image.Source = null;
            image.Visibility = Visibility.Collapsed;
        }

        ClassicActorPictures.Visibility = Visibility.Collapsed;
        ClassicActorPictureCaption.Text = string.Empty;
        ClassicActorPictureCaption.Visibility = Visibility.Collapsed;
    }

    /// <summary>
    ///     Cancels the drawing whose source the field holds, then disposes that source and clears the field: a source is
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

    /// <summary>The four picture images, in frame order (the XAML keeps their names <c>ClassicActorFacing1</c> to 4).</summary>
    private Image[] ClassicActorPictureImages()
    {
        return [ClassicActorFacing1, ClassicActorFacing2, ClassicActorFacing3, ClassicActorFacing4];
    }
}
