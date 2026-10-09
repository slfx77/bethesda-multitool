using BethesdaMultitool.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Models.Catalog;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The static description of the Daggerfall RMB exterior block scene reader, <c>bmt.daggerfall.rmb</c> (cut-2 SCENE-3D
///     plan, slice S4; placement rules completed by RE-31): its format id, its source bound and its format metadata, whose
///     admission rules state the dimension (<see cref="SceneDimension" />), the placement, vertical, frame, flat, person,
///     marker, exterior and ground rules, and what stays native.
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
        "Ry(-yaw), the mesh by Rz(C) Rx(A) Ry(-(B + sub-block yaw)); a misc model: the far-edge origin plus its " +
        "position, the mesh by Rz(C) Rx(A) Ry(-B), " + DaggerfallRmbSceneUnits.MiscRotationRuleId + ", A, B and C the " +
        "record's +0x30/+0x34/+0x38; heights by " + DaggerfallRmbSceneUnits.VerticalRuleId + "); an unresolved id stays " +
        "a native row");

    /// <summary>The vertical rule.</summary>
    public static ModelStaticAdmissionRule VerticalRule { get; } = new(DaggerfallRmbSceneUnits.VerticalRuleId,
        "every model and flat placement",
        "FALL.EXE's heights over one flat ground at H = 0 (the location's flattened terrain): a block-level model or " +
        "flat at its stored y, a sub-block's models and flats at y - 6 (FALL.EXE 1.07; 1.0 uses y - 4), Y down; the " +
        "absolute terrain height and 1.07's mesh-height lift of a sub-block model with y > 0 and ObjectId1 > 10 (no retail " +
        "exterior model) are not modeled");

    /// <summary>The frame rule: one statement of the scene's proper frame.</summary>
    public static ModelStaticAdmissionRule FrameRule { get; } = new(DaggerfallRmbSceneUnits.FrameRuleId,
        "every model and flat placement",
        "the scene maps FALL.EXE's block by Q = diag(1, -1, -1) plus 4096 block units along z (the block's far edge at " +
        "z = 0), the map the reader normalizes each mesh by, so the scene is a proper image of the engine's block and " +
        "every model placement is a rotation (Q R Q, determinant +1); the only reflection is the engine's own sub-block " +
        "position about the far edge, which is part of the placement, never of a mesh; no reflected-face rule is declared");

    /// <summary>The flat rule.</summary>
    public static ModelStaticAdmissionRule FlatRule { get; } = new("bmt.daggerfall.rmb.flats",
        "a flat of the block's own or of a sub-block's exterior set that FALL.EXE draws in its default state (" +
        DaggerfallRmbSceneFlatPlan.RuleId + ") and whose texture names a drawable record of a TEXTURE.nnn companion",
        "FALL.EXE's mode-4 quad of the record's frame 0 with the RDB size rule (one draw path), NOT lifted (its bottom on " +
        "the stored position); a block flat lit (TEXTURE.210 included) at the far-edge origin plus its position with no " +
        "turn, archives 502 to 504 and 510 drawn from the climate's nature archive with the record masked to 6 bits; a " +
        "sub-block flat composed like a model offset (" + DaggerfallRmbSceneUnits.SubBlockFlatRuleId + ", which puts most " +
        "retail ones outside their block, as the engine does) and lit but for TEXTURE.210, drawn full bright; a " +
        "double-sided masked camera-plane billboard locked about +Y; a block flat with a faction word is the person " +
        "object FALL.EXE makes of it, drawn the same way with its own texture (" + DaggerfallPersonFlats.RuleId + "); a " +
        "texture word of 0 or 0xFFFF stays a native row");

    /// <summary>The texture variant rule (B5).</summary>
    public static ModelStaticAdmissionRule TextureVariantRule { get; } = new(DaggerfallTextureVariants.RuleId,
        "a placed model's textured plane",
        "drawn from the TEXTURE set FALL.EXE's sub_145CD picks in an exterior: a stored set whose number modulo 100 is 2, 7, " +
        "9, 12, 14, 17, 26, 35, 38, 42, 58, 61, 64, 69 or 74 (74 only for records 0 to 2) as the climate's digit x 100 + that " +
        "number, plus 1 under weather 5 (not for 74), every other set as stored; the weather byte is the " +
        DaggerfallRmbSceneModelReader.WeatherOption + " option, not 5 by default; the presentation row states the context");

    /// <summary>The person rule (B5).</summary>
    public static ModelStaticAdmissionRule PersonRule { get; } = new(DaggerfallPersonFlats.RuleId,
        "a block flat whose word at +0xE (its faction) is not 0",
        "the kind-8 person FALL.EXE makes of it (sub_845f1), drawn like a misc flat (mode 4, scale base 0x100, " +
        "brightness 0, by day and by night) with the flat's own texture at the flat's position, under the flat's " +
        "identity, and kept in the " + DaggerfallRmbSceneNativeState.PersonsKind + " row with its faction and what " +
        "FLATS.CFG's '?' gate would do; the scene shows the default state, a location entered in play with no " +
        "DAGGER.GRD, where the gate hides nobody (it hides a '?' person under DAGGER.GRD and when the location is built " +
        "while a save loads)");

    /// <summary>The marker rule.</summary>
    public static ModelStaticAdmissionRule MarkerRule { get; } = new("bmt.daggerfall.rmb.markers",
        "a TEXTURE.199 flat of the block's own or of a sub-block's exterior set",
        "an editor marker FALL.EXE draws only with the marker option, so it is never a billboard: kept in the " +
        DaggerfallRmbSceneNativeState.MarkersKind + " row with its engine and document positions (and, for a sub-block " +
        "marker of record 10, 11, 15, 16, 18 or 19, the object FALL.EXE creates there)");

    /// <summary>The exterior rule.</summary>
    public static ModelStaticAdmissionRule ExteriorRule { get; } = new("bmt.daggerfall.rmb.exterior",
        "a sub-block's interior object set, and a sub-block exterior's section-3, people and door records",
        "kept as native counts (and raw bytes with full native detail), not drawn: the scene is the block's exterior, " +
        "as the legacy classic block export draws it (DaggerfallBlockSceneAssembler with interior = false); no retail " +
        "exterior set holds a section-3, person or door record");

    /// <summary>The ground rule.</summary>
    public static ModelStaticAdmissionRule GroundRule { get; } = new("bmt.daggerfall.rmb.ground",
        "the 16 x 16 ground tile and scenery grids and the 64 x 64 automap",
        "the ground drawn once per scene (" + DaggerfallRmbSceneGround.GeometryRuleId + "): each stamped tile a flat " +
        "quad at H = 0 of its record in the climate's ground set, oriented by FALL.EXE's jump tables, the tiles left to " +
        "the generated terrain not drawn; each scenery byte FALL.EXE draws a nature flat for placed at its tile's " +
        "north-west vertex (" + DaggerfallRmbSceneGround.SceneryRuleId + "); both in the default-off scene.terrain " +
        "layer set; the climate set is the reader's input, the presentation default (" + DaggerfallRmbClimate.RuleId +
        ") when none is given; the automap is kept in the block row (its SHA-256)");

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
            VerticalRule,
            FrameRule,
            TextureVariantRule,
            FlatRule,
            PersonRule,
            MarkerRule,
            ExteriorRule,
            GroundRule,
            BlockStateRule
        ]);
}
