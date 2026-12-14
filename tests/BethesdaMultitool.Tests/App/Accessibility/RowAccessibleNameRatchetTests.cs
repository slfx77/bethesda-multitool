using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App.Accessibility;

/// <summary>
///     Ratchet for the accessible names of GENERATED rows, which <see cref="XamlAccessibilityRatchetTests" /> cannot
///     see: it checks the controls declared in XAML, not the rows a list or tree makes from its items. On 2026-11-16
///     every record browser row announced itself to UI Automation as "BethesdaMultitool.EsmBrowserNode" (measured for
///     the node-mode TreeView, whose template root is a panel: the row was named by its node's ToString, and the type
///     had none; for the other list controls the same route is inferred).
///     <para>
///         Every TreeView, ListView, GridView, ItemsRepeater, ItemsView, ListBox and FlipView of the App XAML must be
///         listed in <see cref="Rows" /> with its row type and the means that names its rows; a template's x:DataType
///         must be the listed type; the template must be found (in any App XAML file, through StaticResource or
///         ThemeResource; an ItemTemplateSelector fails); and each means is pinned in source. For a row with a XAML
///         template, every text the template binds (TextBlock and Run Text, the Content of HyperlinkButton,
///         CheckBox, Button, ToggleButton and ContentControl) must appear in the ToString expression in display
///         order, and a bare binding fails because it shows the ToString this package replaces.
///     </para>
///     <para>
///         This is a source contract because App code is compiled by no test: the name each ToString builds is tested
///         for real in Core/Ui/RowAccessibleNameTests and AppRowAccessibleNameTests. Lists built in code are outside
///         it: the load order dialog's ListView (LoadOrderDialogService.cs:144, fixed through LoadOrderEntry and tested
///         in AppRowAccessibleNameTests), and the DisplayMemberPath or TextBlock lists of SingleFileTab.NpcHavok.cs:61
///         and BethesdaSceneViewerControl.ModelFamilyAnimation.cs:58. The Dialogue
///         footer's collapsed topic lists (DialogueFooterListView.cs, DIALOGUE-FOOTER-LAZY) are built in code too:
///         their rows are named by DialogueFooterChoice's ToString, tested in DialogueFooterListTests.
///     </para>
/// </summary>
public sealed class RowAccessibleNameRatchetTests
{
    private static readonly XNamespace XamlNs = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static readonly HashSet<string> ListControls = new(StringComparer.Ordinal)
    {
        "TreeView",
        "ListView",
        "GridView",
        "ItemsRepeater",
        "ItemsView",
        "ListBox",
        "FlipView"
    };

    private static readonly HashSet<string> ContentControls = new(StringComparer.Ordinal)
    {
        "HyperlinkButton",
        "CheckBox",
        "Button",
        "ToggleButton",
        "ContentControl"
    };

    private static readonly Lazy<(string RelativePath, XDocument Document)[]> Documents = new(LoadAppXaml);

