using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     The native rows of an Oblivion PSP zone world's model: the GE draw state the game sets for its world sectors with
///     each value's provenance and the fidelity of what the document carries (<see cref="RenderStateKind" />), the zone's
///     lights and each sector's lighting (<see cref="LightsKind" />), and every material's rule, paged
///     (<see cref="MaterialsKind" />).
/// </summary>
/// <remarks>
///     <para>
///         The render-state row's <c>approximated</c> and <c>uncarried</c> lists are the model's fidelity rows (field, value,
///         reason): what the document (and so its GLB and the default renderer) carries only approximately, and what it does
///         not carry at all. A render state is not declared on the materials: Shared lowers no blend and alpha test that are
///         on together (the GE's SRCALPHA / INVSRCALPHA blend with ATST GREATER 0), so the portable alpha mode of
///         <see cref="OblivionPspWorldAlpha" /> stands in, and these rows say what that changes.
///     </para>
///     <para>
///         Sources: the materials verifier's REPORT.md (sections 3 and 4) over the investigator's report; the addresses are
///         the 2007-1-31 EBOOT's. Provenance <c>ReverseEngineered</c> is a value read from the code, <c>Assumed</c> one the
///         verifier left inferred or open.
///     </para>
/// </remarks>
internal static class OblivionPspWorldNativeState
{
    /// <summary>The render-state row: GE state words, provenance and the fidelity lists.</summary>
    public const string RenderStateKind = "bmt.oblivionpsp.world.render-state";

    /// <summary>The lights row: every light entity and every sector's lighting.</summary>
    public const string LightsKind = "bmt.oblivionpsp.world.lights";

    /// <summary>The material rows, <see cref="MaterialPage" /> materials each.</summary>
    public const string MaterialsKind = "bmt.oblivionpsp.world.materials";

    /// <summary>The payload version of every row.</summary>
    public const int PayloadVersion = 1;

    /// <summary>The materials one material row holds.</summary>
    public const int MaterialPage = 256;

    private const string ReadFromCode = nameof(SceneValueProvenance.ReverseEngineered);

    private const string Assumed = nameof(SceneValueProvenance.Assumed);

    private static readonly string[] LightColumns =
    [
        "entity", "class", "layout", "typeCommand", "type", "created", "coneDegrees", "radius", "flagsCommand", "flags",
        "world", "color", "position", "at", "name", "switch"
    ];

    private static readonly string[] SectorColumns = ["sector", "lit", "hardwareLights"];

    private static readonly string[] MaterialColumns =
    [
        "index", "name", "color", "used", "textured", "materialWord", "rasterWord", "tflt", "twrap", "geLevels",
        "sampledLevels", "texelAlpha", "drawnUnlit", "drawnLit", "materialAlphaApplies", "prelitBelowOpaque", "alphaMode"
    ];

