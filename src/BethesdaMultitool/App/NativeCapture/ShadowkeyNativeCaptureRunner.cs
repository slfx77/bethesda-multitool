using System.CommandLine;

namespace BethesdaMultitool.CLI.Commands.Render;

/// <summary>
///     The native branch of <c>capture-shadowkey-native</c> (CORE-SPLIT): the text that was
///     <see cref="ShadowkeyNativeCaptureCommand" />'s <c>#if WINDOWS_GUI</c> ExecuteAsync, moved whole into the
///     Windows executable, which reaches it through <c>IWindowsNativeCapture</c>.
/// </summary>
internal static class ShadowkeyNativeCaptureRunner
{
    /// <summary>Maps capture outcomes to stable success, failure, unsupported, and cancellation exit statuses.</summary>
    /// <param name="options">Validated paths and explicit source selection.</param>
    /// <param name="token">Command cancellation; GPU retirement remains mandatory after cancellation.</param>
    /// <returns>Zero on complete PNG plus receipt, one on failure, two on unsupported, or three on cancellation.</returns>
    internal static async Task<int> ExecuteAsync(ShadowkeyNativeCaptureOptions options,
        CancellationToken token)
    {
        try
        {
            await ShadowkeyNativeCapture.RunAsync(options, token).ConfigureAwait(false);
            Console.WriteLine(options.OutputPath);
            Console.WriteLine(options.ReceiptPath);
            return 0;
        }
        catch (OperationCanceledException)
        {
            await Console.Error.WriteLineAsync("Native Shadowkey capture was canceled.").ConfigureAwait(false);
            return 3;
        }
        catch (NotSupportedException exception)
        {
            await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
            return 2;
        }
        catch (Exception exception)
        {
            await Console.Error.WriteLineAsync(exception.ToString()).ConfigureAwait(false);
            return 1;
        }
    }
}
