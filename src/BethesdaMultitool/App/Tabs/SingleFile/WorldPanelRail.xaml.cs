using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>
///     Declarative icon rail of the Explore &gt; Maps right pane (Settings / Inspection / Export toggles). The tab
///     constructs a <see cref="WorldPanelRailController" /> over it, which reaches the internal toggles, keeps their
///     checked state and answers their flips; no logic lives here, as in <see cref="WorldMapExportPanel" />.
/// </summary>
public sealed partial class WorldPanelRail : UserControl
{
    public WorldPanelRail()
    {
        InitializeComponent();
    }
}
