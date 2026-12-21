using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the Export panel of Explore &gt; Maps for a Stormhold or Dawnstar entry (the owner's ruling of November 24,
///     2026: "Yes, add GUI export"): a code-built panel laid out as Shared's design BML1, an "Images" group (the floor
///     plan as the main command, then the game screen) and a "Model" group (GLB and Blender, the help line as its
///     heading's hover text) with four buttons named by their texts, and a polite status line; each button runs the command line's own route through
///     <c>TravelsExportActions</c> off the UI thread; and the pane's side: the panel returned for the Export slot of a
///     Stormhold or Dawnstar entry, fed the game screen panel's place, and disposed with the pane.
/// </summary>
/// <remarks>
///     A source contract because the panel and the pane are WinUI-bound (<c>App/**</c> is excluded from the portable
///     target). The routes themselves, the files they write and their refusals, are tested for real in
///     <c>TravelsExportActionsTests</c>.
/// </remarks>
public sealed class TravelsExportPanelSourceContractTests
{
    /// <summary>
    ///     The panel's controls carry their automation ids, the status line its live setting, each button its text as its
    ///     accessible name, the groups their buttons in the design's order (the Model group hidden where no model is
    ///     offered), and the exports go through <c>TravelsExportActions</c>. Controls that must fail: a button left
    ///     unnamed for a screen reader; an export written by the panel's own code (a second route the CLI does not
    ///     share); the game screen saved in the map view, which has no place; the Model group left showing for the layout
    ///     entry.
    /// </summary>
    [Fact]
    public void ThePanel_IsLabeledAndUsesTheCommandLinesRoutes()
    {
        var panel = CodeLines(SourceContract.ReadAppSource("ClassicTravelsExportPanel.cs"));
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(panel, "private void Compose()", "\n    }\n"),
            "_images = new PanelSection(_composedIn, _floorPlan, _screen);",
            "_model = new PanelSection(Strings.Get(\"ClassicMapExport_Model\"), _glb, _blender)",
            "Hint = Strings.Get(\"ClassicMapExport_Help\")", "_body.Children.Add(_images);",
            "_body.Children.Add(_model);", "_body.Children.Add(_status);");
        SourceContract.AssertContainsIgnoringWhitespace(
            "model.Visibility = map ? Visibility.Visible : Visibility.Collapsed;", panel);
        SourceContract.AssertContainsIgnoringWhitespace(
            "AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);", panel);
        foreach (var id in (string[])["Glb", "Blender", "FloorPlan", "Screen"])
        {
            SourceContract.AssertContainsIgnoringWhitespace("\"Explore.Maps.Export." + id + "\"", panel);
            SourceContract.AssertContainsIgnoringWhitespace("\"ClassicMapExport_" + id + "\"", panel);
        }

        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(panel, "private static void Label(Button button, string key)", "\n    }\n"),
            "var text = Strings.Get(key);", "button.Content = text;", "AutomationProperties.SetName(button, text);");
        SourceContract.AssertContainsIgnoringWhitespace(
            "TravelsExportActions.ModelAsync(input, entryId, path, format, null, token)", panel);
        SourceContract.AssertContainsIgnoringWhitespace(
            "TravelsExportActions.FloorPlan(input, entryId, folder, token)", panel);
        SourceContract.AssertContainsIgnoringWhitespace("TravelsExportActions.Screen(input, place, folder, token)",
            panel);
        SourceContract.AssertContainsIgnoringWhitespace(
            "_screen.Visibility = map && _mode == WorldViewerMode.Scene3D ? Visibility.Visible : Visibility.Collapsed;",
            panel);
    }

    /// <summary>
    ///     The pane returns the panel for the Export slot of a Stormhold or Dawnstar entry before it looks at the
    ///     Settings slot, feeds it the game screen panel's place and the source's install, and disposes it with the
    ///     game screen panel. Controls that must fail: the panel offered for another game; the panel never disposed (a
    ///     running export would outlive the pane).
    /// </summary>
    [Fact]
    public void ThePane_OffersThePanelForTheExportSlot()
    {
        var pane = CodeLines(SourceContract.ReadAppSource("ClassicWorldMapPane.cs"));
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "public Microsoft.UI.Xaml.FrameworkElement? GetPanel(", "\n    }\n"),
            "if (slot == WorldViewerPanelSlot.Export && entry is not null && _source is { } exportSource &&",
            "TravelsExportActions.IsOfferedFor(exportSource.Profile.Game, entry.Id))",
            "_travelsExport ??= new ClassicTravelsExportPanel(() => _gameScreen?.ShownPlace);",
            "_travelsExport.Show(exportSource.InstallRoot, entry.Id, mode);", "return _travelsExport;",
            "if (slot == WorldViewerPanelSlot.Settings && mode == WorldViewerMode.Scene3D");
        SourceContract.AssertOrderIgnoringWhitespace(
            SourceContract.Extract(pane, "private async Task DisposeCoreAsync()", "\n    }\n"),
            "_gameScreen?.Dispose();", "_travelsExport?.Dispose();", "_travelsExport = null;");
    }

    /// <summary>
    ///     The source's code lines (comment lines dropped, so a commented-out line cannot satisfy a contract), with line
    ///     endings made LF so the extracts' "\n    }\n" ends match either checkout.
    /// </summary>
    private static string CodeLines(string source)
    {
        return string.Join('\n', source.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n')
            .Where(static line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)));
    }
}
