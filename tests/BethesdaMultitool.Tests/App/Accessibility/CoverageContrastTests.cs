using System.Xml.Linq;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App.Accessibility;

public sealed class CoverageContrastTests
{
    [Fact]
    public void CoverageTableHeaderRemainsReadableWhenPressedInEitherTheme()
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var page = XDocument.Parse(SourceContract.ReadAppSource("SingleFileTab.xaml"));
        var details = page.Descendants().Single(element => (string?)element.Attribute(xaml + "Name") == "CoverageDetails");
        var header = details.Descendants().Single(element =>
            (string?)element.Attribute("Style") == "{StaticResource ColumnHeaderGridStyle}");
        Assert.Equal("{ThemeResource SubtleFillColorSecondaryBrush}", (string?)header.Attribute("Background"));

        foreach (var theme in new[] { ContrastTheme.Dark, ContrastTheme.Light })
        {
            // NavigationViewContentBackground uses LayerFillColorDefaultBrush (WinUI 2.3.6 generic.xaml).
            // The shell, TabView content presenter and Coverage grids add no other fill.
            var navigationFill = WcagContrast.ParseXamlColor(theme == ContrastTheme.Dark ? "#4C3A3A3A" : "#80FFFFFF");
            foreach (var backdrop in AppColorContrast.Bases(theme))
            {
                var pane = WcagContrast.Over(navigationFill, backdrop.Color);
                var band = WcagContrast.Over(AppColorContrast.SubtleFillColorSecondary(theme), pane);
                var pressed = WcagContrast.Over(AppColorContrast.ControlFillColorTertiary(theme), band);
                var text = WcagContrast.Over(AppColorContrast.TextFillColorSecondary(theme), pressed);
                var ratio = WcagContrast.Ratio(text, pressed);
                Assert.True(ratio >= AppColorContrast.Threshold(ContrastKind.Text),
                    $"Coverage sort button pressed in {theme}, {backdrop.Name}: {text} on {pressed} = {ratio:F2}:1");
            }
        }
    }
}
