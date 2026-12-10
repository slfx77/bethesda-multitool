using System.Xml.Linq;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the wiring of the Papyrus surface in Explore > Assets (AssetPapyrusPreview and its markup), which runs in no
///     test because App/** is not compiled into the test framework. The route is tested for real in
///     AssetPreviewRoutingTests and the read in AssetPapyrusPreviewSourceTests.
/// </summary>
public sealed class AssetPapyrusPreviewSourceContractTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private readonly XDocument _markup = XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"));

    /// <summary>
    ///     The surface shares the preview's first row with the other full surfaces, collapsed until a .pex is previewed:
    ///     its stated line, the source in a read-only box in the app's code face, and Open Papyrus view, each with its
    ///     automation id. Near miss: the source in a TextBlock, which a reader cannot select across lines and scroll.
    /// </summary>
    [Fact]
    public void TheSurfaceSitsInThePreviewRow()
    {
        var panel = Named("PapyrusPanel");
        Assert.Equal("Grid", panel.Name.LocalName);
        Assert.Equal("PreviewSurfaces", (string?)panel.Parent?.Attribute(Xaml + "Name"));
        Assert.Equal("0", Attribute(panel, "Grid.Row"));
        Assert.Equal("Collapsed", Attribute(panel, "Visibility"));
        Assert.Equal("Assets.Papyrus", Attribute(panel, "AutomationProperties.AutomationId"));

        var status = Named("PapyrusStatusText");
        Assert.Equal("TextBlock", status.Name.LocalName);
        Assert.Same(panel, status.Parent);
        Assert.Equal("Assets.Papyrus.Status", Attribute(status, "AutomationProperties.AutomationId"));

        var source = Named("PapyrusSourceText");
        Assert.Equal("TextBox", source.Name.LocalName);
        Assert.Same(panel, source.Parent);
        Assert.Equal("True", Attribute(source, "IsReadOnly"));
        Assert.Equal("{StaticResource AppCodeFontFamily}", Attribute(source, "FontFamily"));
        Assert.Equal("AssetPreview_PapyrusSource", Attribute(source, "RuntimeLocalization.Uid"));
        Assert.Equal("Assets.Papyrus.Source", Attribute(source, "AutomationProperties.AutomationId"));

        var open = Named("OpenPapyrusButton");
        Assert.Equal("Button", open.Name.LocalName);
        Assert.Same(panel, open.Parent);
        Assert.Equal("False", Attribute(open, "IsEnabled"));
        Assert.Equal("AssetPreview_OpenPapyrus", Attribute(open, "RuntimeLocalization.Uid"));
        Assert.Equal("OpenPapyrus_Click", Attribute(open, "Click"));
        Assert.Equal("Assets.Papyrus.Open", Attribute(open, "AutomationProperties.AutomationId"));
    }

    /// <summary>
    ///     AcceptsReturn is set before the text (the PapyrusScriptDialog note): the markup makes the box multi-line and
    ///     sets no text, and only the code that shows a read script sets it, never AcceptsReturn. Near miss: a box still
    ///     single-line when its text is set, which keeps the first line only.
    /// </summary>
    [Fact]
    public void AcceptsReturnIsSetBeforeTheText()
    {
        var source = Named("PapyrusSourceText");
        Assert.Equal("True", Attribute(source, "AcceptsReturn"));
        Assert.Null(Attribute(source, "Text"));

        var preview = SourceContract.ReadAppSource("AssetPapyrusPreview.cs");
        Assert.DoesNotContain("AcceptsReturn", preview, StringComparison.Ordinal);
        var present = SourceContract.Extract(preview,
            "private void Present(PapyrusScriptView view, AssetBrowseSession session)", "\n    }\n");
        Assert.Contains("PapyrusSourceText.Text = view.FullSource ?? string.Empty;", present, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Open Papyrus view shows the existing Papyrus window with the view the surface loaded (its stated line already
    ///     named inside the source), and only a view whose script parsed. Near miss: a second read or a new view built
    ///     for the window.
    /// </summary>
    [Fact]
    public void OpenShowsThePapyrusWindowWithTheLoadedView()
    {
        var preview = SourceContract.ReadAppSource("AssetPapyrusPreview.cs");
        var open = SourceContract.Extract(preview, "internal async Task OpenAsync()", "\n    }\n");
        SourceContract.AssertOrder(open, "if (_view is not { FullSource: not null } view",
            "await PapyrusScriptDialog.ShowAsync(root, OpenPapyrusButton.ActualTheme, view, Catalog());");
        Assert.DoesNotContain("AssetPapyrusPreviewSource.Load(", open, StringComparison.Ordinal);

        var present = SourceContract.Extract(preview,
            "private void Present(PapyrusScriptView view, AssetBrowseSession session)", "\n    }\n");
        SourceContract.AssertOrder(present, "var stated = SourcePathDisplay.Shorten(view.Message, session.SourcePath);",
            "_view = view with { Message = stated };", "SetPapyrusStatus(_ => stated);",
            "OpenPapyrusButton.IsEnabled = view.FullSource is not null;");

        Assert.Contains("private async void OpenPapyrus_Click(object sender, RoutedEventArgs args) => await _papyrus.OpenAsync();",
            SourceContract.ReadAppSource("AssetBrowserTab.Preview.cs"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     The preview's one entry point routes every selection through the surface, which retires itself first and
    ///     reads a .pex with its own latest-only job through the tab's runner (the source's lease), showing the result
    ///     only while its node of the same source is previewed; clearing the pane hides it and closing the tab
    ///     disposes it. Near miss: a read that lands on the next selection's pane.
    /// </summary>
    [Fact]
    public void EverySelectionRoutesThroughTheSurface()
    {
        var tab = SourceContract.ReadAppSource("AssetBrowserTab.Preview.cs");
        var show = SourceContract.Extract(tab, "private void ShowPreview(AssetNode node, bool forExtraction = false)",
            "\n    }\n");
        SourceContract.AssertOrder(show, "ShowFalloutText(node, surface);",
            "if (!_papyrus.Show(_session, node, surface)) ShowNoPreview(node);",
            "if (surface == AssetPreviewSurface.None) ShowNoPreview(node);");
        var clear = SourceContract.Extract(tab, "private void ClearPreview()", "\n    }\n");
        SourceContract.AssertOrder(clear, "HideFalloutText();", "_papyrus.Hide();");
        var create = SourceContract.Extract(tab, "private AssetPapyrusPreview CreatePapyrusPreview()", "\n    }\n");
        SourceContract.AssertOrder(create, "(job, work, apply) => RunPreviewAsync(job, work, apply)",
            "!_disposed && ReferenceEquals(_previewNode, node) && ReferenceEquals(_session, session)");

        var code = SourceContract.ReadAppSource("AssetBrowserTab.xaml.cs");
        Assert.Contains("_papyrus = CreatePapyrusPreview();", code, StringComparison.Ordinal);
        var dispose = SourceContract.Extract(code, "private async Task DisposeCoreAsync()", "\n    }\n");
        Assert.Contains("try { _papyrus.Dispose(); }", dispose, StringComparison.Ordinal);

        var preview = SourceContract.ReadAppSource("AssetPapyrusPreview.cs");
        var surface = SourceContract.Extract(preview,
            "internal bool Show(AssetBrowseSession? session, AssetNode node, AssetPreviewSurface surface)", "\n    }\n");
        SourceContract.AssertOrder(surface, "Hide();", "if (surface != AssetPreviewSurface.Papyrus)",
            "PapyrusPanel.Visibility = Visibility.Visible;",
            "_ = _run(_load, token => AssetPapyrusPreviewSource.Load(session, node, strings, token)",
            "if (_isPreviewed(node, session))", "Present(view, session);");
        var hide = SourceContract.Extract(preview, "internal void Hide()", "\n    }\n");
        SourceContract.AssertOrder(hide, "_load.Cancel();", "PapyrusPanel.Visibility = Visibility.Collapsed;");
    }

    /// <summary>
    ///     The surface's stated line has one setter, which binds it to the display catalog; nothing else writes it.
    ///     Near miss: a raw Text assignment that a language change never rewrites.
    /// </summary>
    [Fact]
    public void TheStatedLineHasOneSetter()
    {
        var preview = SourceContract.ReadAppSource("AssetPapyrusPreview.cs");
        Assert.Equal(1, SourceContract.CountOccurrences(preview, "RuntimeLocalization.Bind(PapyrusStatusText,"));
        Assert.Equal(1, SourceContract.CountOccurrences(preview, "private void SetPapyrusStatus("));
        Assert.Equal(2, SourceContract.CountOccurrences(preview, "PapyrusStatusText"));
        Assert.DoesNotContain("PapyrusStatusText", SourceContract.ReadAppSource("AssetBrowserTab.Preview.cs")
            .Replace("PapyrusStatusText = PapyrusStatusText", string.Empty, StringComparison.Ordinal),
            StringComparison.Ordinal);
    }

    /// <summary>The surface's strings, in US English; the window keeps its PapyrusView_* keys.</summary>
    [Fact]
    public void TheSurfaceStringsAreEnglish()
    {
        var all = EnglishResources.All;
        Assert.Equal("Papyrus source",
            all["AssetPreview_PapyrusSource.[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"]);
        Assert.Equal("Open Papyrus view", all["AssetPreview_OpenPapyrus.Content"]);
        Assert.Equal("Show the source and the VM listing in a window",
            all["AssetPreview_OpenPapyrus.[using:Microsoft.UI.Xaml.Controls]ToolTipService.ToolTip"]);
        Assert.Equal("Reading {0}…", all["AssetPreview_ReadingPapyrus"]);
        Assert.Contains(all.Keys, key => key.StartsWith("PapyrusView_", StringComparison.Ordinal));
    }

    /// <summary>The one element of the given x:Name in the Assets markup.</summary>
    private XElement Named(string name) =>
        Assert.Single(_markup.Descendants(),
            element => (string?)element.Attribute(Xaml + "Name") == name);

    /// <summary>An attribute's value by local name, whatever XML namespace its prefix maps to, or null.</summary>
    private static string? Attribute(XElement element, string localName) =>
        element.Attributes().SingleOrDefault(attribute => attribute.Name.LocalName == localName)?.Value;
}