    /// <summary>
    ///     Every list and tree of the App XAML, keyed by file and x:Name. Source is an App file's bare name, a
    ///     repository path under src/, or empty for a template's own text; Pin is the ToString expression (ToString
    ///     helper), the source text (own ToString, string items) or the template root's Content (template text).
    ///     Template says where the item template is: in XAML, built in code, or none (string items).
    /// </summary>
    private static readonly NamedRow[] Rows =
    [
        new("Controls/CellListControl.xaml", "CellListView", "CellListItem", RowNameMeans.ToStringHelper,
            "WorldMapControl.xaml.cs", "RowAccessibleName.Columns(GridLabel, DisplayName, ProperName, ObjectCount)",
            RowTemplate.Xaml),
        new("Controls/QuestSummaryView.xaml", "QuestSummaryList", "QuestViewRow", RowNameMeans.ToStringHelper,
            "src/BethesdaMultitool/Core/Formats/Esm/Presentation/QuestSummary.cs",
            "RowAccessibleName.Columns(NameLead, CountText, Text, WhenText, WhatItDoesText, FlagText)",
            RowTemplate.Xaml),
        new("Controls/WorldspaceListControl.xaml", "WorldspaceListView", "WorldspaceListItem",
            RowNameMeans.ToStringHelper, "WorldspaceListControl.xaml.cs",
            "RowAccessibleName.Columns(EditorId, DisplayName, CellCountLabel)", RowTemplate.Xaml),
        new("Dialogs/KeyboardShortcutsDialog.xaml", "ShortcutsList", "KeyboardShortcut", RowNameMeans.ToStringHelper,
            "src/BethesdaMultitool/Core/Ui/KeyboardShortcutRegistry.cs", "RowAccessibleName.Columns(Keys, Action)",
            RowTemplate.Xaml),
        // The extraction's rows change in place (Waiting, Working, then the outcome), so the template's root binds
        // ExtractionRow.AccessibleName one way; what that name joins is pinned in
        // AssetExtractionProgressSourceContractTests.
        new("Tabs/AssetBrowser/AssetBrowserTab.xaml", "ExtractionProgressTable", "ExtractionRow",
            RowNameMeans.TemplateText, "", "{x:Bind AccessibleName, Mode=OneWay}", RowTemplate.Xaml),
        new("Tabs/AssetBrowser/AssetBrowserTab.xaml", "AssetTreeView", "AssetNode", RowNameMeans.TemplateText,
            "", "{Binding Content.Name}", RowTemplate.Xaml),
        new("Tabs/AssetBrowser/AssetBrowserTab.xaml", "ShadowkeySlots", "ShadowkeyModelPackEntry",
            RowNameMeans.ToStringHelper, "src/BethesdaMultitool/Core/Formats/Travels/Shadowkey/ShadowkeyModelPack.cs",
            "RowAccessibleName.Columns(Index.ToString(CultureInfo.InvariantCulture), FileName)", RowTemplate.Xaml),
        // F12-TEXT: a Fallout .MSG message file's table (number, speech file, text), tested for real in
        // FalloutMessageLineTests.TheRowIsNamedByWhatItShows.
        new("Tabs/AssetBrowser/AssetBrowserTab.xaml", "FalloutMessagesList", "FalloutMessageLine",
            RowNameMeans.ToStringHelper, "src/BethesdaMultitool/Core/Formats/Classic/FalloutMessageLine.cs",
            "RowAccessibleName.Columns(Number, Speech, Text)", RowTemplate.Xaml),
        new("Tabs/BatchModeTab.xaml", "DumpFilesListView", "DumpFileEntry", RowNameMeans.ToStringHelper,
            "DumpFileEntry.cs", "RowAccessibleName.Columns(FileName, SizeFormatted, Status)", RowTemplate.Xaml),
        new("Tabs/BsaExtractorTab.xaml", "FilesListView", "BsaFileEntry", RowNameMeans.ToStringHelper,
            "BsaFileEntry.cs",
            "RowAccessibleName.Columns(FileName, FolderPath, SizeDisplay, CompressedDisplay, StatusDisplay)",
            RowTemplate.Xaml),
        new("Tabs/DdxConverterTab.xaml", "DdxFilesListView", "DdxFileEntry", RowNameMeans.ToStringHelper,
            "DdxFileEntry.cs", "RowAccessibleName.Columns(RelativePath, FileSizeDisplay, FormatDescription, Status)",
            RowTemplate.Xaml),
        new("Tabs/DiagnosticsTab.xaml", "ResourceListView", "ResourceStatRow", RowNameMeans.ToStringHelper,
            "ResourceStatRow.cs",
            "RowAccessibleName.Columns(Name, BytesDisplay, EntriesDisplay, HitRateDisplay, EvictionsDisplay, " +
            "QueueDisplay, ProcessedDisplay)",
            RowTemplate.Xaml),
        new("Tabs/DmpToEsmConverterTab.xaml", "SecondariesListView", "SecondaryFolderEntry",
            RowNameMeans.ToStringHelper, "SecondaryFolderEntry.cs", "RowAccessibleName.Columns(Path)",
            RowTemplate.Xaml),
        new("Tabs/DmpToEsmConverterTab.xaml", "DialogueCsvListView", "DialogueCsvEntry", RowNameMeans.ToStringHelper,
            "DialogueCsvEntry.cs", "RowAccessibleName.Columns(Path)", RowTemplate.Xaml),
        new("Tabs/DmpToEsmConverterTab.xaml", "EventsListView", "ConversionEventEntry", RowNameMeans.ToStringHelper,
            "ConversionEventEntry.cs",
            "RowAccessibleName.Columns(TimeDisplay, SeverityLabel, Phase, FormTypeDisplay, FormIdDisplay, Message)",
            RowTemplate.Xaml),
        new("Tabs/NifConverterTab.xaml", "NifFilesListView", "NifFileEntry", RowNameMeans.ToStringHelper,
            "NifFileEntry.cs", "RowAccessibleName.Columns(RelativePath, FileSizeDisplay, FormatDescription, Status)",
            RowTemplate.Xaml),
        new("Tabs/NifConverterTab.xaml", "NifViewerTreeView", "NifTreeViewItem", RowNameMeans.TemplateText,
            "", "{x:Bind DisplayName}", RowTemplate.Xaml),
        new("Tabs/NifConverterTab.xaml", "NifViewerAnimationList", "NifViewerAnimationCatalogItem",
            RowNameMeans.ToStringHelper, "NifConverterViewModel.cs",
            "RowAccessibleName.Columns(RelativePath, SizeDisplay, SourceDisplay)", RowTemplate.Xaml),
        new("Tabs/RepackerTab.xaml", "CategoriesListView", "RepackCategory", RowNameMeans.ToStringHelper,
            "RepackCategory.cs", "RowAccessibleName.Columns(Name, FileCountDisplay, Description, StatusDisplay)",
            RowTemplate.Xaml),
        new("Tabs/SingleFile/SingleFileTab.xaml", "ResultsListView", "CarvedFileEntry", RowNameMeans.ToStringHelper,
            "CarvedFileEntry.cs",
            "RowAccessibleName.Columns(OffsetHex, LengthFormatted, DisplayType, FileNameDisplay, StatusDescription)",
            RowTemplate.Xaml),
        new("Tabs/SingleFile/SingleFileTab.xaml", "EsmTreeView", "EsmBrowserNode", RowNameMeans.ToStringHelper,
            "src/BethesdaMultitool/Core/EsmView/EsmBrowserNode.cs",
            "RowAccessibleName.Columns(DisplayName, Detail ?? SpokenDetail, CountWords ?? CountText)",
            RowTemplate.Xaml),
        new("Tabs/SingleFile/SingleFileTab.xaml", "DialoguePickerTree", "EsmBrowserNode", RowNameMeans.ToStringHelper,
            "src/BethesdaMultitool/Core/EsmView/EsmBrowserNode.cs",
            "RowAccessibleName.Columns(DisplayName, Detail ?? SpokenDetail, CountWords ?? CountText)",
            RowTemplate.Xaml),
        // QUEST-DIALOGUE-UI P3-1: the response list's rows are filled in code per realized container (their template
        // binds no text); each row's name is its ResponseRow's ToString (M6, P3-MINIMAL).
        new("Tabs/SingleFile/SingleFileTab.xaml", "DialogueConversationList", "ResponseRow",
            RowNameMeans.ToStringHelper, "src/BethesdaMultitool/Core/EsmView/Dialogue/ResponseRowPlan.cs",
            "RowAccessibleName.Columns(NumberText, Speaker, LineText, ShortText)", RowTemplate.Xaml),
        // CHOICES-STEPPER: the Choices region's rows are filled in code per realized container (DialogueChoicesView;
        // their template binds no text); each row's name is its DialogueChoice's ToString, tested for real in
        // DialogueChoicesTests.A_choice_reads_as_its_row.
        new("Tabs/SingleFile/SingleFileTab.xaml", "DialogueChoicesList", "DialogueChoice",
            RowNameMeans.ToStringHelper, "src/BethesdaMultitool/Core/EsmView/Dialogue/DialogueChoices.cs",
            "RowAccessibleName.Columns(Outcome, Speech, Text, Words)", RowTemplate.Xaml),
        // Rows of their own since November 23: equal names (Fallout's two "Townsman") were indistinguishable strings.
        // Since the actor view contract (2026-11-30) the rows bind DisplayName, which NpcListItem binds too.
        new("Controls/Actors/ActorListPanel.xaml", "RowList", "ClassicActorRow", RowNameMeans.ToStringHelper,
            "ClassicActorRow.cs", "RowAccessibleName.Columns(DisplayName)", RowTemplate.Xaml),
        new("Controls/Actors/ClassicActorView.xaml", "StatisticsList", "ActorStatisticRow",
            RowNameMeans.ToStringHelper, "ActorStatisticRow.cs", "RowAccessibleName.Columns(Key, Value)",
            RowTemplate.Xaml),
        // The actor roster now uses Shared's gallery templates. NpcActorTabsSourceContractTests pins its row adapter.
        new("Tabs/SingleFile/SingleFileTab.xaml", "ActorStatisticsList", "ActorStatisticRow",
            RowNameMeans.ToStringHelper, "ActorStatisticRow.cs", "RowAccessibleName.Columns(Key, Value)",
            RowTemplate.Xaml),
        new("Tabs/SingleFile/SingleFileTab.xaml", "ActorInventoryList", "ActorInventoryRow",
            RowNameMeans.ToStringHelper, "ActorInventoryRow.cs", "RowAccessibleName.Columns(Title, Count, Plugin)",
            RowTemplate.Xaml),
        new("Tabs/SingleFile/SingleFileTab.xaml", "ReportListView", "ReportEntry", RowNameMeans.ToStringHelper,
            "ReportEntry.cs", "RowAccessibleName.Columns(FileName, ReportType, SizeFormatted)", RowTemplate.Xaml),
        new("Tabs/SingleFile/SingleFileTab.xaml", "CoverageGapListView", "CoverageGapEntry",
            RowNameMeans.ToStringHelper, "CoverageGapEntry.cs",
            "RowAccessibleName.Columns(Index.ToString(CultureInfo.InvariantCulture), FileOffset, Size, " +
            "Classification, Recoverable, Evidence, Context)",
            RowTemplate.Xaml)
    ];

