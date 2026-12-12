using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Dialogue;
using Slfx77.Multitool.Core.Dialogue.Lines;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Tables;
using Slfx77.Multitool.WinUI.Localization;
using Slfx77.Multitool.WinUI.Tables;

namespace BethesdaMultitool;

/// <summary>Presents the current topic in Shared's sortable Lines without changing the Play response sequence.</summary>
internal sealed class DialogueLinesView : IDisposable
{
    private readonly ItemTable _table = new();
    private readonly TextBox _search = new();
    private readonly ScrollViewer _details = new()
    {
        MaxHeight = 240, Visibility = Visibility.Collapsed, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };
    private ItemTableBinding<ConversationLinesRow>? _binding;

    internal DialogueLinesView(LocalizationController localization)
    {
        AutomationProperties.SetAutomationId(_search, "Dialogue.Lines.Search");
        localization.Bind(_search, TextBox.PlaceholderTextProperty, "Dialogue_Lines_Filter");
        localization.Bind(_search, AutomationProperties.NameProperty, "Dialogue_Lines_Filter");
        _search.TextChanged += OnSearchChanged;
        AutomationProperties.SetAutomationId(_table, "Dialogue.Lines.Table");
        AutomationProperties.SetAutomationId(_details, "Dialogue.Lines.Details");
        var view = new Grid { RowSpacing = 8, Padding = new Thickness(16, 0, 12, 0) };
        view.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        view.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        view.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        view.Children.Add(_search);
        Grid.SetRow(_table, 1);
        view.Children.Add(_table);
        Grid.SetRow(_details, 2);
        view.Children.Add(_details);
        View = view;
    }

    internal FrameworkElement View { get; }

    internal async Task ShowAsync(string title, ConversationSource source, IReadOnlyList<ResponseRow> rows,
        IReadOnlyList<InfoDialogueNode> chain, bool hasStoryOrder, LocalizationController localization, IStringCatalog strings,
        Func<ResponseRow, InfoDialogueNode, FrameworkElement> details)
    {
        Clear();
        if (rows.Count == 0) return;
        var key = new ConversationKey("topic");
        var originals = new Dictionary<ConversationKey, (ResponseRow Row, InfoDialogueNode Node)>();
        var lines = new List<ConversationLine>(rows.Count);
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            var node = chain[index];
            var recordId = row.InfoFormId.ToString("X8", CultureInfo.InvariantCulture);
            var lineKey = new ConversationKey(string.Create(CultureInfo.InvariantCulture, $"{recordId}/{index}"));
            originals.Add(lineKey, (row, node));
            lines.Add(new ConversationLine(lineKey, key)
            {
                NumberText = row.StoredPosition > 0 ? row.StoredPosition.ToString(CultureInfo.CurrentCulture) : row.NumberText,
                StoryOrder = hasStoryOrder ? index + 1 : null,
                Origin = row.InfoFormId > 0
                    ? new ConversationOrigin(null, record: new ConversationTarget(ConversationTargetKind.Record,
                        new ConversationKey(recordId), recordId))
                    : null,
                Speaker = string.IsNullOrWhiteSpace(row.Speaker) ? null : new ConversationSpeakerRef(row.Speaker),
                Parts = string.IsNullOrWhiteSpace(row.LineText) ? [] : [new ConversationPart(1, row.LineText)],
                Conditions = row.Short?.Text is { Length: > 0 } condition
                    ? [new ConversationCondition(ConversationConditionKind.Test, [new ConversationPhrase(condition)])] : [],
                Flags = node.Info.IsGoodbye ? ConversationLineFlags.EndsConversation : ConversationLineFlags.None,
                Effects = node.Info.ResultScripts.Select(script => script.SourceText ?? script.DecompiledText)
                    .Prepend(node.Info.Tes3?.ResultText)
                    .Where(static text => !string.IsNullOrWhiteSpace(text))
                    .Select(static text => new ConversationEffect(text!, IsCode: true)).ToArray()
            });
        }

        var document = new ConversationDocument(key, title, source)
        {
            Topics = [new ConversationTopic(key, title) { Lines = lines }]
        };
        var indexDocument = ConversationIndex.Create(document);
        var tableRows = new ConversationLinesRows(indexDocument, [key], null, strings);
        var columns = ConversationLinesColumns.Create(
                showSpeaker: rows.Select(row => row.Speaker).Distinct().Skip(1).Any(),
                showStoryOrder: hasStoryOrder)
            .Select(column => column.Id == ConversationLinesColumns.LineId
                ? column with { MinWidth = 160 }
                : column)
            .ToArray();
        var number = columns[0];
        columns[0] = new TableColumn<ConversationLinesRow>(number.Id, number.CaptionKey, number.Kind,
            row => row.Line is { } line && originals.TryGetValue(line.Key, out var original) && original.Row.StoredPosition > 0
                ? original.Row.StoredPosition : row.Number)
        {
            Width = number.Width,
            Text = number.Text
        };
        var initialSort = hasStoryOrder ? new TableSort(ConversationLinesColumns.StoryOrderId, true) : TableSort.None;
        var binding = _table.Bind(columns, tableRows, ConversationLinesColumns.Options(null, initialSort),
            localization, searchFields: ConversationLinesColumns.SearchFields);
        _binding = binding;
        binding.Projection.SetSearch(_search.Text);
        binding.SelectionChanged += (_, selection) =>
        {
            if (selection?.Line is { } line && originals.TryGetValue(line.Key, out var item))
            {
                _details.Content = details(item.Row, item.Node);
                _details.Visibility = Visibility.Visible;
                _details.ChangeView(null, 0, null, disableAnimation: true);
            }
            else
            {
                _details.Content = null;
                _details.Visibility = Visibility.Collapsed;
            }
        };
        await binding.ExpandAllAsync();
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e) => _binding?.Projection.SetSearch(_search.Text);

    internal void Clear()
    {
        _binding = null;
        _table.Unbind();
        _details.Content = null;
        _details.Visibility = Visibility.Collapsed;
    }

    public void Dispose()
    {
        _search.TextChanged -= OnSearchChanged;
        Clear();
        _table.Dispose();
    }
}
