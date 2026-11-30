using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using SharedPanelCollapseController = Slfx77.Multitool.WinUI.Layout.PanelCollapseController;

namespace BethesdaMultitool;

/// <summary>
///     The pre-plugin games' Actors view (see the XAML). It shows a game's <see cref="ClassicActorList" />, filters it
///     with the search box (<see cref="ClassicActorListPolicy" />), shows the selected actor's name, info line and
///     statistics, and hosts the centered preview; the tab decides what the preview draws (<see cref="SpritePreview" />
///     for a sprite actor, <see cref="MeshHost" /> for a Redguard mesh) and hears the selection through
///     <see cref="ActorSelected" />.
/// </summary>
public sealed partial class ClassicActorView : UserControl, IDisposable
{
    private readonly SharedPanelCollapseController _listCollapse;
    private readonly SharedPanelCollapseController _detailsCollapse;
    private ClassicActorList? _list;
    private ClassicActorRow[] _rows = [];
    private bool _showingVariants;

    /// <summary>Creates the view with no list.</summary>
    public ClassicActorView()
    {
        InitializeComponent();
        _listCollapse = new SharedPanelCollapseController(ListColumn, ListSplitter, ActorList, ListCollapsedStrip,
            ActorList.CollapseButton, ExpandListButton);
        _detailsCollapse = new SharedPanelCollapseController(DetailsColumn, DetailsSplitter, DetailsContent,
            DetailsCollapsedStrip, CollapseDetailsButton, ExpandDetailsButton);
        ActorList.SearchChanged += (_, _) => ApplySearch();
        ActorList.SelectionChanged += (_, _) => ActorSelected?.Invoke(this, EventArgs.Empty);
        SpritePreview.CatalogShown += (_, _) => ShowCatalog();
    }

    /// <summary>Raised when the user selects an actor (and once for the first actor a new list selects).</summary>
    internal event EventHandler? ActorSelected;

    /// <summary>The selected actor's index in the shown list, or -1.</summary>
    internal int SelectedActorIndex => ActorList.SelectedItem is ClassicActorRow row ? row.ActorIndex : -1;

    /// <summary>The selected actor, or null.</summary>
    internal ClassicActor? SelectedActor =>
        _list is { } list && SelectedActorIndex is var index and >= 0 ? list.Actors[index] : null;

    /// <summary>The sprite actor preview.</summary>
    internal SpriteActorPreview Preview => SpritePreview;

    /// <summary>The host the tab adds the Redguard scene viewer to.</summary>
    internal Grid MeshHost => MeshHostGrid;

