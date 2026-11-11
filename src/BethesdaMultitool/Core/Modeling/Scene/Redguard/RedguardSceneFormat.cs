using BethesdaMultitool.Core.Formats.Redguard;
using Slfx77.Multitool.Core.Models.Catalog;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     The static description of the Redguard map scene reader, <c>bmt.redguard.rgm</c> (cut-2 SCENE-3D plan, slice S2):
///     its format id, its source bound and its format metadata, whose admission rules state the dimension
///     (<see cref="SceneDimension" />), what is placed and what stays native.
/// </summary>
internal static class RedguardSceneFormat
{
    /// <summary>The reader's format id.</summary>
    public const string FormatId = "bmt.redguard.rgm";

    /// <summary>The reader's display name.</summary>
    public const string DisplayName = "Redguard RGM map (scene)";

    /// <summary>
    ///     The map database's file extension, which only names the map to its companion plan (WORLD.INI registers maps
    ///     by it); the probe and the companion bound read content (<see cref="IsMapFile" />).
    /// </summary>
    public const string MapExtension = ".RGM";

    /// <summary>The largest map the reader loads (<see cref="RedguardSceneSource.MaximumSourceBytes" />; retail maximum 798,907 bytes).</summary>
    public const int MaximumSourceBytes = RedguardSceneSource.MaximumSourceBytes;

    /// <summary>The supported-variant description.</summary>
    public const string Variant =
        "one maps\\*.RGM chunk stream (4-byte ASCII tag, big-endian u32 length, little-endian payload, a bare END " +
        "terminator) opening with a RAHD object table that tiles at 165 bytes per object: MPSO statics, MPOB objects, " +
        "MPSF flats, MPSL lights and MPMK markers, with the map's own 3dart ROB, the loose .3DC an empty ROB segment " +
        "stands for, WORLD.INI's palette and terrain, and the maps WLD";

    /// <summary>The unit policy text.</summary>
    public const string UnitPolicy =
        "the Redguard XnGine row, 1/20,480 m per native mesh unit (Assumed, RE-3); MPOB positions are native units (drawn " +
        "at 256 (pos >> 8)) and MPSO/MPSF positions world units scaled by 256, so the scene keeps the meshes' native " +
        "units and +Y-up basis";

