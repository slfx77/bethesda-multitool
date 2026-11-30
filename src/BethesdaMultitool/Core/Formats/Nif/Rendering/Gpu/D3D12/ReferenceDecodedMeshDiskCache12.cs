using System.Globalization;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Collision;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Skinning;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Resources;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     Persistent on-disk cache of decoded reference meshes. Enabled by DEFAULT under the OS temp
///     directory: the cold first run writes decoded meshes, every warm run after skips
///     the entire parse→convert→extract→build chain (the bulk of cold-load CPU cost). Disable with
///     <c>FALLOUT_VIEWER_PERSISTENT_MESH_CACHE=0</c>.
///     <para>
///         Container handling (header, key echo, negatives, atomic writes, prune, stats) lives in
///         <see cref="DiskBlobCache" />; this type owns only the payload serialization and the
///         metadata-based key. The payload format is versioned by <see cref="DecoderVersion" /> — any
///         change to the serialized bytes (e.g. the appended Havok collision soup) must bump it so
///         stale warm caches are invalidated rather than misread.
///     </para>
/// </summary>
internal sealed class ReferenceDecodedMeshDiskCache12 : DiskBlobCache
{
    // Container layout version (magic/header/framing owned by DiskBlobCache); a mismatch
    // invalidates the file. Independent of DecoderVersion below, which versions the payload.
    internal const int CacheFormatVersion = 1;

    // DecoderVersion versions the decoded payload: ANY change to the decode output (geometry,
    // payload fields, classification, animation, collision) requires a bump so warm cache
    // entries written by the old decoder are discarded rather than misread. Most recent bumps:
    // Bumped 60→61: baked particle-cloud emissive state now follows the attached shader property.
    // Warm v60 entries can keep standard-alpha BSShaderNoLighting dust incorrectly scene-lit.
    // Bumped 61→62: the active FNV ID193 classifier now rejects shader type 29 and raw flags1
    // Skinned/SinglePass. Warm v61 entries can retain the earlier broader audit-only identity.
    // Bumped 62→63: persist each decoded submesh's stable source-shape block index. Warm v62
    // entries cannot identify the source shape for property-associated light observations.
    // v64: retain NiBillboardNode.BillboardMode. Skyrim's flame cards use ALWAYS_FACE_CENTER;
    // v63 flattened every billboard to rotate-about-up and rendered them as a horizontal glow.
    // v65: honor Skyrim BSLightingShaderProperty SLSF2 Double_Sided. Warm v64 grass cards keep
    // their incorrect backface-culling state and appear partial or as isolated floating triangles.
    // v66: NiTexturingProperty ≤ 10.0.1.2 leading-Flags fix (Oblivion GroundCover* grass diffuse) +
    // TES4-era Y-up billboard erect + texture-aware bone-attached-proxy drop. Warm v65 entries
    // cache the null-diffuse decodes (white grass) and the pre-fix drop/billboard states.
    // v67: TallGrassShaderProperty forces ClampTextureU/V (engine CLAMP_S_CLAMP_T stage state).
    // Warm v66 entries keep wrap-flagged FO3/FNV grass whose overshooting card-corner UVs wrap
    // onto the wrong atlas islands.
    // v68: persist the ENGINE z-write rule bits (EngineZWriteOff + DepthTestOff — decompile-proven
    // decal/hair/NoLighting-flag exceptions; consumed by the unified transparency stream's per-draw
    // PSO choice). Warm v67 entries would default both bits false, silently giving every blended
    // shape engine z-write ON — including authored-write-off NoLighting sheets (mist over water).
    // v69: load-time rest-state resolve for triggered FX — particle emitters bound only by
    // activation-triggered NiControllerSequences now bake DORMANT (rate 0), so explosion/burst
    // clouds no longer bake at full density. Warm v68 entries carry the always-playing bakes.
    // v70: EngineZWriteOff now also covers pure blends (no alpha test) — they cannot discard
    // their transparent texels, so letting them write depth wrecked dense frames. Warm v69
    // entries carry the unrestricted bit.
    // v71: NiPSysEmitterCtlr's EmitterActive bool binding now gates the baked birth rate —
    // sequences author rate as a constant pose and switch smoke with the bool (NVNellisArtillery
    // Idle: rate 2250, EmitterActive false). Warm v70 entries carry full-rate rest-state smoke.
    // v72: untextured legacy (BsVersion < 26) shapes carry MaterialDiffuse for a solid-color base
    // bind. Warm v71 entries lack the field, so authored-black planes (SewerExitGateExterior01's
    // 'black' Plane02) would keep rendering lit near-white.
    // v73: persist Havok collision provenance. Warm v72 entries collapse an authored layer-15
    // NONCOLLIDABLE verdict into absent/unsupported and can synthesize visual collision for it.
    // v74: TES3 Vivec placed-water submeshes carry the water-surface sentinel. Warm v73 entries
    // retain Tx_V_water_01 as an ordinary drawable texture and never reach WaterRenderer12.
    // v75: FO4 refraction-flagged BGSM surfaces with a conventional diffuse survive extraction.
    // Warm v74 NukaColaBottleFull entries contain only its glass shape and omit the ordinary lit surface.
    // v76: Starfield support — the bsVersion >= 170 stream-header fix plus BSGeometry/.mesh extraction.
    // MANDATORY bump, not a courtesy one: every Starfield model previously failed to parse and the
    // resulting NULL was persisted here as a negative entry, so warm v75 caches would keep serving
    // "this model has no geometry" forever and the fix would appear to do nothing.
    // v77: Starfield BSGeometry shapes whose shader has an EMPTY material name are now dropped at
    // extraction (proxy/LOD shapes nothing can texture — they rendered as bright white geometry).
    // Warm v76 entries still contain those submeshes.
    // v78: rigid node-animated statics — unskinned geometry under controller-driven nodes now
    // carries a baked delta-sample playback track (saloon sign chains/board, mill wheels). Warm
    // v77 entries lack the track and would keep those meshes frozen at rest.
    // v79: scene-graph NiTextureEffect ENVIRONMENT_MAP sphere maps (TES3 glass-armor chrome,
    // TES4-era authored window reflections) now ride the classic env payload with a new
    // is-sphere-map bool appended after the rigid-anim track. Warm v78 entries lack both the
    // bool and the effect-derived env paths, so affected meshes would stay chrome-less.
    // v80: vertex colour is stored packed (R8G8B8A8_UNORM, one uint) instead of a float4, matching
    // the narrowed GpuVertex. A warm v79 entry holds 16 bytes where the reader now takes 4, so every
    // field after it in the vertex stream would be misread as garbage geometry — this bump is what
    // makes that impossible rather than merely unlikely.
    // v81: Starfield BSGeometry now carries CDB-authorized Multiply tint (decoded vertex RGB or an
    // sRGB-expanded authored constant) with alpha neutralized. Warm v80 entries have no such color.
    // v82: Starfield constant Lerp carries its first-class CE2-expanded RGB + linear blend weight
    // after the sphere-map marker. Warm v81 entries lack the operation and would render untinted.
    // v83: Starfield AlphaSettings carries its distinct slot-2 cutout operation + exact threshold.
    // Warm v82 entries would render authored fences/foliage as opaque sheets.
    // v84: flipbook layer materials are excluded from that static cutout operation. Warm v83 entries
    // can sample opacity and base colour from an unanimated, potentially different sheet frame.
    // v85: Starfield CDB root-material ParamBool/ShaderModel two-sided state now reaches the decoded
    // submesh's serialized DoubleSided bit. Warm v84 entries retain the old backface-culling verdict.
    // v86: regular FO4/FO76 BGSM emissive RGB and optional slot-2 glow map join the payload. Warm
    // v85 entries omit that authored lit-emission material state.
    // v87: an effective Starfield ShaderRoute::Water classifies external BSGeometry onto the
    // existing water-surface sentinel. Warm v86 entries retain the .mat path and draw opaque slabs.
    // v88: Starfield vertex-driven Lerp retains external RGBA and its first-class render mode. Warm
    // v87 entries deliberately discarded that stream and cannot reconstruct the material result.
    // v89: Starfield material UV scale/offset and reducible UVOffset controllers are baked into the
    // existing vertex/scroll payload. Warm v88 entries retain untransformed, static layer-zero UVs.
    // v90: compatible embedded TES3 reverse-controller clocks are persisted with the animation rig.
    // Warm v89 entries retain only ClipLoops and silently flatten CYCLE_REVERSE into a forward loop.
    // v91: Skyrim's four-byte slot-1 "\bNOR" placeholder is decoded as no authored normal map.
    // Warm v90 entries retain it as a bogus texture path and repeatedly enqueue a failed resolve.
    // v92: external-emittance shader eligibility and LightingInfluence are persisted while the
    // REFR XEMI color moves to draw-time placement state. Warm v91 entries lack those two fields.
    // v93: classic Skyrim SkinPartition footers are consumed between partitions, correcting the
    // baked rest pose for internally skinned trees. Warm v92 entries retain misaligned influences.
    // v94: TREE_ANIM identity is persisted and its raw vertex alpha is retained as wind data while
    // pixel coverage ignores it. Warm v93 entries contain policy-normalized or opacity-weighted alpha.
    // v95: embedded TES3 reverse-controller metadata retains its exact animation-track subset.
    // Warm v94 entries have only a clock and cannot distinguish mixed Clamp/Reverse controller graphs.
    // v96: supported PC Oblivion shapes recover their authored tangent-extra basis before skinning.
    // Warm v95 entries retain the missing tangent/bitangent payload and bypass the corrected decoder.
    // (Full bump history for this constant lives in git blame.)
    // v97: ordinary TES4 specular retains strict source eligibility through warm-cache decode.
    // v98: independent, strictly admitted Oblivion actor hair LayerMap path.
    // v99: authored quadratic Vector3 translation tangents survive warm animation decode.
    // v100: a Starfield .mesh without the optional meshlet + cull tail (6,470 retail files, all of
    // FaceMeshes) now decodes. Warm v99 entries persisted those shapes as decode failures (empty).
    // v101: TES4 lighting-mode-0 shapes decode emissive (vertex color or material emissive), the legacy
    // NiStencilProperty Draw Mode is read from its u32 field, and TES4 rotate-about-up billboards persist their
    // node frame (design FIRE-1). Warm v100 entries hold lit flame cards, single-sided DRAW_BOTH shapes and no frame.
    // v102: FO3/FNV BSShaderNoLightingProperty identity persists for the engine's per-family fog toggles (FNV-SKYFX).
    // Warm v101 entries cannot tell a NoLighting shape from any other and would fog it by the blend equation alone.
    // v103: TES4 FlameNode attachments (flame STAT cards carried into their hosts) and NiFlipController playback (the
    // flipbook's frame paths, clock and keys, and the flame attachment ordinal) join the payload (design OB-FIRE2).
    // Warm v102 entries hold hosts without their flames and flame cards that never cycle.
    // v104: Morrowind (4.0.0.2) fixed-function rules (MW-K8): explicit NiVertexColorProperty routes ((0, 1) ignores
    // the vertex colors, (1, 0) draws them unlit), the NiZBufferProperty write and test bits in the transparency
    // stream, no specular, and AvoidNode shapes drawn. Warm v103 entries hold highlighted Morrowind shapes,
    // vertex-tinted (0, 1) shapes and no AvoidNode geometry.
    // v105: Fallout 4 BSLightingShaderProperty materials (FO4-MATERIALS): Fallout4.exe's material precedence (the .bgsm's
    // whole texture set with engine defaults, its alpha property, opacity and flag bits replacing the block's) and the
    // light-pass scalars (smoothness, specular scale, backlight, rolloff) appended to the payload. Warm v104 entries hold
    // per-slot block fallbacks, no smooth/spec map on block-bit-off shapes and no Fallout 4 lighting state.
    // v106: a Starfield CE2 layer-stack candidate carries the raw .mesh COLOR in its vertices, its base-layer fallback
    // state (ConstantMultiply / VertexMultiply) and its interpreted stack record (SF-LAYERS Part B). Every submesh's
    // record gains the stack and refusal presence bytes, so a warm v105 entry cannot be read and every game's meshes
    // re-decode once.
    // v107: Fallout 4 BSMeshLODTriShape draws every step (FO4-MESHLOD): the first size[0] + size[1] + size[2] stored
    // triangles, Fallout4.exe's level 3, with no copy rule and no far-shape drop. Warm v106 entries miss the near-only
    // pieces (a (0, 0, n) shape beside a near one) and keep the box-copy drop.
    // v108: Starfield layer stacks follow the game reads (SF-LAYERS part-b2): white paint for a mesh without COLOR (no
    // `no-vertex-colors:` refusal), UV channel Two per drawn layer and mask (one byte each, the default (0, 1) on a
    // mesh without the second set), new `shader-model:` texts. Warm v107 entries hold refusals the rules no longer
    // make, and every game's meshes re-decode once.
    // v109: Starfield VegetationStandard2Layer stacks draw standing still (SF-PLANTS-STILL, owner November 13): warm v108
    // entries hold the plants' `shader-model: ... is held back` refusal and no wind note, and every game's meshes
    // re-decode once.
    // v110: Fallout 76 empty-Name BS155 inline materials now retain source textures and shader inputs. Old entries
    // contain untextured white FaceGen and other inline-shaded meshes and must be decoded from their source again.
    // v111: TES3 keyframe controllers on NAMELESS nodes are collected (MW-XBOX-NAMELESS-ANIM: most Xbox Morrowind
    // models store no node name; 124 of the 2002 disc's NIFs and 154 of the GOTY's carry a moving track, 84 and 109 of
    // them on nameless nodes only). Warm v110 entries hold those placed models with no rig and no rigid track.
    internal const int DecoderVersion = 111;

