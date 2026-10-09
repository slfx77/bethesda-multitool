using Slfx77.Multitool.Core.Models.Catalog;

namespace BethesdaMultitool.Core.Modeling.Scene.Arena;

/// <summary>
///     The static description of the two Arena scene readers (cut-2 SCENE-3D plan, slice S5; owner ruling D2 of
///     2026-10-07: classic 3D goes through ModelDocument scene readers): <c>bmt.arena.mif</c>, a <c>.MIF</c> map with every
///     one of its levels, and <c>bmt.arena.rmd</c>, one <c>.RMD</c> wilderness chunk. It holds their format ids, source
///     bounds and format metadata, whose admission rules state the dimension (<see cref="SceneDimension" />), the frame,
///     what is built and what stays native.
/// </summary>
internal static class ArenaSceneFormat
{
    /// <summary>The MIF reader's format id.</summary>
    public const string MifFormatId = "bmt.arena.mif";

    /// <summary>The RMD reader's format id.</summary>
    public const string RmdFormatId = "bmt.arena.rmd";

    /// <summary>The MIF reader's display name.</summary>
    public const string MifDisplayName = "Arena MIF map (scene)";

    /// <summary>The RMD reader's display name.</summary>
    public const string RmdDisplayName = "Arena RMD wilderness chunk (scene)";

    /// <summary>
    ///     The largest map or chunk either reader loads: 1 MiB (Assumed; the largest of the 550 retail maps is 24,097
    ///     bytes and every retail RMD is at most 24,576, measured 2026-10-07 over GLOBAL.BSA and the loose files).
    /// </summary>
    public const int MaximumSourceBytes = 1024 * 1024;

    /// <summary>
    ///     The widest and deepest map the MIF reader builds, in voxels: 256 (Assumed; every one of the 554 retail map
    ///     occurrences is at most 128 x 128). A larger header is recognized and declined before any plane is decoded.
    /// </summary>
    public const int MaximumMapSide = 256;

    /// <summary>The most levels one map may carry: 64 (Assumed; RANDOM1.MIF carries the retail maximum, 32).</summary>
    public const int MaximumLevels = 64;

    /// <summary>The MIF supported-variant description.</summary>
    public const string MifVariant =
        "one .MIF map: an MHDR header (u16 size, 61 on every retail map; start points, starting level, width, depth) " +
        "then LEVL blocks whose chunks (4-byte tag, u16 size) tile the file exactly: FLOR, MAP1 and MAP2 LZHUF voxel " +
        "planes, NAME, INFO (the level's .INF), NUMF, LOCK, TRIG, TARG and the undecoded FLAT, INNS, LOOT and STOR; " +
        "loose files and GLOBAL.BSA entries, each level one scene of the document";

    /// <summary>The RMD supported-variant description.</summary>
    public const string RmdVariant =
        "one .RMD wilderness chunk named *.RMD: three 64 x 64 voxel planes (FLOR, MAP1, MAP2), stored raw (a first word " +
        "of 0 and exactly 24,576 bytes) or as word RLE (a first word of 12,288 whose packets decode exactly 12,288 words " +
        "inside the file); loose files and GLOBAL.BSA entries";

    /// <summary>The unit policy text both readers state.</summary>
    public const string UnitPolicy =
        "Arena's positional unit, 128 per voxel, as the document's native unit, 2/128 m each (Assumed, weak; design " +
        "section 4.1 Arena row, RE-5); the voxel assembly's voxel coordinates are scaled by 128, so a wall of *CEILING h " +
        "stands h native units tall";

    /// <summary>The frame rule both readers declare.</summary>
    public static ModelStaticAdmissionRule FrameRule { get; } = new(ArenaSceneUnits.FrameRuleId,
        "every level, wilderness chunk and marker position",
        "voxel (column c, row r) spans X from 128 (W - 1 - c) to 128 (W - c) and Z from 128 r to 128 (r + 1), +Y up: " +
        "+X east, +Z south, north -Z, the frame A.EXE draws (column 0 the east edge, row 0 the north edge, a proper view; " +
        "docs/formats/arena-orientation-20261007.md); the voxel assembly's Y-down mesh is mapped back by the reflection it " +
        "was built with, so nothing is reflected and no reflected-face rule is declared");

    /// <summary>The voxel geometry rule both readers declare.</summary>
    public static ModelStaticAdmissionRule GeometryRule { get; } = new("bmt.arena.voxels",
        "FLOR floors and chasms, MAP1 walls, raised platforms, transparent walls, edge walls, doors and diagonal walls, " +
        "MAP2 storeys and the interior ceiling",
        "the quads ArenaSceneAssembler builds for classic level export and the 3D pane (one decode path), one primitive " +
        "per texture slot, wound so every face fronts the open side (into the room), flat normals; the undocumented " +
        "nibbles 0xC, 0xE and 0xF are not built and stay native rows; flats are billboards (bmt.arena.flats)");

