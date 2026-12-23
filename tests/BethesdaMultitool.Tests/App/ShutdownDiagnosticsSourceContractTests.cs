using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     Source contracts for the window-close diagnostics. A busy close on 2026-10-13 ended the process with a stowed
///     exception (0xC000027B) and left no log line, no report and no dump: the failing callback ran after XAML teardown,
///     where no managed handler sees it, and the process inherited an error mode that disables Windows Error Reporting.
///     The wiring lives in the Windows-only GUI target, so these pins read its source; the record format itself is
///     tested for real in ShutdownExceptionRecorderTests.
/// </summary>
public sealed class ShutdownDiagnosticsSourceContractTests
{
    /// <summary>The closing brace of a member declared at class level.</summary>
    private const string MemberEnd = "\n    }\n";

    [Fact]
    public void ClosingArmsTheShutdownTraceBeforeOwnersRetire()
    {
        var closing = SourceContract.Extract(SourceContract.ReadAppSource("MainWindow.xaml.cs"),
            "private void MainWindow_Closing(", MemberEnd);
        SourceContract.AssertOrder(closing,
            "_isClosing = true;",
            "ShutdownExceptionTrace.Arm(message => Logger.Instance.Warn(message), WinRtErrorInfo.Describe);",
            "_shutdownTask = DisposeWindowOwnersAsync();");
    }

    [Fact]
    public void CloseSequenceLeavesBreadcrumbsAroundTheNativeClose()
    {
        var complete = SourceContract.Extract(SourceContract.ReadAppSource("MainWindow.xaml.cs"),
            "private async Task CompleteCloseAsync(Task shutdown)", MemberEnd);
        SourceContract.AssertOrder(complete,
            "Logger.Instance.Warn(\"[MainWindow] Close blocked",
            "Logger.Instance.Info(\"[MainWindow] Window owners retired; closing the native window.\");",
            "try { Close(); }",
            "Logger.Instance.Info(\"[MainWindow] Native window close returned.\");");
    }

    [Fact]
    public void EntryPointTracesDispatcherShutdownAndTheInheritedErrorMode()
    {
        var source = SourceContract.ReadAppSource("GuiEntryPoint.cs");
        SourceContract.AssertOrder(source,
            "TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;",
            "ConfigureErrorReporting();",
            "WindowSynchronizationContext.Start(",
            "TraceDispatcherShutdown(queue);",
            "_ = new FalloutApp();",
            "LogLifecycle(\"[GuiEntryPoint] Application.Start returned");

        var trace = SourceContract.Extract(source, "private static void TraceDispatcherShutdown(", MemberEnd);
        foreach (var phase in new[] { "ShutdownStarting", "FrameworkShutdownStarting", "FrameworkShutdownCompleted", "ShutdownCompleted" })
        {
            Assert.Contains("queue." + phase + " += ", trace, StringComparison.Ordinal);
        }

        // Only the bit that disables Windows Error Reporting is cleared, and only on request.
        var errorMode = SourceContract.Extract(source, "private static void ConfigureErrorReporting()", MemberEnd);
        SourceContract.AssertOrder(errorMode,
            "EnvironmentVariables.Diagnostics.GuiRestoreErrorReporting",
            "_ = SetErrorMode(inherited & ~SemNoGpFaultErrorBox);");
    }
}
