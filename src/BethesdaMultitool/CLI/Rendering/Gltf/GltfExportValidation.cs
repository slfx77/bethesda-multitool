using System.ComponentModel;
using System.Globalization;
using Slfx77.Multitool.Media.Validation;

namespace BethesdaMultitool.CLI.Rendering.Gltf;

/// <summary>
///     Checks exported GLBs through Shared's <see cref="KhronosGltfValidator" /> (its locator, its runner and its strict
///     report parser) and holds only what Shared leaves to callers: BMT's policy and the words BMT prints.
/// </summary>
/// <remarks>
///     There is no search, process code, temporary file or JSON here; Shared does all of that. Warnings fail like errors
///     (<see cref="Policy" />). A lookup that is not <see cref="GltfValidatorLookupStatus.Found" /> is reported as not
///     validated and never runs anything. An empty or malformed report, a run that returns no report, and a run past
///     <see cref="ValidationDeadline" /> are failures, never a pass. The old BMT runner (GltfValidatorRunner and the
///     GLTF_VALIDATOR_EXE variable) is gone.
/// </remarks>
internal static class GltfExportValidation
{
    /// <summary>BMT's rule: errors and warnings both fail an export, as they did before Shared's validator.</summary>
    internal const GltfValidationPolicy Policy = GltfValidationPolicy.ErrorsAndWarningsFail;

    /// <summary>The Shared restore command as seen from a BMT checkout (Shared names it from its own root).</summary>
    internal const string BmtRestoreCommand =
        "python shared/Multitool.Shared/tools/vendor/gltf-validator/gltf_validator_tool.py restore";

    /// <summary>The words that open every not-validated summary; call sites append them to an OK line.</summary>
    internal const string NotValidatedText = "not validated";

    /// <summary>The words that open every failed summary.</summary>
    internal const string ValidationFailedText = "validation failed";

    /// <summary>The words that say the validator stopped listing issues at its limit.</summary>
    internal const string TruncatedText = "the report was truncated";

    /// <summary>How many error or warning messages a failure names before saying how many more there are.</summary>
    private const int MessagesShown = 3;

    /// <summary>The time one validation may take before it is stopped. A choice to end a hang, not a measurement.</summary>
    internal static readonly TimeSpan ValidationDeadline = TimeSpan.FromMinutes(5);

    /// <summary>Finds the validator once for a command run, through Shared's locator with its default search.</summary>
    /// <param name="cancellationToken">Cancels version probes and hashing.</param>
    /// <returns>The lookup; any status other than Found means exports are not validated.</returns>
    internal static GltfValidatorLookup Locate(CancellationToken cancellationToken)
    {
        return KhronosGltfValidator.LocateAsync(null, cancellationToken).GetAwaiter().GetResult();
    }

    /// <summary>Validates one written GLB file.</summary>
    /// <param name="lookup">The command's lookup from <see cref="Locate" />.</param>
    /// <param name="glbPath">The GLB on disk; it is never opened here and stays on disk whatever the outcome.</param>
    /// <param name="cancellationToken">The caller's cancellation; a cancel propagates and is never an outcome.</param>
    /// <returns>The outcome with its words.</returns>
    internal static GltfExportValidationOutcome Validate(GltfValidatorLookup lookup, string glbPath,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(glbPath);
        return Run(lookup, (location, token) => KhronosGltfValidator.ValidateFileAsync(location, glbPath, token),
            cancellationToken);
    }

    /// <summary>Validates encoded GLB bytes; Shared stages them as a private temporary file and removes it.</summary>
    /// <param name="lookup">The caller's lookup from <see cref="Locate" />.</param>
    /// <param name="glb">The encoded GLB.</param>
    /// <param name="cancellationToken">The caller's cancellation; a cancel propagates and is never an outcome.</param>
    /// <returns>The outcome with its words.</returns>
    /// <remarks>
    ///     Known limitation: when Shared's staging cleanup fails after a completed run, Shared throws the cleanup
    ///     IOException or UnauthorizedAccessException in place of the parsed report, so this overload reports NoResult
    ///     ("no result was returned") although a report existed. Only tests use this overload; the export commands use
    ///     the file overload, which stages nothing.
    /// </remarks>
    internal static GltfExportValidationOutcome Validate(GltfValidatorLookup lookup, ReadOnlyMemory<byte> glb,
        CancellationToken cancellationToken)
    {
        return Run(lookup, (location, token) => KhronosGltfValidator.ValidateBytesAsync(location, glb, token),
            cancellationToken);
    }

