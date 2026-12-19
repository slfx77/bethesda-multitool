using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Shadowkey;

/// <summary>
///     The diagnostics the Shadowkey mesh and zone readers raise (cut-2 plan sections 3.3 to 3.7 and 4.6). Every message
///     is raw text; each code is raised at most once per document it is created for.
/// </summary>
/// <remarks>
///     There is no magenta diagnostic: the game keys a displayed 0x0F0F skin texel (reverse-engineered from
///     <c>6R51.APP</c> 2026-10-12), so the readers draw it as the game does and state the rule in the mesh header row
///     (<see cref="ShadowkeyModelNativeState.MeshColorKey" />, <see cref="ShadowkeyModelNativeState.DisplayedTexelSampling" />).
///     The retired codes <c>bmt.shadowkey.mesh.magenta-opaque</c> and <c>bmt.shadowkey.zone.placed-magenta-opaque</c>
///     announced the old opaque reading, and <c>bmt.shadowkey.zone.tile-texturing-unresolved</c> the untextured gray
///     terrain, retired 2026-10-26 when the face rule, the texture coordinates and the light were read from
///     <c>6R51.APP</c> (<c>docs/formats/shadowkey-6r51-zone-textures-20261026.md</c>). The codes
///     <c>bmt.shadowkey.zone.chirality-assumed</c> and <c>bmt.shadowkey.zone.pitch-roll-unapplied</c> announced the
///     unmirrored yaw-only placement map, retired 2026-10-27 when the placed composite was read from <c>6R51.APP</c>
///     (<see cref="PlacementComposite" />; <c>docs/formats/shadowkey-6r51-entity-composite-20261027.md</c>).
///     <see cref="Create(string, string)" /> raises a Warning, <see cref="Create(string, string, SceneDiagnosticSeverity)" />
///     the severity a code states.
/// </remarks>
internal static class ShadowkeyModelDiagnostics
{
    /// <summary>
    ///     A record carries several skins; the entity table or a script picks one, skin 0 is shown by default and every
    ///     skin node carries the clips (D4, Shared SA-K3).
    /// </summary>
    public const string SkinSelection = "bmt.shadowkey.mesh.skin-selection";

    /// <summary>An animated record's clips are Step (read, G2) and declare no loop: the caller chooses per play (G3).</summary>
    public const string StepInterpolation = "bmt.shadowkey.mesh.step-interpolation";

    /// <summary>A multi-frame sequence at rate 1, the slowest retail rate (1.46 frames per second; G6, no special case).</summary>
    public const string RateSuspect = "bmt.shadowkey.mesh.rate-suspect";

    /// <summary>The record carries the humanoid sequence table: bodies and weapons play it in lockstep (gap G4).</summary>
    public const string ActorAssembly = "bmt.shadowkey.mesh.actor-assembly";

    /// <summary>
    ///     Information: a closed record winds clockwise seen from outside as stored, so the game's unconditional
    ///     screen-winding cull (0x100566D0) draws its inside, and so does the single-sided document (4 of the closed
    ///     retail records).
    /// </summary>
    public const string ReversedWinding = "bmt.shadowkey.mesh.reversed-winding";

    /// <summary>
    ///     Information: the skin is taller than wide, so the game never shows its rows past the width (the rasterizers mask
    ///     v with the width's mask, 0x1005116C); retail startooth and urn.
    /// </summary>
    public const string RowsNeverShown = "bmt.shadowkey.mesh.rows-never-shown";

    /// <summary>
    ///     A texture coordinate of a skin wider than tall reaches past its rows, where the game reads the words after the
    ///     skin; the document repeats the skin (no retail face).
    /// </summary>
    public const string RowsPastSkin = "bmt.shadowkey.mesh.rows-past-skin";

    /// <summary>
    ///     The skin width is not a power of two from 2 to 256, which the game draws through a 128-texel mask the document
    ///     does not model (no retail record).
    /// </summary>
    public const string WidthMaskUnmodeled = "bmt.shadowkey.mesh.width-mask-unmodeled";

    /// <summary>
    ///     Always on a zone: the terrain is the static union of the faces the game picks by eye height and camera side,
    ///     interior cells only, every interior blocked cell's top and walls drawn.
    /// </summary>
    public const string StaticFaceSelection = "bmt.shadowkey.zone.static-face-selection";

    /// <summary>On a zone with terrain: each triangle is drawn at one light row, its centroid's (a stated approximation).</summary>
    public const string LightPerTriangle = "bmt.shadowkey.zone.light-per-triangle";

    /// <summary>Always on a zone: the view-dependent terms the game applies are not drawn (zero view distance).</summary>
    public const string ViewTermsNotDrawn = "bmt.shadowkey.zone.view-terms-not-drawn";

