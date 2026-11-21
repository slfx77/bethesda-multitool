using Windows.System;
using Windows.UI.Text;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Slfx77.Multitool.WinUI.Localization;
using DisplayLocalization = Slfx77.Multitool.WinUI.Localization.Localization;

namespace BethesdaMultitool;

/// <summary>
///     Helper for showing dependency warning dialogs with clickable download links.
/// </summary>
internal static class DependencyDialogHelper
{
    // WinUI 3 only allows a single ContentDialog at a time — serialize all dialog calls.
    private static readonly SemaphoreSlim s_dialogLock = new(1, 1);

    /// <summary>
    ///     Shows a dialog listing missing dependencies with download links.
    /// </summary>
    /// <param name="result">The dependency check result.</param>
    /// <param name="xamlRoot">XamlRoot for the dialog.</param>
    /// <returns>True if all dependencies are available, false if some are missing.</returns>
    public static async Task<bool> ShowIfMissingAsync(TabDependencyResult result, XamlRoot xamlRoot)
    {
        if (result.AllAvailable) return true;

        await s_dialogLock.WaitAsync();
        try
        {
            var missingDeps = result.Missing.ToList();
            var availableDeps = result.Available.ToList();

            var localization = GetLocalization(xamlRoot);
            var content = CreateDialogContent(missingDeps, availableDeps, localization);

            var dialog = new ContentDialog
            {
                Content = content,
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = xamlRoot
            };
            localization.Bind(dialog, ContentDialog.TitleProperty, "Dependency_MissingTitle", result.TabName);
            localization.Bind(dialog, ContentDialog.CloseButtonTextProperty, "Button_OK.Content");

            await dialog.ShowAsync();
            return false;
        }
        finally
        {
            s_dialogLock.Release();
        }
    }

    /// <summary>
    ///     Shows an info dialog about available features based on dependencies.
    /// </summary>
    public static async Task ShowStatusAsync(TabDependencyResult result, XamlRoot xamlRoot)
    {
        await s_dialogLock.WaitAsync();
        try
        {
            var localization = GetLocalization(xamlRoot);
            var content = CreateStatusContent(result, localization);

            var dialog = new ContentDialog
            {
                Content = content,
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = xamlRoot
            };
            localization.Bind(dialog, ContentDialog.TitleProperty, "Dependency_StatusTitle", result.TabName);
            localization.Bind(dialog, ContentDialog.CloseButtonTextProperty, "Button_OK.Content");

            await dialog.ShowAsync();
        }
        finally
        {
            s_dialogLock.Release();
        }
    }

    /// <summary>Gets the existing display owner of the window receiving the dialog.</summary>
    /// <param name="xamlRoot">The dialog's originating window root.</param>
    /// <returns>The window's localization controller without creating another owner.</returns>
    /// <exception cref="InvalidOperationException">The root has no localization owner.</exception>
    private static LocalizationController GetLocalization(XamlRoot xamlRoot)
        => DisplayLocalization.GetContext(xamlRoot.Content)
           ?? throw new InvalidOperationException("The dependency dialog requires its window's localization owner.");

    /// <summary>Creates retained missing-dependency rows and live summary captions.</summary>
    /// <param name="missing">The captured missing dependencies.</param>
    /// <param name="available">The captured available dependencies.</param>
    /// <param name="localization">The originating window's display owner.</param>
    /// <returns>The dialog's content without changing dependency results.</returns>
    private static StackPanel CreateDialogContent(
        List<DependencyStatus> missing,
        List<DependencyStatus> available,
        LocalizationController localization)
    {
        var panel = new StackPanel { Spacing = 12 };

        // Warning summary
        var warningText = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap
        };
        localization.Bind(warningText, TextBlock.TextProperty,
            missing.Count == 1 ? "Dependency_MissingOne" : "Dependency_MissingMany", missing.Count);
        panel.Children.Add(warningText);

        // Missing dependencies list
        foreach (var dep in missing)
        {
            panel.Children.Add(CreateDependencyBlock(dep, true, localization));
        }

        // Available dependencies (collapsed by default if there are many missing)
        if (available.Count > 0)
        {
            var availableHeading = new TextBlock
            {
                Margin = new Thickness(0, 8, 0, 0),
                FontWeight = FontWeights.SemiBold
            };
            localization.Bind(availableHeading, TextBlock.TextProperty, "Dependency_AvailableHeading");
            panel.Children.Add(availableHeading);

            foreach (var dep in available)
            {
                panel.Children.Add(CreateDependencyBlock(dep, false, localization));
            }
        }

