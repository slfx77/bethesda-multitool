using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     The document diagnostics the Redguard map scene reader raises (cut-2 SCENE-3D plan, slice S2), each code at most
///     once per document, beside the placed documents' own diagnostics, which the scene keeps once per distinct document.
///     Every message is raw text.
/// </summary>
internal static class RedguardSceneDiagnostics
{
    /// <summary>Statics or objects whose mesh resolves to nothing (absent, unsafe, unreadable, or a missing loose file).</summary>
    public const string MeshUnresolved = "bmt.redguard.rgm.mesh-unresolved";

    /// <summary>
    ///     Empty ROB segments a row naming the placeholder places through their loose .3DC (frame 0; the placeholder bounds
    ///     name frame 1, O-4). An actor's still is reported by <see cref="ActorRestFrames" /> instead.
    /// </summary>
    public const string PlaceholderKeyframe = "bmt.redguard.rgm.placeholder-keyframe";

    /// <summary>
    ///     Information: the actor rows drawn as stills of their RAGR group-0 rest frame (RG-3DC R8, R9), the distinct
    ///     stills, and the rows without one with their reasons; scripts are not run.
    /// </summary>
    public const string ActorRestFrames = "bmt.redguard.rgm.actor-rest-frames";

    /// <summary>The map's animation table (RAHD, RAAN, RAGR) does not read, so no actor is drawn.</summary>
    public const string AnimationsUnread = "bmt.redguard.rgm.animations-unread";

    /// <summary>Flats whose texture key resolves to nothing.</summary>
    public const string FlatUnresolved = "bmt.redguard.rgm.flat-unresolved";

    /// <summary>
    ///     The flats' size, anchor and facing as RG.EXE draws them (RG-F1), and what stays approximate (the GLB rest pose,
    ///     frame 0 of animated records, camera lean and shake).
    /// </summary>
    public const string FlatPresentation = "bmt.redguard.rgm.flat-presentation";

    /// <summary>
    ///     Flat keys whose 256 + scale is not positive: RG.EXE's 16-bit factor (256 + scale) &amp; 0xFFFF applies (0 draws
    ///     nothing, below that a 16-bit-wrapped giant); no retail record.
    /// </summary>
    public const string FlatScaleWrapped = "bmt.redguard.rgm.flat-scale-wrapped";

    /// <summary>
    ///     The terrain's diagonal, winding and UVs are RG.EXE's; what stays approximate (no shading without a light, frame 0
    ///     of animated surfaces, the whole grid, no haze); it is the default-off terrain layer.
    /// </summary>
    public const string TerrainAssumed = "bmt.redguard.rgm.terrain-assumed";

    /// <summary>
    ///     A world view's terrain is shaded as RG.EXE shades the scape (B6): the WORLD.INI world, its light, the row census,
    ///     the polygons whose 32-bit product wraps in the engine and the choice made for them, the variant count, and the
    ///     haze left out.
    /// </summary>
    public const string TerrainShaded = "bmt.redguard.rgm.terrain-shaded";

    /// <summary>A world view asked for the terrain's light and it cannot be applied, so the raw texels are drawn.</summary>
    public const string TerrainShadeUnavailable = "bmt.redguard.rgm.terrain-shade-unavailable";

    /// <summary>The terrain the companion plan names is missing, unreadable or procedural.</summary>
    public const string TerrainUnresolved = "bmt.redguard.rgm.terrain-unresolved";

    /// <summary>
    ///     The terrain's scatter layer (WLD layer 1) names billboards the scene does not place; zero on every retail WLD, so
    ///     only a non-retail terrain raises it.
    /// </summary>
    public const string TerrainScatterUnplaced = "bmt.redguard.rgm.terrain-scatter-unplaced";

    /// <summary>The map's ROB is missing or unreadable, so no static or object is placed.</summary>
    public const string ArchiveUnavailable = "bmt.redguard.rgm.rob-unavailable";

    /// <summary>WORLD.INI is missing or unreadable, so the map is treated as unregistered.</summary>
    public const string RegistryUnavailable = "bmt.redguard.rgm.registry-unavailable";

    /// <summary>Object rows that name no mesh and draw no actor (markers, emitters, lights, world entries) are kept as native rows.</summary>
    public const string ObjectsNative = "bmt.redguard.rgm.objects-native";

    /// <summary>The map's lights are kept as native rows (SA-L1).</summary>
    public const string LightsNative = "bmt.redguard.rgm.lights-native";

    /// <summary>The map's markers are kept as native rows (SA-L2).</summary>
    public const string MarkersNative = "bmt.redguard.rgm.markers-native";

    /// <summary>Ropes and chains (MPRP) are kept as native spans and not drawn.</summary>
    public const string RopesNative = "bmt.redguard.rgm.ropes-native";

    /// <summary>Collision spheres (RAVC) are kept as native spans; the collision layer is empty.</summary>
    public const string CollisionNative = "bmt.redguard.rgm.collision-native";

    /// <summary>
    ///     The RAGR chunk: only each animated object's group 0 is read (the rest frame, RG-3DC R8); its clips are kept as a
    ///     native span and none is played. The code keeps its pre-RG-3DC spelling.
    /// </summary>
    public const string AnimationUndecoded = "bmt.redguard.rgm.ragr-undecoded";

    /// <summary>Textures used by several placed documents are carried once per document.</summary>
    public const string ImagesPerDocument = "bmt.redguard.rgm.images-per-document";

    /// <summary>The placed documents' own diagnostics were aggregated by code to stay inside the document's bound.</summary>
    public const string PlacedDiagnosticsAggregated = "bmt.redguard.rgm.placed-diagnostics-aggregated";

    /// <summary>A named FXART material has no usable color or image.</summary>
    public const string FxMaterialMissing = "bmt.redguard.rgm.fx-material-missing";

    /// <summary>The hardware art and palette used to draw the world.</summary>
    public const string FxArt = "bmt.redguard.rgm.fx-art";

    /// <summary>Creates a diagnostic with raw text.</summary>
    /// <param name="code">The code.</param>
    /// <param name="message">The raw message.</param>
    /// <returns>The diagnostic.</returns>
    public static SceneDiagnostic Create(string code, string message)
    {
        return new SceneDiagnostic(code, DocumentText.Raw(message));
    }
}
