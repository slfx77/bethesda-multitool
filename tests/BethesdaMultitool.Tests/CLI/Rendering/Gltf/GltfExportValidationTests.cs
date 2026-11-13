using System.ComponentModel;
using System.Globalization;
using System.Text;
using BethesdaMultitool.CLI.Rendering.Gltf;
using Slfx77.Multitool.Media.Validation;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Rendering.Gltf;

/// <summary>
///     The BMT adapter over Shared's Khronos glTF validator: the policy (warnings fail), the words each outcome prints,
///     and the rule that a missing validator, an unusable report, no result or a timeout is never read as a pass.
///     Synthetic and deterministic: no process starts and no file or folder is created (two tests only NAME absent
///     temporary paths). Report fixtures use made-up issue codes, so no test claims a real Khronos severity. Every
///     expected string was walked by hand over GltfExportValidation.cs and the Shared Validation sources at db0501ce.
/// </summary>
public sealed class GltfExportValidationTests
{
    private const string Version = "2.0.0-dev.3.10";

    private const string BmtRestore =
        "python shared/Multitool.Shared/tools/vendor/gltf-validator/gltf_validator_tool.py restore";

    private static readonly TimeSpan FiveMinutes = TimeSpan.FromMinutes(5);

    private static readonly string AbsentValidator =
        Path.Combine(Path.GetTempPath(), "bmt-no-validator", "gltf_validator.exe");

    private static readonly byte[] NotAGlb = [1, 2, 3];

    private static readonly string[] Probed = ["Environment MULTITOOL_GLTF_VALIDATOR: unset"];

    // Catches: a policy of ErrorsFail (the same report with one warning would pass) and a summary that drops a count.
    [Fact]
    public void Validated_ShowsAllFourCounts()
    {
        var report = Report(0, 0, 0, 2, 1, false,
            Info("TEST_INFO_A"), Info("TEST_INFO_B"), Message("TEST_HINT_A", GltfValidationSeverity.Hint, "hinted"));

        var outcome = GltfExportValidation.FromReport(report);

        Assert.Equal(GltfExportValidationKind.Validated, outcome.Kind);
        Assert.Equal("validated: errors 0, warnings 0, infos 2, hints 1", outcome.Summary);
        Assert.Equal("glTF Validator 2.0.0-dev.3.10", outcome.Detail);
        Assert.False(outcome.ExportFails);
        Assert.Same(report, outcome.Report);

        // Near miss: one warning more fails under BMT's policy.
        var warned = Report(0, 0, 1, 2, 1, false,
            Info("TEST_INFO_A"), Info("TEST_INFO_B"), Message("TEST_HINT_A", GltfValidationSeverity.Hint, "hinted"),
            Message("TEST_WARNING_A", GltfValidationSeverity.Warning, "warned"));
        Assert.Equal(GltfExportValidationKind.Failed, GltfExportValidation.FromReport(warned).Kind);
    }

    // Catches: truncation dropped from the words, truncation kept only in the Detail (the OK lines print the Summary
    // alone, so a user would read a plain pass), or truncation failing a report (Shared: it never fails a policy).
    [Fact]
    public void Validated_Truncated_SaysSo()
    {
        var truncated = GltfExportValidation.FromReport(Report(0, 0, 0, 2, 1, true,
            Info("TEST_INFO_A"), Info("TEST_INFO_B"), Message("TEST_HINT_A", GltfValidationSeverity.Hint, "hinted")));

        Assert.Equal(GltfExportValidationKind.Validated, truncated.Kind);
        Assert.Equal("validated: errors 0, warnings 0, infos 2, hints 1; the report was truncated", truncated.Summary);
        Assert.Equal("glTF Validator 2.0.0-dev.3.10; the report was truncated", truncated.Detail);
        Assert.False(truncated.ExportFails);

        // Near miss: an untruncated report says nothing about truncation.
        var whole = GltfExportValidation.FromReport(Report(0, 0, 0, 0, 0, false));
        Assert.Equal("validated: errors 0, warnings 0, infos 0, hints 0", whole.Summary);
        Assert.Equal("glTF Validator 2.0.0-dev.3.10", whole.Detail);
    }