        return panel;
    }

    /// <summary>Creates live availability captions and unchanged dependency details.</summary>
    /// <param name="result">The captured dependency check result.</param>
    /// <param name="localization">The originating window's display owner.</param>
    /// <returns>The status content without repeating dependency checks.</returns>
    private static StackPanel CreateStatusContent(TabDependencyResult result, LocalizationController localization)
    {
        var panel = new StackPanel { Spacing = 12 };

        if (result.Dependencies.Count == 0)
        {
            var noDependencies = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap
            };
            localization.Bind(noDependencies, TextBlock.TextProperty, "Dependency_None");
            panel.Children.Add(noDependencies);
            return panel;
        }

        if (result.AllAvailable)
        {
            var allAvailable = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap
            };
            localization.Bind(allAvailable, TextBlock.TextProperty, "Dependency_AllAvailable");
            panel.Children.Add(allAvailable);
        }
        else
        {
            var missingCount = result.Missing.Count();
            var missingSummary = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap
            };
            localization.Bind(missingSummary, TextBlock.TextProperty, "Dependency_MissingCount",
                missingCount, result.Dependencies.Count);
            panel.Children.Add(missingSummary);
        }

        foreach (var dep in result.Dependencies)
        {
            panel.Children.Add(CreateDependencyBlock(dep, !dep.IsAvailable, localization));
        }

        return panel;
    }

    /// <summary>Creates one dependency row with live action/path captions and original source values.</summary>
    /// <param name="dep">The unchanged dependency details and download destination.</param>
    /// <param name="isMissing">Whether to show installation details and the download action.</param>
    /// <param name="localization">The originating window's display owner.</param>
    /// <returns>The dependency card with its existing download behavior.</returns>
    private static Border CreateDependencyBlock(DependencyStatus dep, bool isMissing,
        LocalizationController localization)
    {
        var innerPanel = new StackPanel { Spacing = 4 };

        // Status icon + name
        var headerPanel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        headerPanel.Children.Add(new FontIcon
        {
            Glyph = isMissing ? "\uE783" : "\uE73E", // Warning or Checkmark
            FontSize = 14,
            Style = AppStyle(isMissing ? "AppCautionIconStyle" : "AppSuccessIconStyle")
        });
        headerPanel.Children.Add(new TextBlock
        {
            Text = dep.Name + (dep.Version != null ? $" ({dep.Version})" : ""),
            FontWeight = FontWeights.SemiBold
        });
        innerPanel.Children.Add(headerPanel);

        // Description
        innerPanel.Children.Add(new TextBlock
        {
            Text = dep.Description,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(22, 0, 0, 0),
            Opacity = 0.8
        });

        // Path if available
        if (!isMissing && !string.IsNullOrEmpty(dep.Path))
        {
            var pathText = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(22, 0, 0, 0),
                FontSize = 11,
                Opacity = 0.6
            };
            localization.Bind(pathText, TextBlock.TextProperty, "Dependency_Path", dep.Path);
            innerPanel.Children.Add(pathText);
        }

        // Download link if missing
        if (isMissing && !string.IsNullOrEmpty(dep.DownloadUrl))
        {
            var linkPanel = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(22, 4, 0, 0)
            };

            var downloadLink = new HyperlinkButton
            {
                Padding = new Thickness(0)
            };
            localization.Bind(downloadLink, HyperlinkButton.ContentProperty, "Dependency_Download");
            downloadLink.Click += async (_, _) => { await Launcher.LaunchUriAsync(new Uri(dep.DownloadUrl)); };
            linkPanel.Children.Add(downloadLink);

            // Show URL as text
            linkPanel.Children.Add(new TextBlock
            {
                Text = $"({dep.DownloadUrl})",
                FontSize = 11,
                Opacity = 0.6,
                VerticalAlignment = VerticalAlignment.Center
            });

            innerPanel.Children.Add(linkPanel);
        }

        // Installation instructions if missing
        if (isMissing && !string.IsNullOrEmpty(dep.InstallInstructions))
            innerPanel.Children.Add(new TextBlock
            {
                Text = dep.InstallInstructions,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(22, 4, 0, 0),
                FontSize = 12,
                Opacity = 0.7,
                FontStyle = FontStyle.Italic
            });

        return new Border
        {
            Style = AppStyle(isMissing ? "AppCautionPanelStyle" : "AppSuccessPanelStyle"),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(8),
            Child = innerPanel
        };
    }

    /// <summary>
    ///     A keyed style of App.xaml. The status styles' setters are ThemeResource references, so the brushes follow
    ///     each element's theme (reading the brushes themselves here would give the application's theme of now).
    /// </summary>
    private static Style AppStyle(string key) => (Style)Application.Current.Resources[key];
}
