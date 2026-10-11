using System.CommandLine;
using BethesdaMultitool.Core.Worlds.Capture;
using Slfx77.Multitool.Core.Operations;

namespace BethesdaMultitool.CLI.Commands.Render;

/// <summary>
///     Registers <c>render classic-world-compare</c>: the classic capture parity gate's comparer (plan slice B15). It scores
///     a <c>render classic-world</c> capture (PNG plus its <c>.capture.json</c> receipt) against an accepted one: refused
///     when the two are not comparable or the mirrored-chirality control cannot discriminate, else exact or within the
///     stated luma tolerance (<see cref="ClassicCaptureComparer" />). It needs no GPU, so every build carries it.
/// </summary>
internal static class ClassicWorldCaptureCompareCommand
{
    /// <summary>The capture passed: byte-identical, or within the tolerance.</summary>
    internal const int PassExitCode = 0;

    /// <summary>A usage error, or a file that cannot be read or is not a capture.</summary>
    internal const int ErrorExitCode = 1;

    /// <summary>The comparison refused: not comparable, not intact, or the control cannot discriminate.</summary>
    internal const int RefusedExitCode = 2;

    /// <summary>The comparison was canceled.</summary>
    internal const int CanceledExitCode = 3;

    /// <summary>The capture is comparable and beyond the tolerance.</summary>
    internal const int FailExitCode = 4;

    /// <summary>Builds the command; nothing is read until it runs.</summary>
    /// <returns>The command.</returns>
    internal static Command Create()
    {
        var command = new Command("classic-world-compare",
            "Compare a classic world capture (PNG + .capture.json receipt from 'render classic-world') with an accepted " +
            "one: exit 0 pass (exact or within the stated luma tolerance), 4 fail, 2 refused (different entry, inputs, " +
            "budgets, display settings, request or adapter; a file that does not match its receipt; or a mirrored " +
            "control that stays within the tolerance), 1 error, 3 canceled.");
        var accepted = new Argument<string>("accepted")
        {
            Description = "The accepted capture's PNG; its receipt is the PNG's path plus .capture.json"
        };
        var candidate = new Argument<string>("candidate")
        {
            Description = "The capture to score, in the same form"
        };
        var report = new Option<string?>("--report")
        {
            Description = "New JSON report destination (schema " + ClassicCaptureComparisonReport.Schema +
                          "); never overwrites"
        };
        command.Arguments.Add(accepted);
        command.Arguments.Add(candidate);
        command.Options.Add(report);
        command.SetAction((parsed, token) => ExecuteAsync(parsed.GetValue(accepted)!, parsed.GetValue(candidate)!,
            parsed.GetValue(report), token));
        return command;
    }

    /// <summary>Loads both captures, compares them, writes the report and prints the summary.</summary>
    /// <param name="accepted">The accepted capture's PNG.</param>
    /// <param name="candidate">The candidate capture's PNG.</param>
    /// <param name="report">A new report destination, or null for none.</param>
    /// <param name="token">Cancels reading and writing.</param>
    /// <returns>The exit code (see the constants).</returns>
    internal static async Task<int> ExecuteAsync(string accepted, string candidate, string? report,
        CancellationToken token)
    {
        try
        {
            var reportPath = string.IsNullOrWhiteSpace(report) ? null : Path.GetFullPath(report);
            if (reportPath is not null && (File.Exists(reportPath) || Directory.Exists(reportPath)))
            {
                await Console.Error.WriteLineAsync("The report destination already exists: " + reportPath)
                    .ConfigureAwait(false);
                return ErrorExitCode;
            }

            var acceptedImage = await ClassicCaptureImage.LoadAsync(accepted, token).ConfigureAwait(false);
            var candidateImage = await ClassicCaptureImage.LoadAsync(candidate, token).ConfigureAwait(false);
            var comparison = ClassicCaptureComparer.Compare(acceptedImage, candidateImage,
                ClassicCaptureTolerance.Gate);
            if (reportPath is not null)
            {
                var bytes = ClassicCaptureComparisonReport.Write(comparison);
                using var stream = new MemoryStream(bytes, writable: false);
                await StagedStreamExport.WriteAsync(stream, reportPath, bytes.Length, overwrite: false,
                    cancellationToken: token).ConfigureAwait(false);
            }

            Console.WriteLine(ClassicCaptureComparisonReport.Summarize(comparison));
            if (reportPath is not null) Console.WriteLine(reportPath);
            return comparison.Verdict switch
            {
                ClassicCaptureVerdict.Pass => PassExitCode,
                ClassicCaptureVerdict.Fail => FailExitCode,
                _ => RefusedExitCode
            };
        }
        catch (OperationCanceledException)
        {
            await Console.Error.WriteLineAsync("The capture comparison was canceled.").ConfigureAwait(false);
            return CanceledExitCode;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or
                                              UnauthorizedAccessException or ArgumentException)
        {
            await Console.Error.WriteLineAsync(exception.Message).ConfigureAwait(false);
            return ErrorExitCode;
        }
    }
}
