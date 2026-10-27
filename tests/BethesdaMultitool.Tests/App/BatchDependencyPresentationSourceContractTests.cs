using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>Guards the actual hidden-page startup regression; visual dialog acceptance requires WinUI.</summary>
public sealed class BatchDependencyPresentationSourceContractTests
{
    [Fact]
    public void Hidden_loaded_page_does_not_consume_or_present_its_dependency_warning()
    {
        var source = SourceContract.ReadAppSource("BatchModeTab.xaml.cs");
        var loaded = SourceContract.Extract(source,
            "private async void BatchModeTab_Loaded(", "private void OnDependencyVisibilityChanged(");
        Assert.Contains("await CheckDependenciesAsync();", loaded, StringComparison.Ordinal);
        Assert.DoesNotContain("_dependencyCheckDone = true;", loaded, StringComparison.Ordinal);
        Assert.Contains("CanUpdateWindow && IsLoaded && Visibility == Visibility.Visible && XamlRoot is not null",
            source, StringComparison.Ordinal);

        var check = SourceContract.Extract(source,
            "private async Task CheckDependenciesAsync()", "private void SetupTextBoxContextMenus()");
        SourceContract.AssertOrder(check,
            "_dependencyCheckDone || _dependencyCheckPending || !CanPresentDependencyWarning",
            "_dependencyCheckPending = true;",
            "await Task.Delay(100);",
            "if (!CanPresentDependencyWarning || DependencyChecker.CarverDependenciesShown) return;",
            "DependencyChecker.CheckCarverDependencies().Dependencies",
            "_dependencyCheckDone = true;",
            "await DependencyDialogHelper.ShowIfMissingAsync(result, XamlRoot);",
            "finally",
            "_dependencyCheckPending = false;");
    }

    [Fact]
    public void Selected_page_retries_and_retirement_removes_the_visibility_callback()
    {
        var source = SourceContract.ReadAppSource("BatchModeTab.xaml.cs");
        Assert.Contains("RegisterPropertyChangedCallback(\n            VisibilityProperty, OnDependencyVisibilityChanged)",
            source, StringComparison.Ordinal);
        var changed = SourceContract.Extract(source,
            "private void OnDependencyVisibilityChanged(", "private bool CanPresentDependencyWarning");
        Assert.Contains("_ = CheckDependenciesAsync();", changed, StringComparison.Ordinal);
        var dispose = SourceContract.Extract(source, "public void Dispose()", "private async void BatchModeTab_Loaded(");
        SourceContract.AssertOrder(dispose,
            "_disposed = true;",
            "UnregisterPropertyChangedCallback(VisibilityProperty, _dependencyVisibilityRegistration);");

        var navigation = SourceContract.Extract(SourceContract.ReadAppSource("MainWindow.xaml.cs"),
            "private void NavView_SelectionChanged(", "public void SetStatus(");
        Assert.Contains("pane.Content.Visibility = ReferenceEquals(pane.Content, _activeContent) ? Visibility.Visible : Visibility.Collapsed;",
            navigation, StringComparison.Ordinal);
    }

    [Fact]
    public void Batch_warning_uses_its_localized_destination_name_and_contains_callback_failures()
    {
        var source = SourceContract.ReadAppSource("BatchModeTab.xaml.cs");
        var check = SourceContract.Extract(source,
            "private async Task CheckDependenciesAsync()", "private void SetupTextBoxContextMenus()");
        Assert.Contains("TabName = Localization.Strings.Get(\"Nav_BatchMode.Content\")", check, StringComparison.Ordinal);
        SourceContract.AssertOrder(check,
            "DependencyChecker.CarverDependenciesShown = true;",
            "await DependencyDialogHelper.ShowIfMissingAsync(result, XamlRoot);",
            "catch (Exception exception)",
            "Core.Diagnostics.Logger.Instance.Warn(\"[BatchMode.Dependencies] {0}\", exception);");
        Assert.DoesNotContain("throw;", check, StringComparison.Ordinal);
    }
}
