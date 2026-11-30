using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace BethesdaMultitool;

/// <summary>
///     The quest page's faces: the candidate face shown, its caption, and previous and next buttons that step through
///     every candidate face of every face action of the quest (op 55, op 63), with the files not drawn under them.
///     The cursor (<see cref="DaggerfallQuestFaceCursor" />) decides which face is shown, what the caption says and
///     where the buttons go; the pixels come drawn from the preparation (<see cref="DaggerfallQuestFaceGallery" />).
///     Code-built like <see cref="DaggerfallQuestPage" />; it reads no source and owns no lease. Use on the UI thread.
/// </summary>
internal sealed class DaggerfallQuestFaceStrip : UserControl
{
    // Segoe Fluent Icons ChevronLeft and ChevronRight: the < and > the owner asked for
    // (verdict-daggerfall-10-dialogue).
    private const string PreviousGlyph = "\uE76B";
    private const string NextGlyph = "\uE76C";

    private readonly Image _face = new()
    {
        Stretch = Stretch.None,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(8, 0, 8, 0)
    };

    private readonly TextBlock _caption = new()
    {
        TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(12, 0, 0, 0)
    };

    private readonly TextBlock _notDrawn = new()
    {
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 4, 0, 0),
        Visibility = Visibility.Collapsed
    };

    private readonly Button _previous = new()
    {
        Content = new FontIcon { Glyph = PreviousGlyph },
        VerticalAlignment = VerticalAlignment.Center
    };

    private readonly Button _next = new()
    {
        Content = new FontIcon { Glyph = NextGlyph },
        VerticalAlignment = VerticalAlignment.Center
    };

    private DaggerfallQuestFaceCursor? _cursor;

    /// <summary>Creates the face, its caption and the two buttons; shows nothing yet.</summary>
    /// <param name="automationPrefix">The page's automation prefix (<c>Records.Quest</c>, <c>Assets.Quest</c>).</param>
    /// <exception cref="ArgumentException">The prefix is blank.</exception>
    internal DaggerfallQuestFaceStrip(string automationPrefix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(automationPrefix);
        AutomationProperties.SetAutomationId(this, automationPrefix + ".Faces");
        AutomationProperties.SetAutomationId(_face, automationPrefix + ".Faces.Image");
        AutomationProperties.SetAutomationId(_caption, automationPrefix + ".Faces.Caption");
        AutomationProperties.SetAutomationId(_notDrawn, automationPrefix + ".Faces.NotDrawn");
        AutomationProperties.SetAutomationId(_previous, automationPrefix + ".Faces.Previous");
        AutomationProperties.SetAutomationId(_next, automationPrefix + ".Faces.Next");
        AutomationProperties.SetLiveSetting(_caption, AutomationLiveSetting.Polite);
        RuntimeLocalization.Set(this, AutomationProperties.NameProperty, DaggerfallQuestFaceCursor.StripNameKey);
        RuntimeLocalization.Set(_previous, AutomationProperties.NameProperty, DaggerfallQuestFaceCursor.PreviousKey);
        RuntimeLocalization.Set(_previous, ToolTipService.ToolTipProperty, DaggerfallQuestFaceCursor.PreviousKey);
        RuntimeLocalization.Set(_next, AutomationProperties.NameProperty, DaggerfallQuestFaceCursor.NextKey);
        RuntimeLocalization.Set(_next, ToolTipService.ToolTipProperty, DaggerfallQuestFaceCursor.NextKey);
        _previous.Click += OnPreviousClick;
        _next.Click += OnNextClick;

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(_face, 1);
        Grid.SetColumn(_next, 2);
        Grid.SetColumn(_caption, 3);
        row.Children.Add(_previous);
        row.Children.Add(_face);
        row.Children.Add(_next);
        row.Children.Add(_caption);

        var layout = new StackPanel { Margin = new Thickness(12, 8, 12, 0) };
        layout.Children.Add(row);
        layout.Children.Add(_notDrawn);
        Content = layout;
        Visibility = Visibility.Collapsed;
    }

    /// <summary>
    ///     Shows a quest's faces from the first, or hides the strip for null or a quest without a face action.
    /// </summary>
    /// <param name="gallery">The prepared faces, or null.</param>
    internal void Show(DaggerfallQuestFaceGallery? gallery)
    {
        if (gallery is null || gallery.IsEmpty)
        {
            _cursor = null;
            _face.Source = null;
            RuntimeLocalization.SetRaw(_caption, TextBlock.TextProperty, string.Empty);
            RuntimeLocalization.SetRaw(_notDrawn, TextBlock.TextProperty, string.Empty);
            _notDrawn.Visibility = Visibility.Collapsed;
            Visibility = Visibility.Collapsed;
            return;
        }

        _cursor = new DaggerfallQuestFaceCursor(gallery);
        if (_cursor.NotDrawn() is { } notDrawn)
        {
            RuntimeLocalization.Bind(_notDrawn, TextBlock.TextProperty, catalog => notDrawn.Resolve(catalog));
            _notDrawn.Visibility = Visibility.Visible;
        }
        else
        {
            RuntimeLocalization.SetRaw(_notDrawn, TextBlock.TextProperty, string.Empty);
            _notDrawn.Visibility = Visibility.Collapsed;
        }

        Visibility = Visibility.Visible;
        Render(announce: false);
    }

    private void OnPreviousClick(object sender, RoutedEventArgs args)
    {
        Step(-1);
    }

    private void OnNextClick(object sender, RoutedEventArgs args)
    {
        Step(1);
    }

    private void Step(int delta)
    {
        if (_cursor is not { CanStep: true } cursor)
        {
            return;
        }

        cursor.Step(delta);
        Render(announce: true);
    }

    /// <summary>
    ///     Draws the cursor's picture and caption, enables the buttons when there is somewhere to go, and after a step
    ///     announces the new caption.
    /// </summary>
    private void Render(bool announce)
    {
        if (_cursor is not { } cursor)
        {
            return;
        }

        _previous.IsEnabled = cursor.CanStep;
        _next.IsEnabled = cursor.CanStep;
        if (cursor.Current is not { } picture || cursor.Caption() is not { } caption)
        {
            _face.Source = null;
            _face.Visibility = Visibility.Collapsed;
            RuntimeLocalization.SetRaw(_caption, TextBlock.TextProperty, string.Empty);
            return;
        }

        _face.Source = AssetBitmapFactory.FromPremultipliedBgra(picture.Width, picture.Height,
            picture.PremultipliedBgra);
        _face.Visibility = Visibility.Visible;
        RuntimeLocalization.Bind(_caption, TextBlock.TextProperty, catalog => caption.Resolve(catalog));
        RuntimeLocalization.Bind(_face, AutomationProperties.NameProperty, catalog => caption.Resolve(catalog));
        if (announce)
        {
            FrameworkElementAutomationPeer.CreatePeerForElement(_caption)
                .RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }
}
