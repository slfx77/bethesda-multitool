using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The worldspace pickers of the 2D map and the 3D view trim their selected entry with an ellipsis and carry the
///     whole entry as the box's tooltip, where they cannot run headless (App/** is compiled by no test). Look 96 of
///     November 24 (New Vegas, 2D map): the box, at most 240 DIP wide, showed "Mojave Wasteland (WastelandN", cut at
///     its edge, for an entry that goes on with the worldspace's cell count. The items stay strings, so the rows'
///     accessible names and the profiler's worldspace names are unchanged.
/// </summary>
public sealed class WorldspacePickerTrimmingSourceContractTests
{
    private static readonly XNamespace XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>The 2D map's picker and the 3D view's, which mirrors it.</summary>
    public static TheoryData<string> Pickers => ["WorldMapControl.xaml", "WorldView3DControl.xaml"];

    /// <summary>
    ///     One trimmed, unwrapped line per entry, and the selected entry as the box's tooltip. Near miss: a wider
    ///     MaxWidth (still cuts a longer name) or a template that wraps (two lines in a one-line toolbar).
    /// </summary>
    /// <param name="file">The control's XAML file.</param>
    [Theory]
    [MemberData(nameof(Pickers))]
    public void ThePickerTrimsItsEntryAndShowsItWhole(string file)
    {
        var document = XDocument.Parse(SourceContract.ReadAppSource(file));
        var picker = document.Descendants().Single(element => element.Name.LocalName == "ComboBox" &&
            (string?)element.Attribute(XamlNs + "Name") == "WorldspaceComboBox");

        Assert.Equal("{x:Bind WorldspaceComboBox.SelectedItem, Mode=OneWay}",
            (string?)picker.Attribute("ToolTipService.ToolTip"));
        var template = picker.Elements().Single(element => element.Name.LocalName == "ComboBox.ItemTemplate")
            .Elements().Single(element => element.Name.LocalName == "DataTemplate");
        var text = Assert.Single(template.Elements());
        Assert.Equal("TextBlock", text.Name.LocalName);
        Assert.Equal("{Binding}", (string?)text.Attribute("Text"));
        Assert.Equal("NoWrap", (string?)text.Attribute("TextWrapping"));
        Assert.Equal("CharacterEllipsis", (string?)text.Attribute("TextTrimming"));
    }
}
