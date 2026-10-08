using Slfx77.Multitool.Core.Models.Catalog;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The static description of the Daggerfall RMB exterior block scene reader, <c>bmt.daggerfall.rmb</c> (cut-2 SCENE-3D
///     plan, slice S4): its format id, its source bound and its format metadata, whose admission rules state the dimension
///     (<see cref="SceneDimension" />), the placement, frame, flat, exterior and ground rules, and what stays native.
/// </summary>
internal static class DaggerfallRmbSceneFormat
{
    /// <summary>The reader's format id.</summary>
    public const string FormatId = "bmt.daggerfall.rmb";

    /// <summary>The reader's display name.</summary>
    public const string DisplayName = "Daggerfall RMB exterior block (scene)";

    /// <summary>
    ///     The largest block the reader loads: 256 KiB, the RDB bound (Assumed; the largest of the 920 retail RMB records is
    ///     CUSTAA43.RMB, 95,708 bytes, receipt <c>rmb_census.json</c>). The location composition reads each of its blocks
    ///     under the same bound.
    /// </summary>
    public const int MaximumSourceBytes = 256 * 1024;

    /// <summary>The supported-variant description.</summary>
    public const string Variant =
        "one RMB record of BLOCKS.BSA (or a loose .RMB): the 6,776-byte FLD header (three counts, 32 sub-block " +
        "positions, 32 building records, 32 unknown words, 32 declared sub-block sizes, the 16 x 16 ground tile and " +
        "scenery grids, the 64 x 64 automap and 33 names), the used sub-blocks (an exterior and an interior object set " +
        "each, advanced by the declared size), then the block's own 66-byte models and 17-byte flats, ending exactly at " +
        "the record's last byte";

    /// <summary>The unit policy text.</summary>
    public const string UnitPolicy =
        "the Daggerfall XnGine row, 1/10,240 m per native mesh unit (Assumed, RE-2); block positions are scaled by 256 " +
        "into the meshes' native units, so the scene keeps the meshes' units and +Y-up basis";

    /// <summary>The model placement rule.</summary>
    public static ModelStaticAdmissionRule PlacementRule { get; } = new("bmt.daggerfall.rmb.placements",
        "a sub-block's exterior model, or one of the block's own (misc) models, whose ARCH3D id (ObjectId1 x 100 + " +
        "ObjectId2) resolves as a companion (ARCH3D.BSA, then a loose record named by the id)",
        "one placement of the id's cut-1c XnGine document (one document per distinct id, shared by the composer), " +
        "transformed by " + DaggerfallRmbSceneUnits.PlacementRuleId + " (a sub-block model: FALL.EXE's composition, the " +
        "sub-block position reflected about the block's far edge and the model offset turned by the sub-block's " +
        "Ry(-yaw), the mesh by Ry(-(model yaw + sub-block yaw)); a misc model: the far-edge origin plus its position, " +
        "the mesh by Ry(-yaw), " + DaggerfallRmbSceneUnits.MiscRotationRuleId + "); an unresolved id stays a native row");

    /// <summary>The frame rule: one statement of the scene's proper frame.</summary>
    public static ModelStaticAdmissionRule FrameRule { get; } = new(DaggerfallRmbSceneUnits.FrameRuleId,
        "every model and flat placement",
        "the scene maps FALL.EXE's block by Q = diag(1, -1, -1) plus 4096 block units along z (the block's far edge at " +
        "z = 0), the map the reader normalizes each mesh by, so the scene is a proper image of the engine's block and " +
        "every model placement is a rotation (Q R Q, determinant +1); the only reflection is the engine's own sub-block " +
        "position about the far edge, which is part of the placement, never of a mesh; no reflected-face rule is declared");

    /// <summary>The flat rule.</summary>
    public static ModelStaticAdmissionRule FlatRule { get; } = new("bmt.daggerfall.rmb.flats",
        "one of the block's own (misc) flats whose texture names a drawable record of a TEXTURE.nnn companion",
        "FALL.EXE's mode-4 quad of the record's frame 0 with the RDB size rule (one draw path), NOT lifted (its bottom on " +
        "the stored position) and lit (TEXTURE.210 included), placed at the far-edge origin plus its position with no " +
        "turn; a double-sided masked camera-plane billboard locked about +Y; editor flats (TEXTURE.199, which FALL.EXE " +
        "skips in RMB flat lists without the 'marker' option) join the default-off editor layer set; a sub-block's " +
        "exterior flat stays a native row (FALL.EXE's composition of a sub-block flat was not read)");

    /// <summary>The exterior rule.</summary>
    public static ModelStaticAdmissionRule ExteriorRule { get; } = new("bmt.daggerfall.rmb.exterior",
        "a sub-block's interior object set, and a sub-block exterior's section-3, people and door records",
        "kept as native counts (and raw bytes with full native detail), not drawn: the scene is the block's exterior, " +
        "as the legacy classic block export draws it (DaggerfallBlockSceneAssembler with interior = false); no retail " +
        "exterior set holds a section-3, person or door record");

    /// <summary>The ground rule.</summary>
    public static ModelStaticAdmissionRule GroundRule { get; } = new("bmt.daggerfall.rmb.ground",
        "the 16 x 16 ground tile and scenery grids and the 64 x 64 automap",
        "kept in the block row, not drawn: a tile names a record of the location's climate texture set, which the block " +
        "alone does not state, the grid's orientation in the block was not read from FALL.EXE, and the legacy export " +
        "draws them only as diagnostic PNGs");

    /// <summary>The block-state rule.</summary>
    public static ModelStaticAdmissionRule BlockStateRule { get; } = new("bmt.daggerfall.rmb.block-state",
        "the FLD header's building records, unknown words, names and the sub-block records' trailing bytes",
        "kept in the " + DaggerfallRmbSceneNativeState.BlockKind + " native row (raw bytes with full native detail)");

    /// <summary>The format metadata the catalog and <c>scene info</c> read.</summary>
    public static ModelSourceFormatMetadata Metadata { get; } = new(DisplayName, [Variant], DaggerfallRmbSceneUnits.Units,
        UnitPolicy,
        [
            SceneDimension.ThreeDRule,
            PlacementRule,
            FrameRule,
            FlatRule,
            ExteriorRule,
            GroundRule,
            BlockStateRule
        ]);
}
