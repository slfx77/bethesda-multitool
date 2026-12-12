using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the WinUI-only wiring of the record navigation authority (NAV-AUTHORITY), which the portable test target
///     cannot instantiate: every wait of a record navigation lives in Core, every source change retires the old
///     tickets before its first wait, the record tree populates publish nothing for a retired source, and a Dialogue
///     Views reference is gated by record existence.
/// </summary>
/// <remarks>
///     A source contract because none of it runs headless: <c>App/**</c> is excluded from the portable target. The
///     decisions are Core and tested for real: <c>RecordNavigationAuthorityTests</c>,
///     <c>RecordNavigationHistoryTests</c>, <c>RecordLinkNavigationTests</c> and <c>RecordTreeRevealTests</c>.
/// </remarks>
public sealed class RecordNavigationAuthorityWiringSourceContractTests
{
    /// <summary>
    ///     The navigation file keeps no wait of its own: the stages and the tree reveal run in Core. Catches a raw wait
    ///     added back in the App, where no ticket check follows it.
    /// </summary>
    [Fact]
    public void Navigation_waits_only_through_the_core_sequences()
    {
        var navigation = SourceContract.ReadAppSource("SingleFileTab.Navigation.cs");

        Assert.DoesNotContain("await Task.Delay", navigation, StringComparison.Ordinal);
        Assert.DoesNotContain("await Task.Yield", navigation, StringComparison.Ordinal);
        Assert.DoesNotContain("await _formIdBuildTask", navigation, StringComparison.Ordinal);
        Assert.DoesNotContain("SelectAndScrollToNodeAsync", navigation, StringComparison.Ordinal);
        Assert.Contains("RecordLinkNavigation.NavigateAsync(", navigation, StringComparison.Ordinal);
        Assert.Contains("RecordTreeReveal.RevealAsync(", navigation, StringComparison.Ordinal);

        var reset = SourceContract.Extract(navigation, "private void ResetNavigation()", "\n    }\n");
        SourceContract.AssertOrder(reset, "Interlocked.Increment(ref _navIndexGeneration);",
            "_navAuthority.RenewSource();", "_navHistory.Clear();");
    }

    /// <summary>
    ///     Each source change retires the old tickets before its first wait. Catches a renewal placed after the drain
    ///     (the reported window: the old click resumes while the source is being replaced), a document teardown that
    ///     lets a waiting navigation publish into the closing document, and a load-order apply that renews at its
    ///     start (a failed or cancelled apply would then stale the unchanged tree's history and populate).
    /// </summary>
    [Fact]
    public void Every_source_change_renews_before_its_first_wait()
    {
        var host = SourceContract.ReadAppSource("SingleFileTab.xaml.cs");
        var analyze = SourceContract.Extract(host,
            "private async Task AnalyzeCurrentSourceAsync(", "private async void OpenMinidumpButton_Click(");
        SourceContract.AssertOrder(analyze, "_navAuthority.RenewSource();", "await _tasks.CancelAllAndDrainAsync();");
        var dispose = SourceContract.Extract(host, "private async Task DrainClosingProducersAsync()", "#endregion");
        var renew = dispose.IndexOf("_navAuthority.RenewSource();", StringComparison.Ordinal);
        Assert.True(renew > 0, "Final retirement does not renew the source.");
        Assert.DoesNotContain("await ", dispose[..renew], StringComparison.Ordinal);
        SourceContract.AssertOrder(dispose, "_statusOwner?.Retire();", "_navAuthority.RenewSource();",
            "await _tasks.CancelAllAndDrainAsync();");
        Assert.DoesNotContain("SingleFileTab_Unloaded", host, StringComparison.Ordinal);

        var explore = SourceContract.Extract(SourceContract.ReadAppSource("SingleFileTab.Explore.cs"),
            "internal async Task ClearExploreSourceAsync(", "\n    }\n");
        SourceContract.AssertOrder(explore, "_navAuthority.RenewSource();", "await ClearExploreMediaAsync();");
        Assert.DoesNotContain("await ", explore[..explore.IndexOf("_navAuthority.RenewSource();", StringComparison.Ordinal)],
            StringComparison.Ordinal);

        var loadOrder = SourceContract.ReadAppSource("SingleFileTab.LoadOrder.cs");
        var changed = SourceContract.Extract(loadOrder, "private async Task OnLoadOrderChanged()", "\n    }\n");
        SourceContract.AssertOrder(changed, "_navAuthority.RenewSource();", "await _tasks.CancelAllAndDrainAsync();");
        var apply = SourceContract.Extract(loadOrder,
            "internal async Task<bool> ApplyExploreLoadOrderAsync(",
            "private async Task ShowPreAnalyzeLoadOrderDialogAsync(");
        SourceContract.AssertOrder(apply,
            "_navAuthority.RenewSource();", "_session.LoadOrder.Dispose();",
            "_navAuthority.RenewSource();", "_session.LoadOrder.Dispose();",
            "_navAuthority.Supersede();", "await LoadOrderDialogService.ApplyAsync(");
        Assert.Equal(2, SourceContract.CountOccurrences(apply, "_navAuthority.RenewSource();"));
    }

