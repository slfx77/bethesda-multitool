using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;

namespace BethesdaMultitool.Core.Worlds.Travels;

/// <summary>
///     One map of a scene snapshot in claiming order: where it stands, its grid, its art eye height and picture.
/// </summary>
/// <param name="Part">The map's id, scene origin and size.</param>
/// <param name="Grid">The map's walls' grid.</param>
/// <param name="EyeHeight">The map's art eye height.</param>
/// <param name="FloorPicture">The map's background picture (the art's floor picture).</param>
internal readonly record struct TravelsSnapshotPart(
    TravelsSnapPart Part,
    TravelsInteriorGrid Grid,
    float EyeHeight,
    string FloorPicture);

/// <summary>
///     What a Stormhold or Dawnstar map's scene holds that the UI thread's rules read (design d20 D28): the shown map,
///     its walls' grid, its art's eye height and background picture, the maps the scene shows beyond its passages
///     with theirs, and the scene's doorway hand-off table (<see cref="HandOffs" />, D25). Immutable once published
///     (the source hands it its own copy of the parts), and built each time the scene loads from the grids the source
///     already keeps, so the UI thread reads it without a lock and opens no <see cref="TravelsScreenWorld" /> (which
///     is not thread-safe and would generate every map again).
/// </summary>
/// <param name="Map">The shown map, placed in the layout.</param>
/// <param name="Grid">The shown map's walls' grid.</param>
/// <param name="EyeHeight">The shown map's art eye height.</param>
/// <param name="FloorPicture">The shown map's background picture (the art's floor picture).</param>
/// <param name="Parts">The maps beyond the passages, in edge order N, E, S, W, as the scene places them.</param>
internal sealed record TravelsSceneSnapshot(
    TravelsPlacedMap Map,
    TravelsInteriorGrid Grid,
    float EyeHeight,
    string FloorPicture,
    IReadOnlyList<TravelsScenePart> Parts)
{
    /// <summary>
    ///     The doorway hand-off table of the scene (<see cref="TravelsHandOffTable" />, design d20 D25), built with the
    ///     snapshot; <see cref="TravelsHandOffTable.Empty" /> for a snapshot built without one.
    /// </summary>
    public TravelsHandOffTable HandOffs { get; init; } = TravelsHandOffTable.Empty;

    /// <summary>
    ///     The scene's maps in the order they claim a scene cell (<see cref="TravelsScreenPlaces.Locate" />): the shown
    ///     map, then the maps beyond its passages west, east, north and south.
    /// </summary>
    /// <returns>The maps, each with its grid, eye height and background picture.</returns>
    public IReadOnlyList<TravelsSnapshotPart> ClaimingOrder()
    {
        var ordered = new List<TravelsSnapshotPart>(Parts.Count + 1)
        {
            new(new TravelsSnapPart(Map.Id, Map.OriginX, Map.OriginY, Map.Size), Grid, EyeHeight, FloorPicture)
        };
        foreach (var edge in TravelsGameSnap.EdgeOrder)
        {
            foreach (var part in Parts)
            {
                if (part.Neighbor.Edge == edge)
                {
                    ordered.Add(new TravelsSnapshotPart(
                        new TravelsSnapPart(part.Neighbor.MapId, part.Neighbor.OriginX, part.Neighbor.OriginY,
                            part.Neighbor.Size), part.Grid, part.EyeHeight, part.FloorPicture));
                }
            }
        }

        return ordered;
    }
}
