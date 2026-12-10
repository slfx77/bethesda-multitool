using System.Globalization;
using System.Xml.Linq;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the wiring of Save pictures' sprite pictures in Explore > Assets (the render pane's Output section in the
///     markup, AssetViewCapture's save and the tab's export slot), which runs in no test because App/** is not compiled
///     into the test framework. The views, names and renders are tested for real in AssetSpriteViewsTests,
///     AssetNifSpritePicturesTests and AssetNifSpritePicturesRetailTests.
/// </summary>
public sealed class AssetSpritePicturesSourceContractTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>
    ///     The sprite controls are the render pane's Output, hidden until a NIF is shown: the views (Front by default, each
    ///     choice tagged with its Core name), the elevation slider from -90 to 90 with its value beside it, the size from
    ///     64 to 4096 starting at 512, Save and the section's own status line, each with its automation id. Near miss: a
    ///     choice whose tag names no view, which would save the front view whatever was chosen.
    /// </summary>
    [Fact]
    public void TheSpriteControlsAreThePanesOutput()
    {
        var document = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));
        var pictures = Named(document, "SpritePictures");
        Assert.Equal("StackPanel", pictures.Name.LocalName);
        Assert.Equal("SceneRenderPane.Output", pictures.Parent?.Name.LocalName);
        Assert.Same(Named(document, "AssetRenderPane"), pictures.Parent?.Parent);
        Assert.Equal("Collapsed", Attribute(pictures, "Visibility"));
        Assert.Equal("Assets.Sprites", Attribute(pictures, "AutomationProperties.AutomationId"));

        var views = Named(document, "SpriteViews");
        Assert.Equal("ComboBox", views.Name.LocalName);
        Assert.Contains(pictures, views.Ancestors());
        Assert.Equal("0", Attribute(views, "SelectedIndex"));
        Assert.Equal("AssetModel_SpriteViews", Attribute(views, "RuntimeLocalization.Uid"));
        Assert.Equal("Assets.Sprites.Views", Attribute(views, "AutomationProperties.AutomationId"));
        Assert.Equal(
            new (string?, string?)[]
            {
                ("AssetModel_SpriteFront", nameof(AssetSpriteViewSet.Front)),
                ("AssetModel_SpriteSides", nameof(AssetSpriteViewSet.FrontBackLeftRight)),
                ("AssetModel_SpriteIsometric", nameof(AssetSpriteViewSet.Isometric)),
                ("AssetModel_SpriteTrimetric", nameof(AssetSpriteViewSet.Trimetric))
            },
            views.Elements().Select(item => (Attribute(item, "RuntimeLocalization.Uid"), Attribute(item, "Tag"))).ToArray());

        var elevation = Named(document, "SpriteElevation");
        Assert.Equal("Slider", elevation.Name.LocalName);
        Assert.Contains(pictures, elevation.Ancestors());
        Assert.Equal("-90", Attribute(elevation, "Minimum"));
        Assert.Equal("90", Attribute(elevation, "Maximum"));
        Assert.Equal("0", Attribute(elevation, "Value"));
        Assert.Equal("SpriteElevation_ValueChanged", Attribute(elevation, "ValueChanged"));
        Assert.Equal("{x:Bind SpriteElevationLabel}", Attribute(elevation, "AutomationProperties.LabeledBy"));
        Assert.Equal("Assets.Sprites.Elevation", Attribute(elevation, "AutomationProperties.AutomationId"));
        Assert.Equal("TextBlock", Named(document, "SpriteElevationLabel").Name.LocalName);
        var value = Named(document, "SpriteElevationText");
        Assert.Contains(pictures, value.Ancestors());
        Assert.Equal("Assets.Sprites.Elevation.Value", Attribute(value, "AutomationProperties.AutomationId"));

        var size = Named(document, "SpriteSize");
        Assert.Equal("NumberBox", size.Name.LocalName);
        Assert.Contains(pictures, size.Ancestors());
        Assert.Equal(AssetSpriteViews.MinimumSize.ToString(CultureInfo.InvariantCulture), Attribute(size, "Minimum"));
        Assert.Equal(AssetSpriteViews.MaximumSize.ToString(CultureInfo.InvariantCulture), Attribute(size, "Maximum"));
        Assert.Equal(AssetSpriteViews.DefaultSize.ToString(CultureInfo.InvariantCulture), Attribute(size, "Value"));
        Assert.Equal("AssetModel_SpriteSize", Attribute(size, "RuntimeLocalization.Uid"));
        Assert.Equal("Assets.Sprites.Size", Attribute(size, "AutomationProperties.AutomationId"));

        var save = Named(document, "SaveSpritesButton");
        Assert.Equal("Button", save.Name.LocalName);
        Assert.Contains(pictures, save.Ancestors());
        Assert.Equal("AssetModel_SpriteSave", Attribute(save, "RuntimeLocalization.Uid"));
        Assert.Equal("SaveSprites_Click", Attribute(save, "Click"));
        Assert.Equal("Assets.Sprites.Save", Attribute(save, "AutomationProperties.AutomationId"));

        var status = Named(document, "SpriteStatusText");
        Assert.Equal("TextBlock", status.Name.LocalName);
        Assert.Contains(pictures, status.Ancestors());
        Assert.Equal("Assets.Sprites.Status", Attribute(status, "AutomationProperties.AutomationId"));

        var capture = SourceContract.ReadAppSource("AssetViewCapture.cs");
        var labels = SourceContract.Extract(capture, "internal void ShowLabels()", "\n    }\n");
        SourceContract.AssertOrder(labels, "RuntimeLocalization.SetText(SpriteElevationLabel, ElevationLabelKey);",
            "ShowElevation();");
        Assert.Contains("private const string ElevationLabelKey = \"AssetModel_SpriteElevation.Header\";", capture,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     The Output section shows only for a NIF that is not a mesh recovered from a memory dump (the pane then collapses
    ///     its heading), and Save refuses any other node; Save view stays for levels and recovered meshes. Near miss: the
    ///     sprite controls offered under a Daggerfall level, where the NIF renderer has nothing to read.
    /// </summary>
    [Fact]
    public void TheOutputIsCollapsedForARecoveredRuntimeMesh()
    {
        var capture = SourceContract.ReadAppSource("AssetViewCapture.cs");
        var show = SourceContract.Extract(capture, "internal void Show(AssetNode node)", "\n    }\n");
        SourceContract.AssertOrder(show,
            "SpritePictures.Visibility = AssetNifSpritePictures.IsCandidate(node) ? Visibility.Visible : Visibility.Collapsed;",
            "RenderPictures.Visibility = Visibility.Visible;");
        Assert.Contains("!AssetNifSpritePictures.IsCandidate(node)", SaveSpritesAsync(capture), StringComparison.Ordinal);
    }

    /// <summary>
    ///     The choices, elevation, size and applied texture sources are read on the window's thread before the pane's
    ///     export slot is taken; the picker and the render run inside it, under the open source's lease, with the applied
    ///     texture sources passed to the render. Near miss: the render started beside a running extraction, or the chosen
    ///     texture sources dropped so the pictures differ from the preview.
    /// </summary>
    [Fact]
    public void SaveRunsInsideThePanesExportSlotWithTheAppliedTextures()
    {
        var capture = SourceContract.ReadAppSource("AssetViewCapture.cs");
        SourceContract.AssertOrderIgnoringWhitespace(SaveSpritesAsync(capture),
            "Enum.TryParse<AssetSpriteViewSet>(tag, out var chosen)",
            "var camera = AssetSpriteViews.ToCamera(views, SpriteElevation.Value);",
            "var size = AssetSpriteViews.ClampSize(SpriteSize.Value);",
            "var textureOverride = _textureOverride();",
            "await _runExport(async (captureFailure, token) =>",
            "path = await PickPngAsync(node);",
            "replacing = HasContent(path);",
            "await AssetNifSpritePictures.RenderAsync(session, node, path, size, camera, textureOverride, token);");

        var export = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Export.cs"),
            "private Task RunPreviewExportAsync(Func<Action<Exception>, CancellationToken, Task> action)", "\n    }\n");
        SourceContract.AssertOrder(export, "var snapshot = _sourceSnapshot;",
            "return RunAssetExportAsync(() => MediaInputLease.Own(snapshot?.AcquireLease()), action);");

        var preview = SourceContract.ReadAppSource("AssetBrowserTab.Preview.cs");
        var create = SourceContract.Extract(preview, "private AssetViewCapture CreateViewCapture()", "\n    }\n");
        SourceContract.AssertOrderIgnoringWhitespace(create,
            "new AssetViewCapture(() => _session, () => _modelDetails.AppliedOverride, RunPreviewExportAsync,",
            "() => _disposed)", "capture.ShowLabels();");
        Assert.Contains(
            "private async void SaveSprites_Click(object sender, RoutedEventArgs args) => await _viewCapture.SaveSpritesAsync();",
            preview, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The action states its own result and failure on the section's status line (the export slot's line is on the
    ///     extraction page), hands the failure to the slot's receiver as the slot's own catch does, deletes the chosen
    ///     file only while it is still empty, and lets cancellation through to the slot. Near miss: a failed render
    ///     reported only on the extraction page, out of sight, with an empty .png left behind.
    /// </summary>
    [Fact]
    public void TheActionStatesItsOwnFailureOnTheSectionsStatusLine()
    {
        var capture = SourceContract.ReadAppSource("AssetViewCapture.cs");
        var save = SaveSpritesAsync(capture);
        SourceContract.AssertOrder(save, "\"AssetModel_SavedSprites\", written.Count, names",
            "catch (OperationCanceledException)", "DeleteIfEmpty(path, replacing);", "throw;",
            "catch (Exception failure) when (failure is not OutOfMemoryException)", "captureFailure(failure);",
            "DeleteIfEmpty(path, replacing);", "Logger.Instance.Warn(",
            "var shown = SourcePathDisplay.Shorten(failure.Message, session.SourcePath);",
            "RuntimeLocalization.SetText(SpriteStatusText, \"AssetModel_SpritesFailed\", shown);");
        Assert.DoesNotContain("SetAssetExportStatus", capture, StringComparison.Ordinal);
        Assert.DoesNotContain("AssetExportStatus", save, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The multi-view cleanup moved to Core with its name and body: the NPC tab and Model Tools call it there, and
    ///     Model Tools keeps no copy. Near miss: two copies of the cleanup drifting apart before Model Tools is removed.
    /// </summary>
    [Fact]
    public void TheNpcTabAndModelToolsCallTheMovedCleanup()
    {
        const string moved = "Core.AssetBrowse.AssetNifSpritePictures.DeleteMultiViewPlaceholder(outputPath, views.Length);";
        var npc = SourceContract.ReadAppSource("NpcBrowserWorkflowService.cs");
        Assert.Contains(moved, npc, StringComparison.Ordinal);
        Assert.DoesNotContain("NifConverterWorkflowService.DeleteMultiViewPlaceholder", npc, StringComparison.Ordinal);
        var tools = SourceContract.ReadAppSource("NifConverterWorkflowService.cs");
        Assert.Contains(moved, tools, StringComparison.Ordinal);
        Assert.DoesNotContain("static void DeleteMultiViewPlaceholder", tools, StringComparison.Ordinal);
    }

    /// <summary>The sprite pictures' strings, in US English.</summary>
    [Fact]
    public void TheSpriteStringsAreEnglish()
    {
        var all = EnglishResources.All;
        Assert.Equal("Views", all["AssetModel_SpriteViews.Header"]);
        Assert.Equal("Front", all["AssetModel_SpriteFront.Content"]);
        Assert.Equal("Front, back, left and right", all["AssetModel_SpriteSides.Content"]);
        Assert.Equal("Four isometric", all["AssetModel_SpriteIsometric.Content"]);
        Assert.Equal("Four trimetric", all["AssetModel_SpriteTrimetric.Content"]);
        Assert.Equal("Elevation (degrees)", all["AssetModel_SpriteElevation.Header"]);
        Assert.Equal("Size (pixels)", all["AssetModel_SpriteSize.Header"]);
        Assert.Equal("Save sprite pictures…", all["AssetModel_SpriteSave.Content"]);
        Assert.Equal("Saved {0:N0} pictures: {1}", all["AssetModel_SavedSprites"]);
        Assert.Equal("The pictures could not be saved: {0}", all["AssetModel_SpritesFailed"]);
    }

    /// <summary>Save sprite pictures' handler body, from its signature to its end.</summary>
    private static string SaveSpritesAsync(string capture) =>
        SourceContract.Extract(capture, "internal async Task SaveSpritesAsync()", "\n    }\n");

    /// <summary>The one element of the given x:Name in the markup.</summary>
    private static XElement Named(XDocument document, string name) =>
        Assert.Single(document.Descendants(), element => (string?)element.Attribute(Xaml + "Name") == name);

    /// <summary>An attribute's value by local name, whatever XML namespace its prefix maps to, or null.</summary>
    private static string? Attribute(XElement element, string localName) =>
        element.Attributes().SingleOrDefault(attribute => attribute.Name.LocalName == localName)?.Value;
}
