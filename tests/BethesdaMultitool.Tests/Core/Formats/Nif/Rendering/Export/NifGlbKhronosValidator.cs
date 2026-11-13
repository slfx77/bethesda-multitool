using BethesdaMultitool.CLI.Rendering.Gltf;
using Slfx77.Multitool.Media.Validation;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Export;

/// <summary>Locates the Khronos glTF validator and validates encoded GLB bytes through the product's own adapter.</summary>
/// <remarks>
///     Tests and the export commands read a report the same way: <see cref="GltfExportValidation" /> locates the
///     validator through Shared's <see cref="KhronosGltfValidator" /> (the <c>MULTITOOL_GLTF_VALIDATOR</c> override, the
///     restored per-user payload, then the PATH), and maps the strictly parsed report by BMT's policy (warnings fail like
///     errors). An empty or malformed report, a run that returns no report and a run past the deadline are failures,
///     never a pass. Shared stages the bytes as a private temporary file and removes it, so this helper starts no
///     process and writes no file of its own. Only a validator that does not exist here (<see cref="MayRunUnvalidated" />)
///     lets a test run unvalidated or skip; any other lookup that is not Found is a broken setup, which fails the test.
/// </remarks>
internal static class NifGlbKhronosValidator
{
    /// <summary>Set to <c>1</c> to make an unavailable validator fail the gate instead of skipping validation.</summary>
    internal const string RequireVariable = "BMT_REQUIRE_GLTF_VALIDATOR";

    /// <summary>Whether this run requires the validator.</summary>
    internal static bool IsRequired =>
        string.Equals(Environment.GetEnvironmentVariable(RequireVariable), "1", StringComparison.Ordinal);

    /// <summary>Finds the validator the way the export commands do (<see cref="GltfExportValidation.Locate" />).</summary>
    /// <param name="cancellationToken">Cancels version probes and hashing.</param>
    /// <returns>The lookup; only <see cref="GltfValidatorLookupStatus.Found" /> carries a validator to run.</returns>
    internal static GltfValidatorLookup Locate(CancellationToken cancellationToken)
    {
        return GltfExportValidation.Locate(cancellationToken);
    }

    /// <summary>
    ///     Whether a lookup means that no validator exists on this machine (NotFound, UnsupportedPlatform), so a test
    ///     may skip or run unvalidated and say why. Every other status that is not Found is a broken setup.
    /// </summary>
    /// <param name="lookup">The lookup from <see cref="Locate" />.</param>
    /// <returns>True for NotFound and UnsupportedPlatform only.</returns>
    internal static bool MayRunUnvalidated(GltfValidatorLookup lookup)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        return lookup.Status is GltfValidatorLookupStatus.NotFound or GltfValidatorLookupStatus.UnsupportedPlatform;
    }

    /// <summary>One line for a test's output or failure message: the status, Shared's problem and what was probed.</summary>
    /// <param name="lookup">The lookup from <see cref="Locate" />.</param>
    /// <returns><c>{Status}: {Problem}; probed: {each probed location joined by " | "}</c>.</returns>
    internal static string Explain(GltfValidatorLookup lookup)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        return $"{lookup.Status}: {lookup.Problem}; probed: {string.Join(" | ", lookup.Probed)}";
    }

    /// <summary>Validates one encoded GLB through <see cref="GltfExportValidation" />, with BMT's policy and words.</summary>
    /// <param name="validator">The lookup from <see cref="Locate" />; a lookup that is not Found runs nothing.</param>
    /// <param name="glb">The encoded GLB; Shared stages it as a private temporary file and removes it.</param>
    /// <param name="cancellationToken">The test's cancellation; a cancel propagates and is never an outcome.</param>
    /// <returns>
    ///     The outcome; <see cref="GltfExportValidationOutcome.Report" /> is set exactly when a usable report came back
    ///     (Validated or Failed), and <see cref="GltfExportValidationOutcome.ExportFails" /> says whether it failed.
    /// </returns>
    internal static GltfExportValidationOutcome Validate(GltfValidatorLookup validator, byte[] glb,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(glb);
        return GltfExportValidation.Validate(validator, glb, cancellationToken);
    }
}
