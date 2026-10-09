namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The document diagnostics only the RMB exterior scene raises (cut-2 SCENE-3D plan, slice S4), each code at most once
///     per document, beside the codes it shares with the RDB scenes (<see cref="DaggerfallSceneDiagnostics" />: unresolved
///     meshes and flats, the flat presentation, frame 0, wrapped scales, images per mesh, aggregated mesh diagnostics and,
///     for a location, unresolved blocks). Messages are raw text, built through <see cref="DaggerfallSceneDiagnostics.Create" />.
/// </summary>
internal static class DaggerfallRmbSceneDiagnostics
{
    /// <summary>
    ///     The ground and its scenery flats as drawn (RE-31): the climate set, the counts, the blocks stamped one row south
    ///     (the northmost row of an 8-row location), the engine state shown and what stays approximate (the generated
    ///     terrain's own tiles, the autotiler).
    /// </summary>
    public const string Ground = "bmt.daggerfall.scene.rmb-ground";

    /// <summary>The ground's tiles name records of a ground set that does not resolve, so no ground is drawn.</summary>
    public const string GroundUnresolved = "bmt.daggerfall.scene.rmb-ground-unresolved";

    /// <summary>
    ///     Sub-block flats are placed where FALL.EXE composes them, which puts most retail ones outside their block (RE-31):
    ///     their stored positions are block-absolute in the sub-block's frame.
    /// </summary>
    public const string SubBlockFlatPositions = "bmt.daggerfall.scene.rmb-subblock-flat-positions";

    /// <summary>The sub-blocks' interior sets are kept native: the scene is the exterior.</summary>
    public const string InteriorsNative = "bmt.daggerfall.scene.rmb-interiors-native";

    /// <summary>
    ///     Every placement follows FALL.EXE's vertical rule over a flat ground at H = 0 (RE-31): the location's absolute
    ///     terrain height is not modeled, and FALL.EXE 1.0 raises sub-block content by 4 where 1.07 raises it by 6.
    /// </summary>
    public const string VerticalGroundPlane = "bmt.daggerfall.scene.rmb-vertical-ground-plane";

    /// <summary>TEXTURE.199 editor markers are kept in the markers row, not drawn (FALL.EXE draws them only with the marker option).</summary>
    public const string Markers = "bmt.daggerfall.scene.rmb-markers";

    /// <summary>
    ///     Flats FALL.EXE does not draw: skipped texture words (0 or 0xFFFF) of a flat or of a person object. Until B12 the
    ///     person objects were counted here as separate objects not drawn (now <see cref="Persons" />).
    /// </summary>
    public const string FlatsNotDrawn = "bmt.daggerfall.scene.rmb-flats-not-drawn";

    /// <summary>
    ///     Block flats with a faction word are FALL.EXE's person objects, drawn like misc flats in the default state (B5,
    ///     <see cref="DaggerfallPersonFlats" />): their count, factions, and how many FLATS.CFG's '?' gate would hide.
    /// </summary>
    public const string Persons = "bmt.daggerfall.scene.rmb-persons";

    /// <summary>The block (or location) places no model or flat: only ground, scenery or native-only objects.</summary>
    public const string NothingPlaced = "bmt.daggerfall.scene.rmb-nothing-placed";
}
