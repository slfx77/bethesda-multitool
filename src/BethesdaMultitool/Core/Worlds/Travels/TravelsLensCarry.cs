using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     What the Game lens switch carries across the install's reopen (design d20 D9): the entry shown and the source
///     generation it was shown from, whether the lens turns on, the 3D camera, its motion mode, whether the split view
///     was shown, and Original Art with the walk's place.
/// </summary>
/// <param name="EntryId">The entry shown when the switch flipped.</param>
/// <param name="FromGeneration">The generation of the source the switch closes.</param>
/// <param name="LensOn">Whether the lens turns on (false: off).</param>
/// <param name="Camera">The 3D camera before the reopen, or null when none was read.</param>
/// <param name="Mode">The camera's motion mode before the reopen, or null when none was read.</param>
/// <param name="Split">Whether the 2D + 3D split view was shown.</param>
/// <param name="OriginalArt">Whether Original Art was chosen.</param>
/// <param name="WalkPlace">The Original Art walk's place, or null when it had none.</param>
internal sealed record TravelsLensCarry(
    string EntryId,
    long FromGeneration,
    bool LensOn,
    CameraNavigationState? Camera,
    CameraMotionMode? Mode,
    bool Split,
    bool OriginalArt,
    TravelsWalkState? WalkPlace);

/// <summary>What to do with a carry now.</summary>
internal enum TravelsCarryVerdict
{
    /// <summary>
    ///     The reopened source's scene is not ready yet (or the presenter still shows the closed source): keep the
    ///     carry and decide again on the presenter's next state.
    /// </summary>
    Wait,

    /// <summary>The reopened source became ready on another entry first: drop the carry.</summary>
    Drop,

    /// <summary>Apply the actions once, then drop the carry.</summary>
    Apply
}

/// <summary>The decision on a carry.</summary>
/// <param name="Verdict">What to do now.</param>
/// <param name="Camera">The camera to apply, or null to keep the presenter's own (its start pose).</param>
internal sealed record TravelsCarryDecision(TravelsCarryVerdict Verdict, CameraNavigationState? Camera);

/// <summary>
///     The rules of the Game lens switch's carry (design d20 D9): it waits while the presenter is not ready, while the
///     current source is still the one the switch closed, and while the presenter shows an older generation than the
///     current source; it is dropped when the reopened source becomes ready on another entry; on the carried entry it
///     waits for a camera, then is applied once. Turning the lens on lands the camera on the nearest lens spot: the
///     snap (<see cref="TravelsGameSnap.Nearest" />) over cells the game lets the player stand on (no rock, person or
///     monster, as the scene's start pose: <see cref="TravelsGridCollision.IsGameStandable" />), in maps whose art eye
///     height and background picture equal the shown map's, so the lens's picture is the shown map's; it is worked out
///     from the scene's snapshot on the calling thread with no <see cref="TravelsScreenWorld" /> opened. With no
///     snapshot of the carried entry's map, no camera read, no such cell or a pose the limits refuse, the presenter's
///     own start pose stays, which is such a spot. Turning the lens off puts back the exact camera.
/// </summary>
internal static class TravelsLensCarryRules
{
    /// <summary>The decision on a carry for the presenter's current state.</summary>
    /// <param name="carry">The carry.</param>
    /// <param name="ready">Whether the presenter is ready.</param>
    /// <param name="presentedEntryId">The entry the presenter shows, or null.</param>
    /// <param name="presentedGeneration">The source generation of the entry the presenter shows.</param>
    /// <param name="sourceGeneration">The current source's generation.</param>
    /// <param name="snapshot">The shown scene's snapshot, or null.</param>
    /// <param name="current">The presenter's camera, or null when it gives none.</param>
    /// <returns>The decision.</returns>
    /// <exception cref="ArgumentNullException">The carry is null.</exception>
    public static TravelsCarryDecision Decide(TravelsLensCarry carry, bool ready, string? presentedEntryId,
        long presentedGeneration, long sourceGeneration, TravelsSceneSnapshot? snapshot,
        CameraNavigationState? current)
    {
        ArgumentNullException.ThrowIfNull(carry);
        if (!ready || presentedEntryId is null || sourceGeneration <= carry.FromGeneration ||
            presentedGeneration != sourceGeneration)
        {
            // Not ready, the closed source still current, or the presenter not yet on the reopened source.
            return new TravelsCarryDecision(TravelsCarryVerdict.Wait, null);
        }

        if (!string.Equals(presentedEntryId, carry.EntryId, StringComparison.Ordinal))
        {
            return new TravelsCarryDecision(TravelsCarryVerdict.Drop, null);
        }

        if (current is null)
        {
            return new TravelsCarryDecision(TravelsCarryVerdict.Wait, null);
        }

        var camera = carry.LensOn ? Landing(carry, snapshot, current) : Exact(carry.Camera, current);
        return new TravelsCarryDecision(TravelsCarryVerdict.Apply, camera);
    }

