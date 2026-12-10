using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the Explore wiring that cannot run headless (a WinUI drop, the window's status bar): every route that
///     opens a source goes through the one planner, a drop follows the Open button's rule, and what the planner found
///     or could not place is shown. The decisions themselves run for real in ExploreSourceNoticeTests and the
///     GameSourceText tests; these pins name members and their order only.
/// </summary>
public sealed class ExploreDropSourceContractTests
{
    private static readonly string[] Routes =
    [
        "private async void OnLoaded(",
        "private async void OpenFile_Click(",
        "private async void OpenFolder_Click(",
        "private async void Workspace_Drop(",
        "private async void Reload_Click(",
        "private async void OnArchiveOpenRequested(",
        "private async void OnArchiveReturnRequested("
    ];

    /// <summary>Explore's root accepts a drop and names the two handlers.</summary>
    [Fact]
    public void Root_AcceptsADrop()
    {
        var root = XDocument.Parse(SourceContract.ReadAppSource("ExploreTab.xaml")).Root!;

        Assert.Equal("True", (string?)root.Attribute("AllowDrop"));
        Assert.Equal("Workspace_DragOver", (string?)root.Attribute("DragOver"));
        Assert.Equal("Workspace_Drop", (string?)root.Attribute("Drop"));
    }

    /// <summary>
    ///     The source line and the status bar under it are 8 px apart, and a closed bar is collapsed, so the gap shows
    ///     only while both do. The near miss is the stack without spacing, which put the bar right under the text.
    /// </summary>
    [Fact]
    public void SourceLine_AndStatusBar_AreSpaced()
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var root = XDocument.Parse(SourceContract.ReadAppSource("ExploreTab.xaml")).Root!;
        var bar = root.Descendants().Single(e => (string?)e.Attribute(x + "Name") == "WorkspaceStatus");
        var stack = bar.Parent!;

        Assert.Equal("StackPanel", stack.Name.LocalName);
        Assert.Equal("8", (string?)stack.Attribute("Spacing"));
        var identity = stack.Elements().First();
        Assert.Equal("RecordSourceIdentity", (string?)identity.Attribute(x + "Name"));
        Assert.Contains(identity.Elements(), child => (string?)child.Attribute(x + "Name") == "RecordSourcePlatformBadge");
        Assert.Equal("{x:Bind WorkspaceStatus.IsOpen, Mode=OneWay}", (string?)bar.Attribute("Visibility"));
    }

    /// <summary>
    ///     A drop opens its first item through OpenTrackedAsync, only while the Open button is enabled; an item with no
    ///     path says so. The near misses are a drop that opens the path itself (bypassing the planner), one that runs
    ///     during another opening, and one that is accepted and then does nothing.
    /// </summary>
    [Fact]
    public void Drop_OpensThroughThePlanner_UnderTheOpenButtonsRule()
    {
        var explore = SourceContract.ReadAppSource("ExploreTab.xaml.cs");

        var over = SourceContract.Extract(explore, "private void Workspace_DragOver(", "\n    }\n");
        SourceContract.AssertOrder(over, "_openWorkspaceButton.IsEnabled", "DataPackageOperation.Link",
            "\"OpenSource_DropCaption\"");
        var drop = SourceContract.Extract(explore, "private async void Workspace_Drop(", "\n    }\n");
        SourceContract.AssertOrder(drop, "_openWorkspaceButton.IsEnabled", "GetStorageItemsAsync()", "items[0].Path",
            "deferral.Complete();", "\"OpenSource_DropNoPath\"",
            "await OpenTrackedAsync(path, ExploreOpeningRoute.Other);");
    }

    /// <summary>
    ///     Every route opens through OpenTrackedAsync, the one caller of OpenSourceAsync, the only place that plans
    ///     (ExploreSourcePlanner.Create) and mounts (BethesdaBrowseSource.Open) an opening. The one other plan and
    ///     mount is no route: after a load order change a memory dump is mounted again with the new donors
    ///     (RefreshDumpAssetsAsync), called only from the load order's apply, for the records' own primary path, which
    ///     it plans before it mounts the plan. The near miss is a new route that mounts a path the planner never saw,
    ///     or one that skips the trail.
    /// </summary>
    [Fact]
    public void EveryRoute_OpensThroughThePlanner()
    {
        var explore = SourceContract.ReadAppSource("ExploreTab.xaml.cs");

        foreach (var route in Routes)
        {
            Assert.Contains("OpenTrackedAsync(", SourceContract.Extract(explore, route, "\n    }\n"),
                StringComparison.Ordinal);
        }

        Assert.Equal(1, SourceContract.CountOccurrences(explore, "await OpenSourceAsync("));
        var open = SourceContract.Extract(explore, "internal async Task OpenSourceAsync(", "\n    }\n");
        Assert.Equal(1, SourceContract.CountOccurrences(open, "ExploreSourcePlanner.Create("));
        Assert.Equal(1, SourceContract.CountOccurrences(open, "BethesdaBrowseSource.Open("));

        // The dump's remount: the definition and the one call, in the load order's apply.
        Assert.Equal(2, SourceContract.CountOccurrences(explore, "RefreshDumpAssetsAsync("));
        Assert.Contains("await RefreshDumpAssetsAsync(path, cancellation.Token);",
            SourceContract.Extract(explore, "private async void LoadOrder_Click(", "\n    }\n"), StringComparison.Ordinal);
        var refresh = SourceContract.Extract(explore,
            "private async Task RefreshDumpAssetsAsync(string primary, CancellationToken token)", "\n    }\n");
        SourceContract.AssertOrder(refresh, "dump.HasSelection(primary, donors)", "return;",
            "ExploreSourcePlanner.Create(primary, token)", "BethesdaBrowseSource.Open(plan,", "_plan = plan;");
        Assert.Equal(2, SourceContract.CountOccurrences(explore, "ExploreSourcePlanner.Create("));
        Assert.Equal(2, SourceContract.CountOccurrences(explore, "BethesdaBrowseSource.Open("));
    }

    /// <summary>
    ///     An unconfirmed program opens nothing and shows its sentence before anything is retired; a completed opening
    ///     shows its sentence (or closes the bar) after the asset source is attached, and the summary names what was
    ///     found. The near misses are the old closing of the bar and an archive opening tried for a stray program.
    /// </summary>
    [Fact]
    public void Opening_ShowsWhatThePlannerFound()
    {
        var explore = SourceContract.ReadAppSource("ExploreTab.xaml.cs");

        var open = SourceContract.Extract(explore, "internal async Task OpenSourceAsync(", "\n    }\n");
        SourceContract.AssertOrder(open, "ExploreSourcePlanner.Create(", "ExploreSourceNotice.OpensNothing(plan)",
            "ShowResolutionStatus(plan.Resolution);", "retiring = true;",
            "await AssetsBrowser.AttachWorkspaceSourceAsync(", "ShowResolutionStatus(plan.Resolution);");
        Assert.DoesNotContain("WorkspaceStatus.IsOpen = false;", open, StringComparison.Ordinal);
        var summary = SourceContract.Extract(explore, "private void UpdateRecordSourceSummary()", "\n    }\n");
        Assert.Contains("GameSourceText.FoundLine(", summary, StringComparison.Ordinal);
        var status = SourceContract.Extract(explore, "private void ShowResolutionStatus(", "\n    }\n");
        SourceContract.AssertOrder(status, "GameSourceText.Sentence(", "InfoBarSeverity.Informational");
    }
}