    /// <summary>
    ///     The record tree populates and the semantic adoption publish nothing for a retired source. Catches the old
    ///     populate that installed file A's tree into file B's tab, the adoption of file A's records into B, and file
    ///     A's progress text written into file B's placeholder.
    /// </summary>
    [Fact]
    public void The_record_tree_populates_check_their_source_after_each_wait()
    {
        var analysis = SourceContract.ReadAppSource("SingleFileTab.Analysis.cs");
        var populate = SourceContract.Extract(analysis,
            "private async Task PopulateDataBrowserCoreAsync()", "#endregion");
        SourceContract.AssertOrder(populate,
            "var sourceGeneration = _navAuthority.SourceGeneration;",
            "await GetSelectedLoadOrderViewAsync();", "if (sourceGeneration != _navAuthority.SourceGeneration)",
            "await Task.Run(", "if (sourceGeneration != _navAuthority.SourceGeneration)",
            "_esmBrowserTree = tree;",
            "        finally\n        {", "if (sourceGeneration == _navAuthority.SourceGeneration)");
        var progress = SourceContract.Extract(populate,
            "var progress = new Progress<string>(status =>", "await Task.Run(");
        SourceContract.AssertOrder(progress, "if (sourceGeneration != _navAuthority.SourceGeneration)",
            "RuntimeLocalization.SetText(ParseStatusText, status);");

        var save = SourceContract.Extract(analysis, "private async Task PopulateSaveBrowserAsync()", "#endregion");
        SourceContract.AssertOrder(save,
            "var sourceGeneration = _navAuthority.SourceGeneration;", "await Task.Run(",
            "if (sourceGeneration != _navAuthority.SourceGeneration)", "_esmBrowserTree = tree;",
            "        finally\n        {", "if (sourceGeneration == _navAuthority.SourceGeneration)");

        var ensure = SourceContract.Extract(analysis, "private async Task EnsureSemanticParseAsync()", "\n    }\n");
        SourceContract.AssertOrder(ensure, "var loaded = await loadTask;",
            "if (!ReferenceEquals(loadTask, _semanticLoadTask))", "_session.AdoptSemanticSession(loaded);");

        var reset = SourceContract.Extract(SourceContract.ReadAppSource("SingleFileTab.Display.cs"),
            "private void ResetDataBrowser()", "\n    }\n");
        Assert.Contains("ParseProgressBar.Visibility = Visibility.Collapsed;", reset, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A Dialogue Views reference is gated by record existence, never by a name map. Catches the old gate
    ///     (FormIdToDisplayName or FormIdToEditorId), which admitted the synthetic PlayerRef and refused nameless
    ///     records.
    /// </summary>
    [Fact]
    public void Dialogue_views_references_require_an_existing_record()
    {
        var views = SourceContract.ReadAppSource("SingleFileTab.DialogueViews.cs");

        Assert.Contains("requireExistingRecord: true", views, StringComparison.Ordinal);
        Assert.DoesNotContain("FormIdToDisplayName", views, StringComparison.Ordinal);
        Assert.DoesNotContain("FormIdToEditorId", views, StringComparison.Ordinal);
    }
}
