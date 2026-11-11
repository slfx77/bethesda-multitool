using System.Numerics;
using System.Text.Json.Nodes;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The working state of one material while <see cref="NifModelMaterialReader" /> applies its effective properties:
///     the exact source values and layers for <see cref="SceneMaterialSource" />, the render state, and the native facts
///     and assumptions its <c>bmt.nif.material</c> row records. Lives only while the material is built.
/// </summary>
internal sealed class NifModelMaterialBuild
{
    /// <summary>
    ///     The prefix of a rule <see cref="Confirm" /> records as an assumption under <see cref="EngineRulesAssumed" />
    ///     (cut-2 package K5).
    /// </summary>
    public const string CarriedOverPrefix =
        "Skyrim SE, carried over from TESV.exe (SkyrimSE.exe not read; the BS 100 layout is the BS 83 one): ";

    /// <summary>Starts a material for one effective property set.</summary>
    /// <param name="properties">The effective property set.</param>
    /// <param name="highestUvSet">The highest texture-coordinate set the placed geometry stores (0 for one or none).</param>
    public NifModelMaterialBuild(NifModelPropertySet properties, int highestUvSet)
    {
        Properties = properties;
        HighestUvSet = highestUvSet;
    }

    /// <summary>The effective property set.</summary>
    public NifModelPropertySet Properties { get; }

    /// <summary>The highest texture-coordinate set a layer may bind on the placed geometry.</summary>
    public int HighestUvSet { get; }

    /// <summary>The material label: the first named material, shade or texturing property.</summary>
    public string? Name { get; set; }

    /// <summary>The exact source RGBA factor.</summary>
    public Vector4 BaseColor { get; set; } = Vector4.One;

    /// <summary>The unlit declaration (BSShaderNoLightingProperty).</summary>
    public bool Unlit { get; set; }

    /// <summary>The ambient color (below BS 26).</summary>
    public Vector3? AmbientColor { get; set; }

    /// <summary>The specular color.</summary>
    public Vector3? SpecularColor { get; set; }

    /// <summary>The scalar specular factor, separate from the color (cut-2 package K4: the Skyrim Specular Strength).</summary>
    public float? SpecularFactor { get; set; }

    /// <summary>The glossiness.</summary>
    public float? Glossiness { get; set; }

    /// <summary>The emissive color, never multiplied.</summary>
    public Vector3? EmissiveColor { get; set; }

    /// <summary>The separate emissive multiplier (above BS 21).</summary>
    public float? EmissiveMultiplier { get; set; }

    /// <summary>The declared normal-map green convention.</summary>
    public SceneNormalGreenConvention? NormalGreen { get; set; }

    /// <summary>The ordered layers.</summary>
    public List<SceneTextureLayer> Layers { get; } = [];

    /// <summary>
    ///     Where each layer of <see cref="Layers" /> came from, one entry per layer in the same order (slice 14: the
    ///     texture-slot to layer-ordinal map property tracks need).
    /// </summary>
    public List<NifModelLayerOrigin> LayerOrigins { get; } = [];

    /// <summary>The blend state.</summary>
    public SceneBlendState? Blend { get; set; }

    /// <summary>The alpha test.</summary>
    public SceneAlphaTest? AlphaTest { get; set; }

    /// <summary>The draw order.</summary>
    public SceneDrawOrder? DrawOrder { get; set; }

    /// <summary>The depth state.</summary>
    public SceneDepthState? Depth { get; set; }

    /// <summary>The stencil state.</summary>
    public SceneStencilState? Stencil { get; set; }

    /// <summary>The explicitly culled faces (cut-2 package K4: the Skyrim Double_Sided flag declares none).</summary>
    public SceneCullMode? Cull { get; set; }

    /// <summary>The vertex-color use.</summary>
    public SceneVertexColorUse? VertexColorUse { get; set; }

    /// <summary>The view-angle opacity ramp.</summary>
    public SceneViewAngleOpacity? ViewAngleOpacity { get; set; }

    /// <summary>The blocks this material typed (properties, texture sets).</summary>
    public HashSet<int> TypedBlocks { get; } = [];

