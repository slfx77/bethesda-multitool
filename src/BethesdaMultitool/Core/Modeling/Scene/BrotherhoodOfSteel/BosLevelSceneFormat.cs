using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models.Catalog;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The static description of the Fallout: Brotherhood of Steel level scene reader, <c>bmt.bos.level</c> (BoS level
///     plan, slice S4; docs/design/bos-level-implementation-plan-20261007.md and docs/formats/bos-level-worlds.md): its
///     format id, its bounds, the ids of every rule it follows, and its format metadata, whose admission rules state the
///     dimension (<see cref="SceneDimension" />), what each source structure becomes, and every Assumed rule.
/// </summary>
internal static class BosLevelSceneFormat
{
    /// <summary>The reader's format id.</summary>
    public const string FormatId = "bmt.bos.level";

    /// <summary>The source format of the world document the reader composes (an intermediate the composition re-states).</summary>
    public const string WorldFormatId = "bmt.bos.level.world";

    /// <summary>The reader's display name.</summary>
    public const string DisplayName = "Fallout: Brotherhood of Steel level (scene)";

    /// <summary>
    ///     The largest level <c>.DDF</c> the reader loads: 1 MiB (<see cref="BosLevelLocator.MaxDataFileLength" />; the
    ///     largest retail level file is 260,096 bytes). The disc-image source of the <c>scene</c> command uses the same bound.
    /// </summary>
    public const int MaximumSourceBytes = BosLevelLocator.MaxDataFileLength;

    /// <summary>
    ///     The most bytes one companion clump is read whole into memory when its source serves no seekable file stream:
    ///     64 MiB (the largest retail <c>_T</c> clump is 37 MB). A file stream is read by header, table and section only.
    /// </summary>
    public const int MaximumClumpBytes = 64 * 1024 * 1024;

    /// <summary>The largest texture pack section read: 64 MiB (the largest retail pack, LAB_1B's, is 31,189,056 bytes).</summary>
    public const int MaximumPackBytes = 64 * 1024 * 1024;

    /// <summary>The largest slot-7 water texture section read: 1 MiB (both retail water textures are 5,456 bytes).</summary>
    public const int MaximumWaterTextureBytes = 1024 * 1024;

    /// <summary>
    ///     The largest placement list section read: 1 MiB (the largest retail list, BRDG_2's, is 70,875 bytes;
    ///     scripts/census_placements.py).
    /// </summary>
    public const int MaximumPlacementBytes = 1024 * 1024;

    /// <summary>
    ///     The most texels (width x height summed over the images bound) one level read binds: 128 Mi. The largest retail
    ///     level binds 51,196,863 (LAB_1, scripts/census_memory.py). An element past the budget is untextured with a
    ///     diagnostic, in an inspection read too, so both purposes bind the same images; the memory pre-pass charges the
    ///     whole budget (<see cref="BosLevelSceneMemory" />).
    /// </summary>
    public const long MaximumTexels = 128L * 1024 * 1024;

    /// <summary>
    ///     The most vertices one level's world document holds, summed over the drawn elements' primitives (a water quad
    ///     counts 4): 4 Mi. The largest retail level holds 762,806 (LAB_2B, scripts/census_level_scene.py). A level past
    ///     it is refused (NotSupportedException); the memory pre-pass charges at most this many
    ///     (<see cref="BosLevelSceneMemory" />).
    /// </summary>
    public const long MaximumVertices = 4L * 1024 * 1024;

    /// <summary>The orientation rule every kept triangle follows.</summary>
    public const string OrientationRuleId = "bmt.bos.level.orientation/1";

    /// <summary>The orientation rule's text.</summary>
    public const string OrientationRule =
        "each kept strip triangle (three defined slots holding three different pool vertices, spec 6.4) is oriented by " +
        "its vertex normals, as the plan rules: its geometric normal g = (p1 - p0) x (p2 - p0) of the stored positions " +
        "against the sum s of its three stored normals (raw integers); g . s > 0 keeps the strip order, g . s < 0 swaps " +
        "corners 2 and 3; a zero-area triangle (g = 0), a zero normal sum (s = 0) and a perpendicular one (g . s = 0) keep " +
        "the strip order and are counted, because winding carries no facing on either console (spec 8) and the PS2 " +
        "microcode has no backface test; every material is double-sided (no culling, SceneCullMode.None in Shared's terms)";

    /// <summary>The normal repair rule (Assumed).</summary>
    public const string NormalRepairRuleId = "bmt.bos.level.normal-repair/1";

    /// <summary>The stored normal length below which a normal is repaired: half of the 127 scale spec 6.5 states (Assumed).</summary>
    public const int ShortNormalLength = 64;

    /// <summary>The normal repair rule's text.</summary>
    public const string NormalRepairRule =
        "Assumed: a stored normal (V3-8, divided by 127, spec 6.5) is normalized; one of length 0, or below 64 (half the " +
        "127 scale; retail lengths are 127 to 128.85 except 36,167 zero, 158 between 1 and 49.7 and 213 between 80 and " +
        "108.7, per element reference), is recomputed as the sum of its incident kept triangles' geometric normals as " +
        "emitted, each turned to agree with the largest incident one and weighted by its area, normalized; a vertex " +
        "whose incident triangles all have zero area takes +Z; every case is counted (bmt.bos.level.geometry)";

    /// <summary>The water rule (partly Assumed).</summary>
    public const string WaterRuleId = "bmt.bos.level.water/1";

    /// <summary>The water rule's text.</summary>
    public const string WaterRule =
        "a water element (flags 0x0081, spec 10) is a flat quad over the engine's square: corner (round(minX), " +
        "round(minY)), side round(maxX - minX) on both axes, at height pz / 4 [C 0x001AC6B8]; round to nearest, ties to " +
        "even (Assumed; no retail bound lies at a half, so the tie rule is not exercised); textured with the level's slot-7 " +
        "texture through a blend material; Assumed: one texture repeat per tile, u along +X and v along +Y from the " +
        "(minX, minY) corner (how the texture maps over the 31 x 31 grid is not established, spec 10 [U]); the tint (PS2 " +
        "fields not established, spec 2.3 [U]) and the ripple simulation are not applied: the quad is the static rest state";

    /// <summary>The water texture's alpha rule.</summary>
    public const string WaterAlphaRule =
        "the slot-7 texture is a PS2 .tex (BosTexture); its CLUT alpha is read with BosTexture's GS convention, 0x80 = " +
        "opaque, scaled a x 255 / 128 (or 0 / 255 when every sampled alpha is 0 or 1), written as the PNG's tRNS";

    /// <summary>The marker rule.</summary>
    public const string MarkerRule =
        "a placement (spec 14) whose name is a special position name (Player1, waypoint, routepoint, Trigger, poketrigger) " +
        "or keys a record of the level .DDF becomes one non-drawing node (Marker role, no mesh) at its x, y, z (world " +
        "units) under the markers node, the member of the default-off scene.markers layer; the angle is kept raw (its " +
        "axis and sign are not established, spec 14.2 [U]); the three light names (their x, y, z are a color or a " +
        "direction), unresolved and unnamed entries stay native rows";

    /// <summary>The untextured rule.</summary>
    public const string UntexturedRule =
        "an element with texture cell 0 (764 retail elements), or whose descriptor does not resolve, read or decode, is " +
        "drawn with the untextured material (white, double-sided, lit); without a descriptor its UVs are texel units " +
        "(U / 16, V / 16), since no width or height normalizes them";

    /// <summary>The supported-variant description.</summary>
    public const string Variant =
        "a PS2 level .DDF (one class-8 level record, docs/formats/bos-level-worlds.md sections 1 and 2) with its " +
        "<code>.CLP (world section, placement list, slot-7 water texture) and <code>_T.CLP (texture pack, section 9) " +
        "resolved as companions; the world's elements drawn from their VIF packets (sections 4 to 6), textured from the " +
        "pack (section 9), water as flat quads (section 10), placements as markers (section 14)";

    /// <summary>The unit policy text.</summary>
    public const string UnitPolicy =
        "the BoS world unit, metric scale not established (spec 16 [U]): units Unknown (factor 1, provenance Unknown); " +
        "element vertices are the stored quarter units divided by 4 (exact in float32) and placed by [R | R p / 4], so " +
        "element bounds, placements and the water squares share the world unit; basis +Z up (spec 16), handedness Unknown " +
        "until V-HAND";

    /// <summary>The format metadata the catalog and <c>scene info</c> read.</summary>
    public static ModelSourceFormatMetadata Metadata { get; } = new(DisplayName, [Variant], BosLevelSceneUnits.Units,
        UnitPolicy,
        [
            SceneDimension.ThreeDRule,
            new ModelStaticAdmissionRule("bmt.bos.level.elements",
                "a drawable world element (flag 0x0080 clear) whose VIF packet walks and whose batches assemble (spec 6)",
                "one node per element, transform [R | R p / 4] (R the element's rotation in the XY plane as stored, " +
                "spec 5.2 and 5.3; p its position in quarter units), and its own mesh of the packet's kept triangles " +
                "with positions stored / 4; each distinct packet is decoded once and its arrays reused; mirrored codes " +
                "1, 2, 4 and 7 keep their negative-determinant transforms and a non-unit cosine/sine (BAR element 22) is " +
                "applied as stored; one vertex per distinct (pool vertex, slot UV) of a batch's kept triangles"),
            new ModelStaticAdmissionRule(OrientationRuleId, "every kept triangle", OrientationRule),
            new ModelStaticAdmissionRule(NormalRepairRuleId, "a stored normal of length 0 or below 64", NormalRepairRule),
            new ModelStaticAdmissionRule("bmt.bos.level.textures",
                "a textured element (cell != 0) whose descriptor resolves in the level's texture pack (spec 9)",
                "one palettized image (an indexed PNG of the decoded indices and the logical palette's RGB, no tRNS, on a " +
                "conversion read; an inspection read decodes no pixel) and one material, OPAQUE and double-sided; the " +
                "palette keeps its raw alpha (PS2 0..0x80), whose meaning is not established (spec 17.2): " +
                "SceneAlphaMeaning.Unknown; UVs u = U / (16 width), v = V / (16 height), v down (spec 6.5)"),
            new ModelStaticAdmissionRule("bmt.bos.level.untextured", "cell 0, or a descriptor that does not resolve",
                UntexturedRule),
            new ModelStaticAdmissionRule(WaterRuleId, "a water element (flags 0x0081)", WaterRule + "; " + WaterAlphaRule),
            new ModelStaticAdmissionRule("bmt.bos.level.passes",
                "flag 0x0010 (the environment-mapped second pass) and flag 0x0400 (the alpha-tested cutout)",
                "kept as native rows only (bmt.bos.level.passes, with the packet's raw DIRECT register writes) until " +
                "V-ALPHA; the element's material stays OPAQUE"),
            new ModelStaticAdmissionRule("bmt.bos.level.markers", "a placement that is a position", MarkerRule),
            new ModelStaticAdmissionRule("bmt.bos.level.world-state",
                "the kd-tree, the ground tables, the shadow mask, the region at 0xB8, the element groups and the automap",
                "kept as native rows (bmt.bos.level.world, raw bytes with full native detail); the ground becomes the " +
                "collision layer in slice S7 (scene.collision is empty)"),
            new ModelStaticAdmissionRule("bmt.bos.level.master-table",
                "a .DDF holding more than one level record (ALL.DDF: 85)",
                "declined (Unsupported): master table, not a level"),
            new ModelStaticAdmissionRule("bmt.bos.level.xbox",
                "an Xbox world (its drawable elements' +0x08 words are 1), and Xbox LAB_2b (no world on the disc)",
                "declined (Unsupported): the Xbox branch is slice S5; LAB_2b: the Xbox disc ships no world")
        ]);
}
