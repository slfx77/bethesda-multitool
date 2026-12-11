using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     The native rows of a zone's placed objects: the rules with their provenance, the counts and the fidelity lists
///     (<see cref="ObjectsKind" />), every placement (<see cref="PlacementsKind" />) and every atomic
///     (<see cref="AtomicsKind" />), paged.
/// </summary>
/// <remarks>
///     Sources: the placed-objects verifier's VERDICT.txt (sections 3 and 5) over the investigator's REPORT.txt; addresses
///     are the 2007-1-31 EBOOT's. Provenance <c>ReverseEngineered</c> is a value read (or emulated) from the code,
///     <c>Assumed</c> one the verifier left inferred or open. The textures bind through the zone's chain
///     (<see cref="OblivionPspTextureChain" />, read for every corpus build; G, which only 2006-6-9 fills, as on a fresh
///     entry); the atomic rows' payload version is 3, including each material slot's resolved MatFX motion.
///     The other rows use version 1. The blend
///     rows and counts follow the pack's blend table rule (<see cref="OblivionPspBlendTableRules" />, psp-zone-export:
///     re-blend/REPORT.txt and its binding verifier verify/VERDICT.txt).
/// </remarks>
internal static class OblivionPspPlacedObjectNativeState
{
    /// <summary>The summary row: rules, counts, the model holders not drawn here, the fidelity lists.</summary>
    public const string ObjectsKind = "bmt.oblivionpsp.objects";

    /// <summary>The placement rows, <see cref="Page" /> each.</summary>
    public const string PlacementsKind = "bmt.oblivionpsp.objects.placements";

    /// <summary>The atomic rows, <see cref="Page" /> each.</summary>
    public const string AtomicsKind = "bmt.oblivionpsp.objects.atomics";

    /// <summary>Decoded UV-animation clips scoped to their placed RWS resource.</summary>
    public const string UvAnimationsKind = "bmt.oblivionpsp.objects.uv-animations";

    /// <summary>The payload version of the summary and placement rows.</summary>
    public const int PayloadVersion = 1;

    /// <summary>The atomic rows' payload version, including scoped motion binding per material slot.</summary>
    public const int AtomicsPayloadVersion = 3;

    /// <summary>The rows one paged row holds.</summary>
    public const int Page = 256;

    private const string ReadFromCode = nameof(SceneValueProvenance.ReverseEngineered);

    private const string Assumed = nameof(SceneValueProvenance.Assumed);

    private static readonly string[] PlacementColumns =
    [
        "entity", "class", "name", "model", "resource", "path", "hidden", "hiddenReason", "placement", "determinant",
        "largestRowLength", "atomics", "emitters", "node", "groups", "piDictionaries", "piTextures", "problem"
    ];

    private static readonly string[] AtomicColumns =
    [
        "entity", "atomic", "frame", "geometry", "atomicFlags", "geometryFlags", "a", "b", "emitterIndex", "matFx",
        "skinned", "geometryDefer", "drawKind", "deferralReason", "blendTable", "cull", "lit", "ambient",
        "hardwareLights", "sphere", "node", "mesh", "materials"
    ];

    private static readonly string[] MaterialColumns =
    [
        "slot", "texture", "rasterWord", "problem", "color", "matFxEffect", "uvAnimations", "uvAnimationIndex",
        "dualTexture", "bindingRole", "bindingEntry", "bindingRaster", "outcome", "uvMotion"
    ];

    private static readonly string[] UvAnimationColumns =
    [
        "resource", "path", "dictionaryOffset", "animation", "durationSeconds", "trackKeyCounts", "halfTimeParameters"
    ];

    /// <summary>The rows in order: the summary, the placement pages, the atomic pages (none without objects).</summary>
    /// <param name="geometry">The zone's loaded geometry.</param>
    /// <param name="output">Where the placed objects landed in the document.</param>
    /// <returns>The rows.</returns>
    public static List<SceneNativeState> Rows(OblivionPspWorldGeometry geometry, OblivionPspPlacedObjectOutput output)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(output);
        var objects = geometry.Objects;
        if (objects.Placements.Count == 0 && objects.SkyDomes.Count == 0 && objects.Holders.Count == 0)
        {
            return [];
        }

