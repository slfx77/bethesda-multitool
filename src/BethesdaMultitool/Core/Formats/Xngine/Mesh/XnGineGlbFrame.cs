namespace BethesdaMultitool.Core.Formats.Xngine.Mesh;

/// <summary>
///     How <see cref="XnGineMeshGlbExporter" /> carries a source's Y-down coordinates into glTF's right-handed, Y-up
///     frame, and so how <see cref="XnGineViewerSceneAdapter" /> carries them into the viewer's Z-up frame (the same
///     glTF image, turned back by the NIF export's own -90 degree turn about X). Each caller states the frame of the
///     engine its geometry comes from. Neither consumer reverses a triangle in either frame.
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
    ///     F = diag(1, -1, 1), with every triangle's index order KEPT. <c>ArenaSceneAssembler</c> builds each face in
    ///     its compass frame (+X east, +Z south, +Y up), counter-clockwise seen from the side the face fronts, and
    ///     stores it reflected by F with that corner order unchanged, so a stored face runs clockwise about its stored
    ///     normal (the reverse of an XnGine native mesh). Applying F again returns the build frame and its orientation
    ///     exactly: each triangle fronts the side it was built to front, into the room, and agrees with its normal.
    ///     Arena's display chirality was read from its executable on 2026-10-07 (ACD.EXE v1.07, A.EXE v1.06 and v1.04
    ///     agree; <c>docs/formats/arena-orientation-20261007.md</c>): the native frame is +x west, +y down, +z south, and
    ///     the game shows it right-handed (facing north, east is drawn on the right; rotation 0000:93BC, projection
    ///     0000:ADD4). The compass frame is a proper rotation of it, so this export is a proper image of the level as the
    ///     game shows it, not a mirror. (Building in the native frame and exporting through
    ///     <see cref="HalfTurnAboutX" /> would also be proper and would only turn the level 180 degrees about Y.)
    ///     <para>
    ///         ⛔ Until 2026-10-07 this frame also exchanged each triangle's second and third index, the rule for a
    ///         mesh stored in its own frame's orientation. On the Arena assembly, whose stored order is already the
    ///         reflected order, that exchange turned every exported triangle to front away from its own normal (walls
    ///         into the solid, floors downward); the GLB's double-sided materials hid it. Positions and normals did not
    ///         change (<c>docs/formats/arena-orientation-20261007.md</c>, section 13).
    ///     </para>
    /// </summary>
    ArenaYFlip
}