    /// <summary>The format metadata the catalog and <c>scene info</c> read.</summary>
    public static ModelSourceFormatMetadata Metadata { get; } = new(DisplayName, [Variant], RedguardSceneUnits.Units,
        UnitPolicy,
        [
            SceneDimension.ThreeDRule,
            new ModelStaticAdmissionRule("bmt.redguard.rgm.statics",
                "an MPSO static whose segment name the map's own ROB holds with a payload",
                "one placement of the segment's cut-1c XnGine document (one document per distinct segment, shared by the " +
                "composer) under its stored 4.28 matrix, transformed by " + RedguardSceneUnits.PlacementRuleId +
                "; an absent or unreadable segment stays a native row"),
            new ModelStaticAdmissionRule("bmt.redguard.rgm.objects",
                "an MPOB object that names a mesh the map's own ROB holds",
                "one placement of the segment's document under RG.EXE's Ry(-y) Rx(-x) Rz(-z) of the masked 2,048-per-turn " +
                "words at 256 (pos >> 8), as RG.EXE draws it, transformed by " + RedguardSceneUnits.PlacementRuleId +
                "; an object without a mesh (markers, emitters, lights, world entries) stays a native row"),
            new ModelStaticAdmissionRule(RedguardSceneUnits.FrameRuleId,
                "every static, object and flat placement and the terrain",
                "the scene maps RG.EXE's world by Q = diag(1, -1, -1), the map the reader normalizes each mesh by, so the " +
                "scene is a proper image of the game and every placement is Q M Q; nothing is reflected and no " +
                "reflected-face rule is declared (RG.EXE displays its native frame right-handed, RG-C1)"),
            new ModelStaticAdmissionRule("bmt.redguard.rgm.placeholders",
                "a ROB segment of size 0 (an empty placeholder)",
                "the loose 3dart .3DC of the same name, read by bmt.redguard.3dc under the placeholder's ROB facts (the map " +
                "palette), textured through its recovered UV words: for a row naming the placeholder its frame 0 with the " +
                "later frames a Step pose clip, for an actor row a still of its rest frame; a nonempty segment never falls " +
                "back to a loose file"),
            new ModelStaticAdmissionRule("bmt.redguard.rgm.actors",
                "an MPOB row that names no mesh whose RAHD object (matched by label) owns RAAN animation meshes",
                "one placement, at the row's transform as any object, of a still of the frame RG.EXE first shows: RAGR " +
                "group 0's first kind-0 entry through RAAN's flat frame table (RG-3DC R8; 0x9225D, 0x1A0D7, 0x1A434), the " +
                "mesh resolved through the map's ROB (an empty placeholder: its loose .3DC at that frame; an inline segment: " +
                "frame 0 only); scripts are not run, so every such row is drawn; a row without a rest frame, or a map whose " +
                "animation table does not read, stays a native row"),
            new ModelStaticAdmissionRule("bmt.redguard.rgm.flats",
                "an MPSF flat whose TEXTURE.nnn record resolves to an image or a solid swatch",
                "a double-sided, full-bright (unlit) quad of the record's frame 0 through the map palette, as RG.EXE draws an " +
                "MPSF flat (it never shades or tints a retail flat, B6): (256 + the " +
                "record's +0x18 scale word) & 0xFFFF native units per texel on both axes, centered on the flat's position, " +
                "with a camera-plane billboard locked about +Y (all flats parallel, never toward the camera position); a " +
                "16-bit factor of 0 draws nothing and stays a native row, and a wrapped factor is drawn as computed, both " +
                "reported"),
            new ModelStaticAdmissionRule("bmt.redguard.rgm.terrain",
                "a WLD terrain WORLD.INI registers for the map (or, for an unregistered map, the same-stem WLD)",
                "one mesh at identity in the default-off scene.terrain layer set, positions under the scene frame Q with each " +
                "triangle wound up as RG.EXE draws it, its cells textured from the tile's surface set (302 on " +
                "retail) as RG.EXE steps them (texels 1 to 63 of each 64 x 64 record), every quad split on the (cx, cz)-" +
                "(cx+1, cz+1) diagonal RG.EXE draws and walks; scatter flats (WLD layer 1, zero on every retail file; RG.EXE " +
                "draws them only when the tile header's +4 word exceeds 1, 0 on every retail tile) are not placed, and a WLD " +
                "that names any is reported (" + RedguardSceneTerrain.GeometryRule + "); drawn with the raw texels, except " +
                "on a world view's Preview read and on an export read with " + ClassicExportLight.AppOption + "=" +
                ClassicExportLight.GameValue + " (the default of scene convert), which shade it under a WORLD.INI " +
                "world's sun (an export: the map's plan world) as RG.EXE shades the scape (" +
                RedguardScapeShading.RuleId + ")"),
            new ModelStaticAdmissionRule("bmt.redguard.rgm.lights-markers",
                "MPSL lights and MPMK markers",
                "kept as native rows with their fields until Shared's SceneLight and SceneMarker (SA-L1, SA-L2) exist"),
            new ModelStaticAdmissionRule("bmt.redguard.rgm.native",
                "the RAHD object table and every other chunk (scripts, strings, ropes, mesh sizes, navigation graphs, " +
                "collision spheres, RAGR)",
                "kept in the bmt.redguard.rgm.map native row (raw bytes with full native detail); of RAGR only each " +
                "animated object's group 0 is read (the rest frame), and no clip is played")
        ]);

    /// <summary>
    ///     Whether a file opens with the <c>RAHD</c> tag every map opens with, read from its first four bytes: the content
    ///     test the probe (<see cref="RedguardSceneModelProbe" />) starts with, never the file's extension. A file that
    ///     cannot be opened or holds fewer than four bytes is not a map.
    /// </summary>
    /// <param name="path">A file path.</param>
    /// <returns>True when the file's first four bytes are <c>RAHD</c>.</returns>
    public static bool IsMapFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> prefix = stackalloc byte[4];
            return stream.ReadAtLeast(prefix, prefix.Length, throwOnEndOfStream: false) == prefix.Length &&
                   prefix.SequenceEqual("RAHD"u8);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
