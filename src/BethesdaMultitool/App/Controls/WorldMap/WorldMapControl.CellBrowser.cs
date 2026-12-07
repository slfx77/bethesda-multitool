using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using Microsoft.UI.Xaml;

namespace BethesdaMultitool;

public sealed partial class WorldMapControl
{
    private async void InteriorsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_data is null || _data.InteriorCells.Count == 0) return;
        ShowCellBrowser("Interior cells");
        await CellList.PopulateAsync(_data.InteriorCells, CellListControl.CellListMode.Interiors, _data);
    }

    private async void AllCellsButton_Click(object sender, RoutedEventArgs e)
    {
        if (_data is null || _data.AllCells.Count == 0) return;
        ShowCellBrowser("All cells");
        await CellList.PopulateAsync(_data.AllCells, CellListControl.CellListMode.AllCells, _data);
    }

    private void ShowCellBrowser(string header)
    {
        DismissPicker();
        CellBrowserHeader.Text = header;
        CellBrowserPanel.Visibility = Visibility.Visible;
        CellList.FocusSearch();
        UpdateZoomButtons();
    }

    private void WorldspacesButton_Click(object sender, RoutedEventArgs e)
    {
        if (WorldspaceComboBox.Items.Count == 0) return;
        DismissPicker();
        WorldspaceBrowserPanel.Visibility = Visibility.Visible;
        WorldspaceList.FocusSearch();
        UpdateZoomButtons();
    }

    private void CellBrowserCloseButton_Click(object sender, RoutedEventArgs e) => DismissPicker(focus: true);

    private void WorldspaceBrowserCloseButton_Click(object sender, RoutedEventArgs e) => DismissPicker(focus: true);

    private bool PickerVisible => CellBrowserPanel.Visibility == Visibility.Visible ||
                                  WorldspaceBrowserPanel.Visibility == Visibility.Visible;

    internal bool DismissPicker(bool focus = false)
    {
        if (!PickerVisible) return false;
        CellBrowserPanel.Visibility = WorldspaceBrowserPanel.Visibility = Visibility.Collapsed;
        CellList.Clear();
        UpdateZoomButtons();
        if (focus) MapCanvas.Focus(FocusState.Programmatic);
        return true;
    }

    private void WorldspaceList_WorldspaceActivated(object? sender, int comboIndex)
    {
        if (WorldspaceBrowserPanel.Visibility != Visibility.Visible) return;
        DismissPicker(focus: true);
        if (_state.Mode != ViewMode.WorldOverview || WorldspaceComboBox.SelectedIndex != comboIndex)
            NotifyBeforeNavigate();
        NavigateToWorldspace(comboIndex);
    }

    private void CellList_CellActivated(object? sender, CellRecord cell)
    {
        if (CellBrowserPanel.Visibility != Visibility.Visible || _data is null) return;
        DismissPicker(focus: true);
        NotifyBeforeNavigate();
        var suppress = _suppressNavEvents;
        _suppressNavEvents = true;
        try
        {
            if (!cell.IsInterior && _data.ExteriorWorldspaceIndex(cell) is var index && index >= 0)
                WorldspaceComboBox.SelectedIndex = index;
            NavigateToCell(cell);
        }
        finally { _suppressNavEvents = suppress; }
        InspectCell?.Invoke(this, cell);
    }
}
