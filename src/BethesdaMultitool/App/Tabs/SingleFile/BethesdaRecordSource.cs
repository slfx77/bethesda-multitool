using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Papyrus;
using BethesdaMultitool.Core.Ui;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Records;
using Slfx77.Multitool.Core.Tables;
using Slfx77.Multitool.WinUI.Workspaces;

namespace BethesdaMultitool;

/// <summary>What BMT's record source needs from the tab that hosts the Records page. Use on the UI thread unless a member says otherwise.</summary>
internal interface IRecordsPageHost
{
    /// <summary>The display language's catalog (BMT's resources).</summary>
    IStringCatalog Words { get; }

    /// <summary>Whether a FormID can be opened (a record of the tree, a dialogue record, a FormID map entry).</summary>
    bool IsFormIdNavigable(uint formId);

    /// <summary>The kind of file a field names, from its label and value, or null.</summary>
    AssetNodeKind? AssetKind(string label, string value);

    /// <summary>Whether the record's bytes can be shown in its file (Go to offset).</summary>
    bool CanViewOffset(EsmBrowserNode node);

    /// <summary>A record's kind line under its name ("{Kind} &#183; {Editor ID}"), or empty.</summary>
    string Caption(EsmBrowserNode node);

    /// <summary>The record's commands beside its name (Open in Actors, View in World, View Worldspace, View in Layouts).</summary>
    UIElement[] Commands(EsmBrowserNode node);

    /// <summary>The tab's own pages beside Details, Links and Columns (the quest page, the song and voice player).</summary>
    IReadOnlyList<WorkspacePage> Pages { get; }

    /// <summary>Whether a record offers one of <see cref="Pages" />.</summary>
    bool ShowsPage(EsmBrowserNode node, string page);

    /// <summary>A classic save slot's rows, read from its file; null when it cannot be read. Runs on a worker.</summary>
    List<EsmPropertyEntry>? ReadSave(ClassicSaveSlotRecord slot);

    /// <summary>Opens a link of a record's fields.</summary>
    Task OpenLinkAsync(object target);

    /// <summary>A file field's picture or player under its row, or null.</summary>
    FrameworkElement? Picture(RecordAssetLink link);
}