    // Catches: deciding from the message list instead of the report's counts and exit code (Passes).
    [Fact]
    public void Errors_FailWithFirstMessages()
    {
        var outcome = GltfExportValidation.FromReport(ErrorReport());

        Assert.Equal(GltfExportValidationKind.Failed, outcome.Kind);
        Assert.Equal("validation failed: errors 2, warnings 0", outcome.Summary);
        Assert.Equal("TEST_ERROR_A at /accessors/0: first | TEST_ERROR_B at byte 1234: second", outcome.Detail);
        Assert.True(outcome.ExportFails);

        // Near miss: the same messages under counts 0 and exit 0 pass, so the decision follows the report.
        var sameMessages = Report(0, 0, 0, 0, 0, false, ErrorReport().Messages.ToArray());
        Assert.Equal(GltfExportValidationKind.Validated, GltfExportValidation.FromReport(sameMessages).Kind);

        // Near miss: a nonzero exit code with zero counts fails (Shared's Passes requires ExitCode == 0). Catches an
        // adapter that decides by NumErrors == 0 && NumWarnings == 0 and ignores the exit code. Hand walk: Passes is
        // false; the summary has no warnings suffix (NumWarnings is 0); FailureDetail finds no message and no
        // truncation, so the Detail is null.
        var exitOnly = GltfExportValidation.FromReport(Report(1, 0, 0, 0, 0, false));
        Assert.Equal(GltfExportValidationKind.Failed, exitOnly.Kind);
        Assert.Equal("validation failed: errors 0, warnings 0", exitOnly.Summary);
        Assert.Null(exitOnly.Detail);
        Assert.True(exitOnly.ExportFails);
    }

    // Catches: listing every message, counting infos among the "first three", or a wrong "more" count.
    [Fact]
    public void Errors_MoreThanThree_SaysHowManyMore()
    {
        var five = GltfExportValidation.FromReport(Report(1, 5, 0, 1, 0, false,
            Info("TEST_INFO_A"),
            Message("TEST_ERROR_A", GltfValidationSeverity.Error, "one"),
            Message("TEST_ERROR_B", GltfValidationSeverity.Error, "two"),
            Message("TEST_ERROR_C", GltfValidationSeverity.Error, "three"),
            Message("TEST_ERROR_D", GltfValidationSeverity.Error, "four"),
            Message("TEST_ERROR_E", GltfValidationSeverity.Error, "five")));

        Assert.Equal("TEST_ERROR_A: one | TEST_ERROR_B: two | TEST_ERROR_C: three | and 2 more", five.Detail);

        // Near miss: three errors name all three and say nothing more.
        var three = GltfExportValidation.FromReport(Report(1, 3, 0, 0, 0, false,
            Message("TEST_ERROR_A", GltfValidationSeverity.Error, "one"),
            Message("TEST_ERROR_B", GltfValidationSeverity.Error, "two"),
            Message("TEST_ERROR_C", GltfValidationSeverity.Error, "three")));
        Assert.Equal("TEST_ERROR_A: one | TEST_ERROR_B: two | TEST_ERROR_C: three", three.Detail);
    }

    // Catches: a warnings-only report passing (policy ErrorsFail), or failing without saying why.
    [Fact]
    public void WarningsOnly_FailAndSaySo()
    {
        var report = Report(0, 0, 1, 0, 0, false,
            Message("TEST_WARNING_A", GltfValidationSeverity.Warning, "warned", "/meshes/0"));

        var outcome = GltfExportValidation.FromReport(report);

        Assert.Equal(GltfExportValidationKind.Failed, outcome.Kind);
        Assert.Equal("validation failed: errors 0, warnings 1 (warnings count as failures)", outcome.Summary);
        Assert.Equal("TEST_WARNING_A at /meshes/0: warned", outcome.Detail);
        Assert.True(outcome.ExportFails);

        // Control: Shared's ErrorsFail passes this report, so BMT's own policy is what fails it.
        Assert.True(report.Passes(GltfValidationPolicy.ErrorsFail));
        Assert.Equal(GltfValidationPolicy.ErrorsAndWarningsFail, GltfExportValidation.Policy);
    }

