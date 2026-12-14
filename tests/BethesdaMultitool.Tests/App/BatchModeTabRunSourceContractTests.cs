using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.App;

/// <summary>
///     The Batch Dump Analysis tab's run, which only the Windows app compiles (source contract; the status words and
///     the output folder are tested for real in BatchDumpStatusTests): each dump's files go to one folder, a running
///     batch locks its inputs and keeps Extract off, a cancel is reported as a cancel, and Apply with every file
///     removed clears the load order.
/// </summary>
public sealed class BatchModeTabRunSourceContractTests
{
    private static readonly string Source = SourceContract.ReadAppSource("BatchModeTab.xaml.cs");

    /// <summary>
    ///     The batch hands the extractor its own output folder (the extractor adds the dump's folder) and skips a dump
    ///     whose folder is there. Near miss: the dump's folder passed as the output, which nested it twice.
    /// </summary>
    [Fact]
    public void EachDumpsFilesGoToOneFolder()
    {
        Assert.Contains("MinidumpExtractor.OutputFolderFor(options.OutputPath, entry.FilePath)", Source,
            StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace(
            "MinidumpExtractor.Extract(entry.FilePath, options, null, analysisResult, supplementaryRecords)", Source);
        Assert.DoesNotContain("options with { OutputPath = outputSubdir }", Source, StringComparison.Ordinal);
    }

    /// <summary>
    ///     While a batch runs, Extract stays off whatever changes, and the folders, selection, options and load order
    ///     take no input; the rows' check boxes follow the same switch.
    /// </summary>
    [Fact]
    public void ARunningBatchLocksItsInputs()
    {
        SourceContract.AssertContainsIgnoringWhitespace("ExtractButton.IsEnabled = _cts is null", Source);
        SourceContract.AssertOrder(Source, "private void SetUIExtracting(bool extracting)",
            "foreach (var control in RunInputs())", "control.IsEnabled = !extracting;",
            "entry.IsEditable = !extracting;");
        SourceContract.AssertContainsIgnoringWhitespace(
            "InputDirectoryTextBox, BrowseInputButton, OutputDirectoryTextBox, BrowseOutputButton, SelectAllButton," +
            "SelectNoneButton, LoadOrderButton,", Source);
        Assert.Contains("IsEnabled=\"{x:Bind IsEditable, Mode=OneWay}\"",
            SourceContract.ReadAppSource("BatchModeTab.xaml"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A cancel marks a waiting dump and one canceled between its steps as Canceled, never "Error: A task was
    ///     canceled.", and the batch reports the cancel instead of completion.
    /// </summary>
    [Fact]
    public void ACancelIsReportedAsACancel()
    {
        SourceContract.AssertOrder(Source, "await semaphore.WaitAsync(token);", "catch (OperationCanceledException)",
            "QueueEntryStatus(entry, BatchDumpStatus.Canceled, jobRevision);");
        SourceContract.AssertOrder(Source, "catch (OperationCanceledException) when (token.IsCancellationRequested)",
            "QueueEntryStatus(entry, BatchDumpStatus.Canceled, jobRevision);", "catch (Exception ex)",
            "BatchDumpStatus.Error(ex.Message)");
        SourceContract.AssertOrder(Source, "await Task.WhenAll(tasks);", "token.ThrowIfCancellationRequested();",
            "GenerateCrossDumpComparisonAsync(");
    }

    /// <summary>Apply with every file removed clears the load order, as Clear All does. Near miss: an early return.</summary>
    [Fact]
    public void ApplyWithNoFilesClearsTheLoadOrder()
    {
        SourceContract.AssertOrder(Source,
            "dialogResult.Action == LoadOrderDialogAction.ClearAll || dialogResult.Entries.Count == 0",
            "_loadOrder.Dispose();", "LoadOrderDialogService.ApplyAsync(");
    }
}
