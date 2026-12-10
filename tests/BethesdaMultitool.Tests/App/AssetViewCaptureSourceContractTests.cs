using System.Xml.Linq;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the wiring of Save pictures' Save view as PNG in Explore > Assets (AssetViewCapture, its markup in Shared's
///     render pane and the tab's calls), which runs in no test because App/** is not compiled into the test framework.
///     The pane itself is Shared's (SceneRenderPane); the capture is the viewer's existing CapturePngAsync.
/// </summary>
public sealed class AssetViewCaptureSourceContractTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>
    ///     The expander sits under Model details in the preview's second row, hidden and closed until a scene is shown,
    ///     and holds Shared's render pane under the Assets prefix with Save view as its Capture and no Camera. Near miss:
    ///     the pane given the viewer's camera commands again, or the expander open by default, pushing the frame and
    ///     palette rows down the narrow preview column.
    /// </summary>
    [Fact]
    public void TheExpanderHoldsTheSharedPaneUnderModelDetails()
    {
        var document = Markup();
        Assert.Equal("using:Slfx77.Multitool.WinUI.Rendering",
            (string?)document.Root?.Attribute(XNamespace.Xmlns + "rendering"));

        var expander = Named(document, "RenderPictures");
        Assert.Equal("Expander", expander.Name.LocalName);
        var details = Named(document, "ModelDetails");
        Assert.Same(details.Parent, expander.Parent);
        Assert.Contains(details, expander.ElementsBeforeSelf());
        Assert.Equal("1", Attribute(expander.Parent!, "Grid.Row"));
        Assert.Equal("PreviewSurfaces", (string?)expander.Parent!.Parent?.Attribute(Xaml + "Name"));
        Assert.Equal("Collapsed", Attribute(expander, "Visibility"));
        Assert.Equal("False", Attribute(expander, "IsExpanded"));
        Assert.Equal("AssetPreview_RenderPictures", Attribute(expander, "RuntimeLocalization.Uid"));
        Assert.Equal("Assets.Render.Expander", Attribute(expander, "AutomationProperties.AutomationId"));

        var pane = Named(document, "AssetRenderPane");
        Assert.Equal("SceneRenderPane", pane.Name.LocalName);
        Assert.Equal("using:Slfx77.Multitool.WinUI.Rendering", pane.Name.NamespaceName);
        Assert.Same(expander, pane.Parent);
        Assert.Equal("Assets.Render", Attribute(pane, "AutomationPrefix"));
        Assert.DoesNotContain(pane.Elements(), static element => element.Name.LocalName == "SceneRenderPane.Camera");
        Assert.Null(Attribute(pane, "Camera"));

        var save = Named(document, "SaveViewButton");
        Assert.Equal("Button", save.Name.LocalName);
        Assert.Equal("SceneRenderPane.Capture", save.Parent?.Name.LocalName);
        Assert.Same(pane, save.Parent?.Parent);
        Assert.Equal("AssetPreview_SaveView", Attribute(save, "RuntimeLocalization.Uid"));
        Assert.Equal("SaveView_Click", Attribute(save, "Click"));
        Assert.Equal("Assets.SaveView", Attribute(save, "AutomationProperties.AutomationId"));
    }

    /// <summary>
    ///     The pane shows why the view cannot be saved in place of the button while the viewer's notified render state is
    ///     not Ready, and clears it when it is; the tab attaches the viewer when it realizes it. Near miss: a button that
    ///     captures a viewer still drawing its first frame, or one that never appears because the state was never followed.
    /// </summary>
    [Fact]
    public void TheReasonFollowsTheViewersRenderState()
    {
        var capture = SourceContract.ReadAppSource("AssetViewCapture.cs");
        var availability = SourceContract.Extract(capture, "private void ShowAvailability()", "\n    }\n");
        SourceContract.AssertOrder(availability, "if (_renderState == BethesdaSceneViewerRenderState.Ready)",
            "RuntimeLocalization.SetRaw(AssetRenderPane, SceneRenderPane.UnavailableReasonProperty, null);", "else",
            "RuntimeLocalization.Set(AssetRenderPane, SceneRenderPane.UnavailableReasonProperty,",
            "\"AssetPreview_SaveViewUnavailable\"");
        var changed = SourceContract.Extract(capture, "private void Viewer_RenderStateChanged(", "\n    }\n");
        SourceContract.AssertOrder(changed, "_renderState = args.State;", "ShowAvailability();");
        var attach = SourceContract.Extract(capture, "internal void Attach(BethesdaSceneViewerControl viewer)", "\n    }\n");
        SourceContract.AssertOrder(attach, "_renderState = viewer.RenderState;",
            "viewer.RenderStateChanged += Viewer_RenderStateChanged;");
        var show = SourceContract.Extract(capture, "internal void Show(AssetNode node)", "\n    }\n");
        SourceContract.AssertOrder(show, "ShowAvailability();", "RenderPictures.Visibility = Visibility.Visible;");
        var save = SaveViewAsync(capture);
        Assert.Contains("_renderState != BethesdaSceneViewerRenderState.Ready", save, StringComparison.Ordinal);

        var realize = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs"),
            "private BethesdaSceneViewerControl? RealizeMeshViewer()", "\n    }\n");
        SourceContract.AssertOrder(realize, "FindName(nameof(MeshSceneViewer))",
            "viewer.AttachRenderSession(new BethesdaViewerRenderSession12());", "_viewCapture.Attach(viewer);",
            "_meshViewer = viewer;");
    }

    /// <summary>
    ///     Save view: the save picker with the catalog's file type and the file's stem, then the viewer's existing frame
    ///     capture, then the write, then the saved line; it never reads Model Tools' capture switch. Near miss: Model
    ///     Tools' hard-coded "PNG Image" choice, or its NativeCaptureOutput environment variable carried over.
    /// </summary>
    [Fact]
    public void SaveViewPicksThenCapturesThenWrites()
    {
        var capture = SourceContract.ReadAppSource("AssetViewCapture.cs");
        SourceContract.AssertOrder(SaveViewAsync(capture), "path = await PickPngAsync(node);",
            "replacing = HasContent(path);", "var png = await viewer.CapturePngAsync();",
            "await File.WriteAllBytesAsync(path, png);",
            "RuntimeLocalization.SetText(AssetPreviewStatusText, \"AssetPreview_SavedView\", path);");

        var picker = SourceContract.Extract(capture, "private static async Task<string?> PickPngAsync(AssetNode node)",
            "\n    }\n");
        SourceContract.AssertOrder(picker, "new FileSavePicker",
            "SuggestedFileName = Path.GetFileNameWithoutExtension(node.Name) + \".png\"",
            "picker.FileTypeChoices.Add(Strings.Get(\"AssetPreview_PngFileType\"), [\".png\"]);",
            "InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(FalloutApp.Current.MainWindow));",
            "await picker.PickSaveFileAsync();");
        Assert.DoesNotContain("PNG Image", capture, StringComparison.Ordinal);
        Assert.DoesNotContain("EnvironmentVariables", capture, StringComparison.Ordinal);
        Assert.DoesNotContain("NativeCaptureOutput", capture, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A failed capture or write deletes the chosen file only while it is still empty, as the picker created it, and
    ///     never a file that had content before; the failure line names files inside the opened source and the log keeps
    ///     it whole. Near miss: an empty .png left behind, or a picture the person chose to replace deleted.
    /// </summary>
    [Fact]
    public void AFailedSaveLeavesNoEmptyPicture()
    {
        var capture = SourceContract.ReadAppSource("AssetViewCapture.cs");
        SourceContract.AssertOrder(SaveViewAsync(capture),
            "catch (Exception failure) when (failure is not OutOfMemoryException)", "DeleteIfEmpty(path, replacing);",
            "Logger.Instance.Warn(", "var shown = SourcePathDisplay.Shorten(failure.Message, _session()?.SourcePath);",
            "RuntimeLocalization.SetText(AssetPreviewStatusText, \"AssetPreview_SaveViewFailed\", shown);");
        var delete = SourceContract.Extract(capture, "private static void DeleteIfEmpty(string? path, bool replacing)",
            "\n    }\n");
        SourceContract.AssertOrder(delete, "if (path is null || replacing)", "return;",
            "if (file.Exists && file.Length == 0)", "file.Delete();", "catch (IOException)",
            "catch (UnauthorizedAccessException)");
        var had = SourceContract.Extract(capture, "private static bool HasContent(string path)", "\n    }\n");
        Assert.Contains("return file.Exists && file.Length > 0;", had, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The expander follows the 3D viewer's scene: shown once a model's, a level's or an actor's scene is handed to the
    ///     viewer, hidden with the mesh, and its owner made beside Model details'. Near miss: Save view offered beside a
    ///     failure line with no scene drawn.
    /// </summary>
    [Fact]
    public void TheExpanderFollowsThePublishedScene()
    {
        var tab = SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs");
        SourceContract.AssertOrder(tab, "_modelDetails = CreateModelDetailsPanel();", "_viewCapture = CreateViewCapture();");
        var showMesh = SourceContract.Extract(tab, "private void ShowMeshOrLevel(AssetNode node)", "\n    }\n");
        SourceContract.AssertOrder(showMesh, "var viewer = RealizeMeshViewer();", "viewer.SetScene(scene);",
            "_modelDetails.Show(node, prepared.Details);", "_viewCapture.Show(node);");
        Assert.Equal(1, SourceContract.CountOccurrences(tab, "_viewCapture.Show("));

        var actors = SourceContract.ReadAppSource("AssetBrowserTab.Actors.cs");
        var showActor = SourceContract.Extract(actors, "private void ShowActor(AssetNode node)", "\n    }\n");
        SourceContract.AssertOrder(showActor, "var viewer = RealizeMeshViewer();", "viewer.SetScene(scene);",
            "_viewCapture.Show(node);");
        Assert.Equal(1, SourceContract.CountOccurrences(actors, "_viewCapture.Show("));

        var preview = SourceContract.ReadAppSource("AssetBrowserTab.Preview.cs");
        Assert.DoesNotContain("_viewCapture.Show(", preview, StringComparison.Ordinal);
        var hideMesh = SourceContract.Extract(preview, "private void HideMesh()", "\n    }\n");
        SourceContract.AssertOrder(hideMesh, "_meshLoad.Cancel();", "_modelDetails.Hide();", "_viewCapture.Hide();");
        Assert.Contains(
            "private async void SaveView_Click(object sender, RoutedEventArgs args) => await _viewCapture.SaveViewAsync();",
            preview, StringComparison.Ordinal);

        var capture = SourceContract.ReadAppSource("AssetViewCapture.cs");
        var hide = SourceContract.Extract(capture, "internal void Hide()", "\n    }\n");
        Assert.Contains("RenderPictures.Visibility = Visibility.Collapsed;", hide, StringComparison.Ordinal);
    }

    /// <summary>Save view's strings, in US English.</summary>
    [Fact]
    public void TheSaveViewStringsAreEnglish()
    {
        var all = EnglishResources.All;
        Assert.Equal("Save pictures", all["AssetPreview_RenderPictures.Header"]);
        Assert.Equal("Save view as PNG", all["AssetPreview_SaveView.Content"]);
        Assert.Equal("Save the 3D view as a PNG picture",
            all["AssetPreview_SaveView.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"]);
        Assert.Equal("The view can be saved once the model is drawn.", all["AssetPreview_SaveViewUnavailable"]);
        Assert.Equal("PNG picture", all["AssetPreview_PngFileType"]);
        Assert.Equal("Saved {0}", all["AssetPreview_SavedView"]);
        Assert.Equal("The view could not be saved: {0}", all["AssetPreview_SaveViewFailed"]);
    }

    /// <summary>Save view's handler body, from its signature to its end.</summary>
    private static string SaveViewAsync(string capture) =>
        SourceContract.Extract(capture, "internal async Task SaveViewAsync()", "\n    }\n");

    /// <summary>The Assets markup.</summary>
    private static XDocument Markup() => XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));

    /// <summary>The one element of the given x:Name in the markup.</summary>
    private static XElement Named(XDocument document, string name) =>
        Assert.Single(document.Descendants(), element => (string?)element.Attribute(Xaml + "Name") == name);

    /// <summary>An attribute's value by local name, whatever XML namespace its prefix maps to, or null.</summary>
    private static string? Attribute(XElement element, string localName) =>
        element.Attributes().SingleOrDefault(attribute => attribute.Name.LocalName == localName)?.Value;
}