    // Catches: "not found" rendered as validated, the BMT restore sentence added where Shared names no restore command,
    // and a summary that shows the status identifier instead of words.
    [Theory]
    [InlineData(GltfValidatorLookupStatus.NotFound, "NotFound", "no validator found", true)]
    [InlineData(GltfValidatorLookupStatus.OverrideInvalid, "OverrideInvalid", "the validator override is invalid", false)]
    [InlineData(GltfValidatorLookupStatus.PayloadInvalid, "PayloadInvalid", "the restored validator does not match its pin", true)]
    [InlineData(GltfValidatorLookupStatus.VersionMismatch, "VersionMismatch", "the validator is the wrong version", false)]
    [InlineData(GltfValidatorLookupStatus.UnsupportedPlatform, "UnsupportedPlatform", "no validator for this platform", false)]
    [InlineData(GltfValidatorLookupStatus.ProbeFailed, "ProbeFailed", "the validator could not be checked", false)]
    public void NotValidated_EachStatusHasWords(GltfValidatorLookupStatus status, string statusName, string words,
        bool namesRestore)
    {
        var outcome = GltfExportValidation.NotValidated(Lookup(status, null, "problem text"));

        Assert.Equal(GltfExportValidationKind.NotValidated, outcome.Kind);
        Assert.Equal("not validated: " + words, outcome.Summary);
        var expectedDetail = namesRestore
            ? "problem text; from a BMT checkout: " + BmtRestore + " (lookup status " + statusName + ")"
            : "problem text (lookup status " + statusName + ")";
        Assert.Equal(expectedDetail, outcome.Detail);
        Assert.False(outcome.ExportFails);
        Assert.Null(outcome.Report);

        Assert.StartsWith("not validated: ", outcome.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain("errors 0", outcome.Summary, StringComparison.Ordinal);
        Assert.DoesNotContain(statusName, outcome.Summary, StringComparison.Ordinal);
        if (!namesRestore)
        {
            Assert.DoesNotContain("from a BMT checkout", outcome.Detail, StringComparison.Ordinal);
        }
    }

    // Catches: a leading "; " when Shared gives no problem text, or a lost status when nothing else is said.
    [Fact]
    public void NotValidated_NullProblem()
    {
        var notFound = GltfExportValidation.NotValidated(Lookup(GltfValidatorLookupStatus.NotFound, null, null));
        Assert.Equal("from a BMT checkout: " + BmtRestore + " (lookup status NotFound)", notFound.Detail);

        // Near miss: with no part present, only the status remains.
        var probeFailed = GltfExportValidation.NotValidated(Lookup(GltfValidatorLookupStatus.ProbeFailed, null, null));
        Assert.Equal("(lookup status ProbeFailed)", probeFailed.Detail);
    }

    // Tripwire: fails when a Shared pin bump adds a lookup status, so its words get chosen (not a regression).
    [Fact]
    public void NotValidated_EveryCurrentStatusIsNamed()
    {
        foreach (var status in Enum.GetValues<GltfValidatorLookupStatus>())
        {
            if (status == GltfValidatorLookupStatus.Found)
            {
                continue;
            }

            var summary = GltfExportValidation.NotValidated(Lookup(status, null, "p")).Summary;
            Assert.DoesNotContain("the validator lookup ended with", summary, StringComparison.Ordinal);
        }

        // Near miss: a value Shared does not define gets the fallback words naming it.
        var unknown = GltfExportValidation.NotValidated(Lookup((GltfValidatorLookupStatus)99, null, "p"));
        Assert.Equal("not validated: the validator lookup ended with 99", unknown.Summary);
        Assert.Equal("p (lookup status 99)", unknown.Detail);
    }

    // Catches: a Found lookup silently reported as not validated.
    [Fact]
    public void NotValidated_RejectsFound()
    {
        var found = Lookup(GltfValidatorLookupStatus.Found, Location(GltfValidatorSource.UserPayload), null);

        Assert.Throws<ArgumentException>(() => GltfExportValidation.NotValidated(found));
    }

    // Catches: an adapter that checks "Location is not null" instead of the status; it would try to run the absent
    // validator and give NoResult. VersionMismatch is the one non-Found status Shared gives a Location.
    [Fact]
    public void Validate_VersionMismatchWithLocation_RunsNothing()
    {
        var lookup = Lookup(GltfValidatorLookupStatus.VersionMismatch, Location(GltfValidatorSource.SearchPath),
            "problem text");

        var outcome = GltfExportValidation.Validate(lookup, "x.glb", TestContext.Current.CancellationToken);

        Assert.Equal(GltfExportValidationKind.NotValidated, outcome.Kind);
        Assert.Equal("not validated: the validator is the wrong version", outcome.Summary);
    }

    // Catches: the bytes overload reaching Shared's staging (which creates a temporary folder) without a validator.
    // The folder itself is not counted here (other processes share the temporary directory); test 24 proves with a
    // fake call that nothing is invoked for any non-Found status.
    [Fact]
    public void ValidateBytes_NotFound_RunsNothing()
    {
        var notFound = GltfExportValidation.Validate(Lookup(GltfValidatorLookupStatus.NotFound, null, "problem text"),
            NotAGlb, TestContext.Current.CancellationToken);
        Assert.Equal(GltfExportValidationKind.NotValidated, notFound.Kind);
        Assert.Equal("not validated: no validator found", notFound.Summary);

        // Near miss: a VersionMismatch lookup that carries a Location is not run either.
        var mismatch = GltfExportValidation.Validate(
            Lookup(GltfValidatorLookupStatus.VersionMismatch, Location(GltfValidatorSource.SearchPath), "problem text"),
            NotAGlb, TestContext.Current.CancellationToken);
        Assert.Equal(GltfExportValidationKind.NotValidated, mismatch.Kind);
    }

    // Catches: a missing asset escaping as an exception, or mapped to NotValidated. Shared checks the asset before it
    // starts anything (KhronosGltfValidator.ValidateFileAsync), so no process starts.
    [Fact]
    public void Validate_FoundButAssetMissing_NoResult()
    {
        var lookup = Lookup(GltfValidatorLookupStatus.Found, Location(GltfValidatorSource.UserPayload), null);
        var asset = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".glb");

        var outcome = GltfExportValidation.Validate(lookup, asset, TestContext.Current.CancellationToken);

        Assert.Equal(GltfExportValidationKind.NoResult, outcome.Kind);
        Assert.Equal("validation failed: no result was returned", outcome.Summary);
        Assert.Equal("The glTF asset to validate does not exist.", outcome.Detail);
        Assert.True(outcome.ExportFails);
        Assert.Null(outcome.Report);
    }

