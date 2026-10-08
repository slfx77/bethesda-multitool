namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The document diagnostics only the RMB exterior scene raises (cut-2 SCENE-3D plan, slice S4), each code at most once
///     per document, beside the codes it shares with the RDB scenes (<see cref="DaggerfallSceneDiagnostics" />: unresolved
///     meshes and flats, the flat presentation, editor flats, frame 0, wrapped scales, images per mesh, aggregated mesh
///     diagnostics and, for a location, unresolved blocks). Messages are raw text, built through
///     <see cref="DaggerfallSceneDiagnostics.Create" />.
/// </summary>
internal static class DaggerfallRmbSceneDiagnostics
{
    /// <summary>The ground tile and scenery grids are kept native: their textures need the location's climate.</summary>
    public const string GroundNative = "bmt.daggerfall.scene.rmb-ground-native";

    /// <summary>Sub-block exterior flats are kept native: FALL.EXE's composition of their position was not read.</summary>
    public const string SubBlockFlatsNative = "bmt.daggerfall.scene.rmb-subblock-flats-native";

    /// <summary>The sub-blocks' interior sets are kept native: the scene is the exterior.</summary>
    public const string InteriorsNative = "bmt.daggerfall.scene.rmb-interiors-native";

    /// <summary>The block's own (misc) models are turned by an inferred rule (<see cref="DaggerfallRmbSceneUnits.MiscRotationRuleId" />).</summary>
    public const string MiscRotationInferred = "bmt.daggerfall.scene.rmb-misc-rotation-inferred";

    /// <summary>The engine's terrain height and the sub-block models' vertical rule are not modeled; stored Y is used.</summary>
    public const string VerticalNotModeled = "bmt.daggerfall.scene.rmb-vertical-not-modeled";

    /// <summary>The block (or location) places no model or flat: only ground, scenery or native-only objects.</summary>
    public const string NothingPlaced = "bmt.daggerfall.scene.rmb-nothing-placed";
}