    private const int MaxSubmeshes = 16_384;
    private const int MaxVerticesPerSubmesh = 2_000_000;
    private const int MaxIndicesPerSubmesh = 6_000_000;
    private const int MaxCollisionVertices = 4_000_000;
    private const int MaxCollisionIndices = 12_000_000;
    private const int MaxRigidNodeAnimationSamples = 4096;
    private const int MaxStringBytes = 8 * 1024;
    private const int MaxAnimBones = 512;
    private const int MaxKeysPerChannel = 65_536;
    private const int MaxTextKeys = 4_096;

    // v106: a stored layer-stack record's drawn count (SPEC 4.2 item 14: 2..5) and its notes.
    private const int MinStarfieldLayerStackDrawnCount = 2;
    private const int MaxStarfieldLayerStackDrawnCount = 5;
    private const int MaxStarfieldLayerStackNotes = 256;
    private const string FileExtension = ".fdmc";
    private static readonly byte[] Magic = Encoding.ASCII.GetBytes("FNVMC12\0");

    // Soft on-disk size ceiling (default 4 GB, env FALLOUT_VIEWER_MESH_CACHE_MAX_MB). Enforced by a
    // best-effort background prune at construction: oldest files deleted until under 80% of the cap.
    // Required now that the cache is enabled by default — without it the dir would grow unbounded.
    private static readonly long MaxCacheBytes = ResolveMaxCacheBytes();

    internal ReferenceDecodedMeshDiskCache12(string cacheDirectory)
        : base(
            nameof(ReferenceDecodedMeshDiskCache12), cacheDirectory, MaxCacheBytes,
            Magic, CacheFormatVersion, DecoderVersion, FileExtension)
    {
    }

    internal static ReferenceDecodedMeshDiskCache12? CreateFromEnvironment()
    {
        if (IsDisabled(EnvironmentVariables.Get(EnvironmentVariables.Viewer.PersistentMeshCache)))
        {
            return null;
        }

        var cacheDirectory = EnvironmentVariables.Get(EnvironmentVariables.Viewer.MeshCacheDirectory);
        if (string.IsNullOrWhiteSpace(cacheDirectory))
        {
            cacheDirectory = ReferenceDiskCachePaths.ResolveDefaultCacheDirectory(
                "ReferenceDecodedMeshCache12",
                DecoderVersion);
        }

        var cache = new ReferenceDecodedMeshDiskCache12(cacheDirectory);
        cache.RegisterWith(ResourceRegistry.Instance);
        cache.SchedulePrune();
        return cache;
    }