    /// <summary>
    ///     On a zone whose faces fold or flatten: triangles wound against their face's front dropped (or kept where the game
    ///     also draws that side) and zero-area triangles dropped, with the counts.
    /// </summary>
    public const string FoldedTriangles = "bmt.shadowkey.zone.folded-triangles";

    /// <summary>
    ///     Information: a zone places meshes as <c>6r51.app</c>'s mesh drawer composes them (the record mirrored in x,
    ///     E = Ry(Angle2 + 0x8000) Rx(Angle0) Rz(-Angle1), drawn 64 below its z), with the counts and the stated
    ///     approximations.
    /// </summary>
    public const string PlacementComposite = "bmt.shadowkey.zone.placement-composite";

    /// <summary>
    ///     Information: rows with entity id 1 are the camera start InitLevel reads (0x10025C64), not entities; they are not
    ///     composed (42 retail rows, two a zone).
    /// </summary>
    public const string CameraStartRows = "bmt.shadowkey.zone.camera-start-rows";

    /// <summary>
    ///     Information: rows whose entity id read signed is below 1 create nothing in the game (InitLevel's signed compare,
    ///     0x10025C64); they are not composed (no retail row).
    /// </summary>
    public const string UncreatedRows = "bmt.shadowkey.zone.uncreated-rows";

    /// <summary>
    ///     A placement's 8.8 scale has bit 15 set; read signed as the drawer reads +0x5E, it is drawn reflected (no retail
    ///     placement).
    /// </summary>
    public const string ReflectedPlacements = "bmt.shadowkey.zone.reflected-placements";

    /// <summary>A placement resolves to an animated record, shown at frame 0 (D6).</summary>
    public const string StaticPlacements = "bmt.shadowkey.zone.static-placements";

    /// <summary>The zone's sky payload has the uncounted texture header (plan section 4.5).</summary>
    public const string SkyTextureHeader = "bmt.shadowkey.zone.sky-texture-header";

    /// <summary>
    ///     A placed record carries several skins: each placement shows the skin its Init's SetSkin sets (0-based), and one
    ///     that sets none shows skin 0, the assumed creation value (replaces <c>placed-skin-default</c>, 2026-10-28).
    /// </summary>
    public const string PlacedSkinScripted = "bmt.shadowkey.zone.placed-skin-scripted";

    /// <summary>A placement's Init sets a scale that is not a literal; the <c>.ent</c> scale is drawn (35 retail).</summary>
    public const string ScriptScaleUnknown = "bmt.shadowkey.zone.script-scale-unknown";

    /// <summary>
    ///     Information: a created row's field passes the script rule but no file has its name (retail teleporter.s, 5 rows).
    /// </summary>
    public const string ScriptAbsent = "bmt.shadowkey.zone.script-absent";

    /// <summary>Information: a loaded script is malformed and was read to the end of its file (four retail files).</summary>
    public const string ScriptTolerated = "bmt.shadowkey.zone.script-tolerated";

    /// <summary>A loaded script yields no method (or is past the reader's budget); its rows keep the <c>.ent</c> state.</summary>
    public const string ScriptUnparsed = "bmt.shadowkey.zone.script-unparsed";

    /// <summary>
    ///     Information: placements whose Init calls <c>ShowEntity(false)</c>, which the entity draw skips (0x10065008; the
    ///     skip read in the staging run, one reader, not independently verified); they are composed in the layer set
    ///     <c>shadowkey.zone.hidden-at-load</c>, off by default (retail lothcav rows 46, 190).
    /// </summary>
    public const string HiddenAtLoad = "bmt.shadowkey.zone.hidden-at-load";

    /// <summary>
    ///     Information: a placed record is closed and wound clockwise seen from outside as stored; the game draws its
    ///     inside, and so does the zone (<see cref="ReversedWinding" />).
    /// </summary>
    public const string PlacedReversedWinding = "bmt.shadowkey.zone.placed-reversed-winding";

    /// <summary>Information: a placed record's skin is taller than wide (<see cref="RowsNeverShown" />).</summary>
    public const string PlacedRowsNeverShown = "bmt.shadowkey.zone.placed-rows-never-shown";

    /// <summary>A placement resolves to no resident mesh (0 retail); it is kept in native state only.</summary>
    public const string PlacementUnresolved = "bmt.shadowkey.zone.placement-unresolved";

    /// <summary>A raw-text diagnostic, a Warning.</summary>
    public static SceneDiagnostic Create(string code, string message)
    {
        return new SceneDiagnostic(code, DocumentText.Raw(message));
    }

    /// <summary>A raw-text diagnostic with the severity its code states.</summary>
    public static SceneDiagnostic Create(string code, string message, SceneDiagnosticSeverity severity)
    {
        return new SceneDiagnostic(code, DocumentText.Raw(message), severity);
    }
}
