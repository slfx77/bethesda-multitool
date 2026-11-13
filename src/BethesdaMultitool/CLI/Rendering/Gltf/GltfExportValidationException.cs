namespace BethesdaMultitool.CLI.Rendering.Gltf;

/// <summary>Reports a GLB export whose Khronos validation failed; the GLB stays on disk.</summary>
#pragma warning disable RCS1194 // Carries the validation outcome; general exception constructors would lose it.
internal sealed class GltfExportValidationException : InvalidOperationException
{
    /// <summary>Records the failed outcome and the GLB it describes.</summary>
    /// <param name="outcome">The validation outcome; its message is <see cref="GltfExportValidation.FailureText" />.</param>
    /// <param name="glbPath">The GLB that was written and kept.</param>
    internal GltfExportValidationException(GltfExportValidationOutcome outcome, string glbPath)
        : base(GltfExportValidation.FailureText(outcome, glbPath))
    {
        Outcome = outcome;
        GlbPath = glbPath;
    }

    /// <summary>Gets the validation outcome that failed the export.</summary>
    internal GltfExportValidationOutcome Outcome { get; }

    /// <summary>Gets the path of the GLB that was written and kept.</summary>
    internal string GlbPath { get; }
}
#pragma warning restore RCS1194
