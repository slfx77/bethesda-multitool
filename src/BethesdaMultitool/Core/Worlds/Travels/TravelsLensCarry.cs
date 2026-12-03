using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     What the Game lens switch carries across the install's reopen (design d20 D9), or what a doorway hand-off
///     carries into the map the walk enters (D25: with <see cref="LeftEntryId" /> and <see cref="Translation" />): the
///     entry to show and the source generation it was shown from, whether the lens turns on, the 3D camera, its motion
///     mode, whether the split view was shown, and Original Art with the walk's place.
/// </summary>
/// <param name="EntryId">The entry shown when the switch flipped, or the entry a hand-off opens.</param>
/// <param name="FromGeneration">
///     The generation of the source the switch closes; for a hand-off, of the source the walk crossed in (which a
///     hand-off does not reopen).
/// </param>
/// <param name="LensOn">Whether the lens turns on (false: off).</param>
/// <param name="Camera">The 3D camera before the reopen or the hand-off, or null when none was read.</param>
/// <param name="Mode">The camera's motion mode before the reopen or the hand-off, or null when none was read.</param>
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
    TravelsWalkState? WalkPlace)
{
    /// <summary>
    ///     The entry a doorway hand-off leaves (design d20 D25), which the presenter shows until the host retires it;
    ///     null for the Game lens switch's carry.
    /// </summary>
    public string? LeftEntryId { get; init; }

    /// <summary>The split map's view before a lens reopen, if its document was on screen.</summary>
    public MapViewportState? MapView { get; init; }

    /// <summary>Reuses the camera for its mounted entry, or for the pending target of a previous lens reopen.</summary>
    internal TravelsLensCarry? ForLensReopen(string? shownEntryId, string? pendingEntryId, long generation)
    {
        if (!string.Equals(EntryId, shownEntryId, StringComparison.Ordinal) &&
            (LeftEntryId is not null || !string.Equals(EntryId, pendingEntryId, StringComparison.Ordinal)))
        {
            return null;
        }

        return this with { FromGeneration = generation, LeftEntryId = null };
    }

    /// <summary>
    ///     How far the carried camera's eye and pivot move into the entered scene's frame (D25: 144 units a cell times
    ///     the entered map's layout place less its place in the scene left, <see cref="TravelsHandOff.Translation" />);
    ///     zero for the lens switch.
    /// </summary>
    public Vector3 Translation { get; init; }
}

/// <summary>A request to reopen the split for an entry. Doorway requests keep the new map's own framing.</summary>
internal sealed record TravelsSplitView(string EntryId, MapViewportState? MapView = null)
{
    /// <summary>Reads a view only when its installed map belongs to the expected entry of the current source.</summary>
    internal static MapViewportState? ViewFor(string entryId, long generation, WorldEntry? mapEntry,
        MapViewportState? view)
    {
        return mapEntry is not null && mapEntry.SourceGeneration == generation &&
               string.Equals(mapEntry.Id, entryId, StringComparison.Ordinal)
            ? view
            : null;
    }
}

/// <summary>What to do with a carry now.</summary>
internal enum TravelsCarryVerdict
{
    /// <summary>
    ///     The reopened source's scene is not ready yet (or the presenter still shows the closed source); for a doorway
    ///     hand-off, the presenter is not ready yet or still shows the map left: keep the carry and decide again on the
    ///     presenter's next state.
    /// </summary>
    Wait,

    /// <summary>
    ///     The reopened source became ready on another entry first (for a doorway hand-off: an entry other than the map
    ///     left and the map entered, or the source the walk crossed in is gone): drop the carry.
    /// </summary>
    Drop,

    /// <summary>Apply the actions once, then drop the carry.</summary>
    Apply
}

/// <summary>The decision on a carry.</summary>
/// <param name="Verdict">What to do now.</param>
/// <param name="Camera">The camera to apply, or null to keep the presenter's own (its start pose).</param>
internal sealed record TravelsCarryDecision(TravelsCarryVerdict Verdict, CameraNavigationState? Camera);