        var placements = new List<JsonNode>(objects.Placements.Count);
        var atomics = new List<JsonNode>();
        for (var index = 0; index < objects.Placements.Count; index++)
        {
            var placement = objects.Placements[index];
            placements.Add(PlacementRow(placement, output.PlacementNodes[index]));
            foreach (var atomic in placement.Atomics)
            {
                output.AtomicNodes.TryGetValue((index, atomic.Index), out var landed);
                atomics.Add(AtomicRow(placement, atomic, atomic.DrawClass.DrawsMesh ? landed : null));
            }
        }

        var rows = new List<SceneNativeState>
        {
            Summary(geometry, objects, output.AtomicNodes.Values.Count(static node => node.InPlaceBlend))
        };
        rows.AddRange(Pages(PlacementsKind, PayloadVersion, PlacementColumns, placements,
            "placement is E, the command-1 rows with the fourth column (0, 0, 0, 1), row-major; node is the placement's " +
            "node (its atomics are its children at Lc)"));
        rows.AddRange(Pages(AtomicsKind, AtomicsPayloadVersion, AtomicColumns, atomics,
            "atomicFlags are the atomic's stored flags (rpATOMICRENDER 0x04 draws it); a and b are the 0xA06 words " +
            "(null without the plugin); drawKind, deferralReason, blendTable and cull are OblivionPspAtomicDrawClass; " +
            "sphere is the world bounding sphere (center, radius); materials list each geometry slot: " +
            string.Join(", ", MaterialColumns)));
        rows.AddRange(Pages(UvAnimationsKind, PayloadVersion, UvAnimationColumns, UvAnimationRows(objects.Placements),
            "dictionaryOffset is relative to the RWS resource; halfTimeParameters lists angle (radians), scale U/V, " +
            "shear and translation U/V for each track at half of its authored duration."));
        return rows;
    }

    private static List<JsonNode> UvAnimationRows(IReadOnlyList<OblivionPspPlacement> placements)
    {
        var rows = new List<JsonNode>();
        var resources = new HashSet<OblivionPspResourceWrapper>();
        foreach (var placement in placements)
        {
            if (placement.Stream is not { UvDictionaries.Count: > 0 } stream ||
                !resources.Add(placement.Model.Resource))
            {
                continue;
            }

            var resource = placement.Model.Resource;
            foreach (var dictionary in stream.UvDictionaries)
            {
                foreach (var animation in dictionary.Animations)
                {
                    var keyCounts = new JsonArray();
                    var samples = new JsonArray();
                    for (var trackIndex = 0; trackIndex < animation.Tracks.Count; trackIndex++)
                    {
                        keyCounts.Add((JsonNode?)animation.Tracks[trackIndex].Count);
                        var sample = animation.Sample(trackIndex, animation.Duration / 2);
                        samples.Add((JsonNode)new JsonArray(Finite(sample.Angle), Finite(sample.Scale.X),
                            Finite(sample.Scale.Y), Finite(sample.Shear), Finite(sample.Offset.X),
                            Finite(sample.Offset.Y)));
                    }

                    rows.Add(new JsonArray(resource.Guid.ToString(), resource.AuthoringPath, dictionary.HeaderOffset,
                        animation.Name, animation.Duration, keyCounts, samples));
                }
            }
        }

        return rows;
    }

    /// <summary>
    ///     The summary row alone (<see cref="ObjectsKind" />: rules, counts, holders, sky domes and the fidelity lists, no
    ///     node index), for the world part of a zone's split scene (<see cref="OblivionPspZoneModelParts" />), whose
    ///     placements are documents of their own; null for a zone without placed objects, as <see cref="Rows" /> gives none.
    /// </summary>
    /// <param name="geometry">The zone's loaded geometry.</param>
    /// <param name="inPlaceBlendAtomics">
    ///     The placed atomics drawn in place through a material lowered to Blend or Additive (the
    ///     <c>depth/in-place-blend</c> count), over every placement.
    /// </param>
    /// <returns>The row, or null.</returns>
    public static SceneNativeState? SummaryRow(OblivionPspWorldGeometry geometry, int inPlaceBlendAtomics)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentOutOfRangeException.ThrowIfNegative(inPlaceBlendAtomics);
        var objects = geometry.Objects;
        return objects.Placements.Count == 0 && objects.SkyDomes.Count == 0 && objects.Holders.Count == 0
            ? null
            : Summary(geometry, objects, inPlaceBlendAtomics);
    }

    private static SceneNativeState Summary(OblivionPspWorldGeometry geometry, OblivionPspPlacedObjectSet objects,
        int inPlaceBlendAtomics)
    {
        var placements = objects.Placements;
        var rules = OblivionPspBlendTableRules.For(geometry.Chain.Persistent.List);
        var read = placements.Where(static placement => placement.Clump is not null).ToArray();
        var atomics = read.SelectMany(static placement => placement.Atomics).ToArray();
        var drawn = atomics.Where(static atomic => atomic.DrawClass.DrawsMesh).ToArray();
        var additive = drawn.Count(atomic => rules.IsAdditive(atomic.DrawClass));
        var subtractive = drawn.Count(atomic => rules.IsSubtractive(atomic.DrawClass));
        var deferred = drawn.Count(static atomic => atomic.DrawClass.IsDeferred);
        var opaqueDeferred = drawn.Count(static atomic =>
            atomic.DrawClass.BlendTable == OblivionPspAtomicDrawClass.OpaqueTable);
        var matFxMaterials = drawn.Where(static atomic => atomic.IsMatFx)
            .SelectMany(static atomic => atomic.Materials).Count(static material => material.Plugins.MatFx is not null);
        var uvAnimated = drawn.Where(static atomic => atomic.IsMatFx).SelectMany(static atomic => atomic.Materials)
            .Count(static material => material.Plugins.MatFx is not null && material.Plugins.HasUvAnimation);
        var uvSampled = drawn.Where(static atomic => atomic.IsMatFx).SelectMany(static atomic => atomic.Materials)
            .Count(static material => material.UvMotion is not null);
        var dual = drawn.Where(static atomic => atomic.IsMatFx).SelectMany(static atomic => atomic.Materials)
            .Count(static material => material.Plugins.MatFx?.Dual is not null);
        var dualReady = drawn.Where(static atomic => OblivionPspPlacedObjectModel.HasTextureCoordinates(atomic.Geometry.Geometry))
            .SelectMany(static atomic => atomic.Materials)
            .Count(static material => material.SecondaryTexture?.Texture is not null);
        var approximated = new JsonArray();
        var uncarried = new JsonArray();
        AddIf(approximated, "blend/additive-equation", additive,
            "Drawn with Shared's SceneAlphaMode.Additive (SRCALPHA / ONE color, ONE / ONE alpha, depth writes off), the " +
            "game's entries 2 and 3 (0x158724, 0x158780; ALPHA(ADD, SRC_ALPHA, FIX) with DFIX 0xFFFFFF) under the " +
            "equation ADD. The equation word (+0x14C of the driver state, 0x34F7BC) is left REVERSE_SUBTRACT by a fx " +
            "mode-2 particle (0x166ED8) and carries until the next SRC / DEST change (emulated, psp-zone-export V-4); " +
            "whether a retail frame flushes such a particle before glows is open. The source alpha after the texture " +
            "function is not traced (V-7): the same alpha the Blend draw used.");
        AddIf(approximated, "blend/additive-domain", additive,
            "The GE adds the stored 8-bit values (src x As + dst in its gamma domain); the document carries the baked " +
            "vertex colors sRGB-decoded and the viewer adds linear values into an sRGB target, equal only where either " +
            "term is 0: a glow over a lit wall can differ by about 10 to 15 levels of 255, either way (design review " +
            "R-3: 191 against 181, 178 against 165, 178 against 193).");
        AddIf(approximated, "blend/subtractive", subtractive,
            "The June 2006 build's table entry 3 subtracts (REVERSE_SUBTRACT, 0x138434: the frame less the source times " +
            "its alpha); Shared has no subtractive blend: drawn as alpha blend, a stated approximation.");
        AddIf(approximated, "blend/table0-inherited", drawn.Count(atomic => rules.InheritsFlushBlend(atomic.DrawClass)),
            "Deferred atomics through table entry 0 (b = 0 deferred by 0xA03 or a material alpha, or b past 6): entry 0 " +
            "(0x1586AC) sets no blend, so each draws with the SRC / DEST blend the previously flushed item left (an " +
            "additive one's or a particle's included; only the first item of a flush draws under the state the flush " +
            "began with), which the frame's push order decides; drawn as alpha blend over the same alpha: stated " +
            "approximation.");
        AddIf(approximated, "blend/deferred-order", deferred,
            "The deferred list is flushed after the world pass in reverse push order, unsorted (sort hook 0x15811C is " +
            "empty), with depth writes off and fog off; the viewer draws every Blend primitive before every Additive one " +
            "(Shared's pass order) and orders each pass its own way. Clamped additions commute, so the order matters " +
            "only between an additive item and a blended one (Inferred).");
        AddIf(approximated, "depth/deferred-opaque", opaqueDeferred,
            "Table entry 4 draws ONE / ZERO with CULLBACK and depth writes off; drawn Opaque, which writes depth.");
        AddIf(approximated, "depth/in-place-blend", inPlaceBlendAtomics,
            "In-place and default-callback atomics draw during the world pass with depth writes on (VERDICT 5.4); those " +
            "whose material lowers to Blend (a texel, material or prelit alpha below opaque) are drawn with no depth " +
            "writes, since Shared ties the depth write to the alpha mode.");
        AddIf(approximated, "uv/rest-transform", uvAnimated - uvSampled,
            "An unresolved MatFX animation binding draws with the identity matrix, the state before the PSP writes it.");
        AddIf(approximated, "uv/playback-clock", uvSampled,
            "Resolved channels with fixed affine bases can scroll on the viewer's clip clock. Other affine motion draws " +
            "at its first key. The PSP updates its own interpolators before the draw.");
        AddIf(approximated, "skin/bind-pose", drawn.Count(static atomic => atomic.IsSkinned),
            "Skinned atomics draw in their stored (bind) pose; the HAnim pose (0x1CCA08) is not traced.");
        AddIf(approximated, "lighting/point-ties",
            drawn.Count(static atomic => atomic.Lighting.HardwareLights.Any(static light => !light.IsGlobal)),
            "A point light lights an atomic when the spheres overlap; the game also requires a world sector tied to both.");
        AddIf(approximated, "lighting/normals-under-scale", drawn.Count(static atomic => atomic.Lighting.IsLit),
            "Lit atomics' normals are transformed by the world matrix and renormalized; whether the GE renormalizes " +
            "under a scaled placement is not established.");
        AddIf(approximated, "textures/persistent-binding", PersistentBound(objects),
            "Bound to the newest persistent stream holding the name, as the game's find walks them; a class or UI " +
            "stream loaded after the persistent ones and holding the name would come first in the game, and which are " +
            "live when this zone loads is not read (Assumed: none).");
        var file = geometry.Chain.Loose?.EntryName ?? "NAME.txd";
        AddIf(approximated, "textures/zonetxd-fresh-entry", GBound(objects),
            "Bound in G, the game's ZoneTXD dictionary, which BMT searches as on a fresh entry (the ZoneTXD file " + file +
            " alone, its first stored raster first): on a zone-to-zone change the game also holds any '<old>-" + file +
            "' file ZoneTXD loads and the ZoneTXD textures the previous zone left, and a class or UI stream live at the " +
            "zone's read, or loaded by an entity stored before the model, holding the name would come first in the game " +
            "(which are live is not read; Assumed: none).");
        AddIf(approximated, "matfx/dual-pass-domain", dualReady,
            "Resolved SRCALPHA / ONE second passes are ordered with the shared linear additive draws. The PSP issues the " +
            "byte-domain second pass immediately after its primary draw and then restores its previous state.");
        AddIf(uncarried, "matfx/dual-pass", dual - dualReady,
            "Effect 6's second pass requires a resolved texture and UV channel with the supported blend factors.");
        AddIf(uncarried, "emitters", atomics.Length - drawn.Length,
            "0xA07 emitter atomics draw particles (0x167874 / 0x1677BC), never their mesh; neither is drawn.");
        AddIf(uncarried, "fog/in-place", drawn.Count(static atomic => !atomic.DrawClass.IsDeferred),
            "In-place atomics draw with the zone fog on (type [zone+0x160], color [zone+0x198]); deferred ones with " +
            "it off (0x62448). Sky-dome atomics, deferred ones included, draw with the zone fog on and before the world " +
            "(the sky path 0x62508..0x62534). Fog is not drawn.");
        AddIf(uncarried, "fog-volumes",
            read.Count(static placement => OblivionPspPlacementRules.FogEffectClasses.Contains(placement.Entity.ClassName)),
            "CFogEffect / CFogEffectGround layer atomics and their draw override 0x6D040 (activation 0x6C8A0) are not " +
            "decoded; the clone is drawn.");
        AddIf(uncarried, "pi-dictionaries", read.Sum(static placement => placement.Stream?.PiTextureDictionaries ?? 0),
            "The RWS's own PI texture dictionaries (chunk 0x23) are skipped by the game's loader and never bound.");
        var holders = new JsonArray();
        foreach (var holder in objects.Holders)
        {
            holders.Add((JsonNode)new JsonArray(holder.EntityOrdinal, holder.ClassName, holder.Role.ToString(),
                holder.Kind.ToString()));
        }

        var skyDomes = new JsonArray();
        foreach (var dome in objects.SkyDomes)
        {
            var domeAtomics = dome.Atomics.Where(static atomic => atomic.DrawClass.DrawsMesh).ToArray();
            skyDomes.Add((JsonNode)new JsonArray(dome.Entity.Ordinal, dome.Model.Kind.ToString(),
                dome.Model.Resource.AuthoringPath, dome.Atomics.Count, domeAtomics.Length,
                domeAtomics.Count(static atomic => atomic.DrawClass.IsDeferred),
                domeAtomics.Count(atomic => rules.IsAdditive(atomic.DrawClass)), dome.Problem));
        }

        return Row(ObjectsKind, PayloadVersion, new JsonObject
        {
            ["classGate"] = State("drawn classes: " + string.Join(", ", OblivionPspPlacementRules.DrawnClasses.Order(
                    StringComparer.Ordinal)) + " (slot 3 0x42B78 or an override calling it, activation 0x429AC -> " +
                "RpWorldAddClump 0x1E72A0); data only: AreaTriggerBox, ZoneTrigger, CPatrolPoint, CZone (slot 3 0x4343C); " +
                "CSkyDome: the sky path 0x62474 (sky)", ReadFromCode),
            ["sky"] = State("each CSkyDome's model by the same choice, drawn by the sky path 0x62474 (verdict claim 18): " +
                            "RwFrameTranslate 0x2142D0 -> 0x20AC00 with combine 0 sets the clone's root frame to the " +
                            "camera's translation (identity rotation; the entity's command-1 matrix discarded), " +
                            "ZWRITEENABLE 0, fog on, reset 0x159B98, RpClumpRender (in-place atomics drawn in its walk, " +
                            "deferred ones pushed), fetch and immediate flush 0x158124 (last in, first out), fog off, " +
                            "ZWRITEENABLE 1; BMT: Shared's camera-centered sky presentation (the camera's translation " +
                            "added, drawn first, depth test and writes off), unlit, no fog, the CSimpleAnimation section " +
                            "not applied", ReadFromCode),
            ["skyWalk"] = State("the dome is the RWS clump's clone (RpClumpClone 0x1D7F0C at 0x17220), whose atomic list is " +
                                "in stream order (the stream reader 0x1D8EE8 adds each atomic at the head, RpClumpAddAtomic " +
                                "0x1D8178, and the clone walks that list from the head adding each copy at the head again, " +
                                "0x1D797C / 0x1D6090); RpClumpRender 0x1D78E8 walks it from the head: in-place atomics in " +
                                "stream order, deferred ones flushed in reverse (read 2026-10-26, one reader)", ReadFromCode),
            ["model"] = State("the first rwID_CLUMP attachment (0x185ADC, 0x182FA0 first match), else the first CLUMP " +
                              "chunk of the first rwID_RWS attachment (0x17134); a clone per placement", ReadFromCode),
            ["hidden"] = State("system command 4 non-zero hides (0x42C3C case 4, 0x42BE4) except CDoor, CRotator and " +
                               "CPathFollower (reader 0x4C518); a CSceneObject command 0 of 0 hides (0x45E00, 0x4600C); " +
                               "the world render draws only atomics with rpATOMICRENDER (0x04; 0x1E43DC), so an atomic " +
                               "whose stored flags lack it is hidden too (none in retail: every stored word is 5); the " +
                               "hidden ones are drawn only in the default-off scene.editor layer set", ReadFromCode),
            ["transform"] = State("world = [v, 1] x Lc x E: Lc the frames from the atomic's to the child of the root " +
                                  "(the root's stored matrix discarded: RwFrameSetIdentity 0x2143A0 at 0x42B4C), E the " +
                                  "command-1 rows (0x183570) with w (0, 0, 0, 1); row vectors, no transpose", ReadFromCode),
            ["drawClass"] = State("0xA06 (0x158438): b = 0 in place (CULLNONE iff a > 0) unless 0xA03 or a material " +
                                  "alpha below 255 defers (through table entry 0, which sets no blend: 0x1586AC); " +
                                  "1..0xFFFF deferred through the table 0x2E38B0 by b (CULLNONE iff a != 0); " +
                                  "0x10000..0x7FFFFFFF in place through the table; bit 31 set or no 0xA06: the default " +
                                  "callback; an 0xA07 index of 0 or more: an emitter, no mesh; table entries 2, 3 and 5 " +
                                  "additive (ALPHA(ADD, SRC_ALPHA, FIX), DFIX 0xFFFFFF; drawn with Shared's Additive), " +
                                  "4 opaque, 1 alpha, 0 the previous item's; the June 2006 build's entry 0 sets SRCALPHA " +
                                  "/ INVSRCALPHA and its entry 3 REVERSE_SUBTRACT (this pack: " + rules.Family + ")",
                ReadFromCode),
            ["textures"] = State(TexturesText(geometry.Chain), Assumed),
            ["sampler"] = State("the bound raster's +0x68 word through the world mapping (0x1EB454)", ReadFromCode),
            ["lighting"] = State("unlit unless the geometry carries 0x20 (0x1F2128); lights with flags & 1 (0x1F2174, " +
                                 "0x1F21D8): ambients accumulate, directionals are hardware lights, point lights when " +
                                 "|C - P|^2 < (r + R)^2 (0x1F2208..0x1F225C), at most 4; the world formulas with the " +
                                 "geometry's flags (CMAT 0x08, MOD 0x40)", ReadFromCode),
            ["matFx"] = State("effect 5: u' = u right.x + v up.x + pos.x, v' = u right.y + v up.y + pos.y (TMATRIX, " +
                              "0x1C126C), sampled from verified bindings; effect 6 can add its independent second " +
                              "texture pass with SRCALPHA / ONE", Assumed),
            ["countsNote"] = "placement and atomic counts cover every placement whose model reads, the hidden-at-load " +
                             "ones included (they are drawn only in the default-off scene.editor set); meshAtomics are " +
                             "the non-emitter atomics; deferred, additive, inPlace, defaultCallback, lit and unrendered " +
                             "count among them",
            ["counts"] = new JsonObject
            {
                ["placements"] = placements.Count,
                ["hidden"] = placements.Count(static placement => placement.IsHidden),
                ["notDrawn"] = placements.Count - read.Length,
                ["clump"] = read.Count(static placement => placement.Model.Kind == OblivionPspPlacedModelKind.Clump),
                ["rws"] = read.Count(static placement => placement.Model.Kind == OblivionPspPlacedModelKind.Rws),
                ["atomics"] = atomics.Length,
                ["meshAtomics"] = drawn.Length,
                ["unrendered"] = drawn.Count(static atomic => !atomic.IsRendered),
                ["deferred"] = deferred,
                ["additive"] = additive,
                ["inPlace"] = drawn.Count(static atomic => atomic.DrawClass.Kind == OblivionPspAtomicDrawKind.InPlace),
                ["defaultCallback"] = drawn.Count(static atomic =>
                    atomic.DrawClass.Kind == OblivionPspAtomicDrawKind.DefaultCallback),
                ["matFxMaterials"] = matFxMaterials,
                ["lit"] = drawn.Count(static atomic => atomic.Lighting.IsLit)
            },
            ["holders"] = holders,
            ["holderColumns"] = Columns(["entity", "class", "role", "model"]),
            ["skyDomes"] = skyDomes,
            ["skyDomeColumns"] = Columns(["entity", "model", "path", "atomics", "meshAtomics", "deferred", "additive",
                "problem"]),
            ["approximated"] = approximated,
            ["uncarried"] = uncarried
        });
    }

    /// <summary>
    ///     The placed material slots (of the placements' and the sky domes' drawn atomics) bound to a persistent stream: the
    ///     <c>textures/persistent-binding</c> approximation's value.
    /// </summary>
    private static int PersistentBound(OblivionPspPlacedObjectSet objects)
    {
        return objects.Placements.Concat(objects.SkyDomes)
            .SelectMany(static placement => placement.Atomics)
            .Where(static atomic => atomic.DrawClass.DrawsMesh)
            .SelectMany(static atomic => atomic.Materials)
            .Count(static material => material.Texture is
            {
                Outcome: OblivionPspTextureOutcome.Bound, Binding.Role: OblivionPspDictionaryRole.Persistent
            });
    }

    /// <summary>
    ///     The placed material slots (of the placements' and the sky domes' drawn atomics) bound in G, the loose NAME.txd:
    ///     the <c>textures/zonetxd-fresh-entry</c> approximation's value.
    /// </summary>
    private static int GBound(OblivionPspPlacedObjectSet objects)
    {
        return objects.Placements.Concat(objects.SkyDomes)
            .SelectMany(static placement => placement.Atomics)
            .Where(static atomic => atomic.DrawClass.DrawsMesh)
            .SelectMany(static atomic => atomic.Materials)
            .Count(static material => material.Texture is
            {
                Outcome: OblivionPspTextureOutcome.Bound, Binding.Role: OblivionPspDictionaryRole.Loose
            });
    }

    /// <summary>The <c>textures</c> rule's text: the zone's chain, as the world's (Assumed for placed objects).</summary>
    private static string TexturesText(OblivionPspTextureChain chain)
    {
        if (!chain.IsRead)
        {
            return "by name in the zone's own native dictionaries, then the loose NAME.txd (its first stored raster " +
                   "first, as G holds it), ASCII a..z folded (0x218DE0), the last stored raster first elsewhere; the " +
                   "RWS's 0x23 PI dictionary never (skipped by the loader); the game walks every live dictionary newest " +
                   "first, this build's persistent streams included, whose list is not read (own-entry binding Assumed)";
        }

        var inG = chain.Loose is { } loose
            ? "then G, the game's ZoneTXD dictionary, as on a fresh entry (the ZoneTXD file " + loose.EntryName +
              " alone, its first stored raster first), ASCII a..z folded (0x218DE0), the last stored raster first " +
              "elsewhere"
            : "then G, the game's ZoneTXD dictionary, which holds nothing here (the pack holds no NAME.txd for this " +
              "zone), ASCII a..z folded (0x218DE0), the last stored raster first";
        var streams = chain.PersistentStreams;
        var persistent = streams.Count switch
        {
            0 => "no persistent stream",
            1 => "the persistent stream " + streams[0],
            _ => "the persistent streams " + string.Join(", ", streams) + " newest first"
        };
        return "by name through the zone's chain, as the world's (read for " + chain.Summary.Build + "): the zone's own " +
               "native dictionaries, then " + persistent + ", " + inG + "; the RWS's 0x23 PI dictionary never (skipped " +
               "by the loader); Assumed: no class or UI stream loaded after the persistent ones, and no dictionary " +
               "created between the zone's own and the model, holds the name";
    }

    private static JsonArray PlacementRow(OblivionPspPlacement placement, int? node)
    {
        var entity = placement.Entity;
        var e = placement.Placement;
        var largest = MathF.Sqrt(MathF.Max(new Vector3(e.M11, e.M12, e.M13).LengthSquared(),
            MathF.Max(new Vector3(e.M21, e.M22, e.M23).LengthSquared(), new Vector3(e.M31, e.M32, e.M33).LengthSquared())));
        var groups = new JsonArray();
        foreach (var group in placement.Stream?.Groups ?? [])
        {
            groups.Add((JsonNode?)group);
        }

        return new JsonArray(
            entity.Ordinal,
            entity.ClassName,
            entity.Name,
            placement.Model.Kind.ToString(),
            placement.Model.Resource.TypeName,
            placement.Model.Resource.AuthoringPath,
            placement.IsHidden,
            placement.HiddenReason,
            Matrix(e),
            Finite(e.GetDeterminant()),
            Finite(largest),
            placement.Atomics.Count,
            placement.Atomics.Count(static atomic => !atomic.DrawClass.DrawsMesh),
            node,
            groups,
            placement.Stream?.PiTextureDictionaries,
            placement.Stream?.PiTextures,
            placement.Problem);
    }

    private static JsonArray AtomicRow(OblivionPspPlacement placement, OblivionPspPlacedAtomic atomic,
        OblivionPspAtomicNode? landed)
    {
        var draw = atomic.DrawClass;
        var hardware = new JsonArray();
        foreach (var light in atomic.Lighting.HardwareLights)
        {
            hardware.Add((JsonNode?)light.EntityOrdinal);
        }

        var materials = new JsonArray();
        foreach (var material in atomic.Materials)
        {
            materials.Add((JsonNode)MaterialRow(material));
        }

        return new JsonArray(
            placement.Entity.Ordinal,
            atomic.Index,
            atomic.Atomic.FrameIndex,
            atomic.Atomic.GeometryIndex,
            Hex(atomic.Atomic.Flags),
            Hex(atomic.Geometry.Geometry.Flags),
            atomic.Plugins.Draw?.A,
            atomic.Plugins.Draw?.B,
            atomic.Plugins.EmitterIndex,
            atomic.Plugins.MatFx,
            atomic.IsSkinned,
            atomic.GeometryPlugins.Defer,
            draw.Kind.ToString(),
            draw.Reason.ToString(),
            draw.BlendTable,
            draw.Cull.ToString(),
            atomic.Lighting.IsLit,
            Vector(atomic.Lighting.Ambient),
            hardware,
            new JsonArray(Finite(atomic.SphereCenter.X), Finite(atomic.SphereCenter.Y), Finite(atomic.SphereCenter.Z),
                Finite(atomic.SphereRadius)),
            landed?.Node,
            landed?.Mesh,
            materials);
    }

    private static JsonArray MaterialRow(OblivionPspPlacedMaterial material)
    {
        var rgba = material.Color;
        var animations = new JsonArray();
        foreach (var name in material.Plugins.UvAnimations)
        {
            animations.Add((JsonNode?)name);
        }

        var texture = material.Texture?.Texture;
        return new JsonArray(
            material.Slot,
            material.Material.Texture?.Name,
            texture is null ? null : Hex(texture.FilterAddressing),
            material.Texture?.Problem,
            new JsonArray(rgba.Red, rgba.Green, rgba.Blue, rgba.Alpha),
            material.Plugins.MatFx?.Effect,
            animations,
            material.Plugins.UvAnimationIndex,
            material.Plugins.MatFx?.Dual?.TextureName,
            material.Texture?.Binding?.Role.ToString(),
            material.Texture?.Binding?.EntryName,
            material.Texture?.Binding?.RasterOrdinal,
            material.Texture?.Outcome?.ToString(),
            MotionRow(material.UvMotion));
    }

    private static JsonObject? MotionRow(OblivionPspMatFxMotion? motion)
    {
        if (motion is null)
        {
            return null;
        }

        var animation = motion.Animation;
        var halfTime = animation.Duration / 2;
        return new JsonObject
        {
            ["dictionaryOffset"] = motion.DictionaryOffset,
            ["animation"] = animation.Name,
            ["durationSeconds"] = animation.Duration,
            ["primaryHalfTimeMatrix"] = UvMatrix(animation.Sample(motion.PrimaryTrack, halfTime)),
            ["secondaryHalfTimeMatrix"] = motion.SecondaryTrack is { } secondary
                ? UvMatrix(animation.Sample(secondary, halfTime))
                : null
        };
    }

    private static JsonArray UvMatrix(OblivionPspUvParameters parameters)
    {
        var transform = OblivionPspMatFxUvTransform.FromParameters(parameters);
        return new JsonArray(Finite(transform.Right.X), Finite(transform.Right.Y), Finite(transform.Up.X),
            Finite(transform.Up.Y), Finite(transform.Position.X), Finite(transform.Position.Y));
    }

    private static IEnumerable<SceneNativeState> Pages(string kind, int version, string[] columns, List<JsonNode> rows,
        string note)
    {
        for (var first = 0; first < rows.Count; first += Page)
        {
            var page = new JsonArray();
            var last = Math.Min(rows.Count, first + Page);
            for (var index = first; index < last; index++)
            {
                page.Add(rows[index]);
            }

            yield return Row(kind, version, new JsonObject
            {
                ["first"] = first,
                ["count"] = last - first,
                ["total"] = rows.Count,
                ["columns"] = Columns(columns),
                ["note"] = note,
                ["rows"] = page
            });
        }
    }

    private static void AddIf(JsonArray list, string field, int value, string reason)
    {
        if (value > 0)
        {
            list.Add((JsonNode)new JsonObject { ["field"] = field, ["value"] = value, ["reason"] = reason });
        }
    }

    private static JsonObject State(string text, string provenance)
    {
        return new JsonObject { ["text"] = text, ["provenance"] = provenance };
    }

    private static JsonArray Columns(string[] names)
    {
        return new JsonArray(names.Select(static name => (JsonNode?)name).ToArray());
    }

    private static JsonArray Matrix(Matrix4x4 m)
    {
        return new JsonArray(Finite(m.M11), Finite(m.M12), Finite(m.M13), Finite(m.M14), Finite(m.M21), Finite(m.M22),
            Finite(m.M23), Finite(m.M24), Finite(m.M31), Finite(m.M32), Finite(m.M33), Finite(m.M34), Finite(m.M41),
            Finite(m.M42), Finite(m.M43), Finite(m.M44));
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