    /// <summary>
    ///     The nearest lens spot to a carried camera: the snap (<see cref="TravelsGameSnap.Nearest" />) over the
    ///     snapshot's maps with the lens's usable cells, posed by <see cref="TravelsSceneCamera.LensPose" /> at the
    ///     shown map's eye height and seen through the current camera's lens and limits; null without a camera, without
    ///     a snapshot of the carried entry's map, when nothing lands, or when the limits refuse the pose.
    /// </summary>
    private static CameraNavigationState? Landing(TravelsLensCarry carry, TravelsSceneSnapshot? snapshot,
        CameraNavigationState current)
    {
        if (carry.Camera is not { } carried || snapshot is null ||
            !TravelsWorldIds.TryParseMap(carry.EntryId, out var mapId) || mapId != snapshot.Map.Id)
        {
            return null;
        }

        var maps = snapshot.ClaimingOrder();
        var parts = new TravelsSnapPart[maps.Count];
        for (var index = 0; index < maps.Count; index++)
        {
            parts[index] = maps[index].Part;
        }

        var place = TravelsGameSnap.Nearest(parts, carried.Pose.Position, carried.Pose.Forward,
            (id, x, y) => Usable(maps, snapshot, id, x, y));
        if (place is not { } at)
        {
            return null;
        }

        var part = parts.First(candidate => candidate.MapId == at.MapId);
        var origin = new Vector3(TravelsSceneUnits.CellUnits * part.OriginX, 0f,
            TravelsSceneUnits.CellUnits * part.OriginY);
        try
        {
            return TravelsFaithfulWalk.Camera(
                TravelsSceneCamera.LensPose(origin, at.X, at.Y, at.Facing, snapshot.EyeHeight), current);
        }
        catch (ArgumentOutOfRangeException)
        {
            // A camera the limits refuse: the presenter's own start pose stays.
            return null;
        }
    }

    /// <summary>
    ///     Whether the lens may land on a map's cell: one the game lets the player stand on (no rock, person or
    ///     monster), in a map with the shown map's art eye height and background picture.
    /// </summary>
    private static bool Usable(IReadOnlyList<TravelsSnapshotPart> maps, TravelsSceneSnapshot snapshot, int mapId, int x,
        int y)
    {
        foreach (var map in maps)
        {
            if (map.Part.MapId == mapId)
            {
                return (map.Grid[x, y] & TravelsGridCollision.GameRefusing) == 0 &&
                       map.EyeHeight.Equals(snapshot.EyeHeight) &&
                       string.Equals(map.FloorPicture, snapshot.FloorPicture, StringComparison.Ordinal);
            }
        }

        return false;
    }

    /// <summary>
    ///     The carried camera as it was (its eye, pivot and roll) seen through the current camera's lens and limits;
    ///     when its distance is outside those limits, its eye, direction and roll just inside the nearest limit; null
    ///     without a camera or when the limits still refuse it.
    /// </summary>
    private static CameraNavigationState? Exact(CameraNavigationState? carried, CameraNavigationState current)
    {
        if (carried is null)
        {
            return null;
        }

        var limits = current.Limits;
        try
        {
            if (carried.Distance >= limits.MinimumDistance && carried.Distance <= limits.MaximumDistance)
            {
                return new CameraNavigationState(carried.Pose.Position, carried.Pivot, carried.Pose.Up, current.Lens,
                    limits);
            }

            // Inside the limit by more than the Float32 pivot's rounding can move its measured distance: 2^-22 of the
            // eye's largest coordinate plus the limit (a few units in the float's last place), at least a millionth.
            var eye = carried.Pose.Position;
            var far = carried.Distance > limits.MaximumDistance;
            var limit = far ? limits.MaximumDistance : limits.MinimumDistance;
            var size = Math.Max(Math.Max(Math.Abs(eye.X), Math.Abs(eye.Y)), Math.Abs(eye.Z)) + limit;
            var margin = Math.Max(limit * 1e-6, Math.ScaleB(size, -22));
            var distance = far ? limit - margin : limit + margin;
            return new CameraNavigationState(carried.Pose.Position,
                carried.Pose.Position + carried.Pose.Forward * (float)distance, carried.Pose.Up, current.Lens, limits);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }
}
