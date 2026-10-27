using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Source contracts for pane callbacks that outlive the main window. Once XAML has torn down a window, WinUI returns a
///     null DispatcherQueue from its Window and from every DependencyObject in it (microsoft-ui-xaml Window_Partial.cpp and
///     DependencyObject.cpp answer S_OK with a null queue), while a Repacker copy, a DMP conversion or a converter scan
///     keeps reporting progress. A NullReferenceException in such a callback is caught at the WinRT boundary and ends the
///     process with a stowed exception (0xC000027B, the busy close of 2026-10-13). None of this can run headless
///     (App/** builds only in the Windows target), so these pins hold the shape of the fix: queues captured at
///     construction, and pane writes that stop once the window starts closing.
/// </summary>
public sealed class WindowCloseDispatchSourceContractTests
{
    /// <summary>The closing brace of a member declared at class level.</summary>
    private const string MemberEnd = "\n    }\n";

    [Theory]
    [InlineData("DdxConverterTab.xaml.cs")]
    [InlineData("RepackerTab.xaml.cs")]
    [InlineData("BatchModeTab.xaml.cs")]
    public void PaneCallbacksUseTheQueueCapturedAtConstruction(string fileName)
    {
        var source = SourceContract.ReadAppSource(fileName);
        Assert.Contains("_dispatcherQueue = DispatcherQueue;", source, StringComparison.Ordinal);
        Assert.Contains("_dispatcherQueue.TryEnqueue(", source, StringComparison.Ordinal);
        Assert.DoesNotContain("DispatcherQueue.TryEnqueue(", source, StringComparison.Ordinal);
    }

    [Fact]
    public void MainWindowDispatchesStatusAndProgressThroughItsCapturedQueue()
    {
        var source = SourceContract.ReadAppSource("MainWindow.xaml.cs");
        SourceContract.AssertOrder(source, "InitializeComponent();", "_dispatcherQueue = DispatcherQueue;",
            "InitializeRetainedPanes();");

        var dispatch = SourceContract.Extract(source, "private void DispatchStatus(Action callback)", MemberEnd);
        Assert.Contains("if (_dispatcherQueue.HasThreadAccess)", dispatch, StringComparison.Ordinal);
        Assert.Contains("_dispatcherQueue.TryEnqueue(() => callback());", dispatch, StringComparison.Ordinal);

        var progress = SourceContract.Extract(source, "private void InitializeRecoveryWorkflowServices()", MemberEnd);
        Assert.Contains("callback => _dispatcherQueue.TryEnqueue(() => callback()),", progress, StringComparison.Ordinal);
    }

    [Fact]
    public void MainWindowBindsBothConverterTabsToItsClosingState()
    {
        var source = SourceContract.ReadAppSource("MainWindow.xaml.cs");
        SourceContract.AssertOrder(source,
            "BsaExtractorTabContent.ConfigureWindow(archiveWindow, () => _isClosing);",
            "DdxConverterTabContent.ConfigureWindow(() => _isClosing);",
            "NifConverterTabContent.ConfigureWindow(() => _isClosing);");
    }

    [Theory]
    [InlineData("DdxConverterTab.xaml.cs", "private async Task ScanForDdxFilesAsync(string directory)", "await ScanForDdxFilesAsync(path);")]
    [InlineData("NifConverterTab.xaml.cs", "private async Task ScanForNifFilesAsync(string directory)", "await ScanForNifFilesAsync(path);")]
    public void ConverterScansStopPresentingOnceTheWindowCloses(string fileName, string scanMethod, string scanCall)
    {
        var source = SourceContract.ReadAppSource(fileName);
        var scan = SourceContract.Extract(source, scanMethod, MemberEnd);
        SourceContract.AssertOrder(scan,
            "if (!CanUpdateWindow) return;",
            "() => preparing && !token.IsCancellationRequested && CanUpdateWindow,",
            "if (!token.IsCancellationRequested && CanUpdateWindow)",
            "if (entries is null || !CanUpdateWindow) return;");

        if (fileName == "DdxConverterTab.xaml.cs")
        {
            // DDX keeps progress visible while either a replaced scan or its independent conversion still owns work.
            SourceContract.AssertOrder(scan, "_activeScans++;", "await _scanJob.RunOnContextAsync",
                "_activeScans--;", "CollapseProgressIfIdle();");
            var idle = SourceContract.Extract(source, "private void CollapseProgressIfIdle()", MemberEnd);
            SourceContract.AssertOrder(idle,
                "if (!CanUpdateWindow || _cts is not null || _activeScans != 0) { return; }",
                "ConversionProgressBar.Visibility = Visibility.Collapsed;");
        }
        else
        {
            SourceContract.AssertOrder(scan, "if (!token.IsCancellationRequested && CanUpdateWindow && ",
                "if (entries is null || !CanUpdateWindow) return;");
        }

        // A scan failure that outlives the window is logged; rethrown from this async void handler it would end the process.
        var handler = SourceContract.Extract(source, "private async void InputDirectoryTextBox_TextChanged(", MemberEnd);
        SourceContract.AssertOrder(handler, scanCall, "catch (Exception error) when (!CanUpdateWindow)");
    }

    [Fact]
    public void RepackerProgressQueuesNothingAfterItsJobRetires()
    {
        var update = SourceContract.Extract(SourceContract.ReadAppSource("RepackerTab.xaml.cs"),
            "private void OnProgressUpdate(", MemberEnd);
        SourceContract.AssertOrder(update,
            "if (!IsCurrentJob(job)) { return; }",
            "_dispatcherQueue.TryEnqueue(() =>",
            "if (!IsCurrentJob(job)) { return; }");
    }
}
