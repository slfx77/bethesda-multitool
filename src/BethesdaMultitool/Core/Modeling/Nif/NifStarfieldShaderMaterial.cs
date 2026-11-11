using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The material of a Starfield shape (cut-2 package K10): a neutral placeholder that stands in for the CE2 material
///     the shape's shader names, with the shader and its NiAlphaProperty kept native and the name recorded.
/// </summary>
/// <remarks>
///     <para>
///         A Starfield BSLightingShaderProperty or BSEffectShaderProperty stores only its NiObjectNET fields and, when
///         its Name holds no string, a Fallout 76-layout 'Shader Property Data' (nif.xml: '!$Name'; the decoder's K7
///         reading, measured again here: the 3,961 shaders whose Name is empty store it, and the 'index is set' reading
///         mis-tiles every one of them). Its Name is otherwise a <c>.mat</c> path (478,693 of the census's 484,824
///         shapes, the four BS 170 editor primitives counted), and Starfield ships no <c>.mat</c> file: the only
///         material data is the compiled CE2 database <c>materials\materialsbeta.cdb</c> (and one per creation), which
///         holds 465,403 of those shapes' materials (13,001 more only in a creation's database, 289 in none). A CE2
///         material is a stack of layers mixed by blenders, each layer with its own texture set and UV stream: layer i
///         is mixed by the blender in slot i - 1, the opaque merge draws at most five layers and the translucency merge
///         six (shaderspc_dx12_105.fxp, docs/formats/starfield-ce2-layered-shading-20261029.md); 115,509 of the 465,403
///         shapes use two or more layers
///         (<c>TestOutput/cut2-k10-starfield-nif-reader-20261013/receipts/k10-materials.json</c>). No Shared material
///         carrier holds a layer stack, and the renderer draws only its own layer-0 approximation
///         (StarfieldMaterialDatabase.ResolveLayerStack reads the stack, nothing draws it yet), so the model reader
///         does not compose these materials: every shape
///         binds this neutral placeholder (<see cref="PlaceholderRule" />), the shader and alpha blocks stay NativeOnly
///         (<see cref="ShaderReason" />, <see cref="AlphaReason" />), and the material's native row records the Name,
///         its form and the database it would resolve in. The other names (1,783 a Fallout 4 <c>.bgsm</c> or
///         <c>.bgem</c> path no Starfield archive holds, 387 a bare <c>Materials\</c> directory) take the same
///         placeholder.
///     </para>
///     <para>
///         Key: the Name text when it is non-empty (shapes naming the same material share one placeholder), else the
///         shader block. Name: that text, else <c>material{index}</c>.
///     </para>
/// </remarks>
internal static class NifStarfieldShaderMaterial
{
    /// <summary>Diagnostic code for a Starfield shader whose material is drawn as the placeholder.</summary>
    public const string PlaceholderDiagnostic = "bmt.nif.starfield-material";

    /// <summary>The compiled CE2 material database a <c>.mat</c> Name resolves in (not read by the model
    /// reader).</summary>
    public const string MaterialDatabasePath = @"materials\materialsbeta.cdb";

    /// <summary>Coverage reason for a Starfield shader property linked by typed geometry.</summary>
    public const string ShaderReason =
        "Starfield material: the shader names a CE2 layered material that only materials\\materialsbeta.cdb holds (or a " +
        "creation's database), which the model reader does not compose (no Shared carrier holds a layer stack); the " +
        "shape draws a neutral placeholder material and the Name is native state";

    /// <summary>Coverage reason for an NiAlphaProperty linked by typed Starfield geometry.</summary>
    public const string AlphaReason =
        "Starfield alpha: kept native while the shape's material is a placeholder (BMT's renderer takes a Starfield " +
        "shape's alpha from its CE2 material's AlphaSettings; Starfield.exe not read)";

    /// <summary>The placeholder rule recorded in the material's native row.</summary>
    public const string PlaceholderRule =
        "neutral placeholder: base color (1, 1, 1, 1), opaque, single-sided, lit, metallic-roughness with metallic 0 and " +
        "roughness 1 (the surface the lone .mesh reader binds), no texture, vertex colors unused";

    /// <summary>The prefix of every Starfield material assumption.</summary>
    public const string AssumedPrefix = "Starfield, Assumed (Starfield.exe not read): ";

    /// <summary>True for a file of a Starfield key.</summary>
    public static bool IsStarfield(NifModelReadState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return NifModelProbe.IsStarfieldKey(state.Info.BinaryVersion, state.Info.UserVersion, state.Info.BsVersion,
            state.Info.IsBigEndian);
    }

    /// <summary>The placeholder key of an effective property set (see the type remarks).</summary>
    public static string Key(NifModelReadState state, NifModelPropertySet properties)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(properties);
        if (properties.Get(NifPropertySlot.Shade) is not { } shade)
        {
            return "starfield|shader=none";
        }

