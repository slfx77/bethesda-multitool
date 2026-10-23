using System.CommandLine;
using System.CommandLine.Invocation;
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

    /// <summary>Only the opted-in command maps pre-admission cancellation; legacy default normalization stays unchanged.</summary>
    /// <param name="optIn">Whether the owning command requests its existing cancellation exit.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SettledPreAdmissionCancellationPreservesCallerPolicy(bool optIn)
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await cancellation.CancelAsync();
        var admitted = false;
        var command = new Command("catalog");
        command.SetAction((_, _) => { admitted = true; return Task.FromResult(17); });
        if (optIn) AssetExportCommandRetirement.Retain(command, settledCancellationExitCode: 130);
        else AssetExportCommandRetirement.Retain(command);
        var parsed = command.Parse([]);
        Assert.Empty(parsed.Errors);
        var configuration = new InvocationConfiguration { Output = TextWriter.Null, Error = TextWriter.Null };
        Assert.True(configuration.EnableDefaultExceptionHandler);
        Assert.Equal(optIn ? 130 : 1, await parsed.InvokeAsync(configuration, cancellation.Token));
        Assert.False(admitted);
    }

    /// <summary>An unmarked cleanup cancellation cannot become settled while the command still owns its exact prerequisite.</summary>
    [Fact]
    public async Task PendingOwnerCancellationSurvivesDefaultInvocationUntilLaterDrain()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        List<string> events = [];
        var output = new RecordingOwner("output", events) { FailuresRemaining = 1 };
        var primary = new IOException("catalog output remains owned");
        primary.Data[AssetExportWorkflow.RetirementDataKey] = output;
        var admissions = 0;
        var command = new Command("catalog");
        command.SetAction((_, _) =>
        {
            events.Add("admit:" + ++admissions);
            return admissions == 1 ? Task.FromException<int>(primary) : Task.FromResult(17);
        });
        AssetExportCommandRetirement.Retain(command, settledCancellationExitCode: 130);
        var retained = (AsynchronousCommandLineAction)command.Action!;
        OperationCanceledException? cleanupCancellation = null;
        CancellationToken delivered = default;
        // Test-only forwarding records this invocation's actual token, including any command-line linked token.
        command.SetAction((parsed, token) =>
        {
            delivered = token;
            output.FailureFactory = () =>
            {
                cancellation.Cancel();
                cleanupCancellation = new OperationCanceledException(token);
                return cleanupCancellation;
            };
            return retained.InvokeAsync(parsed, token);
        });
        var parsed = command.Parse([]);
        Assert.Empty(parsed.Errors);
        var configuration = new InvocationConfiguration { Output = TextWriter.Null, Error = TextWriter.Null };
        Assert.True(configuration.EnableDefaultExceptionHandler);
        try
        {
            Assert.Equal(1, await parsed.InvokeAsync(configuration, cancellation.Token));
            Assert.Equal(["admit:1"], events); // Capturing the exact owner does not attempt cleanup.
            Assert.Equal(1, await parsed.InvokeAsync(configuration, cancellation.Token));
            Assert.NotNull(cleanupCancellation);
            Assert.Equal(delivered, cleanupCancellation.CancellationToken);
            Assert.True(delivered.IsCancellationRequested);
            Assert.Empty(cleanupCancellation.Data);
            Assert.Equal(["admit:1", "output:1"], events);
            Assert.Equal(1, admissions); // A pending cancellation neither maps130 nor admits the next source.
            Assert.Equal(17, await parsed.InvokeAsync(configuration, TestContext.Current.CancellationToken));
            Assert.Equal(["admit:1", "output:1", "output:2", "admit:2"], events);
            Assert.Equal(2, admissions);
        }
        finally
        {
            output.FailureFactory = null;
            output.FailuresRemaining = 0;
            await output.DisposeAsync();
        }
    }

    /// <summary>Records each exact prerequisite release and provides deterministic retry failure without native resources.</summary>
    private sealed class RecordingOwner(string name, List<string> events) : IAsyncDisposable
    {
        internal int Attempts { get; private set; }
        internal int FailuresRemaining { get; set; }
        internal Func<Exception>? FailureFactory { get; set; }
        public ValueTask DisposeAsync()
        {
            events.Add(name + ":" + ++Attempts);
            if (FailuresRemaining > 0)
            {
                FailuresRemaining--;
                return ValueTask.FromException(FailureFactory?.Invoke() ?? new IOException("independent output cleanup failed"));
            }
            return ValueTask.CompletedTask;
        }
    }
}
