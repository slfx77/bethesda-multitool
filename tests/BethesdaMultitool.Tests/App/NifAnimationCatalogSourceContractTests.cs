using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using System.Xml.Linq;
using Xunit;

namespace BethesdaMultitool.Tests.App;

public sealed class NifAnimationCatalogSourceContractTests
{
    [Fact]
    public void ActorDropdownDiscoversSequenceNamesOnScenePublicationAndBindsOnlyASelectedFile()
    {
        var host = SourceContract.ReadAppSource("BethesdaSceneViewerControl.xaml.cs");
        SourceContract.AssertOrder(host, "CancelModelFamilyAnimationLoad();", "_scene = scene;", "PrepareActorAnimationChoicesAsync(scene)");
        var catalogs = SourceContract.ReadAppSource("BethesdaSceneViewerControl.ModelFamilyAnimation.cs");
        var discovery = SourceContract.Extract(catalogs, "private async Task PrepareActorAnimationChoicesAsync(",
            "private void SynchronizeAnimationChoices(");
        Assert.Contains("await discover(scene, cancellation.Token)", discovery, StringComparison.Ordinal);
        Assert.Contains("await discoverProject(scene, cancellation.Token)", discovery, StringComparison.Ordinal);
        Assert.DoesNotContain("ApplyKfBindingResult", discovery, StringComparison.Ordinal);
        Assert.Contains("asset.SequenceName", catalogs, StringComparison.Ordinal);
        Assert.Contains("DisplayMemberPath = nameof(ModelAnimationChoice.FileLabel)", catalogs, StringComparison.Ordinal);
        var actorHost = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");
        Assert.Contains("LoadNpcIntoViewerAsync(actor, null, prepareIdleCatalog: true)", actorHost, StringComparison.Ordinal);
        SourceContract.AssertOrder(actorHost, "service.AttachAuthoredIdleAnimation(scene, cancellationToken)",
            "service.DiscoverModelFamilyAnimations(scene, cancellationToken)", "scene.SetModelFamilyAnimations(catalog)",
            "NpcSceneViewer.SetScene(scene)");
        Assert.Contains("_boundFamilyClips.TryGetValue((choice.Asset, choice.SequenceName), out var clip)", catalogs, StringComparison.Ordinal);
        var control = SourceContract.ReadAppSource("BethesdaSceneViewerControl.Animation.cs");
        Assert.Contains("await PlayCatalogChoiceAsync(scene, _inlineChoices[catalogIndex])", control, StringComparison.Ordinal);
    }

