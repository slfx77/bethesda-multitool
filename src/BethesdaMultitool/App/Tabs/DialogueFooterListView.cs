using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Ui;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace BethesdaMultitool;

/// <summary>
///     What a collapsed footer list asks of its tab: the button of a row (the tab's choice button, its Click the row's
///     navigation), the navigation of a row invoked from the keyboard (the list's ItemClick), the rows made (+1) and
///     released (-1) as the list realizes and recycles them, and the milliseconds the opened list took to make.
/// </summary>
internal sealed record DialogueFooterListCallbacks(
    Func<DialogueFooterChoice, Button> ButtonOf,
    Action<DialogueFooterChoice> Invoke,
    Action<int> RowsHeld,
    Action<long> Opened);

/// <summary>
///     A footer topic list of more than DialogueFooterList.InlineLimit topics (DIALOGUE-FOOTER-LAZY): ONE platform
///     Expander, collapsed, its header the list's title with its count ("Topics you can pick next (our reading of the
///     topic list): 2,355 topics"), named by it. Its content is made the first time it opens, as the opened row's
///     Details is (DialogueTreeRenderer.BuildDetails): a ListView of bounded height (<see cref="ListMaxHeight" />), so
///     only the rows in and near its viewport are realized, whatever the list's length. Keyboard: Tab reaches the
///     header (Enter or Space toggles it), Tab again enters the list (one Tab stop), the arrows move in it, Enter or
///     Space opens the focused topic (ItemClick), Tab leaves it. Each row shows the tab's own choice button (the same
///     words, link style and Click as an inline button), out of the Tab order, so a pointer click or a UI Automation
///     Invoke on it navigates exactly as before; the row's accessible name is its DialogueFooterChoice's ToString.
///     Rows are banded by their place in the list, the first unshaded (RowBandPlan.IsShadedOrdinal), as BandLines
///     bands an inline list.
/// </summary>
internal static class DialogueFooterListView
{
    /// <summary>The opened list's height bound: ten rows of a list row's 40 epx minimum (InlineLimit's ten).</summary>
    internal const double ListMaxHeight = 400;

    /// <summary>The collapsed control of <paramref name="list" />; nothing of its rows is made here.</summary>
    internal static Expander Build(DialogueFooterList list, DialogueFooterListCallbacks callbacks)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(callbacks);
        var title = list.Title;
        var automationId = list.Kind == DialogueFooterListKind.Loopback
            ? "Dialogue.LoopbackList"
            : "Dialogue.UnlockedList";
        var expander = new Expander
        {
            Header = title,
            IsExpanded = false,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Margin = new Thickness(0, 4, 0, 0)
        };
        AutomationProperties.SetName(expander, title);
        AutomationProperties.SetAutomationId(expander, automationId);
        expander.Expanding += (_, _) =>
        {
            if (expander.Content is not null)
            {
                return;
            }

            var started = System.Diagnostics.Stopwatch.GetTimestamp();
            expander.Content = BuildList(list, title, automationId + ".Topics", callbacks);
            callbacks.Opened((long)System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        };
        return expander;
    }

    /// <summary>The opened list: the rows made now (list.Choices), drawn per realized container.</summary>
    private static ListView BuildList(DialogueFooterList list, string name, string automationId,
        DialogueFooterListCallbacks callbacks)
    {
        var rowStyle = new Style(typeof(ListViewItem));
        rowStyle.Setters.Add(new Setter(Control.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        var view = new ListView
        {
            SelectionMode = ListViewSelectionMode.None,
            IsItemClickEnabled = true,
            MaxHeight = ListMaxHeight,
            ItemContainerStyle = rowStyle,
            ItemTemplate = (DataTemplate)Microsoft.UI.Xaml.Markup.XamlReader.Load(
                """
                <DataTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation">
                    <Grid />
                </DataTemplate>
                """),
            ItemsSource = list.Choices()
        };
        AutomationProperties.SetName(view, name);
        AutomationProperties.SetAutomationId(view, automationId);
        view.ContainerContentChanging += (_, args) => FillRow(args, callbacks);
        view.ItemClick += (_, args) =>
        {
            if (args.ClickedItem is DialogueFooterChoice choice)
            {
                callbacks.Invoke(choice);
            }
        };
        return view;
    }

    /// <summary>
    ///     One realized row: its band, then its choice button (out of the Tab order: the row itself takes the focus).
    ///     A recycled container is cleared, and a row the container held is counted as released.
    /// </summary>
    private static void FillRow(ContainerContentChangingEventArgs args, DialogueFooterListCallbacks callbacks)
    {
        if (args.ItemContainer.ContentTemplateRoot is not Grid root)
        {
            return;
        }

        var held = root.Tag is DialogueFooterChoice;
        root.Children.Clear();
        root.Tag = null;
        if (args.InRecycleQueue || args.Item is not DialogueFooterChoice choice)
        {
            if (held)
            {
                callbacks.RowsHeld(-1);
            }

            return;
        }

        if (RowBandPlan.IsShadedOrdinal(args.ItemIndex))
        {
            var band = new Border { IsHitTestVisible = false };
            BandBrushes.Paint(band);
            root.Children.Add(band);
        }

        var button = callbacks.ButtonOf(choice);
        button.IsTabStop = false;
        root.Children.Add(button);
        root.Tag = choice;
        if (!held)
        {
            callbacks.RowsHeld(1);
        }
    }
}
