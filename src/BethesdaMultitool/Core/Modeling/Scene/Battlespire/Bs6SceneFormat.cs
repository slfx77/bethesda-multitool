using Slfx77.Multitool.Core.Models.Catalog;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     The static description of the Battlespire level scene reader, <c>bmt.battlespire.bs6</c> (cut-2 SCENE-3D plan,
///     slice S1): its format id, its source bound and its format metadata, whose admission rules state the dimension
///     (<see cref="SceneDimension" />), the placement and flat rules, and what stays native.
/// </summary>
internal static class Bs6SceneFormat
{
    /// <summary>The reader's format id.</summary>
    public const string FormatId = "bmt.battlespire.bs6";

    /// <summary>The reader's display name.</summary>
    public const string DisplayName = "Battlespire BS6 level (scene)";

    /// <summary>
    ///     The largest level the reader loads: 4 MiB (Assumed; the largest of the 45 retail levels is 259,282 bytes, and the
    ///     GUI's level probe uses the same bound).
    /// </summary>
    public const int MaximumSourceBytes = 4 * 1024 * 1024;

    /// <summary>The level's root chunk tag.</summary>
    public const string RootTag = "GNRL";

    /// <summary>The supported-variant description.</summary>
    public const string Variant =
        "one GNRL chunk tree per file (4-byte ASCII tag, little-endian u32 length, groups GNRL TEXI STRU SNAP VIEW CTRL " +
        "LINK OBJS OBJD LITS LITD FLAS FLAD): OBJS/LFIL mesh list and OBJD placements, FLAS/FLAD flats, LITS/LITD lights; " +
        "loose .BS6 files and BS6.BSA entries";

    /// <summary>The unit policy text.</summary>
    public const string UnitPolicy =
        "the Battlespire XnGine row, 2^-14 m per native mesh unit (Assumed, RE-4); placements in world units are scaled by " +
        "256 into the meshes' native units, so the scene keeps the meshes' units and +Y-up basis";

    /// <summary>The format metadata the catalog and <c>scene info</c> read.</summary>
    public static ModelSourceFormatMetadata Metadata { get; } = new(DisplayName, [Variant], Bs6SceneUnits.Units,
        UnitPolicy,
        [
            SceneDimension.ThreeDRule,
            new ModelStaticAdmissionRule("bmt.battlespire.bs6.placements",
                "an OBJD whose IDFI indexes the LFIL mesh list and whose mesh resolves as a companion (3D.BSA, then 3D.BS6, " +
                "then a loose .3D beside them)",
                "one placement of the mesh's cut-1c XnGine document (one document per distinct mesh, shared by the " +
                "composer), transformed by " + Bs6SceneUnits.PlacementRuleId + "; an unresolved mesh or an out-of-range " +
                "IDFI stays a native row"),
            new ModelStaticAdmissionRule("bmt.battlespire.bs6.flats",
                "a FLAD GAME.EXE draws (its FILN matches none of the loader's nine marker tests) whose FILN names an " +
                "image of BSI.BSA",
                "a double-sided quad of the bound image's frame 0 as GAME.EXE draws a BS6 FLAT in its default state: " +
                "centered on POSI (the centered handler sub_8B840, RE-28), with a camera-plane billboard locked about +Y " +
                "(all flats parallel, never toward the camera position), u along the camera's right and never mirrored; " +
                "W x H texels at BHDR +22 / 256 world units each (" + Bs6SceneSprites.SizeRuleId + ", traced); SCAL is " +
                "kept, not applied (GAME.EXE adds a constant 0)"),
            new ModelStaticAdmissionRule("bmt.battlespire.bs6.markers",
                "a FLAD whose FILN matches one of the loader's marker tests (start, rstart, bstart, restart, trigger, " +
                "stuff, monster1, monster2, user; ASCII case folded, 5, 6, 6, 6, 7, 5, 8, 8 and 4 characters compared)",
                "kept as a native row with its kind and position (" + Bs6SceneNativeState.MarkersKind + "), never " +
                "drawn: GAME.EXE makes it object type 0x22, which its submit dispatcher skips"),
            new ModelStaticAdmissionRule("bmt.battlespire.bs6.lights",
                "a LITD light",
                "kept as a native row (position, brightness, radius) until Shared's SceneLight (SA-L1) exists"),
            new ModelStaticAdmissionRule("bmt.battlespire.bs6.level-state",
                "views, snap grids, water, bits, bounds, the texture directory and every other chunk",
                "kept in the bmt.battlespire.bs6.level native row (raw bytes with full native detail)"),
            new ModelStaticAdmissionRule("bmt.battlespire.bs6.incomplete",
                "a GNRL chunk whose length does not span the whole file or entry (the retail BS6.BSA entry 'C', which " +
                "splices a second level into its light list)",
                "recognized and declined (Unsupported) by the probe")
        ]);
}
