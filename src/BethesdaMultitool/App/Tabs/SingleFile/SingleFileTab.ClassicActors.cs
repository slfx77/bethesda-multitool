using System.Globalization;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Imaging;
using BethesdaMultitool.Core.Media.Sprite;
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
///         ⚠ Unnamed stat columns keep the ordinal labels the model gives them. The monster table
///         has 17 columns and the reader names five; presenting the rest under invented names would
///         put a hypothesis on screen, where it outlives the note explaining it. They are shown as
///         <c>Stat N</c> so a reader can see the value without being told what it means.
///     </para>
/// </summary>
public sealed partial class SingleFileTab
{
    /// <summary>The list currently on screen, so a selection can find its actor again.</summary>
    private ClassicActorList? _classicActors;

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
            // An unnamed column is marked so, rather than being dressed up as an attribute.
            var label = stat.IsNamed ? stat.Name : stat.Name + " (unnamed)";
            ClassicActorStats.Items.Add(
                string.Create(CultureInfo.InvariantCulture, $"{label}: {stat.Value}"));
        }

        // A template whose atlas the install holds is drawn off the UI thread; a newer selection drops the drawing.
        if (_classicActors.Actors[index].Picture is { } picture && _session.FilePath is { Length: > 0 } root)
        {
            _ = ShowClassicActorPicturesAsync(root, picture.Atlas);
        }
    }

    /// <summary>
    ///     Draws a template's four standing facings on the thread pool and shows them unless a newer selection replaced
    ///     this one; a failure that the drawing does not state in its caption is logged. The drawing never disposes its
    ///     source: the source stays in the field until <see cref="ReleaseClassicActorPictureDrawing" /> or the tab's
    ///     disposal removes and disposes it. Nothing awaits between the release of the previous source and the store of
    ///     this one, so a second selection cannot interleave there.
    /// </summary>
    /// <param name="root">The install root: the JAR, or the folder it was unpacked into.</param>
    /// <param name="atlas">The template's sprite set.</param>
    /// <returns>The drawing; it faults only when memory runs out.</returns>
    private async Task ShowClassicActorPicturesAsync(string root, string atlas)
    {
        ReleaseClassicActorPictureDrawing();
        var cancellation = new CancellationTokenSource();
        _classicActorPictureCancellation = cancellation;
        var token = cancellation.Token;
        try
        {
            var pictures = await Task.Run(() => OblivionMobileActorListBuilder.DrawFromInstall(root, atlas), token);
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
    ///     Shows the caption and each drawn facing side by side at the largest whole scale, at most 4, at which they fit the
    ///     stats column's width in device pixels, enlarged point-sampled, their actor points on one row
    ///     (<see cref="OblivionMobileActorPicture.TopOffsets" />); a facing without a picture is collapsed.
    /// </summary>
    /// <param name="pictures">The pictures.</param>
    private void PresentClassicActorPictures(OblivionMobileActorPictures pictures)
    {
        ClassicActorPictureCaption.Text = pictures.Caption;
        ClassicActorPictureCaption.Visibility = Visibility.Visible;

        var drawn = pictures.Facings.Where(static facing => facing.Rgba is not null).ToList();
        if (drawn.Count == 0)
        {
            ClassicActorPictures.Visibility = Visibility.Collapsed;
            return;
        }

        var scale = XamlRoot?.RasterizationScale ?? 1.0;
        var needed = drawn.Sum(static facing => facing.Width) + 8.0 * (drawn.Count - 1) * scale;
        var available = ClassicActorStats.ActualWidth * scale;
        var factor = available > 0 && needed > 0 ? (int)Math.Clamp(Math.Floor(available / needed), 1, 4) : 1;
        var offsets = OblivionMobileActorPicture.TopOffsets(pictures.Facings);
        var images = ClassicActorFacingImages();
        for (var i = 0; i < images.Length; i++)
        {
            var image = images[i];
            if (i >= pictures.Facings.Count || pictures.Facings[i] is not { Rgba: { } rgba } facing)
            {
                image.Source = null;
                image.Visibility = Visibility.Collapsed;
                continue;
            }

            var width = facing.Width * factor;
            var height = facing.Height * factor;
            var scaled = TravelsScreenPlaces.Scale(rgba, facing.Width, facing.Height, factor);
            image.Source = AssetBitmapFactory.FromPremultipliedBgra(width, height, PremultipliedBgra.FromRgba(scaled));
            image.Width = width / scale;
            image.Height = height / scale;
            image.Margin = new Thickness(0, offsets[i] * factor / scale, 0, 0);
            AutomationProperties.SetName(image, OblivionMobileActorPicture.FacingName(facing.Facing));
            image.Visibility = Visibility.Visible;
        }

        ClassicActorPictures.Visibility = Visibility.Visible;
    }

    /// <summary>Cancels a running drawing and hides the pictures and their caption.</summary>
    private void HideClassicActorPictures()
    {
        ReleaseClassicActorPictureDrawing();
        foreach (var image in ClassicActorFacingImages())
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

    /// <summary>The four facing images, in facing order.</summary>
    private Image[] ClassicActorFacingImages()
    {
        return [ClassicActorFacing1, ClassicActorFacing2, ClassicActorFacing3, ClassicActorFacing4];
    }
}
