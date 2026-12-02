using System.Globalization;
using BethesdaMultitool.Core.Games;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Catalog;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     The static catalog description of <see cref="NifModelReader" /> for <c>mesh formats</c> (plan section 5, "Debug
///     commands"): the header identities the probe supports, the default units and the unit policy from
///     <see cref="GameProfiles" />, and the admission rules that say what the reader refuses, keeps as native state or
///     types. It declares implemented conditions only; an actual input still needs recognition and a read.
/// </summary>
/// <remarks>
///     <para>
///         Every text is built from the constants the probe, the reader, the units resolver and the coverage table use,
///         so a variant string is exactly the probe's evidence description and a native-only reason is exactly the
///         coverage reason. The interim skin, billboard and switch reasons (slices 7 and 8) are stated in words here,
///         because those constants are retired when their slices land; update the two rules with them. Cut-1b slice 10
///         adds the <c>.kf</c> variants (the probe's evidence with <see cref="NifModelProbe.AnimationStreamSuffix" />), the
///         <c>.kf</c> admission rule and the typed animation rule, and retires the 'later-cut(1b)' rules.
///     </para>
///     <para>
///         Every field stays inside <see cref="ModelStaticAdmissionRule.MaximumTextLength" /> and at most
///         <see cref="ModelSourceFormatMetadata.MaximumVariants" /> variants and
///         <see cref="ModelSourceFormatMetadata.MaximumRules" /> rules are declared; the Shared constructors enforce the
///         limits, so a violation fails the type initializer rather than truncating.
///     </para>
/// </remarks>
internal static class NifModelFormatMetadata
{
    /// <summary>The catalog display name.</summary>
    public const string DisplayName =
        "Gamebryo NIF (20.2.0.7, user 11: scene graphs at BS 14, 21, 26, 32 and 34; .kf animation streams at BS 14, " +
        "21, 24 to 28 and 30 to 34; 20.0.0.4, user 10 or 11, BS 11, little-endian: .kf animation streams, and scene " +
        "graphs; 20.0.0.5, user 11, BS 11, little-endian scene graphs; 20.2.0.7, user 12, BS 83, BS 100, BS 130 and " +
        "BS 155, little-endian (Skyrim LE, Skyrim SE, Fallout 4 and Fallout 76) scene graphs; NetImmerse 4.0.0.2, " +
        "little-endian (Morrowind) scene graphs; Gamebryo 10.0.1.0 to 10.2.0.0, little-endian (Oblivion) scene graphs; " +
        "20.2.0.7, user 12, BS 172, 173 and 175, little-endian (Starfield) scene graphs)";

    /// <summary>The immutable description the reader returns as its format metadata.</summary>
    public static ModelSourceFormatMetadata Description { get; } = Create();

    /// <summary>
    ///     The supported variants, spelled exactly as the probe's evidence: one per scene-graph BS version and byte order
    ///     (<see cref="NifModelProbe.Describe" />, for example <c>NIF 20.2.0.7, user 11, BS 34, little-endian</c>), then one
    ///     per <c>.kf</c> BS version and byte order (<see cref="NifModelProbe.DescribeAnimationStream" />, for example
    ///     <c>NIF 20.2.0.7, user 11, BS 24, little-endian, .kf animation stream</c>), then (cut 2) one per user version
    ///     of the little-endian 20.0.0.4 <c>.kf</c> key (<c>NIF 20.0.0.4, user 10, BS 11, little-endian, .kf animation stream</c>),
    ///     then (cut-2 slice K1) one per user version of the 20.0.0.4 scene graph read for its nodes
    ///     (<see cref="NifModelProbe.DescribeLegacySceneGraph" />, for example
    ///     <c>NIF 20.0.0.4, user 11, BS 11, little-endian, scene graph (nodes typed)</c>), the 20.0.0.5 scene graph,
    ///     (cut-2 package K4) the Skyrim LE scene graph (<c>NIF 20.2.0.7, user 12, BS 83, little-endian</c>), (cut-2
    ///     package K5) the Skyrim SE scene graph (<c>NIF 20.2.0.7, user 12, BS 100, little-endian</c>), (cut-2 package
    ///     K6) the Fallout 4 scene graph (<c>NIF 20.2.0.7, user 12, BS 130, little-endian</c>), (cut-2 package K7) the
    ///     Fallout 76 scene graph (<c>NIF 20.2.0.7, user 12, BS 155, little-endian</c>), (cut-2 package K8) the Morrowind
    ///     scene graph (<c>NIF 4.0.0.2, user 0, BS 0, little-endian, scene graph</c>), (cut-2 package K9) one scene
    ///     graph per Gamebryo 10.x key (<see cref="NifModelProbe.OblivionTenKeys" />, for example
    ///     <c>NIF 10.1.0.106, user 10, BS 5, little-endian, scene graph</c>) and (cut-2 package K10) one per Starfield
    ///     key (<see cref="NifModelProbe.StarfieldBsVersions" />, for example
    ///     <c>NIF 20.2.0.7, user 12, BS 173, little-endian</c>).
    /// </summary>
    public static IReadOnlyList<string> Variants()
    {
        var variants = new List<string>(
            (NifModelProbe.SupportedBsVersions.Count + NifModelProbe.AnimationStreamBsVersions.Count) * 2 +
            NifModelProbe.LegacyKfUserVersions.Count * 2 + 6 + NifModelProbe.OblivionTenKeys.Count +
            NifModelProbe.StarfieldBsVersions.Count);
        foreach (var bs in NifModelProbe.SupportedBsVersions)
        {
            variants.Add(NifModelProbe.Describe(NifModelProbe.SupportedVersion, NifModelProbe.SupportedUserVersion, bs,
                false));
            variants.Add(NifModelProbe.Describe(NifModelProbe.SupportedVersion, NifModelProbe.SupportedUserVersion, bs,
                true));
        }

        foreach (var bs in NifModelProbe.AnimationStreamBsVersions)
        {
            variants.Add(NifModelProbe.DescribeAnimationStream(NifModelProbe.SupportedVersion,
                NifModelProbe.SupportedUserVersion, bs, false));
            variants.Add(NifModelProbe.DescribeAnimationStream(NifModelProbe.SupportedVersion,
                NifModelProbe.SupportedUserVersion, bs, true));
        }

        foreach (var userVersion in NifModelProbe.LegacyKfUserVersions)
        {
            variants.Add(NifModelProbe.DescribeAnimationStream(NifModelProbe.LegacyKfVersion, userVersion,
                NifModelProbe.LegacyKfBsVersion, false));
        }

        foreach (var userVersion in NifModelProbe.LegacyKfUserVersions)
        {
            variants.Add(NifModelProbe.DescribeLegacySceneGraph(NifModelProbe.LegacyKfVersion, userVersion,
                NifModelProbe.LegacyKfBsVersion, false));
        }

        variants.Add(NifModelProbe.DescribeLegacySceneGraph(0x14000005, 11, 11, false));
        variants.Add(NifModelProbe.Describe(NifModelProbe.SupportedVersion, NifModelProbe.SkyrimLeUserVersion,
            NifModelProbe.SkyrimLeBsVersion, false));
        variants.Add(NifModelProbe.Describe(NifModelProbe.SupportedVersion, NifModelProbe.SkyrimLeUserVersion,
            NifModelProbe.SkyrimSeBsVersion, false));
        variants.Add(NifModelProbe.Describe(NifModelProbe.SupportedVersion, NifModelProbe.SkyrimLeUserVersion,
            NifModelProbe.Fallout4BsVersion, false));
        variants.Add(NifModelProbe.Describe(NifModelProbe.SupportedVersion, NifModelProbe.SkyrimLeUserVersion,
            NifModelProbe.Fallout76BsVersion, false));
        variants.Add(NifModelProbe.DescribeLegacySceneGraph(NifModelProbe.MorrowindVersion, 0, 0, false));
        foreach (var (version, userVersion, bsVersion) in NifModelProbe.OblivionTenKeys)
        {
            variants.Add(NifModelProbe.DescribeLegacySceneGraph(version, userVersion, bsVersion, false));
        }

        foreach (var bs in NifModelProbe.StarfieldBsVersions)
        {
            variants.Add(NifModelProbe.Describe(NifModelProbe.SupportedVersion, NifModelProbe.SkyrimLeUserVersion, bs,
                false));
        }

        return variants.AsReadOnly();
    }

    /// <summary>Builds the description once.</summary>
    private static ModelSourceFormatMetadata Create()
    {
        // The units the reader declares when no game is established: exactly what the resolver returns for no option.
        var defaultUnits = NifModelUnits.Resolve(new Dictionary<string, string>(StringComparer.Ordinal));
        return new ModelSourceFormatMetadata(DisplayName, Variants(), defaultUnits, UnitPolicy(), Rules());
    }

    /// <summary>The unit policy: how <c>--game</c> selects a profile's units, with the FNV and FO3 values and evidence.</summary>
    private static string UnitPolicy()
    {
        var fnv = GameProfiles.For(BethesdaGame.FalloutNewVegas).Units;
        var fo3 = GameProfiles.For(BethesdaGame.Fallout3).Units;
        return string.Create(CultureInfo.InvariantCulture,
            $"The {BethesdaModelRegistration.GameOption} option (the CLI's --game) selects the game whose GameProfiles " +
            $"units apply, with that profile's provenance and evidence. " +
            $"fnv (FalloutNewVegas): {fnv.MetersPerUnit:R} m per unit, " +
            $"{NifModelUnits.ToSceneProvenance(fnv.Provenance)}: {fnv.Evidence}. " +
            $"fo3 (Fallout3): {fo3.MetersPerUnit:R} m per unit, " +
            $"{NifModelUnits.ToSceneProvenance(fo3.Provenance)}: {fo3.Evidence}. " +
            $"The other Gamebryo 20.x game names (Oblivion, Skyrim, Fallout4, Fallout76, Starfield) select their own " +
            $"profiles. Omitted or auto, the three admitted 20.0.0.x scene keys and the ten Gamebryo 10.x keys infer " +
            $"Oblivion and its 1/69.9904 factor as Assumed, except the six reused Fallout asset names at 20.0.0.4; " +
            $"those remain ambiguous. " +
            $"The Skyrim LE and SE keys (20.2.0.7, user 12, BS 83 and BS 100) infer Skyrim and its 1/69.99125 factor " +
            $"as Assumed, the Fallout 4 key (BS 130) infers Fallout 4 and its profile factor (itself Assumed: " +
            $"Fallout4.exe not read) as Assumed, and the Fallout 76 key (BS 155) infers Fallout 76 and its profile " +
            $"factor (itself Assumed: Fallout76.exe not read) as Assumed, and the Starfield keys (BS 172, 173 and 175) " +
            $"infer Starfield and its profile factor (itself Assumed: Starfield.exe not read; the row the lone .mesh " +
            $"reader declares) as Assumed. The NetImmerse 4.0.0.2 key infers Morrowind " +
            $"and its 1/70 factor (itself Assumed: Morrowind.exe not read) as Assumed, except the four editor-marker " +
            $"names Oblivion also ships at that key (marker_arrow, marker_divine, marker_temple and marker_travel), " +
            $"which remain ambiguous. " +
            $"For other identities, the game is not established and FNV's value is used as Assumed " +
            $"({NifModelUnits.AssumedGameEvidence}). Any other value is refused, never replaced by a default. The " +
            $"basis is +Z up, +Y forward, right-handed (Assumed) and is not normalized by the reader. The " +
            $"{BethesdaModelRegistration.PlatformOption} option (the CLI's --platform: {NifPackedPlatformOption.X360Value} " +
            $"or {NifPackedPlatformOption.Ps3Value}) names the console a big-endian file was shipped for; it selects only " +
            $"the byte order of packed vertex colors ({NifPackedPlatformOption.X360ColorByteOrder} on X360, " +
            $"{NifPackedPlatformOption.Ps3ColorByteOrder} on PS3, measured 2026-09-24 on L1 and L4; L6's order is " +
            $"inferred from them, every retail L6 vertex being white, and its colors carry Assumed provenance with a " +
            $"{NifPackedGeometryReader.ColorOrderInferredDiagnostic} diagnostic under either platform) and the Squad " +
            $"policy of a big-endian file's TBC and QUADRATIC quaternion rotations. Omitted, X360 is assumed and every " +
            $"packed color stream typed into a primitive gets a {NifPackedGeometryReader.PlatformAssumedDiagnostic} " +
            $"diagnostic. A .kf animation stream's clips are in the units of the skeleton they bind to.");
    }

    /// <summary>The ordered admission rules.</summary>
    private static ModelStaticAdmissionRule[] Rules()
    {
        var culture = CultureInfo.InvariantCulture;
        var supportedBs = string.Join(", ", NifModelProbe.SupportedBsVersions);
        var animationOnlyBs = string.Join(", ", NifModelProbe.AnimationStreamOnlyBsVersions);
        var streamBs = string.Join(", ", NifModelProbe.AnimationStreamBsVersions);
        var supportedVersion = NifModelProbe.FormatVersion(NifModelProbe.SupportedVersion);
        var ddxFormats = string.Join(", ", NifDdxGate.AdmittedFormats.Select(format => "0x" + format.ToString("X2", culture)));
        return
        [
            new ModelStaticAdmissionRule("recognition",
                "Any input",
                "Recognized by content alone: a \"Gamebryo File Format, Version \" or \"NetImmerse File Format, " +
                "Version \" header line ending in a newline within the first 60 bytes. The file extension is never " +
                "consulted."),
            new ModelStaticAdmissionRule("supported-key",
                string.Create(culture,
                    $"NIF {supportedVersion}, user version {NifModelProbe.SupportedUserVersion}, BS {supportedBs}, " +
                    $"little- or big-endian, whose roots are not animation sequences (a scene graph)"),
                "Supported. The probe is Confirmed when the whole header lies inside the 64 KiB probe prefix and " +
                "Tentative otherwise; a truncated or malformed header stays Supported so that the read reports the " +
                "exact corruption."),
            new ModelStaticAdmissionRule("kf-stream",
                string.Create(culture,
                    $"NIF {supportedVersion}, user version {NifModelProbe.SupportedUserVersion}, BS {streamBs}, little- " +
                    $"or big-endian, whose every footer root is an NiControllerSequence (a .kf animation stream; block 0 " +
                    $"stands in when the footer lies beyond the probe prefix)"),
                string.Create(culture,
                    $"Supported; the probe evidence ends in \"{NifModelProbe.AnimationStreamSuffix}\". The skeleton is the " +
                    $"file the {BethesdaModelRegistration.SkeletonOption} option (the CLI's --skeleton) names, else the " +
                    $"nearest ancestor {NifModelSkeletonResolver.SkeletonFileName} of the stream's virtual path, both " +
                    $"through the companion resolver: exact names, nearest wins, no compatibility gate. Its nodes are read " +
                    $"by the scene-graph rules, without its geometry, collision, materials or skins. The clips bind " +
                    $"within it by exact name bytes; a name it lacks keeps that track native " +
                    $"(\"{NifModelTargetNames.TargetNotInSkeletonReason}\"). The document is the skeleton's nodes and the " +
                    $"clips, with a {NifModelSkeletonProvenance.Kind} Document row (path, SHA-256, rule, candidates, bound " +
                    $"and unbound names). Not supported: no skeleton (\"{NifModelSkeletonResolver.NoSkeletonReason}\"), an " +
                    $"explicit skeleton that names nothing, an ambiguous, unreadable or out-of-scope skeleton, and a " +
                    $"stream whose clips drive nothing (\"{NifModelAnimationStreamReader.NoClipExpressibleReason}: \" and " +
                    $"the first blocking reasons).")),
            new ModelStaticAdmissionRule("animation-stream-key",
                string.Create(culture,
                    $"NIF {supportedVersion}, user version {NifModelProbe.SupportedUserVersion}, BS {animationOnlyBs}, " +
                    $"whose roots are not animation sequences"),
                string.Create(culture,
                    $"Unsupported with the reason {NifModelProbe.AnimationStreamKeyCategory}: these BS versions are read " +
                    $"only as .kf animation streams. When the footer lies beyond the probe prefix the probe is Supported " +
                    $"and Tentative (block 0 is only a convention) and the read refuses such a file.")),
            new ModelStaticAdmissionRule("mixed-roots",
                "Footer roots that mix an NiSequence with other blocks, or an NiSequence that is not an NiControllerSequence",
                string.Create(culture,
                    $"Unsupported with the reason {NifModelProbe.AnimationStreamKeyCategory}: a .kf stream is read only " +
                    $"when every root is an NiControllerSequence.")),
            new ModelStaticAdmissionRule("kf-stream-20004",
                string.Create(culture,
                    $"NIF {NifModelProbe.FormatVersion(NifModelProbe.LegacyKfVersion)}, user version " +
                    $"{string.Join(" or ", NifModelProbe.LegacyKfUserVersions)}, BS {NifModelProbe.LegacyKfBsVersion}, " +
                    $"little-endian, whose block 0 (the probe: its header has no Block Size array, so the footer is out of " +
                    $"reach) and every footer root (the read) is an NiControllerSequence, and whose every block uses one " +
                    $"of the {NifModelProbe.LegacyKfBlockTypes.Count} types measured at this version " +
                    $"({string.Join(", ", NifModelProbe.LegacyKfBlockTypes)}; the first eight those of the five " +
                    $"FNV-shipped 20.0.0.4 .kf, the other eight since cut-2 slice K2 those of the 686 Oblivion 20.0.0.4 " +
                    $".kf outside them): the Oblivion-era .kf identity, bounded to the measured layouts (cut 2)"),
                string.Create(culture,
                    $"Supported as a .kf animation stream by the kf-stream rule, its blocks sized by NifParser's legacy " +
                    $"measure walk. The sequence Name and Accum Root Name are inline strings and each controlled block " +
                    $"names its five strings through an NiStringPalette; the reader builds the file's string table from " +
                    $"them and binds, maps and records the clip exactly as for a 20.2.0.7 stream, the clip extras and " +
                    $"native row keeping the stored palette offsets. An NiStringPalette a bound controlled block " +
                    $"resolved through is Typed; one no binding used keeps the reason " +
                    $"\"{NifModelAnimationCoverage.StringPaletteReason}\". The float, bool and Point3 interpolators, " +
                    $"their key data and the float B-splines (cut-2 slice K2) read through the same views as at " +
                    $"20.2.0.7; the morph, property, visibility and particle controllers they drive bind to no mesh, " +
                    $"material or property in a .kf, so those blocks stay native with the reasons a 20.2.0.7 stream " +
                    $"gives them, and an NiBSplineTransformInterpolator types transform tracks as the compact form does.")),
            new ModelStaticAdmissionRule("scene-graph-20004",
                "NIF 20.0.0.4 at user 10 or 11, or 20.0.0.5 at user 11; BS 11, little-endian, with scene roots. " +
                "Each key has its own preserved header-type bound (99, 115 and 99 respectively).",
                string.Create(culture,
                    $"Supported; the probe evidence ends in \"{NifModelProbe.LegacySceneGraphSuffix}\". Every block is " +
                    $"sized by NifParser's legacy measure walk and decoded strictly against that size. The full scene " +
                    $"pipeline reads nodes, geometry, skins, materials, layers and expressible animation; old material " +
                    $"fields and inline names retain their version-specific layouts. Havok, particles, texture flips " +
                    $"and other vocabulary gaps remain native with reasons. A 20.0.0.4 .kf may bind to these skeletons; " +
                    $"standalone 20.0.0.5 .kf streams are still unmeasured and declined.")),
            new ModelStaticAdmissionRule("scene-graph-skyrim-le",
                string.Create(culture,
                    $"NIF {supportedVersion}, user version {NifModelProbe.SkyrimLeUserVersion}, BS " +
                    $"{NifModelProbe.SkyrimLeBsVersion}, little-endian, with scene roots (Skyrim LE, cut-2 package K4; " +
                    $"the .nif, .btr and .bto files of its mesh archives)"),
                string.Create(culture,
                    $"Supported, through the same scene pipeline as the user-11 keys: block sizes from the header, the " +
                    $"node, geometry and geometry-data types decoded strictly and the rest tolerantly; nodes, " +
                    $"NiTriShape, BSSegmentedTriShape, BSLODTriShape and NiTriStrips geometry, skins " +
                    $"(BSDismemberSkinInstance included), layers and expressible animation. A geometry's Shader " +
                    $"Property and Alpha Property links are its properties (no NiAVObject Properties list exists at " +
                    $"this key, so nothing is inherited). A BSLODTriShape draws its whole triangle list, TESV.exe's " +
                    $"default level 3 (cut-2 package K4b); its LOD sizes stay in the primitive's native 'lod' fact " +
                    $"with a {NifModelGeometryReader.LodShapeDiagnostic} diagnostic. A .kf stream " +
                    $"at this key is declined ({NifModelProbe.LaterCutTwoCategory}: none has been measured). Big-endian " +
                    $"files stay outside the reader's keys; Skyrim SE (BS 100) has its own rule (scene-graph-skyrim-se).")),
            new ModelStaticAdmissionRule("scene-graph-skyrim-se",
                string.Create(culture,
                    $"NIF {supportedVersion}, user version {NifModelProbe.SkyrimLeUserVersion}, BS " +
                    $"{NifModelProbe.SkyrimSeBsVersion}, little-endian, with scene roots (Skyrim SE, cut-2 package K5; " +
                    $"the .nif, .btr and .bto files of its archives)"),
                string.Create(culture,
                    $"Supported, through the same scene pipeline as the Skyrim LE key, with the same property links. " +
                    $"BSTriShape, BSDynamicTriShape and BSSubIndexTriShape are typed from their BSVertexDataSSE vertex " +
                    $"data, which the schema decoder reads strictly (its #RSH# and '/' are part of the strict grammar " +
                    $"since K5): from the shape when its Data Size is above 0, else from the NiSkinPartition its skin " +
                    $"names (every skinned SE shape), whose partitions' Triangles Copy, in shape vertex indices, are the " +
                    $"triangles. Positions are float32 (Full_Precision is never read), normals, tangents and the " +
                    $"bitangent's Y and Z are bytes mapped b / 127.5 - 1 (nif.xml, Assumed), the stored Bitangent is " +
                    $"the typed tangent and the Tangent its handedness (measured), texture coordinates half floats, " +
                    $"colors bytes / 255. A BSDynamicTriShape's positions are its Vertices array (w the bitangent X, " +
                    $"Assumed). NiTriShape and BSLODTriShape read as at the Skyrim LE key (a BSLODTriShape's TESV.exe " +
                    $"default level carried over as Assumed). The per-vertex half-float skin lanes, eye data, particle " +
                    $"data and BSSubIndexTriShape segments stay native; a shape with no vertex data is " +
                    $"\"{NifModelCoverage.EmptyGeometryReason}\". A .kf stream at this key is declined " +
                    $"({NifModelProbe.LaterCutTwoCategory}: none has been measured).")),
            new ModelStaticAdmissionRule("skyrim-shaders",
                "BSLightingShaderProperty and BSEffectShaderProperty linked by drawable placed geometry at the Skyrim " +
                "LE key",
                string.Create(culture,
                    $"Typed into the placement's material, every rule read from TESV.exe and verified (cut-2 package " +
                    $"K4b; {NifSkyrimShaderMaterial.Evidence}). Lighting: the technique TESV.exe loads " +
                    $"(MakeValidForRendering, DetermineBaseTechnique and FindLoadedTechniqueID over the shipped pixel " +
                    $"shaders) decides the rest. Base color white with the stored Alpha; the Hair technique's Hair Tint " +
                    $"Color (lerp(1, tint, VC.g) carried as the tint, an 'approximated' row with vertex colors); the " +
                    $"skin overlay of the FacegenRGBTint technique is uncarried. Specular color, strength and " +
                    $"glossiness only under the Spc technique bit; emission from Own_Emit (else black), added to the " +
                    $"light sum in the engine (an 'approximated' row). Depth from ZBuffer_Test and ZBuffer_Write " +
                    $"(a decal drops the write), no culling with Double_Sided; vertex RGB multiplies the diffuse " +
                    $"except under the Hair technique, and vertex alpha is opacity whenever Vertex_Colors is set except " +
                    $"under the Tree, LODObj, LODObjHD and MTLand techniques (SLSF1 Vertex_Alpha is never read). One " +
                    $"sampler from Texture Clamp Mode; UV Offset and UV Scale as one texture transform (uv * scale + " +
                    $"offset). Slots: 0 base color, 1 normal (green down, Assumed) with its alpha as specular, 2 glow " +
                    $"(Glowmap on type 2), 3 parallax (Parallax on type 3), 4 and 5 environment and mask (Envmap on " +
                    $"type 1 or 16, Eye on 16, MultiLayerParallax on 11; an empty slot 5 makes the normal map's alpha " +
                    $"the mask), 7 the specular map under Spc with model-space normals. A model-space normal map, the " +
                    $"soft-lighting and rim-light map of slot 2, the back-light mask, the FaceGen maps, the multilayer " +
                    $"inner layer and any slot the technique does not sample are omitted layers with their reasons; a " +
                    $"parallax-occlusion shader draws as the plain technique. Effect: unlit unless SLSF2 " +
                    $"Effect_Lighting; base color = Base Color RGB times Base Color Scale with the stored alpha; vertex " +
                    $"colors and their alpha whenever the flag is set or the data stores colors; the Source Texture as " +
                    $"base color; the falloff's endpoints exact on a view-angle opacity ramp active with Use_Falloff, " +
                    $"its smoothstep an 'approximated' row. Features with no Shared carrier (refraction, decal depth " +
                    $"bias, soft, rim and back lighting, the environment term's lighting, the greyscale palette, soft " +
                    $"depth, the Blood technique, partial lighting influence, the multilayer, sparkle and eye " +
                    $"parameters) are 'uncarried' rows; all three kinds raise a " +
                    $"{NifSkyrimShaderMaterial.UncarriedDiagnostic} diagnostic, and every stored value stays native " +
                    $"state. BSWaterShaderProperty is water (\"{NifModelCoverage.WaterReason}\"); BSSkyShaderProperty " +
                    $"is an untyped shade property.")),
            new ModelStaticAdmissionRule("skyrim-se-shaders",
                "BSLightingShaderProperty and BSEffectShaderProperty linked by drawable placed geometry at the Skyrim " +
                "SE key",
                string.Create(culture,
                    $"Typed with the skyrim-shaders rules (nif.xml gives both shaders and both flag words the Skyrim LE " +
                    $"fields at BS 100, and every retail SE shader tiles under them), each applied as Assumed: " +
                    $"SkyrimSE.exe has not been read, so the material's rules are 'assumptions' prefixed " +
                    $"\"{NifModelMaterialBuild.CarriedOverPrefix.TrimEnd()}\", the falloff provenance is Assumed, and one " +
                    $"{NifSkyrimShaderMaterial.CarriedOverDiagnostic} diagnostic per shader block says so.")),
            new ModelStaticAdmissionRule("scene-graph-fallout4",
                string.Create(culture,
                    $"NIF {supportedVersion}, user version {NifModelProbe.SkyrimLeUserVersion}, BS " +
                    $"{NifModelProbe.Fallout4BsVersion}, little-endian, with scene roots (Fallout 4, cut-2 package K6; " +
                    $"the .nif, .btr and .bto files of its archives)"),
                string.Create(culture,
                    $"Supported, through the same scene pipeline as the Skyrim keys, with the same property links. The " +
                    $"schema decoder never stores a field nif.xml marks abstract (the shaders' 'Material', which stands " +
                    $"for the .bgsm or .bgem file) and compares a float field with #FLT_MAX# and #FLT_INF# as a float " +
                    $"(Backlight Power), both since K6. BSTriShape, BSSubIndexTriShape and BSMeshLODTriShape are typed " +
                    $"from their own BSVertexData: positions are half floats widened exactly unless the descriptor's " +
                    $"Full_Precision bit selects float32 (measured against every shape's Bounding Sphere); normals, " +
                    $"tangents and the bitangent's Y and Z are bytes mapped b / 127.5 - 1 (nif.xml, Assumed); the stored " +
                    $"Bitangent is the typed tangent and the Tangent its handedness (measured); texture coordinates half " +
                    $"floats; colors bytes / 255. A shape whose Data Size is 0 (the precombined meshes, whose geometry " +
                    $"the NIF does not store) is \"{NifModelCoverage.EmptyGeometryReason}\". BSSubIndexTriShape segments " +
                    $"and BSMeshLODTriShape LOD sizes stay native (the whole stored triangle list is carried; the game " +
                    $"draws a BSMeshLODTriShape's stored triangle list up to the sum of the three sizes, Read, " +
                    $"with a {NifModelGeometryReader.LodShapeDiagnostic} diagnostic). A shape's Skin names a " +
                    $"BSSkin::Instance: joints are its Bones, inverse binds its BSSkin::BoneData transforms composed as " +
                    $"an NiSkinData Skin Transform (measured), influences the vertex data's four half-float Bone Weights " +
                    $"and byte Bone Indices (stride 4, a zero-weight lane padded with joint 0); the Scales and bone " +
                    $"bounds stay native. A .kf stream at this key is declined ({NifModelProbe.LaterCutTwoCategory}: " +
                    $"none ships).")),
            new ModelStaticAdmissionRule("fallout4-shaders",
                "BSLightingShaderProperty and BSEffectShaderProperty linked by drawable placed geometry at the Fallout 4 " +
                "key",
                string.Create(culture,
                    $"The lighting material precedence is Read (FO4-MATERIALS: Fallout4.exe 1.10.155 with its PDB, " +
                    $"confirmed in 1.11.240; docs/formats/fallout4-bslighting-materials-20261029.md), each rule a " +
                    $"material 'assumption' prefixed \"{NifFallout4ShaderMaterial.ReadPrefix.TrimEnd()}\": a non-empty " +
                    $"lighting Name binds the material through PrepareName (no extension test); when it resolves and " +
                    $"BMT's BgsmMaterial parses it, the file's WHOLE texture set replaces the block's (an empty slot takes " +
                    $"the engine default: White for smooth/spec, EyeCubeMap for the cube), its Alpha replaces the block's " +
                    $"opacity, its alpha block creates, edits or removes the NiAlphaProperty, and its two-sided byte, " +
                    $"specular switch, decal and Environment_Mapping (file byte 57) replace the block's bits. A lighting " +
                    $"shader's alpha test, with no file or a version-2 lighting file, compares GreaterEqual " +
                    $"against the shaders' float " +
                    $"threshold f32(f32(T x 0x3B808081) + 0x3B80802C) (plus 0x3B808081 when T is 4), whatever the stored " +
                    $"function. The lighting equation (smoothness x _s.G, mask x _s.R, the light and environment terms) " +
                    $"has no Shared carrier. The rest is typed with Assumed rules (Fallout4.exe has not been read for " +
                    $"them; each a material 'assumption' prefixed \"{NifFallout4ShaderMaterial.AssumedPrefix.TrimEnd()}\", " +
                    $"one {NifFallout4ShaderMaterial.AssumedDiagnostic} diagnostic per block): an effect shader's .bgem " +
                    $"supplies the texture paths, the alpha block (test compared Greater), the two-sided flag (OR'd with " +
                    $"Double_Sided), the UV transform and tile flags and the base color, falloff and lighting switch, " +
                    $"taken as stored (BMT's renderer precedence); otherwise the block's own values, with a " +
                    $"{NifFallout4ShaderMaterial.MaterialFileDiagnostic} diagnostic when a named file was not read. " +
                    $"Lighting textures: diffuse BaseColor, normal Normal (green down, Assumed; a model-space map, " +
                    $"F4SF1 12 or the material file's byte, is an omitted layer: Fallout4.exe decodes it in object space, " +
                    $"which Shared does not declare), glow Glow when the emission is on, cube map Environment when " +
                    $"Environment_Mapping is on, smooth/spec Specular (red) when the specular is on; the palette, wrinkle " +
                    $"and inner-layer maps are omitted layers. Effect textures: base BaseColor, normal Normal, cube map " +
                    $"Environment, mask EnvironmentMask. Depth from ZBuffer_Test and ZBuffer_Write (Assumed); without a " +
                    $"lighting material file no culling with Double_Sided. Vertex colors from Vertex_Colors. Smoothness, " +
                    $"the grayscale palette, the decal bias (its engine value is not read), refraction, the root " +
                    $"material, hair and skin tints, the environment term, the backlight, the subsurface rolloff and the " +
                    $"soft effect are 'uncarried' rows ({NifFallout4ShaderMaterial.UncarriedDiagnostic}); " +
                    $"BSWaterShaderProperty " +
                    $"is water and BSSkyShaderProperty an untyped shade property, as at the Skyrim keys.")),
            new ModelStaticAdmissionRule("scene-graph-fallout76",
                string.Create(culture,
                    $"NIF {supportedVersion}, user version {NifModelProbe.SkyrimLeUserVersion}, BS " +
                    $"{NifModelProbe.Fallout76BsVersion}, little-endian, with scene roots (Fallout 76, cut-2 package " +
                    $"K7; the .nif and .bto files of its archives)"),
                string.Create(culture,
                    $"Supported, through the Fallout 4 scene pipeline with nif.xml's BS 155 differences. The stream " +
                    $"header stores a uint Unknown Int where earlier keys store the Process Script string (a native " +
                    $"header fact). BSTriShape and BSSubIndexTriShape store a Bounding Box (center and half-extents, a " +
                    $"native fact) after the Bounding Sphere and are typed from the same BSVertexData as at BS 130 (half " +
                    $"floats unless Full_Precision, measured against both bounds on every retail shape); a shape whose " +
                    $"Data Size is 0 is \"{NifModelCoverage.EmptyGeometryReason}\"; a Skin names a BSSkin::Instance, " +
                    $"typed as at BS 130. The schema decoder evaluates nif.xml's '$Name' in strict expressions since K7 " +
                    $"(true when the Name field holds a non-empty string; measured against 'the index is set', 'always' " +
                    $"and 'never' on every retail shader, and Assumed for a Name that is not a material path, which no " +
                    $"retail shader stores), so a shader stores its data exactly when its Name holds no string. A " +
                    $"BSDistantObjectInstancedNode in a named .bto expands its resource-ID companions into shared " +
                    $"model geometry at the measured world transforms, within the per-read resource, placement and " +
                    $"byte limits. Missing or ambiguous meshes are reported with skipped-instance counts; nested " +
                    $"instance resources and budget exhaustion refuse the read. The texture " +
                    $"arrays and unknown per-instance fields remain native; the companion meshes retain their own " +
                    $"material definitions, so this is partial material support rather than complete LOD parity. " +
                    $"A .kf stream at " +
                    $"this key is declined ({NifModelProbe.LaterCutTwoCategory}: none ships; the animations are Havok " +
                    $".hkx files).")),
            new ModelStaticAdmissionRule("fallout76-shaders",
                "BSLightingShaderProperty and BSEffectShaderProperty linked by drawable placed geometry at the Fallout 76 " +
                "key",
                string.Create(culture,
                    $"Typed with Assumed rules (Fallout76.exe has not been read; every rule is a material 'assumption' " +
                    $"prefixed \"{NifFallout76ShaderMaterial.AssumedPrefix.TrimEnd()}\", one " +
                    $"{NifFallout76ShaderMaterial.AssumedDiagnostic} diagnostic per block). A shader whose Name holds a " +
                    $"string stores no data: the .bgsm or .bgem the Name names, when it resolves through the companion " +
                    $"resolver and BMT's BgsmMaterial parses it, supplies the texture paths, the alpha block, the z-test " +
                    $"and z-write bytes, the two-sided flag, the UV transform and tile flags, and the lighting opacity, " +
                    $"specular and emission or the effect base color, falloff and lighting switch, taken as stored; " +
                    $"otherwise the material declares nothing from the block, with a " +
                    $"{NifFallout76ShaderMaterial.MaterialFileDiagnostic} diagnostic. Material-file lighting textures " +
                    $"(BMT's renderer): diffuse BaseColor, normal Normal (green down; omitted when the file's model-space " +
                    $"byte is set), glow Glow when the emission is on (the glowmap byte where the file's own layout puts " +
                    $"it, which a terrain material keeps 36 bytes before the end), reflectance Specular (red) when the " +
                    $"specular is on; the palette, wrinkle and lighting maps are omitted layers. A shader whose Name holds " +
                    $"no string stores its data, which the material takes: the BSShaderCRC32 flag lists decide depth " +
                    $"(ZBUFFER_TEST, ZBUFFER_WRITE), culling (TWO_SIDED), vertex colors (VERTEXCOLORS, VERTEX_ALPHA), " +
                    $"emission (EMIT_ENABLED), the effect's falloff (FALLOFF) and lighting (EFFECT_LIGHTING); the texture " +
                    $"set's slots take the roles measured against the retail texture names " +
                    $"({NifFallout76ShaderMaterial.TextureSetSlotRoles}); a model-space normal map (MODELSPACENORMALS) " +
                    $"is an omitted layer as at the earlier keys. Smoothness, the greyscale palette, the decal bias, " +
                    $"refraction, the root material, the shader-type fields, the texture arrays of the LOD objects, the " +
                    $"environment term and the soft effect are 'uncarried' rows " +
                    $"({NifFallout76ShaderMaterial.UncarriedDiagnostic}).")),
            new ModelStaticAdmissionRule("scene-graph-morrowind",
                "NIF 4.0.0.2 (NetImmerse), little-endian, with scene roots (Morrowind, cut-2 package K8; the .nif files " +
                "of Morrowind.bsa, Tribunal.bsa and Bloodmoon.bsa)",
                string.Create(culture,
                    $"Supported over the {NifModelProbe.MorrowindBlockTypes.Count} block types the retail scene graphs " +
                    $"use. The header stores only the version and Num Blocks; each block carries its own type name and no " +
                    $"size, so the decoder measures every block with its nif.xml fields (bool is 32-bit at this version " +
                    $"and strings are inline), each next type name starting exactly where the previous block's fields " +
                    $"end and the footer ending at EOF; a type outside the bound is declined before it is walked, and " +
                    $"every block then decodes strictly. NiTriShape geometry (the UV set count is the Data Flags' low six " +
                    $"bits), NiSkinInstance and NiSkinData skins (vertex weights are always stored before 4.2.1.0), " +
                    $"NiGeomMorpherController morph targets and the properties are typed as at the Oblivion keys. A " +
                    $"RootCollisionNode is a Collision node and the geometry under it Collision-purpose primitives " +
                    $"(Read: Morrowind.exe hides every collision root at attach). An NiBillboardNode's mode is its " +
                    $"Flags bits 5 and 6 " +
                    $"(nif.xml, before 10.1.0.0). Controllers that predate interpolators (before 10.1.0.104 an " +
                    $"NiKeyframeController, NiGeomMorpherController, NiAlphaController, NiVisController or " +
                    $"NiMaterialColorController links its key data directly) stay native " +
                    $"(\"{NifModelAnimationReasons.PreInterpolatorController}\"); NiUVController keeps cut 1b's " +
                    $"mapping. Particles, NiTextureEffect, NiCamera (\"{NifModelCoverage.CameraLegacyLayoutReason}\") " +
                    $"and extra data stay native. Declined ({NifModelProbe.LaterCutTwoCategory}): a .kf stream (an " +
                    $"NiSequenceStreamHelper root), an NiPixelData block (two textures stored as NIFs) and any other type " +
                    $"outside the bound.")),
            new ModelStaticAdmissionRule("morrowind-materials",
                "Properties and textures effective on drawable placed geometry at the 4.0.0.2 key",
                string.Create(culture,
                    $"Typed with the legacy NiTexturingProperty rules (Apply Mode; per-map clamp, filter and UV set; the " +
                    $"TexDesc PS2 and Unknown Short fields stay native) and the rules MW-K8 read from Morrowind.exe: " +
                    $"{NifModelTextureSource.MorrowindDdsRule}; {NifZBufferPropertyView.UnstoredFunctionRule}; " +
                    $"{NifZBufferPropertyView.Tes3TestOffRule}; {NifModelMaterialReader.MorrowindSpecularRule}; " +
                    $"{NifModelMaterialReader.MorrowindVertexColorRule}; " +
                    $"{NifModelMaterialReader.MorrowindWorldVertexColorRule}. APPLY_HILIGHT is typed as a product with a " +
                    $"diagnostic, as at every legacy key. NiWireframeProperty, NiDitherProperty and NiShadeProperty have " +
                    $"no carrier and stay native facts.")),
            new ModelStaticAdmissionRule("scene-graph-oblivion-10x",
                "NIF 10.0.1.0 (user 0, BS 0), 10.0.1.2 (user 0, BS 1 or 3), 10.1.0.101 (user 10, BS 4), 10.1.0.106 " +
                "(user 10, BS 5) or 10.2.0.0 (user 10, BS 6, 7, 8, 9 or 11), little-endian, with scene roots (Oblivion's " +
                "Gamebryo 10.x meshes, cut-2 package K9; the 653 NIF-family entries of Oblivion - Meshes.bsa)",
                string.Create(culture,
                    $"Supported over each key's own header-type bound (the types of that key's retail scene graphs that " +
                    $"decode exactly), through the scene pipeline of the 20.0.0.x keys with every block strict: nodes, " +
                    $"NiTriShape and NiTriStrips geometry, skins, morph targets, properties, textures (the Oblivion _n.dds " +
                    $"companion included) and billboards. The header stores the block-type table but no Block Size array " +
                    $"or string table (strings are inline), so the decoder measures every block with its nif.xml fields, " +
                    $"each next block starting exactly where the previous block's fields end and the footer ending at EOF; " +
                    $"below 10.2.0.0 a 4-byte word (not in nif.xml) precedes every block and is recorded in the header row, " +
                    $"not interpreted. Field versions follow nif.xml: no Group ID before 10.1.0.114; no Keep and Compress " +
                    $"Flags, Has Triangles or texture transform before 10.1.0.0; no Has Points before 10.0.1.3; the Skin " +
                    $"Partition on NiSkinData through 10.1.0.0, kept native (\"{NifModelCoverage.PartitionNativeReason}\"); " +
                    $"the property Flags of NiMaterialProperty, NiStencilProperty and NiTexturingProperty through 10.0.1.2 " +
                    $"and the TexDesc PS2 fields kept native; a Billboard Mode field from 10.1.0.0. Animation is not " +
                    $"mapped: the managers, sequences and transform, morph and property controllers stay native " +
                    $"(\"{NifModelAnimationReasons.GamebryoTenAnimation}\"). Declined " +
                    $"({NifModelProbe.LaterCutTwoCategory}): a .kf stream (\"{NifModelProbe.OblivionTenKfReason}\") and " +
                    $"a scene graph with a type outside its key's bound (the six 10.0.1.x scene graphs with Havok " +
                    $"collision, whose 10.0.1.x Havok layout is not measured). Units: Oblivion inferred from the key " +
                    $"(Assumed), as at the 20.0.0.x keys.")),
            new ModelStaticAdmissionRule("scene-graph-starfield",
                string.Create(culture,
                    $"NIF {supportedVersion}, user version {NifModelProbe.SkyrimLeUserVersion}, BS " +
                    $"{string.Join(", ", NifModelProbe.StarfieldBsVersions)}, little-endian, with scene roots (Starfield, " +
                    $"cut-2 package K10; the .nif files of its archives)"),
                string.Create(culture,
                    $"Supported, through the user-12 scene pipeline with the same property links. The stream header " +
                    $"stores nif.xml's ExportDataSF Unknown Data in place of Max Filepath (a native header fact, its bytes " +
                    $"in hex). Every block is decoded from nif.xml (BSGeometry strictly; its four LOD slots are BSMeshArray " +
                    $"structs selected by the NiAVObject Flags bit 512). Nodes (NiNode, BSFaceGenNiNode, NiSwitchNode, " +
                    $"NiBillboardNode, BSBlastNode, BSOrderedNode, BSValueNode, BSWeakReferenceNode) are placed; a " +
                    $"BSWeakReferenceNode's references (meshes named by resource ID, with transforms and material " +
                    $"overrides) stay native and are not drawn ({NifStarfieldSceneFacts.WeakReferenceDiagnostic}). " +
                    $"NiCamera, lights, Havok (bhkNPCollisionObject, bhkPhysicsSystem, bhkRagdollSystem) and the extra data " +
                    $"(SkinAttach, BoneTranslations, BSConnectPoint, BSClothExtraData, the MaterialID NiIntegerExtraData) " +
                    $"take their usual rules. BS 174 (447 retail BSWeakReferenceNode files whose node holds 8 bytes nif.xml " +
                    $"does not describe) and the BS 170 editor primitives stay other version; a .kf stream at these keys " +
                    $"is declined (\"{NifModelProbe.StarfieldKfReason}\").")),
            new ModelStaticAdmissionRule("starfield-geometry",
                "BSGeometry placed in the hierarchy at a Starfield key, its shader and alpha properties and its BSSkin skin",
                string.Create(culture,
                    $"Typed from the external .mesh its LOD slot 0 names ({NifStarfieldGeometryData.MeshPathRule}; " +
                    $"{NifStarfieldGeometryData.DrawnSlotRule}), read through the companion resolver, decoded by the one " +
                    $".mesh decoder and built by the lone .mesh reader's builder: {NifStarfieldGeometryData.StreamsRule}. " +
                    $"Native only with the reason and a {NifStarfieldGeometryData.MeshDiagnostic} diagnostic: inline " +
                    $"BSMeshData (\"{NifStarfieldGeometryData.InlineMeshReason}\"), a .mesh that does not resolve or read " +
                    $"(\"{NifStarfieldGeometryData.MeshUnresolvedReason}\"), does not decode " +
                    $"(\"{NifStarfieldGeometryData.MeshUndecodedReason}\") or disagrees with the slot's counts " +
                    $"(\"{NifStarfieldGeometryData.MeshCountsReason}\"). Slots 1 to 3 stay native " +
                    $"({NifStarfieldGeometryData.LodSlotDiagnostic}). Materials: " +
                    $"{NifStarfieldShaderMaterial.PlaceholderRule}, one per distinct non-empty shader Name, else one per " +
                    $"shader block; the shader and NiAlphaProperty stay native " +
                    $"(\"{NifStarfieldShaderMaterial.ShaderReason}\"; " +
                    $"\"{NifStarfieldShaderMaterial.AlphaReason}\"; {NifStarfieldShaderMaterial.PlaceholderDiagnostic}). " +
                    $"Skins: \"{NifModelSkinReader.StarfieldSkinReason}\". " +
                    $"Every Starfield rule not read from Starfield.exe is Assumed.")),
            new ModelStaticAdmissionRule("later-cut-2-version",
                string.Create(culture,
                    $"NIF 20.0.0.4/20.0.0.5 outside the admitted identities (another user or BS version, big-endian order, a .kf stream with a " +
                    $"block type outside the {NifModelProbe.LegacyKfBlockTypes.Count} measured ones, which no shipped " +
                    $"Oblivion .kf has since cut-2 slice K2, or a scene graph with a block type outside the " +
                    $"key-specific header-type bound)"),
                string.Create(culture,
                    $"Unsupported with the reason {NifModelProbe.LaterCutTwoCategory}: the Oblivion-era layouts not yet " +
                    $"measured at this version are read from cut 2 as they are measured; the reason names the first " +
                    $"block type outside the bound. Both bounds are checked on the header's block table before any block " +
                    $"is decoded, so a type whose layout the measure walk cannot size is declined, never reported as " +
                    $"corrupt.")),
            new ModelStaticAdmissionRule("other-version",
                "Any other NIF version, user version or BS version",
                string.Create(culture,
                    $"Unsupported with the reason other version: outside the reader's keys ({supportedVersion}, user " +
                    $"{NifModelProbe.SupportedUserVersion}: BS {supportedBs} for a scene graph, BS {streamBs} for a .kf " +
                    $"animation stream; and little-endian 20.0.0.4 at user 10 or 11, BS 11: a .kf animation stream or a " +
                    $"scene graph over its bounded block types; 20.0.0.5, user 11, BS 11, little-endian scene graphs; " +
                    $"20.2.0.7, user 12, BS 83, BS 100, BS 130, BS 155 and BS 172, 173 and 175, little-endian (Skyrim " +
                    $"LE, Skyrim SE, Fallout 4, Fallout 76 and Starfield) scene graphs; NetImmerse 4.0.0.2, little-endian " +
                    $"(Morrowind) scene graphs over their bounded block types; Gamebryo 10.0.1.0 to 10.2.0.0, " +
                    $"little-endian (Oblivion) " +
                    $"scene graphs at the ten keys of the scene-graph-oblivion-10x rule over their bounded block " +
                    $"types).")),
            new ModelStaticAdmissionRule("root-type",
                "A footer root that is not an NiAVObject, when no root is an animation sequence",
                "The read fails as invalid data."),
            new ModelStaticAdmissionRule("budgets",
                string.Create(culture,
                    $"More than {NifModelReader.MaximumSourceBytes} source bytes, more than " +
                    $"{NifModelReader.MaximumBlocks} blocks, or more native-state rows (header, blocks, primitives, " +
                    $"materials, images, skins, one per clip, a .kf's skeleton row and one per camera) than the " +
                    $"{ModelDocument.MaximumNativeStates} a document allows"),
                "Not supported: refused before the allocation it would need, or as soon as the row count is known."),
            new ModelStaticAdmissionRule("corrupt-input",
                "A header, block layout or footer inconsistent with the file, or a strictly decoded block (NiNode " +
                "subclasses, the placed geometry types, their geometry data, NiMorphData and " +
                "BSPackedAdditionalGeometryData, and every block of a 20.0.0.4, Gamebryo 10.x or 4.0.0.2 scene graph) " +
                "that does not decode exactly, or a 4.0.0.2 or Gamebryo 10.x stream whose blocks cannot be measured",
                "The read fails as invalid data; nothing is fabricated."),
            new ModelStaticAdmissionRule("partial-decode",
                "Any other block that decodes only partially",
                string.Create(culture,
                    $"Kept as native state with a {NifModelReader.DecodeIncompleteDiagnostic} diagnostic. A property, " +
                    $"texture or skin block that the reader types must still decode exactly.")),
            new ModelStaticAdmissionRule("geometry",
                "NiTriShape, BSSegmentedTriShape and NiTriStrips placed in the hierarchy",
                "Typed: stored positions, normals, colors, texture coordinates, triangles (strips triangulated with " +
                "parity) and morph targets. Repeated-index triangles are dropped and counted. The stored tangent " +
                "frame becomes glTF-defined tangents: xyz is the stored Bitangents array, raw (it runs along +dP/du; " +
                "nif.xml's Tangents runs along +dP/dv), and w = sign(dot(cross(N, Bitangents), -Tangents)) per vertex; " +
                "both arrays stay native state under their nif.xml names. A geometry without a " +
                string.Create(culture,
                    $"vertex or triangle is native only (\"{NifModelCoverage.EmptyGeometryReason}\") and its node stays " +
                    $"placed.")),
            new ModelStaticAdmissionRule("packed-geometry",
                string.Create(culture,
                    $"Geometry whose data names a {NifModelGeometryReader.PackedAdditionalDataType} (the X360 and PS3 " +
                    $"packed streams)"),
                string.Create(culture,
                    $"Typed when the block's ordered (Type, Unit Size, Block Offset) list and stride match one of the " +
                    $"six measured layouts (L1 static with colors, L2 static, L3 skinned, L4 skinned with colors, L5 " +
                    $"and L6 interface with float normals): positions, normals, UV set 0 and the tangent frame as " +
                    $"exactly widened halves or copied floats, read in the byte order the header declares (big-" +
                    $"endian on the Fallout consoles, little-endian on the Oblivion Xbox 360 final; the fourth " +
                    $"half of each half4 channel is a constant 1.0, recorded, never the bitangent sign; the " +
                    $"lower-offset Bitangent channel is the tangent xyz and the Tangent channel enters only w, " +
                    $"exactly as the PC arrays), colors as bytes / 255 in the platform's " +
                    $"byte order (a little-endian file's in the measured X360 order, whatever --platform says), " +
                    $"triangles from the data block (static: packed vertex i is shape vertex i) or from the " +
                    $"NiSkinPartition offset per partition (skinned: the vertex domain is the concatenated vertex maps, " +
                    $"stated by point indices, never welded). L6's color byte order is inferred from L1 and L4 (every " +
                    $"retail L6 vertex is white), so its colors carry Assumed provenance and a " +
                    $"{NifPackedGeometryReader.ColorOrderInferredDiagnostic} diagnostic. Native only, with the " +
                    $"reason: an unknown stream table (\"{NifModelCoverage.PackedLayoutUnknownReason}\"; nothing is " +
                    $"guessed from a vector length), an empty, absent or count-inconsistent payload, or a shape " +
                    $"vertex repeated across partitions with differing positions " +
                    $"(\"{NifModelCoverage.PackedPayloadReason}\"), a skinned shape on a weightless layout " +
                    $"(\"{NifModelCoverage.PackedSkinnedStaticLayoutReason}\"), a skinned layout of a little-endian " +
                    $"file (\"{NifModelCoverage.PackedLittleEndianSkinnedReason}\"), or zero declared vertices " +
                    $"(\"{NifModelCoverage.EmptyGeometryReason}\", as inline). The layout id, stride, platform, " +
                    $"fourth-half census, sentinel and slot-3 counts and the color-order-sensitive vertex count are " +
                    $"native state.")),
            new ModelStaticAdmissionRule("additional-geometry",
                "Geometry data naming an NiAdditionalGeometryData (PC landscape LOD)",
                string.Create(culture,
                    $"The inline streams are typed; the additional block is native only " +
                    $"(\"{NifModelCoverage.AdditionalGeometryReason}\").")),
            new ModelStaticAdmissionRule("skin",
                "NiSkinInstance, BSDismemberSkinInstance, NiSkinData and NiSkinPartition on placed geometry",
                string.Create(culture,
                    $"Typed: one skin per skinned shape, its bones as joints (Joint role) under the skeleton root, " +
                    $"inverse binds exactly S*R^T*T per bone (never orthonormalized) and influences as authored in " +
                    $"NiSkinData (padded to the widest vertex, never normalized), else from the partitions. The overall " +
                    $"skin transform stays native state with a diagnostic when it is not the identity. Dismember body " +
                    $"parts become face streams when the partitions reproduce the triangles exactly. Not typed, with a " +
                    $"reason: no vertex weights anywhere (\"{NifModelCoverage.SkinNoInfluencesReason}\"), a null or " +
                    $"unplaced bone (\"{NifModelCoverage.SkinUnplacedBoneReason}\"), too many influences per vertex " +
                    $"(\"{NifModelCoverage.SkinStrideReason}\"), non-finite " +
                    $"values (\"{NifModelCoverage.SkinNonFiniteReason}\"), joints under several roots " +
                    $"(\"{NifModelCoverage.SkinRootsReason}\"), and the skin blocks of packed geometry that was not " +
                    $"typed (its packed reason). Packed console skins (layouts L3 and L4) take their influences from " +
                    $"the packed weight and bone-index channels: stride 4 in packed order, slot k = the owning " +
                    $"partition's bone list at byte 3 - k, a slot-3 weight of exactly 1.0 beside three weights summing " +
                    $"to 1 read as the sentinel 0, never renormalized; the console NiSkinData stores no weights and is " +
                    $"not used. An ambiguous bone fails the read; a palette that repeats a bone follows the " +
                    $"skin-repeated-bones rule.")),
            new ModelStaticAdmissionRule("skin-repeated-bones",
                "A skin palette that names one bone block in several slots (cut-2 package K5)",
                string.Create(culture,
                    $"Typed. Slots are grouped by (bone block, NiSkinData Skin Transform bits). A slot bit-identical to " +
                    $"an earlier slot of the same bone merges into that joint, a vertex's weights on one joint summed " +
                    $"(exact; {NifModelSkinReader.MergedRepeatedJointsDiagnostic}). A slot with a different Skin " +
                    $"Transform becomes a proxy joint: a Helper node appended to the document, a child of the bone's " +
                    $"occurrence with the identity local transform and that slot's inverse bind, so skinning is " +
                    $"Gamebryo's bone world times the slot's Skin Transform at every pose " +
                    $"({NifModelSkinReader.ProxyJointsDiagnostic}; the node is named bone" +
                    $"{NifModelSkinReader.ProxyNameSlotSeparator}slot and recorded with its bone, slot and partitions " +
                    $"in the skin's native facts). Evidence: Measured on the Skyrim SE archives (79 skins in 60 tree " +
                    $"files; 241 of 453 repeated slots bit-identical, the other 212 different from the bone's first " +
                    $"slot by a translation alone, one bind per partition). Nothing but identity Helper nodes is added.")),
            new ModelStaticAdmissionRule("billboard-switch-lod",
                "NiBillboardNode, NiSwitchNode, NiLODNode and hidden nodes",
                string.Create(culture,
                    $"Typed: billboard modes 0-5 and 9 become an aim with Front, Up and Roll left unknown (the NIF " +
                    $"convention is not established); any other mode keeps its raw value with no aim and a diagnostic. " +
                    $"A switch is one exclusive group of layer sets, one per child ordinal, with the stored child on " +
                    $"(null children keep their ordinals); " +
                    $"an LOD node puts its finest level on and keeps its ranges native " +
                    $"(\"{NifModelCoverage.LodDataReason}\"); a hidden node is in a default-off set.")),
            new ModelStaticAdmissionRule("other-node",
                "Any other NiNode subclass",
                string.Create(culture, $"Native only (\"{NifModelCoverage.OtherNodeReason}\").")),
            new ModelStaticAdmissionRule("havok",
                "bhk* blocks and hkPackedNiTriStripsData",
                string.Create(culture, $"Native only (\"{NifModelCoverage.HavokReason}\").")),
            new ModelStaticAdmissionRule("animation",
                "Controllers, interpolators, sequences, object palettes, keyframe data and other animation data inside " +
                "a mesh",
                string.Create(culture,
                    $"Typed into clips: one per NiControllerSequence in its manager's list order, then one " +
                    $"\"{NifModelAnimationReader.ControllersClipName}\" clip for the active, free-running transform, morph, " +
                    $"property and visibility controllers, each with its clock, events and source policy and a " +
                    $"{NifModelAnimationNativeState.Kind} native row. Transform channels (quaternion, Euler, and TBC or " +
                    $"QUADRATIC rotations as Gamebryo Squad under the platform's policy), morph weights where the mesh " +
                    $"carries the typed targets (\"{NifModelAnimationReasons.MorphTargetsNotTyped}\" otherwise), and " +
                    $"material, texture-transform, UV and visibility tracks where a typed material or node is the target. " +
                    $"A block or channel outside the Shared vocabulary stays native with its plan 2.1 reason (for example " +
                    $"\"{NifModelAnimationCoverage.RefractionReason}\" or " +
                    $"\"{NifModelAnimationReasons.BlendState}\"), and a {NifModelAnimationDiagnostics.NativeBlocksDiagnostic} " +
                    $"diagnostic summarizes them. An object palette that names an otherwise unnamed node, or binds a " +
                    $"target, is Typed.")),
            new ModelStaticAdmissionRule("cameras",
                "NiCamera blocks placed in the hierarchy, and BSFrustumFOVController",
                string.Create(culture,
                    $"Typed (cut 2): one Shared camera per placed NiCamera in block order, placed by every occurrence of " +
                    $"its own node. ReverseEngineered from the FNV PC 1.4.0.525 runtime image (two independent reads that " +
                    $"agree; X360 MemDebug PDB names agree): Frustum Left, Right, Top and Bottom are signed extents at " +
                    $"unit distance along the view direction and Near and Far distances (NiDX9Renderer::Do_SetCameraData " +
                    $"0xE6C780, NiCamera::WorldToCameraMatrix 0xA70BA0), so a perspective camera has yfov = " +
                    $"2 atan((T - B) / 2), aspectRatio = (R - L) / (T - B), znear = N, zfar = F, and an orthographic one " +
                    $"(Use Orthographic Projection not zero) xmag = (R - L) / 2, ymag = (T - B) / 2; an NiCamera looks " +
                    $"along local +X with +Y up and +Z right (NiCamera::GetViewerStrings 0xA71920, NiMatrix3::GetCol " +
                    $"0x439F50), so the camera node's rotation R becomes R P, P = R_y(-90 deg), declared by the node's " +
                    $"rest-pose provenance. Every stored camera field stays in a {NifModelCameraReader.Kind} row. An " +
                    $"off-center frustum keeps its extents and drops the lens shift, reported " +
                    $"({NifModelCameraReader.LensShiftDiagnostic}, Degraded with the exact offset); a viewport that is " +
                    $"not the full window, a LOD Adjust that is not 1 or a Scene link is reported " +
                    $"({NifModelCameraReader.NativeFieldsDiagnostic}, Metadata). Native only, with the reason and a " +
                    $"{NifModelCameraReader.RefusedDiagnostic} diagnostic: a non-zero screen-polygon or screen-texture " +
                    $"count (\"{NifModelCoverage.CameraScreenLinksReason}\"), a camera block that did not decode " +
                    $"exactly (\"{NifModelCoverage.CameraDecodeReason}\"), a frustum outside the lens domain " +
                    $"(\"{NifModelCoverage.CameraLensReason}\"), a node whose rotation a clip drives " +
                    $"(\"{NifModelCoverage.CameraAnimatedFrameReason}\") and a skin joint " +
                    $"(\"{NifModelCoverage.CameraJointReason}\"). A BSFrustumFOVController and the interpolators and " +
                    $"key data only it reaches are native only (\"{NifModelCoverage.CameraFovReason}\"), with a " +
                    $"{NifModelCameraReader.FieldOfViewDiagnostic} diagnostic naming the dropped animation; the engine " +
                    $"sets Left = -v, Right = v, Top = 0.75 v, Bottom = -0.75 v from its value v " +
                    $"(BSFrustumFOVController::Update 0xA42DC0).")),
            new ModelStaticAdmissionRule("particles-lights",
                "Particle systems and their modifiers, and lights",
                string.Create(culture,
                    $"Native only (\"{NifModelCoverage.ParticleNodeReason}\", \"{NifModelCoverage.ParticleReason}\", " +
                    $"\"{NifModelCoverage.CameraLightReason}\").")),
            new ModelStaticAdmissionRule("other-native",
                "Water shading, NiFogProperty, NiPixelData, multibound data, furniture markers, extra data and any " +
                "other block type",
                string.Create(culture,
                    $"Native only with a named reason (\"{NifModelCoverage.WaterReason}\", " +
                    $"\"{NifModelCoverage.NoVocabularyReason}\", \"{NifModelCoverage.PixelDataReason}\", " +
                    $"\"{NifModelCoverage.MultiBoundReason}\", \"{NifModelCoverage.MarkerReason}\", " +
                    $"\"{NifModelCoverage.ExtraDataReason}\", \"{NifModelCoverage.FallbackReason}\").")),
            new ModelStaticAdmissionRule("unreachable",
                "A block that no footer root reaches, or an NiAVObject reached only outside the Children hierarchy",
                string.Create(culture,
                    $"Native only (\"{NifModelCoverage.UnreachableReason}\" or " +
                    $"\"{NifModelCoverage.OutsideHierarchyReason}\").")),
            new ModelStaticAdmissionRule("materials",
                "Properties inherited by drawable placed geometry: alpha, stencil, z-buffer, vertex color, material, " +
                "the Bethesda shader properties and NiTexturingProperty",
                "Typed into one material per placement, with the render state, the texture layers and the source " +
                string.Create(culture,
                    $"scalars; a property no drawable placement inherits is native only " +
                    $"(\"{NifModelCoverage.UninheritedPropertyReason}\"). With a typed Bethesda shader and no " +
                    $"NiVertexColorProperty, vertex colors modulate ambient and diffuse and vertex alpha is opacity " +
                    $"(TallGrass: a wind weight), whatever SF2 bit 5 says (Assumed; BMT's renderer policy); with " +
                    $"neither, the material declares no vertex-color use.")),
            new ModelStaticAdmissionRule("textures",
                "A texture-set slot or NiSourceTexture path bound by a typed material",
                "Resolved through the data roots (--data-root, else the nearest ancestor of the input holding a " +
                "textures folder; loose files over archives; a missing .dds falls back to .ddx), else by basename " +
                "within the input's own source. Each authored string is one image named by it, deduplicated by " +
                "SHA-256. A missing or ambiguous path is a missing image with its reason and a " +
                string.Create(culture,
                    $"{NifModelTextureSource.MissingDiagnostic} diagnostic; an unbound texture block is native only " +
                    $"(\"{NifModelCoverage.UnboundTextureReason}\").")),
            new ModelStaticAdmissionRule("dds",
                "A DDS companion",
                "The original bytes are kept. The descriptor comes from Shared's DDS inspection (header, extent and " +
                "the BC1 selector scan, never a pixel decode), or from BMT's minimal header when the inspection " +
                string.Create(culture,
                    $"refuses the surface ({NifModelTextureSource.DdsHeaderDiagnostic}). BC5 declares an Assumed " +
                    $"positive-hemisphere Z reconstruction.")),
            new ModelStaticAdmissionRule("ddx-gate",
                "An Xbox 360 DDX companion",
                string.Create(culture,
                    $"The original bytes are kept. Unreadable header: no descriptor " +
                    $"({NifModelTextureSource.DdxHeaderDiagnostic}). The DDXConv relayout throws or exceeds the " +
                    $"companion budget: the original only ({NifModelTextureSource.DdxRelayoutDiagnostic}). The gate " +
                    $"passes (the untile is a permutation; no truncated reads, padded bytes, dropped trailing blocks, " +
                    $"atlas fallbacks or inferred mip-tail blocks; format byte {ddxFormats}; Shared's DDS inspection " +
                    $"admits the output; its extent and trimmed mip count equal the header's): a DDS standard payload " +
                    $"(\"{NifModelTextureSource.RelayoutNote}\"). The gate fails: a " +
                    $"{NifModelTextureSource.DdxRecoveryRecipe} derivation naming every failed check " +
                    $"({NifModelTextureSource.DdxGateDiagnostic}).")),
            new ModelStaticAdmissionRule("xbox-specular",
                "A normal-map slot whose file resolved to a DDX and whose path follows the _n convention",
                "The _s specular companion is resolved as its own image (origin PlatformCompanion) when present; BC5 " +
                "and BC4 are never merged."),
            new ModelStaticAdmissionRule("oblivion-companions",
                "An old-layout Base map at an admitted Oblivion-era key, without an explicit non-Oblivion game",
                "The optional authored-path _n.dds sibling becomes a separate PlatformCompanion image and Normal " +
                "layer with the same sampler, UV set and transform (engine convention, Assumed). Equal diffuse " +
                "contents do not merge distinct sibling lookups. Static opaque ordinary Base-only materials may " +
                "bind its alpha as specular only with positive non-BC1 RGBA DDS evidence; other cases keep their " +
                "source scalars and native behavior facts. No companion pixels are generated or merged."),
            new ModelStaticAdmissionRule("pixel-free-inspection",
                "Inspection (mesh info, mesh validate)",
                "Reads exactly what conversion reads and decodes no pixel: image work is header inspection, the BC1 " +
                "selector scan and the DDX block relayout. Writer fidelity that needs pixels is resolved only by mesh " +
                "fidelity, through the writer's own preparation.")
        ];
    }
}