    /// <summary>
    ///     Returns NotValidated for every lookup that is not Found before anything else; otherwise runs
    ///     <paramref name="validate" /> under a linked deadline and maps its report or its failure.
    /// </summary>
    /// <param name="lookup">The lookup.</param>
    /// <param name="validate">The Shared call; it is invoked only for a Found lookup.</param>
    /// <param name="cancellationToken">The caller's cancellation.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentException">A Found lookup carries no location, or Shared refused an argument.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled.</exception>
    /// <remarks>
    ///     Shared's ValidateFileAsync and ValidateBytesAsync are async methods, so every exception they raise, the early
    ///     argument and missing-file checks included, comes back through the task; GetAwaiter().GetResult() rethrows it
    ///     unwrapped, exactly as a synchronous throw from <paramref name="validate" /> would surface. Internal (not
    ///     private) so tests can prove with a fake call that nothing runs for a non-Found lookup.
    /// </remarks>
    internal static GltfExportValidationOutcome Run(GltfValidatorLookup lookup,
        Func<GltfValidatorLocation, CancellationToken, Task<GltfValidationReport>> validate,
        CancellationToken cancellationToken)
    {
        return Run(lookup, validate, ValidationDeadline, cancellationToken);
    }

    /// <summary>As the overload above, with the deadline given; tests pass a short one to see it end a run.</summary>
    /// <param name="lookup">The lookup.</param>
    /// <param name="validate">The Shared call; it is invoked only for a Found lookup.</param>
    /// <param name="validationDeadline">How long the run may take before the deadline cancels it.</param>
    /// <param name="cancellationToken">The caller's cancellation.</param>
    /// <returns>The outcome.</returns>
    internal static GltfExportValidationOutcome Run(GltfValidatorLookup lookup,
        Func<GltfValidatorLocation, CancellationToken, Task<GltfValidationReport>> validate,
        TimeSpan validationDeadline, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        ArgumentNullException.ThrowIfNull(validate);
        if (lookup.Status != GltfValidatorLookupStatus.Found)
        {
            return NotValidated(lookup);
        }

        var location = lookup.Location
                       ?? throw new ArgumentException("A found validator lookup carries no location.", nameof(lookup));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(validationDeadline);
        try
        {
            return FromReport(validate(location, deadline.Token).GetAwaiter().GetResult());
        }
        catch (Exception error) when (IsValidationFailure(error, cancellationToken.IsCancellationRequested))
        {
            return FromFailure(error, validationDeadline);
        }
    }

    /// <summary>Maps a parsed report by <see cref="Policy" /> alone: Validated when it passes, else Failed.</summary>
    /// <param name="report">The strictly parsed report.</param>
    /// <returns>The outcome; it never reads the exit code or the message list to decide.</returns>
    internal static GltfExportValidationOutcome FromReport(GltfValidationReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (report.Passes(Policy))
        {
            var summary = string.Create(CultureInfo.InvariantCulture,
                $"validated: errors {report.NumErrors}, warnings {report.NumWarnings}, infos {report.NumInfos}, hints {report.NumHints}");
            if (report.Truncated)
            {
                // The counts cover only the listed messages, so the line a user sees must say the list was cut short.
                summary += "; " + TruncatedText;
            }

            var detail = report.Truncated
                ? $"glTF Validator {report.ValidatorVersion}; the report was truncated"
                : $"glTF Validator {report.ValidatorVersion}";
            return new GltfExportValidationOutcome(GltfExportValidationKind.Validated, summary, detail, report);
        }

        var failed = string.Create(CultureInfo.InvariantCulture,
            $"{ValidationFailedText}: errors {report.NumErrors}, warnings {report.NumWarnings}");
        if (report.NumErrors == 0 && report.NumWarnings > 0)
        {
            failed += " (warnings count as failures)";
        }

        return new GltfExportValidationOutcome(GltfExportValidationKind.Failed, failed, FailureDetail(report), report);
    }

