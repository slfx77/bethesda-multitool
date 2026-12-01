using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     What the pane records when Original Art is chosen from the 3D view (design d20 D26): the 3D camera, its motion
///     mode, the map whose scene was shown and the place the walk began at.
/// </summary>
/// <param name="Camera">The 3D camera when Original Art was chosen.</param>
/// <param name="Mode">The camera's motion mode then, or null when none was read.</param>
/// <param name="SceneMapId">The map whose scene was shown then.</param>
/// <param name="Start">The place the walk began at, or null until its first update.</param>
internal sealed record TravelsOriginalArtEntry(
    CameraNavigationState Camera,
    CameraMotionMode? Mode,
    int SceneMapId,
    TravelsWalkState? Start);

/// <summary>Where the 3D camera goes back to, and in which motion mode, on a return from Original Art.</summary>
/// <param name="Camera">The exact camera to restore, or null to stand at the walk's pose.</param>
/// <param name="Mode">The motion mode to apply, or null to leave the mode as it is.</param>
internal sealed record TravelsOriginalArtReturnPlan(CameraNavigationState? Camera, CameraMotionMode? Mode);

/// <summary>
///     The return from Original Art to the 3D view (design d20 D26; the owner's direction of 2026-11-30 that the 3D
///     view keeps free fly and walk, with "your position kept in sync"). Entered from the 3D view and left where it
///     began, the recorded camera comes back exactly with its recorded mode: in the scene it was recorded in, with the
///     walk's place and facing equal to the ones it began at (a walk that stepped away and came back counts as there),
///     or with no walk state at all (the walk never began). Otherwise the camera stands at the walk's pose with the
///     recorded mode, so Fly stays Fly and Walk only follows a walk. With nothing recorded (another way in), the camera
///     stands at the walk's pose and the mode is left as it is. Replaces the return that always switched to Walk.
/// </summary>
internal static class TravelsOriginalArtReturn
{
    /// <summary>The plan for a return.</summary>
    /// <param name="entry">What was recorded when Original Art was chosen from 3D, or null.</param>
    /// <param name="current">Where the walk stands now, or null when it has no state.</param>
    /// <param name="sceneMapId">The map whose scene is shown now, or null.</param>
    /// <returns>The plan.</returns>
    public static TravelsOriginalArtReturnPlan Plan(TravelsOriginalArtEntry? entry, TravelsWalkState? current,
        int? sceneMapId)
    {
        if (entry is null)
        {
            return new TravelsOriginalArtReturnPlan(null, null);
        }

        var unmoved = (entry.Start, current) switch
        {
            (null, null) => true,
            ({ } start, { } now) => now == start,
            _ => false
        };
        return unmoved && sceneMapId == entry.SceneMapId
            ? new TravelsOriginalArtReturnPlan(entry.Camera, entry.Mode)
            : new TravelsOriginalArtReturnPlan(null, entry.Mode);
    }
}
