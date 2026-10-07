using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>Checks the WinUI-only retained-control topology that the portable test target cannot instantiate.</summary>
/// <remarks>Source ownership behavior is covered by BethesdaBrowseSourceTests; policy and status use executable Core tests.</remarks>
public sealed class ExploreShellMarkupSourceContractTests
{
    /// <summary>Explore owns the only source toolbar and mounts one rich document plus the retained Assets control.</summary>
    [Fact]
    public void Workspace_OwnsTheOnlySourceToolbarAndBothRetainedPanes()
    {
        var explore = XDocument.Parse(SourceContract.ReadAppSource("ExploreTab.xaml"));
        var assets = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));
        Assert.Single(explore.Descendants().Where(element => element.Name.LocalName == "SourceToolbar"));
        Assert.Single(explore.Descendants().Where(element => element.Name.LocalName == "SingleFileTab"));
        Assert.Single(explore.Descendants().Where(element => element.Name.LocalName == "AssetBrowserTab"));
        Assert.DoesNotContain(assets.Descendants(), element => element.Name.LocalName is "SourceToolbar" or "TabView");
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        Assert.DoesNotContain(assets.Descendants(), element => (string?)element.Attribute(xaml + "Name") is
            "SourcePathTextBox" or "RecordTreeView" or "RecordDetailGrid");
        Assert.DoesNotContain(assets.Descendants(), element => element.Name.LocalName == "KeyboardAccelerator" &&
            (string?)element.Attribute("Key") == "O");
    }

    /// <summary>The ownership cleanup retains the classic map, gallery, media, native preview and export controls.</summary>
    [Fact]
    public void Assets_RetainsMapPreviewExportAndPersistentCacheControls()
    {
        var document = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var names = document.Descendants().Select(element => (string?)element.Attribute(xaml + "Name")).ToHashSet();
        foreach (var name in new[] { "WorkspaceMapPane", "Level2dMap", "AssetColumns", "AssetTreeView",
                     "AssetGalleryView", "ImagePreview", "NativeAudioPreview", "NativeVideoPreview",
                     "ShadowkeyNativePreview", "MeshSceneViewer", "ClearThumbnailCacheButton", "OpenSelectedArchiveButton" })
        {
            Assert.Contains(name, names);
        }
        Assert.Contains(document.Descendants(), element => (string?)element.Attribute("Click") == "ExtractSelected_Click");
        Assert.Contains(document.Descendants(), element => (string?)element.Attribute("Click") == "ConvertSelectedDdx_Click");
    }
}
