using System.Xml.Linq;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins the wiring of the kept destination folder and of "Put every file in the destination folder itself"
///     (AssetExtractionDestinationRow, the extraction settings page), which runs in no test because App/** is not
///     compiled into the test framework. What the kept folder reads as is tested for real in
///     AssetExtractionDestinationTests, and the one-folder output in AssetSelectionExtractionTests and
///     AssetRecursiveExtractionTests.
/// </summary>
public sealed class AssetExtractionDestinationSourceContractTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>
    ///     The Destination folder row opens the settings page: its label, the selectable, trimmed folder line and
    ///     Change…, each with its resources and automation id. Near miss: the row below the settings groups, out of view.
    /// </summary>
    [Fact]
    public void TheDestinationRowOpensTheSettingsPage()
    {
        var settings = Settings();
        var first = settings.Elements().First();
        var line = Named(first, "ExtractionDestinationText");
        var change = Named(first, "ChangeDestinationButton");

        Assert.Equal("ArchiveSettings", (string?)first.ElementsAfterSelf().First().Attribute(Xaml + "Name"));
        Assert.Contains(first.Elements(), element => Attribute(element, "RuntimeLocalization.Uid") == "AssetExtract_Destination");
        Assert.Equal("TextBlock", line.Name.LocalName);
        Assert.Equal("True", Attribute(line, "IsTextSelectionEnabled"));
        Assert.Equal("CharacterEllipsis", Attribute(line, "TextTrimming"));
        Assert.Equal("Assets.Extract.Destination", Attribute(line, "AutomationProperties.AutomationId"));
        Assert.Equal("ChangeDestination_Click", Attribute(change, "Click"));
        Assert.Equal("AssetExtract_ChangeDestination", Attribute(change, "RuntimeLocalization.Uid"));
        Assert.Equal("Assets.Extract.ChangeDestination", Attribute(change, "AutomationProperties.AutomationId"));
    }

    /// <summary>The one-folder box sits after Replace existing outputs and before Verbose output, off by default.</summary>
    [Fact]
    public void TheOneFolderBoxFollowsReplaceExistingOutputs()
    {
        var boxes = Settings().Elements().Where(element => element.Name.LocalName == "CheckBox")
            .Select(element => (string?)element.Attribute(Xaml + "Name")).ToList();
        var box = Named(Settings(), "ExtractIntoOneFolder");

        Assert.Equal(["AssetExportOverwrite", "ExtractIntoOneFolder", "VerboseExtraction"], boxes);
        Assert.Equal("False", Attribute(box, "IsChecked"));
        Assert.Equal("AssetExtract_OneFolder", Attribute(box, "RuntimeLocalization.Uid"));
        Assert.Equal("Assets.Extract.OneFolder", Attribute(box, "AutomationProperties.AutomationId"));

        var pane = SourceContract.ReadAppSource("AssetExtractionSettingsPane.cs");
        var read = SourceContract.Extract(pane, "internal AssetExtractionOptions ReadExtractionOptions()", "};");
        Assert.Contains("OneFolder = ExtractIntoOneFolder.IsChecked == true", read, StringComparison.Ordinal);
        Assert.Contains("ExtractIntoOneFolder = ExtractIntoOneFolder",
            SourceContract.ReadAppSource("AssetBrowserTab.Export.cs"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     An extraction reads the kept folder first; only without one does the picker open, and its answer is kept.
    ///     The song export keeps its own picker (one file, another place). Near misses: the picker opened every time,
    ///     or its answer not kept.
    /// </summary>
    [Fact]
    public void TheExtractionUsesTheKeptFolderBeforeThePicker()
    {
        var export = SourceContract.ReadAppSource("AssetBrowserTab.Export.cs");
        var extract = SourceContract.Extract(export, "private async Task ExportSelectedAsync()", "\n    }\n");
        SourceContract.AssertOrder(extract, "var output = _extractionDestination.KeptFolder();", "if (output is null)",
            "output = await PickFolderAsync();", "if (output is null || _disposed) return;",
            "_extractionDestination.Keep(output);", "AssetSelectionExtraction.RunAsync(");
        Assert.Equal(1, SourceContract.CountOccurrences(extract, "PickFolderAsync()"));

        var song = SourceContract.Extract(export, "private async Task ExportSongAsync(bool wave)", "\n    }\n");
        Assert.Contains("var output = await PickFolderAsync();", song, StringComparison.Ordinal);
        Assert.DoesNotContain("_extractionDestination", song, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The row is connected to the gallery's workflow store before its first wait and restored after the
    ///     gallery's own settings, each failure a view-setting failure; closing the tab waits for its last write.
    ///     A folder chosen while the restore reads wins. Near miss: a restore that overwrites a newer choice.
    /// </summary>
    [Fact]
    public void TheKeptFolderIsRestoredAndWrittenWithTheGallerySettings()
    {
        var gallery = SourceContract.ReadAppSource("AssetBrowserTab.Gallery.cs");
        var initialize = SourceContract.Extract(gallery,
            "private async Task InitializeGallerySettingsAsync(LocalizationController localization)", "\n    }\n");
        SourceContract.AssertOrder(initialize, "_extractionDestination.Connect(target);",
            "await AssetGalleryFilter.InitializeAsync(", "await RestoreRecursionAsync(store, recursionRevision);",
            "await _extractionDestination.RestoreAsync(store);", "GallerySettingsFailed(this, failure);");
        var dispose = SourceContract.Extract(gallery, "private async Task DisposeGalleryAsync()", "\n    }\n");
        SourceContract.AssertOrder(dispose, "await _galleryInitialization;", "await _extractionDestination.Tail;",
            "await AssetGalleryFilter.DisposeAsync();");

        var row = SourceContract.ReadAppSource("AssetExtractionDestinationRow.cs");
        var restore = SourceContract.Extract(row, "internal async Task RestoreAsync(WorkflowSettingsStore store)",
            "\n    }\n");
        SourceContract.AssertOrder(restore, "var revision = _revision;", "await Task.Run(",
            "AssetExtractionDestination.Parse(values)", "_writes?.SetStored(stored);", "revision != _revision",
            "Show(folder);");
        var keep = SourceContract.Extract(row, "internal void Keep(string folder)", "\n    }\n");
        SourceContract.AssertOrder(keep, "_revision++;", "Show(folder);", "_writes?.Queue(folder);");
        var kept = SourceContract.Extract(row, "internal string? KeptFolder()", "\n    }\n");
        Assert.Contains("AssetExtractionDestination.Usable(folder) is null", kept, StringComparison.Ordinal);
        Assert.Contains("failure => GallerySettingsFailed(this, failure)",
            SourceContract.ReadAppSource("AssetBrowserTab.Export.cs"), StringComparison.Ordinal);
    }

    /// <summary>The start button no longer says it asks for a folder, since it asks only when none is kept.</summary>
    [Fact]
    public void TheStartButtonSaysExtract()
    {
        Assert.Equal("Extract", EnglishResources.All["AssetExtract_StartExtraction.Content"]);
        Assert.Equal("Not chosen yet. You choose it when the extraction starts.",
            EnglishResources.All["AssetExtract_DestinationNone"]);
    }

    /// <summary>The settings page's scrolling StackPanel.</summary>
    private static XElement Settings() => XDocument.Parse(SourceContract.ReadAppSource("AssetBrowserTab.xaml"))
        .Descendants()
        .Single(element => element.Name.LocalName == "Grid" &&
                           (string?)element.Attribute(Xaml + "Name") == "ExtractionSettings")
        .Descendants()
        .First(element => element.Name.LocalName == "StackPanel");

    /// <summary>The one descendant of the given x:Name under <paramref name="owner" />.</summary>
    private static XElement Named(XElement owner, string name) =>
        Assert.Single(owner.Descendants(), element => (string?)element.Attribute(Xaml + "Name") == name);

    /// <summary>An attribute's value by local name, whatever XML namespace its prefix maps to, or null.</summary>
    private static string? Attribute(XElement element, string localName) =>
        element.Attributes().SingleOrDefault(attribute => attribute.Name.LocalName == localName)?.Value;
}
