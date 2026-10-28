using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     The document diagnostics the Battlespire level scene reader raises (cut-2 SCENE-3D plan, slice S1), each code at most
///     once per document, beside the placed meshes' own XnGine diagnostics, which the scene keeps once per distinct mesh
///     (<see cref="Bs6SceneComposition" />). Every message is raw text.
/// </summary>
internal static class Bs6SceneDiagnostics
{
    /// <summary>Placements whose LFIL mesh resolves to nothing (absent, ambiguous, too large or unreadable).</summary>
    public const string MeshUnresolved = "bmt.battlespire.bs6.mesh-unresolved";

    /// <summary>Placements whose IDFI indexes outside the level's mesh list.</summary>
    public const string PlacementOutOfRange = "bmt.battlespire.bs6.placement-out-of-range";

    /// <summary>Flats whose sprite resolves to nothing.</summary>
    public const string FlatUnresolved = "bmt.battlespire.bs6.flat-unresolved";

    /// <summary>
    ///     FLADs GAME.EXE turns into markers (object type 0x22) and never draws, kept as native rows with their kind and
    ///     position (<see cref="Bs6SceneNativeState.MarkersKind" />).
    /// </summary>
    public const string FlatMarkers = "bmt.battlespire.bs6.flat-markers";

    /// <summary>A flat sprite whose image could not be bound, so its quad is placed untextured.</summary>
    public const string SpriteUntextured = "bmt.battlespire.bs6.sprite-untextured";

    /// <summary>
    ///     The flats' anchor, facing and size as GAME.EXE draws them (RE-28; the size traced 2026-10-07), and what stays
    ///     approximate (the GLB rest pose, frame 0 of animated sprites).
    /// </summary>
    public const string FlatPresentation = "bmt.battlespire.bs6.flat-presentation";

    /// <summary>Flats carry a non-zero SCAL, which is kept and not applied.</summary>
    public const string FlatScaleUnapplied = "bmt.battlespire.bs6.flat-scal-unapplied";

    /// <summary>Flat sprites hold more than frame 0; the quad shows frame 0.</summary>
    public const string FlatFrame0 = "bmt.battlespire.bs6.flat-frame0";

    /// <summary>The level's lights are kept as native rows (SA-L1).</summary>
    public const string LightsNative = "bmt.battlespire.bs6.lights-native";

    /// <summary>BSI images used by several placed meshes are carried once per mesh document.</summary>
    public const string ImagesPerMesh = "bmt.battlespire.bs6.images-per-mesh";

    /// <summary>The placed meshes' own diagnostics were aggregated by code to stay inside the document's bound.</summary>
    public const string MeshDiagnosticsAggregated = "bmt.battlespire.bs6.mesh-diagnostics-aggregated";

    /// <summary>
    ///     A lit read (the world view only, <see cref="Bs6SceneLighting" />): the level's ambient, the planes per light row,
    ///     the variants, what keeps its colour and what is not applied.
    /// </summary>
    public const string Lighting = "bmt.battlespire.bs6.lighting";

    /// <summary>
    ///     A lit read's point lights: the LITD lights used, how many lights the faces register, what moved, the rule, the
    ///     centroid sample and what is assumed.
    /// </summary>
    public const string LightPointLights = "bmt.battlespire.bs6.light-point-lights";

    /// <summary>A lit read's textures that carry no HTBL and the ramp each inherits by load order.</summary>
    public const string LightInheritedRamps = "bmt.battlespire.bs6.light-inherited-ramps";

    /// <summary>A lit read's placed documents drawn as read because their layout did not check.</summary>
    public const string LightUnlitDocuments = "bmt.battlespire.bs6.light-unlit-documents";

    /// <summary>
    ///     A world-view read drawn by Shared palette light programs (<see cref="Bs6ScenePaletteLight" />): what they draw
    ///     per pixel, what is approximate, and why a read, a mesh or a flat fell back to the baked variants.
    /// </summary>
    public const string PaletteLight = "bmt.battlespire.bs6.palette-light";

    /// <summary>Creates a diagnostic with raw text.</summary>
    /// <param name="code">The code.</param>
    /// <param name="message">The raw message.</param>
    /// <returns>The diagnostic.</returns>
    public static SceneDiagnostic Create(string code, string message)
    {
        return new SceneDiagnostic(code, DocumentText.Raw(message));
    }
}