    [Fact]
    public void RightPanelOwnsVirtualizedAnimationCatalogWithoutRemovingManualPicker()
    {
        var tabXaml = SourceContract.ReadAppSource("NifConverterTab.xaml");
        var viewerXaml = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "App", "Controls", "BethesdaSceneViewer",
            "BethesdaSceneViewerControl.xaml");

        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var animationTab = Assert.Single(XDocument.Parse(tabXaml).Descendants(), element =>
            (string?)element.Attribute(xaml + "Name") == "NifViewerAnimationTab");
        Assert.Equal("TabViewItem", animationTab.Name.LocalName);
        XNamespace localization = "using:BethesdaMultitool.Localization";
        var uid = (string?)animationTab.Attribute(localization + "RuntimeLocalization.Uid");
        Assert.Equal("NifConverterTab_NifViewerAnimationTab", uid);
        Assert.Equal("Animation", EnglishResources.All[uid + ".Header"]);
        Assert.Contains("x:Name=\"NifViewerAnimationList\"", tabXaml, StringComparison.Ordinal);
        Assert.Contains("<ItemsStackPanel CacheLength=\"2.0\"", tabXaml, StringComparison.Ordinal);
        Assert.Contains("x:Name=\"NifViewerLoadSelectedAnimationButton\"", tabXaml,
            StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.LiveSetting=\"Polite\"", tabXaml,
            StringComparison.Ordinal);
        Assert.Contains("x:Name=\"AnimationLoadKfButton\"", viewerXaml, StringComparison.Ordinal);
        Assert.Contains("l10n:RuntimeLocalization.Uid=\"Viewer_LoadKf\"", viewerXaml,
            StringComparison.Ordinal);
        var resources = SourceContract.ReadSource("src", "BethesdaMultitool", "Strings", "en-US", "Resources.resw");
        Assert.Contains("name=\"Viewer_LoadKf.Text\"", resources, StringComparison.Ordinal);
        Assert.Contains("<value>Load KF…</value>", resources, StringComparison.Ordinal);
    }

    [Fact]
    public void CatalogReadIsGenerationGatedAndDrainedBeforeServiceDisposal()
    {
        var code = SourceContract.ReadAppSource("NifConverterTab.xaml.cs");
        var selectedLoad = SourceContract.Extract(
            code,
            "private async Task LoadSelectedModelFamilyAnimationAsync()",
            "private bool IsCurrentNifViewerAnimationLoad(");
        var currentGate = SourceContract.Extract(
            code,
            "private bool IsCurrentNifViewerAnimationLoad(",
            "private async Task CancelNifViewerAnimationLoadAndDrainAsync()");
        var sourceLoad = SourceContract.Extract(
            code,
            "private async Task LoadNifSourceAsync(",
            "private void UpdateNifViewerSourceProgress(");

        SourceContract.AssertOrder(
            selectedLoad,
            "CancelNifViewerAnimationLoadAndDrainAsync()",
            "var service = _nifBrowserService;",
            "var targetScene = _nifViewerScene;",
            "asset.Size != selected.Size",
            "LoadModelFamilyAnimationAsync(",
            "IsCurrentNifViewerAnimationLoad(",
            "NifSceneViewer.ApplyKfBindingResult(targetScene, binding)");
        Assert.Contains("modelGeneration == _nifViewerLoadGeneration", currentGate,
            StringComparison.Ordinal);
        Assert.Contains("animationGeneration == _nifViewerAnimationLoadGeneration", currentGate,
            StringComparison.Ordinal);
        Assert.Contains("ReferenceEquals(service, _nifBrowserService)", currentGate,
            StringComparison.Ordinal);
        Assert.Contains("ReferenceEquals(scene, _nifViewerScene)", currentGate,
            StringComparison.Ordinal);
        Assert.Contains("ReferenceEquals(scene, NifSceneViewer.Scene)", currentGate,
            StringComparison.Ordinal);
        SourceContract.AssertOrder(
            sourceLoad,
            "CancelNifViewerAnimationLoadAndDrainAsync()",
            "previousService?.Dispose()");
        Assert.Contains("Task.WhenAll(pendingLoads)", code, StringComparison.Ordinal);
        Assert.Contains("_nifViewerAnimationLoadTask", code, StringComparison.Ordinal);
    }

    [Fact]
    public void CatalogPayloadUsesStrictBoundedArchiveReadAndSharedTransactionalBinder()
    {
        var browser = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering",
            "NifBrowserService.cs");
        var archiveHandle = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Bsa", "Index",
            "ArchiveHandle.cs");
        var bsaExtractor = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Bsa", "Extraction",
            "BsaExtractor.cs");
        var workflow = SourceContract.ReadAppSource("NifConverterWorkflowService.cs");
        var binder = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "Viewer",
            "BethesdaViewerKfAnimationBinder.cs");
        var control = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "App", "Controls", "BethesdaSceneViewer",
            "BethesdaSceneViewerControl.Animation.cs");

        SourceContract.AssertOrder(
            browser,
            "asset.Size > BethesdaViewerKfAnimationBinder.MaximumPayloadBytes",
            "var current = _modelFamilyFiles.TryStat(asset.VirtualPath)",
            "current.Size != asset.Size",
            "ArchiveHandleRegistry.Shared.Acquire(current.Source)",
            "archiveEntry.Size != current.Size",
            "archiveLease.Reader.ExtractBounded(");
        Assert.Contains("ExtractFileBounded(bsaRecord, maximumBytes)", archiveHandle,
            StringComparison.Ordinal);
        SourceContract.AssertOrder(
            bsaExtractor,
            "uncompressedSize = _view.ReadUInt32(dataOffset)",
            "uncompressedSize > outputLimit",
            "var resultLength = (int)uncompressedSize;",
            "var result = new byte[resultLength]");
        SourceContract.AssertOrder(
            workflow,
            "service.ReadModelFamilyAnimationData(asset, cancellationToken)",
            "BethesdaViewerKfAnimationBinder.ParseAndBind(");
        Assert.Contains("NifControllerSequenceNameTrackReader.ReadAll(data, nif)", binder,
            StringComparison.Ordinal);
        Assert.Contains("BethesdaViewerNameTargetedAnimationAdapter.TryCreateClip(", binder,
            StringComparison.Ordinal);
        Assert.DoesNotContain("AnimationClips.Add", binder, StringComparison.Ordinal);
        Assert.Contains("internal bool ApplyKfBindingResult(", control, StringComparison.Ordinal);
        SourceContract.AssertOrder(
            control,
            "var firstAppendedClipIndex = targetScene.AnimationClips.Count;",
            "targetScene.AnimationClips.Add(clip with { Name = uniqueName });",
            "ReloadSessionAfterAnimationMutation(targetScene, firstAppendedClipIndex)",
            "_renderSession.SetScene(targetScene);",
            "_renderSession.SelectAnimationClip(preferredClipIndex);",
            "SynchronizeRenderState();",
            "SynchronizeAnimationControls();",
            "InvalidateViewport();");
    }

    /// <summary>Primary Browse reaches existing owner catalogs while the separate external KF command keeps its picker.</summary>
    [Fact]
    public void PrimaryBrowseRoutesToOwnerCatalogAndRetainsExternalPicker()
    {
        XNamespace xaml = "http://schemas.microsoft.com/winfx/2006/xaml";
        var markup = XDocument.Parse(SourceContract.ReadAppSource("BethesdaSceneViewerControl.xaml"));
        var button = Assert.Single(markup.Descendants(), element =>
            (string?)element.Attribute(xaml + "Name") == "AnimationLoadKfButton");
        Assert.Equal("SplitButton", button.Name.LocalName);
        Assert.Equal("AnimationBrowseButton_Click", (string?)button.Attribute("Click"));
        var external = Assert.Single(button.Descendants(), element =>
            (string?)element.Attribute("AutomationProperties.AutomationId") == "ViewerLoadKf");
        Assert.Equal("AnimationLoadKfButton_Click", (string?)external.Attribute("Click"));

        var control = SourceContract.ReadAppSource("BethesdaSceneViewerControl.Animation.cs");
        var browse = SourceContract.Extract(control, "private void AnimationBrowseButton_Click(",
            "private void AnimationLoadHavokItem_Click(");
        SourceContract.AssertOrder(browse, "_disposed || _animationKfLoadInProgress",
            "HavokAnimationRequested.Invoke", "AnimationBrowseRequested is { } browse",
            "browse.Invoke", "CanBrowseModelFamily", "AnimationLoadModelFamilyItem_Click");
        Assert.DoesNotContain("FileOpenPicker", browse, StringComparison.Ordinal);
        var picker = SourceContract.Extract(control, "private async void AnimationLoadKfButton_Click(",
            "internal bool ApplyKfBindingResult(");
        SourceContract.AssertOrder(picker, "new FileOpenPicker", "picker.PickSingleFileAsync()",
            "generation != _animationKfLoadGeneration", "ReferenceEquals(targetScene, _scene)");

        var owner = SourceContract.ReadAppSource("NifConverterTab.xaml.cs");
        Assert.Contains("AnimationBrowseRequested += NifSceneViewer_AnimationBrowseRequested", owner, StringComparison.Ordinal);
        Assert.Contains("AnimationBrowseRequested -= NifSceneViewer_AnimationBrowseRequested", owner, StringComparison.Ordinal);
        var reveal = SourceContract.Extract(owner, "private void NifSceneViewer_AnimationBrowseRequested(",
            "private void NifTabView_SelectionChanged(");
        SourceContract.AssertOrder(reveal, "if (_nifViewerDisposed)",
            "NifViewerDetailsTabs.SelectedItem = NifViewerAnimationTab;", "NifViewerAnimationSearch.Focus(");
        Assert.DoesNotContain("LoadSelectedModelFamilyAnimationAsync", reveal, StringComparison.Ordinal);

        var ownerMarkup = XDocument.Parse(SourceContract.ReadAppSource("NifConverterTab.xaml"));
        var search = Assert.Single(ownerMarkup.Descendants(), element =>
            (string?)element.Attribute(xaml + "Name") == "NifViewerAnimationSearch");
        Assert.Equal("NifViewerAnimationSearch_TextChanged", (string?)search.Attribute("TextChanged"));
        var filter = SourceContract.Extract(owner, "private void FilterNifViewerAnimations()",
            "private void NifViewerAnimationList_SelectionChanged(");
        Assert.Contains("_nifViewerAnimationItems.Where", filter, StringComparison.Ordinal);
        Assert.Contains("filtered.Contains(selected) ? selected : null", filter, StringComparison.Ordinal);
        Assert.DoesNotContain("new NifViewerAnimationCatalogItem", filter, StringComparison.Ordinal);
    }

    /// <summary>A filtered choice keeps its catalog object and cannot load or publish after scene replacement.</summary>
    [Fact]
    public void FilteredModelCatalogRetainsAssetIdentityAndCurrentSceneChecks()
    {
        var source = SourceContract.ReadAppSource("BethesdaSceneViewerControl.ModelFamilyAnimation.cs");
        Assert.Contains("list.SelectedItem as ModelAnimationChoice", source, StringComparison.Ordinal);
        Assert.Contains("filtered.Contains(selected) ? selected : null", source, StringComparison.Ordinal);
        Assert.DoesNotContain("catalog.Animations[list.SelectedIndex]", source, StringComparison.Ordinal);
        SourceContract.AssertOrder(source, "await discover(scene, cancellation.Token)", "ThrowIfCancellationRequested()",
            "generation != _animationKfLoadGeneration", "!ReferenceEquals(scene, _scene)", "return;",
            "scene.SetModelFamilyAnimations(discovered)", "dialog.ShowAsync()");
        SourceContract.AssertOrder(source, "var choice = await dialog.ShowAsync();",
            "cancellation.Token.ThrowIfCancellationRequested();",
            "list.SelectedItem is not ModelAnimationChoice selectedChoice", "generation != _animationKfLoadGeneration",
            "!ReferenceEquals(scene, _scene)", "return;", "await BindCatalogChoiceAsync(scene, selectedChoice, generation",
            "await loader(scene, choice.Asset, token)", "token.ThrowIfCancellationRequested();",
            "generation != _animationKfLoadGeneration", "!ReferenceEquals(scene, _scene)", "ApplyKfBindingResult(scene, binding)");
        var cancel = SourceContract.Extract(source, "private void CancelModelFamilyAnimationLoad()",
            "private async void AnimationLoadModelFamilyItem_Click(");
        SourceContract.AssertOrder(cancel, "_modelFamilyAnimationCancellation?.Cancel();", "_modelFamilyAnimationDialog?.Hide();");
    }
}
