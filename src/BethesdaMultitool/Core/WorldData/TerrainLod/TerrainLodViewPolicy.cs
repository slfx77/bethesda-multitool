namespace BethesdaMultitool.Core.WorldData.TerrainLod;

/// <summary>
///     The world view's decisions about the Fallout 76 distant terrain lane (FO76-TERRLOD 4.13, T7, T9), kept out of the
///     Windows-only control so they run headless: whether a live frame or a GUI capture draws the lane, the far plane of a
///     frame that draws it, and which lane stats the capture gate and the census read. The control creates the lane for
///     Fallout 76 alone (<c>WorldView3DControl.Assets.cs</c>), so for every other game <c>laneLoaded</c> is false here and
///     the control keeps today's path. BMT's own wiring (Assumed); what the game does is not modeled here.
/// </summary>
internal static class TerrainLodViewPolicy
{
    /// <summary>
    ///     True when a live frame updates and draws the lane: a perspective frame (the projection modes never draw it,
    ///     T9) with terrain shown, the near terrain present (the lane folds against it and its exit margin asks the lane)
    ///     and the lane loaded for this world.
    /// </summary>
    /// <param name="projectionActive">The frame is orthographic, isometric or trimetric.</param>
    /// <param name="showTerrain">The Terrain layer is shown.</param>
    /// <param name="nearTerrainPresent">The near terrain renderer exists.</param>
    /// <param name="laneLoaded">The lane exists and holds a world (a loose BTD and the world's <c>.lod</c>).</param>
    /// <returns>Whether the live frame draws the lane.</returns>
    public static bool LiveFrameDrawsLane(bool projectionActive, bool showTerrain, bool nearTerrainPresent,
        bool laneLoaded)
    {
        return !projectionActive && showTerrain && nearTerrainPresent && laneLoaded;
    }

    /// <summary>
    ///     True when a GUI capture (always perspective) draws the lane. The capture does not update the lane (no command
    ///     list is open where its projection needs the reach), so it draws the drawn set the last live frame left, and
    ///     only when that frame drew it: after a projection-mode frame the drawn set and the reach belong to an older
    ///     perspective frame, possibly at another camera. Precondition, not checked (stated; BMT's own): the capture's
    ///     camera XY and render distance equal the last live frame's. The drawn set, fold rectangle, covered cells and
    ///     reach are that frame's, while the capture's near terrain admits cells around its own camera and render
    ///     distance; a profiler pose or a moving camera between that frame and the capture makes the two disagree (a
    ///     pit or slit at the cut, or distant ground drawn over near ground) and the gate does not see it.
    /// </summary>
    /// <param name="showTerrain">The capture's Terrain layer is shown.</param>
    /// <param name="nearTerrainPresent">The near terrain renderer exists.</param>
    /// <param name="laneLoaded">The lane exists and holds a world.</param>
    /// <param name="lastLiveFrameDrewLane"><see cref="LiveFrameDrawsLane" /> of the last live frame.</param>
    /// <returns>Whether the capture draws the lane.</returns>
    public static bool CaptureDrawsLane(bool showTerrain, bool nearTerrainPresent, bool laneLoaded,
        bool lastLiveFrameDrewLane)
    {
        return showTerrain && nearTerrainPresent && laneLoaded && lastLiveFrameDrewLane;
    }

    /// <summary>
    ///     The far plane of a perspective frame that draws the lane (T7): max(2R, reach) + |z| + 2 cells, in float32 and in
    ///     the order of the control's own far plane (2R + |z| + 2 cells), so a reach of 0 or anything up to 2R gives that
    ///     value bit for bit.
    /// </summary>
    /// <param name="renderDistance">The near terrain's render distance R, world units.</param>
    /// <param name="cameraZ">The camera height, world units.</param>
    /// <param name="cellSize">The world's cell size, world units.</param>
    /// <param name="terrainReach">The lane's reach: the farthest drawn patch corner in the XY plane (0 when none).</param>
    /// <returns>The far plane distance.</returns>
    public static float PerspectiveFarPlane(float renderDistance, float cameraZ, float cellSize, float terrainReach)
    {
        return MathF.Max(renderDistance * 2f, terrainReach) + MathF.Abs(cameraZ) + 2f * cellSize;
    }

    /// <summary>
    ///     The lane's stats for the capture gate (<see cref="StreamingQuiescence.IsQuiesced" />) and the census
    ///     (<see cref="CaptureSceneCensus.From" />): the stats while terrain is shown and the last live frame drew the
    ///     lane, else null (the disabled-layer contract). A projection frame leaves the lane's counters as the last
    ///     perspective frame set them; passing those would hold a capture on patches nothing uploads.
    /// </summary>
    /// <param name="showTerrain">The Terrain layer is shown now.</param>
    /// <param name="lastLiveFrameDrewLane"><see cref="LiveFrameDrawsLane" /> of the last live frame.</param>
    /// <param name="laneStats">The lane's <c>LastStats</c>; null when there is no lane.</param>
    /// <returns>The stats to gate on, or null.</returns>
    public static WorldRenderStats? GateStats(bool showTerrain, bool lastLiveFrameDrewLane, WorldRenderStats? laneStats)
    {
        return showTerrain && lastLiveFrameDrewLane ? laneStats : null;
    }
}
