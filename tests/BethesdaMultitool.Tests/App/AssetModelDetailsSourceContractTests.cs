using System.Xml.Linq;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the wiring of Model details in Explore > Assets (AssetModelDetailsPanel, its markup and the preview's NIF
///     load), which runs in no test because App/** is not compiled into the test framework. The details and the chosen
///     texture sources are tested for real in AssetNifPreviewSourceTests and AssetNifTextureOverrideRetailTests.
/// </summary>
public sealed class AssetModelDetailsSourceContractTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private readonly XDocument _markup = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));

    /// <summary>
    ///     The expander sits in the preview's second row under the 3D view, hidden and closed until a NIF's scene is
    ///     published, with its lines and their automation ids; the block types wrap inside a 160 pixel scroll. Near miss:
    ///     the expander in the first row, where it would cover the 3D view.
    /// </summary>
    [Fact]
    public void TheExpanderSitsUnderThe3DView()
    {
        var details = Named("ModelDetails");
        Assert.Equal("Expander", details.Name.LocalName);
        Assert.Equal("StackPanel", details.Parent?.Name.LocalName);
        Assert.Equal("1", Attribute(details.Parent!, "Grid.Row"));
        Assert.Equal("PreviewSurfaces", (string?)details.Parent!.Parent?.Attribute(Xaml + "Name"));
        Assert.Equal("Collapsed", Attribute(details, "Visibility"));
        Assert.Equal("False", Attribute(details, "IsExpanded"));
        Assert.Equal("AssetModel_Details", Attribute(details, "RuntimeLocalization.Uid"));
        Assert.Equal("Assets.Model.Details", Attribute(details, "AutomationProperties.AutomationId"));

        foreach (var (name, id) in new[]
                 {
                     ("ModelInfoText", "Assets.Model.Info"), ("ModelBlockTypesText", "Assets.Model.BlockTypes"),
                     ("ModelTextureSourcesText", "Assets.Model.TextureSources"), ("ModelStatusText", "Assets.Model.Status")
                 })
        {
            var line = Named(name);
            Assert.Equal("TextBlock", line.Name.LocalName);
            Assert.Contains(details, line.Ancestors());
            Assert.Equal(id, Attribute(line, "AutomationProperties.AutomationId"));
        }

        var blockTypes = Named("ModelBlockTypesText");
        Assert.Equal("Wrap", Attribute(blockTypes, "TextWrapping"));
        Assert.Equal("True", Attribute(blockTypes, "IsTextSelectionEnabled"));
        Assert.Equal("ScrollViewer", blockTypes.Parent?.Name.LocalName);
        Assert.Equal("160", Attribute(blockTypes.Parent!, "MaxHeight"));
    }

    /// <summary>
    ///     The texture source of the person's choosing: the box and its four buttons inside the expander, each with its
    ///     name, handler and automation id. Near miss: a box with no Apply, whose text would have to be read off the
    ///     window's thread by the load.
    /// </summary>
    [Fact]
    public void TheOverrideControlsSitInTheExpander()
    {
        var details = Named("ModelDetails");
        var box = Named("TextureOverrideBox");
        Assert.Equal("TextBox", box.Name.LocalName);
        Assert.Contains(details, box.Ancestors());
        Assert.Equal("AssetModel_TextureOverride", Attribute(box, "RuntimeLocalization.Uid"));
        Assert.Equal("Assets.Model.TextureOverride", Attribute(box, "AutomationProperties.AutomationId"));

        foreach (var (name, key, handler, id) in new[]
                 {
                     ("TextureArchiveButton", "AssetModel_TextureArchive", "TextureArchive_Click", "Archive"),
                     ("TextureFolderButton", "AssetModel_TextureFolder", "TextureFolder_Click", "Folder"),
                     ("TextureApplyButton", "AssetModel_TextureApply", "TextureApply_Click", "Apply"),
                     ("TextureClearButton", "AssetModel_TextureClear", "TextureClear_Click", "Clear")
                 })
        {
            var button = Named(name);
            Assert.Equal("Button", button.Name.LocalName);
            Assert.Contains(details, button.Ancestors());
            Assert.Equal(key, Attribute(button, "RuntimeLocalization.Uid"));
            Assert.Equal(handler, Attribute(button, "Click"));
            Assert.Equal("Assets.Model.TextureOverride." + id, Attribute(button, "AutomationProperties.AutomationId"));
        }

        var tab = SourceContract.ReadAppSource("AssetBrowserTab.Preview.cs");
        Assert.Contains("private async void TextureArchive_Click(object sender, RoutedEventArgs args) => await _modelDetails.AddArchiveAsync();",
            tab, StringComparison.Ordinal);
        Assert.Contains("private async void TextureFolder_Click(object sender, RoutedEventArgs args) => await _modelDetails.AddFolderAsync();",
            tab, StringComparison.Ordinal);
        Assert.Contains("private void TextureApply_Click(object sender, RoutedEventArgs args) => _modelDetails.Apply();",
            tab, StringComparison.Ordinal);
        Assert.Contains("private void TextureClear_Click(object sender, RoutedEventArgs args) => _modelDetails.UseAutomatic();",
            tab, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The preview's NIF arm reads the details with the scene, keeps the pinned warning expression, and hands them to
    ///     the panel only once the scene is published; the other arms have none. Near miss: the panel filled before the
    ///     scene, for a model whose load then fails.
    /// </summary>
    [Fact]
    public void ThePanelIsFilledOnlyFromThePublishedPreview()
    {
        var show = ShowMeshOrLevel();
        SourceContract.AssertOrder(show, "var preview = AssetNifPreviewSource.LoadWithDetails(",
            "var prepared = preview.Build;",
            "prepared.ExternalGeometry.IncompleteWarningMessage ?? prepared.ConversionWarning",
            "Details: (AssetNifPreview?)preview", "viewer.SetScene(scene);",
            "_modelDetails.Show(node, prepared.Details);");
        Assert.Equal(1, SourceContract.CountOccurrences(show, "Details: (AssetNifPreview?)preview"));
        Assert.Equal(4, SourceContract.CountOccurrences(show, "Details: (AssetNifPreview?)null"));
        Assert.Equal(1, SourceContract.CountOccurrences(SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs"),
            "_modelDetails.Show("));
        Assert.DoesNotContain("_modelDetails.Show(", SourceContract.ReadAppSource("AssetBrowserTab.Preview.cs"),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     The panel hides with the mesh and for a mesh recovered from a memory dump (geometry with no NIF header), and
    ///     shows only a scene it was handed. Near miss: a dump mesh's expander listing an empty header.
    /// </summary>
    [Fact]
    public void ThePanelHidesWithTheMeshAndForARecoveredMesh()
    {
        var hideMesh = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Preview.cs"),
            "private void HideMesh()", "\n    }\n");
        SourceContract.AssertOrder(hideMesh, "_meshLoad.Cancel();", "_modelDetails.Hide();");

        var panel = SourceContract.ReadAppSource("AssetModelDetailsPanel.cs");
        var show = SourceContract.Extract(panel, "internal void Show(AssetNode node, AssetNifPreview? details)",
            "\n    }\n");
        SourceContract.AssertOrder(show,
            "if (details is null || node.IsRecoveredRuntimeMesh || details.Build.Scene is not { } scene)", "Hide();",
            "return;", "ModelDetails.Visibility = Visibility.Visible;");
        var hide = SourceContract.Extract(panel, "internal void Hide()", "\n    }\n");
        Assert.Contains("ModelDetails.Visibility = Visibility.Collapsed;", hide, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Every texture source and a picker's failure are named inside the opened source (look 111's D6): the line and its
    ///     tooltip list the shortened paths, and the log keeps a failure whole. Near miss: the full drive path of an
    ///     archive on the line.
    /// </summary>
    [Fact]
    public void PathsAreNamedInsideTheOpenedSource()
    {
        var panel = SourceContract.ReadAppSource("AssetModelDetailsPanel.cs");
        SourceContract.AssertOrder(panel,
            "var sources = details.TextureSources.Select(source => SourcePathDisplay.Shorten(source, root)).ToArray();",
            "var line = string.Join(Separator, sources);",
            "ToolTipService.SetToolTip(ModelTextureSourcesText, string.Join(Environment.NewLine, sources));");
        Assert.DoesNotContain("details.TextureSources)", panel, StringComparison.Ordinal);
        var append = SourceContract.Extract(panel, "private async Task AppendPickedAsync(Func<Task<string?>> pick)",
            "\n    }\n");
        SourceContract.AssertOrder(append, "Logger.Instance.Warn(", "failure.Message",
            "var shown = SourcePathDisplay.Shorten(failure.Message, _sourcePath());", "SetModelStatus(_ => shown);");
        Assert.Equal(1, SourceContract.CountOccurrences(panel, "RuntimeLocalization.Bind(ModelStatusText,"));
    }

    /// <summary>
    ///     Apply parses the box on the window's thread with the existing parser and asks for the reload; the preview load
    ///     takes the parsed list in a local read before RunPreviewAsync, and its lambda never reads the box or the panel.
    ///     Near miss: the TextBox read inside the lambda, off the window's thread.
    /// </summary>
    [Fact]
    public void TheOverrideIsParsedOnTheWindowThreadAndCapturedBeforeTheLoad()
    {
        var panel = SourceContract.ReadAppSource("AssetModelDetailsPanel.cs");
        var apply = SourceContract.Extract(panel, "internal void Apply()", "\n    }\n");
        SourceContract.AssertOrder(apply,
            "AppliedOverride = NifTextureSourcePathText.ParseOverride(TextureOverrideBox.Text);", "_reload();");
        var automatic = SourceContract.Extract(panel, "internal void UseAutomatic()", "\n    }\n");
        SourceContract.AssertOrder(automatic, "AppliedOverride = null;", "_reload();");

        var show = ShowMeshOrLevel();
        SourceContract.AssertOrderIgnoringWhitespace(show, "var textureOverride = _modelDetails.AppliedOverride;",
            "_ = RunPreviewAsync(_meshLoad,",
            "AssetNifPreviewSource.LoadWithDetails(session, node, token, out _, out var winningSource, textureOverride);");
        var load = SourceContract.Extract(show, "_ = RunPreviewAsync(_meshLoad,", "prepared =>");
        Assert.DoesNotContain("TextureOverrideBox.Text", load, StringComparison.Ordinal);
        Assert.DoesNotContain("_modelDetails", load, StringComparison.Ordinal);
        Assert.DoesNotContain("TextureOverrideBox", SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs"),
            StringComparison.Ordinal);

        var reload = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Preview.cs"),
            "private void ReloadModelPreview()", "\n    }\n");
        SourceContract.AssertOrder(reload, "!AssetNifPreviewSource.IsCandidate(node) || node.IsRecoveredRuntimeMesh",
            "ShowMeshOrLevel(node);");
    }

    /// <summary>
    ///     The chosen sources last while the source is open: closing it clears them with the rest of the gallery's
    ///     source state. Near miss: a folder chosen for one game's archive applied to the next source's models.
    /// </summary>
    [Fact]
    public void ANewSourceClearsTheOverride()
    {
        var clear = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs"),
            "private void ClearGallerySource()", "\n    }\n");
        SourceContract.AssertOrder(clear, "_consoleFormats?.Clear();", "_modelDetails.ClearOverride();");
        var panel = SourceContract.ReadAppSource("AssetModelDetailsPanel.cs");
        var clearOverride = SourceContract.Extract(panel, "internal void ClearOverride()", "\n    }\n");
        SourceContract.AssertOrder(clearOverride, "AppliedOverride = null;", "TextureOverrideBox.Text = string.Empty;");
    }

    /// <summary>
    ///     The tiles, stored model thumbnails and render model keep the automatic sources: none of them reads the panel
    ///     or the details load. Near miss: a tile drawn with a chosen texture and stored for the next session.
    /// </summary>
    [Fact]
    public void NoTileTakesTheOverride()
    {
        foreach (var file in new[] { "AssetModelThumbnailProducer.cs", "NativeModelCaptureRunner.cs" })
        {
            var source = SourceContract.ReadAppSource(file);
            Assert.DoesNotContain("AppliedOverride", source, StringComparison.Ordinal);
            Assert.DoesNotContain("LoadWithDetails", source, StringComparison.Ordinal);
            Assert.DoesNotContain("TextureOverride", source, StringComparison.Ordinal);
            Assert.Contains("AssetNifPreviewSource.Load(", source, StringComparison.Ordinal);
        }
    }

    /// <summary>The panel's strings, in US English.</summary>
    [Fact]
    public void ThePanelStringsAreEnglish()
    {
        var all = EnglishResources.All;
        Assert.Equal("Model details", all["AssetModel_Details.Header"]);
        Assert.Equal("Format: {0}", all["AssetModel_Format"]);
        Assert.Equal("Blocks: {0:N0}", all["AssetModel_Blocks"]);
        Assert.Equal("BS version {0}, user version {1}", all["AssetModel_Versions"]);
        Assert.Equal("Size: {0}", all["AssetModel_Size"]);
        Assert.Equal("Block types", all["AssetModel_BlockTypes.Text"]);
        Assert.Equal("Texture sources: {0}", all["AssetModel_TextureSources"]);
        Assert.Equal("Texture sources: none found", all["AssetModel_TextureSourcesNone"]);
        Assert.Equal("Texture source of your choice", all["AssetModel_TextureOverride.Header"]);
        Assert.Equal("Archives or folders, separated by semicolons", all["AssetModel_TextureOverride.PlaceholderText"]);
        Assert.Equal("Archive…", all["AssetModel_TextureArchive.Content"]);
        Assert.Equal("Folder…", all["AssetModel_TextureFolder.Content"]);
        Assert.Equal("Apply", all["AssetModel_TextureApply.Content"]);
        Assert.Equal("Use automatic textures", all["AssetModel_TextureClear.Content"]);
        Assert.Equal("A model read inside a disc or installer image takes its textures from that image only.",
            all["AssetModel_TextureOverrideRefused"]);
        Assert.True(all.ContainsKey("Viewer_StarfieldNoWind"));
    }

    /// <summary>The preview's model load, from its signature to its end.</summary>
    private static string ShowMeshOrLevel() =>
        SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs"),
            "private void ShowMeshOrLevel(AssetNode node)", "\n    }\n");

    /// <summary>The one element of the given x:Name in the Assets markup.</summary>
    private XElement Named(string name) =>
        Assert.Single(_markup.Descendants(),
            element => (string?)element.Attribute(Xaml + "Name") == name);

    /// <summary>An attribute's value by local name, whatever XML namespace its prefix maps to, or null.</summary>
    private static string? Attribute(XElement element, string localName) =>
        element.Attributes().SingleOrDefault(attribute => attribute.Name.LocalName == localName)?.Value;
}
