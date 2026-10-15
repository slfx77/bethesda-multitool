using Slfx77.Multitool.Core.Documents;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The document diagnostics the Daggerfall scene readers raise (cut-2 SCENE-3D plan, slice S3), each code at most once
///     per document, beside the placed meshes' own XnGine diagnostics, which the scene keeps once per distinct mesh. Every
///     message is raw text.
/// </summary>
internal static class DaggerfallSceneDiagnostics
{
    /// <summary>Model objects whose ARCH3D id resolves to nothing (absent, ambiguous, too large or unreadable).</summary>
    public const string MeshUnresolved = "bmt.daggerfall.scene.mesh-unresolved";

    /// <summary>Model objects whose reference slot is outside the table or holds no numbered id.</summary>
    public const string SlotUnresolved = "bmt.daggerfall.scene.slot-unresolved";

    /// <summary>Flats whose sprite resolves to nothing.</summary>
    public const string FlatUnresolved = "bmt.daggerfall.scene.flat-unresolved";

    /// <summary>A flat sprite whose image could not be bound, so its quad is placed untextured.</summary>
    public const string SpriteUntextured = "bmt.daggerfall.scene.sprite-untextured";

    /// <summary>The flats' size, anchor, facing and transparency as FALL.EXE draws them, and what stays approximate.</summary>
    public const string FlatPresentation = "bmt.daggerfall.scene.flat-presentation";

    /// <summary>
    ///     Flat sprites whose 256 + scale is not positive: FALL.EXE's 16-bit factor (256 + scale) &amp; 0xFFFF applies (0
    ///     draws nothing, below that a 16-bit-wrapped giant); no retail record.
    /// </summary>
    public const string FlatScaleWrapped = "bmt.daggerfall.scene.flat-scale-wrapped";

    /// <summary>
    ///     Objects in object lists FALL.EXE never loads, kept as native rows and not drawn by default; the models among them
    ///     are placed in the default-off <c>scene.editor</c> layer set (owner ruling 2026-10-14).
    /// </summary>
    public const string UnloadedObjects = "bmt.daggerfall.scene.unloaded-objects";

    /// <summary>
    ///     Models FALL.EXE deletes off a dungeon's grid origin (703 or 704 slots), kept as native rows and placed only in the
    ///     default-off <c>scene.editor</c> layer set (owner ruling 2026-10-14).
    /// </summary>
    public const string GridDeletedModels = "bmt.daggerfall.scene.grid-deleted-models";

    /// <summary>Flat sprites hold more than frame 0; the quad shows frame 0.</summary>
    public const string FlatFrame0 = "bmt.daggerfall.scene.flat-frame0";

    /// <summary>
    ///     The RDB scenes' TEXTURE.199 editor flats are kept as marker rows, by role, and drawn as nothing (B5,
    ///     <see cref="DaggerfallRdbMarkers" />); until 2026-10-09 they were billboards in the default-off editor layer set.
    /// </summary>
    public const string EditorFlats = "bmt.daggerfall.scene.editor-flats";

    /// <summary>
    ///     The RDB scenes' person flats (B5, <see cref="DaggerfallPersonFlats" />): flats outside TEXTURE.199 whose byte +0xA
    ///     is 0x1D become kind-8 persons drawn like every RDB flat; the diagnostic counts them and those FLATS.CFG's '?'
    ///     gate would hide.
    /// </summary>
    public const string Persons = "bmt.daggerfall.scene.persons";

    /// <summary>The scene's lights are kept as native rows (SA-L1).</summary>
    public const string LightsNative = "bmt.daggerfall.scene.lights-native";

    /// <summary>The scene's actions are kept as native rows (SA-L2).</summary>
    public const string ActionsNative = "bmt.daggerfall.scene.actions-native";

    /// <summary>Dungeon slots whose block resolves to nothing, or whose family index names no letter.</summary>
    public const string BlockUnresolved = "bmt.daggerfall.scene.block-unresolved";

    /// <summary>A dungeon record whose unused block slots are not all zero (none on retail).</summary>
    public const string UnusedSlotsNonZero = "bmt.daggerfall.scene.unused-slots-nonzero";

    /// <summary>Images used by several placed meshes are carried once per mesh document.</summary>
    public const string ImagesPerMesh = "bmt.daggerfall.scene.images-per-mesh";

    /// <summary>The placed documents' own diagnostics were aggregated by code to stay inside the document's bound.</summary>
    public const string MeshDiagnosticsAggregated = "bmt.daggerfall.scene.mesh-diagnostics-aggregated";

    /// <summary>Creates a diagnostic with raw text.</summary>
    /// <param name="code">The code.</param>
    /// <param name="message">The raw message.</param>
    /// <returns>The diagnostic.</returns>
    public static SceneDiagnostic Create(string code, string message)
    {
        return new SceneDiagnostic(code, DocumentText.Raw(message));
    }
}
