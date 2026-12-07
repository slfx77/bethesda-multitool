using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace BethesdaMultitool;

/// <summary>Reveals a realized gallery item's export check on interaction while retaining keyboard and UIA access.</summary>
public sealed partial class AssetGalleryCheckBehavior : DependencyObject
{
    private static readonly ConditionalWeakTable<CheckBox, Row> Rows = new();

    public static readonly DependencyProperty RevealOnInteractionProperty = DependencyProperty.RegisterAttached(
        "RevealOnInteraction", typeof(bool), typeof(AssetGalleryCheckBehavior), new PropertyMetadata(false, Changed));

    public static bool GetRevealOnInteraction(DependencyObject target) => (bool)target.GetValue(RevealOnInteractionProperty);
    public static void SetRevealOnInteraction(DependencyObject target, bool value) => target.SetValue(RevealOnInteractionProperty, value);

    private static void Changed(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        if (target is not CheckBox check) return;
        if ((bool)args.NewValue)
        {
            check.Loaded += Loaded;
            check.Unloaded += Unloaded;
            if (check.IsLoaded) Attach(check);
        }
        else
        {
            check.Loaded -= Loaded;
            check.Unloaded -= Unloaded;
            Detach(check);
        }
    }

    private static void Loaded(object sender, RoutedEventArgs args) => Attach((CheckBox)sender);
    private static void Unloaded(object sender, RoutedEventArgs args) => Detach((CheckBox)sender);

    private static void Attach(CheckBox check)
    {
        if (Rows.TryGetValue(check, out _)) return;
        if (Container(check) is { Content: AssetGalleryItem } container)
            Rows.Add(check, new Row(check, container));
    }

    private static void Detach(CheckBox check)
    {
        if (!Rows.TryGetValue(check, out var row)) return;
        row.Detach();
        Rows.Remove(check);
    }

    private static GridViewItem? Container(DependencyObject? element)
    {
        for (; element is not null; element = VisualTreeHelper.GetParent(element))
            if (element is GridViewItem item) return item;
        return null;
    }

    private sealed class Row
    {
        private readonly CheckBox _check;
        private readonly GridViewItem _item;
        private readonly long _selection;
        private readonly long _value;
        private bool _hovered;

        internal Row(CheckBox check, GridViewItem item)
        {
            _check = check;
            _item = item;
            item.PointerEntered += Entered;
            item.PointerExited += Exited;
            item.GotFocus += FocusChanged;
            item.LostFocus += FocusChanged;
            _selection = item.RegisterPropertyChangedCallback(SelectorItem.IsSelectedProperty, PropertyChanged);
            _value = check.RegisterPropertyChangedCallback(ToggleButton.IsCheckedProperty, PropertyChanged);
            Update();
        }

        internal void Detach()
        {
            _item.PointerEntered -= Entered;
            _item.PointerExited -= Exited;
            _item.GotFocus -= FocusChanged;
            _item.LostFocus -= FocusChanged;
            _item.UnregisterPropertyChangedCallback(SelectorItem.IsSelectedProperty, _selection);
            _check.UnregisterPropertyChangedCallback(ToggleButton.IsCheckedProperty, _value);
            _check.ClearValue(UIElement.OpacityProperty);
            _check.ClearValue(UIElement.IsHitTestVisibleProperty);
        }

        private void Entered(object sender, PointerRoutedEventArgs args) { _hovered = true; Update(); }
        private void Exited(object sender, PointerRoutedEventArgs args) { _hovered = false; Update(); }
        private void FocusChanged(object sender, RoutedEventArgs args) => Update();
        private void PropertyChanged(DependencyObject sender, DependencyProperty property) => Update();

        private void Update()
        {
            var focused = _item.XamlRoot is { } root && Container(FocusManager.GetFocusedElement(root) as DependencyObject) == _item;
            var visible = _hovered || focused || _item.IsSelected || _check.IsChecked != false;
            _check.Opacity = visible ? 1 : 0;
            _check.IsHitTestVisible = visible;
        }
    }
}