    // Catches the old runner's "empty report rendered as zero issues" (it returned zero counts for empty stdout).
    // Message copied from GltfValidationReportParser.Parse: "The glTF Validator exited with code {exitCode} without
    // printing a report.{Diagnostic(standardError)}", and Diagnostic("") is empty.
    [Fact]
    public void EmptyReport_IsUnusable_NotZeroIssues()
    {
        var outcome = Unusable(string.Empty, 0, string.Empty);

        Assert.Equal(GltfExportValidationKind.ReportUnusable, outcome.Kind);
        Assert.NotEqual(GltfExportValidationKind.Validated, outcome.Kind);
        Assert.Equal("validation failed: no usable report", outcome.Summary);
        Assert.Equal("The glTF Validator exited with code 0 without printing a report.", outcome.Detail);
        Assert.True(outcome.ExportFails);
    }

    // Catches the old runner's pass on a report with no "issues" object. Message copied from GltfValidatorJson.Required
    // ("{context} is missing '{name}'.", context "The glTF Validator report") wrapped by the parser with
    // " (validator exit code {exitCode})".
    [Fact]
    public void MissingIssues_IsUnusable()
    {
        var outcome = Unusable("{\"validatorVersion\":\"2.0.0-dev.3.10\"}", 0, string.Empty);

        Assert.Equal(GltfExportValidationKind.ReportUnusable, outcome.Kind);
        Assert.Equal("The glTF Validator report is missing 'issues'. (validator exit code 0)", outcome.Detail);
    }

