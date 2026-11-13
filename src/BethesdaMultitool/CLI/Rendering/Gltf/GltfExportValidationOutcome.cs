using Slfx77.Multitool.Media.Validation;

namespace BethesdaMultitool.CLI.Rendering.Gltf;

/// <summary>The outcome of validating one exported GLB, with the words an export command prints for it.</summary>
/// <param name="Kind">How the validation ended.</param>
/// <param name="Summary">The short text for the command's own line.</param>
/// <param name="Detail">The full sentence for the line below it, or null when there is nothing more to say.</param>
/// <param name="Report">The validator's report when one was parsed (Validated or Failed); otherwise null.</param>
internal sealed record GltfExportValidationOutcome(
    GltfExportValidationKind Kind,
    string Summary,
    string? Detail,
    GltfValidationReport? Report)
{
    /// <summary>Gets whether the export counts as failed: every kind except Validated and NotValidated.</summary>
    internal bool ExportFails => Kind is not (GltfExportValidationKind.Validated or GltfExportValidationKind.NotValidated);
}
