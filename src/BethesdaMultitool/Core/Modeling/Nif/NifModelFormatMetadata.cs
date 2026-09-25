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
///         because those constants are retired when their slices land; update the two rules with them.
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
    public const string DisplayName = "Gamebryo NIF (cut 1a: 20.2.0.7, user 11, BS 14, 21, 26, 32 and 34)";

    /// <summary>The immutable description the reader returns as its format metadata.</summary>
    public static ModelSourceFormatMetadata Description { get; } = Create();

    /// <summary>
    ///     The supported variants: one per supported BS version and byte order, spelled exactly as the probe's evidence
    ///     (<see cref="NifModelProbe.Describe" />), for example <c>NIF 20.2.0.7, user 11, BS 34, little-endian</c>.
    /// </summary>
    public static IReadOnlyList<string> Variants()
    {
        var variants = new List<string>(NifModelProbe.SupportedBsVersions.Count * 2);
        foreach (var bs in NifModelProbe.SupportedBsVersions)
        {
            variants.Add(NifModelProbe.Describe(NifModelProbe.SupportedVersion, NifModelProbe.SupportedUserVersion, bs,
                false));
            variants.Add(NifModelProbe.Describe(NifModelProbe.SupportedVersion, NifModelProbe.SupportedUserVersion, bs,
                true));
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
            $"profiles. Omitted or auto, the game is not established and FNV's value is used as Assumed " +
            $"({NifModelUnits.AssumedGameEvidence}). Any other value is refused, never replaced by a default. The " +
            $"basis is +Z up, +Y forward, right-handed (Assumed) and is not normalized by the reader. The " +
            $"{BethesdaModelRegistration.PlatformOption} option (the CLI's --platform: {NifPackedPlatformOption.X360Value} " +
            $"or {NifPackedPlatformOption.Ps3Value}) names the console a big-endian file was shipped for; it selects only " +
            $"the byte order of packed vertex colors ({NifPackedPlatformOption.X360ColorByteOrder} on X360, " +
            $"{NifPackedPlatformOption.Ps3ColorByteOrder} on PS3, measured 2026-09-24 on L1 and L4; L6's order is " +
            $"inferred from them, every retail L6 vertex being white, and its colors carry Assumed provenance with a " +
            $"{NifPackedGeometryReader.ColorOrderInferredDiagnostic} diagnostic under either platform). Omitted, X360 " +
            $"is assumed and every packed color stream typed into a primitive gets a " +
            $"{NifPackedGeometryReader.PlatformAssumedDiagnostic} diagnostic.");
    }

    /// <summary>The ordered admission rules.</summary>
    private static ModelStaticAdmissionRule[] Rules()
    {
        var culture = CultureInfo.InvariantCulture;
        var supportedBs = string.Join(", ", NifModelProbe.SupportedBsVersions);
        var deferredBs = string.Join(", ", NifModelProbe.LaterCutOneBBsVersions);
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
                    $"little- or big-endian, whose root is not an animation sequence"),
                "Supported. The probe is Confirmed when the whole header lies inside the 64 KiB probe prefix and " +
                "Tentative otherwise; a truncated or malformed header stays Supported so that the read reports the " +
                "exact corruption."),
            new ModelStaticAdmissionRule("later-cut-1b-stream",
                string.Create(culture,
                    $"NIF {supportedVersion}, user version {NifModelProbe.SupportedUserVersion}, BS {deferredBs}"),
                "Unsupported with the reason later-cut(1b): these streams are read from cut 1b (animation)."),
            new ModelStaticAdmissionRule("later-cut-2-version",
                "NIF 20.0.0.4, any user or BS version",
                "Unsupported with the reason later-cut(2): the Oblivion-era meshes and the FNV 20.0.0.4 .kf files are " +
                "read from cut 2."),
            new ModelStaticAdmissionRule("other-version",
                "Any other NIF version, user version or BS version",
                string.Create(culture,
                    $"Unsupported with the reason other version: outside the cut-1a key ({supportedVersion}, user " +
                    $"{NifModelProbe.SupportedUserVersion}, BS {supportedBs}).")),
            new ModelStaticAdmissionRule("kf-root",
                "A footer root that is an NiSequence, such as NiControllerSequence (block 0 stands in when the footer " +
                "lies beyond the probe prefix)",
                "Unsupported with the reason later-cut(1b): a .kf animation stream is recognized but read from cut 1b. " +
                "The read refuses it as well."),
            new ModelStaticAdmissionRule("root-type",
                "A footer root that is not an NiAVObject",
                "The read fails as invalid data."),
            new ModelStaticAdmissionRule("budgets",
                string.Create(culture,
                    $"More than {NifModelReader.MaximumSourceBytes} source bytes, more than " +
                    $"{NifModelReader.MaximumBlocks} blocks, or more native-state rows (header, blocks, primitives, " +
                    $"materials, images and skins) than the {ModelDocument.MaximumNativeStates} a document allows"),
                "Not supported: refused before the allocation it would need, or as soon as the row count is known."),
            new ModelStaticAdmissionRule("corrupt-input",
                "A header, block layout or footer inconsistent with the file, or a strictly decoded block (NiNode " +
                "subclasses, the placed geometry types, their geometry data, NiMorphData and " +
                "BSPackedAdditionalGeometryData) that does not decode exactly",
                "The read fails as invalid data; nothing is fabricated."),
            new ModelStaticAdmissionRule("partial-decode",
                "Any other block that decodes only partially",
                string.Create(culture,
                    $"Kept as native state with a {NifModelReader.DecodeIncompleteDiagnostic} diagnostic. A property, " +
                    $"texture or skin block that the reader types must still decode exactly.")),
            new ModelStaticAdmissionRule("geometry",
                "NiTriShape, BSSegmentedTriShape and NiTriStrips placed in the hierarchy",
                "Typed: stored positions, normals, colors, texture coordinates, triangles (strips triangulated with " +
                "parity) and morph targets. Repeated-index triangles are dropped and counted. A geometry without a " +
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
                    $"exactly widened big-endian halves or copied floats (the fourth half of each half4 channel is a " +
                    $"constant 1.0, recorded, never the bitangent sign), colors as bytes / 255 in the platform's " +
                    $"byte order, triangles from the data block (static: packed vertex i is shape vertex i) or from the " +
                    $"NiSkinPartition offset per partition (skinned: the vertex domain is the concatenated vertex maps, " +
                    $"stated by point indices, never welded). L6's color byte order is inferred from L1 and L4 (every " +
                    $"retail L6 vertex is white), so its colors carry Assumed provenance and a " +
                    $"{NifPackedGeometryReader.ColorOrderInferredDiagnostic} diagnostic. Native only, with the " +
                    $"reason: an unknown stream table (\"{NifModelCoverage.PackedLayoutUnknownReason}\"; nothing is " +
                    $"guessed from a vector length), an empty, absent or count-inconsistent payload, or a shape " +
                    $"vertex repeated across partitions with differing positions " +
                    $"(\"{NifModelCoverage.PackedPayloadReason}\"), a skinned shape on a weightless layout " +
                    $"(\"{NifModelCoverage.PackedSkinnedStaticLayoutReason}\"), or zero declared vertices " +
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
                    $"not used. A repeated or ambiguous bone fails the read.")),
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
                    $"Native only (\"{NifModelCoverage.AnimationReason}\"): kept as native state for cut 1b; no clip " +
                    $"is created. An object palette that names an otherwise unnamed node is Typed for that name.")),
            new ModelStaticAdmissionRule("particles-cameras-lights",
                "Particle systems and their modifiers, cameras and lights",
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
            new ModelStaticAdmissionRule("pixel-free-inspection",
                "Inspection (mesh info, mesh validate)",
                "Reads exactly what conversion reads and decodes no pixel: image work is header inspection, the BC1 " +
                "selector scan and the DDX block relayout. Writer fidelity that needs pixels is resolved only by mesh " +
                "fidelity, through the writer's own preparation.")
        ];
    }
}