/// <summary>
///     The Records tree as Shared's Records page reads it (RECORDS-DESIGN.md): a family per category, a type per record
///     type, each type's rows read on a worker when the page opens it, each record's sections built when it is first
///     shown. All types finds by name, editor ID and FormID across every type, 200 at most, as the tree's search did.
/// </summary>
internal sealed class BethesdaRecordSource(RecordsPageCatalog catalog, IRecordsPageHost host,
    BethesdaGame game, FormIdResolver? resolver, Func<uint, int?> placementCount) : IWorkspaceRecordSource
{
    private const string EditorColumn = "editor";
    private const string FormIdColumn = "formid";
    private const string FormIdField = "Form ID";
    private readonly Dictionary<RecordsPageType, IReadOnlyList<WorkspaceRecord>> _records = [];
    private readonly Dictionary<string, WorkspaceRecord> _byId = new(StringComparer.Ordinal);
    private IReadOnlyList<RecordTypeFamily> _families = [];

    public IReadOnlyList<RecordTypeFamily> Families => _families;

    public string First => catalog.First?.Id ?? string.Empty;

    public IReadOnlyList<string> Orders =>
    [
        host.Words.GetString("Sort_ByName.Content"), host.Words.GetString("Sort_ByEditorId.Content"),
        host.Words.GetString("Sort_ByFormId.Content")
    ];

    public IReadOnlyList<TableColumn<WorkspaceRecord>> Keys =>
    [
        new(EditorColumn, host.Words.GetString("Sort_ByEditorId.Content"), TableColumnKind.Text, record => record.Editor)
        {
            Visible = false
        },
        new(FormIdColumn, host.Words.GetString("Sort_ByFormId.Content"), TableColumnKind.Text,
            record => record.Fields.GetValueOrDefault(FormIdField)) { Visible = false }
    ];

    public bool HasExportCsv => false;

    public IReadOnlyList<WorkspacePage> Pages => host.Pages;

    public bool FindsAll => true;

    /// <summary>
    ///     The record the page showed last: its head asks for the record's commands each time it shows one, so this
    ///     also knows the record the page opened on while it was made, before anyone listened to RecordShown.
    /// </summary>
    internal WorkspaceRecord? LastShown { get; private set; }

    /// <summary>The record node a page identity stands for, or null.</summary>
    internal EsmBrowserNode? Node(string id) => catalog.Node(id);

    /// <summary>The page identity of a record node under its type node, reading the type when needed; null when not listed.</summary>
    internal async Task<string?> IdentityAsync(EsmBrowserNode typeNode, EsmBrowserNode record)
    {
        var located = await Task.Run(() => catalog.Locate(typeNode, record));
        if (located is not { } found)
        {
            return null;
        }

        await ReadAsync(found.Type.Id);
        return found.Id;
    }

    /// <summary>The type identity of a tree type node, or null when it is not listed.</summary>
    internal string? TypeIdOf(EsmBrowserNode typeNode) => catalog.TypeOfNode(typeNode)?.Id;

    public async Task LoadAsync()
    {
        await Task.Run(catalog.Load);
        _families =
        [
            .. catalog.Families.Select(family => new RecordTypeFamily(family.Name,
                [.. family.Types.Select(type => new RecordTypeItem(type.Id, type.Name, type.Count, type.Hint))]))
        ];
    }

    public string? TypeOf(string id) => catalog.Type(id)?.Id ?? catalog.TypeOf(id)?.Id;

    public string OrderColumn(string type, int order) => order switch
    {
        1 => EditorColumn,
        2 => FormIdColumn,
        _ => "name"
    };

    public string SearchHint(string type) =>
        SharedStrings.Create(host.Words.Culture).Format("Records.FindIn", catalog.Type(type)?.Name ?? type);

    public (string Name, int Count) Describe(string type)
    {
        if (catalog.Type(type) is not { } found)
        {
            return (type, 0);
        }

        return (found.Name, found.Count ?? catalog.Read(found).Count);
    }

    public IReadOnlyList<string>? Compared(string type) => catalog.Type(type) is { } found
        ? RecordComparisonFields.Columns(game, catalog.Read(found).FirstOrDefault()?.Node.DataObject)
        : null;

    public async Task<IReadOnlyList<WorkspaceRecord>> ReadAsync(string type)
    {
        if (catalog.Type(type) is not { } found)
        {
            return [];
        }

        if (_records.TryGetValue(found, out var done))
        {
            return done;
        }

        var (rows, saves) = await Task.Run(() =>
        {
            var read = catalog.Read(found);
            // A classic save slot's fields come from its file: read here, never on the UI thread.
            var slots = new Dictionary<string, List<EsmPropertyEntry>?>(StringComparer.Ordinal);
            foreach (var row in read)
            {
                if (row.Node.DataObject is ClassicSaveSlotRecord slot)
                {
                    slots[row.Id] = host.ReadSave(slot);
                }
            }

            return (read, slots);
        });
        if (_records.TryGetValue(found, out done))
        {
            return done;
        }

        // Built on the UI thread: a record's caption reads the session's names; its sections wait for its first show.
        var records = rows.Select(row => Record(row, saves)).ToList();
        _records[found] = records;
        return records;
    }

    public async Task<IReadOnlyList<WorkspaceRecord>> FindAllAsync(string text, int limit, CancellationToken cancellationToken)
    {
        var types = catalog.Families.SelectMany(family => family.Types).ToList();
        var found = await Task.Run(() =>
        {
            var matches = new List<(RecordsPageRow Row, string Type)>();
            foreach (var type in types)
            {
                foreach (var row in catalog.Read(type))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var node = row.Node;
                    if (!BrowserSearchMatch.Matches(text, node.DisplayName, node.EditorId, node.FormIdHex, node.Identity,
                            node.IdentityNamesAnotherRecord))
                    {
                        continue;
                    }

                    matches.Add((row, type.Id));
                    if (matches.Count >= limit)
                    {
                        return matches;
                    }
                }
            }

            return matches;
        }, cancellationToken);

        // A match whose type was read already is that type's record, so the page shows the same one either way.
        var saves = new Dictionary<string, List<EsmPropertyEntry>?>(StringComparer.Ordinal);
        foreach (var (row, _) in found)
        {
            if (row.Node.DataObject is ClassicSaveSlotRecord slot)
            {
                saves[row.Id] = await Task.Run(() => host.ReadSave(slot), cancellationToken);
            }
        }

        return [.. found.Select(match => _byId.TryGetValue(match.Row.Id, out var known) ? known : Record(match.Row, saves))];
    }

    public bool ShowsPage(WorkspaceRecord record, string page) =>
        catalog.Node(record.Id) is { } node && host.ShowsPage(node, page);

    public void Attach(RecordTable<WorkspaceRecord> table, Action refilter)
    {
        ArgumentNullException.ThrowIfNull(table);
        table.Binding.ContextRequested += (_, request) =>
        {
            if (catalog.Node(request.Item.Id) is not { } node)
            {
                return;
            }

            if (node.DisplayName is { Length: > 0 } name)
            {
                request.Items.Add(CopyItem("Records.TableMenu.CopyName", "Tree_CopyName", name));
            }

            if (node.EditorId is { Length: > 0 } editorId)
            {
                request.Items.Add(CopyItem("Records.TableMenu.CopyEditorId", "Tree_CopyEditorId", editorId));
            }

            if (node.FormIdHex is { Length: > 0 } formId)
            {
                request.Items.Add(CopyItem("Records.TableMenu.CopyFormId", "Tree_CopyFormId", formId));
            }
        };
    }

    public UIElement[] Commands(WorkspaceRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        LastShown = record;
        return catalog.Node(record.Id) is { } node ? host.Commands(node) : [];
    }

    public Task OpenLinkAsync(object target) => host.OpenLinkAsync(target);

    public string? LinkGroup(object target)
    {
        var shared = SharedStrings.Create(host.Words.Culture);
        return target switch
        {
            RecordFormLink or RecordCellLink or RecordDialogueLink => shared.GetString("Records.Links.Records"),
            RecordAssetLink or PapyrusScriptLink => shared.GetString("Records.Links.Files"),
            RecordOffsetLink => host.Words.GetString("Records_Source"),
            _ => null
        };
    }

    public FrameworkElement? Picture(RecordField field) =>
        field?.LinkTarget is RecordAssetLink link ? host.Picture(link) : null;

    private WorkspaceRecord Record(RecordsPageRow row, IReadOnlyDictionary<string, List<EsmPropertyEntry>?> saves)
    {
        if (_byId.TryGetValue(row.Id, out var known))
        {
            return known;
        }

        var node = row.Node;
        var fields = RecordComparisonFields.Create(game, node.DataObject, resolver ?? FormIdResolver.Empty, placementCount);
        if (node.FormIdHex is { Length: > 0 } formId)
        {
            fields[FormIdField] = formId;
        }
        var context = new RecordPanelContext
        {
            Words = host.Words,
            IsNavigable = host.IsFormIdNavigable,
            AssetKind = host.AssetKind,
            ShowsOffset = host.CanViewOffset(node),
            MusicRecord = node.DataObject is MusicTypeRecord
        };
        IReadOnlyList<RecordSection> sections;
        if (node.DataObject is ClassicSaveSlotRecord)
        {
            var rows = saves.GetValueOrDefault(row.Id);
            sections = rows is null
                ? [new RecordSection(string.Empty, [new RecordField(string.Empty, host.Words.GetString("ClassicSave_BrowserUnreadable"))])]
                : new LazyRecordSections(() => RecordSectionsAdapter.Convert(PropertySectionLayout.Build(rows), context));
        }
        else
        {
            sections = new LazyRecordSections(() => RecordSectionsAdapter.Convert(
                PropertySectionLayout.Build(PanelRowRules.MoveHeaderFacts(node.Properties, node.DisplayName, node.EditorId)),
                context));
        }

        var record = new WorkspaceRecord(row.Id, node.DisplayName, host.Caption(node), sections, fields)
        {
            Editor = node.EditorId ?? string.Empty
        };
        _byId[row.Id] = record;
        return record;
    }

    private MenuFlyoutItem CopyItem(string automationId, string key, string text)
    {
        var item = new MenuFlyoutItem { Text = host.Words.GetString(key) };
        AutomationProperties.SetAutomationId(item, automationId);
        item.Click += (_, _) => ClipboardHelper.CopyText(text);
        return item;
    }
}
