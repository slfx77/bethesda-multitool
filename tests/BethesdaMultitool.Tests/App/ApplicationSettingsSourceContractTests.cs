using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins only the App wiring of the Settings page that cannot run headless, because App/** is not compiled into the
///     test framework: the page is Shared's SettingsView with Appearance, Language and the thumbnail cache section over
///     the application's one pixel store, in that order, and the window refreshes it each time Settings is shown. The
///     owner's clearing and Off rules are tested for real in ApplicationThumbnailStorageTests, the actor tiles' refusals
///     in ActorTilePersistenceTests, and the section itself in Shared.
/// </summary>
public sealed class ApplicationSettingsSourceContractTests
{
    /// <summary>The page shows the two common sections, then the cache section over the shared owner.</summary>
    [Fact]
    public void TheSettingsPageShowsAppearanceLanguageAndTheThumbnailCache()
    {
        var tab = SourceContract.ReadAppSource("ApplicationSettingsTab.xaml.cs");

        var initialize = SourceContract.Extract(tab, "internal void InitializePreferences(",
            "internal void RefreshShown(");
        SourceContract.AssertOrder(initialize,
            "new SettingsView(MainWindow.Instance!.Localization, \"BethesdaMultitool\", root)",
            ".AddAppearance()",
            ".AddLanguage()",
            ".AddThumbnailCache(ApplicationThumbnailStorage.Thumbnails)",
            "SharedPreferencesHost.Content = _settings;",
            "_settings.InitializeAsync()");
        Assert.DoesNotContain("ThemeLanguageSettings", tab, StringComparison.Ordinal);
    }

    /// <summary>Selecting Settings measures the cache again, after the pane is made visible.</summary>
    [Fact]
    public void ShowingSettingsRefreshesThePage()
    {
        var navigation = SourceContract.Extract(SourceContract.ReadAppSource("MainWindow.xaml.cs"),
            "private void NavView_SelectionChanged(", "public void SetStatus(");

        SourceContract.AssertOrder(navigation,
            "pane.Content.Visibility = ReferenceEquals(pane.Content, _activeContent) ? Visibility.Visible : Visibility.Collapsed;",
            "if (ReferenceEquals(_activeContent, SettingsTabContent))",
            "SettingsTabContent.RefreshShown();");
    }
}
