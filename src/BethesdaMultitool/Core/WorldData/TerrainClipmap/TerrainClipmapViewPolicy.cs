using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

namespace BethesdaMultitool.Core.WorldData.TerrainClipmap;

/// <summary>
///     The world view's decisions about Fallout 76's terrain grids (design r2 4.1, 7.1; addendum of November 15, A1,
///     B8 and B9; part B, C4), kept out of the Windows-only control so they run headless: whether a live frame or a GUI
///     capture draws the grids, the far plane of a frame that draws them, and which stats the capture gate and the
///     census read. In a Fallout 76 perspective frame where the grids are loaded they ARE the ground: the near terrain
///     renderer is not called (design 4.1). Everywhere else (projection modes, every other game, a world without a
///     loose terrain file and its <c>.lod</c>, a failed bootstrap) the near ground draws as today. BMT's own wiring.
/// </summary>
internal static class TerrainClipmapViewPolicy
{
    /// <summary>
    ///     True when the grids are loaded for drawing: the world loaded into the clipmap renderer (a loose BTD and the
    ///     world's <c>.lod</c>, a file the clipmap accepts) AND its floor bootstrap succeeded (part B, C4: a failed
    ///     bootstrap is a failure, not a hold; it never clears by waiting, only a new world load retries).
    /// </summary>
    /// <param name="worldLoaded">The renderer holds a world.</param>
    /// <param name="bootstrapFailed">A native creation of the floor failed (<c>HasFailedBootstrap</c>).</param>
    /// <returns>Whether the renderer reports itself loaded.</returns>
    public static bool ClipmapLoaded(bool worldLoaded, bool bootstrapFailed)
    {
        return worldLoaded && !bootstrapFailed;
    }

    /// <summary>
    ///     True when a live frame updates and draws the grids in place of the near ground: a perspective frame (the
    ///     projection modes keep the near ground, design D11), with terrain shown, and the grids loaded
    ///     (<see cref="ClipmapLoaded" />). When false the near terrain renderer is called as today.
    /// </summary>
    /// <param name="projectionActive">The frame is orthographic, isometric or trimetric.</param>
    /// <param name="showTerrain">The Terrain layer is shown.</param>
    /// <param name="clipmapLoaded">The clipmap renderer exists and is loaded.</param>
    /// <returns>Whether the live frame draws the grids.</returns>
    public static bool LiveFrameDrawsClipmap(bool projectionActive, bool showTerrain, bool clipmapLoaded)
    {
        return !projectionActive && showTerrain && clipmapLoaded;
    }

    /// <summary>
    ///     True when a GUI capture (always perspective) draws the grids. The capture never refills (design 4.1); it
    ///     draws the textures the live frames filled, with its OWN view cut (R2-30), and only when the last live frame
    ///     drew the grids: after a projection-mode frame the textures may belong to another camera and the gate
    ///     (<see cref="GateStats" />) would not wait for them, so the capture keeps the near ground then.
    /// </summary>
    /// <param name="showTerrain">The capture's Terrain layer is shown.</param>
    /// <param name="clipmapLoaded">The clipmap renderer exists and is loaded.</param>
    /// <param name="lastLiveFrameDrewClipmap"><see cref="LiveFrameDrawsClipmap" /> of the last live frame.</param>
    /// <returns>Whether the capture draws the grids.</returns>
    public static bool CaptureDrawsClipmap(bool showTerrain, bool clipmapLoaded, bool lastLiveFrameDrewClipmap)
    {
        return showTerrain && clipmapLoaded && lastLiveFrameDrewClipmap;
    }

    /// <summary>
    ///     The far plane of a perspective frame that draws the grids, labeled "BMT's far plane" (design 7.1, the lane's
    ///     formula moved unchanged): max(2R, reach) + |z| + 2 cells, in float32 and in the order of the control's own
    ///     far plane (2R + |z| + 2 cells), so a reach of 0 or anything up to 2R gives that value bit for bit. The reach
    ///     is the farthest drawn patch corner of the DRAWN frame (<see cref="TerrainClipmapFrame.Reach" />, level 4's
    ///     column and row 63 excluded): 370,739 at the center of cell (0, 0), so with R 16 cells and z 128 the far
    ///     plane is 379,058.9 and the level-4 circle (radius far - 512) cuts nothing (design 5.7, e2).
    /// </summary>
    /// <param name="renderDistance">The render distance R, world units.</param>
    /// <param name="cameraZ">The camera height, world units.</param>
    /// <param name="cellSize">The world's cell size, world units.</param>
    /// <param name="terrainReach">The grids' reach in the XY plane (0 when none).</param>
    /// <returns>The far plane distance.</returns>
    public static float PerspectiveFarPlane(float renderDistance, float cameraZ, float cellSize, float terrainReach)
    {
        return MathF.Max(renderDistance * 2f, terrainReach) + MathF.Abs(cameraZ) + 2f * cellSize;
    }

