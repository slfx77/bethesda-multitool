namespace BethesdaMultitool.CLI.Rendering.Gltf;

/// <summary>How the Khronos glTF validation of one exported GLB ended.</summary>
internal enum GltfExportValidationKind
{
    /// <summary>The validator ran and its report passes BMT's policy (no errors, no warnings).</summary>
    Validated,

    /// <summary>No usable validator was located, so the GLB was not checked; the export itself still succeeds.</summary>
    NotValidated,

    /// <summary>The validator ran and its report fails BMT's policy (errors, or warnings, which count as failures).</summary>
    Failed,

    /// <summary>The validator printed no report, or an empty, malformed, incomplete or inconsistent one.</summary>
    ReportUnusable,

    /// <summary>The run gave no report: the validator could not start, the asset was missing, or I/O failed.</summary>
    NoResult,

    /// <summary>The validator ran past the export deadline and was stopped.</summary>
    TimedOut
}
