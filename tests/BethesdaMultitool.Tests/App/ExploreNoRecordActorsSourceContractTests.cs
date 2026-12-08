using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The Actors tab of a source with no record file says why it lists nothing, where it cannot run headless (App/**
///     is compiled by no test; the recognizer itself is tested in RedguardDemoFolderTests). Look 88 of November 24
///     opened the 1998 Redguard demo's Common_Files: Explore found no game (its install markers name ENGLISH.RTX, the
///     demo ships ENGDEMO.RTX), so the Data pane never loaded and the Actors tab kept its XAML default, "Run analysis
///     on an ESM to browse NPCs", a sentence about a file Redguard does not have.
/// </summary>
public sealed class ExploreNoRecordActorsSourceContractTests
{
    private static readonly string[] SentenceKeys = ["NpcBrowser_RedguardDemo", "NpcBrowser_NoRecordSource"];

    /// <summary>
    ///     Explore's no-record branch asks whether the opened folder is the Redguard demo's, on a worker, after it
    ///     shows Assets, and hands the answer to the Data pane; a folder of several plugins (Choose a plugin) keeps the
    ///     prompt. Near miss: the question asked on every opening, or before the Assets view is shown.
    /// </summary>
    [Fact]
    public void ExploresNoRecordBranchTellsTheActorsTabWhy()
    {
        var explore = SourceContract.ReadAppSource("ExploreTab.xaml.cs");
        SourceContract.AssertOrder(explore, "var primaryPath = plan.MountedPrimary?.Identity ?? plan.AnalysisPath;",
            "if (primaryPath is null)");
        var branch = SourceContract.Extract(explore, "if (primaryPath is null)", "else");
        SourceContract.AssertOrderIgnoringWhitespace(branch,
            "\"Explore_ChoosePlugin\" : \"Explore_NoRecords\");",
            "WorkspaceShell.SelectedView = \"assets\";",
            "if (plan.RecordCandidates.Count + plan.MountedCandidates.Count <= 1)",
            "await Task.Run(() => RedguardDemoFolder.Matches(plan.SourcePath), cancellation.Token);",
            "DataBrowser.ShowActorsWithoutRecords(redguardDemo);");
        Assert.Equal(1, SourceContract.CountOccurrences(explore, "RedguardDemoFolder.Matches("));
        Assert.Contains("using BethesdaMultitool.Core.Formats.Redguard;", explore, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The Actors tab's line comes from the two resources, bound for a live language change; the reset that the
    ///     next source runs returns the line to its prompt through SetRaw, which retires that binding (a plain Text
    ///     assignment left it, so a language change would bring the old sentence back).
    /// </summary>
    [Fact]
    public void TheActorsTabStatesTheSourceAndItsResetRetiresTheSentence()
    {
        var browser = SourceContract.ReadAppSource("SingleFileTab.NpcBrowser.cs");
        var show = SourceContract.Extract(browser, "internal void ShowActorsWithoutRecords(bool redguardDemo)",
            "private static string EscapeJsString(");
        SourceContract.AssertContainsIgnoringWhitespace(
            "RuntimeLocalization.SetText(NpcBrowserStatusText, redguardDemo ? \"NpcBrowser_RedguardDemo\" : " +
            "\"NpcBrowser_NoRecordSource\");", show);

        var reset = SourceContract.Extract(browser, "private void ResetNpcBrowser()",
            "internal void ShowActorsWithoutRecords(");
        SourceContract.AssertContainsIgnoringWhitespace(
            "RuntimeLocalization.SetRaw(NpcBrowserStatusText, TextBlock.TextProperty, " +
            "\"Open a plugin or memory dump to browse NPCs.\");", reset);
        Assert.DoesNotContain("NpcBrowserStatusText.Text = \"Open a plugin or memory dump to browse NPCs.\";", reset,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     Both sentences exist and fit the tab's one-line placeholder (EmptyTabPlaceholderStyle does not wrap, inside
    ///     a 600-DIP panel: 80 characters at 14 px), and neither speaks of an ESM or of running an analysis. Near miss:
    ///     the ESM prompt reused for Redguard.
    /// </summary>
    [Fact]
    public void BothSentencesExistAreOneLineAndAvoidEsmWording()
    {
        var resources = SourceContract.ReadSource("src", "BethesdaMultitool", "Strings", "en-US", "Resources.resw");
        foreach (var key in SentenceKeys)
        {
            var start = "<data name=\"" + key + "\" xml:space=\"preserve\"><value>";
            var value = SourceContract.Extract(resources, start, "</value>")[start.Length..];
            Assert.InRange(value.Length, 1, 80);
            Assert.DoesNotContain("ESM", value, StringComparison.Ordinal);
            Assert.DoesNotContain("analysis", value, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains("Redguard demo", SourceContract.Extract(resources, "<data name=\"NpcBrowser_RedguardDemo\"",
            "</data>"), StringComparison.Ordinal);
    }
}
