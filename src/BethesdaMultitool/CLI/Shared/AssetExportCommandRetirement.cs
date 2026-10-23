using System.Collections.Concurrent;
using System.CommandLine;
using System.CommandLine.Invocation;
using BethesdaMultitool.Core.AssetBrowse;
using Slfx77.Multitool.Core.Operations;

namespace BethesdaMultitool.CLI.Shared;

/// <summary>Keeps exact failed export owners with their existing command before invocation exception normalization.</summary>
internal static class AssetExportCommandRetirement
{
    /// <summary>Retains completed failures and retries them before the same command admits another source.</summary>
    /// <param name="command">The already registered owning export action.</param>
    /// <param name="settledCancellationExitCode">Optional existing command cancellation result; used only when no owner remains.</param>
    /// <remarks>No cleanup runs while capturing a failure. Default InvocationConfiguration may report it afterward;
    /// the command closure still owns the exact retryable workflow. Successful owners are never retried again.</remarks>
    internal static void Retain(Command command, int? settledCancellationExitCode = null)
    {
        ArgumentNullException.ThrowIfNull(command);
        var original = command.Action;
        if (original is not (AsynchronousCommandLineAction or SynchronousCommandLineAction)) { return; }
        var pending = new ConcurrentDictionary<IAsyncDisposable, byte>(ReferenceEqualityComparer.Instance);
        command.SetAction(async (parsed, token) =>
        {
            try
            {
                token.ThrowIfCancellationRequested();
                foreach (var owner in pending.Keys)
                {
                    token.ThrowIfCancellationRequested();
                    await owner.DisposeAsync().ConfigureAwait(false);
                    pending.TryRemove(owner, out _);
                }
                try
                {
                    return original is AsynchronousCommandLineAction asynchronous
                        ? await asynchronous.InvokeAsync(parsed, token).ConfigureAwait(false)
                        : ((SynchronousCommandLineAction)original).Invoke(parsed);
                }
                catch (Exception failure)
                {
                    if (failure.Data[AssetExportWorkflow.RetirementDataKey] is IAsyncDisposable owner)
                        pending.TryAdd(owner, 0);
                    throw;
                }
            }
            catch (OperationCanceledException failure) when (settledCancellationExitCode.HasValue && pending.IsEmpty &&
                token.IsCancellationRequested && failure.CancellationToken == token &&
                failure.Data[AssetExportWorkflow.RetirementDataKey] is null &&
                StagedStreamExport.GetOutputRetirement(failure) is null)
            {
                return settledCancellationExitCode.Value;
            }
        });
    }
}
