using System.Xml.Linq;
using BethesdaMultitool.Core.Localization;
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
    private static readonly XNamespace LocalizationNs = "using:BethesdaMultitool.Localization";

    /// <summary>The 2D map's picker and the 3D view's, which mirrors it.</summary>
    public static TheoryData<string> Pickers => ["WorldMapControl.xaml", "WorldView3DControl.xaml"];

    [Theory]
    [MemberData(nameof(Pickers))]
    public void BothViewersUseButtonsAndOfferCloseWithoutASelection(string file)
    {
        var document = XDocument.Parse(SourceContract.ReadAppSource(file));
        XElement Named(string name) => document.Descendants().Single(e => (string?)e.Attribute(XamlNs + "Name") == name);
        Assert.Equal("Collapsed", (string?)Named("WorldspaceComboBox").Attribute("Visibility"));
        foreach (var name in new[] { "WorldspacesButton", "InteriorsButton", "AllCellsButton" })
            Assert.Equal("Button", Named(name).Name.LocalName);
        foreach (var name in new[] { "WorldspaceBrowserCloseButton", "CellBrowserCloseButton" })
        {
            var uid = (string?)Named(name).Attribute(LocalizationNs + "RuntimeLocalization.Uid");
            Assert.Equal(Path.GetFileNameWithoutExtension(file) + "_" + name, uid);
            Assert.Equal("Close", EnglishResources.All[uid + ".Content"]);
        }
    }

    [Fact]
    public void SearchRowsOfferTheWholeWorldspaceNameOnHover()
    {
        var list = XDocument.Parse(SourceContract.ReadAppSource("WorldspaceListControl.xaml"));
        foreach (var property in new[] { "EditorId", "DisplayName" })
        {
            var binding = "{Binding " + property + "}";
            var text = list.Descendants().Single(e => (string?)e.Attribute("Text") == binding);
            Assert.Equal("CharacterEllipsis", (string?)text.Attribute("TextTrimming"));
            Assert.Equal(binding, (string?)text.Attribute("ToolTipService.ToolTip"));
        }
    }
}
