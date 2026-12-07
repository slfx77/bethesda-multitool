using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Pins only the App wiring of the Settings page that cannot run headless, because App/** is not compiled into the
///     test framework: the page is Shared's SettingsView with Appearance, Language and the thumbnail cache section over
///     the application's one pixel store, then BMT's Performance card over the window's settings store, in that order,
///     and the window refreshes it each time Settings is shown. The owner's clearing and Off rules are tested for real in
///     ApplicationThumbnailStorageTests, the actor tiles' refusals in ActorTilePersistenceTests, the section itself in
///     Shared, the Performance values in ViewerDetailSettingsStoreTests and ViewerDetailResolverTests, and the card's
///     own wiring in PerformanceSettingsSourceContractTests.
/// </summary>
public sealed class ApplicationSettingsSourceContractTests
{
    /// <summary>
    ///     The page shows the two common sections, then the cache section over the shared owner, then the Performance
    ///     card (design PERF-SECTION 7) over <c>MainWindow.ViewerDetail</c>, all before the page is initialized (Shared's
    ///     SettingsView refuses a section added after). Near misses: the card left out, added before the cache section,
    ///     added after InitializeAsync, or built over a second store instead of the window's.
    /// </summary>
    [Fact]
    public void TheSettingsPageShowsAppearanceLanguageAndTheThumbnailCache()
    {
        var tab = SourceContract.ReadAppSource("ApplicationSettingsTab.xaml.cs");

        var initialize = SourceContract.Extract(tab, "internal void InitializePreferences(",
            "internal void RefreshShown(");
        SourceContract.AssertOrder(initialize,
            "new SettingsView(MainWindow.Instance!.Localization, \"BethesdaMultitool\", root)",
            ".AddAppearance()",
            ".AddSection(ViewerBackdropSettingsCard.CreateSection())",
            ".AddLanguage()",
            ".AddThumbnailCache(ApplicationThumbnailStorage.Thumbnails)",
            "SharedPreferencesHost.Content = _settings;",
            "_settings.InitializeAsync()");
        Assert.Equal(1, SourceContract.CountOccurrences(tab, ".AddSection("));
        Assert.DoesNotContain("PerformanceSettingsCard", tab, StringComparison.Ordinal);
        Assert.Contains("<local:PerformanceSettingsCard ", SourceContract.ReadAppSource("SingleFileTab.xaml"), StringComparison.Ordinal);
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