    /// <summary>
    ///     The near terrain's stats for the capture gate (<see cref="StreamingQuiescence.IsQuiesced" />) and the census
    ///     (<see cref="CaptureSceneCensus.From" />): null when terrain is hidden or the last live frame drew the grids
    ///     (addendum A1, B9.2: the near renderer did not run, and its <c>TerrainDemandIncomplete</c>, set at the world
    ///     load and cleared only by its own completed pass, would hold every capture for ever), else the stats.
    /// </summary>
    /// <param name="showTerrain">The Terrain layer is shown now.</param>
    /// <param name="lastLiveFrameDrewClipmap"><see cref="LiveFrameDrawsClipmap" /> of the last live frame.</param>
    /// <param name="nearStats">The near terrain's <c>LastStats</c>; null when there is no near terrain.</param>
    /// <returns>The stats to gate on, or null.</returns>
    public static WorldRenderStats? NearGateStats(bool showTerrain, bool lastLiveFrameDrewClipmap,
        WorldRenderStats? nearStats)
    {
        return showTerrain && !lastLiveFrameDrewClipmap ? nearStats : null;
    }

    /// <summary>
    ///     The grids' stats for the capture gate and the census: the stats while terrain is shown and the last live
    ///     frame drew the grids, else null (the disabled-layer contract). The caller passes
    ///     <c>StatsFor(cameraXY)</c>, whose level count is taken against the capture's own camera (addendum B9.1).
    /// </summary>
    /// <param name="showTerrain">The Terrain layer is shown now.</param>
    /// <param name="lastLiveFrameDrewClipmap"><see cref="LiveFrameDrawsClipmap" /> of the last live frame.</param>
    /// <param name="clipmapStats">The grids' stats for the capture camera; null when there is no clipmap.</param>
    /// <returns>The stats to gate on, or null.</returns>
    public static WorldRenderStats? GateStats(bool showTerrain, bool lastLiveFrameDrewClipmap,
        WorldRenderStats? clipmapStats)
    {
        return showTerrain && lastLiveFrameDrewClipmap ? clipmapStats : null;
    }

    /// <summary>
    ///     The live frames in a row a wider set must have been whole before it is drawn (fix pass BEH-6, the main
    ///     session's decision): the generations the staging ring holds (<c>GpuTerrainStagingRing12.GenerationsHeld</c>,
    ///     the frames a generation's copies stay in flight), so that a wider set the camera keeps refilling at 32 and
    ///     64 cells is not drawn for one frame per generation (the ground blinking while the camera moves).
    /// </summary>
    internal const int WiderSetSettleFrames = GpuTerrainStagingRing12.GenerationsHeld;

    /// <summary>
    ///     Which set a live frame draws (part C, R3; Ours): the set wider than the game's when it is the width plan's
    ///     drawn set, has been drawn before, hides no level this frame and has been so for
    ///     <see cref="WiderSetSettleFrames" /> live frames in a row (fix pass BEH-6); otherwise the game-width set,
    ///     which its own residency keeps current every frame and which is what the game itself shows. One set is drawn
    ///     whole, and every pass of the frame (color, shadow, mirror) draws the set the color pass chose. A wider set
    ///     that is only filling (the plan's candidate) is never drawn before the plan switches to it.
    /// </summary>
    /// <param name="drawnLevel0Width">The width plan's drawn width (<c>TerrainClipmapWidthPlan.DrawnWidth</c>).</param>
    /// <param name="widerSetHasDrawn">The drawn wider set's residency has switched its first generation.</param>
    /// <param name="widerHiddenLevels">That residency's <c>HiddenLevels</c> this frame (bit L for level L).</param>
    /// <param name="framesWhole">
    ///     The consecutive live frames, this one included, in which the wider set had drawn and hid no level (the
    ///     caller's count: 0 after any frame that broke it).
    /// </param>
    /// <returns>True to draw the wider set; false to draw the game-width set.</returns>
    internal static bool DrawsWiderSet(int drawnLevel0Width, bool widerSetHasDrawn, int widerHiddenLevels,
        int framesWhole)
    {
        return drawnLevel0Width > TerrainClipmapFrame.GameLevel0Width && widerSetHasDrawn && widerHiddenLevels == 0 &&
               framesWhole >= WiderSetSettleFrames;
    }
}
