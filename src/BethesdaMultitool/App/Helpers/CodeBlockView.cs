using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace BethesdaMultitool;

/// <summary>
///     Draws a script as code (QUEST-DIALOGUE-UI R2-1, design R2 section 1) from its <see cref="CodeBlockPlan" />:
///     the surface (App.xaml's AppCodeBlockStyle: WinUI's secondary solid fill, the strong stroke as its edge,
///     corner 4), <see cref="CodeBlockPlan.Indent" /> to the right of its label, a ScrollViewer (sideways for long
///     lines; down only for an inline script over the cap) holding one TextBlock in Body and the app's code face,
///     unwrapped, selectable in a panel (never inside a list row), with a menu that repeats Copy. The Copy button sits
///     on the label's row (its caller places it). Built-in controls with lightweight styling only.
/// </summary>
internal static class CodeBlockView
{
    /// <summary>The outer scrollers looked for above a block: a bound on the walk up the visual tree.</summary>
    private const int MaxAncestors = 64;

    /// <summary>The app's code face (App.xaml AppCodeFontFamily): the one key every code text reads.</summary>
    internal static FontFamily CodeFontFamily => (FontFamily)Application.Current.Resources["AppCodeFontFamily"];

    /// <summary>
    ///     The block of <paramref name="plan" />, named by <paramref name="label" /> ("Result Script", "Script
    ///     Source") so a screen reader and a look tell two blocks apart; its id on the ScrollViewer (a Border has no
    ///     automation peer). <paramref name="insideListRow" />: the block sits in a list row (the conversation's opened
    ///     row): its scroller takes no tab stop and its text is not selectable (the arrow keys and Ctrl+C stay the
    ///     list's; Copy and the menu copy the script). A block that does not scroll down passes the vertical wheel on.
    /// </summary>
    internal static Border Build(CodeBlockPlan plan, string label, string automationId, bool insideListRow)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var text = new TextBlock
        {
            Text = plan.Text,
            Style = (Style)Application.Current.Resources["BodyTextBlockStyle"],
            FontFamily = CodeFontFamily,
            TextWrapping = TextWrapping.NoWrap,
            IsTextSelectionEnabled = !insideListRow
        };

        // The text sits in a transparent Grid that takes the pointer over the whole viewport, so the wheel handler
        // and the menu work over short lines' empty ends too.
        var content = new Grid
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.Transparent),
            ContextFlyout = CopyMenu(plan.CopyText, label)
        };
        content.Children.Add(text);
        var scroller = new ScrollViewer
        {
            Content = content,
            Padding = new Thickness(12, CodeBlockPlan.VerticalPadding, 12, CodeBlockPlan.VerticalPadding),
            HorizontalScrollMode = ScrollMode.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = plan.Scrolls ? ScrollMode.Auto : ScrollMode.Disabled,
            VerticalScrollBarVisibility = plan.Scrolls ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
            IsTabStop = plan.IsTabStop(insideListRow)
        };
        if (plan.Scrolls)
        {
            scroller.MaxHeight = CodeBlockPlan.ScrollerMaxHeight;
        }
        else
        {
            content.PointerWheelChanged += PassVerticalWheel;
        }

        AutomationProperties.SetName(scroller, label);
        AutomationProperties.SetAutomationId(scroller, automationId);
        return new Border
        {
            Style = (Style)Application.Current.Resources["AppCodeBlockStyle"],
            Margin = new Thickness(CodeBlockPlan.Indent, 4, 0, 8),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Child = scroller
        };
    }

    /// <summary>
    ///     The label row's Copy: a SubtleButtonStyle button with "Copy" (ContextMenu_Copy) in Caption, at the row's
    ///     right end, 24 epx tall at least (WCAG 2.2 2.5.8), named "Copy {label}" ("Copy Result Script"), its id the
    ///     block's id with ".Copy". It copies the whole text as stored.
    /// </summary>
    internal static Button BuildCopyButton(CodeBlockPlan plan, string label, string automationId)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var button = new Button
        {
            Content = new TextBlock
            {
                Text = Strings.Get("ContextMenu_Copy"),
                Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"]
            },
            Style = (Style)Application.Current.Resources["SubtleButtonStyle"],
            Padding = new Thickness(8, 4, 8, 4),
            MinHeight = 24,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(button, Strings.GetFormat("CodeBlock_CopyName", label));
        AutomationProperties.SetAutomationId(button, automationId + ".Copy");
        var text = plan.CopyText;
        button.Click += (_, _) => ClipboardHelper.CopyText(text);
        return button;
    }

    /// <summary>
    ///     The block's menu, the repeat of the label row's button (P22): one item that says what it copies ("Copy
    ///     Result Script": the whole script, also when part of it is selected).
    /// </summary>
    private static MenuFlyout CopyMenu(string text, string label)
    {
        var copy = new MenuFlyoutItem
        {
            Text = Strings.GetFormat("CodeBlock_CopyName", label),
            Icon = new SymbolIcon(Symbol.Copy)
        };
        copy.Click += (_, _) => ClipboardHelper.CopyText(text);
        var menu = new MenuFlyout();
        menu.Items.Add(copy);
        return menu;
    }

    /// <summary>
    ///     A block that does not scroll down hands an unshifted vertical wheel turn to the scroller around it (the
    ///     Fields panel, the conversation list), so a wide script never stops the page: WinUI 2.3.6's ScrollViewer has
    ///     no member that sends a vertical wheel past a scroller that scrolls only sideways (ScrollView's
    ///     VerticalScrollChainMode is the newer control's), so the turn is passed by UIElement.PointerWheelChanged and
    ///     the outer scroller's ChangeView, by the wheel's own delta.
    /// </summary>
    private static void PassVerticalWheel(object sender, PointerRoutedEventArgs e)
    {
        var properties = e.GetCurrentPoint(null).Properties;
        if (properties.IsHorizontalMouseWheel || e.KeyModifiers.HasFlag(VirtualKeyModifiers.Shift) ||
            OuterScroller(sender as DependencyObject) is not { } outer)
        {
            return;
        }

        outer.ChangeView(null, outer.VerticalOffset - properties.MouseWheelDelta, null);
        e.Handled = true;
    }

    /// <summary>The first ScrollViewer above the block's own one, within <see cref="MaxAncestors" /> steps.</summary>
    private static ScrollViewer? OuterScroller(DependencyObject? start)
    {
        var own = false;
        var node = start;
        for (var step = 0; node is not null && step < MaxAncestors; step++)
        {
            node = VisualTreeHelper.GetParent(node);
            if (node is ScrollViewer scroller)
            {
                if (own)
                {
                    return scroller;
                }

                own = true;
            }
        }

        return null;
    }
}
