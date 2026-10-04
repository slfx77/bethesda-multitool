using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     What <see cref="NifModelCameraReader" /> places on every occurrence of one typed NiCamera block: the document
///     camera index, the node's local transform after the basis change (<see cref="NifModelCameraBasis.Resolve" />) and
///     the rest-pose provenance that declares that change.
/// </summary>
/// <param name="CameraIndex">The index of the block's <see cref="SceneCamera" /> in the document's camera table.</param>
/// <param name="Transform">The camera node's local transform: the stored translation and scale with R P.</param>
/// <param name="RestPose">The provenance of that transform (ReverseEngineered, with the citations).</param>
internal sealed record NifModelCameraPlacement(int CameraIndex, NifModelTransformResult Transform,
    SceneRestPoseProvenance RestPose);
