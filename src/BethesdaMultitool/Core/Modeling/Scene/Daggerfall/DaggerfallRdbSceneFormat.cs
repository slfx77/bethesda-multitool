using BethesdaMultitool.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Models.Catalog;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The static description of the Daggerfall dungeon block scene reader, <c>bmt.daggerfall.rdb</c> (cut-2 SCENE-3D plan,
///     slice S3): its format id, its source bound and its format metadata, whose admission rules state the dimension
///     (<see cref="SceneDimension" />), the placement, frame, loaded-list, grid-deletion, flat, person and marker rules,
///     and what stays native.
/// </summary>
internal static class DaggerfallRdbSceneFormat
{
    /// <summary>The reader's format id.</summary>
    public const string FormatId = "bmt.daggerfall.rdb";

    /// <summary>The reader's display name.</summary>
    public const string DisplayName = "Daggerfall RDB dungeon block (scene)";

    /// <summary>
    ///     The largest block the reader loads: 256 KiB (Assumed; the largest of the 187 retail RDB records is 52,514 bytes).
    ///     The dungeon reader reads each of its blocks under the same bound.
    /// </summary>
    public const int MaximumSourceBytes = 256 * 1024;

    /// <summary>The supported-variant description.</summary>
    public const string Variant =
        "one RDB record of BLOCKS.BSA (or a loose .RDB): a 20-byte header whose +12 object-root offset is exactly 9,532, " +
        "750 model reference slots, 750 model data words, a 512-byte object header, one root per object list and the " +
        "doubly linked object chains with their model, flat and light resources and chained actions";

    /// <summary>The unit policy text.</summary>
    public const string UnitPolicy =
        "the Daggerfall XnGine row, 1/10,240 m per native mesh unit (Assumed, RE-2); block positions are scaled by 256 " +
        "into the meshes' native units, so the scene keeps the meshes' units and +Y-up basis";

    /// <summary>The model placement rule (shared with the dungeon reader).</summary>
    public static ModelStaticAdmissionRule PlacementRule { get; } = new("bmt.daggerfall.rdb.placements",
        "a model object whose slot in the block's 750-entry reference table holds a numbered ARCH3D id that resolves as a " +
        "companion (ARCH3D.BSA, then a loose record named by the id)",
        "one placement of the id's cut-1c XnGine document (one document per distinct id, shared by the composer), " +
        "transformed by " + DaggerfallSceneUnits.PlacementRuleId + "; an unresolved id or slot stays a native row");

    /// <summary>The frame rule (shared with the dungeon reader): one statement of the scene's proper frame.</summary>
    public static ModelStaticAdmissionRule FrameRule { get; } = new(DaggerfallSceneUnits.FrameRuleId,
        "every model and flat placement and every light position",
        "the scene maps FALL.EXE's world by Q = diag(1, -1, -1) plus 2048 block units along z, the map the reader " +
        "normalizes each mesh by, so the scene is a proper image of the engine's world and every model placement is a " +
        "rotation (Q R Q, determinant +1); nothing is reflected and no reflected-face rule is declared (FALL.EXE " +
        "displays its native frame right-handed, RE-26)");

    /// <summary>The loaded-lists rule (shared with the dungeon reader).</summary>
    public static ModelStaticAdmissionRule LoadedListsRule { get; } = new(DaggerfallSceneBlock.LoadedListsRuleId,
        "an object in an object list FALL.EXE's load_dungeon_block never walks (it walks only lists j x width + i for " +
        "i, j in {0, 1})",
        "kept as a native row with its fields and the reason, and not drawn by default: the game never loads it (78 " +
        "retail models, possibly cut content; no retail flat); a model is also placed in the default-off " +
        DaggerfallSceneBlock.EditorLayerSet + " layer set (owner ruling 2026-10-14), which a viewer's Layers " +
        "settings or --include editor show");

    /// <summary>The grid-deletion rule (shared with the dungeon reader).</summary>
    public static ModelStaticAdmissionRule GridDeletionRule { get; } = new(DaggerfallSceneBlock.GridDeletionRuleId,
        "a model in a loaded list whose reference slot's first three characters read 703 or 704 as C atoi takes them " +
        "(retail: the slot text 70300 alone, 144 records in 142 blocks)",
        "in a dungeon whose MAPS.BSA grid entry for the block is not (0, 0): kept as a native row with its fields and " +
        "the reason, and placed only in the default-off " + DaggerfallSceneBlock.EditorLayerSet + " layer set (owner " +
        "ruling 2026-10-14), since FALL.EXE's rdb_parse_objects creates it and deletes it again (7,214 retail " +
        "placements in 3,446 dungeons); at (0, 0), and in a block read alone, drawn: the deletion needs the grid " +
        "entry, which a block read alone does not have (the start flag plays no part)");

    /// <summary>The flat rule (shared with the dungeon reader).</summary>
    public static ModelStaticAdmissionRule FlatRule { get; } = new("bmt.daggerfall.rdb.flats",
        "a flat object whose texture names a drawable record of a TEXTURE.nnn companion",
        "FALL.EXE's mode-4 quad of the record's frame 0 (RE-26): (w x f) >> 1 native units either side and h x f tall " +
        "with f = (256 + the record's ScaleX) & 0xFFFF on both axes, its bottom 256 L below the stored position where " +
        "L = floor(trunc((256 + ScaleX) h / 256) / 2) is rdb_parse_objects' lift; a double-sided masked quad (palette " +
        "index 0 transparent: FALL.EXE's flat rasterizers skip texel 0); a camera-plane billboard locked about +Y (all " +
        "flats parallel, never toward the camera position); TEXTURE.210 unlit (drawn full bright); a record whose 16-bit " +
        "factor is 0 draws nothing and stays a native row, and a wrapped factor is drawn as the engine computes it, both " +
        "reported; a TEXTURE.199 flat is no billboard (" + DaggerfallRdbMarkers.RuleId + "); a person flat is drawn the " +
        "same way (" + DaggerfallPersonFlats.RuleId + ")");

    /// <summary>The texture variant rule (shared with the dungeon reader, B5).</summary>
    public static ModelStaticAdmissionRule TextureVariantRule { get; } = new(DaggerfallTextureVariants.RuleId,
        "a placed model's textured plane",
        "drawn from the TEXTURE set FALL.EXE's sub_145CD picks in a dungeon: 74 (records 0 to 2) as the climate's digit x " +
        "100 + 74, 168 as digit x 100 + 68, and 119, 120, 122, 123 and 124 from the dungeon's five-word table (sub_1478f: " +
        "srand(location id), Watcom's rand); a dungeon takes its climate from CLIMATE.PAK at its origin, a block read alone " +
        "the presentation default climate 231 and the game-start table, which keeps 119 to 124; the meshes row states the " +
        "context");

    /// <summary>The person rule (shared with the dungeon reader, B5).</summary>
    public static ModelStaticAdmissionRule PersonRule { get; } = new(DaggerfallPersonFlats.RuleId,
        "a loaded flat outside TEXTURE.199 whose byte +0xA is 0x1D",
        "the kind-8 person FALL.EXE makes of it (sub_845f1), drawn like every RDB flat, so it stays the flat's " +
        "billboard; kept as well in the " + DaggerfallSceneNativeState.PersonsKind + " row with its faction (byte +4 | " +
        "byte +5 << 8) and what FLATS.CFG's '?' gate would do; the scene shows the default state, where the gate hides " +
        "nobody (it hides a '?' person under DAGGER.GRD and when the dungeon is built while a save loads); byte +0xA is " +
        "no action");

    /// <summary>The marker rule (shared with the dungeon reader): TEXTURE.199 flats as marker rows (B5).</summary>
    public static ModelStaticAdmissionRule MarkerRule { get; } = new(DaggerfallRdbMarkers.RuleId,
        "a TEXTURE.199 flat (the set its own header names \" Editor Requred Flats\")",
        "kept in the " + DaggerfallSceneNativeState.MarkersKind + " row with its role (start, quest, random or fixed " +
        "monster, treasure, random flat or plain), its fields, its positions and, in a dungeon, its serial, and drawn as " +
        "nothing: FALL.EXE makes it a kind-0x22 object drawn only with the 'marker' option; a record-10 flat outside the " +
        "dungeon's start slot is no object at all and keeps only its flats row; a block read alone keeps its record-10 " +
        "flat as a start marker and says why (no grid entry)");

    /// <summary>The light rule (shared with the dungeon reader).</summary>
    public static ModelStaticAdmissionRule LightRule { get; } = new("bmt.daggerfall.rdb.lights",
        "a light object",
        "kept as a native row (position, radius, two undecoded words) until Shared's SceneLight (SA-L1) exists");

    /// <summary>The action rule (shared with the dungeon reader).</summary>
    public static ModelStaticAdmissionRule ActionRule { get; } = new("bmt.daggerfall.rdb.actions",
        "an action chained from a model, or a flat's action byte and link (not a TEXTURE.199 marker's byte, nor a " +
        "person's 0x1D)",
        "kept as a native row (axis, duration, magnitude, flags and the linked object) until Shared's SceneMarker " +
        "(SA-L2) exists; the action never moves its model");

    /// <summary>The block-state rule.</summary>
    public static ModelStaticAdmissionRule BlockStateRule { get; } = new("bmt.daggerfall.rdb.block-state",
        "the header, the reference table, the model data words, the object header and its unknown list",
        "kept in the bmt.daggerfall.rdb.block native row (raw bytes with full native detail)");

    /// <summary>The format metadata the catalog and <c>scene info</c> read.</summary>
    public static ModelSourceFormatMetadata Metadata { get; } = new(DisplayName, [Variant], DaggerfallSceneUnits.Units,
        UnitPolicy,
        [
            SceneDimension.ThreeDRule,
            PlacementRule,
            FrameRule,
            LoadedListsRule,
            GridDeletionRule,
            TextureVariantRule,
            FlatRule,
            PersonRule,
            MarkerRule,
            LightRule,
            ActionRule,
            BlockStateRule
        ]);
}
