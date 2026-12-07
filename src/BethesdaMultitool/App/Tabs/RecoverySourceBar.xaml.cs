using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>Displays an editable recovery input with the compact source commands used by Explore.</summary>
public sealed partial class RecoverySourceBar : UserControl
{
    public RecoverySourceBar()
    {
        InitializeComponent();
        Loaded += BindCommands;
    }

    private void BindCommands(object sender, RoutedEventArgs args)
    {
        Loaded -= BindCommands;
        foreach (var command in Commands.OfType<AppBarButton>())
        {
            if (command.Tag is not string key) continue;
            RuntimeLocalization.Set(command, AppBarButton.LabelProperty, key);
            RuntimeLocalization.Set(command, AutomationProperties.NameProperty, key);
            RuntimeLocalization.Set(command, ToolTipService.ToolTipProperty, key);
        }
    }

    public TextBox PathInput
    {
        get => (TextBox)PathPresenter.Content;
        set
        {
            AutomationProperties.SetLabeledBy(value, SourceLabel);
            PathPresenter.Content = value;
        }
    }

    public IList<ICommandBarElement> Commands => SourceCommands.PrimaryCommands;
}
