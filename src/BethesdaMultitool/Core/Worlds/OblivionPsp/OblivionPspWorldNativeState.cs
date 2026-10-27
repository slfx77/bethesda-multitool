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
///         verifier left inferred or open. The texture binding (the render-state row's <c>binding</c> state and its
///         <c>textureChain</c> object, the materials row's binding columns) is the texture binding verifiers'
///         (TestOutput/psp-2006-11-21-textures-20261026 and TestOutput/psp-persistent-lists-20261026), read for every
///         corpus build (<see cref="OblivionPspTextureChain" />); the <c>binding</c> state stays <c>Assumed</c> where a used
///         world material binds in G, whose content BMT models as on a fresh entry (the approximated row
///         <c>textures/zonetxd-fresh-entry</c>; 2006-6-9 only).
///     </para>
///     <para>
///         Payload versions: the render-state row 3 (2: the <c>textureChain</c> object; 3: its <c>zoneTxd</c> object),
///         the lights row 1, the material rows 2 (the binding columns after index 16).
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

    /// <summary>The render-state row's payload version (3: the <c>zoneTxd</c> object in <c>textureChain</c>).</summary>
    public const int RenderStatePayloadVersion = 3;

    /// <summary>The lights row's payload version.</summary>
    public const int LightsPayloadVersion = 1;

    /// <summary>The material rows' payload version (2: the binding columns after index 16).</summary>
    public const int MaterialsPayloadVersion = 2;

    /// <summary>The rule a recognized pack's chain follows, as the <c>textureChain</c> object states it.</summary>
    public const string ReadRule =
        "RenderWare's default find with no current dictionary: every live dictionary newest first, ASCII a..z folded, " +
        "first match; within a dictionary the last stored raster first, in G (the oldest, which ZoneTXD fills) the " +
        "first stored";

    /// <summary>
    ///     The rule an unrecognized pack's chain follows (Assumed), as the <c>textureChain</c> object states it.
    /// </summary>
    public const string OwnEntryRule =
        "the zone's own dictionaries, then the loose NAME.txd, ASCII a..z folded, first match; within a dictionary the " +
        "last stored raster first, in the loose NAME.txd the first stored (as G holds it) (Assumed: this build's " +
        "persistent streams are not read)";

    /// <summary>The materials one material row holds.</summary>
    public const int MaterialPage = 256;

    private const string ReadFromCode = nameof(SceneValueProvenance.ReverseEngineered);

    /// <summary>ZoneTXD's rule, as the <c>zoneTxd</c> object states it (2006-6-9; re-13, re-14).</summary>
    private const string ZoneTxdRule =
        "ZoneTXD (2006-6-9 0x9B234) loads '<old>-<new>.txd' when a zone is current, the purge flag is clear and the " +
        "pack holds that file, else '<new>.txd', and moves its textures to G's head, the file's first stored raster " +
        "first (0xC9A80); G keeps what it held until the PostPurge after the zone's load prunes the unreferenced ones " +
        "(command 7, 0x9B7C8)";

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
        "sampledLevels", "texelAlpha", "drawnUnlit", "drawnLit", "materialAlphaApplies", "prelitBelowOpaque", "alphaMode",
        "bindingRole", "bindingEntry", "bindingRaster", "shadowed", "outcome"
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
        rows.AddRange(Materials(geometry, rules));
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
        var chain = geometry.Chain;
        if (bound > 0 && !chain.IsComplete)
        {
            Add(approximated, "textures/dictionary-binding", bound, chain.IsRead
                ? "Textures bind through the zone's chain as the game's find walks it (read for " + chain.Summary.Build +
                  "), but part of the chain does not read (" + chain.Reason + "): the game may bind another raster " +
                  "where BMT binds one past that part (inferred)."
                : "Textures bind by name (ASCII a..z folded, as 0x218DE0 compares) in the zone's own dictionaries, then " +
                  "the loose NAME.txd (its first stored raster first, as G holds it), the last stored raster first in " +
                  "every other dictionary. The game's find (0x218E6C, newest first, after 0x0B5BA8 clears the current " +
                  "dictionary) walks the zone's own dictionary first, then this build's persistent streams, whose list " +
                  "is not read: a name the zone's own dictionaries miss may bind there in the game (Assumed: none " +
                  "does).");
        }

        // Counted as the dictionary-binding row counts: the used materials that bind a raster, here those found in G.
        var boundInG = used.Count(rule => rule.Texture is not null && geometry.Materials[rule.Index] is
        {
            Outcome: OblivionPspTextureOutcome.Bound, Binding.Role: OblivionPspDictionaryRole.Loose
        });
        if (boundInG > 0)
        {
            Add(approximated, "textures/zonetxd-fresh-entry", boundInG, ZoneTxdText(chain, geometry.Zone));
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

        return Row(RenderStateKind, RenderStatePayloadVersion, new JsonObject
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
            ["binding"] = State(BindingText(chain, boundInG > 0),
                chain.IsComplete && boundInG == 0 ? ReadFromCode : Assumed),
            ["textureChain"] = TextureChain(chain, geometry.Zone),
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

        return Row(LightsKind, LightsPayloadVersion, new JsonObject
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

    private static IEnumerable<SceneNativeState> Materials(OblivionPspWorldGeometry geometry,
        IReadOnlyList<OblivionPspWorldMaterialRule> rules)
    {
        for (var first = 0; first < rules.Count || first == 0; first += MaterialPage)
        {
            var rows = new JsonArray();
            var last = Math.Min(rules.Count, first + MaterialPage);
            for (var index = first; index < last; index++)
            {
                rows.Add((JsonNode)MaterialRow(rules[index], geometry.Materials[rules[index].Index]));
            }

            yield return Row(MaterialsKind, MaterialsPayloadVersion, new JsonObject
            {
                ["first"] = first,
                ["count"] = last - first,
                ["total"] = rules.Count,
                ["columns"] = Columns(MaterialColumns),
                ["note"] = "materialWord is the material's texture word, which never reaches the GE; rasterWord is the " +
                           "word (+0x68) of the raster the zone's chain binds, which the GE samples by; bindingRole, " +
                           "bindingEntry and bindingRaster name that raster's dictionary and ordinal, shadowed the later " +
                           "matches of the walk it shadows, outcome how the name resolved (Bound, Unbound, Unresolved or " +
                           "Undecodable; the render-state row's textureChain says what was searched); color is the " +
                           "material RGBA",
                ["materials"] = rows
            });
        }
    }

    /// <summary>
    ///     The <c>binding</c> state's text: the chain's rule, what it searches, why it is incomplete, and why it is Assumed
    ///     where a used world material binds in G.
    /// </summary>
    private static string BindingText(OblivionPspTextureChain chain, bool boundInG)
    {
        if (!chain.IsRead)
        {
            return "textures by name, ASCII a..z folded (0x218DE0, read), in the zone's own dictionaries, then the loose " +
                   "NAME.txd, the last stored raster first (in the loose NAME.txd the first stored, as G holds it; the " +
                   "game's find 0x218E6C walks every live dictionary newest first, this build's persistent streams " +
                   "included, whose list is not read)";
        }

        var streams = chain.PersistentStreams;
        var persistent = streams.Count switch
        {
            0 => "no persistent stream",
            1 => "the persistent stream " + streams[0],
            _ => "the persistent streams " + string.Join(", ", streams)
        };
        var inG = chain.Loose is { } loose
            ? ", then G, the game's ZoneTXD dictionary, as on a fresh entry (the ZoneTXD file " + loose.EntryName +
              " alone)"
            : string.Empty;
        var text = "RenderWare's default find with no current dictionary, read for " + chain.Summary.Build +
                   " (textureChain.source): every live dictionary newest first, the zone's own, then " + persistent +
                   inG + "; ASCII a..z folded, first match, the last stored raster first" +
                   (inG.Length > 0 ? " (in G the first stored)" : string.Empty) +
                   "; every other zone is released and purged before this zone's stream loads";
        if (boundInG)
        {
            text += "; Assumed where a name binds in G: on a zone-to-zone change G also holds the '<old>-NAME.txd' file " +
                    "ZoneTXD loads and the ZoneTXD textures the previous zone left, and which class streams are still " +
                    "live then is not read (textures/zonetxd-fresh-entry)";
        }

        return chain.IsComplete ? text : text + "; incomplete: " + chain.Reason;
    }

    /// <summary>
    ///     The render-state row's <c>textureChain</c> object: the rule, its source, what was searched and not, and the
    ///     <c>zoneTxd</c> object where G holds a ZoneTXD file or the pack holds a transition into the zone.
    /// </summary>
    private static JsonObject TextureChain(OblivionPspTextureChain chain, OblivionPspWorldZone zone)
    {
        var searched = new JsonArray();
        foreach (var live in chain.NewestFirst)
        {
            var item = new JsonObject { ["entry"] = live.EntryName, ["role"] = live.Role.ToString() };
            if (live.Role == OblivionPspDictionaryRole.Persistent)
            {
                item["stream"] = live.StreamOrdinal;
            }

            item["dictionary"] = live.DictionaryOrdinal;
            item["rasters"] = live.RasterCount;
            if (live.Problem is { } problem)
            {
                item["problem"] = problem;
            }

            searched.Add((JsonNode)item);
        }

        var row = new JsonObject { ["read"] = chain.IsRead };
        if (chain.Persistent.List is { } list)
        {
            row["build"] = list.Build;
            row["packDirectorySha256"] = list.DirectorySha256;
            row["rule"] = ReadRule;
            row["source"] = list.Source;
            row["notSearched"] = "every other zone (released and purged before this zone's stream loads); class and UI " +
                                 "streams that may be live (which are live is not read); " + NotSearchedInG(chain, zone);
        }
        else
        {
            row["packDirectorySha256"] = chain.Persistent.PackDirectorySha256;
            row["reason"] = chain.Persistent.NotReadReason;
            row["rule"] = OwnEntryRule;
            row["notSearched"] = "this build's persistent streams (their list is not read), every other zone, class and " +
                                 "UI streams";
        }

        if (chain.Loose is not null || zone.ZoneTxdTransitions.Count > 0)
        {
            row["zoneTxd"] = ZoneTxd(chain, zone);
        }

        row["searched"] = searched;
        row["complete"] = chain.IsComplete;
        row["problems"] = new JsonArray(chain.UnreadParts.Select(static part => (JsonNode?)part).ToArray());
        return row;
    }

    /// <summary>What a read chain does not search in G, the game's ZoneTXD dictionary (see <see cref="ZoneTxd" />).</summary>
    private static string NotSearchedInG(OblivionPspTextureChain chain, OblivionPspWorldZone zone)
    {
        if (chain.Loose is not null)
        {
            return "in G (the game's ZoneTXD dictionary, searched as on a fresh entry), what a zone-to-zone change adds: " +
                   "the '<old>-NAME.txd' file ZoneTXD loads when the pack holds it and the ZoneTXD textures the previous " +
                   "zone left (see zoneTxd)";
        }

        return zone.ZoneTxdTransitions.Count > 0
            ? "in G (the game's ZoneTXD dictionary, empty on a fresh entry: the pack holds no NAME.txd for this zone), " +
              "what a zone-to-zone change adds (see zoneTxd)"
            : "G, the game's ZoneTXD dictionary, which holds nothing here (the pack holds no ZoneTXD file for this zone)";
    }

    /// <summary>
    ///     The <c>zoneTxd</c> object: G's model (a fresh entry), the ZoneTXD file BMT searches as G and its order,
    ///     ZoneTXD's rule, and the transition dictionaries the pack holds for the zone, which BMT does not search.
    /// </summary>
    private static JsonObject ZoneTxd(OblivionPspTextureChain chain, OblivionPspWorldZone zone)
    {
        var transitions = new JsonArray();
        foreach (var transition in zone.ZoneTxdTransitions)
        {
            transitions.Add((JsonNode)new JsonObject { ["from"] = transition.From, ["entry"] = transition.EntryName });
        }

        return new JsonObject
        {
            ["model"] = "fresh entry",
            ["file"] = chain.Loose?.EntryName,
            ["order"] = "first stored first",
            ["rule"] = ZoneTxdRule,
            ["transitions"] = transitions
        };
    }

    /// <summary>
    ///     The <c>textures/zonetxd-fresh-entry</c> row's reason: what the fresh-entry model of G leaves out, and the
    ///     measured exposure to a still-live class stream.
    /// </summary>
    private static string ZoneTxdText(OblivionPspTextureChain chain, OblivionPspWorldZone zone)
    {
        var file = chain.Loose?.EntryName ?? "NAME.txd";
        var transitions = zone.ZoneTxdTransitions.Count == 0
            ? "none in this pack"
            : "this pack holds " + string.Join(", ", zone.ZoneTxdTransitions.Select(static item => item.EntryName));
        return "These used world materials bind in G, the game's ZoneTXD dictionary, which BMT searches as on a fresh " +
               "entry (no zone current, or the purge flag set): the ZoneTXD file " + file + " alone, its first stored " +
               "raster first. On a zone-to-zone change (2006-6-9's retail triggers carry purge flag 0) the game first " +
               "loads '<old>-" + file + "' when the pack holds it (" + transitions + ") in front of the ZoneTXD textures " +
               "the previous zone left in G, which only the PostPurge after this zone's load prunes, so it may bind " +
               "another copy there (whether the copies decode alike is measured per build: " +
               "docs/formats/oblivion-psp-texture-binding-20261026.md); a class stream still live from the zone it is " +
               "entered from, or a UI stream, holding the name would come first (which are live is not read; measured " +
               "in 2006-6-9: a CEnemyBehaviour.PrisonGuard still live after 1_1_Prison would recolor 8 of 1_2_Crypt's " +
               "10 warrior references, whose CLUTs differ).";
    }

    private static JsonArray MaterialRow(OblivionPspWorldMaterialRule rule, OblivionPspMaterialTexture resolution)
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
            rule.AlphaMode.ToString(),
            resolution.Binding?.Role.ToString(),
            resolution.Binding?.EntryName,
            resolution.Binding?.RasterOrdinal,
            resolution.Binding?.Shadowed,
            resolution.Outcome?.ToString());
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

    private static SceneNativeState Row(string kind, int version, JsonObject payload)
    {
        return new SceneNativeState(new SceneElementRef(SceneElementKind.Document), kind, version,
            payload.ToJsonString());
    }
}