    // Catches: malformed JSON read as a pass. GltfValidatorJson.Parse wraps the JsonException as
    // "{context} is not well-formed JSON: {error.Message}"; the System.Text.Json text is not pinned.
    [Fact]
    public void MalformedJson_IsUnusable()
    {
        var outcome = Unusable("{", 0, string.Empty);

        Assert.Equal(GltfExportValidationKind.ReportUnusable, outcome.Kind);
        Assert.StartsWith("The glTF Validator report is not well-formed JSON: ", outcome.Detail, StringComparison.Ordinal);
        Assert.EndsWith(" (validator exit code 0)", outcome.Detail, StringComparison.Ordinal);
    }

    // Catches: trusting the counters over the message list. Message copied from GltfValidationReportParser.ParseDocument.
    [Fact]
    public void CountsDisagree_IsUnusable()
    {
        var outcome = Unusable(
            "{\"validatorVersion\":\"2.0.0-dev.3.10\",\"issues\":{\"numErrors\":1,\"numWarnings\":0,\"numInfos\":0," +
            "\"numHints\":0,\"messages\":[],\"truncated\":false}}", 1, string.Empty);

        Assert.Equal(GltfExportValidationKind.ReportUnusable, outcome.Kind);
        Assert.Equal(
            "The glTF Validator report counts 1/0/0/0 errors/warnings/infos/hints but lists 0/0/0/0 messages. " +
            "(validator exit code 1)", outcome.Detail);
    }