    /// <summary>The rows, in order: render state, lights, then the material pages.</summary>
    /// <param name="geometry">The zone's loaded geometry.</param>
    /// <param name="rules">Its material rules.</param>
    /// <returns>The rows.</returns>
    public static List<SceneNativeState> Rows(OblivionPspWorldGeometry geometry,
        IReadOnlyList<OblivionPspWorldMaterialRule> rules)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(rules);
        var rows = new List<SceneNativeState> { RenderState(geometry, rules), Lights(geometry) };
        rows.AddRange(Materials(rules));
        return rows;
    }

    private static SceneNativeState RenderState(OblivionPspWorldGeometry geometry,
        IReadOnlyList<OblivionPspWorldMaterialRule> rules)
    {
        var flags = geometry.World.Flags;
        var used = rules.Where(static rule => rule.Used).ToArray();
        var blend = used.Count(static rule => rule.AlphaMode == SceneAlphaMode.Blend);
        var mask = used.Count(static rule => rule.AlphaMode == SceneAlphaMode.Mask);
        var levels = used.Count(static rule => rule.Texture is { SampledLevels.Count: > 1 });
        var lit = geometry.SectorLighting.Count(static sector => sector.IsLit);
        var shaded = geometry.SectorLighting.Any(static sector => sector.IsLit && sector.HardwareLights.Count > 0);
        var bound = used.Count(static rule => rule.Texture is not null);
        var original = geometry.Lights.Layout == OblivionPspLightLayout.Original;
        var approximated = new JsonArray();
        var uncarried = new JsonArray();
        Add(approximated, "vertex-color/modulate-domain", null,
            "The GE modulates the vertex color and the texel in its 8-bit gamma domain; the document stores the baked " +
            "vertex color sRGB-decoded and the viewer multiplies linear values, equal only where a factor is 0 or 1.");
        if (bound > 0)
        {
            Add(approximated, "textures/dictionary-binding", bound,
                "Textures bind by name (ASCII a..z folded, as 0x218DE0 compares) in the zone's own dictionaries; the game " +
                "binds the newest live dictionary " +
                "holding the name (0x218E6C, newest first, after 0x0B5BA8 clears the current dictionary). The two agree " +
                "only if this zone's dictionary is the newest when its world is read (inferred; section 4 item 5).");
        }

        if (mask > 0)
        {
            Add(approximated, "material/alpha-mask", mask,
                "The GE keeps every fragment above alpha 0 and blends it (ATST GREATER 0 with blending on); a Mask " +
                "material's texels are only 0 or 255, so only the filtered fringe differs: the 0.5 cutoff makes it hard " +
                "where the game blends it (inferred).");
        }

        if (blend > 0)
        {
            Add(approximated, "material/alpha-blend", blend,
                "The GE draws blended fragments in sector then mesh order, unsorted, with depth writes on and alpha 0 " +
                "discarded; the viewer orders and depth-tests transparent surfaces its own way.");
        }

        if (lit > 0)
        {
            Add(approximated, "vertex-color/lit-sum", lit,
                "Lit sectors bake prelit + EMC + the diffuse terms, clamped to 1: EMC and DMC are truncated bytes as " +
                "read (an ambient-only bake is exact bytes); the sum, the clamp and the GE's rounding are inferred.");
        }

        if (shaded)
        {
            Add(approximated, "vertex-color/hardware-lights", null,
                "Directional and point terms: the light vector (the frame's at row negated, normalized), the " +
                "attenuation 1 / (1 + 5 d^2 / r^2) and N . L are inferred GE arithmetic and are not quantized.");
        }

        if (geometry.Lights.Locals.Count > 0)
        {
            Add(approximated, "lights/sector-ties", geometry.Lights.Locals.Count,
                "A local light lights a sector when its sphere meets the sector's box (RenderWare's documented tie " +
                "rule; 0x213FF4 not traced).");
        }

        if (geometry.Lights.WorldLights.Count > 0)
        {
            Add(approximated, "lights/zone-and-frame", geometry.Lights.WorldLights.Count,
                "The lights are the zone entry's own light entities, placed by their CSystemCommands matrix (the zone " +
                "[entity+8] names at load and the frame's link were not traced).");
        }

        if (levels > 0)
        {
            Add(approximated, "sampler/mip-selection", levels,
                "The sampled GE levels are carried as authored mips; the GE's level selection (TBIAS) is not read, and " +
                "the viewer selects levels its own way.");
        }

        Add(uncarried, "render-state/blend-and-alpha-test", null,
            "ALPHA 0xDF000032 (source alpha, one minus source alpha, add) and ATST 0xDBFF0006 (GREATER 0) are on " +
            "together; Shared lowers no such pair, so no render state is declared and the portable alpha mode stands in.");
        Add(uncarried, "render-state/depth", null,
            "Depth test on (the boot state, inherited) and depth write on (0x62548) are not declared.");
        Add(uncarried, "render-state/cull", null,
            "Back faces culled with counter-clockwise fronts as stored is design intent (Assumed): CULLNONE left by " +
            "0x7805C (particles 0x77AFC, after the world in every zone pass) and 0x900B4 (post effect 0x8FFB8) may " +
            "reach the world draw (not traced). The document draws single-sided.");
        Add(uncarried, "render-state/draw-order", null,
            "Sector order, then mesh order, unsorted (sector order, 0x1E7490, not traced).");
        Add(uncarried, "fog", null,
            "The world pass draws with fog on (CZone+352 type, +408 color); not mapped, not drawn.");
        var unshaded = geometry.Lights.Locals.Count(static light => light.RenderWareType != OblivionPspLight.Point);
        if (unshaded > 0)
        {
            Add(uncarried, "lights/spot", unshaded,
                "Spot, soft-spot and other local lights light their sectors but add no term (their GE setup was not " +
                "read; retail has none).");
        }

        return Row(RenderStateKind, new JsonObject
        {
            ["worldFlags"] = Hex(flags),
            ["vertexStreams"] = new JsonObject
            {
                ["color"] = (flags & RwWorldFlags.Prelit) != 0,
                ["normals"] = (flags & RwWorldFlags.Normals) != 0,
                ["textureCoordinates"] = (flags & OblivionPspWorldMaterialRules.TexturedFlags) != 0,
                ["note"] = "the flags word's color, normal and UV nibbles are cleared when the world lacks 0x08, 0x10 " +
                           "and 0x84 (0x1F3B24)"
            },
            ["header"] = State("AMC 0x55000000, ALC 0x5CFFFFFF, SMC 0x57000000, CMAT " +
                               Hex(0x53000000u | ((flags >> 3) & 1)) +
                               " (0x1EB004..0x1EB038; register meanings are public GE semantics)", ReadFromCode),
            ["textureFunction"] = State("TFUNC 0xC9000100: modulate RGBA, no color doubling (FRAGMENT_2X never on at " +
                                        "world draw time); base color (1, 1, 1, 1), the material color baked into the " +
                                        "vertex color", ReadFromCode),
            ["blend"] = State("ALPHA 0xDF000032: source alpha, one minus source alpha, add while the cached op " +
                              "(S+0x14C) is 0; effect blend mode 2 (0x166ED8) can leave REVERSE_SUBTRACT", Assumed),
            ["alphaTest"] = State("ATST 0xDBFF0006: GREATER 0, read for the 2006-6-9 through 2007-2-1 executables; " +
                                  "for 2007-4-27 the loading screen 0x1B4F70 leaves ALWAYS (0x1B5240); the build is " +
                                  "told by the pack's light layout (Assumed), and a pack without a light tells none",
                original ? ReadFromCode : Assumed),
            ["binding"] = State("textures by name, ASCII a..z folded (0x218DE0, read), in the zone's own dictionaries " +
                                "(the game binds the newest live dictionary holding the name, 0x218E6C)", Assumed),
            ["depth"] = State("test on (inherited; 0x8FC70 and 0x8FFB8 turn it off, 0x90254 back on only when " +
                              "[obj+0x70] != 0), write on (0x62548)", Assumed),
            ["cull"] = State("back, counter-clockwise fronts as stored (design intent: 24,127 reversed-winding twins " +
                             "in 2007-1-31; stored normals agree with the counter-clockwise front on 445,238 " +
                             "triangles, 10,812 not)", Assumed),
            ["drawOrder"] = State("sector order, then mesh order, unsorted", Assumed),
            ["counts"] = new JsonObject
            {
                ["usedMaterials"] = used.Length,
                ["blend"] = blend,
                ["mask"] = mask,
                ["opaque"] = used.Length - blend - mask,
                ["sampledLevelMaterials"] = levels,
                ["sectors"] = geometry.SectorLighting.Count,
                ["litSectors"] = lit
            },
            ["approximated"] = approximated,
            ["uncarried"] = uncarried
        });
    }

    private static SceneNativeState Lights(OblivionPspWorldGeometry geometry)
    {
        var lights = geometry.Lights;
        var rows = new JsonArray();
        foreach (var light in lights.Lights)
        {
            rows.Add((JsonNode)new JsonArray(
                light.EntityOrdinal,
                light.ClassName,
                light.Layout.ToString(),
                light.TypeCommand is { } type ? Hex(type) : null,
                light.RenderWareType,
                light.IsCreated,
                Finite(light.ConeDegrees),
                Finite(light.Radius),
                light.FlagsCommand is { } command ? Hex(command) : null,
                light.Flags,
                light.IsWorldLight,
                new JsonArray(light.Red, light.Green, light.Blue, light.Alpha),
                Vector(light.Position),
                Vector(light.At),
                light.Name,
                light.Switch is { } toggle ? Hex(toggle) : null));
        }

        var sectors = new JsonArray();
        if (lights.WorldLights.Count > 0)
        {
            for (var index = 0; index < geometry.SectorLighting.Count; index++)
            {
                var sector = geometry.SectorLighting[index];
                sectors.Add((JsonNode)new JsonArray(index, sector.IsLit,
                    new JsonArray(sector.HardwareLights.Select(static light => (JsonNode?)light.EntityOrdinal).ToArray())));
            }
        }

        return Row(LightsKind, new JsonObject
        {
            ["layout"] = lights.Layout?.ToString(),
            ["rule"] = "a world without flag 0x20 draws every sector unlit (0x1F3848..0x1F385C); else a sector is lit " +
                       "iff a world light is gathered and an ambient is accumulated or a hardware light is on; ambient = " +
                       "min(1, the world ambient lights' RGB / 255); hardware lights: the directional world lights, then " +
                       "the point, spot and soft-spot world lights whose sphere meets the sector box (Assumed), at most " +
                       "4; world light = created with flags & 2 (the world flag, bit 1; flags enum 0 or 2); layout = the " +
                       "pack's, decided once by its command sets (Assumed)",
            ["worldLightFlag"] = (geometry.World.Flags & RwWorldFlags.Light) != 0,
            ["columns"] = Columns(LightColumns),
            ["lights"] = rows,
            ["worldLights"] = lights.WorldLights.Count,
            ["hasAmbient"] = lights.HasAmbient,
            ["ambient"] = new JsonArray(Byte(lights.Ambient.X), Byte(lights.Ambient.Y), Byte(lights.Ambient.Z)),
            ["sectors"] = geometry.SectorLighting.Count,
            ["litSectors"] = geometry.SectorLighting.Count(static sector => sector.IsLit),
            ["sectorColumns"] = Columns(SectorColumns),
            ["sectorRows"] = sectors,
            ["problems"] = new JsonArray(lights.Problems.Select(static problem => (JsonNode?)problem).ToArray())
        });
    }

    private static IEnumerable<SceneNativeState> Materials(IReadOnlyList<OblivionPspWorldMaterialRule> rules)
    {
        for (var first = 0; first < rules.Count || first == 0; first += MaterialPage)
        {
            var rows = new JsonArray();
            var last = Math.Min(rules.Count, first + MaterialPage);
            for (var index = first; index < last; index++)
            {
                rows.Add((JsonNode)MaterialRow(rules[index]));
            }

            yield return Row(MaterialsKind, new JsonObject
            {
                ["first"] = first,
                ["count"] = last - first,
                ["total"] = rules.Count,
                ["columns"] = Columns(MaterialColumns),
                ["note"] = "materialWord is the material's texture word, which never reaches the GE; rasterWord is the " +
                           "word (+0x68) of the raster BMT binds (the zone's own dictionaries, Assumed), which the GE " +
                           "samples by; color is the material RGBA",
                ["materials"] = rows
            });
        }
    }

    private static JsonArray MaterialRow(OblivionPspWorldMaterialRule rule)
    {
        var material = rule.Material;
        var texture = rule.Texture;
        return new JsonArray(
            rule.Index,
            material.Texture?.Name,
            new JsonArray(material.Red, material.Green, material.Blue, material.Alpha),
            rule.Used,
            texture is not null,
            material.Texture is { } reference ? Hex(reference.FilterAddressing) : null,
            texture is not null ? Hex(texture.FilterAddressing) : null,
            texture is not null && OblivionPspWorldSampler.TextureFilterWord(texture.FilterAddressing) is { } tflt
                ? Hex(tflt)
                : null,
            texture is not null ? Hex(OblivionPspWorldSampler.TextureWrapWord(texture.FilterAddressing)) : null,
            texture?.GeLevels,
            texture?.SampledLevels.Count,
            texture?.Alpha.ToString(),
            rule.DrawnUnlit,
            rule.DrawnLit,
            rule.MaterialAlphaApplies,
            rule.PrelitBelowOpaque,
            rule.AlphaMode.ToString());
    }

    private static void Add(JsonArray list, string field, int? value, string reason)
    {
        list.Add((JsonNode)new JsonObject { ["field"] = field, ["value"] = value, ["reason"] = reason });
    }

    private static JsonObject State(string text, string provenance)
    {
        return new JsonObject { ["text"] = text, ["provenance"] = provenance };
    }

    private static JsonArray Columns(string[] names)
    {
        return new JsonArray(names.Select(static name => (JsonNode?)name).ToArray());
    }

    private static JsonArray? Vector(Vector3 value)
    {
        return float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z)
            ? new JsonArray(value.X, value.Y, value.Z)
            : null;
    }

    private static float? Finite(float value)
    {
        return float.IsFinite(value) ? value : null;
    }

    private static int Byte(float value)
    {
        return (int)MathF.Truncate(255f * value);
    }

    private static string Hex(uint value)
    {
        return string.Create(CultureInfo.InvariantCulture, $"0x{value:X8}");
    }

    private static SceneNativeState Row(string kind, JsonObject payload)
    {
        return new SceneNativeState(new SceneElementRef(SceneElementKind.Document), kind, PayloadVersion,
            payload.ToJsonString());
    }
}
