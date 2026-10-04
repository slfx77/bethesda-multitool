using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     What <see cref="NifModelCameraReader" /> produces for one file: the document's camera table, the placement of
///     every typed NiCamera block, a coverage decision for every placed NiCamera block, one native row per camera and the
///     camera diagnostics.
/// </summary>
internal sealed class NifModelCameraResult
{
    /// <summary>Creates the result.</summary>
    /// <param name="cameras">The camera table, one per typed NiCamera block in ascending block order.</param>
    /// <param name="placementByBlock">For every typed NiCamera block, what its occurrences carry.</param>
    /// <param name="dispositions">Typed, or NativeOnly with the reason, for every placed NiCamera block.</param>
    /// <param name="nativeRows">One camera row per camera, in camera order.</param>
    /// <param name="diagnostics">The camera diagnostics, in block order.</param>
    public NifModelCameraResult(
        IReadOnlyList<SceneCamera> cameras,
        IReadOnlyDictionary<int, NifModelCameraPlacement> placementByBlock,
        IReadOnlyDictionary<int, NifModelBlockDisposition> dispositions,
        IReadOnlyList<SceneNativeState> nativeRows,
        IReadOnlyList<SceneDiagnostic> diagnostics)
    {
        Cameras = cameras;
        PlacementByBlock = placementByBlock;
        Dispositions = dispositions;
        NativeRows = nativeRows;
        Diagnostics = diagnostics;
    }

    /// <summary>The document's camera table, one per typed NiCamera block in ascending block order.</summary>
    public IReadOnlyList<SceneCamera> Cameras { get; }

    /// <summary>For every typed NiCamera block, the camera index, transform and provenance its occurrences carry.</summary>
    public IReadOnlyDictionary<int, NifModelCameraPlacement> PlacementByBlock { get; }

    /// <summary>Typed, or NativeOnly with the reason, for every placed NiCamera block.</summary>
    public IReadOnlyDictionary<int, NifModelBlockDisposition> Dispositions { get; }

    /// <summary>One <see cref="NifModelCameraReader.Kind" /> row per camera, in camera order.</summary>
    public IReadOnlyList<SceneNativeState> NativeRows { get; }

    /// <summary>The camera diagnostics (refusals, dropped lens shifts, field-of-view animation, native-only fields).</summary>
    public IReadOnlyList<SceneDiagnostic> Diagnostics { get; }
}
