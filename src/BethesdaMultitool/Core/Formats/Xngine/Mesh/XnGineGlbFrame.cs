namespace BethesdaMultitool.Core.Formats.Xngine.Mesh;

/// <summary>
///     How <see cref="XnGineMeshGlbExporter" /> carries a source's Y-down coordinates into glTF's right-handed, Y-up
///     frame. Each caller states the frame of the engine its geometry comes from.
/// </summary>
internal enum XnGineGlbFrame
{
    /// <summary>
    ///     The XnGine engines' native frame (Daggerfall, Battlespire, Redguard): +X right, +Y down, +Z into the screen
    ///     at zero camera angles, which FALL.EXE (RE-26), GAME.EXE (RE-27) and RG.EXE (RG-C1) all display RIGHT-HANDED
    ///     (read from each executable on 2026-10-06; the one inferred link, shared by all three, is the DOS raster's
    ///     top-left origin). The proper map is the half turn about X, Q = diag(1, -1, -1): a point (x, y, z) goes out
    ///     as (x, -y, -z), a normal likewise, and every triangle keeps its index order, so the front a mesh's stored
    ///     corner order defines stays the front.
    /// </summary>
    HalfTurnAboutX,

    /// <summary>
    ///     Arena's voxel levels (<c>ArenaSceneAssembler</c>), which are not XnGine meshes: Y negated alone,
    ///     F = diag(1, -1, 1), and every triangle's second and third index exchanged so its winding survives the
    ///     reflection. <c>ArenaSceneAssembler</c> builds its levels so that this map gives its documented compass frame
    ///     (+X east, +Z south, +Y up). Arena's display chirality was read from its executable on 2026-10-07 (ACD.EXE
    ///     v1.07, A.EXE v1.06 and v1.04 agree; <c>docs/formats/arena-orientation-20261007.md</c>): the native frame is
    ///     +x west, +y down, +z south, and the game shows it right-handed (facing north, east is drawn on the right;
    ///     rotation 0000:93BC, projection 0000:ADD4). The compass frame is a proper rotation of it, so this export is a
    ///     proper image of the level as the game shows it, not a mirror. (Building in the native frame and exporting
    ///     through <see cref="HalfTurnAboutX" /> would also be proper and would only turn the level 180 degrees about Y.)
    /// </summary>
    ArenaYFlip
}
