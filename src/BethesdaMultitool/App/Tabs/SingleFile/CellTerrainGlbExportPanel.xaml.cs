using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>
///     Declarative panel of "Export as GLB (cell terrain)". <see cref="CellTerrainGlbExportDriver" /> constructs it,
///     fills it and wires its controls; no logic here, as with the PNG export panels.
/// </summary>
public sealed partial class CellTerrainGlbExportPanel : UserControl
{
    public CellTerrainGlbExportPanel()
    {
        InitializeComponent();
    }
}
