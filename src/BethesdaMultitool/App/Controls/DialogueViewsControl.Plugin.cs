using System.Globalization;
using BethesdaMultitool.Core.Formats.Dialogue.CreationKit;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Diagrams;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.WinUI.Diagrams;
using Slfx77.Multitool.WinUI.Localization;
using Slfx77.Multitool.WinUI.Workspaces;
using Path = System.IO.Path;

namespace BethesdaMultitool;

internal sealed record PluginDialogueViewSource(PluginDialogueViewCatalog Catalog, Func<uint, uint?> ResolveXmlFormId);

public sealed partial class DialogueViewsControl
{
    private sealed record PluginEntry(string Id, DialoguePluginView? View, uint? Quest,
        IReadOnlyList<DialoguePluginReference> Branches, IReadOnlyList<DialoguePluginReference> Topics);

    private const string XmlMode = "xml";
    private const string PluginMode = "plugin";
    private const string AllViews = "all";
    private const string EmptyBranches = "empty";
    private const string OtherQuest = "cross";
    private const string OutsideViews = "outside";
    private const string SameQuest = "quest";

    private readonly Button _matchingPlugin = new() { Visibility = Visibility.Collapsed };
    private readonly Button _matchingXml = new() { Visibility = Visibility.Collapsed };
    private readonly Button _openView = new() { Visibility = Visibility.Collapsed };
    private readonly StackPanel _pluginDetails = new() { Spacing = 8 };
    private readonly Dictionary<string, PluginEntry> _pluginEntries = [];
    private readonly Dictionary<string, uint> _nodeRecords = [];
    private ModePages? _modes;
    private LocalizationController? _pluginLocalization;
    private DocumentWorkspace? _pluginWorkspace;
    private DiagramView? _pluginDiagram;
    private ZoomBar? _pluginZoom;
    private Func<CancellationToken, Task<PluginDialogueViewSource?>>? _loadPlugin;
    private PluginDialogueViewSource? _pluginSource;
    private PluginEntry? _pluginEntry;
    private uint? _pluginQuest;
    private uint? _pendingXml;
    private int _pluginRevision;
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2213",
        Justification = "EnsurePluginAsync owns its cancellation source until the load drains.")]
    private CancellationTokenSource? _pluginLoading;

    internal event EventHandler<uint>? PluginReferenceRequested;
    internal bool IsXmlMode => _modes?.SelectedId != PluginMode;
    internal PluginDialogueViewSource? CurrentPluginSource => !IsXmlMode ? _pluginSource : null;

    private string PluginText(string key, params object?[] args) =>
        _pluginLocalization!.Language.Catalog.Format(key, args);

    private void InitializePluginModes(LocalizationController localization,
        Func<CancellationToken, Task<PluginDialogueViewSource?>> loadPlugin)
    {
        ArgumentNullException.ThrowIfNull(loadPlugin);
        _pluginLocalization = localization;
        _loadPlugin = loadPlugin;
        var diagram = new DiagramView(localization, "DialogueViews.Plugin");
        var zoomBar = new ZoomBar(localization, "DialogueViews.Plugin") { Zoom = double.NaN };
        _pluginDiagram = diagram;
        _pluginZoom = zoomBar;
        zoomBar.Requested += (_, zoom) => diagram.Apply(zoom);
        diagram.ZoomChanged += (_, _) => zoomBar.Zoom = diagram.Diagram is null ? double.NaN : diagram.Zoom;
        diagram.SelectionChanged += (_, _) => ShowPluginDetails();
        var focus = new Button();
        BindPluginButton(focus, "DialogueViews_Focus", "DialogueViews.Plugin.Focus", (_, _) => diagram.FocusSelected());
        BindPluginButton(_matchingPlugin, "DialogueViews_MatchingPlugin", "DialogueViews.MatchingPlugin", MatchingPlugin_Click);
        BindPluginButton(_matchingXml, "DialogueViews_MatchingXml", "DialogueViews.MatchingXml", MatchingXml_Click);
        BindPluginButton(_openView, "DialogueViews_OpenView", "DialogueViews.OpenView", (_, _) =>
        {
            if (_pluginEntry?.View is { } view) PluginReferenceRequested?.Invoke(this, view.Record.FormId);
        });
        var workspace = new DocumentWorkspace(localization, new DocumentWorkspaceParts
        {
            ListTitleKey = "DialogueViews_PluginViews",
            DetailsTitleKey = "DialogueViews_Selection",
            Kinds =
            [
                Kind(AllViews, "DialogueViews_AllPluginViews", entry => entry.View is not null),
                Kind(EmptyBranches, "DialogueViews_EmptyBranches", IncludesEmptyBranch),
                Kind(OtherQuest, "DialogueViews_OtherQuestBranches", IncludesOtherQuest),
                Kind(OutsideViews, "DialogueViews_OutsideViews", entry => entry.View is null),
                Kind(SameQuest, "DialogueViews_SameQuest", entry => _pluginQuest is not null && entry.Quest == _pluginQuest)
            ],
            Stage = diagram,
            StageFills = true,
            HeadCommands = [zoomBar, focus],
            Commands = [_openView],
            Details = _pluginDetails,
            DetailsFolded = true,
            Sizes = new WorkspaceColumnSizes(List: 245, Main: 520, Panel: 298, ListMaximum: 245)
        }, "DialogueViews.Plugin");
        _pluginWorkspace = workspace;
        workspace.List.SelectionChanged += PluginEntry_SelectionChanged;
        var modes = new ModePages(localization, "DialogueViews");
        _modes = modes;
        modes.Add(XmlMode, "DialogueViews_CreationKitXml", () => _workspace!, _open, _folder, _tables, _colors, _matchingPlugin);
        modes.Add(PluginMode, "DialogueViews_PluginRecords", () => workspace, _matchingXml);
        modes.SelectionChanged += Mode_SelectionChanged;
        localization.Language.Changed += PluginLanguage_Changed;
        Content = modes;
    }

    private static void BindPluginButton(Button button, string key, string id, RoutedEventHandler handler)
    {
        RuntimeLocalization.Set(button, ContentControl.ContentProperty, key);
        RuntimeLocalization.Set(button, AutomationProperties.NameProperty, key);
        AutomationProperties.SetAutomationId(button, id);
        button.Click += handler;
    }

    private WorkspaceEntryKind Kind(string id, string key, Func<PluginEntry, bool> includes) =>
        new(id, key, "DialogueViews_Find", id == OutsideViews ? "DialogueViews_QuestCount" : "DialogueViews_ViewCount")
        {
            Filter = entry => _pluginEntries.TryGetValue(entry.Id, out var item) && includes(item)
        };

    private bool IncludesEmptyBranch(PluginEntry entry) => entry.View is not null && _pluginSource is { Catalog: var catalog } &&
        entry.Branches.Any(reference => reference.FormId is { } id &&
            catalog.Branches.TryGetValue(id, out var branch) && catalog.HasNoLines(branch));

    private bool IncludesOtherQuest(PluginEntry entry) => entry.View is not null && entry.Quest is { } quest &&
        _pluginSource is { Catalog: var catalog } && entry.Branches.Any(reference => reference.FormId is { } id &&
            catalog.Branches.TryGetValue(id, out var branch) && branch.QuestFormId is { } other && other != quest);

    private void Mode_SelectionChanged(object? sender, EventArgs args)
    {
        if (!IsXmlMode) _ = EnsurePluginAsync();
        UpdateMatchingCommands();
    }

    private async Task EnsurePluginAsync()
    {
        if (_disposed || _pluginWorkspace is not { } workspace || _loadPlugin is not { } load) return;
        if (_pluginSource is not null)
        {
            ApplyPendingMatch();
            return;
        }
        if (_pluginLoading is not null) return;
        var revision = _pluginRevision;
        using var cancellation = new CancellationTokenSource();
        _pluginLoading = cancellation;
        workspace.Status = PluginText("DialogueViews_PluginLoading");
        try
        {
            var source = await load(cancellation.Token);
            if (_disposed || cancellation.IsCancellationRequested || revision != _pluginRevision) return;
            if (source is null)
            {
                workspace.Status = PluginText("DialogueViews_PluginNoSource");
                _pendingXml = null;
                return;
            }
            _pluginSource = source;
            PopulatePluginEntries();
            ApplyPendingMatch();
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            // Replaced sources leave their old diagram untouched.
        }
        catch (Exception error)
        {
            if (!_disposed && revision == _pluginRevision)
                workspace.Status = PluginText("DialogueViews_PluginFailed", error.Message);
        }
        finally
        {
            if (ReferenceEquals(_pluginLoading, cancellation)) _pluginLoading = null;
            if (!_disposed) UpdateMatchingCommands();
        }
    }

    private void PluginLanguage_Changed(object? sender, EventArgs args)
    {
        if (_pluginSource is not null) PopulatePluginEntries();
    }

    private void PopulatePluginEntries()
    {
        if (_pluginSource is not { } source || _pluginWorkspace is null) return;
        var previous = _pluginEntry?.Id;
        var search = _pluginWorkspace.List.SearchText;
        _pluginEntries.Clear();
        var rows = new List<WorkspaceEntry>();
        foreach (var view in source.Catalog.Views)
        {
            var id = view.Record.FormId.ToString("X8", CultureInfo.InvariantCulture);
            _pluginEntries.Add(id, new(id, view, view.QuestFormId, view.BranchLinks, view.TopicLinks));
            rows.Add(EntryRow(_pluginEntries[id]));
        }
        foreach (var group in source.Catalog.OutsideBranches.GroupBy(branch => branch.QuestFormId))
        {
            var id = "outside/" + (group.Key?.ToString("X8", CultureInfo.InvariantCulture) ?? "unknown");
            _pluginEntries.Add(id, new(id, null, group.Key, group.Select(branch =>
                new DialoguePluginReference(branch.Record.FileLocalFormId, branch.Record.FormId)).ToArray(), []));
            rows.Add(EntryRow(_pluginEntries[id]));
        }
        _pluginWorkspace.List.SetEntries(rows);
        var chosen = rows.FirstOrDefault(row => row.Id == previous) ?? rows.FirstOrDefault();
        if (chosen is not null)
        {
            OpenPluginEntry(chosen);
            _pluginWorkspace.List.SearchText = search;
        }
        else
        {
            _pluginEntry = null;
            _pluginDiagram?.Clear();
            _pluginDetails.Children.Clear();
            _pluginWorkspace.ShowName(string.Empty);
            _pluginWorkspace.Status = PluginText("DialogueViews_PluginNoViews");
        }
    }

    private void PluginEntry_SelectionChanged(object? sender, EventArgs args)
    {
        if (_pluginWorkspace?.List.Selected is { } row) OpenPluginEntry(row);
    }

    private string QuestName(uint? id) => id is { } quest
        ? _pluginSource!.Catalog.Quests.GetValueOrDefault(quest)?.Name ?? $"{quest:X8}"
        : PluginText("DialogueViews_UnknownQuest");

    private string EntrySummary(PluginEntry entry) =>
        PluginText("DialogueViews_PluginSummary", entry.Branches.Count, entry.Topics.Count);

    private WorkspaceEntry EntryRow(PluginEntry entry) => entry.View is { } view
        ? new(entry.Id, view.Record.Name, $"{entry.Id} · {EntrySummary(entry)}", AllViews)
        : new(entry.Id, PluginText("DialogueViews_OutsideQuest", QuestName(entry.Quest)), EntrySummary(entry), OutsideViews);

    private void OpenPluginEntry(WorkspaceEntry row)
    {
        if (_pluginSource is not { } source || !_pluginEntries.TryGetValue(row.Id, out var entry) ||
            _pluginWorkspace is null || _pluginDiagram is null) return;
        _pluginEntry = entry;
        if (_pluginWorkspace.List.Kind?.Id != SameQuest) _pluginQuest = entry.Quest;
        _pluginWorkspace.List.Selected = row;
        _pluginWorkspace.List.Recount();
        _pluginWorkspace.ShowName(row.Title, entry.View?.Record.Plugin);
        _openView.Visibility = entry.View is null ? Visibility.Collapsed : Visibility.Visible;
        _pluginWorkspace.SetPage(0, 0);
        var status = EntrySummary(entry);
        if (entry.View?.Readable == false || !source.Catalog.BranchMembershipComplete)
            status += " · " + PluginText("DialogueViews_IncompleteFields");
        _pluginWorkspace.Status = status;
        _nodeRecords.Clear();
        if (entry.Quest is { } quest && source.Catalog.Quests.ContainsKey(quest))
            _nodeRecords.Add("quest", quest);
        var root = new DiagramNode("quest", QuestName(entry.Quest), 0, 0, 0, 0)
        {
            Text = entry.Quest is { } questId ? $"QUST · {questId:X8}" : PluginText("DialogueViews_UnknownQuest")
        };
        var children = new List<DiagramNode>();
        foreach (var reference in entry.Branches)
        {
            var key = $"branch/{children.Count}/{reference.DisplayId:X8}";
            if (reference.FormId is { } branchId)
            {
                if (source.Catalog.Branches.ContainsKey(branchId)) _nodeRecords.Add(key, branchId);
                children.Add(BranchNode(key, branchId, entry.Quest));
            }
            else children.Add(MissingNode(key, reference.StoredId, "DLBR"));
        }
        foreach (var reference in entry.Topics)
        {
            var key = $"topic/{children.Count}/{reference.DisplayId:X8}";
            if (reference.FormId is { } topicId)
            {
                if (source.Catalog.Topics.ContainsKey(topicId)) _nodeRecords.Add(key, topicId);
                children.Add(TopicNode(key, topicId));
            }
            else children.Add(MissingNode(key, reference.StoredId, "DIAL"));
        }
        _pluginDiagram.Show($"{_pluginRevision}/{entry.Id}", DiagramTree.Arrange(root, children));
        ShowPluginDetails();
        UpdateMatchingCommands();
    }

    private DiagramNode BranchNode(string key, uint id, uint? quest)
    {
        var catalog = _pluginSource!.Catalog;
        if (!catalog.Branches.TryGetValue(id, out var branch))
            return MissingNode(key, id, "DLBR");
        var empty = catalog.HasNoLines(branch);
        var text = $"DLBR · {id:X8}";
        if (empty) text += " · " + PluginText("DialogueViews_NoLines");
        if (quest is not null && branch.QuestFormId is { } other && other != quest)
            text += " · " + PluginText("DialogueViews_OtherQuestBranches");
        if (!branch.Readable) text += " · " + PluginText("DialogueViews_IncompleteFields");
        var lines = catalog.BranchTopics(branch).Select(topicId =>
        {
            var topic = catalog.Topics.GetValueOrDefault(topicId);
            var title = topic?.Record.Name ?? $"{topicId:X8}";
            if (branch.StartingTopicFormId == topicId) title = PluginText("DialogueViews_StartTopic", title);
            return new DiagramLine(title, topic is null ? PluginText("DialogueViews_MissingRecord")
                : PluginText("DialogueViews_InfoCount", topic.InfoCount));
        }).ToArray();
        return new(key, branch.Record.Name, 0, 0, 0, 0) { Text = text, IsEmpty = empty, Lines = lines };
    }

    private DiagramNode TopicNode(string key, uint id)
    {
        var catalog = _pluginSource!.Catalog;
        if (!catalog.Topics.TryGetValue(id, out var topic)) return MissingNode(key, id, "DIAL");
        return new(key, topic.Record.Name, 0, 0, 0, 0)
        {
            Text = $"DIAL · {id:X8} · {PluginText("DialogueViews_InfoCount", topic.InfoCount)}",
            IsEmpty = topic.InfoCount == 0
        };
    }

    private DiagramNode MissingNode(string key, uint id, string signature) =>
        new(key, $"{id:X8}", 0, 0, 0, 0) { Text = $"{signature} · {PluginText("DialogueViews_MissingRecord")}" };

    private DialoguePluginRecord? FindPluginRecord(uint id)
    {
        var catalog = _pluginSource?.Catalog;
        return catalog?.Branches.GetValueOrDefault(id)?.Record ?? catalog?.Topics.GetValueOrDefault(id)?.Record ??
               catalog?.Quests.GetValueOrDefault(id) ?? catalog?.Views.FirstOrDefault(view => view.Record.FormId == id)?.Record;
    }

    private void ShowPluginDetails()
    {
        _pluginDetails.Children.Clear();
        if (_pluginDiagram?.Selected is not { } selected || _pluginSource is not { } source) return;
        if (!_nodeRecords.TryGetValue(selected.Id, out var id) || FindPluginRecord(id) is not { } record)
        {
            AddPluginText(selected.Title);
            if (!string.IsNullOrWhiteSpace(selected.Text)) AddPluginText(selected.Text);
            return;
        }
        AddPluginText(record.Name);
        if (!string.IsNullOrWhiteSpace(record.EditorId) && record.EditorId != record.Name) AddPluginText(record.EditorId);
        AddPluginText($"{record.Signature} · {record.FormId:X8}");
        if (record.Plugin is not null) AddPluginText(PluginText("DialogueViews_PluginOrigin", record.Plugin));
        if (record.OverrideOrder.Count > 1)
            AddPluginText(PluginText("DialogueViews_OverrideOrder", string.Join(" → ", record.OverrideOrder)));
        AddPluginLink(record.FormId, PluginText("DialogueViews_OpenRecord"));
        if (source.Catalog.Branches.TryGetValue(id, out var branch))
        {
            if (branch.QuestFormId is { } quest) AddPluginLink(quest, QuestName(quest), "QUST");
            foreach (var topicId in source.Catalog.BranchTopics(branch))
                AddPluginLink(topicId, source.Catalog.Topics.GetValueOrDefault(topicId)?.Record.Name ?? $"{topicId:X8}", "DIAL");
        }
        else if (source.Catalog.Topics.TryGetValue(id, out var selectedTopic))
        {
            AddPluginText(PluginText("DialogueViews_InfoCount", selectedTopic.InfoCount));
        }
    }

    private void AddPluginText(string text) => _pluginDetails.Children.Add(new TextBlock
    {
        Text = text, TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true
    });

    private void AddPluginLink(uint id, string title, string? expectedSignature = null)
    {
        if (FindPluginRecord(id) is not { } record ||
            expectedSignature is not null && record.Signature != expectedSignature)
        {
            AddPluginText($"{title} · {PluginText("DialogueViews_MissingRecord")}");
            return;
        }
        var link = new HyperlinkButton { Content = title };
        AutomationProperties.SetAutomationId(link, $"DialogueViews.Plugin.Record.{id:X8}");
        var source = _pluginSource;
        link.Click += (_, _) =>
        {
            if (ReferenceEquals(source, CurrentPluginSource)) PluginReferenceRequested?.Invoke(this, id);
        };
        _pluginDetails.Children.Add(link);
    }

    private static bool XmlFormId(DialogueViewDocument document, out uint formId) =>
        uint.TryParse(Path.GetFileNameWithoutExtension(document.Source), NumberStyles.HexNumber,
            CultureInfo.InvariantCulture, out formId);

    private void MatchingPlugin_Click(object sender, RoutedEventArgs args)
    {
        if (CurrentDocument is not { } document || !XmlFormId(document, out var id)) return;
        _pendingXml = id;
        _modes?.Select(PluginMode);
        _ = EnsurePluginAsync();
    }

    private void ApplyPendingMatch()
    {
        if (_pendingXml is not { } authored || _pluginSource is not { } source) return;
        _pendingXml = null;
        if (source.ResolveXmlFormId(authored) is { } id &&
            _pluginEntries.TryGetValue(id.ToString("X8", CultureInfo.InvariantCulture), out var entry) &&
            entry.View is not null)
        {
            OpenPluginEntry(EntryRow(entry));
        }
        else ShowUnresolvedReference(authored);
    }

    private int MatchingXmlIndex()
    {
        if (_pluginEntry?.View is not { } view || _pluginSource is not { } source) return -1;
        var match = -1;
        for (var index = 0; index < _documents.Count; index++)
        {
            if (!XmlFormId(_documents[index], out var authored) || source.ResolveXmlFormId(authored) != view.Record.FormId) continue;
            if (match >= 0) return -1;
            match = index;
        }
        return match;
    }

    private void MatchingXml_Click(object sender, RoutedEventArgs args)
    {
        var index = MatchingXmlIndex();
        if (index < 0) return;
        _modes?.Select(XmlMode);
        OpenDocument(index);
    }

    private void UpdateMatchingCommands()
    {
        var hasMatch = CurrentDocument is { } document && XmlFormId(document, out var authored) &&
            (_pluginSource is null || (_pluginSource.ResolveXmlFormId(authored) is { } id &&
                _pluginSource.Catalog.Views.Any(view => view.Record.FormId == id)));
        _matchingPlugin.Visibility = hasMatch ? Visibility.Visible : Visibility.Collapsed;
        _matchingXml.Visibility = MatchingXmlIndex() >= 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private DialogueViewNavLocation? CapturePluginLocation() =>
        _pluginEntry is { } entry && _pluginDiagram is { } diagram
            ? new(_pluginRevision, -1, 0, 0, (float)diagram.Zoom, entry.Id, diagram.Selected?.Id)
            : null;

    private void RestorePluginLocation(DialogueViewNavLocation state)
    {
        if (state.PluginEntryId is not { } id || !_pluginEntries.TryGetValue(id, out var entry) ||
            _pluginDiagram is not { } diagram) return;
        _modes?.Select(PluginMode);
        if (_pluginEntry?.Id != id || diagram.Diagram is null) OpenPluginEntry(EntryRow(entry));
        if (state.PluginNodeId is { } node && diagram.Selected?.Id != node) diagram.ShowNode(node);
    }

    private void ResetPluginSource(bool selectXml = true)
    {
        _pluginRevision++;
        _pluginLoading?.Cancel();
        _pluginLoading = null;
        _pluginSource = null;
        _pluginEntry = null;
        _pluginQuest = _pendingXml = null;
        _pluginEntries.Clear();
        _nodeRecords.Clear();
        _pluginWorkspace?.List.SetEntries([]);
        _pluginWorkspace?.ShowName(string.Empty);
        _pluginDiagram?.Clear();
        _pluginDetails.Children.Clear();
        if (_pluginZoom is not null) _pluginZoom.Zoom = double.NaN;
        _openView.Visibility = Visibility.Collapsed;
        _pluginWorkspace?.SetPage(0, 0);
        if (selectXml) _modes?.Select(XmlMode);
        UpdateMatchingCommands();
    }

    private void DisposePluginModes()
    {
        if (_pluginLocalization is not null) _pluginLocalization.Language.Changed -= PluginLanguage_Changed;
        if (_modes is not null) _modes.SelectionChanged -= Mode_SelectionChanged;
        ResetPluginSource(selectXml: false);
        if (_pluginWorkspace is { } workspace)
        {
            workspace.List.SelectionChanged -= PluginEntry_SelectionChanged;
            workspace.Dispose();
            _pluginWorkspace = null;
        }
        _loadPlugin = null;
        PluginReferenceRequested = null;
    }
}