/// <summary>
///     The rules of the Game lens switch's carry (design d20 D9) and of a doorway hand-off's (D25). The switch's: it
///     waits while the presenter is not ready, while the current source is still the one the switch closed, and while
///     the presenter shows an older generation than the current source; it is dropped when the reopened source becomes
///     ready on another entry; on the carried entry it waits for a camera, then is applied once. Turning the lens on
///     lands the camera on the nearest lens spot: the snap (<see cref="TravelsGameSnap.Nearest" />) over cells the game
///     lets the player stand on (no rock, person or monster, as the scene's start pose:
///     <see cref="TravelsGridCollision.IsGameStandable" />) that one map of the scene holds (in the hub's scene two
///     maps beyond neighboring edges hold the same 8 x 8 cells, where the walk does not stand), in maps whose art eye
///     height and background picture equal the shown map's, so the lens's picture is the shown map's; it is worked out
///     from the scene's snapshot on the calling thread with no <see cref="TravelsScreenWorld" /> opened. With no
///     snapshot of the carried entry's map, no camera read, no such cell or a pose the limits refuse, the presenter's
///     own start pose stays, which is such a spot. Turning the lens off puts back the exact camera
///     (<see cref="Carried" />). A hand-off's carry stays on the source the walk crossed in: it waits while the
///     presenter is not ready on that source or still shows the map left, is dropped on any other entry or source, and
///     on the entered map applies the carried camera moved through the map's place (<see cref="Carried" />), whether
///     the lens is on or off.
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
        if (carry.LeftEntryId is { } left)
        {
            return HandOff(carry, left, ready, presentedEntryId, presentedGeneration, sourceGeneration, current);
        }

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

        var camera = carry.LensOn
            ? Landing(carry, snapshot, current)
            : Carried(carry.Camera, carry.Translation, current);
        return new TravelsCarryDecision(TravelsCarryVerdict.Apply, camera);
    }

    /// <summary>
    ///     A carried camera moved by a translation and seen through the current camera's lens and limits: its eye and
    ///     pivot both moved (unchanged at zero translation), its roll its own (its up as the hint, so a camera looking
    ///     straight down converts too). When its distance is outside those limits, or the moved ends' Float32 rounding
    ///     puts the measured distance outside them, its moved eye, direction and roll just inside the nearer limit.
    /// </summary>
    /// <param name="camera">The carried camera, or null.</param>
    /// <param name="translation">The move into the entered scene's frame; zero for the lens switch.</param>
    /// <param name="current">The presenter's camera, whose lens and limits the result takes.</param>
    /// <returns>The camera, or null without a camera or when the limits still refuse it.</returns>
    /// <exception cref="ArgumentNullException">The current camera is null.</exception>
    public static CameraNavigationState? Carried(CameraNavigationState? camera, Vector3 translation,
        CameraNavigationState current)
    {
        ArgumentNullException.ThrowIfNull(current);
        if (camera is null)
        {
            return null;
        }

        var distance = camera.Distance;
        var eye = Moved(camera.Pose.Position, translation);
        var pivot = Moved(camera.Pivot, translation);
        var up = camera.Pose.Up;
        var limits = current.Limits;
        if (distance >= limits.MinimumDistance && distance <= limits.MaximumDistance)
        {
            try
            {
                return new CameraNavigationState(eye, pivot, up, current.Lens, limits);
            }
            catch (ArgumentOutOfRangeException)
            {
                // The moved ends' Float32 rounding put the measured distance past a limit: the clamp below.
            }
        }

        try
        {
            // Inside the limit by more than the Float32 pivot's rounding can move its measured distance: 2^-22 of the
            // eye's largest coordinate plus the limit (a few units in the float's last place), at least a millionth.
            var far = distance > limits.MaximumDistance ||
                      (distance >= limits.MinimumDistance &&
                       limits.MaximumDistance - distance < distance - limits.MinimumDistance);
            var limit = far ? limits.MaximumDistance : limits.MinimumDistance;
            var size = Math.Max(Math.Max(Math.Abs(eye.X), Math.Abs(eye.Y)), Math.Abs(eye.Z)) + limit;
            var margin = Math.Max(limit * 1e-6, Math.ScaleB(size, -22));
            var reach = far ? limit - margin : limit + margin;
            return new CameraNavigationState(eye, eye + camera.Pose.Forward * (float)reach, up, current.Lens, limits);
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
        }
    }

    /// <summary>
    ///     A doorway hand-off's carry (design d20 D25): dropped once the source the walk crossed in is gone; waiting
    ///     while the presenter is not ready on that source or still shows the map left; dropped on any other entry;
    ///     on the entered map, waiting for a camera, then applied with the carried camera moved through the map's
    ///     place (in place of a landing, whatever the lens).
    /// </summary>
    private static TravelsCarryDecision HandOff(TravelsLensCarry carry, string left, bool ready,
        string? presentedEntryId, long presentedGeneration, long sourceGeneration, CameraNavigationState? current)
    {
        if (sourceGeneration != carry.FromGeneration)
        {
            return new TravelsCarryDecision(TravelsCarryVerdict.Drop, null);
        }

        if (!ready || presentedEntryId is null || presentedGeneration != sourceGeneration ||
            string.Equals(presentedEntryId, left, StringComparison.Ordinal))
        {
            // Not ready, not yet on the source walked in, or still the map left before the host retires it.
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

        return new TravelsCarryDecision(TravelsCarryVerdict.Apply,
            Carried(carry.Camera, carry.Translation, current));
    }

    /// <summary>
    ///     The nearest lens spot to a carried camera: the snap (<see cref="TravelsGameSnap.Nearest" />) from the
    ///     carried eye moved by the carry's translation, over the snapshot's maps with the lens's usable cells, posed by
    ///     <see cref="TravelsSceneCamera.LensPose" /> at the shown map's eye height and seen through the current
    ///     camera's lens and limits; null without a camera, without a snapshot of the carried entry's map, when nothing
    ///     lands, or when the limits refuse the pose.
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

        var place = TravelsGameSnap.Nearest(parts, Moved(carried.Pose.Position, carry.Translation),
            carried.Pose.Forward, (id, x, y) => Usable(maps, snapshot, id, x, y));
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
    ///     monster), that no other map of the scene holds (<see cref="HeldOnce" />), in a map with the shown map's art
    ///     eye height and background picture.
    /// </summary>
    private static bool Usable(IReadOnlyList<TravelsSnapshotPart> maps, TravelsSceneSnapshot snapshot, int mapId, int x,
        int y)
    {
        for (var index = 0; index < maps.Count; index++)
        {
            var map = maps[index];
            if (map.Part.MapId == mapId)
            {
                return (map.Grid[x, y] & TravelsGridCollision.GameRefusing) == 0 &&
                       map.EyeHeight.Equals(snapshot.EyeHeight) &&
                       string.Equals(map.FloorPicture, snapshot.FloorPicture, StringComparison.Ordinal) &&
                       HeldOnce(maps, (long)map.Part.OriginX + x, (long)map.Part.OriginY + y);
            }
        }

        return false;
    }

    /// <summary>
    ///     Whether exactly one of the scene's maps holds a scene cell by its square (design d20 D17: in the hub's scene
    ///     two maps beyond neighboring edges hold the same 8 x 8 cells, where the walk does not stand, so a landing
    ///     there would hold the walk still).
    /// </summary>
    private static bool HeldOnce(IReadOnlyList<TravelsSnapshotPart> maps, long u, long v)
    {
        var count = 0;
        for (var index = 0; index < maps.Count; index++)
        {
            var part = maps[index].Part;
            if (u >= part.OriginX && u < (long)part.OriginX + part.Size && v >= part.OriginY &&
                v < (long)part.OriginY + part.Size)
            {
                count++;
            }
        }

        return count == 1;
    }

    /// <summary>A point moved by a translation; the point itself at zero translation.</summary>
    private static Vector3 Moved(Vector3 point, Vector3 translation)
    {
        return translation == Vector3.Zero ? point : point + translation;
    }
}
