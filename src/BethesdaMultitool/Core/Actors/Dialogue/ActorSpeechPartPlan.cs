namespace BethesdaMultitool.Core.Actors.Dialogue;

/// <summary>The face parts an actor's composition gives a speech rig, and what it leaves out.</summary>
/// <param name="Requests">
///     The parts to load, in the composition planner's order (head, mouth, teeth, tongue, eyes); a request whose TRI path
///     is null names a mesh the composition gives no TRI, which a loader reports as unbindable.
/// </param>
/// <param name="Absent">Speech part kinds the appearance names no mesh for.</param>
/// <param name="OtherHeadMeshes">
///     Meshes the composition also places on the head (the ear, hair and head parts) that no part of the checked
///     speech table binds; listed so they are visibly outside the rig rather than silently dropped.
/// </param>
public sealed record ActorSpeechPartPlan(
    IReadOnlyList<ActorSpeechPartRequest> Requests,
    IReadOnlyList<ActorSpeechPartKind> Absent,
    IReadOnlyList<string> OtherHeadMeshes);
