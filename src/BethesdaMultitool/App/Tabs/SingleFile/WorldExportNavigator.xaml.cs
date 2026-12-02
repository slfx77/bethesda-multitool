using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>
///     The Maps pane's Export section: a list of "Export as …" buttons (level 1) and the chosen type's page (level 2),
///     which slides in from the left over the list. Only the two levels' presentation lives here;
///     <see cref="WorldExportPaneController" /> decides what is listed, which page is open and what the preview does.
/// </summary>
public sealed partial class WorldExportNavigator : UserControl
{
    // The open panel's slot holding LivePreviewCheckBox, or null while the box is parked.
    private ContentPresenter? _livePreviewSlot;

    public WorldExportNavigator()
    {
        InitializeComponent();
    }

    /// <summary>Moves the Live preview check box into the open type panel's slot, above its Export button.</summary>
    /// <param name="slot">The panel's <c>LivePreviewSlot</c>.</param>
    internal void SeatLivePreview(ContentPresenter slot)
    {
        if (ReferenceEquals(slot, _livePreviewSlot))
        {
            return;
        }

        if (_livePreviewSlot is { } previous)
        {
            previous.Content = null;
        }
        else
        {
            LivePreviewParking.Child = null;
        }

        _livePreviewSlot = slot;
        slot.Content = LivePreviewCheckBox;
    }

    /// <summary>Shows the list of export types and hides the page.</summary>
    internal void ShowList()
    {
        TypePageHost.Visibility = Visibility.Collapsed;
        TypeListHost.Visibility = Visibility.Visible;
    }

    /// <summary>Shows a type's page over the list, headed "Export as <c>type</c>".</summary>
    /// <param name="titleKey">The Resources.resw key of the page's heading.</param>
    /// <param name="panel">The type's settings panel, owned by its viewer or by the controller.</param>
    /// <param name="slide">True when the user just chose the type: the page slides in from the left.</param>
    internal void ShowPage(string titleKey, UIElement panel, bool slide)
    {
        RuntimeLocalization.SetText(TypeTitle, titleKey);
        if (!ReferenceEquals(TypePanelPresenter.Content, panel))
        {
            TypePanelPresenter.Content = panel;
        }

        TypeListHost.Visibility = Visibility.Collapsed;
        TypePageHost.Visibility = Visibility.Visible;
        if (slide)
        {
            // The host's ContentThemeTransition plays when its content changes, so re-seat the page.
            TypePageHost.Content = null;
            TypePageHost.Content = TypePage;
        }
    }
}
