using BethesdaMultitool.Core.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.WinUI.Localization;

namespace BethesdaMultitool.Localization;

/// <summary>Preserves authored BMT resource prefixes while forwarding all ownership and refresh behavior to the shared controller.</summary>
[WinRT.GeneratedWinRTExposedType]
public sealed partial class RuntimeLocalization : DependencyObject
{
    [ThreadStatic]
    private static LocalizationController? _constructionOwner;

    // A profiler process has one window; its owner stands where the app's MainWindow owner stands for a target that is
    // not in the visual tree yet (the 2D map's export panel sets its size readout before the panel is attached).
    private static LocalizationController? _profilerOwner;

    /// <summary>The standalone profiler window's language; null in the application.</summary>
    internal static DisplayLanguage? ProfilerLanguage => _profilerOwner?.Language;

    /// <summary>Creates an English display owner for standalone profiler windows.</summary>
    internal static LocalizationController CreateProfilerOwner()
    {
        var catalogs = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.OrdinalIgnoreCase)
        {
            ["en-US"] = EnglishResources.All
        };
        var language = new DisplayLanguage((culture, pseudo) => new StringCatalog(catalogs, culture, pseudo),
            language: "en-US");
        var owner = new LocalizationController(language, EnglishResources.All.Keys);
        _profilerOwner ??= owner;
        return owner;
    }

    /// <summary>Associates a profiler's root and its synchronous XAML construction with that window's owner.</summary>
    internal static T CreateProfilerControl<T>(LocalizationController owner, Func<T> create) where T : FrameworkElement
    {
        var previous = _constructionOwner;
        _constructionOwner = owner;
        try
        {
            var control = create();
            Slfx77.Multitool.WinUI.Localization.Localization.SetContext(control, owner);
            return control;
        }
        finally
        {
            _constructionOwner = previous;
        }
    }

    /// <summary>Assigns a detached panel the same display owner as the viewer that created it.</summary>
    internal static void InheritContext(DependencyObject panel, DependencyObject viewer)
        => Slfx77.Multitool.WinUI.Localization.Localization.SetContext(panel, Owner(viewer));

    /// <summary>Adds a choice whose visible and accessible captions refresh with the owning window.</summary>
    internal static void AddChoice(ComboBox picker, string key)
    {
        var item = new ComboBoxItem();
        Owner(picker).BindChoice(item, key);
        picker.Items.Add(item);
    }

    /// <summary>The former MRT resource prefix attached to an existing object.</summary>
    public static readonly DependencyProperty UidProperty = DependencyProperty.RegisterAttached(
        "Uid", typeof(string), typeof(RuntimeLocalization), new PropertyMetadata(null, OnUidChanged));
    /// <summary>Reads the authored prefix.</summary>
    /// <param name="target">The existing target.</param>
    /// <returns>The attached prefix.</returns>
    public static string? GetUid(DependencyObject target) => (string?)target.GetValue(UidProperty);
    /// <summary>Attaches a BMT resource prefix.</summary>
    /// <param name="target">The existing target.</param>
    /// <param name="value">The resource prefix.</param>
    public static void SetUid(DependencyObject target, string value) => target.SetValue(UidProperty, value);
    /// <summary>Forwards a keyed display value to the window-owned controller.</summary>
    /// <param name="target">The target.</param><param name="property">The display property.</param><param name="key">The resource key.</param><param name="arguments">Captured display arguments.</param>
    internal static void Set(DependencyObject target, DependencyProperty property, string key, params object?[] arguments)
        => Owner(target).Bind(target, property, key, arguments);
    /// <summary>Forwards a text message to the shared binding implementation.</summary>
    /// <param name="target">The target.</param><param name="key">The resource key.</param><param name="arguments">Captured arguments.</param>
    internal static void SetText(TextBlock target, string key, params object?[] arguments) => Set(target, TextBlock.TextProperty, key, arguments);
    /// <summary>Forwards a pure presentation formatter to the shared controller.</summary>
    /// <param name="target">The target.</param><param name="property">The display property.</param><param name="render">The retained formatter.</param>
    internal static void Bind(DependencyObject target, DependencyProperty property, Func<IStringCatalog, string> render)
        => Owner(target).Bind(target, property, render);
    /// <summary>Returns a property to its source-data producer.</summary>
    /// <param name="target">The target.</param><param name="property">The display property.</param><param name="value">The untranslated value.</param>
    internal static void SetRaw(DependencyObject target, DependencyProperty property, object? value)
        => Owner(target).SetRaw(target, property, value);
    /// <summary>Resolves the prefix through the shared property's typed vocabulary.</summary>
    /// <param name="sender">The XAML object.</param><param name="args">The authored prefix change.</param>
    private static void OnUidChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    { if (args.NewValue is string uid) Owner(sender).BindUid(sender, uid); }
    /// <summary>Uses the target's existing window owner, falling back only during initial XAML construction.</summary>
    /// <param name="target">The existing resource target.</param>
    /// <returns>The controller associated with this target's retained window.</returns>
    private static LocalizationController Owner(DependencyObject target)
        => Slfx77.Multitool.WinUI.Localization.Localization.GetContext(target) ??
           _constructionOwner ?? MainWindow.Instance?.Localization ?? _profilerOwner ??
           throw new InvalidOperationException("This control requires a window display language owner.");

}
