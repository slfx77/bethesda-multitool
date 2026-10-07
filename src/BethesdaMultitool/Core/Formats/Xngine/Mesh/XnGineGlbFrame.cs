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
    ///     (+X east, +Z south, +Y up). The XnGine readings above do not cover Arena, whose display chirality has not
    ///     been read from its executable, so its export keeps the map it was built for.
    /// </summary>
    ArenaYFlip
}