    // Pins the stated deviation D11: a crash that printed nothing reads "no usable report", with its exit code and
    // stderr in the detail. Shared formats the exit code with the current culture, so the culture is fixed here.
    [Fact]
    public void CrashWithoutReport_IsUnusable_WithExitCode()
    {
        var culture = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        try
        {
            var outcome = Unusable(string.Empty, -1073741819, "boom");

            Assert.Equal(GltfExportValidationKind.ReportUnusable, outcome.Kind);
            Assert.Equal(
                "The glTF Validator exited with code -1073741819 without printing a report. Validator stderr: boom",
                outcome.Detail);
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
    }

    // Control for the five tests above: a complete report goes through the same ParseReport and FromReport and
    // validates, so each of them fails for its own defect.
    [Fact]
    public void ValidMinimalReport_Validates()
    {
        var report = KhronosGltfValidator.ParseReport(Encoding.UTF8.GetBytes(
            "{\"validatorVersion\":\"2.0.0-dev.3.10\",\"issues\":{\"numErrors\":0,\"numWarnings\":0,\"numInfos\":0," +
            "\"numHints\":0,\"messages\":[],\"truncated\":false}}"), 0, string.Empty);

        var outcome = GltfExportValidation.FromReport(report);

        Assert.Equal(GltfExportValidationKind.Validated, outcome.Kind);
        Assert.Equal("validated: errors 0, warnings 0, infos 0, hints 0", outcome.Summary);
        Assert.Equal("glTF Validator 2.0.0-dev.3.10", outcome.Detail);
    }

    // Catches: "did not run" words (false after a timeout or a cleanup failure), or a cause dropped from the detail.
    [Fact]
    public void NoResult_WordsHoldForEveryCause()
    {
        Exception[] causes =
        [
            new Win32Exception(2, "not found"),
            new TimeoutException("late"),
            new IOException("cleanup"),
            new UnauthorizedAccessException("denied"),
            new InvalidOperationException("no start"),
            new FileNotFoundException("missing")
        ];
        foreach (var cause in causes)
        {
            Assert.True(GltfExportValidation.IsValidationFailure(cause, false), cause.GetType().Name);
            var outcome = GltfExportValidation.FromFailure(cause, FiveMinutes);
            Assert.Equal(GltfExportValidationKind.NoResult, outcome.Kind);
            Assert.Equal("validation failed: no result was returned", outcome.Summary);
            Assert.Equal(cause.Message, outcome.Detail);
            Assert.DoesNotContain("did not run", outcome.Summary, StringComparison.Ordinal);
        }
    }

    // Catches: a timeout shown as a pass or as no result, minutes formatted with a culture or rounded, and a user's own
    // cancel shown as a timeout.
    [Fact]
    public void Deadline_TimedOut()
    {
        Assert.Equal(FiveMinutes, GltfExportValidation.ValidationDeadline);

        var outcome = GltfExportValidation.FromFailure(new OperationCanceledException(), FiveMinutes);
        Assert.Equal(GltfExportValidationKind.TimedOut, outcome.Kind);
        Assert.Equal("validation failed: the validator did not finish in 5 minutes", outcome.Summary);
        Assert.Equal("The validator was stopped after 5 minutes.", outcome.Detail);

        // TaskCanceledException is an OperationCanceledException; 90 seconds formats "0.#" as 1.5.
        var fraction = GltfExportValidation.FromFailure(new TaskCanceledException(), TimeSpan.FromSeconds(90));
        Assert.Equal(GltfExportValidationKind.TimedOut, fraction.Kind);
        Assert.Equal("validation failed: the validator did not finish in 1.5 minutes", fraction.Summary);

        // Near miss: the caller's own cancel is not an outcome; the deadline's is.
        Assert.False(GltfExportValidation.IsValidationFailure(new OperationCanceledException(), callerCanceled: true));
        Assert.True(GltfExportValidation.IsValidationFailure(new OperationCanceledException(), callerCanceled: false));
    }

    // Catches: a filter so wide that programming errors (a non-.glb path, a relative validator path) become outcomes.
    [Fact]
    public void ProgrammingErrors_Propagate()
    {
        Assert.False(GltfExportValidation.IsValidationFailure(new ArgumentException("bad"), false));
        Assert.False(GltfExportValidation.IsValidationFailure(new ArgumentNullException("value"), false));

        // Control: a missing asset (an IOException) is an outcome.
        Assert.True(GltfExportValidation.IsValidationFailure(new FileNotFoundException("missing"), false));
    }

    // Catches: a kind that counts the wrong way (NotValidated failing an export, or a failure passing). Internal: its
    // parameter names an internal type (CS0051).
    [Theory]
    [InlineData(GltfExportValidationKind.Validated, false)]
    [InlineData(GltfExportValidationKind.NotValidated, false)]
    [InlineData(GltfExportValidationKind.Failed, true)]
    [InlineData(GltfExportValidationKind.ReportUnusable, true)]
    [InlineData(GltfExportValidationKind.NoResult, true)]
    [InlineData(GltfExportValidationKind.TimedOut, true)]
    internal void ExportFails_PerKind(GltfExportValidationKind kind, bool fails)
    {
        Assert.Equal(fails, new GltfExportValidationOutcome(kind, "summary", null, null).ExportFails);
    }

    // Catches: a failure line that does not name the kept GLB, or a double space when there is no detail.
    [Fact]
    public void FailureText_NamesTheKeptFile()
    {
        var outcome = GltfExportValidation.FromReport(ErrorReport());

        Assert.Equal(
            "validation failed: errors 2, warnings 0. TEST_ERROR_A at /accessors/0: first | " +
            "TEST_ERROR_B at byte 1234: second (GLB kept: a.glb)",
            GltfExportValidation.FailureText(outcome, "a.glb"));

        // Near miss: an empty or null detail leaves one space before the parenthesis.
        var empty = new GltfExportValidationOutcome(GltfExportValidationKind.Failed,
            "validation failed: errors 1, warnings 0", string.Empty, null);
        Assert.Equal("validation failed: errors 1, warnings 0. (GLB kept: a.glb)",
            GltfExportValidation.FailureText(empty, "a.glb"));
        Assert.Equal("validation failed: errors 1, warnings 0. (GLB kept: a.glb)",
            GltfExportValidation.FailureText(empty with { Detail = null }, "a.glb"));
    }

    // Catches: a validator line that hides where the validator came from, or a missing source mapping.
    [Fact]
    public void ValidatorLine_NamesVersionAndSource()
    {
        Assert.Equal("validator: glTF Validator 2.0.0-dev.3.10, restored copy",
            GltfExportValidation.ValidatorLine(Location(GltfValidatorSource.UserPayload)));
        Assert.Equal("validator: glTF Validator 2.0.0-dev.3.10, from MULTITOOL_GLTF_VALIDATOR",
            GltfExportValidation.ValidatorLine(Location(GltfValidatorSource.Environment)));
        Assert.Equal("validator: glTF Validator 2.0.0-dev.3.10, from PATH",
            GltfExportValidation.ValidatorLine(Location(GltfValidatorSource.SearchPath)));
        Assert.Equal("validator: glTF Validator 2.0.0-dev.3.10, given path",
            GltfExportValidation.ValidatorLine(Location(GltfValidatorSource.Explicit)));
        Assert.Equal("validator: glTF Validator 2.0.0-dev.3.10, legacy path",
            GltfExportValidation.ValidatorLine(Location(GltfValidatorSource.Legacy)));

        // Near miss: a source Shared does not define is named by its value.
        Assert.Equal("validator: glTF Validator 2.0.0-dev.3.10, 99",
            GltfExportValidation.ValidatorLine(Location((GltfValidatorSource)99)));
    }

    // Catches: an exception whose message is not the failure line export nif prints, or one that loses the outcome.
    [Fact]
    public void ValidationException_CarriesFailureText()
    {
        var outcome = GltfExportValidation.FromReport(ErrorReport());

        var exception = new GltfExportValidationException(outcome, "a.glb");

        Assert.Equal(
            "validation failed: errors 2, warnings 0. TEST_ERROR_A at /accessors/0: first | " +
            "TEST_ERROR_B at byte 1234: second (GLB kept: a.glb)", exception.Message);
        Assert.IsType<InvalidOperationException>(exception, exactMatch: false);
        Assert.Equal(GltfExportValidationKind.Failed, exception.Outcome.Kind);
        Assert.Equal("a.glb", exception.GlbPath);
    }

    // Catches: any non-Found lookup reaching the Shared call (an adapter testing the Location, or locating again).
    [Fact]
    public void Run_NonFound_NeverInvokesTheValidator()
    {
        foreach (var status in Enum.GetValues<GltfValidatorLookupStatus>())
        {
            if (status == GltfValidatorLookupStatus.Found)
            {
                continue;
            }

            var invoked = false;
            var outcome = GltfExportValidation.Run(
                Lookup(status, Location(GltfValidatorSource.SearchPath), "problem text"),
                (_, _) =>
                {
                    invoked = true;
                    return Task.FromException<GltfValidationReport>(new InvalidOperationException("ran"));
                },
                TestContext.Current.CancellationToken);

            Assert.False(invoked, status.ToString());
            Assert.Equal(GltfExportValidationKind.NotValidated, outcome.Kind);
        }
    }

    // Catches: a catch that swallows the caller's cancel or programming errors, a deadline token that is not linked
    // to the caller's, and a difference between a synchronous throw and a faulted task.
    [Fact]
    public void Run_MapsFailuresAndPropagatesTheCallersCancel()
    {
        var found = Lookup(GltfValidatorLookupStatus.Found, Location(GltfValidatorSource.UserPayload), null);
        var token = TestContext.Current.CancellationToken;

        var passed = GltfExportValidation.Run(found,
            (location, deadline) =>
            {
                Assert.Equal(AbsentValidator, location.ExecutablePath);
                Assert.True(deadline.CanBeCanceled);
                return Task.FromResult(Report(0, 0, 0, 0, 0, false));
            }, token);
        Assert.Equal(GltfExportValidationKind.Validated, passed.Kind);

        var throughTask = GltfExportValidation.Run(found,
            (_, _) => Task.FromException<GltfValidationReport>(new InvalidDataException("bad report")), token);
        Assert.Equal(GltfExportValidationKind.ReportUnusable, throughTask.Kind);
        Assert.Equal("bad report", throughTask.Detail);

        var thrown = GltfExportValidation.Run(found, (_, _) => throw new InvalidDataException("bad report"), token);
        Assert.Equal(GltfExportValidationKind.ReportUnusable, thrown.Kind);

        // A cancel the caller did not ask for is the deadline.
        var timedOut = GltfExportValidation.Run(found,
            (_, _) => Task.FromException<GltfValidationReport>(new OperationCanceledException()), token);
        Assert.Equal(GltfExportValidationKind.TimedOut, timedOut.Kind);

        Assert.Throws<ArgumentException>(() => GltfExportValidation.Run(found,
            (_, _) => Task.FromException<GltfValidationReport>(new ArgumentException("not a .glb")), token));

        Assert.Throws<ArgumentException>(() => GltfExportValidation.Run(
            Lookup(GltfValidatorLookupStatus.Found, null, null),
            (_, _) => Task.FromResult(Report(0, 0, 0, 0, 0, false)), token));

        using var callerCancel = new CancellationTokenSource();
        callerCancel.Cancel();
        Assert.Throws<OperationCanceledException>(() => GltfExportValidation.Run(found,
            (_, deadline) =>
            {
                Assert.True(deadline.IsCancellationRequested);
                return Task.FromException<GltfValidationReport>(new OperationCanceledException(deadline));
            }, callerCancel.Token));
    }

    // Catches the deadline's wiring: a run without CancelAfter, the caller's token passed in place of the deadline's
    // (the fake would wait its 30 seconds and validate), and a filter on the deadline's own token (the timeout's
    // cancel would escape as an exception). Hand walk: the fake waits on the token Run gives it; the 1 ms deadline
    // cancels it, Task.Delay throws TaskCanceledException, the caller's token is not canceled, so the filter accepts
    // it and FromFailure gives TimedOut with 1 ms formatted "0.#" as 0. No process starts.
    [Fact]
    public void Run_DeadlineEndsAWaitingRun()
    {
        var found = Lookup(GltfValidatorLookupStatus.Found, Location(GltfValidatorSource.UserPayload), null);
        var token = TestContext.Current.CancellationToken;

        var outcome = GltfExportValidation.Run(found,
            async (_, deadline) =>
            {
                await Task.Delay(TimeSpan.FromSeconds(30), deadline);
                return Report(0, 0, 0, 0, 0, false);
            }, TimeSpan.FromMilliseconds(1), token);

        Assert.Equal(GltfExportValidationKind.TimedOut, outcome.Kind);
        Assert.Equal("validation failed: the validator did not finish in 0 minutes", outcome.Summary);
        Assert.False(token.IsCancellationRequested);
    }

    private static GltfExportValidationOutcome Unusable(string stdout, int exitCode, string standardError)
    {
        var error = Assert.Throws<InvalidDataException>(() =>
            KhronosGltfValidator.ParseReport(Encoding.UTF8.GetBytes(stdout), exitCode, standardError));
        Assert.True(GltfExportValidation.IsValidationFailure(error, false));
        return GltfExportValidation.FromFailure(error, FiveMinutes);
    }

    private static GltfValidationReport ErrorReport()
    {
        return Report(1, 2, 0, 0, 0, false,
            Message("TEST_ERROR_A", GltfValidationSeverity.Error, "first", "/accessors/0"),
            Message("TEST_ERROR_B", GltfValidationSeverity.Error, "second", null, 1234));
    }

    private static GltfValidationReport Report(int exitCode, int errors, int warnings, int infos, int hints,
        bool truncated, params GltfValidationMessage[] messages)
    {
        return new GltfValidationReport(exitCode, errors, warnings, infos, hints, truncated, messages, Version,
            string.Empty);
    }

    private static GltfValidationMessage Info(string code)
    {
        return Message(code, GltfValidationSeverity.Information, "noted");
    }

    private static GltfValidationMessage Message(string code, GltfValidationSeverity severity, string text,
        string? pointer = null, long? offset = null)
    {
        return new GltfValidationMessage(code, severity, text, pointer, offset);
    }

    private static GltfValidatorLookup Lookup(GltfValidatorLookupStatus status, GltfValidatorLocation? location,
        string? problem)
    {
        return new GltfValidatorLookup(status, location, Probed, problem);
    }

    private static GltfValidatorLocation Location(GltfValidatorSource source)
    {
        return new GltfValidatorLocation(AbsentValidator, source, Version, "ab", true);
    }
}
