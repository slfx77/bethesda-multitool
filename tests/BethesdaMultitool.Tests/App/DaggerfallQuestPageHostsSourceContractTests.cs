using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the WinUI-only wiring of the Daggerfall quest page's two hosts (quest view slice Q4b), which the portable
///     test target cannot instantiate: the collaborators are their own classes, Explore retires the quest pages and
///     their shared preview service before the source and relays only current requests, each pane drains its page
///     before its source, and the markup names every quest control.
/// </summary>
/// <remarks>
///     A source contract because none of it runs headless: <c>App/**</c> is excluded from the portable target. The
///     hosts' decisions are Core and tested for real: the route (<c>AssetPreviewRoutingTests</c>), the links and each
///     pane's policy (<c>DaggerfallQuestLinkRoutingTests</c>, <c>DaggerfallQuestAssetLocatorTests</c>), what a show, a
///     finished run and a followed link do (<c>DaggerfallQuestPagePublicationTests</c>), the preparation and its
///     clear, the services and the way back with its restore (<c>DaggerfallQuestPreparationTests</c>,
///     <c>DaggerfallQuestPreviewOwnerTests</c>, <c>DaggerfallQuestReturnContextTests</c>) and every text
///     (<c>DaggerfallQuestPageStatusTests</c>). What stays in App is control plumbing (creating controls, visibility,
///     StructuredDetailsView calls, tree selection, view switches, the scroll offset lookup); this class pins that the
///     hosts reach every decision through Core.
/// </remarks>
public sealed class DaggerfallQuestPageHostsSourceContractTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly string[] Collaborators =
    [
        "DaggerfallQuestPage.cs", "DaggerfallQuestPageHost.cs", "QuestRecordDetails.cs", "DaggerfallQuestFaceStrip.cs"
    ];

    private static readonly string[] ModeItems = ["QuestModeQuestItem", "QuestModeFieldsItem"];

    private static readonly string[] HostCoreCalls =
    [
        "DaggerfallQuestPagePublication.LeavesAlone(", "DaggerfallQuestPagePublication.Decide(",
        "DaggerfallQuestPagePublication.Follow(", "DaggerfallQuestPagePublication.CurrentOf(",
        "await _preparation.ClearAsync();", "DaggerfallQuestPageStatus.RefusedLinks("
    ];

    /// <summary>
    ///     The page, its host and the Data pane's switch are collaborator classes, never partial parts of a pane.
    /// </summary>
    [Fact]
    public void TheHostsAreCollaborators()
    {
        foreach (var file in Collaborators)
        {
            var source = SourceContract.ReadAppSource(file);
            Assert.Contains("internal sealed class " + file[..^3], source, StringComparison.Ordinal);
            Assert.DoesNotContain("partial class", source, StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     Explore drops the way back and begins retiring the old opening's preview service before either pane drains
    ///     its quest page (so a page waiting on the index build drains at once), finishes the retirement before the
    ///     source is replaced, attaches the new opening after and, when the replacement failed, the current one again,
    ///     only from the call that began the retirement and before it releases the source gate; a relay acts only for
    ///     the current opening and records the way back before it navigates; disposal begins the retirement before the
    ///     panes go and completes it before the source.
    /// </summary>
    [Fact]
    public void ExploreRetiresQuestPagesBeforeTheSource_AndRelaysOnlyCurrentRequests()
    {
        var explore = SourceContract.ReadAppSource("ExploreTab.xaml.cs");

        var open = SourceContract.Extract(explore, "internal async Task OpenSourceAsync(", "\n    }\n");
        SourceContract.AssertOrder(open, "await _sourceGate.WaitAsync(cancellation.Token);", "retiring = true;",
            "BeginRetiringQuestPreviews();", "await DataBrowser.ClearExploreSourceAsync(",
            "await AssetsBrowser.CloseSourceAsync();", "await RetireQuestPreviewsAsync();",
            "await _browser.ReplaceAsync(", "_questPreviews.Attach(_browser.Current!);",
            "await AssetsBrowser.AttachWorkspaceSourceAsync(", "if (retiring && !_disposed",
            "_questPreviews.Attach(kept);", "if (entered) _sourceGate.Release();");
        var begin = SourceContract.Extract(explore, "private void BeginRetiringQuestPreviews()", "\n    }\n");
        SourceContract.AssertOrder(begin, "_questReturn.Clear();", "AssetsBrowser.HideQuestReturn();",
            "_questPreviews.BeginRetire();");
        var relay = SourceContract.Extract(explore,
            "private DaggerfallQuestRelayOutcome RelayQuestLink(DaggerfallQuestRelayRequest request)", "\n    }\n");
        SourceContract.AssertOrder(relay, "request.Return.IsValidFor(_browser.Current)",
            "_questReturn.Set(request.Return);", "AssetsBrowser.ShowQuestReturn(", "WorkspaceShell.SelectedView");
        var back = SourceContract.Extract(explore, "private async void OnQuestReturnRequested(", "\n    }\n");
        SourceContract.AssertOrder(back, "_questReturn.TryTake(_browser.Current)",
            "await DataBrowser.RestoreQuestPageAsync(context);", "AssetsBrowser.RestoreQuestPreview(context);");
        var dispose = SourceContract.Extract(explore, "private async Task DisposeCoreAsync()", "\n    }\n");
        SourceContract.AssertOrder(dispose, "AssetsBrowser.QuestReturnRequested -= OnQuestReturnRequested;",
            "_questPreviews.BeginRetire();", "await AssetsBrowser.DisposeAsync();", "await DataBrowser.DisposeAsync();",
            "await _questPreviews.DisposeAsync();", "await _browser.DisposeAsync();");
        SourceContract.AssertOrder(explore, "DataBrowser.ConfigureWorkspaceHost(recovery: false);",
            "DataBrowser.ConfigureQuestPages(_questPreviews, RelayQuestLink,",
            "AssetsBrowser.ConfigureQuestPages(_questPreviews, RelayQuestLink);",
            "AssetsBrowser.QuestReturnRequested += OnQuestReturnRequested;");
    }

    /// <summary>
    ///     The hosts reach every decision through Core: the show, publication and link decisions, the clear that
    ///     refuses runs while it drains and the links note in the host, each pane's policy, the restore matcher; and
    ///     the Assets pane shows a quest page again when its previewed leaf is invoked or revealed again. ⛔ Control:
    ///     the old App-only forms (the host's own request class, the Data pane's own restore record) are gone.
    /// </summary>
    [Fact]
    public void TheHostsDecideThroughCore()
    {
        var host = SourceContract.ReadAppSource("DaggerfallQuestPageHost.cs");
        Assert.All(HostCoreCalls, call => Assert.Contains(call, host, StringComparison.Ordinal));
        Assert.DoesNotContain("class Request", host, StringComparison.Ordinal);
        var details = SourceContract.ReadAppSource("QuestRecordDetails.cs");
        Assert.Contains("DaggerfallQuestLinkPolicy.ForHost(DaggerfallQuestPageHostKind.Data,", details,
            StringComparison.Ordinal);
        Assert.Contains("DaggerfallQuestPendingRestore.ForRecord(", details, StringComparison.Ordinal);
        Assert.DoesNotContain("record PendingRestore", details, StringComparison.Ordinal);
        Assert.Contains("DaggerfallQuestLinkPolicy.ForHost(DaggerfallQuestPageHostKind.Assets,",
            SourceContract.ReadAppSource("AssetBrowserTab.Preview.cs"), StringComparison.Ordinal);
        Assert.Contains("AssetTreeView.ItemInvoked += AssetTreeView_ItemInvoked;",
            SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs"), StringComparison.Ordinal);
        var reveal = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Explore.cs"),
            "private bool RevealNode(AssetNode node)", "\n    }\n");
        SourceContract.AssertOrder(reveal, "if (ReferenceEquals(node, _previewNode))", "ShowQuestAgain(node);",
            "return true;", "ShowPreview(node);");
    }

    /// <summary>
    ///     Each pane cancels and drains its quest page before its source lease goes, and the Assets preview routes a
    ///     quest leaf to the page after every other surface has retired.
    /// </summary>
    [Fact]
    public void PanesDrainTheirPageBeforeTheirSource()
    {
        var tab = SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs");
        var close = SourceContract.Extract(tab, "private async Task CloseSourceCoreAsync(int generation)", "\n    }\n");
        SourceContract.AssertOrder(close, "await ClearNativeDocumentSourceAsync();", "await ClearQuestPreviewAsync();",
            "await lease.DisposeAsync();");
        var dispose = SourceContract.Extract(tab, "private async Task DisposeCoreAsync()", "\n    }\n");
        SourceContract.AssertOrder(dispose, "await ReleaseActorBranchAsync();", "await quest.DisposeAsync();",
            "await _sourceCloseWork;");

        var preview = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Preview.cs"),
            "private void ShowPreview(AssetNode node, bool forExtraction = false)", "\n    }\n");
        SourceContract.AssertOrder(preview, "else HideImage();", "ShowQuest(node, surface);",
            "if (surface == AssetPreviewSurface.None) ShowNoPreview(node);");

        var data = SourceContract.Extract(SourceContract.ReadAppSource("SingleFileTab.Explore.cs"),
            "internal async Task ClearExploreSourceAsync(", "\n    }\n");
        SourceContract.AssertOrder(data, "await ClearExploreMediaAsync();", "await quest.ResetAsync();",
            "await _tasks.CancelAllAndDrainAsync();");
        SourceContract.AssertOrder(SourceContract.Extract(SourceContract.ReadAppSource("SingleFileTab.xaml.cs"),
                "private SingleFileRetirement CreateRetirement()", "private static Task RetireSynchronous("),
            "DialogueAudioPanel.DisposeAsync().AsTask()", "quest.DisposeAsync().AsTask()", "_session.Dispose");
    }

    /// <summary>
    ///     The markup names every quest control: the Data pane's collapsed switch with its two items, the page's slot
    ///     beside the property list in one grid row, the Assets pane's page slot among its preview surfaces, and the
    ///     way back as a direct child of the pane's layout with its caption, handler and identity.
    /// </summary>
    [Fact]
    public void TheMarkupNamesEveryQuestControl()
    {
        var records = XDocument.Parse(SourceContract.ReadAppSource("SingleFileTab.xaml"));
        var selector = Named(records, "QuestModeSelector");
        Assert.Equal("SelectorBar", selector.Name.LocalName);
        Assert.Equal("Collapsed", (string?)selector.Attribute("Visibility"));
        Assert.Equal("Records_QuestMode", Attribute(selector, "RuntimeLocalization.Uid"));
        Assert.Equal("Records.QuestMode", (string?)selector.Attribute("AutomationProperties.AutomationId"));
        Assert.Equal(ModeItems, selector.Elements().Select(item => (string?)item.Attribute(Xaml + "Name")));
        Assert.All(selector.Elements(), item => Assert.NotNull(Attribute(item, "RuntimeLocalization.Uid")));
        var slot = Named(records, "QuestPageSlot");
        var fields = Named(records, "RecordFieldsHost");
        Assert.Same(fields.Parent, slot.Parent);
        Assert.Equal("1", (string?)slot.Attribute("Grid.Row"));
        Assert.Equal("1", (string?)fields.Attribute("Grid.Row"));
        Assert.Equal("Records.QuestPage", (string?)slot.Attribute("AutomationProperties.AutomationId"));

        var assets = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));
        var previewSlot = Named(assets, "QuestPreviewSlot");
        Assert.Equal("PreviewSurfaces", (string?)previewSlot.Parent!.Attribute(Xaml + "Name"));
        Assert.Equal("Assets.Quest", (string?)previewSlot.Attribute("AutomationProperties.AutomationId"));
        var button = Named(assets, "QuestReturnButton");
        Assert.Equal("BrowserLayout", (string?)button.Parent!.Attribute(Xaml + "Name"));
        Assert.Equal("Collapsed", (string?)button.Attribute("Visibility"));
        Assert.Equal("Assets_QuestReturn", Attribute(button, "RuntimeLocalization.Uid"));
        Assert.Equal("QuestReturn_Click", (string?)button.Attribute("Click"));
        Assert.Equal("Explore.QuestReturn", (string?)button.Attribute("AutomationProperties.AutomationId"));
    }

    /// <summary>
    ///     The page shows the faces its run prepared and nothing else: the host hands the published preview's faces to
    ///     the page after its links note and clears them on every other page; the page clears them with its document;
    ///     and the strip shows, captions and steps them only through Core's cursor, as bitmaps of the prepared pixels.
    ///     ⛔ Control: the strip reads no file and decodes no sheet itself.
    /// </summary>
    [Fact]
    public void ThePageShowsThePreparedFaces_ThroughCoresCursor()
    {
        var host = SourceContract.ReadAppSource("DaggerfallQuestPageHost.cs");
        var publish = SourceContract.Extract(host, "private void Publish(", "\n    }\n");
        SourceContract.AssertOrder(publish, "page.SetNote(DaggerfallQuestPageStatus.RefusedLinks(",
            "page.SetFaces(preview.Faces);", "page.Present(StatusPage(", "page.SetFaces(null);");
        var message = SourceContract.Extract(host, "internal void ShowMessage(", "\n    }\n");
        Assert.Contains("page.SetFaces(null);", message, StringComparison.Ordinal);

        var page = SourceContract.ReadAppSource("DaggerfallQuestPage.cs");
        var clear = SourceContract.Extract(page, "internal void Clear()", "\n    }\n");
        Assert.Contains("SetFaces(null);", clear, StringComparison.Ordinal);

        var strip = SourceContract.ReadAppSource("DaggerfallQuestFaceStrip.cs");
        Assert.Contains("_cursor = new DaggerfallQuestFaceCursor(gallery);", strip, StringComparison.Ordinal);
        Assert.Contains("cursor.Step(delta);", strip, StringComparison.Ordinal);
        Assert.Contains("cursor.Caption()", strip, StringComparison.Ordinal);
        Assert.Contains("AssetBitmapFactory.FromPremultipliedBgra(picture.Width, picture.Height,", strip,
            StringComparison.Ordinal);
        Assert.DoesNotContain("DaggerfallCifRciFile", strip, StringComparison.Ordinal);
        Assert.DoesNotContain("ReadAllBytes", strip, StringComparison.Ordinal);
    }

    private static XElement Named(XDocument document, string name)
    {
        return Assert.Single(document.Descendants(), element => (string?)element.Attribute(Xaml + "Name") == name);
    }

    /// <summary>An attribute by local name, whatever its XML namespace (live:RuntimeLocalization.Uid).</summary>
    private static string? Attribute(XElement element, string localName)
    {
        return element.Attributes().FirstOrDefault(attribute => attribute.Name.LocalName == localName)?.Value;
    }
}
