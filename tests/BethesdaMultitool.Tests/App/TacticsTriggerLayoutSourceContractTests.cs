using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

public sealed class TacticsTriggerLayoutSourceContractTests
{
    [Fact]
    public void Nested_counts_are_accessible_headings_with_the_count_at_the_right_edge()
    {
        var panel = SourceContract.ReadAppSource("PropertyPanelBuilder.cs");
        SourceContract.AssertOrderIgnoringWhitespace(panel,
            "if (sub.HeadingCount is { } headingCount)",
            "AddLineGroupHeading(subItemsGrid, sub.Name, subRow, innerBands, headingCount);", "continue;",
            "AddNameValueSubItem(subItemsGrid, sub, subRow, callbacks);");
        var heading = SourceContract.Extract(panel, "private static void AddLineGroupHeading(",
            "private static void UseBodyText(");
        SourceContract.AssertOrderIgnoringWhitespace(heading,
            "AutomationHeadingLevel.Level4", "if (count is { } number)", "AutomationProperties.SetName(heading,",
            "HorizontalAlignment = HorizontalAlignment.Right", "Grid.SetColumn(countText, 4);");
    }

    [Fact]
    public void Opening_closing_and_restoring_triggers_updates_the_shared_label_width()
    {
        var panel = SourceContract.ReadAppSource("PropertyPanelBuilder.cs");
        SourceContract.AssertOrderIgnoringWhitespace(panel,
            "bands.TriggerColumns!.SetVisible(initialDetails, true);",
            "subItemsContainer.Visibility = expanded ? Visibility.Visible : Visibility.Collapsed;",
            "bands.TriggerColumns!.SetVisible(details, expanded);");
        var columns = SourceContract.ReadAppSource("TriggerLabelColumns.cs");
        SourceContract.AssertOrderIgnoringWhitespace(columns, "if (visible)",
            "Grid.GetColumn(label) == 1 && Grid.GetColumnSpan(label) == 2", "label.Measure(",
            "width = Math.Max(width, label.DesiredSize.Width);", "_open[details] = width;",
            "_open.Remove(details);", "var shared = _open.Values.DefaultIfEmpty().Max();",
            "foreach (var grid in _open.Keys)", "grid.ColumnDefinitions[1].Width = new GridLength(shared);",
            "grid.ColumnDefinitions[2].Width = new GridLength(0);");
    }

    [Fact]
    public void History_restores_the_snapshot_on_its_own_record_reveal()
    {
        var navigation = SourceContract.ReadAppSource("SingleFileTab.Navigation.cs");
        SourceContract.AssertOrderIgnoringWhitespace(navigation, "new DataBrowserNavLocation(_selectedBrowserNode,",
            "_triggerList?.Copy()", "await RevealRecordAsync(db.Node, ticket, db.Triggers);",
            "new RecordTreeSurface(this, triggers)", "tab.SelectBrowserNode(record, triggers)");
        var display = SourceContract.ReadAppSource("SingleFileTab.Display.cs");
        SourceContract.AssertContainsIgnoringWhitespace(
            "PropertyPanelBuilder.BuildGrid(properties, GetPropertyPanelCallbacks(), showGoToOffset, _triggerList)",
            display);
        SourceContract.AssertOrderIgnoringWhitespace(display, "PushUnifiedNav();",
            "RecordType: TacticsRecordSource.MissionRecordType", "restoredTriggers?.Copy()",
            "_selectedBrowserNode = browserNode;");
    }
}