    /// <summary>Shows a game's actors, selecting the first, and raises <see cref="ActorSelected" /> for it.</summary>
    /// <param name="list">The game's actors.</param>
    internal void ShowList(ClassicActorList list)
    {
        ArgumentNullException.ThrowIfNull(list);
        _list = list;
        // One object per row, handed over in one assignment: Fallout names two critters "Townsman" and many "Peasant",
        // and one UI Automation request for a list of equal strings stopped the window for over a minute (looks 71
        // and 83, November 23).
        _rows = new ClassicActorRow[list.Actors.Count];
        for (var i = 0; i < _rows.Length; i++)
        {
            _rows[i] = new ClassicActorRow(i, list.Actors[i].Name);
        }

        ActorList.Clear();
        ActorList.ShowRows(_rows, _rows.Length > 0 ? _rows[0] : null,
            ClassicActorListPolicy.CountText(_rows.Length, _rows.Length));
        // The first row is shown whether or not the list raises SelectionChanged for it (look 83, November 23).
        ActorSelected?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Forgets the list: its rows belong to the source they were read from.</summary>
    internal void ClearList()
    {
        _list = null;
        _rows = [];
        ActorList.Clear();
        ShowDetails(null);
    }

    /// <summary>Shows an actor's name, info line and statistics, or empties them.</summary>
    /// <param name="actor">The actor, or null.</param>
    internal void ShowDetails(ClassicActor? actor)
    {
        ActorName.Text = actor?.Name ?? string.Empty;
        var info = string.Empty;
        if (actor is not null)
        {
            info = actor.EditorId.Length > 0 ? $"{actor.Kind} \u00B7 {actor.EditorId}" : actor.Kind;
        }

        ActorInfo.Text = info;
        // A column no code of the game reads is marked so, rather than being dressed up as an attribute.
        StatisticsList.ItemsSource = actor?.Stats
            .Select(static stat => new ActorStatisticRow(
                stat.IsNamed ? stat.Name : stat.Name + " (not read by the game)", stat.Value))
            .ToArray();
        VariantComboBox.Visibility = Visibility.Collapsed;
        PreviewNotes.Text = string.Empty;
    }

    /// <summary>Shows the sprite preview, the mesh host, or neither (a message instead).</summary>
    /// <param name="sprite">Whether the sprite preview is shown.</param>
    /// <param name="mesh">Whether the mesh host is shown.</param>
    internal void ShowPreview(bool sprite, bool mesh)
    {
        SpritePreview.Visibility = sprite ? Visibility.Visible : Visibility.Collapsed;
        MeshHostGrid.Visibility = mesh ? Visibility.Visible : Visibility.Collapsed;
        if (sprite || mesh)
        {
            PreviewMessage.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>Shows a line in the preview card in place of the actor.</summary>
    /// <param name="text">The line; empty hides it.</param>
    internal void ShowPreviewMessage(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        PreviewMessage.Text = text;
        PreviewMessage.Visibility = text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Starts or stops the preview's frame stepping with the Actors tab's presentation.</summary>
    /// <param name="active">Whether the view is presented.</param>
    internal void SetPresentationActive(bool active) =>
        SpritePreview.SetPresentationActive(active && SpritePreview.Visibility == Visibility.Visible);

    /// <summary>Releases the preview and the panel collapse controllers; the tab calls it once, at its retirement.</summary>
    public void Dispose()
    {
        SpritePreview.Clear();
        _listCollapse.Dispose();
        _detailsCollapse.Dispose();
    }

    /// <summary>Shows the rows whose name holds the search text, keeping the selected row when it still shows.</summary>
    private void ApplySearch()
    {
        if (_list is not { } list)
        {
            return;
        }

        var shown = ClassicActorListPolicy.Filter(list, ActorList.SearchText).Select(index => _rows[index]).ToArray();
        var selected = ActorList.SelectedItem is ClassicActorRow row && shown.Contains(row) ? row : null;
        ActorList.ShowRows(shown, selected, ClassicActorListPolicy.CountText(shown.Length, _rows.Length));
    }

    /// <summary>Shows the preview catalog's variants (Fallout's weapon codes) and notes in the Display section.</summary>
    private void ShowCatalog()
    {
        var catalog = SpritePreview.Catalog;
        _showingVariants = true;
        try
        {
            var many = catalog is { Variants.Count: > 1 };
            VariantComboBox.Visibility = many ? Visibility.Visible : Visibility.Collapsed;
            VariantComboBox.Header = catalog?.VariantHeading;
            VariantComboBox.ItemsSource = many ? catalog!.Variants.ToArray() : null;
            VariantComboBox.SelectedIndex = many ? SpritePreview.Variant : -1;
        }
        finally
        {
            _showingVariants = false;
        }

        PreviewNotes.Text = catalog is null ? string.Empty : string.Join(Environment.NewLine, catalog.Notes);
    }

    private void VariantComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_showingVariants && VariantComboBox.SelectedIndex >= 0)
        {
            SpritePreview.SelectVariant(VariantComboBox.SelectedIndex);
        }
    }

    /// <summary>Names the two sections as the plugin games' details card does, and opens on Display.</summary>
    private void SectionSelector_Loaded(object sender, RoutedEventArgs e)
    {
        RuntimeLocalization.Set(DisplaySectionItem, SelectorBarItem.TextProperty, "ActorDetails_Display.Header");
        RuntimeLocalization.Set(StatisticsSectionItem, SelectorBarItem.TextProperty, "ActorDetails_Statistics.Header");
        SectionSelector.SelectedItem ??= DisplaySectionItem;
    }

    private void SectionSelector_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        var statistics = sender.SelectedItem == StatisticsSectionItem;
        DisplaySection.Visibility = statistics ? Visibility.Collapsed : Visibility.Visible;
        StatisticsSection.Visibility = statistics ? Visibility.Visible : Visibility.Collapsed;
    }
}
