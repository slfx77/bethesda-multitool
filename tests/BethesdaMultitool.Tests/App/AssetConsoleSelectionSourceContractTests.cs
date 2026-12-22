using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the wiring of Select console files, the source's default console checks and their census line
///     (AssetConsoleChecks, AssetConsoleFormatPresenter), which runs in no test because App/** is not compiled into the
///     test framework. What they pick is tested for real in AssetConsoleSelectionTests and AssetConsoleDefaultChecksTests
///     and the counts they report in AssetConsoleFormatCensusTests.
/// </summary>
public sealed class AssetConsoleSelectionSourceContractTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>
    ///     The command sits right after Select none, hidden until a source with a Format column is attached, bound to its
    ///     resources and its handler. Near miss: a button visible for a source with no NIF or DDX.
    /// </summary>
    [Fact]
    public void TheButtonFollowsSelectNone()
    {
        var commands = Commands();
        var buttons = commands.Elements().Where(element => element.Name.LocalName == "Button").ToList();
        var selectNone = buttons.Single(button => Attribute(button, "AutomationProperties.AutomationId") == "Assets.SelectNone");
        var console = buttons.Single(button => (string?)button.Attribute(Xaml + "Name") == "SelectConsoleButton");

        Assert.Equal(buttons.IndexOf(selectNone) + 1, buttons.IndexOf(console));
        Assert.Equal("AssetExport_SelectConsole", Attribute(console, "RuntimeLocalization.Uid"));
        Assert.Equal("Assets.SelectConsole", Attribute(console, "AutomationProperties.AutomationId"));
        Assert.Equal("SelectConsoleFiles_Click", Attribute(console, "Click"));
        Assert.Equal("Collapsed", Attribute(console, "Visibility"));
        var checks = SourceContract.ReadAppSource("AssetConsoleChecks.cs");
        Assert.Contains(
            "SelectConsoleButton.Visibility = _formats.HasCandidates ? Visibility.Visible : Visibility.Collapsed;",
            checks, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The census's reading progress goes to the window's status line (work in progress, which changes every 100
    ///     files), and its result becomes a part of the page's one status line, which the page announces: the command
    ///     row holds no census text of its own (design-claude's shape of December 21). Near misses: the progress put in
    ///     the page's status line, where Narrator would read it over and over; a census line beside the commands again.
    /// </summary>
    [Fact]
    public void TheProgressGoesToTheWindowAndTheResultToTheStatusLine()
    {
        Assert.DoesNotContain(Commands().Elements(), element => element.Name.LocalName == "TextBlock");

        var checks = SourceContract.ReadAppSource("AssetConsoleChecks.cs");
        var progressed = SourceContract.Extract(checks, "private void FormatsProgressed(", "\n    }\n");
        SourceContract.AssertOrder(progressed, "_progressShown = true;", "ShowProgress(progress);");
        Assert.DoesNotContain("StatusChanged", progressed, StringComparison.Ordinal);
        var hide = SourceContract.Extract(checks, "private void HideProgress()", "\n    }\n");
        SourceContract.AssertOrder(hide, "if (!_progressShown)", "_progressShown = false;", "ShowProgress(null);");
        var line = SourceContract.Extract(checks, "private void ShowLine(", "\n    }\n");
        SourceContract.AssertOrder(line, "AssetResultsStatus.Census(catalog, summary)", "_whole = whole;",
            "StatusChanged();");

        var export = SourceContract.ReadAppSource("AssetBrowserTab.Export.cs");
        Assert.Contains("ShowProgress = ShowConsoleProgress,", export, StringComparison.Ordinal);
        Assert.Contains("StatusChanged = UpdateGalleryStatus", export, StringComparison.Ordinal);
        var window = SourceContract.Extract(export, "private void ShowConsoleProgress(", "\n    }\n");
        SourceContract.AssertOrder(window,
            "window.SetStatusResource(\"AssetConsole_Reading\", reading.Completed, reading.Total);",
            "window.SetStatus(string.Empty);");
    }

    /// <summary>
    ///     Select all and Select console files take their rows from one method, so the two cannot drift: the search
    ///     box's text and the type filter are respected, and the whole source is used when neither narrows. Near miss:
    ///     the shown-rows rule copied into the second handler.
    /// </summary>
    [Fact]
    public void BothCommandsCallTheSharedShownRowsRule()
    {
        var export = SourceContract.ReadAppSource("AssetBrowserTab.Export.cs");
        var selectVisible = SourceContract.Extract(SourceContract.ReadAppSource("AssetBrowserTab.Results.cs"),
            "private void ToggleVisibleFiles()", "\n    }\n");
        var selectConsole = SourceContract.Extract(export, "private async void SelectConsoleFiles_Click(", "\n    }\n");

        Assert.Contains("ShownAssetFiles(selection)", selectVisible, StringComparison.Ordinal);
        Assert.Contains("checks.SelectConsoleFilesAsync(selection, ShownAssetFiles(selection))", selectConsole,
            StringComparison.Ordinal);
        Assert.Equal(1, SourceContract.CountOccurrences(export, "AssetGalleryProjection.Search("));
        Assert.Equal(1, SourceContract.CountOccurrences(export, "projection.Kinds.Admits("));
        var shown = SourceContract.Extract(export, "private IReadOnlyList<AssetNode>? ShownAssetFiles(", "\n    }\n");
        SourceContract.AssertOrder(shown, "_results.Query", "return null;",
            "AssetGalleryProjection.Search(", "selection.Checks.ContainsNode(node)");
    }

    /// <summary>
    ///     The command waits for the census (a second click while it reads is ignored), REPLACES the checks with the
    ///     picks, turns on their conversion, then opens the extraction settings page. Near misses: Apply without the
    ///     Clear (Select all's adding), the page opened before the options change, a second waiting click.
    /// </summary>
    [Fact]
    public void TheCommandReplacesTheChecksThenTurnsOnTheirConversion()
    {
        var checks = SourceContract.ReadAppSource("AssetConsoleChecks.cs");
        var select = SourceContract.Extract(checks, "internal async Task SelectConsoleFilesAsync(", "\n    }\n");
        SourceContract.AssertOrder(select, "if (_waiting)", "_waiting = true;", "await _formats.RequestAsync(selection);",
            "ReferenceEquals(_currentSelection(), selection)", "Check(selection, shown ?? census.Candidates, census);",
            "_waiting = false;");
        var check = SourceContract.Extract(checks, "private void Check(", "\n    }\n");
        SourceContract.AssertOrderIgnoringWhitespace(check, "AssetConsoleSelection.Pick(", "Checks.Clear(",
            "Checks.Apply(", "TurnOnConsoleConversion(", "SetExtractionPage(true)");
        SourceContract.AssertOrderIgnoringWhitespace(checks, "Checks.Clear(", "Checks.Apply(",
            "TurnOnConsoleConversion(", "SetExtractionPage(true)");
    }

    /// <summary>
    ///     For console models Convert meshes is turned off before PC meshes is ticked: its Unchecked handler enables PC
    ///     meshes again, and while it is on the extraction writes .glb or .blend. DDX textures tick Convert textures and
    ///     leave the texture output as chosen. Near miss: PcMeshes ticked first, while it is still disabled.
    /// </summary>
    [Fact]
    public void ConvertMeshesTurnsOffBeforePcMeshesIsTicked()
    {
        var pane = SourceContract.ReadAppSource("AssetExtractionSettingsPane.cs");
        var turn = SourceContract.Extract(pane, "internal bool TurnOnConsoleConversion(bool meshes, bool textures)",
            "\n    }\n");

        SourceContract.AssertOrder(turn, "meshesTurnedOff = ConvertMeshes.IsChecked == true;",
            "ConvertMeshes.IsChecked = false", "PcMeshes.IsChecked = true", "ConvertTextures.IsChecked = true",
            "return meshesTurnedOff;");
        Assert.DoesNotContain("TextureOutput", turn, StringComparison.Ordinal);
        Assert.DoesNotContain("MeshOutput", turn, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The default checks: the census starts at the attach of every source with a Format column, which
    ///     AttachGallerySource hands over, and the presenter watches the source's checks from then on. Near misses: a
    ///     census that waits for the Details view, so a source opened in Thumbnail view never gets its default; a
    ///     watch begun after the census, which would miss a check made while it reads.
    /// </summary>
    [Fact]
    public void TheCensusStartsAtTheAttachAndTheChecksAreWatchedFromThen()
    {
        var gallery = SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs");
        var attach = SourceContract.Extract(gallery, "private void AttachGallerySource()", "\n    }\n");
        Assert.Contains("_consoleFormats?.Attach(selection);", attach, StringComparison.Ordinal);

        var presenter = SourceContract.ReadAppSource("AssetConsoleFormatPresenter.cs");
        var attachPresenter = SourceContract.Extract(presenter, "internal void Attach(AssetTreeSelection selection)",
            "\n    }\n");
        SourceContract.AssertOrder(attachPresenter, "Forget();", "_attached = selection;", "if (!_hasCandidates)",
            "_watchedChecks = selection.Checks;", "_watchedChecks.Changed += ChecksChanged;", "Start(selection);");
        var changed = SourceContract.Extract(presenter, "private void ChecksChanged(", ";");
        Assert.Contains("=> _touched = true", changed, StringComparison.Ordinal);
    }

    /// <summary>
    ///     When the census ends the presenter stops watching first (its own checks are no touch), then decides with the
    ///     source's checked count and the untouched flag; the rule itself (nothing while SelectedCount is not 0 or after
    ///     a touch) is AssetConsoleDefaultChecksTests'. Near misses: the decision made from the shown rows, or without
    ///     the count or the flag.
    /// </summary>
    [Fact]
    public void TheDefaultIsDecidedFromTheCheckedCountAndTheUntouchedFlag()
    {
        var presenter = SourceContract.ReadAppSource("AssetConsoleFormatPresenter.cs");
        var decide = SourceContract.Extract(presenter, "private IReadOnlyList<AssetNode> DecideDefaultChecks(",
            "\n    }\n");
        SourceContract.AssertOrder(decide, "StopWatchingChecks();",
            "AssetConsoleDefaultChecks.Decide(census, census.Candidates, selection.Checks.SelectedCount, _touched)");
        var take = SourceContract.Extract(presenter, "internal IReadOnlyList<AssetNode> TakeDefaultChecks(",
            "\n    }\n");
        SourceContract.AssertOrder(take, "ReferenceEquals(_attached, selection) ? _defaultChecks : []",
            "_defaultChecks = [];", "return defaults;");
        var core = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "AssetBrowse",
            "AssetConsoleDefaultChecks.cs");
        Assert.Contains("if (touched || selectedCount != 0)", core, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The published census hands the default set on only while no command waits for it; the default checks and
    ///     turns on the conversion like the command, but never opens the settings page (the person did not ask). Near
    ///     miss: SetExtractionPage called on open.
    /// </summary>
    [Fact]
    public void TheDefaultChecksWithoutOpeningTheSettingsPage()
    {
        var checks = SourceContract.ReadAppSource("AssetConsoleChecks.cs");
        var published = SourceContract.Extract(checks, "private void FormatsPublished(", "\n    }\n");
        SourceContract.AssertOrder(published, "if (_waiting)", "_formats.TakeDefaultChecks(selection)",
            "CheckByDefault(selection, defaults, census, summary);");
        var byDefault = SourceContract.Extract(checks, "private void CheckByDefault(", "\n    }\n");
        SourceContract.AssertOrderIgnoringWhitespace(byDefault, "AssetConsoleSelection.Pick(", "Checks.Apply(",
            "TurnOnConsoleConversion(picked.AnyNif, picked.AnyDdx)", "Line(catalog, summary, count, meshesTurnedOff, true)");
        Assert.DoesNotContain("SetExtractionPage", byDefault, StringComparison.Ordinal);
        Assert.DoesNotContain("Checks.Clear(", byDefault, StringComparison.Ordinal);
        Assert.Contains("catalog.Format(\"AssetConsole_DefaultChecked\", count)", checks, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ClearGallerySource forgets the source through the presenter, which removes its Changed subscription, as
    ///     closing the tab does. Near miss: a subscription left on the old source's checks.
    /// </summary>
    [Fact]
    public void TheChecksWatchEndsWithTheSource()
    {
        var gallery = SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs");
        var clear = SourceContract.Extract(gallery, "private void ClearGallerySource()", "\n    }\n");
        Assert.Contains("_consoleFormats?.Clear();", clear, StringComparison.Ordinal);

        var presenter = SourceContract.ReadAppSource("AssetConsoleFormatPresenter.cs");
        var forget = SourceContract.Extract(presenter, "private void Forget()", "\n    }\n");
        SourceContract.AssertOrder(forget, "_job.Cancel();", "StopWatchingChecks();", "_touched = false;",
            "_defaultChecks = [];");
        Assert.Contains("StopWatchingChecks();", SourceContract.Extract(presenter, "public void Dispose()", "\n    }\n"),
            StringComparison.Ordinal);
        var stop = SourceContract.Extract(presenter, "private void StopWatchingChecks()", "\n    }\n");
        SourceContract.AssertOrder(stop, "checks.Changed -= ChecksChanged;", "_watchedChecks = null;");
        Assert.Equal(1, SourceContract.CountOccurrences(presenter, "Changed += ChecksChanged"));
    }

    /// <summary>The Assets pane's export command row.</summary>
    private static XElement Commands() => XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"))
        .Descendants()
        .Single(element => element.Name.LocalName == "WrapPanel" &&
                           (string?)element.Attribute(Xaml + "Name") == "AssetExportCommands");

    /// <summary>The one element of the given x:Name directly under <paramref name="owner" />.</summary>
    private static XElement Named(XElement owner, string name) =>
        Assert.Single(owner.Elements(), element => (string?)element.Attribute(Xaml + "Name") == name);

    /// <summary>An attribute's value by local name, whatever XML namespace its prefix maps to, or null.</summary>
    private static string? Attribute(XElement element, string localName) =>
        element.Attributes().SingleOrDefault(attribute => attribute.Name.LocalName == localName)?.Value;
}