    /// <summary>Words for a lookup that found no usable validator.</summary>
    /// <param name="lookup">A lookup whose status is not Found.</param>
    /// <returns>A NotValidated outcome: the status words, Shared's problem, and the restore command from BMT's root.</returns>
    /// <exception cref="ArgumentException">The lookup is Found.</exception>
    internal static GltfExportValidationOutcome NotValidated(GltfValidatorLookup lookup)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        if (lookup.Status == GltfValidatorLookupStatus.Found)
        {
            throw new ArgumentException("A found validator lookup is not a not-validated outcome.", nameof(lookup));
        }

        var parts = new List<string>(2);
        if (!string.IsNullOrWhiteSpace(lookup.Problem))
        {
            parts.Add(lookup.Problem);
        }

        // Only these two Shared problem texts quote the restore command, which is relative to the Shared root.
        if (lookup.Status is GltfValidatorLookupStatus.NotFound or GltfValidatorLookupStatus.PayloadInvalid)
        {
            parts.Add("from a BMT checkout: " + BmtRestoreCommand);
        }

        var status = string.Create(CultureInfo.InvariantCulture, $"(lookup status {lookup.Status})");
        var detail = parts.Count == 0 ? status : string.Join("; ", parts) + " " + status;
        return new GltfExportValidationOutcome(GltfExportValidationKind.NotValidated,
            NotValidatedText + ": " + Words(lookup.Status), detail, null);
    }

    /// <summary>
    ///     Says whether an exception from a validation run is an outcome. A caller's own cancel and programming errors
    ///     (ArgumentException among them) are not, and propagate.
    /// </summary>
    /// <param name="error">The exception.</param>
    /// <param name="callerCanceled">Whether the CALLER's token (not the deadline's) is canceled.</param>
    /// <returns>True for the exceptions that mean no usable report, and for a cancel the caller did not ask for.</returns>
    internal static bool IsValidationFailure(Exception error, bool callerCanceled)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error switch
        {
            OperationCanceledException => !callerCanceled,
            InvalidDataException or Win32Exception or InvalidOperationException or TimeoutException or IOException
                or UnauthorizedAccessException => true,
            _ => false
        };
    }

    /// <summary>Maps a validation failure: InvalidDataException first, then a cancel (the deadline), else no result.</summary>
    /// <param name="error">An exception <see cref="IsValidationFailure" /> accepted.</param>
    /// <param name="deadline">The deadline the run had, named in the timeout words.</param>
    /// <returns>A ReportUnusable, TimedOut or NoResult outcome.</returns>
    internal static GltfExportValidationOutcome FromFailure(Exception error, TimeSpan deadline)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (error is InvalidDataException)
        {
            return new GltfExportValidationOutcome(GltfExportValidationKind.ReportUnusable,
                ValidationFailedText + ": no usable report", error.Message, null);
        }

        if (error is OperationCanceledException)
        {
            var minutes = deadline.TotalMinutes.ToString("0.#", CultureInfo.InvariantCulture);
            return new GltfExportValidationOutcome(GltfExportValidationKind.TimedOut,
                $"{ValidationFailedText}: the validator did not finish in {minutes} minutes",
                $"The validator was stopped after {minutes} minutes.", null);
        }

        return new GltfExportValidationOutcome(GltfExportValidationKind.NoResult,
            ValidationFailedText + ": no result was returned", error.Message, null);
    }

    /// <summary>The line a command prints once when the lookup is Found.</summary>
    /// <param name="location">The located validator.</param>
    /// <returns><c>validator: glTF Validator {Version}, {source words}</c>.</returns>
    internal static string ValidatorLine(GltfValidatorLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);
        return $"validator: glTF Validator {location.Version}, {SourceWords(location.Source)}";
    }

    /// <summary>Renders one message with its JSON pointer, else its byte offset, else neither.</summary>
    /// <param name="message">The message.</param>
    /// <returns><c>{Code} at {Pointer}: {Message}</c>, <c>{Code} at byte {Offset}: {Message}</c> or <c>{Code}: {Message}</c>.</returns>
    internal static string Describe(GltfValidationMessage message)
    {
        if (message.Pointer is not null)
        {
            return $"{message.Code} at {message.Pointer}: {message.Message}";
        }

        if (message.Offset is { } offset)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{message.Code} at byte {offset}: {message.Message}");
        }

        return $"{message.Code}: {message.Message}";
    }

    /// <summary>The text of a failure line: the summary, the detail when there is one, and the kept GLB.</summary>
    /// <param name="outcome">The outcome.</param>
    /// <param name="glbName">The GLB's name or path as the command shows it.</param>
    /// <returns><c>{Summary}. {Detail} (GLB kept: {glbName})</c>, or <c>{Summary}. (GLB kept: {glbName})</c> without a detail.</returns>
    internal static string FailureText(GltfExportValidationOutcome outcome, string glbName)
    {
        ArgumentNullException.ThrowIfNull(outcome);
        return string.IsNullOrEmpty(outcome.Detail)
            ? $"{outcome.Summary}. (GLB kept: {glbName})"
            : $"{outcome.Summary}. {outcome.Detail} (GLB kept: {glbName})";
    }

    /// <summary>The first three error or warning messages, how many more there are, and whether the report was truncated.</summary>
    /// <param name="report">A report that fails the policy.</param>
    /// <returns>The parts joined by <c> | </c>, or null when there is none.</returns>
    private static string? FailureDetail(GltfValidationReport report)
    {
        var issues = report.Messages
            .Where(message => message.Severity is GltfValidationSeverity.Error or GltfValidationSeverity.Warning)
            .ToList();
        var parts = issues.Take(MessagesShown).Select(Describe).ToList();
        if (issues.Count > MessagesShown)
        {
            parts.Add(string.Create(CultureInfo.InvariantCulture, $"and {issues.Count - MessagesShown} more"));
        }

        if (report.Truncated)
        {
            parts.Add("the report was truncated");
        }

        return parts.Count == 0 ? null : string.Join(" | ", parts);
    }

    /// <summary>The words for a lookup status that is not Found.</summary>
    /// <param name="status">The status.</param>
    /// <returns>Short words; a status Shared adds later gets the fallback words naming it.</returns>
    private static string Words(GltfValidatorLookupStatus status)
    {
        return status switch
        {
            GltfValidatorLookupStatus.NotFound => "no validator found",
            GltfValidatorLookupStatus.OverrideInvalid => "the validator override is invalid",
            GltfValidatorLookupStatus.PayloadInvalid => "the restored validator does not match its pin",
            GltfValidatorLookupStatus.VersionMismatch => "the validator is the wrong version",
            GltfValidatorLookupStatus.UnsupportedPlatform => "no validator for this platform",
            GltfValidatorLookupStatus.ProbeFailed => "the validator could not be checked",
            _ => string.Create(CultureInfo.InvariantCulture, $"the validator lookup ended with {status}")
        };
    }

    /// <summary>The words for the search step that supplied the validator.</summary>
    /// <param name="source">The source.</param>
    /// <returns>Short words; a source Shared adds later is named by its value.</returns>
    private static string SourceWords(GltfValidatorSource source)
    {
        return source switch
        {
            GltfValidatorSource.Explicit => "given path",
            GltfValidatorSource.Environment => "from MULTITOOL_GLTF_VALIDATOR",
            GltfValidatorSource.UserPayload => "restored copy",
            GltfValidatorSource.Legacy => "legacy path",
            GltfValidatorSource.SearchPath => "from PATH",
            _ => source.ToString()
        };
    }
}