    /// <summary>The texture rule both readers declare.</summary>
    public static ModelStaticAdmissionRule TextureRule { get; } = new("bmt.arena.textures",
        "a voxel texture slot of the level's .INF (@FLOORS then @WALLS, a .SET line one slot per tile) whose .IMG or " +
        ".SET resolves loose, then in GLOBAL.BSA",
        "an indexed image of the slot (a whole .IMG, or one 64 x 64 tile of a .SET) through PAL.COL, opaque as the 3D " +
        "pane draws it, one material per slot; a missing .INF, image or palette leaves the slot's material white and " +
        "reports it; a level without INFO is textured through the default city or wilderness .INF (TCN.INF, TWN.INF), " +
        "a stated presentation default");

    /// <summary>The flat rule both readers declare (slice B11, read from ACD.EXE; <c>ArenaFlatRules</c>).</summary>
    public static ModelStaticAdmissionRule FlatRule { get; } = new("bmt.arena.flats",
        "a MAP1 word of type nibble 8 without bit 0x0200, or a FLOR word whose low byte is not 0, that the game draws " +
        "as a flat (not an ITEM[32..81] entity, not a FLOR flat the level change deletes)",
        "one camera-plane billboard node locked about +Y per flat, a child of its level's node: a quad of w x s by " +
        "h x s native units (one texel per unit; s = 4 with F bit 2, x2 with F bit 6 on an .IMG) built from its " +
        "bottom-centre anchor at the voxel's centre, at the height it stands on less its Y byte; its image the .IMG, " +
        "or the .DFA's frame 0 (bmt.xngine.frame0), through PAL.COL with index 0 transparent, sampled nearest; unlit " +
        "for F bit 3 and for every flat of an exterior in the default day, clear state; city lamps in the day state; " +
        "entities, entity-hook words and deleted FLOR flats kept as " + ArenaSceneNativeState.FlatMarkersKind +
        " rows; the animation rule, the night lamps, the light levels, the eye-height pass split and the puddle " +
        "reflection are stated in " + ArenaSceneNativeState.FlatRulesKind + ", not drawn");

    /// <summary>The MIF format metadata the catalog and <c>scene info</c> read.</summary>
    public static ModelSourceFormatMetadata MifMetadata { get; } = new(MifDisplayName, [MifVariant],
        ArenaSceneUnits.Units, UnitPolicy,
        [
            SceneDimension.ThreeDWithTwoDRule,
            FrameRule,
            GeometryRule,
            TextureRule,
            FlatRule,
            new ModelStaticAdmissionRule("bmt.arena.mif.levels",
                "every LEVL block of the map",
                "one scene per level with one node and one mesh, the starting level (MHDR, clamped into the levels the " +
                "file carries) the default scene, as the 3D and 2D panes open it"),
            new ModelStaticAdmissionRule("bmt.arena.mif.markers",
                "MHDR start points, LOCK, TRIG and TARG entries, MAP1 doors, and MAP1 walls whose texture is the .INF's " +
                "*LEVELUP, *LEVELDOWN or a *MENU slot",
                "kept as native rows (" + ArenaSceneNativeState.MarkersKind + ") with their voxel and document position " +
                "until Shared's SceneMarker (SA-L2); scene.markers stays empty"),
            new ModelStaticAdmissionRule("bmt.arena.mif.native",
                "the MHDR header, the chunk table, NAME and NUMF, and the undecoded FLAT, INNS, LOOT and STOR chunks",
                "kept in the bmt.arena.mif.map and bmt.arena.level native rows (raw bytes with full native detail)"),
            new ModelStaticAdmissionRule("bmt.arena.mif.untiled",
                "a map whose LEVL chunks do not tile the file exactly, or whose header exceeds the reader's bounds",
                "recognized and declined (Unsupported) by the probe")
        ]);

    /// <summary>The RMD format metadata the catalog and <c>scene info</c> read.</summary>
    public static ModelSourceFormatMetadata RmdMetadata { get; } = new(RmdDisplayName, [RmdVariant],
        ArenaSceneUnits.Units, UnitPolicy,
        [
            SceneDimension.ThreeDWithTwoDRule,
            FrameRule,
            GeometryRule,
            TextureRule,
            FlatRule,
            new ModelStaticAdmissionRule("bmt.arena.rmd.chunk",
                "the chunk's length word, its RLE packets and any bytes after the last packet",
                "kept in the bmt.arena.rmd.chunk native row (raw bytes with full native detail); 7 of the 70 retail " +
                "chunks carry 2 to 458 bytes after the stream, which the game does not read")
        ]);
}
