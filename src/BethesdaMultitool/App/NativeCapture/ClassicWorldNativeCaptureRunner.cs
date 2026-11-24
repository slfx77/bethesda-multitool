using System.CommandLine;

namespace BethesdaMultitool.CLI.Commands.Render;

/// <summary>
///     The native branch of <c>render classic-world</c> (CORE-SPLIT): the text that was
///     <see cref="ClassicWorldNativeCaptureCommand" />'s <c>#if WINDOWS_GUI</c> ExecuteAsync, moved whole into the
///     Windows executable, which reaches it through <c>IWindowsNativeCapture</c>.
/// </summary>
internal static class ClassicWorldNativeCaptureRunner
{
    /// <summary>Maps capture outcomes to stable success, failure, unsupported, and cancellation exit statuses.</summary>
    /// <param name="options">The validated request.</param>
    /// <param name="token">Command cancellation; GPU retirement remains mandatory after cancellation.</param>
    /// <returns>Zero on a listing or a complete PNG plus receipt, one on failure, two on unsupported, three on cancellation.</returns>
    internal static async Task<int> ExecuteAsync(ClassicWorldNativeCaptureOptions options,
        CancellationToken token)
    {
        try
        {
            if (options.List)
            {
                foreach (var line in await ClassicWorldNativeCapture.ListAsync(options, token).ConfigureAwait(false))
                    Console.WriteLine(line);
                return 0;
            }

            await ClassicWorldNativeCapture.RunAsync(options, token).ConfigureAwait(false);
            Console.WriteLine(options.OutputPath);
            Console.WriteLine(options.ReceiptPath);
            return 0;
        }
        catch (OperationCanceledException)
        {
            await Console.Error.WriteLineAsync("Native classic world capture was canceled.").ConfigureAwait(false);
            return 3;
        }
        catch (NotSupportedException exception)
        {
            await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
            return 2;
        }
        catch (ArgumentException exception)
        {
            await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
            return 1;
        }
        catch (Exception exception)
        {
            await Console.Error.WriteLineAsync(exception.ToString()).ConfigureAwait(false);
            return 1;
        }
    }
}
