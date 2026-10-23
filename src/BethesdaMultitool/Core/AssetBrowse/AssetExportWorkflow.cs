using System.Runtime.ExceptionServices;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Core.Operations;
using Slfx77.Multitool.Core.Workflows;

namespace BethesdaMultitool.Core.AssetBrowse;

/// <summary>Connects Bethesda's independent asset exports to Shared's source-last action and staging retirement.</summary>
internal static class AssetExportWorkflow
{
    /// <summary>Retains the exact retryable workflow when a command cannot finish its output or source cleanup.</summary>
    internal const string RetirementDataKey = "Bethesda.AssetExportWorkflow.Retirement";

    /// <summary>Creates one retained owner without taking over the application's cancellation or output policy.</summary>
    /// <param name="cancel">Requests cancellation of the currently admitted action.</param>
    /// <param name="reportFailure">Reports original action or source-cleanup errors while the owning surface is live.</param>
    /// <returns>The existing Shared owner, whose source factory is supplied for each admitted action.</returns>
    internal static RetainedWorkflowOperation Create(Action cancel, Action<Exception> reportFailure) =>
        RetainedWorkflowOperation.CreateBatchProjected(StagedStreamExport.GetOutputRetirement,
            static () => { }, reportFailure, cancel,
            new RetainedWorkflowOperationMessages("No asset export action is active.", "The asset export action has drained.",
                "Asset export staging failed.", "Asset export and source cleanup failed.",
                "Asset export cleanup reporting failed.", "Asset export cleanup retry failed.", "Asset export retirement failed."));

    /// <summary>Runs one CLI action and retires its exact source after all captured output prerequisites.</summary>
    /// <param name="acquireSource">Opens and transfers the original source before the action can yield.</param>
    /// <param name="action">The unchanged command policy, receiving its action-local original failure receiver.</param>
    /// <param name="cancellationToken">The command token, checked before source acquisition.</param>
    /// <returns>The command's original exit code after successful retirement.</returns>
    /// <exception cref="ArgumentNullException">A source factory or action is null.</exception>
    /// <exception cref="OperationCanceledException">The original action was canceled and cleanup succeeded.</exception>
    /// <exception cref="AggregateException">Independent action and cleanup failures are both retained.</exception>
    /// <remarks>Failed retirement is retained on the thrown exception for explicit retry; no processing is replayed.</remarks>
    internal static async Task<int> RunAsync(Func<IAsyncDisposable> acquireSource,
        Func<Action<Exception>, Task<int>> action, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(acquireSource);
        ArgumentNullException.ThrowIfNull(action);
        Exception? failure = null;
        var result = 0;
        var retired = false;
        var workflow = Create(static () => { }, error => failure = Combine(failure, error));
        try
        {
            await workflow.RunAsync(() =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                return MediaInputLease.Own(acquireSource());
            }, async () =>
            {
                result = await action(workflow.CaptureInputFailure());
            });
        }
        catch (Exception error)
        {
            failure = Combine(failure, error);
        }
        try
        {
            await workflow.DisposeAsync();
            retired = true;
        }
        catch (Exception error)
        {
            failure = Combine(failure, error);
        }

        if (failure is not null)
        {
            if (!retired) { failure.Data[RetirementDataKey] = workflow; }
            ExceptionDispatchInfo.Capture(failure).Throw();
        }
        return result;
    }

    /// <summary>Maps only settled ordinary command errors to exit one without hiding an unfinished retry owner.</summary>
    /// <param name="failure">The complete original command failure.</param>
    /// <returns>True for existing ordinary categories or aggregates consisting entirely of those categories.</returns>
    internal static bool IsOrdinaryFailure(Exception failure)
    {
        if (failure.Data[RetirementDataKey] is not null) { return false; }
        if (failure is AggregateException aggregate)
        {
            var causes = aggregate.Flatten().InnerExceptions;
            return causes.Count > 0 && causes.All(IsOrdinaryFailure);
        }
        return failure is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException;
    }

    /// <summary>Preserves an original error when independent retirement or reporting also fails.</summary>
    /// <param name="original">The already observed error, if any.</param>
    /// <param name="next">The next original error object.</param>
    /// <returns>The unchanged sole error or both independent failures.</returns>
    private static Exception Combine(Exception? original, Exception next) =>
        original is null || ReferenceEquals(original, next) ? next : new AggregateException(original, next);
}