    private enum RowNameMeans
    {
        /// <summary>The row type's ToString calls RowAccessibleName with the texts its template shows.</summary>
        ToStringHelper,

        /// <summary>The row type already had a ToString returning the text the row shows.</summary>
        OwnToString,

        /// <summary>The template root is a text-bearing control whose Content is the row's text.</summary>
        TemplateText,

        /// <summary>The items are the strings the row shows, added in code.</summary>
        StringItems
    }

    private enum RowTemplate
    {
        /// <summary>The item template is in App XAML and must be found.</summary>
        Xaml,

        /// <summary>No template: the items are strings.</summary>
        None
    }

    private static string AppDirectory => SourceContract.AppRoot;

    public static TheoryData<string> RowKeys => [.. Rows.Select(row => row.Key)];

    [Fact]
    public void LoadOrderRemoveButtonNamesItsCurrentPlugin()
    {
        var source = SourceContract.ReadAppSource("LoadOrderDialogService.cs");
        Assert.Contains("args.InRecycleQueue || args.Phase != 0", source, StringComparison.Ordinal);
        Assert.Contains("args.Item is not LoadOrderEntry entry", source, StringComparison.Ordinal);
        Assert.Contains("Strings.GetFormat(\"LoadOrder_RemoveFile\", entry.DisplayName)", source,
            StringComparison.Ordinal);
        Assert.Contains("AutomationProperties.SetName(removeBtn, caption)", source, StringComparison.Ordinal);
        Assert.Contains("ToolTipService.SetToolTip(removeBtn, caption)", source, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A new list or tree with no entry, an entry whose control is gone, or a template whose x:DataType is not the
    ///     listed row type fails here, naming the file and control.
    /// </summary>
    [Fact]
    public void EveryListAndTreeInAppXaml_HasAListedRowType()
    {
        var listed = Rows.Select(row => row.Key).ToHashSet(StringComparer.Ordinal);
        var found = new HashSet<string>(StringComparer.Ordinal);
        var problems = new List<string>();
        foreach (var (relativePath, document) in Documents.Value)
        {
            foreach (var control in document.Descendants().Where(e => ListControls.Contains(e.Name.LocalName)))
            {
                var name = (string?)control.Attribute(XamlNs + "Name");
                if (name is null)
                {
                    problems.Add(relativePath + ": a " + control.Name.LocalName + " without x:Name");
                    continue;
                }

                var key = relativePath + ":" + name;
                found.Add(key);
                if (!listed.Contains(key))
                {
                    problems.Add(key + ": not listed; give its row type a name and add it to Rows");
                    continue;
                }

                var dataType = (string?)FindItemTemplate(control, document).Template?.Attribute(XamlNs + "DataType");
                var rowType = Rows.First(row => string.Equals(row.Key, key, StringComparison.Ordinal)).RowType;
                if (dataType is not null && !string.Equals(LocalTypeName(dataType), rowType, StringComparison.Ordinal))
                {
                    problems.Add(key + ": the template's x:DataType is " + dataType + ", the table says " + rowType);
                }
            }
        }

        problems.AddRange(listed.Except(found, StringComparer.Ordinal).Select(key => key + ": listed but not found"));
        Assert.Empty(problems.Order(StringComparer.Ordinal));
    }

    /// <summary>
    ///     Each listed means is in source. A row type without the ToString (the record browser at c2e917c98), a
    ///     ToString that leaves out a text the template shows or lists the texts in another order, a bare binding, a
    ///     template that cannot be found or comes from a selector, or a template root that lost its text fails here.
    /// </summary>
    [Theory]
    [MemberData(nameof(RowKeys))]
    public void EachRowType_IsNamedByItsListedMeans(string key)
    {
        var row = Rows.First(entry => string.Equals(entry.Key, key, StringComparison.Ordinal));
        var document = Documents.Value.Single(entry => string.Equals(entry.RelativePath, row.Xaml,
            StringComparison.Ordinal)).Document;
        var control = document.Descendants().Single(e =>
            ListControls.Contains(e.Name.LocalName) &&
            string.Equals((string?)e.Attribute(XamlNs + "Name"), row.Control, StringComparison.Ordinal));
        var (template, failure) = FindItemTemplate(control, document);
        Assert.True(failure is null, key + ": " + failure);
        var hasXamlTemplate = template is not null;
        Assert.True(hasXamlTemplate == (row.Template == RowTemplate.Xaml),
            key + ": the table says the template is " + row.Template + "; the XAML has " +
            (hasXamlTemplate ? "one" : "none"));

        if (row.Means == RowNameMeans.TemplateText)
        {
            Assert.NotNull(template);
            var root = template.Elements().First();
            Assert.Equal(row.Pin, (string?)root.Attribute("AutomationProperties.Name") ?? (string?)root.Attribute("Content"));
        }
        else
        {
            var expected = row.Means == RowNameMeans.ToStringHelper
                ? "public override string ToString() => " + row.Pin + ";"
                : row.Pin;
            SourceContract.AssertContainsIgnoringWhitespace(expected, ReadSource(row.Source));
            if (template is not null)
            {
                AssertBoundTextsInOrder(key, row.Pin, BoundTexts(template));
            }
        }
    }

    private static void AssertBoundTextsInOrder(string key, string pin, IEnumerable<string> paths)
    {
        var offset = 0;
        foreach (var path in paths)
        {
            Assert.True(path.Length > 0,
                key + ": a bare binding shows the item's ToString, so the package would change the row's visible text");
            var pattern = @"\b" + Regex.Escape(path) + @"\b";
            Assert.True(Regex.IsMatch(pin, pattern), key + ": the row shows " + path + ", which its name leaves out");
            var match = Regex.Match(pin[offset..], pattern);
            Assert.True(match.Success, key + ": the name lists " + path + " out of the row's display order");
            offset += match.Index + match.Length;
        }
    }

    private static (string RelativePath, XDocument Document)[] LoadAppXaml()
    {
        return
        [
            .. Directory.EnumerateFiles(AppDirectory, "*.xaml", SearchOption.AllDirectories)
                .Order(StringComparer.Ordinal)
                .Select(file => (Path.GetRelativePath(AppDirectory, file).Replace('\\', '/'), XDocument.Load(file)))
        ];
    }

    /// <summary>
    ///     The control's item template: a nested property element, or a StaticResource or ThemeResource key resolved
    ///     in the same file first, then in every App XAML file. A template it cannot find, a key defined in more than
    ///     one other file, a markup it cannot read or an ItemTemplateSelector is a failure, never a skip.
    /// </summary>
    private static (XElement? Template, string? Failure) FindItemTemplate(XElement control, XDocument document)
    {
        var selector = control.Name.LocalName + ".ItemTemplateSelector";
        if (control.Attribute("ItemTemplateSelector") is not null ||
            control.Elements().Any(e => e.Name.LocalName == selector))
        {
            return (null, "an ItemTemplateSelector picks the template at run time; list each template's row instead");
        }

        var reference = (string?)control.Attribute("ItemTemplate");
        if (reference is not null)
        {
            var match = Regex.Match(reference,
                @"^\{\s*(?:StaticResource|ThemeResource)\s+(?:ResourceKey=)?([^\s}]+)\s*\}$");
            if (!match.Success)
            {
                return (null, "ItemTemplate=\"" + reference + "\" is not a StaticResource or ThemeResource reference");
            }

            var resourceKey = match.Groups[1].Value;
            var local = TemplatesWithKey(document, resourceKey).ToArray();
            if (local.Length > 0)
            {
                return (local[0], null);
            }

            var elsewhere = Documents.Value
                .SelectMany(entry => TemplatesWithKey(entry.Document, resourceKey))
                .ToArray();
            return elsewhere.Length == 1
                ? (elsewhere[0], null)
                : (null, "the template " + resourceKey + " is defined in " +
                         elsewhere.Length.ToString(CultureInfo.InvariantCulture) + " App XAML files");
        }

        var property = control.Elements()
            .FirstOrDefault(e => e.Name.LocalName == control.Name.LocalName + ".ItemTemplate");
        if (property is null)
        {
            return (null, null);
        }

        var template = property.Elements().FirstOrDefault(e => e.Name.LocalName == "DataTemplate");
        return template is null ? (null, "the ItemTemplate property element holds no DataTemplate") : (template, null);
    }

    private static IEnumerable<XElement> TemplatesWithKey(XDocument document, string resourceKey)
    {
        return document.Descendants().Where(e =>
            e.Name.LocalName == "DataTemplate" &&
            string.Equals((string?)e.Attribute(XamlNs + "Key"), resourceKey, StringComparison.Ordinal));
    }

    /// <summary>
    ///     The binding paths of the texts the row's own template shows (a nested item template's are its own rows'),
    ///     in display order: by the Grid.Column of the nearest element that sets one, then in document order. A
    ///     node-mode TreeView's "Content." prefix is dropped; a bare binding yields an empty path.
    /// </summary>
    private static IEnumerable<string> BoundTexts(XElement template)
    {
        return template.Descendants()
            .Where(e => ReferenceEquals(e.Ancestors().First(a => a.Name.LocalName == "DataTemplate"), template))
            .Select((element, index) => (Markup: TextMarkup(element), Column: DisplayColumn(element, template),
                Index: index))
            .Where(entry => entry.Markup is not null)
            .OrderBy(entry => entry.Column)
            .ThenBy(entry => entry.Index)
            .Select(entry => BindingPath(entry.Markup!));
    }

    /// <summary>The binding markup of an element's displayed text, as attribute or property element, or null.</summary>
    private static string? TextMarkup(XElement element)
    {
        var localName = element.Name.LocalName;
        string property;
        if (localName is "TextBlock" or "Run")
        {
            property = "Text";
        }
        else if (ContentControls.Contains(localName))
        {
            property = "Content";
        }
        else
        {
            return null;
        }

        var attribute = (string?)element.Attribute(property);
        if (attribute is not null)
        {
            return attribute.StartsWith('{') ? attribute : null;
        }

        var propertyElement = element.Elements().FirstOrDefault(e => e.Name.LocalName == localName + "." + property);
        if (propertyElement is null)
        {
            return null;
        }

        var binding = propertyElement.Elements().FirstOrDefault(e => e.Name.LocalName == "Binding");
        if (binding is not null)
        {
            return "{Binding " + ((string?)binding.Attribute("Path") ?? "") + "}";
        }

        var text = propertyElement.Value.Trim();
        return text.StartsWith('{') ? text : null;
    }

    private static int DisplayColumn(XElement element, XElement template)
    {
        foreach (var candidate in element.AncestorsAndSelf())
        {
            if (ReferenceEquals(candidate, template))
            {
                break;
            }

            var column = (string?)candidate.Attribute("Grid.Column");
            if (column is not null && int.TryParse(column, CultureInfo.InvariantCulture, out var value))
            {
                return value;
            }
        }

        return 0;
    }

    private static string BindingPath(string markup)
    {
        var body = markup.Trim('{', '}').Trim();
        var space = body.IndexOf(' ', StringComparison.Ordinal);
        var path = space < 0 ? "" : body[(space + 1)..].Split(',')[0].Trim();
        if (path.StartsWith("Path=", StringComparison.Ordinal))
        {
            path = path["Path=".Length..];
        }

        return path.StartsWith("Content.", StringComparison.Ordinal) ? path["Content.".Length..] : path;
    }

    private static string LocalTypeName(string dataType)
    {
        return dataType[(dataType.IndexOf(':', StringComparison.Ordinal) + 1)..];
    }

    private static string ReadSource(string source)
    {
        return source.StartsWith("src/", StringComparison.Ordinal)
            ? SourceContract.ReadSource(source.Split('/'))
            : SourceContract.ReadAppSource(source);
    }

    private sealed record NamedRow(
        string Xaml,
        string Control,
        string RowType,
        RowNameMeans Means,
        string Source,
        string Pin,
        RowTemplate Template)
    {
        public string Key => Xaml + ":" + Control;
    }
}
