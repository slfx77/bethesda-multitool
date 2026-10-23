using System.CommandLine;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.AssetBrowse;
using Slfx77.Multitool.Core.Operations;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Shared;

/// <summary>Runs default invocation handling, ensuring a normalized failure never loses its exact export owner.</summary>
public sealed class AssetExportCommandRetirementTests
{
    /// <summary>The command retains a failed owner through default normalization and retries it before any new source.</summary>
    [Fact]
    public async Task DefaultInvocationRetainsFailedOwnerBeforeLaterSourceAdmission()
    {
        List<string> events = [];
        var output = new RecordingOwner("output", events) { FailuresRemaining = 2 };
        var original = new IOException("original export failed");
        original.Data[StagedStreamExport.OutputRetirementDataKey] = output;
        var admissions = 0;
        var failures = new List<Exception>();
        var command = new Command("export");
        command.SetAction(async (_, token) =>
        {
            try
            {
                return await AssetExportWorkflow.RunAsync(() =>
                {
                    events.Add("admit:" + ++admissions);
                    return new RecordingOwner("source:" + admissions, events);
                }, captureFailure =>
                {
                    if (admissions == 1)
                    {
                        captureFailure(original);
                        throw original;
                    }
                    return Task.FromResult(17);
                }, token);
            }
            catch (Exception failure) { failures.Add(failure); throw; }
        });
        AssetExportCommandRetirement.Retain(command);
        using var diagnostics = new StringWriter();
        var configuration = new InvocationConfiguration { Output = TextWriter.Null, Error = diagnostics };
        var parsed = command.Parse([]);
        Assert.Empty(parsed.Errors);
        Assert.True(configuration.EnableDefaultExceptionHandler);
        try
        {
            Assert.Equal(1, await parsed.InvokeAsync(configuration, TestContext.Current.CancellationToken));
            Assert.Equal(1, admissions);
            Assert.Equal(["admit:1", "output:1"], events);
            Assert.Contains("original export failed", diagnostics.ToString(), StringComparison.Ordinal);
            var retained = Assert.IsAssignableFrom<IAsyncDisposable>(
                Assert.Single(failures).Data[AssetExportWorkflow.RetirementDataKey]);

            Assert.Equal(1, await parsed.InvokeAsync(configuration, TestContext.Current.CancellationToken));
            Assert.Equal(1, admissions); // Failed explicit cleanup cannot admit or reopen another source.
            Assert.Equal(["admit:1", "output:1", "output:2"], events);

            Assert.Equal(17, await parsed.InvokeAsync(configuration, TestContext.Current.CancellationToken));
            Assert.Equal(["admit:1", "output:1", "output:2", "output:3", "source:1:1", "admit:2", "source:2:1"], events);
            Assert.Equal(2, admissions);
            Assert.Equal(3, output.Attempts);
            await retained.DisposeAsync(); // The same completed owner is idempotent.
            Assert.Equal(3, output.Attempts);
            Assert.Equal(17, await parsed.InvokeAsync(configuration, TestContext.Current.CancellationToken));
            Assert.Equal(3, admissions);
            Assert.Equal(3, output.Attempts);
        }
        finally
        {
            output.FailuresRemaining = 0;
            if (failures.FirstOrDefault()?.Data[AssetExportWorkflow.RetirementDataKey] is IAsyncDisposable retained)
                await retained.DisposeAsync();
        }
    }

    /// <summary>Records each exact prerequisite release and provides deterministic retry failure without native resources.</summary>
    private sealed class RecordingOwner(string name, List<string> events) : IAsyncDisposable
    {
        internal int Attempts { get; private set; }
        internal int FailuresRemaining { get; set; }
        public ValueTask DisposeAsync()
        {
            events.Add(name + ":" + ++Attempts);
            if (FailuresRemaining > 0)
            {
                FailuresRemaining--;
                return ValueTask.FromException(new IOException("independent output cleanup failed"));
            }
            return ValueTask.CompletedTask;
        }
    }
}