    private static long ResolveMaxCacheBytes()
    {
        const long defaultMb = 4096;
        var raw = EnvironmentVariables.Get(EnvironmentVariables.Viewer.MeshCacheMaxMegabytes);
        var mb = long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) && parsed > 0
            ? parsed
            : defaultMb;
        return mb * 1024L * 1024L;
    }

    internal bool TryLoad(
        MeshArchiveLookupMetadata metadata,
        string? variantKey,
        out ReferenceDecodedMeshDiskCacheEntry12 entry)
    {
        return TryLoad(metadata, variantKey, null, out entry);
    }

    internal bool TryLoad(
        MeshArchiveLookupMetadata metadata,
        string? variantKey,
        string? starfieldMaterialDatabaseIdentity,
        out ReferenceDecodedMeshDiskCacheEntry12 entry)
    {
        if (!TryLoadCore(
                BuildKeyText(metadata, variantKey, starfieldMaterialDatabaseIdentity),
                ReadMesh,
                out var mesh,
                out var isNegative))
        {
            entry = default;
            return false;
        }

        entry = new ReferenceDecodedMeshDiskCacheEntry12(mesh, isNegative);
        return true;
    }

    internal void Store(
        MeshArchiveLookupMetadata metadata,
        string? variantKey,
        ReferenceDecodedMeshPayload12? payload)
    {
        Store(metadata, variantKey, null, payload);
    }

    internal void Store(
        MeshArchiveLookupMetadata metadata,
        string? variantKey,
        string? starfieldMaterialDatabaseIdentity,
        ReferenceDecodedMeshPayload12? payload)
    {
        StoreCore(BuildKeyText(metadata, variantKey, starfieldMaterialDatabaseIdentity), payload, WriteMesh);
    }

    internal string GetCachePath(MeshArchiveLookupMetadata metadata, string? variantKey = null)
    {
        return GetCachePath(BuildKeyText(metadata, variantKey, null));
    }

    internal string GetCachePath(
        MeshArchiveLookupMetadata metadata,
        string? variantKey,
        string? starfieldMaterialDatabaseIdentity)
    {
        return GetCachePath(BuildKeyText(metadata, variantKey, starfieldMaterialDatabaseIdentity));
    }

    /// <summary>
    ///     The persistent key text of one decoded mesh: the format and decoder versions, the mesh path, the optional
    ///     variant, Starfield material database and PlayStation 3 color-order lines, then the archive metadata.
    /// </summary>
    /// <param name="metadata">The mesh's lookup metadata (its serving archive and entry).</param>
    /// <param name="variantKey">The re-skin variant, or null for the default variant.</param>
    /// <param name="starfieldMaterialDatabaseIdentity">The Starfield material database identity, or null.</param>
    /// <returns>The key text, one <c>name=value</c> line per field.</returns>
    internal static string BuildKeyText(
        MeshArchiveLookupMetadata metadata,
        string? variantKey,
        string? starfieldMaterialDatabaseIdentity)
    {
        var builder = new StringBuilder(512);
        Append("format", CacheFormatVersion);
        Append("decoder", DecoderVersion);
        Append("path", metadata.NormalizedPath);
        // Re-skin variant discriminator (AlternateTextureSet.VariantKey — a content hash of the
        // override + material-swap pairs). Appended only when present so default-variant keys are
        // byte-identical to the pre-variant-persistence format (no wholesale cache invalidation).
        if (!string.IsNullOrEmpty(variantKey))
        {
            Append("variant", variantKey);
        }

        // Starfield BSGeometry bakes materialsbeta.cdb-selected color into decoded vertices. The CDB
        // lives in the independent texture/material source set, so mesh-archive metadata alone cannot
        // invalidate a material-only update or override. Omit the field entirely when no CDB exists:
        // ordinary non-Starfield cache keys remain byte-identical.
        if (!string.IsNullOrEmpty(starfieldMaterialDatabaseIdentity))
        {
            Append("starfieldMaterialDatabase", starfieldMaterialDatabaseIdentity);
        }

        // A mesh served from the New Vegas PlayStation 3 install decodes its packed vertex colors in the PS3 order
        // (NifPackedPlatformSources, the rule ReferenceMeshDecoder12 applies to the same serving archive). Appended
        // only for such an archive, so every other key stays byte-identical and warm, and a PS3 entry stored under
        // the earlier X360 reading is never served.
        if (NifPackedPlatformSources.ForSource(metadata.ArchivePath) == NifPackedPlatform.Ps3)
        {
            Append("packedColorOrder", NifPackedPlatformOption.Ps3ColorByteOrder);
        }

        Append("found", metadata.Found ? "1" : "0");
        Append("archiveSet", metadata.ArchiveSetIdentity);
        Append("archive", metadata.ArchivePath ?? "");
        Append("archiveLength", FormatNullable(metadata.ArchiveLength));
        Append("archiveWriteUtcTicks", FormatNullable(metadata.ArchiveLastWriteUtcTicks));
        Append("fileNameHash", FormatNullable(metadata.FileNameHash));
        Append("fileRawSize", FormatNullable(metadata.FileRawSize));
        Append("fileSize", FormatNullable(metadata.FileSize));
        Append("fileOffset", FormatNullable(metadata.FileOffset));
        return builder.ToString();

        void Append(string name, object value)
        {
            builder.Append(name);
            builder.Append('=');
            builder.Append(Convert.ToString(value, CultureInfo.InvariantCulture));
            builder.Append('\n');
        }
    }

    private static string FormatNullable(long? value)
    {
        return value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "";
    }

    private static string FormatNullable(uint? value)
    {
        return value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "";
    }

    private static string FormatNullable(ulong? value)
    {
        return value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "";
    }

    private static void WriteMesh(BinaryWriter writer, ReferenceDecodedMeshPayload12 mesh)
    {
        var collisionPositions = mesh.CollisionPositions ?? [];
        var collisionTriangles = mesh.CollisionTriangles ?? [];
        ValidateCollisionPayload(mesh.CollisionProvenance, collisionPositions, collisionTriangles);
        if (mesh.Submeshes.Count == 0 &&
            mesh.CollisionProvenance == HavokCollisionProvenance.AbsentOrUnsupported)
        {
            throw new InvalidDataException(
                "Decoded mesh cache payload has neither render nor authored collision data.");
        }

        writer.Write((byte)mesh.CollisionProvenance);

        ValidateRange(mesh.Submeshes.Count, 0, MaxSubmeshes, nameof(mesh.Submeshes));
        writer.Write(mesh.Submeshes.Count);
        foreach (var submesh in mesh.Submeshes)
        {
            WriteSubmesh(writer, submesh);
        }

        // Optional Havok soup. Provenance above distinguishes zero-count authored-none from
        // absent/unsupported Havok without manufacturing empty geometry arrays.
        ValidateRange(collisionPositions.Length, 0, MaxCollisionVertices, nameof(mesh.CollisionPositions));
        ValidateRange(collisionTriangles.Length, 0, MaxCollisionIndices, nameof(mesh.CollisionTriangles));
        writer.Write(collisionPositions.Length);
        foreach (var p in collisionPositions) WriteVector3(writer, p);
        writer.Write(collisionTriangles.Length);
        foreach (var t in collisionTriangles) writer.Write(t);

        // Keyframe animation rig (trailing, optional, v32+).
        writer.Write(mesh.Animation is not null);
        if (mesh.Animation is { } anim)
        {
            WriteAnimation(writer, anim);
        }

        // Source provenance (v46+), distinct from per-submesh IsParticleCloud.
        writer.Write(mesh.ContainsParticleSource);
    }

    private static void WriteAnimation(BinaryWriter writer, NifMeshAnimation anim)
    {
        ValidateRange(anim.Bones.Length, 1, MaxAnimBones, nameof(anim.Bones));
        ValidateRange(anim.TextKeys.Length, 0, MaxTextKeys, nameof(anim.TextKeys));

        writer.Write(anim.Bones.Length);
        for (var i = 0; i < anim.Bones.Length; i++)
        {
            var bone = anim.Bones[i];
            WriteNullableString(writer, bone.Name, MaxStringBytes);
            writer.Write(bone.ParentIndex);
            WriteVector3(writer, bone.RestTranslation);
            WriteQuaternion(writer, bone.RestRotation);
            writer.Write(bone.RestScale);

            var track = anim.Tracks[i];
            writer.Write(track is not null);
            if (track is null)
            {
                continue;
            }

            ValidateRange(track.RotationKeys.Length, 0, MaxKeysPerChannel, nameof(track.RotationKeys));
            ValidateRange(track.TranslationKeys.Length, 0, MaxKeysPerChannel, nameof(track.TranslationKeys));
            ValidateRange(track.ScaleKeys.Length, 0, MaxKeysPerChannel, nameof(track.ScaleKeys));

            writer.Write(track.Frequency);
            writer.Write(track.Phase);
            writer.Write((byte)track.RotationInterpolation);
            writer.Write(track.RotationKeys.Length);
            foreach (var key in track.RotationKeys)
            {
                writer.Write(key.Time);
                WriteQuaternion(writer, key.Value);
            }

            writer.Write((byte)track.TranslationInterpolation);
            writer.Write(track.TranslationKeys.Length);
            foreach (var key in track.TranslationKeys)
            {
                ValidateQuadraticVectorKey(key, track.TranslationInterpolation);
                writer.Write(key.Time);
                WriteVector3(writer, key.Value);
                writer.Write(key.HasQuadraticTangents);
                if (key.HasQuadraticTangents)
                {
                    WriteVector3(writer, key.Forward);
                    WriteVector3(writer, key.Backward);
                }
            }

            writer.Write((byte)track.ScaleInterpolation);
            writer.Write(track.ScaleKeys.Length);
            foreach (var key in track.ScaleKeys)
            {
                writer.Write(key.Time);
                writer.Write(key.Value);
            }
        }

        writer.Write(anim.TextKeys.Length);
        foreach (var key in anim.TextKeys)
        {
            writer.Write(key.Time);
            WriteNullableString(writer, key.Label, MaxStringBytes);
        }

        writer.Write(anim.ClipStart);
        writer.Write(anim.ClipStop);
        writer.Write(anim.ClipLoops);
        writer.Write(anim.FullControllerCycle.HasValue);
        if (anim.FullControllerCycle is { } controller)
        {
            var trackIndices = ValidateFullControllerCycle(controller, anim.Tracks);

            writer.Write(controller.Frequency);
            writer.Write(controller.Phase);
            writer.Write(controller.StartTime);
            writer.Write(controller.StopTime);
            writer.Write((byte)controller.Cycle);
            writer.Write(trackIndices.Length);
            foreach (var trackIndex in trackIndices)
            {
                writer.Write(trackIndex);
            }
        }
    }

    private static ReferenceDecodedMeshPayload12 ReadMesh(BinaryReader reader)
    {
        var collisionProvenance = (HavokCollisionProvenance)reader.ReadByte();
        if (!Enum.IsDefined(collisionProvenance))
        {
            throw new InvalidDataException("Decoded mesh cache has invalid collision provenance.");
        }

        var submeshCount = ReadInt32(reader, 0, MaxSubmeshes);
        var submeshes = new List<ReferenceDecodedSubmeshPayload12>(submeshCount);
        for (var i = 0; i < submeshCount; i++)
        {
            submeshes.Add(ReadSubmesh(reader));
        }

        var collisionVertexCount = ReadInt32(reader, 0, MaxCollisionVertices);
        Vector3[]? collisionPositions = null;
        if (collisionVertexCount > 0)
        {
            collisionPositions = new Vector3[collisionVertexCount];
            for (var i = 0; i < collisionVertexCount; i++) collisionPositions[i] = ReadVector3(reader);
        }

        var collisionIndexCount = ReadInt32(reader, 0, MaxCollisionIndices);
        int[]? collisionTriangles = null;
        if (collisionIndexCount > 0)
        {
            collisionTriangles = new int[collisionIndexCount];
            for (var i = 0; i < collisionIndexCount; i++) collisionTriangles[i] = reader.ReadInt32();
        }

        ValidateCollisionPayload(
            collisionProvenance,
            collisionPositions ?? [],
            collisionTriangles ?? []);
        if (submeshes.Count == 0 &&
            collisionProvenance == HavokCollisionProvenance.AbsentOrUnsupported)
        {
            throw new InvalidDataException(
                "Decoded mesh cache payload has neither render nor authored collision data.");
        }

        var animation = reader.ReadBoolean() ? ReadAnimation(reader) : null;
        var containsParticleSource = reader.ReadBoolean();

        return new ReferenceDecodedMeshPayload12(
            submeshes, collisionPositions, collisionTriangles, collisionProvenance, animation,
            containsParticleSource);
    }

    private static void ValidateCollisionPayload(
        HavokCollisionProvenance provenance,
        Vector3[] positions,
        int[] triangles)
    {
        if (!Enum.IsDefined(provenance))
        {
            throw new InvalidDataException("Decoded mesh cache has invalid collision provenance.");
        }

        if (provenance == HavokCollisionProvenance.AuthoredMesh)
        {
            if (positions.Length == 0 || triangles.Length < 3 || triangles.Length % 3 != 0)
            {
                throw new InvalidDataException(
                    "Authored-mesh provenance requires collision positions and complete triangles.");
            }

            foreach (var position in positions)
            {
                if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) ||
                    !float.IsFinite(position.Z))
                {
                    throw new InvalidDataException(
                        "Authored collision positions must be finite.");
                }
            }

            foreach (var index in triangles)
            {
                if ((uint)index >= (uint)positions.Length)
                {
                    throw new InvalidDataException(
                        "Authored collision triangle index is outside the position array.");
                }
            }

            return;
        }

        if (positions.Length != 0 || triangles.Length != 0)
        {
            throw new InvalidDataException(
                "Collision arrays require authored-mesh provenance.");
        }
    }

    private static NifMeshAnimation ReadAnimation(BinaryReader reader)
    {
        var boneCount = ReadInt32(reader, 1, MaxAnimBones);
        var bones = new NifAnimBone[boneCount];
        var tracks = new NifNodeTrack?[boneCount];
        for (var i = 0; i < boneCount; i++)
        {
            var name = ReadNullableString(reader, MaxStringBytes) ?? $"#{i}";
            var parentIndex = reader.ReadInt32();
            var restTranslation = ReadVector3(reader);
            var restRotation = ReadQuaternion(reader);
            var restScale = reader.ReadSingle();
            bones[i] = new NifAnimBone(name, parentIndex, restTranslation, restRotation, restScale);

            if (!reader.ReadBoolean())
            {
                continue;
            }

            var frequency = reader.ReadSingle();
            var phase = reader.ReadSingle();

            var rotInterp = (NifKeyInterpolation)reader.ReadByte();
            var rotKeys = new NifQuatKey[ReadInt32(reader, 0, MaxKeysPerChannel)];
            for (var k = 0; k < rotKeys.Length; k++)
            {
                rotKeys[k] = new NifQuatKey(reader.ReadSingle(), ReadQuaternion(reader));
            }

            var transInterp = (NifKeyInterpolation)reader.ReadByte();
            var transKeys = new NifVec3Key[ReadInt32(reader, 0, MaxKeysPerChannel)];
            for (var k = 0; k < transKeys.Length; k++)
            {
                var time = reader.ReadSingle();
                var value = ReadVector3(reader);
                var hasTangents = reader.ReadBoolean();
                transKeys[k] = hasTangents
                    ? new NifVec3Key(time, value, ReadVector3(reader), ReadVector3(reader), true)
                    : new NifVec3Key(time, value);
                ValidateQuadraticVectorKey(transKeys[k], transInterp);
            }

            var scaleInterp = (NifKeyInterpolation)reader.ReadByte();
            var scaleKeys = new NifFloatKey[ReadInt32(reader, 0, MaxKeysPerChannel)];
            for (var k = 0; k < scaleKeys.Length; k++)
            {
                scaleKeys[k] = new NifFloatKey(reader.ReadSingle(), reader.ReadSingle());
            }

            tracks[i] = new NifNodeTrack(
                name, frequency, phase, rotInterp, rotKeys, transInterp, transKeys, scaleInterp, scaleKeys);
        }

        var textKeys = new NifAnimTextKey[ReadInt32(reader, 0, MaxTextKeys)];
        for (var i = 0; i < textKeys.Length; i++)
        {
            var time = reader.ReadSingle();
            textKeys[i] = new NifAnimTextKey(time, ReadNullableString(reader, MaxStringBytes) ?? string.Empty);
        }

        var clipStart = reader.ReadSingle();
        var clipStop = reader.ReadSingle();
        var clipLoops = reader.ReadBoolean();
        NifControllerCycle? fullControllerCycle = null;
        if (reader.ReadBoolean())
        {
            var frequency = reader.ReadSingle();
            var phase = reader.ReadSingle();
            var startTime = reader.ReadSingle();
            var stopTime = reader.ReadSingle();
            var cycleValue = reader.ReadByte();
            var trackIndices = new int[ReadInt32(reader, 1, boneCount)];
            for (var index = 0; index < trackIndices.Length; index++)
            {
                trackIndices[index] = reader.ReadInt32();
            }

            fullControllerCycle = new NifControllerCycle(
                frequency,
                phase,
                startTime,
                stopTime,
                (NifCycleType)cycleValue,
                trackIndices);
            ValidateFullControllerCycle(fullControllerCycle.Value, tracks);
        }

        return new NifMeshAnimation(
            bones,
            tracks,
            textKeys,
            clipStart,
            clipStop,
            clipLoops,
            fullControllerCycle);
    }

    private static int[] ValidateFullControllerCycle(
        NifControllerCycle controller,
        NifNodeTrack?[] tracks)
    {
        var trackIndices = controller.TrackIndices;
        if (!float.IsFinite(controller.Frequency) ||
            !float.IsFinite(controller.Phase) ||
            !float.IsFinite(controller.StartTime) ||
            !float.IsFinite(controller.StopTime) ||
            controller.StopTime <= controller.StartTime ||
            !Enum.IsDefined(controller.Cycle) ||
            trackIndices is not { Length: > 0 } ||
            trackIndices.Length > tracks.Length)
        {
            throw new InvalidDataException("Invalid full controller cycle in decoded mesh cache.");
        }

        var selectedTracks = new HashSet<int>();
#pragma warning disable S1244 // Cached target clocks must exactly match their versioned source clock.
        foreach (var trackIndex in trackIndices)
        {
            if ((uint)trackIndex >= (uint)tracks.Length ||
                !selectedTracks.Add(trackIndex) ||
                tracks[trackIndex] is not { HasMotion: true } track ||
                track.Frequency != controller.Frequency ||
                track.Phase != controller.Phase)
            {
                throw new InvalidDataException(
                    "Invalid full controller cycle track selection in decoded mesh cache.");
            }
        }
#pragma warning restore S1244

        return trackIndices;
    }

    private static void WriteSubmesh(BinaryWriter writer, ReferenceDecodedSubmeshPayload12 submesh)
    {
        ValidateRange(submesh.Vertices.Length, 0, MaxVerticesPerSubmesh, nameof(submesh.Vertices));
        ValidateRange(submesh.Indices.Length, 0, MaxIndicesPerSubmesh, nameof(submesh.Indices));
        ValidateRange(submesh.SourceBlockIndex, -1, int.MaxValue, nameof(submesh.SourceBlockIndex));

        writer.Write(submesh.Vertices.Length);
        foreach (var vertex in submesh.Vertices)
        {
            WriteVector3(writer, vertex.Position);
            WriteVector3(writer, vertex.Normal);
            WriteVector2(writer, vertex.TexCoord);
            writer.Write(vertex.VertexColorRgba);
            WriteVector3(writer, vertex.Tangent);
            WriteVector3(writer, vertex.Bitangent);
        }

        writer.Write(submesh.Indices.Length);
        foreach (var index in submesh.Indices)
        {
            writer.Write(index);
        }

        WriteNullableString(writer, submesh.DiffuseTexturePath, MaxStringBytes);
        WriteNullableString(writer, submesh.NormalMapTexturePath, MaxStringBytes);
        writer.Write(submesh.HasBump);
        writer.Write((int)submesh.AlphaRenderMode);
        writer.Write(submesh.AlphaBlend);
        writer.Write(submesh.AlphaTest);
        writer.Write(submesh.AlphaTestThreshold);
        writer.Write(submesh.AlphaTestFunction);
        writer.Write(submesh.SrcBlendMode);
        writer.Write(submesh.DstBlendMode);
        writer.Write(submesh.MaterialAlpha);
        writer.Write(submesh.DoubleSided);
        writer.Write(submesh.IsEmissive);
        WriteVector3(writer, submesh.LocalBoundsCenter);
        writer.Write(submesh.LocalBoundsRadius);
        writer.Write(submesh.IsBillboard);
        WriteVector3(writer, submesh.SpecularColor);
        writer.Write(submesh.Glossiness);
        writer.Write(submesh.SpecularEnabled);
        writer.Write(submesh.IsLeafBillboard);
        writer.Write(submesh.DepthWritingBlend);
        WriteNullableString(writer, submesh.SpecularMapTexturePath, MaxStringBytes);
        WriteNullableString(writer, submesh.GradientMapTexturePath, MaxStringBytes);
        writer.Write(submesh.GradientMapV);
        writer.Write(submesh.IsDecal);
        WriteVector3(writer, submesh.EffectTint);
        WriteVector4(writer, submesh.EffectFalloffParams);
        writer.Write(submesh.HasEffectFalloff);
        WriteNullableString(writer, submesh.EnvironmentMapTexturePath, MaxStringBytes);
        writer.Write(submesh.EnvironmentMapScale);
        writer.Write(submesh.EnvironmentMapSmoothness);
        WriteVector2(writer, submesh.UvScrollVelocity);
        writer.Write(submesh.IsSpeedTreeBranch);
        WriteVector2(writer, submesh.SpeedTreeWindSpeeds);

        writer.Write(submesh.Skin is not null);
        if (submesh.Skin is { } skin)
        {
            ValidateRange(skin.VertexCount, 1, MaxVerticesPerSubmesh, nameof(skin.BasePositions));
            ValidateRange(skin.InverseBindPoses.Length, 1, MaxAnimBones, nameof(skin.InverseBindPoses));

            writer.Write(skin.VertexCount);
            foreach (var f in skin.BasePositions) writer.Write(f);
            writer.Write(skin.BaseNormals is not null);
            if (skin.BaseNormals is { } normals)
            {
                foreach (var f in normals) writer.Write(f);
            }

            writer.Write(skin.InverseBindPoses.Length);
            foreach (var m in skin.InverseBindPoses) WriteMatrix(writer, m);
            foreach (var idx in skin.SkinBoneToAnimBone) writer.Write(idx);
            writer.Write(skin.BoneIndices);
            foreach (var w in skin.BoneWeights) writer.Write(w);
        }

        writer.Write(submesh.ClampTextureU);
        writer.Write(submesh.ClampTextureV);
        writer.Write(submesh.IsParticleCloud);
        writer.Write(submesh.SoftParticleFalloffDepth);
        WriteMaterialAlphaController(writer, submesh.MaterialAlphaController);
        WritePhysicsLiteSway(writer, submesh.PhysicsLiteSway);
        writer.Write(submesh.IsLighting30);
        WriteNullableString(writer, submesh.Lighting30GlowMapTexturePath, MaxStringBytes);
        WriteVector3(writer, submesh.Lighting30EmissionColor);
        writer.Write(submesh.Lighting30EmissionMultiplier);
        writer.Write(submesh.IsTallGrass);
        WriteNullableString(writer, submesh.ClassicEnvironmentMapTexturePath, MaxStringBytes);
        WriteNullableString(writer, submesh.ClassicEnvironmentMaskTexturePath, MaxStringBytes);
        writer.Write(submesh.ClassicEnvironmentMapScale);
        writer.Write(submesh.ClassicEnvironmentMapUsesWindowReflection);
        WriteNullableString(writer, submesh.ClassicParallaxHeightMapTexturePath, MaxStringBytes);
        writer.Write((byte)submesh.ClassicBasicShaderMode);
        writer.Write(submesh.SourceBlockIndex);
        writer.Write((ushort)submesh.BillboardMode);
        writer.Write(submesh.EngineZWriteOff);
        writer.Write(submesh.DepthTestOff);
        writer.Write(submesh.MaterialDiffuse.HasValue);
        if (submesh.MaterialDiffuse is { } materialDiffuse)
        {
            WriteVector3(writer, materialDiffuse);
        }

        WriteRigidNodeAnimation(writer, submesh.RigidNodeAnimation);
        writer.Write(submesh.ClassicEnvironmentMapIsSphereMap);
        WriteStarfieldMaterialColor(writer, submesh.StarfieldMaterialColor);
        WriteStarfieldMaterialAlpha(writer, submesh.StarfieldMaterialAlpha);
        ValidateBgsmEmission(submesh.BgsmGlowMapTexturePath, submesh.BgsmEmissionColor);
        WriteNullableString(writer, submesh.BgsmGlowMapTexturePath, MaxStringBytes);
        WriteVector3(writer, submesh.BgsmEmissionColor);
        if (!float.IsFinite(submesh.ExternalEmittanceInfluence))
        {
            throw new InvalidDataException("Decoded mesh cache has invalid external-emittance influence.");
        }

        writer.Write(submesh.UsesExternalEmittance);
        writer.Write(submesh.ExternalEmittanceInfluence);
        writer.Write(submesh.IsTreeAnimation);
        writer.Write(submesh.UsesOblivionOrdinarySpecularPolicy);
        WriteNullableString(writer, submesh.OblivionHairLayerTexturePath, MaxStringBytes);
        ValidateBillboardNodeFrame(submesh.IsBillboard, submesh.BillboardMode, submesh.BillboardNodeFrame);
        writer.Write(submesh.BillboardNodeFrame.HasValue);
        if (submesh.BillboardNodeFrame is { } billboardNodeFrame)
        {
            WriteMatrix(writer, billboardNodeFrame);
        }

        writer.Write(submesh.IsNoLightingShader);
        ValidateRange(submesh.FlameAttachmentOrdinal, -1, int.MaxValue, nameof(submesh.FlameAttachmentOrdinal));
        WriteFlipbook(writer, submesh.Flipbook);
        writer.Write(submesh.FlameAttachmentOrdinal);
        ValidateFallout4Lighting(submesh.Fallout4Lighting);
        writer.Write(submesh.Fallout4Lighting.HasValue);
        if (submesh.Fallout4Lighting is { } fallout4Lighting)
        {
            WriteVector4(writer, fallout4Lighting);
        }

        WriteStarfieldLayerStack(writer, submesh.StarfieldLayers);
        WritePresence(writer, submesh.StarfieldLayerRefusal is not null);
        if (submesh.StarfieldLayerRefusal is { } starfieldLayerRefusal)
        {
            WriteString(writer, starfieldLayerRefusal, MaxStringBytes);
        }
    }

    private static ReferenceDecodedSubmeshPayload12 ReadSubmesh(BinaryReader reader)
    {
        var vertexCount = ReadInt32(reader, 0, MaxVerticesPerSubmesh);
        var vertices = new GpuMeshUploader.GpuVertex[vertexCount];
        for (var i = 0; i < vertices.Length; i++)
        {
            vertices[i].Position = ReadVector3(reader);
            vertices[i].Normal = ReadVector3(reader);
            vertices[i].TexCoord = ReadVector2(reader);
            vertices[i].VertexColorRgba = reader.ReadUInt32();
            vertices[i].Tangent = ReadVector3(reader);
            vertices[i].Bitangent = ReadVector3(reader);
        }

        var indexCount = ReadInt32(reader, 0, MaxIndicesPerSubmesh);
        var indices = new ushort[indexCount];
        for (var i = 0; i < indices.Length; i++)
        {
            indices[i] = reader.ReadUInt16();
        }

        var diffuseTexturePath = ReadNullableString(reader, MaxStringBytes);
        var normalMapTexturePath = ReadNullableString(reader, MaxStringBytes);
        var hasBump = reader.ReadBoolean();
        var alphaRenderModeValue = reader.ReadInt32();
        if (!Enum.IsDefined(typeof(NifAlphaRenderMode), alphaRenderModeValue))
        {
            throw new InvalidDataException("Invalid alpha render mode in decoded mesh cache.");
        }

        var payload = new ReferenceDecodedSubmeshPayload12(
            vertices,
            indices,
            diffuseTexturePath,
            normalMapTexturePath,
            hasBump,
            (NifAlphaRenderMode)alphaRenderModeValue,
            reader.ReadBoolean(),
            reader.ReadBoolean(),
            reader.ReadSingle(),
            reader.ReadByte(),
            reader.ReadByte(),
            reader.ReadByte(),
            reader.ReadSingle(),
            reader.ReadBoolean(),
            reader.ReadBoolean(),
            ReadVector3(reader),
            reader.ReadSingle(),
            reader.ReadBoolean(),
            ReadVector3(reader),
            reader.ReadSingle(),
            reader.ReadBoolean(),
            reader.ReadBoolean(),
            reader.ReadBoolean(),
            ReadNullableString(reader, MaxStringBytes),
            ReadNullableString(reader, MaxStringBytes),
            reader.ReadSingle(),
            reader.ReadBoolean(),
            ReadVector3(reader),
            ReadVector4(reader),
            reader.ReadBoolean(),
            ReadNullableString(reader, MaxStringBytes),
            reader.ReadSingle(),
            reader.ReadSingle(),
            ReadVector2(reader),
            reader.ReadBoolean(),
            ReadVector2(reader),
            reader.ReadBoolean() ? ReadSubmeshSkin(reader) : null,
            reader.ReadBoolean(),
            reader.ReadBoolean(),
            reader.ReadBoolean(),
            reader.ReadSingle(),
            ReadMaterialAlphaController(reader),
            ReadPhysicsLiteSway(reader),
            reader.ReadBoolean(),
            ReadNullableString(reader, MaxStringBytes),
            ReadVector3(reader),
            reader.ReadSingle(),
            reader.ReadBoolean(),
            ReadNullableString(reader, MaxStringBytes),
            ReadNullableString(reader, MaxStringBytes),
            reader.ReadSingle(),
            reader.ReadBoolean(),
            ReadNullableString(reader, MaxStringBytes),
            (FnvClassicBasicShaderMode)reader.ReadByte(),
            reader.ReadInt32(),
            (NifBillboardMode)reader.ReadUInt16(),
            reader.ReadBoolean(),
            reader.ReadBoolean(),
            reader.ReadBoolean() ? ReadVector3(reader) : null,
            ReadRigidNodeAnimation(reader),
            reader.ReadBoolean(),
            ReadStarfieldMaterialColor(reader),
            ReadStarfieldMaterialAlpha(reader),
            ReadNullableString(reader, MaxStringBytes),
            ReadVector3(reader),
            reader.ReadBoolean(),
            reader.ReadSingle(),
            reader.ReadBoolean(),
            reader.ReadBoolean(),
            ReadNullableString(reader, MaxStringBytes),
            reader.ReadBoolean() ? ReadMatrix(reader) : null,
            reader.ReadBoolean(),
            ReadFlipbook(reader),
            ReadInt32(reader, -1, int.MaxValue),
            reader.ReadBoolean() ? ReadVector4(reader) : null,
            StarfieldLayers: ReadStarfieldLayerStack(reader),
            StarfieldLayerRefusal: ReadPresence(reader) ? ReadString(reader, MaxStringBytes) : null);
        if (!Enum.IsDefined(payload.ClassicBasicShaderMode))
        {
            throw new InvalidDataException("Invalid FNV classic basic shader mode in decoded mesh cache.");
        }

        if (payload.SourceBlockIndex < -1)
        {
            throw new InvalidDataException("Invalid source shape block index in decoded mesh cache.");
        }

        if (!Enum.IsDefined(payload.BillboardMode))
        {
            throw new InvalidDataException("Invalid NIF billboard mode in decoded mesh cache.");
        }

        ValidateBillboardNodeFrame(payload.IsBillboard, payload.BillboardMode, payload.BillboardNodeFrame);
        ValidateBgsmEmission(payload.BgsmGlowMapTexturePath, payload.BgsmEmissionColor);
        ValidateFallout4Lighting(payload.Fallout4Lighting);
        if (!float.IsFinite(payload.ExternalEmittanceInfluence))
        {
            throw new InvalidDataException("Decoded mesh cache has invalid external-emittance influence.");
        }

        return payload;
    }

    // v105: a Fallout 4 lighting constant is finite in every lane (Fallout4MaterialPrecedence takes a non-finite stored
    // scalar as 0, so a non-finite value here is corruption).
    private static void ValidateFallout4Lighting(Vector4? value)
    {
        if (value is { } lighting &&
            (!float.IsFinite(lighting.X) || !float.IsFinite(lighting.Y) ||
             !float.IsFinite(lighting.Z) || !float.IsFinite(lighting.W)))
        {
            throw new InvalidDataException("Decoded mesh cache has a non-finite Fallout 4 lighting constant.");
        }
    }

    // v106 (SF-LAYERS Part B): the interpreted layer-stack record, written field by field in SPEC 4.2 item 14's order.
    // A presence byte is 0 for null and 1 for a value that follows; any other byte, a count out of range or a truncated
    // record throws inside the reader, which DiskBlobCache reports as a miss. There is no white bit: a drawn stack whose
    // .mesh has no COLOR stream already holds white in its vertices, and every constant is stored as the draw holds it.
    // v108 (SF-LAYERS part-b2): one more flag byte closes each layer and each blender, SamplesSecondUv (the element
    // samples UV channel Two; on a mesh without the second set the shader reads the game's default (0, 1)).
    private static void WriteStarfieldLayerStack(BinaryWriter writer, StarfieldLayerStackDraw? draw)
    {
        WritePresence(writer, draw is not null);
        if (draw is null)
        {
            return;
        }

        ValidateRange(draw.DrawnCount, MinStarfieldLayerStackDrawnCount, MaxStarfieldLayerStackDrawnCount,
            nameof(draw.DrawnCount));
        if (draw.Layers.Count != draw.DrawnCount || draw.Blenders.Count != draw.DrawnCount - 1)
        {
            throw new InvalidDataException(
                "Decoded mesh cache refuses a Starfield layer-stack record whose lists do not match its drawn count.");
        }

        ValidateRange(draw.Notes.Count, 0, MaxStarfieldLayerStackNotes, nameof(draw.Notes));
        writer.Write(draw.DrawnCount);
        writer.Write(draw.Layers.Count);
        writer.Write(draw.Blenders.Count);
        foreach (var layer in draw.Layers)
        {
            WriteStarfieldMaterialSlot(writer, layer.Color);
            WriteStarfieldMaterialSlot(writer, layer.Normal);
            writer.Write(layer.TintLerp);
            writer.Write(layer.TintFromVertex);
            writer.Write(layer.TintRgba8);
            writer.Write(layer.NormalIntensity);
            WriteVector4(writer, layer.UvTransform);
            writer.Write(layer.Clamp);
            WriteOptionalUInt32(writer, layer.ColorConstant);
            WriteOptionalUInt32(writer, layer.NormalConstant);
            writer.Write(layer.SamplesSecondUv);
        }

        foreach (var blender in draw.Blenders)
        {
            // The merge input's eight members in declaration order (StarfieldMergeBlenderInput), Mask third.
            var input = blender.Input;
            writer.Write((int)input.Operator);
            writer.Write(input.Flags);
            writer.Write(input.Mask);
            writer.Write(input.Intensity);
            writer.Write(input.Channels);
            writer.Write(input.Position);
            writer.Write(input.Contrast);
            writer.Write(input.VertexChannel);
            WriteStarfieldMaterialSlot(writer, blender.Mask);
            WriteOptionalUInt32(writer, blender.MaskConstant);
            WriteVector4(writer, blender.UvTransform);
            writer.Write(blender.Clamp);
            writer.Write(blender.SamplesSecondUv);
        }

        writer.Write(draw.Notes.Count);
        foreach (var note in draw.Notes)
        {
            WriteString(writer, note, MaxStringBytes);
        }
    }

    /// <summary>Reads a v108 layer-stack record (v106's plus the SamplesSecondUv bytes), or null for an absence.</summary>
    /// <param name="reader">The cache payload reader, retained by the caller.</param>
    /// <returns>A record with newly allocated lists, equal field by field to the one written.</returns>
    /// <exception cref="InvalidDataException">A presence byte, a flag byte, a count or an operator is invalid.</exception>
    /// <exception cref="EndOfStreamException">The payload ends before the record is complete.</exception>
    private static StarfieldLayerStackDraw? ReadStarfieldLayerStack(BinaryReader reader)
    {
        if (!ReadPresence(reader))
        {
            return null;
        }

        var drawnCount = ReadInt32(reader, MinStarfieldLayerStackDrawnCount, MaxStarfieldLayerStackDrawnCount);
        var layers = new StarfieldDrawLayer[ReadInt32(reader, drawnCount, drawnCount)];
        var blenders = new StarfieldDrawBlender[ReadInt32(reader, drawnCount - 1, drawnCount - 1)];
        for (var i = 0; i < layers.Length; i++)
        {
            layers[i] = new StarfieldDrawLayer(
                ReadStarfieldMaterialSlot(reader),
                ReadStarfieldMaterialSlot(reader),
                ReadFlagByte(reader),
                ReadFlagByte(reader),
                reader.ReadUInt32(),
                reader.ReadSingle(),
                ReadVector4(reader),
                ReadFlagByte(reader),
                ReadOptionalUInt32(reader),
                ReadOptionalUInt32(reader),
                ReadFlagByte(reader));
        }

        for (var i = 0; i < blenders.Length; i++)
        {
            var operatorValue = ReadInt32(reader, byte.MinValue, byte.MaxValue);
            if (!Enum.IsDefined((StarfieldMergeOperator)operatorValue))
            {
                throw new InvalidDataException("Invalid Starfield layer-stack operator in decoded mesh cache.");
            }

            var input = new StarfieldMergeBlenderInput(
                (StarfieldMergeOperator)operatorValue,
                reader.ReadUInt32(),
                reader.ReadSingle(),
                reader.ReadSingle(),
                reader.ReadUInt32(),
                reader.ReadSingle(),
                reader.ReadSingle(),
                reader.ReadInt32());
            blenders[i] = new StarfieldDrawBlender(
                input,
                ReadStarfieldMaterialSlot(reader),
                ReadOptionalUInt32(reader),
                ReadVector4(reader),
                ReadFlagByte(reader),
                ReadFlagByte(reader));
        }

        var notes = new string[ReadInt32(reader, 0, MaxStarfieldLayerStackNotes)];
        for (var i = 0; i < notes.Length; i++)
        {
            notes[i] = ReadString(reader, MaxStringBytes);
        }

        return new StarfieldLayerStackDraw(drawnCount, layers, blenders, notes);
    }

    // v106: a slot as (path presence byte, path string; replacement presence byte, uint32 RGBA).
    private static void WriteStarfieldMaterialSlot(BinaryWriter writer, StarfieldMaterialSlot slot)
    {
        WritePresence(writer, slot.TexturePath is not null);
        if (slot.TexturePath is { } path)
        {
            WriteString(writer, path, MaxStringBytes);
        }

        WriteOptionalUInt32(writer, slot.ReplacementRgba);
    }

    private static StarfieldMaterialSlot ReadStarfieldMaterialSlot(BinaryReader reader)
    {
        var path = ReadPresence(reader) ? ReadString(reader, MaxStringBytes) : null;
        return new StarfieldMaterialSlot(path, ReadOptionalUInt32(reader));
    }

    private static void WriteOptionalUInt32(BinaryWriter writer, uint? value)
    {
        WritePresence(writer, value.HasValue);
        if (value is { } present)
        {
            writer.Write(present);
        }
    }

    private static uint? ReadOptionalUInt32(BinaryReader reader)
    {
        return ReadPresence(reader) ? reader.ReadUInt32() : null;
    }

    // A presence byte: 0 for null, 1 for a value that follows (BinaryWriter writes a bool as exactly that byte).
    private static void WritePresence(BinaryWriter writer, bool present)
    {
        writer.Write(present);
    }

    private static bool ReadPresence(BinaryReader reader)
    {
        return reader.ReadByte() switch
        {
            0 => false,
            1 => true,
            _ => throw new InvalidDataException("Invalid presence byte in a decoded mesh cache Starfield record.")
        };
    }

    // A flag of the record (TintLerp, TintFromVertex, Clamp; SamplesSecondUv since v108): one byte, 0 or 1 as
    // written; any other byte is corruption, never read as true the way BinaryReader.ReadBoolean would.
    private static bool ReadFlagByte(BinaryReader reader)
    {
        return reader.ReadByte() switch
        {
            0 => false,
            1 => true,
            _ => throw new InvalidDataException("Invalid flag byte in a decoded mesh cache Starfield record.")
        };
    }

    // v101: only a TES4 rotate-about-up billboard (modes 1 and 5) carries a node frame, and every element is finite.
    private static void ValidateBillboardNodeFrame(bool isBillboard, NifBillboardMode mode, Matrix4x4? frame)
    {
        if (frame is not { } value)
        {
            return;
        }

        if (!isBillboard || !NifBillboardFacing.UsesNodeFrame(mode))
        {
            throw new InvalidDataException(
                "Decoded mesh cache has a billboard node frame on a submesh that does not face in a node frame.");
        }

        if (!float.IsFinite(value.M11) || !float.IsFinite(value.M12) || !float.IsFinite(value.M13) ||
            !float.IsFinite(value.M14) || !float.IsFinite(value.M21) || !float.IsFinite(value.M22) ||
            !float.IsFinite(value.M23) || !float.IsFinite(value.M24) || !float.IsFinite(value.M31) ||
            !float.IsFinite(value.M32) || !float.IsFinite(value.M33) || !float.IsFinite(value.M34) ||
            !float.IsFinite(value.M41) || !float.IsFinite(value.M42) || !float.IsFinite(value.M43) ||
            !float.IsFinite(value.M44))
        {
            throw new InvalidDataException("Decoded mesh cache has a non-finite billboard node frame.");
        }
    }

    private static void ValidateBgsmEmission(string? glowMapTexturePath, Vector3 emissionColor)
    {
        if (!IsFinite(emissionColor) || emissionColor.X < 0f || emissionColor.Y < 0f ||
            emissionColor.Z < 0f)
        {
            throw new InvalidDataException("Decoded mesh cache has invalid BGSM emission color.");
        }

        if (emissionColor == Vector3.Zero && glowMapTexturePath is not null)
        {
            throw new InvalidDataException("Decoded mesh cache has a BGSM glow map without active emission.");
        }
    }

    private static void WriteStarfieldMaterialColor(
        BinaryWriter writer,
        StarfieldMaterialColorRenderState state)
    {
        ValidateStarfieldMaterialColor(state);
        writer.Write((byte)state.Mode);
        WriteVector4(writer, state.LinearTint);
    }

    private static StarfieldMaterialColorRenderState ReadStarfieldMaterialColor(BinaryReader reader)
    {
        var state = new StarfieldMaterialColorRenderState(
            (StarfieldMaterialColorRenderMode)reader.ReadByte(),
            ReadVector4(reader));
        ValidateStarfieldMaterialColor(state);
        return state;
    }

    private static void ValidateStarfieldMaterialColor(StarfieldMaterialColorRenderState state)
    {
        var valid = state.Mode switch
        {
            StarfieldMaterialColorRenderMode.None => state.LinearTint == Vector4.Zero,
            StarfieldMaterialColorRenderMode.ConstantLerp =>
                IsNormalizedFinite(state.LinearTint.X) &&
                IsNormalizedFinite(state.LinearTint.Y) &&
                IsNormalizedFinite(state.LinearTint.Z) &&
                IsNormalizedFinite(state.LinearTint.W) &&
                state.LinearTint.W > 0f,
            StarfieldMaterialColorRenderMode.VertexLerp => state.LinearTint == Vector4.Zero,
            // v106 (SF-LAYERS Part B, B17): a layer-stack candidate's base-layer fallback. Constant Multiply holds
            // today's stream byte / 255 in rgb (white when today's policy writes no stream) and 1 in w; vertex
            // Multiply reads the raw vertex color and carries no constant.
            StarfieldMaterialColorRenderMode.ConstantMultiply =>
                IsNormalizedFinite(state.LinearTint.X) &&
                IsNormalizedFinite(state.LinearTint.Y) &&
                IsNormalizedFinite(state.LinearTint.Z) &&
                state.LinearTint.W == 1f,
            StarfieldMaterialColorRenderMode.VertexMultiply => state.LinearTint == Vector4.Zero,
            _ => false
        };
        if (!valid)
        {
            throw new InvalidDataException("Invalid Starfield material color state in decoded mesh cache.");
        }
    }

    private static void WriteStarfieldMaterialAlpha(
        BinaryWriter writer,
        StarfieldMaterialAlphaRenderState state)
    {
        ValidateStarfieldMaterialAlpha(state);
        writer.Write((byte)state.Mode);
        writer.Write(state.AlphaTestThreshold);
    }

    private static StarfieldMaterialAlphaRenderState ReadStarfieldMaterialAlpha(BinaryReader reader)
    {
        var state = new StarfieldMaterialAlphaRenderState(
            (StarfieldMaterialAlphaRenderMode)reader.ReadByte(),
            reader.ReadSingle());
        ValidateStarfieldMaterialAlpha(state);
        return state;
    }

    private static void ValidateStarfieldMaterialAlpha(StarfieldMaterialAlphaRenderState state)
    {
        var valid = state.Mode switch
        {
            // Round-trip validation of bytes this cache itself wrote: None stores exactly 0f.
            StarfieldMaterialAlphaRenderMode.None => state.AlphaTestThreshold is 0f,
            StarfieldMaterialAlphaRenderMode.Layer0OpacityCutout =>
                float.IsFinite(state.AlphaTestThreshold) &&
                state.AlphaTestThreshold > 0f &&
                state.AlphaTestThreshold < 1f,
            _ => false
        };
        if (!valid)
        {
            throw new InvalidDataException("Invalid Starfield material alpha state in decoded mesh cache.");
        }
    }

    private static bool IsNormalizedFinite(float value)
    {
        return float.IsFinite(value) && value is >= 0f and <= 1f;
    }

    private static void WritePhysicsLiteSway(
        BinaryWriter writer, PhysicsLiteSwayDescriptor? descriptor)
    {
        writer.Write(descriptor.HasValue);
        if (descriptor is not { } sway)
        {
            return;
        }

        writer.Write(sway.ConstraintBlockIndex);
        WriteVector3(writer, sway.Pivot);
        WriteVector3(writer, sway.Axis);
        writer.Write(sway.MinimumAngle);
        writer.Write(sway.MaximumAngle);
        writer.Write(sway.AmplitudeFraction);
        writer.Write(sway.CyclesPerSecond);
    }

    private static void WriteRigidNodeAnimation(BinaryWriter writer, NifRigidNodeAnimation? track)
    {
        writer.Write(track is not null);
        if (track is null)
        {
            return;
        }

        writer.Write(track.ClipStart);
        writer.Write(track.ClipLength);
        writer.Write(track.Loops);
        writer.Write(track.SamplesPerSecond);
        writer.Write(track.SampleCount);
        for (var i = 0; i < track.SampleCount; i++)
        {
            var rotation = track.Rotations[i];
            writer.Write(rotation.X);
            writer.Write(rotation.Y);
            writer.Write(rotation.Z);
            writer.Write(rotation.W);
            WriteVector3(writer, track.Translations[i]);
            WriteVector3(writer, track.Scales[i]);
        }
    }

    private static NifRigidNodeAnimation? ReadRigidNodeAnimation(BinaryReader reader)
    {
        if (!reader.ReadBoolean())
        {
            return null;
        }

        var clipStart = reader.ReadSingle();
        var clipLength = reader.ReadSingle();
        var loops = reader.ReadBoolean();
        var samplesPerSecond = reader.ReadSingle();
        var sampleCount = ReadInt32(reader, 0, MaxRigidNodeAnimationSamples);
        var rotations = new Quaternion[sampleCount];
        var translations = new Vector3[sampleCount];
        var scales = new Vector3[sampleCount];
        for (var i = 0; i < sampleCount; i++)
        {
            rotations[i] = new Quaternion(
                reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
            translations[i] = ReadVector3(reader);
            scales[i] = ReadVector3(reader);
        }

        if (!float.IsFinite(clipStart) || !float.IsFinite(clipLength) || clipLength <= 0f ||
            !float.IsFinite(samplesPerSecond) || samplesPerSecond <= 0f)
        {
            throw new InvalidDataException("Invalid rigid-node animation track in decoded mesh cache.");
        }

        return new NifRigidNodeAnimation(
            clipStart, clipLength, loops, samplesPerSecond, rotations, translations, scales);
    }

    private static PhysicsLiteSwayDescriptor? ReadPhysicsLiteSway(BinaryReader reader)
    {
        if (!reader.ReadBoolean())
        {
            return null;
        }

        var descriptor = new PhysicsLiteSwayDescriptor(
            reader.ReadInt32(),
            ReadVector3(reader),
            ReadVector3(reader),
            reader.ReadSingle(),
            reader.ReadSingle(),
            reader.ReadSingle(),
            reader.ReadSingle());
        if (descriptor.ConstraintBlockIndex < 0 ||
            !IsFinite(descriptor.Pivot) ||
            !IsFinite(descriptor.Axis) || descriptor.Axis.LengthSquared() < 1e-8f ||
            !float.IsFinite(descriptor.MinimumAngle) ||
            !float.IsFinite(descriptor.MaximumAngle) ||
            descriptor.MinimumAngle > descriptor.MaximumAngle ||
            !float.IsFinite(descriptor.AmplitudeFraction) ||
            descriptor.AmplitudeFraction <= 0f || descriptor.AmplitudeFraction > 1f ||
            !float.IsFinite(descriptor.CyclesPerSecond) || descriptor.CyclesPerSecond <= 0f)
        {
            throw new InvalidDataException("Invalid FNV physics-lite descriptor in decoded mesh cache.");
        }

        return descriptor;
    }

    private static bool IsFinite(Vector3 value)
    {
        return float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
    }

    // v103: a played TES4 flipbook (NifFlipbookReader admits only playable controllers, so a stored one must be too).
    /// <summary>Writes an optional playable flipbook using the v103 decoded-mesh layout and admission limits.</summary>
    /// <param name="writer">The cache payload writer, retained by the caller.</param>
    /// <param name="flipbook">The descriptor to persist, or null for the absence marker.</param>
    /// <exception cref="InvalidDataException">The descriptor is unplayable, inconsistent or exceeds a cache limit.</exception>
    private static void WriteFlipbook(BinaryWriter writer, NifFlipbook? flipbook)
    {
        writer.Write(flipbook is not null);
        if (flipbook is null)
        {
            return;
        }

        var playback = flipbook.Playback;
        if (!playback.IsPlayable || playback.SourceCount != flipbook.FramePaths.Length)
        {
            throw new InvalidDataException("Decoded mesh cache refuses a flipbook that is not played.");
        }

        ValidateRange(flipbook.FramePaths.Length, 1, NifPropertyControllerReader.MaxFlipSources,
            nameof(flipbook.FramePaths));
        ValidateRange(playback.Keys.Length, 0, MaxKeysPerChannel, nameof(playback.Keys));
        writer.Write(flipbook.FramePaths.Length);
        foreach (var path in flipbook.FramePaths)
        {
            WriteNullableString(writer, path, MaxStringBytes);
        }

        writer.Write(playback.Flags);
        writer.Write(playback.Frequency);
        writer.Write(playback.Phase);
        writer.Write(playback.StartTime);
        writer.Write(playback.StopTime);
        writer.Write((byte)playback.KeyType);
        writer.Write(playback.Keys.Length);
        foreach (var key in playback.Keys)
        {
            writer.Write(key.Time);
            writer.Write(key.Value);
        }

        writer.Write(playback.ConstantValue.HasValue);
        if (playback.ConstantValue is { } constantValue)
        {
            writer.Write(constantValue);
        }
    }

    /// <summary>Reads a v103 flipbook, bounding allocations and rejecting descriptors the live reader would not play.</summary>
    /// <param name="reader">The cache payload reader, retained by the caller.</param>
    /// <returns>A descriptor with newly allocated frame and key arrays, or null for an absence marker.</returns>
    /// <exception cref="InvalidDataException">A count, string, key kind or playback descriptor is invalid.</exception>
    /// <exception cref="EndOfStreamException">The payload ends before the descriptor is complete.</exception>
    private static NifFlipbook? ReadFlipbook(BinaryReader reader)
    {
        if (!reader.ReadBoolean())
        {
            return null;
        }

        var paths = new string?[ReadInt32(reader, 1, NifPropertyControllerReader.MaxFlipSources)];
        for (var i = 0; i < paths.Length; i++)
        {
            paths[i] = ReadNullableString(reader, MaxStringBytes);
        }

        var flags = reader.ReadUInt16();
        var frequency = reader.ReadSingle();
        var phase = reader.ReadSingle();
        var startTime = reader.ReadSingle();
        var stopTime = reader.ReadSingle();
        var keyTypeValue = reader.ReadByte();
        if (!Enum.IsDefined(typeof(NifKeyInterpolation), keyTypeValue))
        {
            throw new InvalidDataException("Invalid flipbook key type in decoded mesh cache.");
        }

        var keys = new NifFloatKey[ReadInt32(reader, 0, MaxKeysPerChannel)];
        for (var i = 0; i < keys.Length; i++)
        {
            keys[i] = new NifFloatKey(reader.ReadSingle(), reader.ReadSingle());
        }

        var constantValue = reader.ReadBoolean() ? reader.ReadSingle() : (float?)null;
        var playback = new NifFlipControllerPlayback(
            flags, frequency, phase, startTime, stopTime, (NifKeyInterpolation)keyTypeValue, keys, constantValue,
            paths.Length);
        if (!playback.IsPlayable)
        {
            throw new InvalidDataException("Decoded mesh cache holds a flipbook that is not played.");
        }

        return new NifFlipbook(paths, playback);
    }

    private static void WriteMaterialAlphaController(
        BinaryWriter writer, NifMaterialAlphaController? controller)
    {
        writer.Write(controller is not null);
        if (controller is null)
        {
            return;
        }

        ValidateRange(controller.Keys.Length, 0, MaxKeysPerChannel, nameof(controller.Keys));
        writer.Write(controller.MaterialPropertyRef);
        WriteNullableString(writer, controller.TargetName, MaxStringBytes);
        writer.Write((byte)controller.Interpolation);
        writer.Write(controller.Keys.Length);
        foreach (var key in controller.Keys)
        {
            writer.Write(key.Time);
            writer.Write(key.Value);
        }

        writer.Write(controller.ConstantValue.HasValue);
        if (controller.ConstantValue is { } constantValue)
        {
            writer.Write(constantValue);
        }

        WriteAlphaClock(writer, controller.SequenceClock);
        WriteAlphaClock(writer, controller.ControllerClock);
    }

    private static NifMaterialAlphaController? ReadMaterialAlphaController(BinaryReader reader)
    {
        if (!reader.ReadBoolean())
        {
            return null;
        }

        var materialPropertyRef = reader.ReadInt32();
        var targetName = ReadNullableString(reader, MaxStringBytes) ?? string.Empty;
        var interpolationValue = reader.ReadByte();
        if (!Enum.IsDefined(typeof(NifKeyInterpolation), interpolationValue))
        {
            throw new InvalidDataException("Invalid material-alpha interpolation in decoded mesh cache.");
        }

        var keys = new NifFloatKey[ReadInt32(reader, 0, MaxKeysPerChannel)];
        for (var i = 0; i < keys.Length; i++)
        {
            keys[i] = new NifFloatKey(reader.ReadSingle(), reader.ReadSingle());
        }

        var constantValue = reader.ReadBoolean() ? reader.ReadSingle() : (float?)null;
        return new NifMaterialAlphaController(
            materialPropertyRef,
            targetName,
            (NifKeyInterpolation)interpolationValue,
            keys,
            constantValue,
            ReadAlphaClock(reader),
            ReadAlphaClock(reader));
    }

    private static void WriteAlphaClock(BinaryWriter writer, NifAlphaControllerClock clock)
    {
        writer.Write(clock.Frequency);
        writer.Write(clock.Phase);
        writer.Write(clock.StartTime);
        writer.Write(clock.StopTime);
        writer.Write((byte)clock.Cycle);
    }

    private static NifAlphaControllerClock ReadAlphaClock(BinaryReader reader)
    {
        var frequency = reader.ReadSingle();
        var phase = reader.ReadSingle();
        var startTime = reader.ReadSingle();
        var stopTime = reader.ReadSingle();
        var cycleValue = reader.ReadByte();
        if (cycleValue > (byte)NifCycleType.Clamp)
        {
            throw new InvalidDataException("Invalid material-alpha cycle type in decoded mesh cache.");
        }

        return new NifAlphaControllerClock(
            frequency, phase, startTime, stopTime, (NifCycleType)cycleValue);
    }

    private static NifSubmeshSkin ReadSubmeshSkin(BinaryReader reader)
    {
        var vertexCount = ReadInt32(reader, 1, MaxVerticesPerSubmesh);
        var basePositions = new float[vertexCount * 3];
        for (var i = 0; i < basePositions.Length; i++) basePositions[i] = reader.ReadSingle();

        float[]? baseNormals = null;
        if (reader.ReadBoolean())
        {
            baseNormals = new float[vertexCount * 3];
            for (var i = 0; i < baseNormals.Length; i++) baseNormals[i] = reader.ReadSingle();
        }

        var boneCount = ReadInt32(reader, 1, MaxAnimBones);
        var inverseBinds = new Matrix4x4[boneCount];
        for (var i = 0; i < boneCount; i++) inverseBinds[i] = ReadMatrix(reader);

        var skinBoneToAnimBone = new int[boneCount];
        for (var i = 0; i < boneCount; i++) skinBoneToAnimBone[i] = reader.ReadInt32();

        var boneIndices = reader.ReadBytes(vertexCount * 4);
        if (boneIndices.Length != vertexCount * 4)
        {
            throw new InvalidDataException("Truncated skin bone indices in decoded mesh cache.");
        }

        var boneWeights = new float[vertexCount * 4];
        for (var i = 0; i < boneWeights.Length; i++) boneWeights[i] = reader.ReadSingle();

        return new NifSubmeshSkin(
            basePositions, baseNormals, inverseBinds, skinBoneToAnimBone, boneIndices, boneWeights);
    }

    private static void WriteVector2(BinaryWriter writer, Vector2 value)
    {
        writer.Write(value.X);
        writer.Write(value.Y);
    }

    private static Vector2 ReadVector2(BinaryReader reader)
    {
        return new Vector2(reader.ReadSingle(), reader.ReadSingle());
    }

    private static void ValidateQuadraticVectorKey(NifVec3Key key, NifKeyInterpolation interpolation)
    {
        if (key.HasQuadraticTangents &&
            (interpolation != NifKeyInterpolation.Quadratic || !float.IsFinite(key.Time) ||
             !NifQuadraticVectorCurve.IsFiniteAuthored(key.Value) ||
             !NifQuadraticVectorCurve.IsFiniteAuthored(key.Forward) ||
             !NifQuadraticVectorCurve.IsFiniteAuthored(key.Backward)))
        {
            throw new InvalidDataException("Invalid authored quadratic Vector3 key in decoded animation cache.");
        }
    }

    private static void WriteVector3(BinaryWriter writer, Vector3 value)
    {
        writer.Write(value.X);
        writer.Write(value.Y);
        writer.Write(value.Z);
    }

    private static Vector3 ReadVector3(BinaryReader reader)
    {
        return new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
    }

    private static void WriteVector4(BinaryWriter writer, Vector4 value)
    {
        writer.Write(value.X);
        writer.Write(value.Y);
        writer.Write(value.Z);
        writer.Write(value.W);
    }

    private static Vector4 ReadVector4(BinaryReader reader)
    {
        return new Vector4(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
    }

    private static void WriteQuaternion(BinaryWriter writer, Quaternion value)
    {
        writer.Write(value.X);
        writer.Write(value.Y);
        writer.Write(value.Z);
        writer.Write(value.W);
    }

    private static Quaternion ReadQuaternion(BinaryReader reader)
    {
        return new Quaternion(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
    }

    private static void WriteMatrix(BinaryWriter writer, Matrix4x4 m)
    {
        writer.Write(m.M11);
        writer.Write(m.M12);
        writer.Write(m.M13);
        writer.Write(m.M14);
        writer.Write(m.M21);
        writer.Write(m.M22);
        writer.Write(m.M23);
        writer.Write(m.M24);
        writer.Write(m.M31);
        writer.Write(m.M32);
        writer.Write(m.M33);
        writer.Write(m.M34);
        writer.Write(m.M41);
        writer.Write(m.M42);
        writer.Write(m.M43);
        writer.Write(m.M44);
    }

    private static Matrix4x4 ReadMatrix(BinaryReader reader)
    {
        return new Matrix4x4(
            reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(),
            reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(),
            reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(),
            reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
    }
}

/// <summary>A disk-cache entry for a decoded reference mesh: the payload, or a negative (known-empty) marker.</summary>
internal readonly record struct ReferenceDecodedMeshDiskCacheEntry12(
    ReferenceDecodedMeshPayload12? Mesh,
    bool IsNegative);

/// <summary>
///     A decoded reference mesh ready to cache/upload: its submeshes, collision provenance plus
///     optional geometry, and the keyframe animation rig for animated statics.
/// </summary>
internal sealed record ReferenceDecodedMeshPayload12(
    IReadOnlyList<ReferenceDecodedSubmeshPayload12> Submeshes,
    Vector3[]? CollisionPositions = null,
    int[]? CollisionTriangles = null,
    HavokCollisionProvenance CollisionProvenance = HavokCollisionProvenance.AbsentOrUnsupported,
    NifMeshAnimation? Animation = null,
    // Source provenance (v46+), independent of whether the static bake produced a cloud submesh.
    bool ContainsParticleSource = false);

/// <summary>One decoded submesh: its vertices/indices, texture paths, and resolved alpha/specular/billboard render state.</summary>
internal sealed record ReferenceDecodedSubmeshPayload12(
    GpuMeshUploader.GpuVertex[] Vertices,
    ushort[] Indices,
    string? DiffuseTexturePath,
    string? NormalMapTexturePath,
    bool HasBump,
    NifAlphaRenderMode AlphaRenderMode,
    bool AlphaBlend,
    bool AlphaTest,
    float AlphaTestThreshold,
    byte AlphaTestFunction,
    byte SrcBlendMode,
    byte DstBlendMode,
    float MaterialAlpha,
    bool DoubleSided,
    bool IsEmissive,
    Vector3 LocalBoundsCenter,
    float LocalBoundsRadius,
    bool IsBillboard,
    Vector3 SpecularColor = default,
    float Glossiness = 0f,
    bool SpecularEnabled = false,
    bool IsLeafBillboard = false,
    bool DepthWritingBlend = false,
    string? SpecularMapTexturePath = null,
    string? GradientMapTexturePath = null,
    float GradientMapV = 0f,
    bool IsDecal = false,
    Vector3 EffectTint = default,
    Vector4 EffectFalloffParams = default,
    bool HasEffectFalloff = false,
    string? EnvironmentMapTexturePath = null,
    float EnvironmentMapScale = 0f,
    float EnvironmentMapSmoothness = 0f,
    // TES3 NiUVController constant scroll (v32+): UV units/second, zero = static.
    Vector2 UvScrollVelocity = default,
    // SpeedTree bark/frond route + TREE.CNAM per-tree phase multipliers (v40+).
    bool IsSpeedTreeBranch = false,
    Vector2 SpeedTreeWindSpeeds = default,
    // CPU skinning inputs for keyframe playback (v32+); null for unskinned submeshes.
    NifSubmeshSkin? Skin = null,
    // BGSM/BGEM TileU/TileV normalized to sampler clamp state (v42+).
    bool ClampTextureU = false,
    bool ClampTextureV = false,
    // Baked particle-cloud marker (v43+); drives per-quad camera sorting at draw time.
    bool IsParticleCloud = false,
    // Authored BSEffect soft-intersection depth (v48+); zero means no serialized depth.
    float SoftParticleFalloffDepth = 0f,
    // Manager-driven material opacity (v49+).
    NifMaterialAlphaController? MaterialAlphaController = null,
    // Strict FNV BS34 ambient hinge/ragdoll route (v51+), already in baked root-local coordinates.
    PhysicsLiteSwayDescriptor? PhysicsLiteSway = null,
    // Classic FO3/FNV Lighting30 material emission/glow route (v52+).
    bool IsLighting30 = false,
    string? Lighting30GlowMapTexturePath = null,
    Vector3 Lighting30EmissionColor = default,
    float Lighting30EmissionMultiplier = 1f,
    // TallGrassShaderProperty identity (v53+). VertexColor.w is its raw wind weight.
    bool IsTallGrass = false,
    // Classic FO3/FNV PP-lighting environment pass (v54+), distinct from FO4 BGSM _s semantics.
    string? ClassicEnvironmentMapTexturePath = null,
    string? ClassicEnvironmentMaskTexturePath = null,
    float ClassicEnvironmentMapScale = 0f,
    bool ClassicEnvironmentMapUsesWindowReflection = false,
    // Classic simple-parallax height map (v55+); bit-28 POM is excluded before persistence.
    string? ClassicParallaxHeightMapTexturePath = null,
    // Audit-only PC-final SLS1009/SLS1013 identity (v57+), with all-vertex validity in v58,
    // static/effective-path scope in v59, authored transformed-basis magnitudes in v60, and raw
    // type-1/non-skinned/non-single-pass scope in v62. Active retail ADT reuses it only as its
    // strict ordinary-material/vertex-color discriminator.
    FnvClassicBasicShaderMode ClassicBasicShaderMode = FnvClassicBasicShaderMode.None,
    // Stable source shape provenance (v63+); -1 means unavailable.
    int SourceBlockIndex = -1,
    // Authored NiBillboardNode mode (v64+). RotateAboutUp preserves pre-v64 behavior.
    NifBillboardMode BillboardMode = NifBillboardMode.RotateAboutUp,
    // ENGINE z-write rule bits (v68+; see NifAlphaClassifier). Stream-only consumers.
    bool EngineZWriteOff = false,
    bool DepthTestOff = false,
    // Legacy NiMaterialProperty diffuse for untextured shapes (v72+); null when no material,
    // FO3+ stream, or emissive route. See NifMaterialDiffusePolicy.
    Vector3? MaterialDiffuse = null,
    // Rigid node-animated playback track (v78+): baked model-space delta samples for geometry
    // parented to controller-driven nodes without a skin (saloon sign chains, mill wheels).
    NifRigidNodeAnimation? RigidNodeAnimation = null,
    // TES3/TES4-era NiTextureEffect ENVIRONMENT_MAP + CG_SPHERE_MAP marker (v79+): the classic
    // env texture is a 2D sphere map (view-space reflection lookup), never cube-promoted.
    bool ClassicEnvironmentMapIsSphereMap = false,
    // Starfield material-Lerp render state: constant (v82+) or exact vertex-driven (v88+).
    StarfieldMaterialColorRenderState StarfieldMaterialColor = default,
    // Starfield AlphaSettings cutout state (v83+), appended after material colour.
    StarfieldMaterialAlphaRenderState StarfieldMaterialAlpha = default,
    // Regular FO4/FO76 BGSM emissive term (v86+). The map is nullable because the material can
    // author a constant emissive color without a slot-2 texture.
    string? BgsmGlowMapTexturePath = null,
    Vector3 BgsmEmissionColor = default,
    // v92+: source shader state only; REFR XEMI color remains draw-time placement state.
    bool UsesExternalEmittance = false,
    float ExternalEmittanceInfluence = 1f,
    // v94+: vertex alpha is retained as TREE_ANIM wind data and excluded from pixel coverage.
    bool IsTreeAnimation = false,
    bool UsesOblivionOrdinarySpecularPolicy = false,
    string? OblivionHairLayerTexturePath = null,
    // v101+: TES4 rotate-about-up billboards (modes 1 and 5) only; the node frame Oblivion.exe faces the card in.
    Matrix4x4? BillboardNodeFrame = null,
    // v102+: FO3/FNV BSShaderNoLightingProperty identity for the per-family fog toggles (FNV-SKYFX, ClassicFogRule).
    bool IsNoLightingShader = false,
    // v103+: a played TES4 NiFlipController (design OB-FIRE2), or null.
    NifFlipbook? Flipbook = null,
    // v103+: a TES4 FlameNode attachment ordinal, or -1.
    int FlameAttachmentOrdinal = -1,
    // v105+: the Fallout 4 lighting constant (smoothness, specular scale, backlight, rolloff), or null (FO4-MATERIALS).
    Vector4? Fallout4Lighting = null,
    // v106: SF-LAYERS Part B. A drawn Starfield CE2 layer stack's interpreted record, or a refused stack's first
    // refusal text; each after a presence byte, in that order, after the Fallout 4 lighting block.
    StarfieldLayerStackDraw? StarfieldLayers = null,
    string? StarfieldLayerRefusal = null);