    /// <summary>The assumptions this material relies on, in the order they were made.</summary>
    public List<string> Assumptions { get; } = [];

    /// <summary>
    ///     The rules this material follows that were read from the engine and verified (cut-2 package K4b: the Skyrim
    ///     shaders), in the order they were applied; the material row records them as <c>reverseEngineered</c>.
    /// </summary>
    public List<string> ReverseEngineered { get; } = [];

    /// <summary>
    ///     True when the placed geometry links a skin instance (cut-2 package K4b: TESV.exe clears
    ///     Eye_Environment_Mapping on a geometry without one).
    /// </summary>
    public bool SkinnedGeometry { get; set; }

    /// <summary>
    ///     True when the placed geometry's data stores vertex colors (cut-2 package K4b: TESV.exe turns an effect
    ///     shader's Vertex_Colors on for them).
    /// </summary>
    public bool GeometryStoresColors { get; set; }

    /// <summary>
    ///     True when the engine rules this material follows were read from another executable than the one that loads
    ///     the file (cut-2 package K5: the TESV.exe rules applied to a Skyrim SE file, whose SkyrimSE.exe has not been
    ///     read). <see cref="Confirm" /> then records each rule as an assumption, prefixed with
    ///     <see cref="CarriedOverPrefix" />, instead of as reverse-engineered.
    /// </summary>
    public bool EngineRulesAssumed { get; set; }

    /// <summary>
    ///     The Fallout 4 material file (.bgsm or .bgem) the shader's Name named, when it resolved and parsed (cut-2 package
    ///     K6; cut-2 package K7 sets it for a Fallout 76 file too, with <see cref="MaterialFileAssumedPrefix" />); its alpha
    ///     block replaces the NiAlphaProperty's once the alpha property is applied.
    /// </summary>
    public NifFallout4MaterialFile? Fallout4MaterialFile { get; set; }

    /// <summary>
    ///     The assumption prefix of the shader mapping that set <see cref="Fallout4MaterialFile" /> (cut-2 package K7: the
    ///     Fallout 76 mapping's), or null for the Fallout 4 mapping's own.
    /// </summary>
    public string? MaterialFileAssumedPrefix { get; set; }

    /// <summary>
    ///     True when the effective shader is a Fallout 4 BSLightingShaderProperty (FO4-MATERIALS, review PB-3): its
    ///     alpha test compares GreaterEqual against the shaders' float threshold whether or not a material file applied.
    /// </summary>
    public bool Fallout4LightingShader { get; set; }

    /// <summary>
    ///     True when the placed geometry has a BSLeafAnimNode or BSTreeNode ancestor (cut-2 package K7: BMT's renderer
    ///     reads such a shape's vertex alpha as wind data, not opacity, when the shader stores no vertex-alpha flag).
    /// </summary>
    public bool TreeAnimationGeometry { get; set; }

    /// <summary>The per-property native facts.</summary>
    public JsonObject Facts { get; } = new();

    /// <summary>One entry per layer, in layer order.</summary>
    public JsonArray LayerFacts { get; } = new();

    /// <summary>Layers the source declares that this material could not bind (with the reason).</summary>
    public JsonArray OmittedLayers { get; } = new();

    /// <summary>True when any render-state member was declared.</summary>
    public bool HasRenderState => Blend is not null || AlphaTest is not null || DrawOrder is not null ||
                                  Depth is not null || Stencil is not null || Cull is not null ||
                                  VertexColorUse is not null || ViewAngleOpacity is not null;

    /// <summary>Records an assumption once.</summary>
    public void Assume(string assumption)
    {
        if (!Assumptions.Contains(assumption, StringComparer.Ordinal))
        {
            Assumptions.Add(assumption);
        }
    }

    /// <summary>
    ///     Records a reverse-engineered rule once; under <see cref="EngineRulesAssumed" /> it is recorded as an
    ///     assumption instead (see there).
    /// </summary>
    public void Confirm(string rule)
    {
        if (EngineRulesAssumed)
        {
            Assume(CarriedOverPrefix + rule);
            return;
        }

        if (!ReverseEngineered.Contains(rule, StringComparer.Ordinal))
        {
            ReverseEngineered.Add(rule);
        }
    }
}
