using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models.Catalog;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The static description of the Fallout: Brotherhood of Steel level scene reader, <c>bmt.bos.level</c> (BoS level
///     plan, slices S4, S5, S7, S9, S9b and S9c; docs/design/bos-level-implementation-plan-20261007.md and docs/formats/bos-level-worlds.md):
///     its format id, its bounds, the ids of every rule it follows, and its format metadata, whose admission rules state
///     the dimension (<see cref="SceneDimension" />), what each source structure becomes on each console, and every
///     Assumed rule.
/// </summary>
internal static class BosLevelSceneFormat
{
    /// <summary>The reader's format id.</summary>
    public const string FormatId = "bmt.bos.level";

    /// <summary>The source format of the world document the reader composes (an intermediate the composition re-states).</summary>
    public const string WorldFormatId = "bmt.bos.level.world";

    /// <summary>The source format of a placed object's document (an intermediate the composition places per placement).</summary>
    public const string ObjectFormatId = "bmt.bos.level.object";

    /// <summary>The source format of the collision layer's ground document (an intermediate the composition places once).</summary>
    public const string GroundFormatId = "bmt.bos.level.ground";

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

    /// <summary>
    ///     The largest texture pack section read: 64 MiB (the largest retail pack, the PS2 LAB_1B's, is 31,189,056 bytes; the
    ///     Xbox LAB_1b's 31,154,240).
    /// </summary>
    public const int MaximumPackBytes = 64 * 1024 * 1024;

    /// <summary>
    ///     The largest slot-7 water texture section read: 1 MiB (both retail water textures are 5,456 bytes on the PS2 and
    ///     5,176 on the Xbox).
    /// </summary>
    public const int MaximumWaterTextureBytes = 1024 * 1024;

    /// <summary>
    ///     The largest placement list section read: 1 MiB (the largest retail list, BRDG_2's, is 70,875 bytes;
    ///     scripts/census_placements.py).
    /// </summary>
    public const int MaximumPlacementBytes = 1024 * 1024;

    /// <summary>
    ///     The largest object mesh or texture section read for a placed object: the S8 mesh readers' 4 MiB bound
    ///     (<see cref="BosMeshModelFormat.MaximumSourceBytes" />; the largest retail mesh sections are 147,264 bytes on the
    ///     PS2 and 198,094 on the Xbox).
    /// </summary>
    public const int MaximumObjectSectionBytes = BosMeshModelFormat.MaximumSourceBytes;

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

    /// <summary>The PS2 stored normal length below which a normal is repaired: half of the 127 scale spec 6.5 states (Assumed).</summary>
    public const int ShortNormalLength = 64;

    /// <summary>
    ///     The Xbox stored normal length below which a normal is repaired: half of the NORMSHORT3 scale 32,767 spec 7.2
    ///     states (Assumed).
    /// </summary>
    public const int XboxShortNormalLength = 16384;

    /// <summary>The normal repair rule's text.</summary>
    public const string NormalRepairRule =
        "Assumed: a stored normal (PS2 V3-8, divided by 127, spec 6.5; Xbox NORMSHORT3, divided by 32767, spec 7.2) is " +
        "normalized; one of length 0, or below half the console's scale (PS2 64: retail lengths are 127 to 128.85 except " +
        "36,167 zero, 158 between 1 and 49.7 and 213 between 80 and 108.7, per element reference; Xbox 16384: 2,324,080 of " +
        "2,329,616 record vertices within 1% of 32767, 5,463 zero, 73 of raw length 118 to 27,940), is recomputed as the " +
        "sum of its incident kept triangles' geometric normals as emitted, each turned to agree with the largest incident " +
        "one and weighted by its area, normalized; a vertex whose incident triangles all have zero area takes +Z; every " +
        "case is counted (bmt.bos.level.geometry)";

    /// <summary>The Xbox world UV rule.</summary>
    public const string XboxUvRuleId = "bmt.bos.level.xbox-uv/1";

    /// <summary>The Xbox world UV rule's text.</summary>
    public const string XboxUvRule =
        "an Xbox world vertex's NORMSHORT2 UV addresses the power-of-two texture the engine creates (spec 7.4 [M]): texel " +
        "x = U / 32767 x pow2(width), y = V / 32767 x pow2(height), origin top-left; the document's image is the " +
        "descriptor's real width x height, so u = U pow2(width) / (32767 width) and v = V pow2(height) / (32767 height); " +
        "on the retail kept triangles no u or v exceeds 1 (76,342 textured elements); without a descriptor U / 32767 and " +
        "V / 32767";

    /// <summary>The Xbox element geometry rule.</summary>
    public const string XboxElementsRule =
        "an Xbox drawable element's 16-byte mesh record (spec 7.1) names a vertex block of 16-byte vertices (SHORT3 " +
        "position in quarter units, NORMSHORT3 normal, NORMSHORT2 UV, spec 7.2) and a u16 index buffer drawn as one " +
        "triangle strip over the whole index count (spec 7.3): triangle i (i >= 2) is indices (i - 2, i - 1, i), a " +
        "triangle repeating an index is a stitch and is dropped; each distinct record is decoded once and its arrays " +
        "reused; one vertex per distinct record vertex of the kept triangles; placed as on the PS2 (spec 5)";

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
        "PS2: the slot-7 texture is a .tex (BosTexture); its CLUT alpha is read with BosTexture's GS convention, 0x80 = " +
        "opaque, scaled a x 255 / 128 (or 0 / 255 when every sampled alpha is 0 or 1), written as the PNG's tRNS; Xbox: " +
        "the slot-7 texture is a P8 texture (BosXboxTexture) whose stored RGBA palette alpha the loader writes straight " +
        "into A8R8G8B8 and the water draws with SRCALPHA, INVSRCALPHA (spec 10), so the stored alpha byte is the tRNS " +
        "(retail: 240 and 254 on every sampled entry). V-ALPHA (read, not applied): the PS2 water draws with ALPHA_1 = " +
        "0x64, (Cs - Cd) x FIX + Cd, a CONSTANT opacity FIX from the level object's +0x124 / +0x128 (0x001AC8A8; its " +
        "source not traced), under TEST 0x71001 (color written, depth not: NEVER with FB_ONLY); the Xbox water writes no " +
        "depth either (DEPTH_MASK 0 at 0x0008BAFF); the scene keeps the texture-alpha blend and does not model the " +
        "depth write";

    /// <summary>
    ///     The Xbox palette saturation rule (applied since 2026-10-14: read and emulated in default.xbe,
    ///     TestOutput/bos-xbox-boost-re-20261014, independently verified by bos-xbox-boost-re-20261014-verify).
    /// </summary>
    public const string XboxSaturationRuleId = "bmt.bos.level.xbox-saturation/2";

    /// <summary>The Xbox palette saturation rule's text.</summary>
    public const string XboxSaturationRule =
        "applied: the Xbox raises the saturation of every palette it creates, once, on the CPU, before any draw " +
        "(default.xbe, read and emulated: TestOutput/bos-xbox-boost-re-20261014, independently verified by " +
        "bos-xbox-boost-re-20261014-verify): each of R, G and B becomes clamp(cvttss2si(((float(c) - m) x 1.3f + m) + " +
        "0.5f), 0, 255) with m = float(R + G + B) x 0.33333334f, every step SSE single precision rounding to nearest even " +
        "(the default MXCSR; no executable section loads one), so a gray stays itself, and the alpha byte is copied " +
        "unchanged; the 1.3f (0x000E6850, read-only) is read only by the level streamer's loop 0x0008486B..0x0008494E, " +
        "which boosts every world texture palette with no test, and the clump upload's loop 0x00085049..0x00085143, which " +
        "boosts the object, actor, weapon, water, automap and font palettes and skips a texture whose header byte +4 sets " +
        "bit 0x08 (0x00085083; clear on all 3,686 retail clump textures, the 53 automaps, the 5 fonts and the built-in " +
        "font); emulated " +
        "over all 16,777,216 colors, both loops equal this model and BosXboxTexture.BoostPaletteEntry (0 differ), while " +
        "float64 arithmetic differs on 10,260 and rounding toward zero on 1,619,793; the console then draws T0 x V0 x 2, " +
        "so the scene boosts each logical entry first, then modulates it by the vertex color (" + LightBakeRuleId +
        ") and lowers it by its alpha rule, and never boosts an already lit or darkened palette (boosting after the " +
        "bake changes 63 to 98% of retail entries under a non-neutral light); the palette rows keep the stored RGBA; " +
        "the PS2 has no boost; the display's gamma ramp (the Brightness option, g = 1.44 at its default 0.5) is a later " +
        "stage on every displayed pixel, drawn as a display transform of the picture and never of a palette (" +
        XboxDisplayGammaRuleId + ")";

    /// <summary>The marker rule.</summary>
    public const string MarkerRule =
        "a placement (spec 14) whose name is a special position name (Player1, waypoint, routepoint, Trigger, poketrigger) " +
        "or keys a record of the level .DDF becomes one non-drawing node (Marker role, no mesh) at its x, y, z (world " +
        "units) under the markers node, the member of the default-off scene.markers layer; a marker is a position, so its " +
        "angle stays in the native rows (a placed object turns by it, " + ObjectMatrixRuleId + "); the three light names " +
        "(their x, y, z are a color or a direction), unresolved and unnamed entries stay native rows";

    /// <summary>The placed-object rule.</summary>
    public const string ObjectsRuleId = "bmt.bos.level.objects/1";

    /// <summary>The placed-object rule's text.</summary>
    public const string ObjectsRule =
        "a placement whose name keys a level .DDF record of class 0 (actor, posed by " + ActorPoseRuleId + "), 1 " +
        "(world object), 2 (weapon), 3 (inventory item, when its +0xC0 is 0, spec 15.1) or 13 (trap) with a non-zero +0x30 " +
        "mesh tag places one object document: the (mesh tag, texture tag) pair's, built once and placed per placement " +
        "through ModelSceneComposer at " + ObjectMatrixRuleId + "; the tags are searched in the resident clumps in the " +
        "console's load order (spec 1.4: PS2 global, inventry, <code>, <code>_S, global_s; Xbox then global_x, inv_swap), " +
        "the first holding the tag answering; the mesh is parsed by the S8 parsers (BosPs2Mesh, BosXboxMesh) and its " +
        "submeshes built by the S8 builder (one decode path with bmt.bos.mesh.ps2 and bmt.bos.mesh.xbox); a mesh tag of 0 " +
        "is skipped without a warning (the engine draws nothing, 0x001813E4: 293 class-1 placements of 7 invisible " +
        "records and 97 class-2 placements on each disc, no actor); the placement stays a marker too";

    /// <summary>The actor pose rule (read; slice S9c): frame 0 of the rest animation.</summary>
    public const string ActorPoseRuleId = "bmt.bos.level.actor-pose/2";

    /// <summary>The actor pose rule's text.</summary>
    public const string ActorPoseRule =
        "a placed actor (class 0) draws its +0x30 mesh at frame 0 of its rest animation: the record's animation sets are " +
        "walked in the FILE layout (set count +0x160; set 0's stance at +0x218 and slot 0 at +0x21C; per set a u32 stance, " +
        "68 u32 slot tags, a u32 count c and c x 16 bytes, the next set 0x118 + 16c later; then the tables counted at " +
        "+0x1FC, +0x204 and +0x20C, 8 bytes per entry; the walk must end at the record's end) [C 0x0012F288, 0x00130160, " +
        "0x001803C8]; the stance is the signed +0x100 byte of the first weapon whose hash names a level record (the i-th " +
        "weapon= property, each byte sign-extended and name-hashed, else the record's +0x164 + 4i), else 0 [C 0x0013BBD8]; " +
        "the stance maps to the last set answering it, -1 for none [C 0x00180240]; the initial AI state is atoi of the " +
        "first idle= property (default 0) and plays slot 0 for states 0, 1 and 2 and slot 55 for state 3 [C 0x001099C0, " +
        "0x0010B5D8, 0x0010B840, 0x0010C7E8, 0x0010BFA0]; the slot's .anm (type 4) is found in the resident clumps in " +
        "load order, parsed strictly, sampled at frame 0 and turned into the palette M_b = N_b T(o_b), N_b = " +
        "N_slot[depth_b] [R(q_b) | p_b], q stored w first, o = stored / 64 [C 0x001296D0, 0x00129BE8, the VU0 overlay " +
        "entry 0; E: the investigator's and the verifier's own emulations reproduce their decodes on every palette word], " +
        "the PS2 palette quantized as the EE stores it (ftoi12, ftoi4 of the translation x 4, low 16 bits) and read back " +
        "as VU1 program 58 does, the Xbox palette in double (E: the shipped Xbox evaluator equals it on 251 of 251 rest " +
        "poses within 9.05e-05, bos-xbox-hardpoints-re); every vertex of a default-visible submesh is skinned " +
        "(sum w_k M_k v, the normal renormalized; PS2 bone = the weight entry's slot, weight / 255; Xbox bone = the +0x24 " +
        "table's entry for the lane's slot, or the +0x64 entry where batch 2 rebinds it), after the S8 orientation and " +
        "normal rules ran on the stored values; a slot tag of 0, or one in no resident clump, pushes no channel and the " +
        "engine draws the bind pose (S9b), as the scene does; measured: every placed actor rests posed (2,568 PS2 and 2,501 " +
        "Xbox placements, 2,545 and 2,478 on slot 0, 23 on slot 55 on each; 91 and 85 animations); controls (verifier, data " +
        "only): the depth stack fits the bind offsets of 72,380 of 73,925 unkeyed non-root bones, the previous bone as " +
        "parent 55,615; the rotation R(q) puts the lowest posed joint within 2 units of the bind floor on 168 of 182 start " +
        "poses, the conjugate on 101; the Xbox table reading names the PS2 twin's bones on 119,192 of 119,231 vertices, the " +
        "raw slot on 19,048 (S9c); the stance-to-set map is read but unobservable on retail (the 2 set-1 placements, " +
        "GARDEN NPC_chingtsun, rest in the tag set 0 would give); any other failure (the walk, a stance with no set, a " +
        "state not traced, an animation refused or not normalizing, a drawn bone past the animation's) draws the bind pose " +
        "with the reason (diagnostic bmt.bos.level.actor-pose-fallback; none on retail)";

    /// <summary>
    ///     The actor pose's timing (slice S9c; read 2026-10-14, TestOutput/bos-weapons-re-20261014 and its verification):
    ///     the rest timing the game runs, the one-frame still the scene draws (a stated choice), and what stays Assumed.
    /// </summary>
    public const string ActorPoseAssumedRuleId = "bmt.bos.level.actor-pose-assumed/2";

    /// <summary>The actor pose's timing rule: the rest timing read, the still the scene draws, and the Assumed rest.</summary>
    public const string ActorPoseAssumedRule =
        "read on both consoles (TestOutput/bos-weapons-re-20261014, independently verified by " +
        "bos-weapons-re-20261014-verify): the spawn pushes set 0 slot 0 with flags 0x201 at clock 0, both weights 1 " +
        "(0x0017FDC4 -> 0x001803C8 -> 0x00127ED8; Xbox 0x0004D7C0 -> 0x000647C0; the skeleton is allocated cleared, so " +
        "the stance map is all zero then); the AI, built after the weapons, enters its idle= state at once (0x001099C0 " +
        "-> 0x001D5EB8) and pushes its slot (0 for states 0, 1 and 2, 55 for state 3) with flags 3 and a 0.2 fade " +
        "through 0x00180628 -> 0x00128190 (Xbox 0x000501F0 -> 0x00064A30): clock 0, weight 0 rising 1/12 per animation " +
        "frame, so the fade lasts 12 animation frames (0.2 s only at speed 1.0 and 60 ticks a second) and the spawn " +
        "channel drops on the next tick; a tick advances every clock by the frame time x 60 x the actor's speed (PS2 " +
        "+0x30, Xbox +0x38, 1.0 from the constructor; combat states and the native setPsycho change it; 0x00180A50, " +
        "0x0004DAB0) and a looping clock wraps by subtracting the duration, keeping the remainder; the base update ticks " +
        "only within 866 units horizontally of the camera reference (x^2 + y^2 below 750,000; PS2 " +
        "0x00180D68..0x00180D94, Xbox 0x00052DC4..0x00052DFD), the radius the draw cull tests too (0x001813B8, " +
        "0x00051F90), so the clocks start when the actor can first be drawn; state 0 sets its fidget timer to 5 + 5u " +
        "seconds (0x0010B67C..0x0010B688) and its update returns state 5 when the timer runs out and 10 on finding an " +
        "enemy (0x0010B698); E: the pushes, the tick and the wrap run unmodified on both consoles (investigator and " +
        "verifier harnesses), refuting a random start phase, a fixed 60 a second regardless of speed and a wall-clock " +
        "fade; measured: the AI push plays the spawn push's tag on every idle 0 to 2 placement (2,545 PS2, 2,478 Xbox), " +
        "while the 23 idle=3 placements (wasteland townsfolk) push another. Stated choice: the scene shows one frame, " +
        "frame 0 of the rest animation: for idle 0 to 2 the pose of the first frame the actor can be drawn (in range; " +
        "frame 0 or 1, by the order of that frame's update and draw); for idle 3 the first drawable pose is set 0 slot 0 " +
        "frame 0 fading into slot 55 over 12 animation frames, and the slot-55 frame 0 the scene draws is the loop's " +
        "restart frame. Assumed: the blend (0x00129BE8) is not run; the fidget (state 5), patrols, enemies, combat and " +
        "scripts (setCloaked hides all three weapons, setPsycho changes the rate, initScript on 232 placements, " +
        "cutscene and action on 101 each, setCreatureIdle 0x00123258, setCreatureAi 0x00123690) can change the pose " +
        "after load; every AI class in use shares states 0 to 3 (the two classes that replace state 0, 0x0010E750 and " +
        "0x0010DF08, key no placement); the arithmetic is double, not the EE and VU0 float32 nor the Xbox SSE float32: " +
        "the toward-zero model of the EE and VU0 is a MODEL (every self-consistent rounding model reproduces its own " +
        "emulation, so no data settles the hardware's) and is not implemented, the double path quantized lying within 1 " +
        "LSB of it on every word sampled (2,896,416 words, 99.81% equal); the 1/512 position velocity unit stands on the " +
        "code constant alone; the scale jitter is not applied (" + ObjectScaleRuleId + "), to the actor or to the " +
        "weapons it holds, which the owner's jitter scales too (the held draw uses the owner's matrix)";

    /// <summary>
    ///     The held-weapon rule (slice S9c, both consoles): every weapon a placed actor spawns, its visibility, scale and
    ///     draw order read 2026-10-14 (TestOutput/bos-weapons-re-20261014 and its verification), its hardpoint read
    ///     2026-10-13.
    /// </summary>
    public const string ActorWeaponRuleId = "bmt.bos.level.actor-weapon/3";

    /// <summary>The held-weapon rule's text.</summary>
    public const string ActorWeaponRule =
        "every weapon a placed actor spawns is drawn on both consoles: up to three, in slot order (slot i takes the i-th " +
        "weapon= property's hash when that property is present, else the record's +0x164 + 4i; a zero hash, or one that " +
        "names no record, spawns nothing; the first spawned sets the stance) [C PS2 0x0013BBD8, Xbox 0x00030360]; each " +
        "becomes the actor's child (owner +0x134 = the actor, 0x0013BF08, Xbox 0x0002E7D0; out of the spatial grid, " +
        "0x00153998, 0x0003BBE0; appended to the actor's children, 0x00150788, 0x0003A6A0), the update walk (0x00152450, " +
        "0x0003A650) activates each child on its first visit and the weapon's activate (0x001A89E8, 0x0005DE60) sets its " +
        "visible flag, and the draw walk (0x00152310, 0x0003A5B0) draws a flagged child right after its owner's draw " +
        "returns non-zero; no code hides one slot: the only per-actor weapon switch, the cloak toggle (0x0013ED08, " +
        "0x000302D0, the script native setCloaked), hides or shows all three [E: the link, both walks, the activate and " +
        "the cloak toggle run unmodified on synthetic owners on both consoles (investigator and verifier harnesses): the " +
        "flags become (1, 1, 1), the draw order is the actor then weapons 0, 1 and 2, and a cloaked actor draws alone]; " +
        "each is drawn as its record's +0x30 mesh and +0x34 texture (an object document) at the actor's object matrix x " +
        "M_bone x H: its own mesh's +0x13 names an entry of the wearer mesh's 32-entry hardpoint table (0x34-byte " +
        "entries {i32 bone, f32 X[3], Y[3], Z[3], T[3]}; PS2 at +0x22 x 16, Xbox at +0xA5 x 16; 0xFF names none), " +
        "M_bone is the drawn palette's bone (the identity for an actor drawn in its bind pose: the engine's identity " +
        "bones, on the Xbox the 64 identities 0x00065060 writes at 0x00114CC8; and, a choice, for a bone outside 0..63, " +
        "which neither console guards and no retail entry names) and H = [X | Y | Z | T] as columns; PS2 [C 0x001749E8 " +
        "with VU1 programs 58, 12 and 26, new_k = sum_i H_ik Q_i; 0x00178020 passes the owner's mesh and matrix]; " +
        "Xbox [C 0x0005D140 (0x0005D405.." +
        "0x0005D42A), 0x00077C70 (0x00077CA2..0x00077D03: +0x13 read, 0xFF skipped, movsx, the table at 16 x +0xA5, " +
        "the upload (H x P_bone) x (object x view-projection)), 0x00076CE0, 0x00064F80, 0x000767C0, 0x000313A0, " +
        "0x00077EA0, 0x00032A70; E: the shipped code run unmodified on synthetic owners uploads the entry +0x13 names on " +
        "64 of 64 runs and equals S H P C within 4.2e-06 on 64 of 64, every rival (H transposed, the reversed order, P " +
        "transposed, no 1/16 scale) on 0; the decoy tables at 16 x +0xA4 and 16 x +0xA6 are read on 0] " +
        "(TestOutput/bos-xbox-hardpoints-re-20261013, independently verified by bos-xbox-hardpoints-re-verify-20261013); " +
        "H, not its transpose, is settled on data (the off hand reaches the 7 two-handed long guns under H on 7 of 7, " +
        "1.07 to 3.79 units from the weapon against 5.36 to 15.39 for the transpose and 18.83 to 120.38 for the reversed " +
        "order, on both consoles); measured: the 32-entry tables are byte-identical across the consoles on 598 of 598 " +
        "twins, the +0xA5 locator places 598 against 43 for the best rival byte (+0x1D) and 0 for +0xA4 and +0xA6, no " +
        "plausible entry lies at index 32 or above on either console; the held draw passes the mesh draw (PS2 " +
        "0x00178020, Xbox 0x00077C70) the weapon's mesh and texture and the owner's mesh and draw state, and reads the " +
        "scale +0x88 of the owner only (PS2 0x001A7904 and 0x001A793C, Xbox 0x0005D16B and 0x0005D1E2), so the weapon " +
        "record's own +0x24 scale and +0x28 jitter, which the base constructor (0x0017FBD8, 0x0004FD20) stores in the " +
        "weapon's +0x88, never reach a held weapon (an unowned pickup draws at its own matrix: 0x001A7A0C -> 0x001813B8, " +
        "0x0005D2E9 -> 0x00051F90; retail: NPC_jane's two weapons store 1.1 and 1.05, every spawned weapon record's " +
        "jitter is 0); composing a weapon with its own owner's pose and object matrix is exact: the scene walk draws it " +
        "right after its owner, the Xbox weapon draw's globals 0x0029A078 and 0x0029A0D8 are written only by the actor " +
        "draw 0x00077EA0 (0x00077EEC, 0x00077EFC), the PS2 draw passes the owner's packet +0x50 (written at the end of " +
        "the owner's draw 0x00182420), and no retail actor links a TLEffect child before its weapons; the weapon's draw " +
        "is slot +0x08 of the vtable 0x000E51C0 (0x0005D140 at 0x000E51C8), not slot +0x24 of 0x000E51A4, correcting the " +
        "hardpoints verification (TestOutput/bos-weapons-re-20261014, independently verified by " +
        "bos-weapons-re-20261014-verify); PS2: 1,052 spawned weapons with a resident mesh (840 in GLOBAL.CLP, 212 in the " +
        "level clump), 1,047 drawn (1,023 stance weapons and 24 left hands: NPC_jane 3, " +
        "creature_raider_lieutnt_dualpistol 20, creature_mutant_general_gatling 1, each on hardpoint 1, which every " +
        "meshed slot-1 weapon names); Xbox: 1,050 (839, 211), 1,045 drawn, the 1,021 stance weapons matching their PS2 " +
        "twins' placement, mesh, entry and bone (M_bone x H within 3.1e-4 on the axes and 0.028 units on the " +
        "translation, the PS2 quantization) and the same 24 left hands; on both the 5 CRB_2 creature_raider_torch_hammer " +
        "weapons name an all-zero entry and are not drawn (diagnosed), and the meshless spawned weapons (claws, bites; " +
        "2,987 PS2, 2,948 Xbox) draw nothing, as in the engine; not drawn, as no class-6 effect is: the idle effect an " +
        "owned weapon spawns from its record's +0xF0 at its +0x10C point (0x001A7740 -> 0x001A8458; idle_flamethrower " +
        "26, idle_torch_weapon 5, effect_greengoo_vert_small 30 on each disc)";

    /// <summary>The placed-object matrix rule.</summary>
    public const string ObjectMatrixRuleId = "bmt.bos.level.object-matrix/1";

    /// <summary>The placed-object matrix rule's text.</summary>
    public const string ObjectMatrixRule =
        "world = p + s Rz(phi) (v / 16), phi = 2 pi (a + 0x4000) / 65536: v the stored model integers (the documents hold " +
        "v / 16, spec 15.4), one rotation about +z turning +x toward +y by the stored s16 angle a plus a quarter turn, the " +
        "angle not negated, s the record scale, p the stored f32 position exactly, no centre or pivot subtracted [C " +
        "0x0017FBD8, 0x00182420, 0x00139710, 0x00139F38, 0x00177200; Xbox FUN_0004FD20, FUN_0004DD80, FUN_0006FE70] (V-OBJ " +
        "2026-10-12, investigator and independent verifier; spec 14.2: object vertices within 0.25 of a world vertex 50,248 " +
        "under the rule against the sign flip's 35,023 and no quarter turn's 974; 322 of 565 doors meet their frames)";

    /// <summary>The rule that draws classes 0, 2, 3 and 13 as class 1 (partly Assumed).</summary>
    public const string ObjectClassesRuleId = "bmt.bos.level.object-classes/1";

    /// <summary>The object classes rule's text.</summary>
    public const string ObjectClassesRule =
        "classes 0, 2, 3 and 13 are placed by the class-1 rule: read 2026-10-12 (SLUS_205.39), their spawn constructors " +
        "(the class jump table at 0x00202F20: class 2 0x001A64E8, class 3 0x00187F28 when +0xC0 is 0, class 13 " +
        "0x0016DBF0; class 0 0x0013BBD8, or 0x00187240 when the record flag 0x400 is set, 204 retail placements, which " +
        "calls 0x0013BBD8 first) forward the placement's position and angle unchanged into the base constructor " +
        "0x0017FBD8 and store no position, angle or scale after it (class 0 no mesh or texture either), and every " +
        "base-constructed type shares the matrix slot 0x00182420 (V-OBJ, 20 of 20; both actor vtables, 0x001FD160 and " +
        "0x001FE9E8, hold it at +0x12C); the actor render 0x0013D400 draws through 0x001813B8 first (V-OBJ); Assumed: " +
        "classes 2, 3 and 13 draw through 0x001813B8 as class 1 does (V-OBJ traced it for classes 2 and 13; class 3's " +
        "type 0x00187F28 is not traced); the player constructor 0x00143C18 (record flag 0x1, on no placed record) is not " +
        "used; class 12 (debris sets: its constructor 0x0019E6D8 keeps the position and angle but its render function is " +
        "not traced, spec 20) and every other class stay markers";

    /// <summary>The placed-object scale rule (the jitter part Assumed).</summary>
    public const string ObjectScaleRuleId = "bmt.bos.level.object-scale/1";

    /// <summary>The object scale rule's text.</summary>
    public const string ObjectScaleRule =
        "s = the record's f32 +0x24, or 1.0 when it is 0.0 [C 0x0017FC84..0x0017FCB0]; Assumed: the jitter, a random " +
        "term in [-j, +j) the constructor draws per spawn from the LCG at 0x0020A268 with j the record's +0x28, is not " +
        "applied (a static view has no spawn order; j is 0 on every placed object of classes 1, 2, 3 and 13 of both " +
        "discs, so those are exact, and non-zero on 1,665 of the 2,568 PS2 actor placements and 1,659 of the 2,501 Xbox " +
        "ones, j 0.05 to 0.2, which the scene draws at their base scale); retail draws 288 PS2 and 284 Xbox object " +
        "placements and 985 PS2 and 983 Xbox actor placements at a scale other than 1, among them the " +
        "SpecimenTank_7700/7701 near miss at 0.95 (spec 15.4: they fit their rooms better unscaled, but the engine applies " +
        "0.95, so the scene does)";

    /// <summary>The placed-object submesh rule.</summary>
    public const string ObjectSubmeshRule =
        "a placed object draws the default-visible submeshes only: the complement of the mesh's u64 +0x08 (spec 15.2 " +
        "[C 0x001740F8]; the activation slot +0x3C, 0x00184690 in the base vtable and 0x0013EA08 -> 0x00184690 in both " +
        "actor vtables, sets the object's visible mask +0x40 to exactly that, 0x001741E8 with no variant bit, read " +
        "2026-10-12), each keeping a triangle, one primitive submesh:<k> per drawn submesh under one root node; no " +
        "variant is applied (PS2 flag 0x02 tables stay in the mesh readers' native rows; scripts set variant bits through " +
        "0x00185130 and a dying actor through 0x00185048); a default-hidden submesh is left out (the mesh readers keep it " +
        "in their default-off layer set; a placed document carries no layer set)";

    /// <summary>The placed-object UV rule (the PS2 wrap Assumed).</summary>
    public const string ObjectUvRuleId = "bmt.bos.level.object-uv/1";

    /// <summary>The object UV rule's text.</summary>
    public const string ObjectUvRule =
        "PS2: an object's slot UVs are GS texel coordinates with 4 fractional bits, u = U / (16 width), v = V / (16 height) " +
        "of the bound texture (spec 6.5 and 15.1); Assumed: the repeat sampler (the wrap mode is not established: 117 of " +
        "1,175 PS2 object mesh and texture pairs reach past 16 x (w, h), S9 scripts/census_object_uv.py, and 111 of the " +
        "300 actor pairs, S9b scripts/census_actor_uv.py: 1,208 u and 1,210 v triangle spans of their 162,770 triangles, " +
        "114 of them with a word of 0x8000 or more, a negative coordinate written as u16, which the Xbox twins clamp into " +
        "the texture: 0 of 85 Xbox actor meshes store a negative UV); Xbox: the NORMSHORT2 UV addresses the power-of-two " +
        "texture the loader creates (0x00084EC0 rounds width and height up), so u = U pow2(w) / (32767 w) and v = V " +
        "pow2(h) / (32767 h), as world UVs (spec 7.4) [M: the largest u stays within one texel of w / pow2(w), and reaches " +
        "1 of the real width on none, on all 313 object and 133 actor Xbox pairs with a non-power-of-two width]; " +
        "untextured: PS2 texel units (U / 16), Xbox U / 32767";

    /// <summary>The placed-object texture rule.</summary>
    public const string ObjectTextureRule =
        "an object document binds the record's +0x34 texture, the first type-2 slot after its type-1 mesh slot (spec 15.1, " +
        "[C actor setup]), searched as the mesh is: PS2 a .tex (BosTexture), Xbox a P8 texture (BosXboxTexture); one " +
        "palettized image (the section as its original; on a conversion read an indexed PNG of the decoded indices and the " +
        "palette's RGB in logical order, with the tRNS of " + ObjectAlphaRuleId + " unless OPAQUE) and one double-sided, " +
        "lit material in that rule's mode (OPAQUE, MASK with cutoff 0.5, BLEND or ADDITIVE); the palette row keeps the " +
        "stored alpha " +
        "(PS2 0..0x80, Xbox 0..254); an Xbox PLTE is the palette's RGB through the loader's saturation boost (" +
        XboxSaturationRuleId + "; skipped where the header sets bit 0x08, on no retail texture), its tRNS from the stored " +
        "alpha, which the boost never changes; a texture tag of 0, one in no resident " +
        "clump, or a section that does not read as the console's texture leaves the document untextured and opaque (none on " +
        "retail: the PS2 fly-swarm textures #CCA91BA3 and #E8C8EA5F, 1,616-byte sections whose header declares 1,552, read " +
        "through the 64-byte zero pad BosTexture accepts); its texels count toward the level's texel budget";

    /// <summary>The object texture alpha rule (OBJ-ALPHA; the approximations stated).</summary>
    public const string ObjectAlphaRuleId = "bmt.bos.level.object-alpha/2";

    /// <summary>The object texture alpha rule's text.</summary>
    public const string ObjectAlphaRule =
        "an object or actor draws with TEST_1 0x507F5 (alpha test on, LESS, AREF 0x7F: every texel with At >= 0x7F " +
        "discarded, in every class) and ALPHA_1 = its mesh's +0x18 as stored [SLUS_205.39 0x00182420 -> 0x00177200 -> " +
        "0x00174D38: ld 0x18(a3) at 0x00174E88, TEST at 0x00174EF4..0x00174F20; also 0x0017467C, 0x00177B74, 0x001AD034], " +
        "its texture's TFX 3 (HIGHLIGHT2, header +0x0C bits 21..22, on every object texture) making As = At, so lighting " +
        "never changes alpha (VU1 programs 66 and 68, emulated), and each batch's PRIM deciding blending (0x15C on, 0x11C " +
        "off on the 63 batches of the hardwood, apple and Chain-Link Gate meshes) (OBJ-ALPHA investigator and verifier " +
        "2026-10-12). Per (mesh, texture) pair, by the mesh's ALPHA_1 low byte: 0x01, (Cd - Cs) At / 128 + Cs, the alpha a " +
        "TRANSPARENCY: OPAQUE when no texel is graded (2..0x7E) or a hole, MASK (alpha' = At < 0x7F ? 1 : 0, cutoff 0.5) " +
        "when blending is off or the texels are only <= 1 or holes, else BLEND with alpha' = 1 - At / 128, At <= 1 read as " +
        "1 (the GS's 1/128 destination leak not drawn); 0x09 (flag 0x10), Cs + Cd At / 128 over the environment pass: the " +
        "base drawn whole, OPAQUE, or MASK where a hole occurs, the alpha (the reflection's weight) declared Opaque or " +
        "Coverage rather than Auxiliary, which Shared's lowerings refuse, the environment pass not reproduced; 0x29, Cs + Cd " +
        "FIX / 128 (FIX at +0x20): the alpha unused, OPAQUE (MASK where a hole occurs), the FIX blend approximated; 0x48, " +
        "Cs At / 128 + Cd: NORMAL polarity, ADDITIVE with alpha' = At / 128 (Shared's SRC_ALPHA / ONE, depth written by " +
        "none; summed in linear light where the GS adds display codes; the game writes depth for the 44 Glowing " +
        "Radscorpion placements, bos-map-layers 2026-10-28); another low byte " +
        "(no retail mesh): OPAQUE or MASK by the hole test. The decision reads every texel the texture uploads (BosTexture " +
        "and BosXboxTexture TryCountStoredAlpha, no image decoded, so an inspection read decides as a conversion read " +
        "does): measured, the uploaded texels decide as the decoded covered texels on all 1,496 PS2 object documents and " +
        "those as the texels each mesh samples on 524 of 524 fixed-up resolving pairs (this rule's census, " +
        "TestOutput/bos-objalpha-impl-20261012/scratch). PS2 documents: 0x01 OPAQUE 1,140, MASK 22, BLEND 79; 0x09 OPAQUE " +
        "40, MASK 13; 0x29 OPAQUE 131; 0x48 ADDITIVE 71";

    /// <summary>
    ///     The Xbox object alpha rule: the Xbox's own draw (default.xbe 0x00077EA0; decided by rule on 2026-11-23 to be
    ///     drawn, BOS-XBOX-LIGHT), where /1 drew the PS2 look from the Xbox data.
    /// </summary>
    public const string ObjectXboxAlphaRuleId = "bmt.bos.level.object-xbox-alpha/2";

    /// <summary>The Xbox object alpha rule's text.</summary>
    public const string ObjectXboxAlphaRule =
        "an Xbox object or actor draws by its mesh's +0x10 render flags (default.xbe 0x00077EA0, read; OBJ-ALPHA " +
        "investigator and verifier 2026-10-12): flags & 0x88 set, SRC_ALPHA / ONE / ADD with DEPTH_MASK 0 " +
        "(0x0007814B..0x00078185) under the default alpha test GREATER 1 (0x0008FEED..0x0008FF3A), drawn ADDITIVE by " +
        "Shared's Additive (SRC_ALPHA / ONE, no depth write) with alpha' = min(255, 2 a'); flags & 0x10 without 0x88 " +
        "(reflect.xpu, R0 = T0 + (1 - T0.a) T1, then x V0 x 2, the environment class), drawn OPAQUE with no alpha test " +
        "until reflect.xpu's alpha output is read (Unverified: the console tests that output against ALPHA_REF 0x40, and " +
        "testing normal.xpu's alpha instead would cut the most reflective texels); any other mesh, blending off with " +
        "ALPHA_REF 0x40 (0x00078103, restored to 1 at 0x000784E9) under GREATER, drawn MASK with coverage 255 where " +
        "min(255, 2 a') > 0x40 (a' >= 33) and 0 elsewhere, or OPAQUE when no uploaded texel is discarded; a' is the STORED " +
        "palette byte, the alpha normal.xpu draws as R0.a = T0.a x V0.a, output x 2, with V0.a = 1.0 (skin.xvu " +
        "c[-88].w at 0x00074C10), the NV2A enums OpenGL's (0x204 GREATER). Measured (BOS-XBOX-LIGHT tools/m02, m03 and " +
        "m05, the Xbox tree): 85 of the 648 mesh tags carry 0x88, all through 0x08 (every 0x29 mesh, 26 of the 27 0x48, " +
        "and FOG_smoke AB5864F1, WIN_grg_win03b 45ACD7B7, the cult glass BE083FA1); 110 carry 0x10 without 0x88, exactly " +
        "the PS2's 0x09 class; Corona_19_IntDiner AB6318E2 (0x48 on the PS2, flags 0) is an alpha-tested card; 2,232 " +
        "placements in 52 levels draw additive (524 of the PS2's 0x48 placements less Corona_19's 5, 1,468 of the 0x29 " +
        "and 245 of the 0x01), every one without a depth write; 266 of the 866 textures hold a texel the 0x40 test " +
        "discards (1,168,819 of 18,881,498 texels, 7,652 of them at a' = 32, which a GEQUAL reading would keep); of the " +
        "542 (mesh, texture) record pairs 88 change mode against the PS2 look (/1): 40 0x29 OPAQUE and 3 0x01 BLEND to " +
        "ADDITIVE, 22 0x01 BLEND to MASK and 6 to OPAQUE, 16 0x09 MASK to OPAQUE, Corona_19 ADDITIVE to MASK; all 105 " +
        "0x09 pairs draw OPAQUE (29 of them hold a texel the 0x40 test would discard on normal.xpu's alpha: 13 the PS2 " +
        "look drew OPAQUE, 16 MASK); the class the rows name is still the PS2 twin's (flags & 0x18 and the measured " +
        "table), the stored a' read back to the PS2 alpha only for the rows' counts. Assumed, beside the static object " +
        "state of " + ObjectAlphaStateRuleId + ": the global 0x29A0D4 & 0x10 clear, no fade (BLEND_COLOR fade << 25 not " +
        "drawn), the environment pass's color (reflect.xpu's T1, T1.a not read) not drawn, the 64 additive tags that " +
        "also carry 0x10 drawn over normal.xpu's alpha (whether reflect.xpu binds for them is not read), the boundary " +
        "rounding of the combiner's 2 a' (the test reads 0x40 against the 8-bit 2 a'), and whether the record's +0x08 " +
        "bit 4 reaches the Xbox's depth write for a mesh without 0x88 (not read)";

    /// <summary>What the Xbox's own draw makes an object texture's alpha mean (the rows' alphaMeaning on the Xbox).</summary>
    /// <param name="renderFlags">The Xbox mesh's <c>+0x10</c> render flags.</param>
    /// <returns>One phrase.</returns>
    public static string ObjectXboxAlphaMeaning(int renderFlags)
    {
        if (BosObjectAlpha.IsXboxAdditive(renderFlags))
        {
            return "the Xbox's additive weight min(255, 2 a') (flags & 0x88: SRC_ALPHA / ONE, no depth write)";
        }

        return BosObjectAlpha.IsXboxEnvironment(renderFlags)
            ? "the Xbox's environment draw (flags & 0x10, reflect.xpu): its alpha output is not read, so no alpha test " +
              "is drawn (Unverified), blending off"
            : "the Xbox's alpha test: kept where min(255, 2 a') > 0x40 (ALPHA_REF 0x40, GREATER), blending off";
    }

    /// <summary>One sentence: how an Xbox object image is lowered by the Xbox's own draw (the derivation's reason).</summary>
    /// <param name="mode">The mode.</param>
    /// <param name="renderFlags">The Xbox mesh's render flags.</param>
    /// <returns>The sentence.</returns>
    public static string ObjectXboxAlphaLowering(BosObjectAlphaMode mode, int renderFlags)
    {
        var meaning = ObjectXboxAlphaMeaning(renderFlags);
        if (mode == BosObjectAlphaMode.Opaque && BosObjectAlpha.IsXboxEnvironment(renderFlags))
        {
            return "indices as decoded; no tRNS: an environment-mapped mesh drawn opaque without the 0x40 test (" +
                   ObjectXboxAlphaRuleId + "); the alpha: " + meaning;
        }

        return mode switch
        {
            BosObjectAlphaMode.Additive => "indices as decoded; tRNS min(255, 2 a') of the stored alpha (" +
                                           ObjectXboxAlphaRuleId + "); the alpha: " + meaning,
            BosObjectAlphaMode.Mask => "indices as decoded; tRNS 255 where min(255, 2 a') > 0x40, else 0 (" +
                                       ObjectXboxAlphaRuleId + "); the alpha: " + meaning,
            _ => "indices as decoded; no tRNS: the 0x40 test discards no texel, drawn opaque (" + ObjectXboxAlphaRuleId +
                 "); the alpha: " + meaning
        };
    }

    /// <summary>What the static object state leaves out (Assumed).</summary>
    public const string ObjectAlphaStateRuleId = "bmt.bos.level.object-alpha-state/1";

    /// <summary>The object alpha state rule's text.</summary>
    public const string ObjectAlphaStateRule =
        "Assumed: the object's fade (object +0xF4, ALPHA_1 (0x80 - fade) << 32 | 0x64 at 0x00174E64) is 0, so the mesh's " +
        "ALPHA_1 applies; the shell pass (flag 0x20 meshes while gp-0x6AFC > 0, untextured additive at 0x00174290) is not " +
        "drawn; the vertex alpha Af is 0 (the directional light's alpha, set only by the script native setCharDirectional, " +
        "five calls, CRB_5's reachability not traced; under HIGHLIGHT2 Af would brighten RGB, never change alpha); TEX1 " +
        "filtering is not traced (each texel's own alpha is tested); not expressible in glTF and stated in the rows: the " +
        "record +0x08 bit 4 no-depth-write state (0x00182550; 249 of 256 0x48 records, 178 of 182 0x29, 32 of 1,559 graded " +
        "0x01, 61 of 2,097 0x09, over fixed-up records) and the 0x09 environment pass";

    /// <summary>
    ///     The Xbox object alpha rule before BOS-XBOX-LIGHT (the PS2 look drawn from the Xbox data), retired from the Xbox's
    ///     drawing: named only by the PS2 documents row's alphaRules and <see cref="ObjectAlphaBasis" />, which keep the
    ///     text they had so the PS2 output (the Blender package, <c>scene info --json</c>) stays byte-identical.
    /// </summary>
    public const string ObjectXboxAlphaRetiredRuleId = "bmt.bos.level.object-xbox-alpha/1";

    /// <summary>The basis the PS2 object alpha decision reads (the PS2 rows' alphaBasis, as before BOS-XBOX-LIGHT).</summary>
    public const string ObjectAlphaBasis =
        "every texel the texture uploads, by PS2 alpha band (<= 1, 2..0x7E, >= 0x7F): PS2 the CLUT alpha of each index byte " +
        "of its pixel transfers, Xbox each index's palette alpha read back (" + ObjectXboxAlphaRetiredRuleId + "); the " +
        "same in every read purpose";

    /// <summary>The basis the Xbox's own object alpha decision reads (the Xbox rows' alphaBasis).</summary>
    public const string ObjectXboxAlphaBasis =
        "every texel the texture uploads: each index's stored palette alpha a', the texels the 0x40 test discards " +
        "deciding a mesh without 0x88 or 0x10 (" + ObjectXboxAlphaRuleId + "; the PS2 bands, read back as a = (256 - a') " +
        "/ 2 or a' / 2, are reported); the same in every read purpose";

    /// <summary>A class as the diagnostics name it.</summary>
    /// <param name="alphaClass">The class.</param>
    /// <returns>The name with its ALPHA_1 low byte.</returns>
    public static string ObjectAlphaClassName(BosObjectAlphaClass alphaClass)
    {
        return alphaClass switch
        {
            BosObjectAlphaClass.Translucent => "0x01 (transparency)",
            BosObjectAlphaClass.Environment => "0x09 (environment weight)",
            BosObjectAlphaClass.FixedAdditive => "0x29 (FIX blend)",
            BosObjectAlphaClass.Additive => "0x48 (additive)",
            _ => "unclassified"
        };
    }

    /// <summary>What a class makes the texture's alpha mean (the rows' alphaMeaning).</summary>
    /// <param name="alphaClass">The class.</param>
    /// <returns>One phrase.</returns>
    public static string ObjectAlphaMeaning(BosObjectAlphaClass alphaClass)
    {
        return alphaClass switch
        {
            BosObjectAlphaClass.Translucent => "a transparency: At <= 1 opaque, At >= 0x7F a hole, 1 - At / 128 between",
            BosObjectAlphaClass.Environment =>
                "the environment pass's weight (Cs + Cd At / 128; Auxiliary, declared Opaque or Coverage); At >= 0x7F a hole",
            BosObjectAlphaClass.FixedAdditive => "unused (Cs + Cd FIX / 128); At >= 0x7F a hole",
            BosObjectAlphaClass.Additive => "an additive intensity, normal polarity (Cs At / 128 + Cd); At >= 0x7F discarded",
            _ => "not established (an ALPHA_1 no retail mesh carries); At >= 0x7F a hole"
        };
    }

    /// <summary>One sentence: how an object image of a class is lowered in a mode (the image derivation's reason).</summary>
    /// <param name="alphaClass">The binding mesh's class.</param>
    /// <param name="mode">The pair's mode.</param>
    /// <returns>The sentence.</returns>
    public static string ObjectAlphaLowering(BosObjectAlphaClass alphaClass, BosObjectAlphaMode mode)
    {
        var meaning = ObjectAlphaMeaning(alphaClass);
        return mode switch
        {
            BosObjectAlphaMode.Mask => "indices as decoded; PLTE the palette's RGB in logical order; tRNS 0 for each entry " +
                                       "with At >= 0x7F, else 255 (" + ObjectAlphaRuleId + "); the alpha: " + meaning,
            BosObjectAlphaMode.Additive or BosObjectAlphaMode.Blend
                when mode == BosObjectAlphaMode.Additive || alphaClass == BosObjectAlphaClass.Additive =>
                "indices as decoded; PLTE the palette's RGB in logical order; tRNS At x 255 / 128, 0 for At >= 0x7F (" +
                ObjectAlphaRuleId + "); the alpha: " + meaning,
            BosObjectAlphaMode.Blend => "indices as decoded; PLTE the palette's RGB in logical order; tRNS 255 for At <= 1, " +
                                        "0 for At >= 0x7F, (128 - At) x 255 / 128 between (" + ObjectAlphaRuleId +
                                        "); the alpha: " + meaning,
            _ => "indices as decoded; PLTE the palette's RGB in logical order; no tRNS: drawn opaque (" +
                 ObjectAlphaRuleId + "); the alpha: " + meaning
        };
    }

    /// <summary>The collision layer rule (slice S7).</summary>
    public const string GroundRuleId = "bmt.bos.level.ground/2";

    /// <summary>The collision layer rule's text.</summary>
    public const string GroundRule =
        "the ground patches (spec 12) are drawn as the default-off scene.collision layer: one node per ground record " +
        "(ground:<index>) placing its patch's mesh (patch:<offset>, built once per distinct patch) by the exact inverse of " +
        "the point query's local frame (origin (ox, oy) and base height; the stored cosine and sine over 32767 applied as " +
        "stored; flag bit 0 a mirror, determinant -1); the mesh is the query's own surface, a TERRACED height field: each " +
        "sample a flat square over its cell [4 i, 4 i + 4) x [4 j, 4 j + 4) of the local frame at its height sample >> 4 " +
        "[C 0x001A92A8: the query reads sample floor(u x 0.25), so a sample holds over its whole cell, centred at 4 i + 2; " +
        "read, not assumed], equal neighbours of one class merged into rectangles row by row, no riser between terraces, " +
        "flat normals; one primitive and one material per sample class (walkable; obstruction, bit 0; floor-search skip, " +
        "bit 1), each at its height because the query answers them alike; drawn as class-colored OUTLINES, a " +
        "presentation choice (the game never draws the terraces; assets preview rework B0b, design v2 section 8.2): " +
        "each class material is MASK at cutoff 0.5 under a white base color over a generated 16 x 16 RGBA image, a " +
        "one-texel border in the class color at alpha 255 (sRGB (160, 231, 179) walkable, (237, 149, 137) " +
        "obstruction, (249, 225, 124) floor-search skip) and the interior in the same color at alpha 0, sampled " +
        "nearest with repeat at UV = local (u, v) / 4, so every sample cell shows one outline with the floor inside " +
        "it, and an output that ignores the alpha shows the solid class color; its only render state is a view-depth " +
        "offset toward the viewer: a perspective view tests the forward view distance d as (1 - 2^-10) d - 2, an " +
        "orthographic one offsets the normalized depth by -2^-16, so an outline stays in front of a floor within " +
        "about 2 units of it [M: census B0a, TestOutput/bos-collision-depth-census-20261019/census.json, pooled over " +
        "PS2 BAR, PS2 T_GAZ and Xbox BAR: of the 25,085 terraces with a surface within 64 units, 49.2% lie within " +
        "0.5 of it and 15.8% from 0.5 to 2, so rule P2, with the pull min(2, the smallest power of two at least the " +
        "99th percentile of |d| below 2, 1.80) = 2]; a GLB or Blender writer executes no such offset and reports it. " +
        "Measured over the 33,645 PS2 placements (slice S7 scripts/pins.py and census_ground.py): with the stored z as a " +
        "control, the query's cells centred at 4 i + 2 put 17,873 within 0.5, cells centred at 4 i 17,737 and at " +
        "4 i + 4 17,439 (where a rival answers differently, 1,323 against 1,187 of 5,427 and 1,181 against 747 of " +
        "5,097: the control separates 4 i + 4 clearly and 4 i only weakly, and the code read is what settles the " +
        "cell); the drawn surface's highest point is the query's answer, both in IEEE arithmetic, at all but 7 " +
        "placements (" + GroundExtentRuleId + "); a field interpolated between sample centres would put 17,355 to " +
        "17,372 within 0.5 where that query puts 17,774, and is not drawn";

    /// <summary>The point query rule (the arithmetic partly [S], the Xbox part Assumed).</summary>
    public const string GroundQueryRuleId = "bmt.bos.level.ground-query/1";

    /// <summary>The point query rule's text.</summary>
    public const string GroundQueryRule =
        "the ground under (x, y) is the engine's point query (BosGroundQuery; SLUS_205.39 0x001A92A8, read): ground cell " +
        "floor(x x 0.00625f) - origin x, floor(y x 0.00625f) - origin y, none outside the grid; the cell's records in list " +
        "order, skipping flag bit 1 and a point outside the record's rectangle (inclusive); local u = dx c + dy s and " +
        "v = -dx s + dy c (flag bit 0: v = dx s - dy c), c and s the stored words times the float 1 / 32767; the sample " +
        "floor(u x 0.25) - X0, floor(v x 0.25) - Y0, when inside the patch, answers (sample >> 4) + base, an obstruction " +
        "sample included; the HIGHEST answer wins (strictly greater, from -1,000,000) and no answer is the engine's 0.0; " +
        "every float32 result is rounded toward zero, as the EE FPU rounds [S: public hardware behavior, not read from " +
        "the binary; M: where it and IEEE rounding to nearest disagree, the stored z of 80 of the 99 position placements " +
        "lie within 0.5 of the toward-zero answer and 1 of the to-nearest one]; Assumed: the Xbox, whose x87 arithmetic " +
        "is not read, answers the same, its ground tables being the PS2's (spec 18); the collision layer draws every " +
        "record, so where records overlap it shows every surface the query chooses among: the highest-match choice is " +
        "kept in the ground rows (bmt.bos.level.ground-placements: each placement's answer and all its matches), not in " +
        "the geometry";

    /// <summary>The drawn-extent rule (Assumed: the whole patch is drawn).</summary>
    public const string GroundExtentRuleId = "bmt.bos.level.ground-extent/1";

    /// <summary>The drawn-extent rule's text.</summary>
    public const string GroundExtentRule =
        "Assumed: a record draws its whole patch, while the point query also requires the point inside the record's " +
        "rectangle and the record in the point's ground cell list; measured (slice S7 scripts/pins.py and " +
        "census_ground.py, PS2): 4,462 of the 69,803 drawn records' patches reach past their rectangle, by up to 99.3 " +
        "units (CRTR_2), 163,144 of the 55,587,067 sample cells the records draw have their centre outside it, no centre " +
        "inside a rectangle lies in a cell whose list omits the record, and the drawn surface's highest point differs " +
        "from the query's answer (IEEE arithmetic) at 7 of the 33,645 placements";

    /// <summary>The alpha test threshold of a cutout's MASK material: its tRNS is 0 or 255, so any cutoff in (0, 1] keeps the same texels.</summary>
    public const float CutoutCutoff = 0.5f;

    /// <summary>Where the alpha rules, the level's Af and the per-element counts are (slice S10).</summary>
    public const string AlphaRowsNote =
        "the rules, the level's Af and the per-element counts are the " + BosLevelSceneNativeState.AlphaKind + " and " +
        BosLevelSceneNativeState.AlphaElementsKind + " rows";

    /// <summary>The static vertex alpha rule (the level's Af; the transient parts Assumed).</summary>
    public const string AmbientRuleId = "bmt.bos.level.ambient/1";

    /// <summary>The static vertex alpha rule's text.</summary>
    public const string AmbientRule =
        "Af, the vertex alpha every world texel's alpha is multiplied by (As = (At x Af) >> 7, TFX MODULATE), is the level " +
        "record's +0xD3, which the level start copies into the level object's +0x134 (SLUS_205.39 0x00171B6C) before it " +
        "queues the level script's start (0x00171B7C), except where the level's own start-up script overwrites it through " +
        "the native setGlobalAmbient (0x00123BC8). The static state is a FIRST visit, single player, once the start-up " +
        "scripts settle (V-LIGHT verifier 2026-10-13, out/start_state.json; V-ALPHA verifier 2026-10-12, out/amxamb.txt; " +
        "read in the level scripts' AMX code): DOCKS_1 (start -> initWorld), DOCKS_2 and DOCKS_3 (start) set A = 0x80 " +
        "unconditionally over the record's 0x64, and MILL_2 (start -> call_START, at its run counter 10: the steady " +
        "in-play value) over its 0x6E; DOCKS_BOSS, BRIDGE_2, RUINS_2, VTWAREHOUSE_BOSS and RESIDENCE_3 (edison 0 on a " +
        "first visit) write the record's A back with another color, MILL_BOSS too once its intro cutscene ends (the " +
        "post-cutscene value is taken), and CARB_5 ramps its color from (76, 51, 46) to (126, 126, 126) over 49 steps of " +
        "362 ticks with A = 0x80 at every step (the ramp's end is taken); CRATER_1 and CRATER_2 (quest_crater_mayor 3) " +
        "and VTWAREHOUSE_1 (VTW2Power 2) write only under a condition a first visit does not meet, and CARB_1a's and " +
        "CARB_6's preStart writes are dead (the record copy follows them), so their records stay; a level is identified " +
        "by its record's key, the name hash of its long name; each entry's calls, condition and AMX sites are in the " +
        "alpha row (the Xbox scripts are the PS2's but DCKS_1's, which makes the same calls 28 bytes later, S10 census). " +
        "Reconciled: the static A equals V-LIGHT's first-visit A on all 54 PS2 and 53 Xbox levels, and the static color " +
        "its B on every level but CARB_5 (V-LIGHT leaves the record there, the ramp stated beside it). Retail record A " +
        "(both consoles): 0x80 on 33 levels, 0x6E on 13, 0x64 on 6, 0x78 RESD_2, 0x46 RINS_3; Af: 0x80 on 37, 0x6E on " +
        "12, 0x64 CRTR_2, CRTR_B and RESD_3, 0x78 RESD_2, 0x46 RINS_3. The start state's R, G and B are the vertex " +
        "color's B and a light's alpha is added per vertex (" + VertexLightRuleId + "); transient script changes and a " +
        "save's restored ambient are not applied (" + LightingRuleId + ", Assumed)";

    /// <summary>The cutout rule (flag 0x400).</summary>
    public const string CutoutRuleId = "bmt.bos.level.cutout/1";

    /// <summary>The cutout rule's text.</summary>
    public const string CutoutRule =
        "a flag-0x400 element (260 on each console: 171 x 0x401, 89 x 0x402) is alpha tested: TEST_1 0x582F5, alpha test " +
        "on, LESS, AREF 0x2F, a failing texel writing nothing, blending off (PRIM 0x11C on all 1,198 cutout batches) " +
        "[SLUS_205.39 0x001ADA40..0x001ADA70; Xbox ALPHA_FUNC 0x201 = GL_LESS, ALPHA_REF 0x40 at 0x0008C5C9]: a texel is " +
        "drawn iff As = (At x Af) >> 7 is below 0x2F, so stored LOW alpha is solid and 0x80 a hole, the inverse of " +
        "glTF's polarity. Lowered to a MASK material (cutoff 0.5) over a coverage tRNS, 255 for each palette entry the " +
        "test keeps and 0 for the others, RGB as modulated by the vertex color (" + LightBakeRuleId + "; no darkening, " +
        "no blending), SceneAlphaMeaning.Coverage; exact for the static Af (" + AmbientRuleId + "), a lit cutout's " +
        "coverage decided per texel with its own Af. Measured (V-ALPHA verifier): of the 4,438,635 covered texels of the 260 " +
        "PS2 cutouts, the record's Af discards 2,785,034 (91.17% pure black RGB; every discarded texel black on 177 of " +
        "260), this rule's Af 2,796,194; the rival GEQUAL reading would discard the kept set instead (13.20% black)";

    /// <summary>The plain darkening rule (no flag 0x10, 0x200 or 0x400).</summary>
    public const string DarkeningRuleId = "bmt.bos.level.darkening/1";

    /// <summary>The plain darkening rule's text.</summary>
    public const string DarkeningRule =
        "a plain element (no flag 0x10, 0x200 or 0x400: 75,828 PS2 and 72,763 Xbox elements of flags 0x1 and 0x2) draws " +
        "with the alpha test off (TEST_1 0x587F4) and ALPHA_1 = 2, Cs + floor(-Cs x As / 128) clamped by COLCLAMP 1 " +
        "[SLUS_205.39 0x001ADA10..0x001ADA2C, frame setup 0x0018AE78; Xbox world.xpu R0.rgb x (1 - R0.a)]: its alpha " +
        "DARKENS the texel, 0 not at all, As 0x80 to black. Lowered by baking every palette entry, RGB' = RGB + floor(-RGB " +
        "x As / 128) clamped to 0..255 of the RGB the vertex color modulated (" + LightBakeRuleId + "), into an OPAQUE " +
        "material's PNG without tRNS (SceneAlphaMeaning.Opaque); exact for " +
        "the static state because each texture belongs to one element of one level (S10 census: 0 descriptors used " +
        "twice, 0 palette blocks shared by elements of two classes, no pack shared by two levels) and each level has one " +
        "Af. Measured: the covered-texel mean darkening factor 1 - min(128, As) / 128 is 0.5213 over the 54 PS2 levels " +
        "(0.29 BRDG_2 to 0.78 CRB_6), so an unbaked texture draws about 1.9 times too bright";

    /// <summary>The environment pass rule (flag 0x10; the reflection not reproduced).</summary>
    public const string EnvironmentRuleId = "bmt.bos.level.environment-pass/1";

    /// <summary>The environment pass rule's text.</summary>
    public const string EnvironmentRule =
        "a flag-0x10 element (PS2 4,125: 3,229 x 0x11, 896 x 0x12; Xbox 4,083) draws each program-72 batch twice: an " +
        "environment pass with envtex.tex first (context 2, ALPHA_2 0x2A = Cs), then the base pass with ALPHA_1 = 9, " +
        "Cs + Cd x As [SLUS_205.39 0x001AD9D8..0x001AD9E8; VU1 program 72 kicks the environment tag first, emulated]; the " +
        "Xbox's refworld.xpu draws (T0 + T0.a x T1) x V0 x 2: the base color plus the environment color weighted by the " +
        "texel alpha. Lowered: the base texture, RGB as the vertex color modulated it, OPAQUE, no tRNS; the additive " +
        "environment reflection " +
        "(per-view VU UVs into envtex.tex) is NOT reproduced (the native alpha rows count every such element). PS2 only: " +
        "the program-70 batches after a packet's mid-packet FLUSH and DIRECT (ALPHA_1 = 2, TEST_1 0x587F4) draw with the " +
        "plain darkening and no environment pass, 1,707 batches in 156 elements (BAR: 976 in 99); each such element gets " +
        "a second primitive of exactly those batches' triangles (55,685 over the disc) bound to a darkened image (" +
        DarkeningRuleId + "), exact; the Xbox draws a flag-0x10 element whole with refworld.xpu";

    /// <summary>The rule for flag combinations no retail element uses.</summary>
    public const string UnclassifiedRuleId = "bmt.bos.level.unclassified-alpha/1";

    /// <summary>The unclassified rule's text.</summary>
    public const string UnclassifiedRule =
        "flag 0x200 (ALPHA_1 = 1 with blending) or 0x10 together with 0x400: no retail element on either console; drawn " +
        "OPAQUE with its colors as the vertex color modulated them and its alpha meaning Unknown, counted in the alpha " +
        "rows";

    /// <summary>The Xbox alpha rule (Assumed: the combiner's rounding is not read).</summary>
    public const string XboxAlphaRuleId = "bmt.bos.level.xbox-alpha/1";

    /// <summary>The Xbox alpha rule's text.</summary>
    public const string XboxAlphaRule =
        "Assumed: an Xbox palette alpha is stored as a' = 2a - 1 (0 for 0; spec 9.7, and 62,738 of 63,232 paired cutout " +
        "entries, the rest in three MILL_1 textures that differ between the consoles) and read back as a = (a' + 1) >> 1, " +
        "then the PS2 rules apply with the same Af (the records are identical and the scripts too but DCKS_1's, which " +
        "makes the same calls); the NV2A combiner's rounding is not read, and the verifier's inferred Xbox cutout model " +
        "(a' x Af below 8192) disagrees with the PS2 test on 42,447 of the 4,121,035 Xbox cutout texels it compared " +
        "(1.03%), every one at a PS2 alpha of 33 to 58";

    /// <summary>The world vertex lighting rule (slice S11, V-LIGHT; the EE rounding stated).</summary>
    public const string VertexLightRuleId = "bmt.bos.level.vertex-light/1";

    /// <summary>The world vertex lighting rule's text.</summary>
    public const string VertexLightRule =
        "every drawable world element's pool vertex is colored as VU1 programs 70 and 72 color it (SLUS_205.39 1411..1434 " +
        "and 1664..1701; V-LIGHT investigator and independent verifier 2026-10-12/13, read and emulated): per RGB channel " +
        "Cf = min(255, B + A + floor(sum C x att)), alpha Af = min(255, B_a + floor(sum C_a x att)), att = clamp(1 - d^2 " +
        "/ r^2, 0, 1) over the true 3-D distance, no normal term (every retail light's +0xDC is 1.0, so the N.L branch is " +
        "never entered); B = the level's first-visit start state (" + AmbientRuleId + "), A = the level record's " +
        "+0xC0..+0xC2 (the world ambient slot the charDirectional_LightD placement writes, 0x001511B0..0x00151238: (20, " +
        "20, 10) on CRB_1a, 0 elsewhere), C and r a light's state-A color +0xB8 and radius +0xC8 (" + LightSetRuleId +
        "); the lights are the first three the grid query 0x0016E500 lists for the element box (rows from " +
        "(int(min.y) + 0xDD4) >> 7 to (int(max.y) + 0x102C) >> 7 and columns likewise from x, clamped to 0..59, rows " +
        "outer, each cell most recently registered first, a sphere against the unpadded box on every axis, fewer than " +
        "31), in slots 3, 2, 1: the builder 0x00170290 means the four nearest, but loads its sort key once before its " +
        "loop (0x00170340), so the list's first entries are taken (on retail the nearest three never differ); a light " +
        "with +0xDC below 1 would end the selection. Computed bit-exactly in the element frame: P = (v + p) / 16, the " +
        "light at R^-1 (L) x 0.25 (the cos/sin form through K = 0x38000100, the mirror flag 0x40 ignored), R'^2 = (r x " +
        "r) x 0.0625, k = -(1 / (r x r)) x 16; per slot att = min(max((d^2 - R'^2) k, 0), 1); the sum slot 0 (A, att " +
        "1) then slots 1, 2, 3; + (2^23 + B), min 2^23 + 255, the low byte; every VU1 product and sum toward zero, the " +
        "EE half toward zero as S7's ground query (the verifier's emulator rounds it to nearest, which moves 60 of the " +
        "16,799,441 PS2 pool vertices by 1). Matched 89,438 of 89,438 retail output slots (the float64 world formula " +
        "88,615, within 1 elsewhere: 933 PS2 pool vertices differ); the rivals on the same slots: linear falloff 40,393, " +
        "no lights 40,388, the Xbox's max(0, N.L) 40,482, A = the boot (32, 32, 32) 0. Measured (S11 census_s11.py): " +
        "PS2 1,401,935 of 16,799,441 pool vertices lit (8.35%; the float64 world formula 1,401,929, the verifier's " +
        "1,398,719 plus DOCKS_1's start light), " +
        "3,064,653 above 0x80 on a channel, 3,704 whose alpha a light raises";

    /// <summary>The static light set rule (slice S11, V-LIGHT verifier rule 1).</summary>
    public const string LightSetRuleId = "bmt.bos.level.light-set/1";

    /// <summary>The static light set rule's text.</summary>
    public const string LightSetRule =
        "a level's lights are those its load constructs (0x001719A8 walks the placement list, 0x001517B8; 0x00150FF0 " +
        "dispatches each name, the special names first by name hash, else the level .DDF record its name hash keys: a " +
        "class-10 record is a light at the placement's position, 0x001708E0; a class-6 effect dispatches its children, " +
        "the s32 count at +0x100 and the name hashes from +0x104, at the effect's position, 0x0019BBE0), registered in " +
        "that order, each at the head of its grid cell's list (0x0016EFF8: cell ((int)x + 0xF00) >> 7 and likewise y, " +
        "60 x 60; outside it the overflow list no query reads); the static first-visit, single-player state keeps a " +
        "light that is persistent (lifetime +0xD8 below 0), has a radius, is in group 0 and lies in the grid, in state A " +
        "(+0xB8 color, +0xC8 radius), less the lights of the placements a start-up script hides (LAB_4: callStart hides " +
        "eLight1..4 at its run counter 10, unconditionally; hide unregisters an effect's child lights, 0x00184788, " +
        "0x00170A90) and plus the lights a start-up script creates for good (DOCKS_1: initLights creates " +
        "LIGHT_orange_large at (2343, 1254) and the ground height there + 20, through createObjectParam 0x00123E38 and the " +
        "point query 0x001A92A8; the ground answers 0 there). Retail (S11 census_s11.py, the same on both discs): 986 " +
        "lights constructed (985 by the placements, 6 direct class-10 placements and 979 effect children, the verifier's " +
        "count, plus DOCKS_1's start-up light), 977 kept, 3 expiring (BRDG_2's 0.4 s fireball lights), 2 outside the " +
        "grid (LAB_2a), 4 hidden (LAB_4), none of radius 0 or another group";

    /// <summary>How the vertex colors reach the document (slice S11, the verifier's recommended lowering).</summary>
    public const string LightBakeRuleId = "bmt.bos.level.light-bake/1";

    /// <summary>The lowering rule's text.</summary>
    public const string LightBakeRule =
        "the GS draws Cs = min(255, (Ct x Cf) >> 7) per channel (TFX MODULATE, 0x80 = 1.0, up to 255 / 128) before the " +
        "alpha rule with As = (At x Af) >> 7; glTF's COLOR_0 cannot carry Cf (linear and capped at 1.0, while 18.24% of " +
        "the PS2 pool vertices exceed 0x80 on a channel, and no single factor reproduces the GS's byte product), so it is " +
        "baked into the images: an element whose pool vertices share one color (PS2 70,972 of 80,213) has every palette " +
        "entry modulated, then lowered by its alpha class, exact; an element whose colors vary (9,241) is baked as a " +
        "truecolor PNG (RGB, or RGBA with a 0 / 255 coverage for a cutout) at texel centers, every texture descriptor " +
        "belonging to one element (spec 4.2): a texel takes the colors of the first kept triangle (strip order) its " +
        "center lies in, interpolated linearly in texture space and rounded to nearest, is modulated and then lowered " +
        "with its own Af; a texel within one texel of a triangle takes that triangle's colors with its barycentric " +
        "coordinates clamped, any other the element's unlit color (never sampled). Approximated, and counted per " +
        "element: the Gouraud variation inside one texel, the second color of a texel two triangles reuse (0.27% of the " +
        "covered texels of the verifier's sample) and the GS's Gouraud rounding (not traced). A split flag-0x10 " +
        "element's base and darkening images are baked from their own batches' triangles. An untextured element (cell 0, " +
        "764 per disc) draws a white texel modulated by Cf as sRGB vertex colors stored linear (Assumed: the texture it " +
        "binds is not established). The exact per-vertex Cf is not carried into the GLB (Shared's writer drops a " +
        "source attribute stream); the lighting rows hold each element's candidates, slots and color range";

    /// <summary>
    ///     The Xbox lighting rule: the Xbox's own chain (decided by rule on 2026-11-23 to be drawn, BOS-XBOX-LIGHT), where /1
    ///     drew the PS2 rule on the Xbox data.
    /// </summary>
    public const string XboxLightingRuleId = "bmt.bos.level.xbox-lighting/2";

    /// <summary>The Xbox lighting rule's text.</summary>
    public const string XboxLightingRule =
        "every drawable Xbox world element's mesh record vertex is colored as the Xbox colors it (builder 0x00074DE0, run " +
        "under unicorn by the V-LIGHT investigator, and world.xvu, read with the public NV2A layout; " +
        "docs/formats/bos-vertex-lighting-20261013.md section 5): the same grid query as the PS2's (0x00073640: 0xDD4, " +
        "0x102C, the grid 0x0027E9C0), then the FOUR NEAREST listed lights by the squared distance from the element box's " +
        "center, ties by list order, the nearest in slot 3 (d^2 recomputed per light through 0x000FBE80, no hoisted key); " +
        "NO ambient slot A (the record's +0xC0..+0xC2 never reaches an Xbox vertex; CRB_1a's (20, 20, 10) is the one " +
        "retail A); the light's +0xDC goes to c[5], which world.xvu never reads, and orders the slots (section 5: +0xDC " +
        ">= 1 fills slots 3 down to 0, below 1 from slot 0 up): the order for a light whose +0xDC is below 1 is NOT " +
        "modeled, every light taking the >= 1 order, as every retail light (+0xDC 1.0) does; uploaded: colors x 1/255 " +
        "(0x000E5FB0), positions x 4 (0x000E07E8), R^2 = r^2 x 16 (0x000E0C80), k = (1 / r^2) x -1/16 (0x000E617C), " +
        "c[15] = B x 1/256 (0x0007533B..0x000753B4, B the start state of " + AmbientRuleId + "); per light att = " +
        "clamp((d^2 - R^2) x k x " +
        "max(N.L, 0), 0, 1), oD0 = min(c[15] + sum att x C / 255, 1) per channel and alpha, c[-87] = (0, 1, 0.001, 0.5) " +
        "written only at 0x00073E6F; the combiners draw T0 x V0 x 2 (0x80 x 2 = 1.0), so the scene carries 256 x oD0 as " +
        "the PS2-scale byte the bake modulates and lowers (" + LightBakeRuleId + "; 256 kept as 255), B itself where no " +
        "light reaches. The V-LIGHT verifier measured N.L <= 0 for the strongest light on 47.7% of the vertices a light " +
        "reaches (the investigator's 42 to 57% with the Xbox's own NORMSHORT3 normals). Control: the PS2 rule over the " +
        "same Xbox data (" + VertexLightRuleId + ", the drawing before BOS-XBOX-LIGHT) lights 1,343,216 of 15,445,840 " +
        "pool vertices (S11 census_s11.py)";

    /// <summary>The Xbox lighting chain's precision (Assumed: what the reads do not establish).</summary>
    public const string XboxLightingPrecisionRuleId = "bmt.bos.level.xbox-lighting-precision/1";

    /// <summary>The Xbox lighting precision rule's text.</summary>
    public const string XboxLightingPrecisionRule =
        "Assumed: the Xbox chain in float32 rounding to nearest (the x86 builder and the NV2A vertex shader; neither's " +
        "rounding traced), the grid query's p + r and p - r included; the sum c[15] then slots 0 to 3; the light in the " +
        "element's unrotated frame through the PS2 builder's inverse rotation (exact for the axis-aligned codes, the " +
        "cos/sin form through K = 0x38000100; frame-invariant in exact arithmetic), the vertex at its stored SHORT3 plus " +
        "the element position; the normal the stored NORMSHORT3 over 32,767, not renormalized (5,463 retail vertices store " +
        "a zero normal and light nothing); the direction to the light normalized (a vertex on the light lights nothing); " +
        "the PS2-scale byte rounded half up from 256 V; the vertex color's 8-bit quantization and the combiner's " +
        "precision not modeled";

    /// <summary>The Xbox display gamma ramp (decided by rule on 2026-11-23 to be drawn, BOS-XBOX-LIGHT).</summary>
    public const string XboxDisplayGammaRuleId = "bmt.bos.level.xbox-display-gamma/1";

    /// <summary>The Xbox display gamma rule's text.</summary>
    public const string XboxDisplayGammaRule =
        "the Xbox shows every finished frame through a DAC gamma ramp the Brightness option b drives (default.xbe " +
        "0x0008F330, read and emulated by V-BOOST 2026-10-14; spec 9.7): out = trunc(255 x (v / 255)^g + 0.5) per channel, " +
        "g = ((1 - 0.8 b) x 2) x 1.2 = 1.44 at the default b = 0.5 (128 shows as 95; BosXboxDisplayGamma: float32 and " +
        "float64 arithmetic give the same 256 bytes); drawn as a display transform of the PICTURE, " +
        "after every blend and reduction and exactly once: the 2D top view's textured layer (bos.top) and its classic " +
        "map export PNG; the 3D view and its captures only once Shared's renderer draws a scene's display ramp (a Shared " +
        "change, requested; until then the 3D picture is not ramped); never baked into a palette, an " +
        "image, a vertex color or a GLB (the document keeps the stored colors and the saturation boost's); the lighting " +
        "and height layers are data, not the picture, and stay unramped; the PS2's brightness copy is the identity at its " +
        "default (0x0018A950), so the PS2 has none";

    /// <summary>Where the light set, the rules and the per-element lighting are (slice S11).</summary>
    public const string LightingRowsNote =
        "the lights, the rules and the per-element candidates and colors are the " +
        BosLevelSceneLightingNativeState.LightingKind + " and " + BosLevelSceneLightingNativeState.LightingElementsKind +
        " rows";

    /// <summary>One sentence: how an image carries its element's vertex colors.</summary>
    /// <param name="constant">True when the element's pool vertices share one color.</param>
    /// <returns>The sentence.</returns>
    public static string LightLowering(bool constant)
    {
        return constant
            ? "the colors modulated by the element's one vertex color, min(255, (Ct x Cf) >> 7) per channel, in the " +
              "PLTE (" + LightBakeRuleId + ")"
            : "a truecolor image baked at texel centers from the element's interpolated vertex colors, each texel " +
              "modulated min(255, (Ct x Cf) >> 7) (" + LightBakeRuleId + ")";
    }

    /// <summary>The static lighting assumption (Assumed: what the static state leaves out).</summary>
    public const string LightingRuleId = "bmt.bos.level.lighting/2";

    /// <summary>The static lighting assumption's text.</summary>
    public const string LightingRule =
        "Assumed: the static scene is a FIRST visit, single player, once the start-up scripts settle (" + AmbientRuleId +
        ", " + LightSetRuleId + "); not drawn: the flicker (state A only; state B moves a lit vertex by a median 12, at " +
        "most 225), the world spot light (39 levels; registered around the player at each world walk, 0x001AF114, and " +
        "removed at its end, 0x001AF584), the lights scripts create on events or in loops (RINS_2's strobe, TUTOR's " +
        "markers, explosions, muzzle flashes; with two players the effect-child lights 0x0019BF24 destroys), the " +
        "conditional and save-load ambient writes (CRTR_1, CRTR_2, VTWR_1; VTWR_2, LAB_3a, RINS_2's (50, 10, 10)), " +
        "transient script ambient changes (lightning, light switches, FACL_2's eventD A = 0), and the GS TEX1 filtering " +
        "the alpha test sees (not traced: the bake tests each texel's own alpha); CARB_5's ambient ramp is taken at its " +
        "end (126, 126, 126), where V-LIGHT's start state keeps the record (128, 128, 128) (no light on CARB_5: every " +
        "vertex there is the unlit color)";

    /// <summary>The rule id an alpha class is drawn by.</summary>
    /// <param name="alphaClass">The class.</param>
    /// <returns>The rule id.</returns>
    public static string AlphaRuleId(BosWorldAlphaClass alphaClass)
    {
        return alphaClass switch
        {
            BosWorldAlphaClass.Plain => DarkeningRuleId,
            BosWorldAlphaClass.Cutout => CutoutRuleId,
            BosWorldAlphaClass.Environment => EnvironmentRuleId,
            _ => UnclassifiedRuleId
        };
    }

    /// <summary>One sentence: how an image of a class is lowered (a darkening image by the plain rule).</summary>
    /// <param name="alphaClass">The element's class.</param>
    /// <param name="darkeningPart">True for a flag-0x10 element's darkening image.</param>
    /// <returns>The sentence.</returns>
    public static string AlphaLowering(BosWorldAlphaClass alphaClass, bool darkeningPart)
    {
        if (darkeningPart)
        {
            return "the darkening image of a flag-0x10 element, for its batches drawn under ALPHA_1 = 2: every color " +
                   "darkened, c + floor(-c x As / 128), opaque (" + DarkeningRuleId + ")";
        }

        return alphaClass switch
        {
            BosWorldAlphaClass.Plain =>
                "a plain element: every color darkened, c + floor(-c x As / 128), opaque (" + DarkeningRuleId + ")",
            BosWorldAlphaClass.Cutout =>
                "a cutout: colors kept, coverage 255 where As = (At x Af) >> 7 is below 0x2F, else 0 (" + CutoutRuleId + ")",
            BosWorldAlphaClass.Environment =>
                "a flag-0x10 element's base: colors kept, opaque; the environment reflection is not reproduced (" +
                EnvironmentRuleId + ")",
            _ => "an unclassified flag combination: colors kept, opaque (" + UnclassifiedRuleId + ")"
        };
    }

    /// <summary>The untextured rule.</summary>
    public const string UntexturedRule =
        "an element with texture cell 0 (764 retail elements on each console), or whose descriptor does not resolve, read " +
        "or decode, is drawn with the untextured material (white, double-sided, lit); without a descriptor its UVs keep " +
        "their stored units, since no width or height normalizes them: PS2 texel units (U / 16, V / 16), Xbox the " +
        "NORMSHORT2 value (U / 32767, V / 32767; 762 of the 764 Xbox ones store all-zero UVs); it carries its vertex " +
        "colors as COLOR_0, a white texel modulated by Cf (" + LightBakeRuleId + ", Assumed)";

    /// <summary>The supported-variant description.</summary>
    public const string Variant =
        "a PS2 or Xbox level .DDF (one class-8 level record, docs/formats/bos-level-worlds.md sections 1 and 2; the console " +
        "chosen from the world's content, never the path) with its <code>.CLP (world section, placement list, slot-7 " +
        "water texture) and <code>_T.CLP (texture pack, section 9) resolved as companions; the world's elements drawn " +
        "from their PS2 VIF packets (sections 4 to 6) or Xbox mesh records (section 7), textured from the pack (section " +
        "9), water as flat quads (section 10), placements as markers (section 14), the world objects, weapons, items, " +
        "traps and actors (at frame 0 of their rest animation, holding every weapon they spawn) placed with their " +
        "own meshes and textures (sections 14.2, 15), and the ground patches as the collision layer (section 12)";

    /// <summary>The unit policy text.</summary>
    public const string UnitPolicy =
        "the BoS world unit, one inch (0.0254 m), Assumed: the drawn sizes fit people only at the inch, while the gravity " +
        "constant (32.1522 ft/s^2 x 24) fits 1 g at the half inch, and neither executable holds a length conversion (the " +
        "unit row's evidence states both readings); " +
        "element vertices are the stored quarter units divided by 4 (exact in float32) and placed by [R | R p / 4], placed " +
        "objects' the stored integers divided by 16 and placed by " + ObjectMatrixRuleId + ", so element bounds, placements, " +
        "objects, the ground heights and the water squares share the world unit; basis +Z up (spec 16), right-handed " +
        "(V-HAND 2026-10-12)";

    /// <summary>The format metadata the catalog and <c>scene info</c> read.</summary>
    public static ModelSourceFormatMetadata Metadata { get; } = new(DisplayName, [Variant], BosLevelSceneUnits.Units,
        UnitPolicy,
        [
            SceneDimension.ThreeDRule,
            new ModelStaticAdmissionRule("bmt.bos.level.elements",
                "a drawable PS2 world element (flag 0x0080 clear) whose VIF packet walks and whose batches assemble (spec 6)",
                "one node per element, transform [R | R p / 4] (R the element's rotation in the XY plane as stored, " +
                "spec 5.2 and 5.3; p its position in quarter units), and its own mesh of the packet's kept triangles " +
                "with positions stored / 4; each distinct packet is decoded once and its arrays reused; mirrored codes " +
                "1, 2, 4 and 7 keep their negative-determinant transforms and a non-unit cosine/sine (BAR element 22) is " +
                "applied as stored; one vertex per distinct (pool vertex, slot UV) of a batch's kept triangles"),
            new ModelStaticAdmissionRule("bmt.bos.level.xbox-elements",
                "a drawable Xbox world element (flag 0x0080 clear) whose mesh record decodes (spec 7)",
                XboxElementsRule + "; the node transform, the mirrors and the non-unit cosine/sine (BAR element 23) as on " +
                "the PS2"),
            new ModelStaticAdmissionRule(OrientationRuleId, "every kept triangle", OrientationRule),
            new ModelStaticAdmissionRule(NormalRepairRuleId,
                "a stored normal of length 0 or below half the console's scale (PS2 64, Xbox 16384)", NormalRepairRule),
            new ModelStaticAdmissionRule("bmt.bos.level.textures",
                "a textured element (cell != 0) whose descriptor resolves in the level's texture pack (spec 9)",
                "one image (on a conversion read an indexed PNG of the decoded indices and the logical palette, on the " +
                "Xbox first through the loader's saturation boost (" + XboxSaturationRuleId + "), modulated " +
                "by the element's one vertex color and lowered by its alpha class, or a truecolor PNG baked from its " +
                "varying vertex colors, " + LightBakeRuleId + "; an inspection read decodes no pixel) " +
                "and one double-sided material, MASK for a cutout, else OPAQUE (" + CutoutRuleId + ", " +
                DarkeningRuleId + ", " + EnvironmentRuleId + "); the palette row keeps the stored RGBA (PS2 alpha " +
                "0..0x80 in GS CSM1 order, read in logical order; Xbox 0..255, stored linearly); PS2 UVs u = U / (16 " +
                "width), v = V / (16 height), v down (spec 6.5); Xbox UVs by " + XboxUvRuleId),
            new ModelStaticAdmissionRule(AmbientRuleId, "every level: the vertex alpha Af its world textures draw with",
                AmbientRule),
            new ModelStaticAdmissionRule(CutoutRuleId,
                "a flag-0x400 element (without 0x10 or 0x200): an alpha-tested cutout", CutoutRule),
            new ModelStaticAdmissionRule(DarkeningRuleId,
                "a plain element (no flag 0x10, 0x200 or 0x400), and a PS2 flag-0x10 element's batches drawn under " +
                "ALPHA_1 = 2", DarkeningRule),
            new ModelStaticAdmissionRule(EnvironmentRuleId,
                "a flag-0x10 element (without 0x200 or 0x400): the environment-mapped second pass", EnvironmentRule),
            new ModelStaticAdmissionRule(UnclassifiedRuleId, "flag 0x200, or 0x10 together with 0x400",
                UnclassifiedRule),
            new ModelStaticAdmissionRule(XboxAlphaRuleId, "an Xbox world texture's alpha", XboxAlphaRule),
            new ModelStaticAdmissionRule(VertexLightRuleId, "every drawable world element's pool vertex",
                VertexLightRule),
            new ModelStaticAdmissionRule(LightSetRuleId, "every level: the lights its world vertices are lit by",
                LightSetRule),
            new ModelStaticAdmissionRule(LightBakeRuleId,
                "every drawn world element: how its vertex colors reach the document", LightBakeRule),
            new ModelStaticAdmissionRule(XboxLightingRuleId, "an Xbox level's world vertex colors", XboxLightingRule),
            new ModelStaticAdmissionRule(XboxLightingPrecisionRuleId,
                "an Xbox level's world vertex colors: what the reads leave open", XboxLightingPrecisionRule),
            new ModelStaticAdmissionRule(XboxDisplayGammaRuleId, "an Xbox level's displayed picture",
                XboxDisplayGammaRule),
            new ModelStaticAdmissionRule(LightingRuleId, "every world element: what the static state leaves out",
                LightingRule),
            new ModelStaticAdmissionRule(XboxUvRuleId, "an Xbox world vertex's UV", XboxUvRule),
            new ModelStaticAdmissionRule(XboxSaturationRuleId, "an Xbox texture's palette", XboxSaturationRule),
            new ModelStaticAdmissionRule("bmt.bos.level.untextured", "cell 0, or a descriptor that does not resolve",
                UntexturedRule),
            new ModelStaticAdmissionRule(WaterRuleId, "a water element (flags 0x0081)", WaterRule + "; " + WaterAlphaRule),
            new ModelStaticAdmissionRule("bmt.bos.level.passes",
                "flag 0x0010 (the environment-mapped second pass) and flag 0x0400 (the alpha-tested cutout)",
                "kept as native rows too (bmt.bos.level.passes, with a PS2 packet's raw DIRECT register writes; the " +
                "Xbox sets the state in its draw, spec 17.1); drawn by " + CutoutRuleId + " and " + EnvironmentRuleId +
                ", every drawn PS2 batch's stored ALPHA_1 and TEST_1 checked against its element's class in the alpha " +
                "rows"),
            new ModelStaticAdmissionRule("bmt.bos.level.markers", "a placement that is a position", MarkerRule),
            new ModelStaticAdmissionRule(ObjectsRuleId,
                "a placement of a class 0, 1, 2, 3 or 13 record with a non-zero +0x30 mesh tag that resolves to the " +
                "console's object mesh", ObjectsRule),
            new ModelStaticAdmissionRule(ObjectMatrixRuleId, "every placed object", ObjectMatrixRule),
            new ModelStaticAdmissionRule(ObjectClassesRuleId, "a placement of a class 0, 2, 3 or 13 record",
                ObjectClassesRule),
            new ModelStaticAdmissionRule(ActorPoseRuleId, "a placed actor (class 0)", ActorPoseRule),
            new ModelStaticAdmissionRule(ActorPoseAssumedRuleId, "a placed actor (class 0)", ActorPoseAssumedRule),
            new ModelStaticAdmissionRule(ActorWeaponRuleId, "every weapon a placed actor spawns (up to three)",
                ActorWeaponRule),
            new ModelStaticAdmissionRule(ObjectScaleRuleId, "every placed object", ObjectScaleRule),
            new ModelStaticAdmissionRule("bmt.bos.level.object-submeshes", "every placed object's mesh",
                ObjectSubmeshRule),
            new ModelStaticAdmissionRule(ObjectUvRuleId, "every placed object's UVs", ObjectUvRule),
            new ModelStaticAdmissionRule("bmt.bos.level.object-textures", "every placed object's texture",
                ObjectTextureRule),
            new ModelStaticAdmissionRule(ObjectAlphaRuleId, "every placed object's bound texture: its alpha and mode",
                ObjectAlphaRule),
            new ModelStaticAdmissionRule(ObjectXboxAlphaRuleId, "an Xbox object texture's alpha and its mesh's class",
                ObjectXboxAlphaRule),
            new ModelStaticAdmissionRule(ObjectAlphaStateRuleId,
                "every placed object: the object state its alpha does not model", ObjectAlphaStateRule),
            new ModelStaticAdmissionRule("bmt.bos.level.object-geometry", "every placed object's kept triangles",
                "oriented and given normals by the S8 mesh rules (bmt.bos.mesh.orientation/1, and the Assumed " +
                "bmt.bos.mesh.normal-repair/1), every material double-sided"),
            new ModelStaticAdmissionRule("bmt.bos.level.world-state",
                "the kd-tree, the ground tables, the shadow mask, the region at 0xB8, the element groups and the automap",
                "kept as native rows (bmt.bos.level.world, raw bytes with full native detail); the ground tables also " +
                "become the scene.collision layer (" + GroundRuleId + ") and the ground rows (bmt.bos.level.ground, " +
                "bmt.bos.level.ground-records, bmt.bos.level.ground-placements)"),
            new ModelStaticAdmissionRule(GroundRuleId,
                "a ground record whose flag bit 1 is clear, whose patch holds samples and whose cosine and sine are not " +
                "both 0 (spec 12)", GroundRule),
            new ModelStaticAdmissionRule(GroundQueryRuleId,
                "every placement's ground, and the highest-match choice among overlapping records", GroundQueryRule),
            new ModelStaticAdmissionRule(GroundExtentRuleId, "every drawn ground record", GroundExtentRule),
            new ModelStaticAdmissionRule("bmt.bos.level.master-table",
                "a .DDF holding more than one level record (ALL.DDF: 85)",
                "declined (Unsupported): master table, not a level"),
            new ModelStaticAdmissionRule("bmt.bos.level.no-world",
                "a level whose slot-0 world is in no resident clump: Xbox LAB_2b, whose disc ships no world, no placement " +
                "list and no script, its _T clump holding only lab_2b.hsh (spec 1.2)",
                "declined (Unsupported): the Xbox disc ships no world for LAB_2b")
        ]);
}