        return ShaderName(state.Blocks[shade.BlockIndex]) is { Length: > 0 } text
            ? "starfield|name=" + text
            : string.Create(CultureInfo.InvariantCulture, $"starfield|block={shade.BlockIndex}");
    }

    /// <summary>A shader block's Name text: null for no string, empty for an empty string.</summary>
    public static string? ShaderName(NifDecodedBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        return block.Root.TryGet("Name", out var value) && value is NifStringValue name ? name.Text : null;
    }

    /// <summary>What a Name holds: none, empty, a .mat path, a Fallout 4 material path, or other text.</summary>
    public static string NameForm(string? name)
    {
        if (name is null)
        {
            return "none";
        }

        if (name.Length == 0)
        {
            return "empty";
        }

        if (name.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
        {
            return "material path (.mat)";
        }

        return name.EndsWith(".bgsm", StringComparison.OrdinalIgnoreCase) ||
               name.EndsWith(".bgem", StringComparison.OrdinalIgnoreCase)
            ? "Fallout 4 material path (.bgsm or .bgem; no Starfield archive holds one)"
            : "other text";
    }

    /// <summary>
    ///     The blocks of one placement's property set that stay NativeOnly: its shader (<see cref="ShaderReason" />)
    ///     and its NiAlphaProperty (<see cref="AlphaReason" />).
    /// </summary>
    public static IReadOnlyList<(int Block, string Reason)> NativeBlocks(NifModelPropertySet properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        var native = new List<(int Block, string Reason)>(2);
        if (properties.Get(NifPropertySlot.Shade) is { } shade)
        {
            native.Add((shade.BlockIndex, ShaderReason));
        }

        if (properties.Get(NifPropertySlot.Alpha) is { } alpha)
        {
            native.Add((alpha.BlockIndex, AlphaReason));
        }

        return native;
    }

    /// <summary>Builds the placeholder for one key (see the type remarks).</summary>
    /// <param name="state">The read state.</param>
    /// <param name="properties">The effective property set of the first placement with this key.</param>
    /// <param name="key">The key.</param>
    /// <param name="index">The material index.</param>
    /// <returns>
    ///     The material, its native row payload (without placements), the block its row is located at, and the
    ///     diagnostic text.
    /// </returns>
    public static (SceneMaterial Material, JsonObject Payload, int LocationBlock, string Diagnostic) Build(
        NifModelReadState state, NifModelPropertySet properties, string key, int index)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(key);
        var shade = properties.Get(NifPropertySlot.Shade);
        var alpha = properties.Get(NifPropertySlot.Alpha);
        var name = shade is { } linked ? ShaderName(state.Blocks[linked.BlockIndex]) : null;
        var payload = new JsonObject
        {
            ["index"] = index,
            ["key"] = key,
            ["properties"] = new JsonArray(properties.Properties.Select(p => (JsonNode?)new JsonObject
            {
                ["slot"] = p.SlotName,
                ["block"] = p.BlockIndex,
                ["type"] = state.Blocks[p.BlockIndex].Type,
                ["owner"] = p.OwnerBlockIndex,
                ["typed"] = false
            }).ToArray())
        };
        string diagnostic;
        if (shade is { } shader)
        {
            var block = state.Blocks[shader.BlockIndex];
            var form = NameForm(name);
            var starfield = new JsonObject
            {
                ["shaderBlock"] = block.Index,
                ["shaderType"] = block.Type,
                ["name"] = name,
                ["nameForm"] = form,
                ["shaderPropertyData"] = block.Root.Contains("Shader Property Data"),
                ["materialDatabase"] = MaterialDatabasePath,
                ["composed"] = false,
                ["reason"] = ShaderReason
            };
            if (name is { Length: > 0 } && name.EndsWith(".mat", StringComparison.OrdinalIgnoreCase))
            {
                starfield["lookupKey"] = NifTexturePathUtility.Normalize(name);
            }

            payload["starfield"] = starfield;
            diagnostic = string.Create(CultureInfo.InvariantCulture,
                $"Block {block.Index} ({block.Type}) names '{name}' ({form}); shapes using it draw the neutral " +
                $"placeholder material {index}: the model reader does not compose Starfield's CE2 layered materials " +
                $"({MaterialDatabasePath}), so the Name stays native state.");
        }
        else
        {
            payload["starfield"] = null;
            diagnostic = string.Create(CultureInfo.InvariantCulture,
                $"Material {index} has no shader property; it is the neutral placeholder.");
        }

        if (alpha is { } alphaProperty)
        {
            var block = state.Blocks[alphaProperty.BlockIndex];
            payload["alpha"] = new JsonObject
            {
                ["block"] = block.Index,
                ["type"] = block.Type,
                ["typed"] = false,
                ["reason"] = AlphaReason
            };
        }

        payload["placeholder"] = PlaceholderRule;
        payload["assumptions"] = new JsonArray(
            (JsonNode?)(AssumedPrefix + "the shader's Name is the shape's material; with no CE2 material composed, the " +
                        "placeholder stands in for it"),
            (JsonNode?)(AssumedPrefix + "the NiAlphaProperty is not applied (BMT's renderer takes the alpha from the CE2 " +
                        "material)"));
        var materialName = name is { Length: > 0 } text
            ? text
            : string.Create(CultureInfo.InvariantCulture, $"material{index}");
        var source = new SceneMaterialSource(Vector4.One, false, SceneLightingModel.MetallicRoughness,
            metallicFactor: 0f, roughnessFactor: 1f);
        var location = shade?.BlockIndex ?? properties.Properties[0].BlockIndex;
        return (SceneMaterial.FromSource(materialName, source), payload, location, diagnostic);
    }
}
