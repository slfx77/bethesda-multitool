using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Collision;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Games.Sources;
using BethesdaMultitool.Tests.Core.Games.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

public sealed class ReferenceDecodedMeshDiskCache12Tests
{
    [Fact]
    public void DefaultCacheDirectories_AreUnderOsTempDirectory()
    {
        var tempRoot = Path.GetFullPath(Path.GetTempPath());
        if (!Path.EndsInDirectorySeparator(tempRoot))
        {
            tempRoot += Path.DirectorySeparatorChar;
        }

        var meshCache = ReferenceDiskCachePaths.ResolveDefaultCacheDirectory(
            "ReferenceDecodedMeshCache12",
            ReferenceDecodedMeshDiskCache12.DecoderVersion);
        var textureCache = ReferenceDiskCachePaths.ResolveDefaultCacheDirectory(
            "ReferenceDecodedTextureCache12",
            ReferenceDecodedTextureDiskCache12.DecoderVersion);

        Assert.StartsWith(tempRoot, Path.GetFullPath(meshCache), StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith(tempRoot, Path.GetFullPath(textureCache), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("BethesdaMultitool", meshCache, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("BethesdaMultitool", textureCache, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void StoreAndTryLoad_RoundTripsPositivePayload()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var payload = CreatePayload();

        cache.Store(metadata, null, payload);

        Assert.True(cache.TryLoad(metadata, null, out var entry));
        Assert.False(entry.IsNegative);
        Assert.NotNull(entry.Mesh);
        var mesh = entry.Mesh;

        var loaded = Assert.Single(mesh.Submeshes);
        Assert.Equal("textures\\foo.dds", loaded.DiffuseTexturePath);
        Assert.Equal("textures\\foo_n.dds", loaded.NormalMapTexturePath);
        Assert.True(loaded.HasBump);
        Assert.True(loaded.DoubleSided);
        Assert.Equal(NifAlphaRenderMode.Blend, loaded.AlphaRenderMode);
        Assert.Equal(0.5f, loaded.AlphaTestThreshold);
        Assert.Equal(7, loaded.SrcBlendMode);
        Assert.Equal(8, loaded.DstBlendMode);
        Assert.Equal(new Vector3(1, 2, 3), loaded.LocalBoundsCenter);
        Assert.Equal(4.5f, loaded.LocalBoundsRadius);
        Assert.True(loaded.IsBillboard);
        Assert.Equal(NifBillboardMode.AlwaysFaceCenter, loaded.BillboardMode);
        Assert.True(loaded.IsLeafBillboard);
        Assert.True(loaded.IsDecal);
        Assert.Equal(new Vector3(0.478f, 0.478f, 0.478f), loaded.EffectTint);
        Assert.True(loaded.UsesExternalEmittance);
        Assert.Equal(0.625f, loaded.ExternalEmittanceInfluence);
        Assert.Equal(new Vector4(0.98481f, 0.17365f, 1f, 0f), loaded.EffectFalloffParams);
        Assert.True(loaded.HasEffectFalloff);
        Assert.Equal(321f, loaded.SoftParticleFalloffDepth);
        Assert.NotNull(loaded.MaterialAlphaController);
        Assert.Equal("sStorm03:0", loaded.MaterialAlphaController.TargetName);
        Assert.Equal(0.5f, loaded.MaterialAlphaController.Sample(2.3333f), 3);
        var sway = Assert.IsType<PhysicsLiteSwayDescriptor>(loaded.PhysicsLiteSway);
        Assert.Equal(19, sway.ConstraintBlockIndex);
        Assert.Equal(new Vector3(-55.7041f, 0.05523f, -19.1407f), sway.Pivot);
        Assert.Equal(-Vector3.UnitY, sway.Axis);
        Assert.Equal(-MathF.PI / 2f, sway.MinimumAngle);
        Assert.Equal(MathF.PI / 2f, sway.MaximumAngle);
        Assert.True(loaded.IsLighting30);
        Assert.Equal("textures\\foo_g.dds", loaded.Lighting30GlowMapTexturePath);
        Assert.Equal(new Vector3(0.25f, 0.5f, 0.75f), loaded.Lighting30EmissionColor);
        Assert.Equal(2.5f, loaded.Lighting30EmissionMultiplier);
        Assert.Equal("textures\\foo_g.dds", loaded.BgsmGlowMapTexturePath);
        Assert.Equal(new Vector3(0.125f, 0.25f, 0.375f), loaded.BgsmEmissionColor);
        Assert.True(loaded.ClampTextureU);
        Assert.False(loaded.ClampTextureV);
        Assert.Equal(new ushort[] { 0, 1, 2 }, loaded.Indices);
        Assert.Equal(new Vector3(10, 20, 30), loaded.Vertices[0].Position);
        Assert.Equal(new Vector4(26f / 255f, 51f / 255f, 77f / 255f, 43f / 255f),
            loaded.Vertices[0].VertexColor);
        Assert.True(loaded.IsTallGrass);
        Assert.True(loaded.IsTreeAnimation);
        Assert.Equal("textures\\effects\\chrome_e.dds", loaded.ClassicEnvironmentMapTexturePath);
        Assert.Equal("textures\\foo_m.dds", loaded.ClassicEnvironmentMaskTexturePath);
        Assert.Equal(1.25f, loaded.ClassicEnvironmentMapScale);
        Assert.True(loaded.ClassicEnvironmentMapUsesWindowReflection);
        Assert.True(loaded.ClassicEnvironmentMapIsSphereMap);
        Assert.Null(loaded.ClassicParallaxHeightMapTexturePath);
        Assert.Equal(FnvClassicBasicShaderMode.Sls1013VertexColor, loaded.ClassicBasicShaderMode);
        Assert.Equal(41, loaded.SourceBlockIndex);
        // v68: the ENGINE z-write rule bits (EngineZWriteOff + DepthTestOff) joined the payload.
        // v69: triggered-FX rest-state resolve changed particle bake output (dormant emitters).
        // v71: EmitterActive bool bindings gate baked birth rates (NVNellisArtillery idle smoke).
        // v73: Havok provenance joined the payload; a default payload remains fallback-eligible.
        // v76: Starfield (bsVersion >= 170) NIFs decode for the first time — the payload shape is
        // unchanged, but every previously-cached Starfield entry is a stale NEGATIVE and must not be
        // served, so the version had to move.
        // v77: Starfield BSGeometry shapes with an EMPTY shader material name are dropped at
        // extraction (untexturable proxy/LOD shapes that rendered bright white); warm v76 entries
        // still contain those submeshes.
        // v78: rigid node-animated statics carry a baked delta-sample playback track.
        // v79: NiTextureEffect sphere-map marker appended after the rigid-anim track.
        // v80: vertex colour stored packed (R8G8B8A8_UNORM uint) instead of a float4 — a warm v79
        // entry holds 16 bytes where the reader now takes 4, so every later field in the vertex
        // stream would be misread.
        // v81: Starfield BSGeometry carries CDB-authorized Multiply tint with neutral alpha; warm
        // v80 payloads permanently lack that extracted color.
        // v82: constant Lerp appends CE2-expanded RGB plus its linear blend weight; warm v81
        // payloads lack the first-class operation. v83 adds distinct AlphaSettings cutout state;
        // v84 rejects flipbook layer materials from that static operation. v85 carries resolved
        // Starfield root-material two-sided state in the existing serialized DoubleSided field.
        // v86 appends regular BGSM emission plus its optional glow texture. v87 reclassifies decoded
        // Starfield Water-route geometry onto the existing water sentinel. v88 retains vertex-Lerp
        // RGBA and its mode. v89 bakes Starfield material UV transforms and reducible UVOffset loops
        // into the existing UV/scroll payload. v90 persists a compatible embedded TES3 reverse
        // controller clock instead of flattening it to ClipLoops. v91 drops Skyrim's bogus slot-1
        // NOR sentinel; v92 persists draw-time external-emittance eligibility/weight. v93 reparses
        // classic Skyrim's per-partition skin footers. v94 carries TREE_ANIM ancestry and retains
        // raw vertex alpha as wind data. v95 retains the reverse controller's exact selected track
        // subset for mixed TES3 graphs. This assertion pins every bump.
        Assert.True(loaded.EngineZWriteOff);
        Assert.True(loaded.DepthTestOff);
        Assert.Equal(HavokCollisionProvenance.AbsentOrUnsupported, mesh.CollisionProvenance);
        Assert.Equal(default, loaded.StarfieldMaterialColor);
        Assert.Equal(default, loaded.StarfieldMaterialAlpha);
        // v96: classic PC Oblivion tangent-extra recovery changes cached decoded vertex bases.
        // v97: strict ordinary TES4 source eligibility controls live normal-format specular.
        // v98: the independent TES4 actor-hair layer texture path joins the persistent payload.
        // v100: a Starfield .mesh without the optional meshlet + cull tail decodes instead of failing.
        // v101: TES4 lighting-mode-0 shapes decode emissive, the legacy NiStencilProperty Draw Mode is read from its
        // u32 field, and TES4 rotate-about-up billboards persist their node frame (FIRE-1).
        // v102: the FO3/FNV BSShaderNoLightingProperty identity persists for the per-family fog toggles (FNV-SKYFX).
        // v103: TES4 FlameNode attachments and NiFlipController playback join the payload (OB-FIRE2).
        // v104: Morrowind fixed-function rules: vertex-color routes, NiZBufferProperty bits, no specular, AvoidNode
        // shapes drawn (MW-K8).
        // v105: Fallout 4 BSLightingShaderProperty materials: the read precedence and the light-pass constant
        // (FO4-MATERIALS).
        // v106: a Starfield CE2 layer-stack candidate's raw COLOR, its base-layer fallback state and its stack record
        // (SF-LAYERS Part B).
        // v107: Fallout 4 BSMeshLODTriShape draws every step, Fallout4.exe's level 3 (FO4-MESHLOD). The assertion names
        // no exact value, so a later bump does not break it.
        // v108: Starfield layer stacks follow the game reads: white paint, UV channel Two, new refusal texts
        // (SF-LAYERS part-b2).
        // v109: Starfield VegetationStandard2Layer stacks draw standing still, the wind note first (SF-PLANTS-STILL).
        Assert.True(ReferenceDecodedMeshDiskCache12.DecoderVersion >= 107);
        Assert.Null(loaded.Fallout4Lighting);
        Assert.Null(loaded.StarfieldLayers);
        Assert.Null(loaded.StarfieldLayerRefusal);
        Assert.Null(loaded.BillboardNodeFrame);
        Assert.Null(loaded.Flipbook);
        Assert.Equal(-1, loaded.FlameAttachmentOrdinal);
    }

    [Fact]
    public void StoreAndTryLoad_RoundTripsTheFlipbookAndTheFlameOrdinal()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var playback = new NifFlipControllerPlayback(0x8, 1f, 3.21f, 0f, 1f, NifKeyInterpolation.Constant,
            [new NifFloatKey(0f, 0f), new NifFloatKey(0.5f, 1f), new NifFloatKey(1f, 1f)], null, 2);
        var flipbook = new NifFlipbook([@"textures\fire\a.dds", null], playback);
        var submesh = Assert.Single(CreatePayload().Submeshes) with
        {
            SourceBlockIndex = -1,
            Flipbook = flipbook,
            FlameAttachmentOrdinal = 2
        };

        cache.Store(metadata, null, CreatePayload() with { Submeshes = [submesh] });

        Assert.True(cache.TryLoad(metadata, null, out var entry));
        Assert.NotNull(entry.Mesh);
        var loaded = Assert.Single(entry.Mesh.Submeshes);
        Assert.Equal(2, loaded.FlameAttachmentOrdinal);
        var loadedFlipbook = Assert.IsType<NifFlipbook>(loaded.Flipbook);
        Assert.Equal(flipbook.FramePaths, loadedFlipbook.FramePaths);
        Assert.Equal(playback.Keys, loadedFlipbook.Playback.Keys);
        Assert.Equal(playback with { Keys = loadedFlipbook.Playback.Keys }, loadedFlipbook.Playback);
        // The fields before the flipbook still line up.
        Assert.Equal(submesh.OblivionHairLayerTexturePath, loaded.OblivionHairLayerTexturePath);
    }

    /// <summary>
    ///     FO4-MATERIALS: the Fallout 4 lighting constant round-trips after the flame ordinal, and the fields before it
    ///     still line up. Near miss: a reader that skipped the presence byte would read the constant as absent.
    /// </summary>
    [Fact]
    public void StoreAndTryLoad_RoundTripsTheFallout4LightingConstant()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var lighting = new Vector4(0.6f, 1.1f, 0.25f, 0.5f);
        var submesh = Assert.Single(CreatePayload().Submeshes) with
        {
            SourceBlockIndex = -1,
            FlameAttachmentOrdinal = 2,
            Fallout4Lighting = lighting
        };

        cache.Store(metadata, null, CreatePayload() with { Submeshes = [submesh] });

        Assert.True(cache.TryLoad(metadata, null, out var entry));
        Assert.NotNull(entry.Mesh);
        var loaded = Assert.Single(entry.Mesh.Submeshes);
        Assert.Equal(lighting, loaded.Fallout4Lighting);
        Assert.Equal(2, loaded.FlameAttachmentOrdinal);
        Assert.Equal(submesh.OblivionHairLayerTexturePath, loaded.OblivionHairLayerTexturePath);
    }

    /// <summary>Long, repeated and null frame paths retain a conservative charge after disk materialization.</summary>
    [Fact]
    public void FlipbookEstimateRetainedBytes_AccountsForPathsAcrossDiskRoundTrip()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        const int pathLength = 8192;
        var firstPath = new string('a', pathLength);
        var secondPath = new string('a', pathLength);
        Assert.NotSame(firstPath, secondPath);
        var playback = new NifFlipControllerPlayback(0x8, 1f, 0f, 0f, 1f, NifKeyInterpolation.Constant,
            [new NifFloatKey(0f, 0f), new NifFloatKey(1f, 3f)], null, 4);
        var flipbook = new NifFlipbook([firstPath, secondPath, null, firstPath], playback);
        var baseline = CreatePayload();
        var payload = baseline with
        {
            Submeshes = [Assert.Single(baseline.Submeshes) with { Flipbook = flipbook }]
        };
        var freshBytes = flipbook.EstimateRetainedBytes();

        // Three retained strings after deserialization, plus the frame references and key values. This is a
        // payload lower bound, independent of the estimator's object-header allowances.
        var retainedPayloadBytes = 3L * pathLength * sizeof(char) + 4L * IntPtr.Size + 2L * 2 * sizeof(float);
        Assert.True(freshBytes >= retainedPayloadBytes);
        cache.Store(metadata, null, payload);
        Assert.True(cache.TryLoad(metadata, null, out var entry));
        var loaded = Assert.IsType<ReferenceDecodedMeshPayload12>(entry.Mesh);
        var loadedFlipbook = Assert.IsType<NifFlipbook>(Assert.Single(loaded.Submeshes).Flipbook);
        Assert.Equal(flipbook.FramePaths, loadedFlipbook.FramePaths);
        Assert.NotSame(loadedFlipbook.FramePaths[0], loadedFlipbook.FramePaths[3]);
        Assert.Null(loadedFlipbook.FramePaths[2]);
        var warmBytes = loadedFlipbook.EstimateRetainedBytes();
        Assert.Equal(freshBytes, warmBytes);
        Assert.True(warmBytes >= retainedPayloadBytes);
    }

    // A flipbook BMT does not play (inactive here) is never persisted: the store refuses the payload.
    [Fact]
    public void Store_AFlipbookThatIsNotPlayedDoesNotPublishFile()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var inactive = new NifFlipControllerPlayback(0x0, 1f, 0f, 0f, 1f, NifKeyInterpolation.Constant,
            [new NifFloatKey(0f, 0f), new NifFloatKey(1f, 0f)], null, 1);
        var submesh = Assert.Single(CreatePayload().Submeshes) with
        {
            Flipbook = new NifFlipbook([@"textures\fire\a.dds"], inactive)
        };

        cache.Store(metadata, null, CreatePayload() with { Submeshes = [submesh] });

        Assert.False(File.Exists(cache.GetCachePath(metadata)));
    }

    [Theory]
    [InlineData(NifBillboardMode.RotateAboutUp)]
    [InlineData(NifBillboardMode.BsRotateAboutUp)]
    public void StoreAndTryLoad_RoundTripsTheTes4BillboardNodeFrame(NifBillboardMode mode)
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var frame = Matrix4x4.CreateRotationZ(0.7f) * Matrix4x4.CreateScale(1.5f) *
                    Matrix4x4.CreateTranslation(5f, -6f, 2f);
        var submesh = Assert.Single(CreatePayload().Submeshes) with
        {
            BillboardMode = mode,
            BillboardNodeFrame = frame
        };

        cache.Store(metadata, null, CreatePayload() with { Submeshes = [submesh] });

        Assert.True(cache.TryLoad(metadata, null, out var entry));
        Assert.NotNull(entry.Mesh);
        var loaded = Assert.Single(entry.Mesh.Submeshes);
        Assert.Equal(mode, loaded.BillboardMode);
        Assert.Equal(frame, loaded.BillboardNodeFrame);
        // The fields after the frame still line up.
        Assert.Equal(submesh.OblivionHairLayerTexturePath, loaded.OblivionHairLayerTexturePath);
        Assert.Equal(HavokCollisionProvenance.AbsentOrUnsupported, entry.Mesh.CollisionProvenance);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void StoreAndTryLoad_RoundTripsTheFalloutNoLightingIdentity(bool isNoLightingShader)
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var frame = Matrix4x4.CreateTranslation(1f, 2f, 3f);
        var submesh = Assert.Single(CreatePayload().Submeshes) with
        {
            BillboardMode = NifBillboardMode.RotateAboutUp,
            BillboardNodeFrame = frame,
            IsNoLightingShader = isNoLightingShader
        };

        cache.Store(metadata, null, CreatePayload() with { Submeshes = [submesh] });

        Assert.True(cache.TryLoad(metadata, null, out var entry));
        Assert.NotNull(entry.Mesh);
        var loaded = Assert.Single(entry.Mesh.Submeshes);
        // Near miss: a payload written without the field reads every shape back as not NoLighting.
        Assert.Equal(isNoLightingShader, loaded.IsNoLightingShader);
        // The field follows the node frame, which still lines up.
        Assert.Equal(frame, loaded.BillboardNodeFrame);
        Assert.Equal(HavokCollisionProvenance.AbsentOrUnsupported, entry.Mesh.CollisionProvenance);
    }

    [Fact]
    public void Store_BillboardNodeFrameOnASubmeshThatDoesNotFaceInANodeFrameDoesNotPublishFile()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var original = Assert.Single(CreatePayload().Submeshes);
        ReferenceDecodedSubmeshPayload12[] invalid =
        [
            original with { BillboardMode = NifBillboardMode.AlwaysFaceCenter, BillboardNodeFrame = Matrix4x4.Identity },
            original with
            {
                IsBillboard = false,
                BillboardMode = NifBillboardMode.RotateAboutUp,
                BillboardNodeFrame = Matrix4x4.Identity
            }
        ];

        foreach (var submesh in invalid)
        {
            cache.Store(metadata, null, CreatePayload() with { Submeshes = [submesh] });
            Assert.False(File.Exists(cache.GetCachePath(metadata)));
        }

        // Control: the same submesh on a node-frame mode publishes.
        cache.Store(metadata, null, CreatePayload() with
        {
            Submeshes = [original with { BillboardMode = NifBillboardMode.RotateAboutUp, BillboardNodeFrame = Matrix4x4.Identity }]
        });
        Assert.True(File.Exists(cache.GetCachePath(metadata)));
    }

    [Fact]
    public void TryLoad_NonFiniteBillboardNodeFrameReturnsMissAndDeletesFile()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        const float sentinel = 1234.5f;
        var frame = Matrix4x4.CreateTranslation(sentinel, 0f, 0f);
        var submesh = Assert.Single(CreatePayload().Submeshes) with
        {
            BillboardMode = NifBillboardMode.RotateAboutUp,
            BillboardNodeFrame = frame
        };
        cache.Store(metadata, null, CreatePayload() with { Submeshes = [submesh] });
        var path = cache.GetCachePath(metadata);
        var bytes = File.ReadAllBytes(path);
        var pattern = BitConverter.GetBytes(sentinel);
        var offset = bytes.AsSpan().IndexOf(pattern);
        Assert.True(offset >= 0);
        Assert.Equal(-1, bytes.AsSpan(offset + pattern.Length).IndexOf(pattern));
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(offset, sizeof(float)), float.NaN);
        File.WriteAllBytes(path, bytes);

        Assert.False(cache.TryLoad(metadata, null, out _));
        Assert.False(File.Exists(path));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StoreAndTryLoad_PreservesOrdinaryOblivionSpecularEligibility(bool eligible)
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var original = CreatePayload();
        var submesh = Assert.Single(original.Submeshes) with
        {
            UsesOblivionOrdinarySpecularPolicy = eligible
        };
        var payload = original with { Submeshes = [submesh] };

        cache.Store(metadata, null, payload);

        Assert.True(cache.TryLoad(metadata, null, out var entry));
        Assert.NotNull(entry.Mesh);
        var loaded = Assert.Single(entry.Mesh.Submeshes);
        Assert.Equal(eligible, loaded.UsesOblivionOrdinarySpecularPolicy);
        Assert.Equal(submesh.SpecularColor, loaded.SpecularColor);
        Assert.Equal(submesh.Glossiness, loaded.Glossiness);
        Assert.Equal(submesh.SpecularEnabled, loaded.SpecularEnabled);
        Assert.Equal(submesh.NormalMapTexturePath, loaded.NormalMapTexturePath);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("textures/characters/hair/grey_hl.dds")]
    public void StoreAndTryLoad_PreservesIndependentHairLayer(string? layer)
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var original = CreatePayload();
        var submesh = Assert.Single(original.Submeshes) with
        {
            OblivionHairLayerTexturePath = layer,
            SpecularMapTexturePath = null,
            ClassicEnvironmentMaskTexturePath = null,
            ClassicParallaxHeightMapTexturePath = null
        };
        cache.Store(metadata, null, original with { Submeshes = [submesh] });
        Assert.True(cache.TryLoad(metadata, null, out var entry));
        Assert.NotNull(entry.Mesh);
        var loaded = Assert.Single(entry.Mesh.Submeshes);
        Assert.Equal(layer, loaded.OblivionHairLayerTexturePath);
        Assert.Null(loaded.SpecularMapTexturePath);
        Assert.Null(loaded.ClassicEnvironmentMaskTexturePath);
        Assert.Equal(submesh.AlphaTestThreshold, loaded.AlphaTestThreshold);
        Assert.Equal(submesh.MaterialAlpha, loaded.MaterialAlpha);
        Assert.Equal(submesh.Vertices[0].VertexColor, loaded.Vertices[0].VertexColor);
    }

    [Theory]
    [InlineData(false, false, 2.5f)]
    [InlineData(true, false, 4.375f)]
    [InlineData(true, true, 1.5625f)]
    public void StoreAndTryLoad_PreservesQuadraticVectorHandlesAndTheirPresence(
        bool hasTangents, bool zeroHandles, float expectedQuarterValue)
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        NifVec3Key[] keys;
        if (hasTangents)
        {
            keys =
            [
                new NifVec3Key(0f, Vector3.Zero, zeroHandles ? Vector3.Zero : new Vector3(77f),
                    zeroHandles ? Vector3.Zero : new Vector3(20f), true),
                new NifVec3Key(1f, new Vector3(10f), Vector3.Zero,
                    zeroHandles ? Vector3.Zero : new Vector3(88f), true)
            ];
        }
        else
        {
            keys = [new NifVec3Key(0f, Vector3.Zero), new NifVec3Key(1f, new Vector3(10f))];
        }

        var animation = new NifMeshAnimation(
            [new NifAnimBone("Rock", -1, Vector3.Zero, Quaternion.Identity, 1f)],
            [
                new NifNodeTrack("Rock", 1f, 0f, NifKeyInterpolation.Linear, [],
                    NifKeyInterpolation.Quadratic, keys, NifKeyInterpolation.Linear, [])
            ],
            [], 0f, 1f, false);
        cache.Store(metadata, null, CreatePayload() with { Animation = animation });

        Assert.True(cache.TryLoad(metadata, null, out var entry));
        var loaded = Assert.IsType<NifMeshAnimation>(entry.Mesh?.Animation);
        var track = Assert.IsType<NifNodeTrack>(Assert.Single(loaded.Tracks));
        Assert.Equal(keys, track.TranslationKeys);
        Assert.Equal(expectedQuarterValue,
            NifTrackSampler.SampleTranslation(track.TranslationKeys, .25f, track.TranslationInterpolation).X, 5);
    }

    [Fact]
    public void StoreAndTryLoad_RoundTripsEmbeddedReverseControllerCycle()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var animation = new NifMeshAnimation(
            [new NifAnimBone("Rock_5", -1, Vector3.Zero, Quaternion.Identity, 1f, 277)],
            [
                new NifNodeTrack(
                    "Rock_5",
                    1f,
                    0f,
                    NifKeyInterpolation.Linear,
                    [],
                    NifKeyInterpolation.Linear,
                    [
                        new NifVec3Key(0f, Vector3.Zero),
                        new NifVec3Key(49.06667f, new Vector3(0f, 0f, 153.99197f))
                    ],
                    NifKeyInterpolation.Linear,
                    [])
            ],
            [new NifAnimTextKey(47.4f, "Idle: Start")],
            47.4f,
            49.06667f,
            true,
            new NifControllerCycle(1f, 0f, 0f, 49.06667f, NifCycleType.Reverse, [0]));
        var payload = CreatePayload() with { Animation = animation };

        cache.Store(metadata, null, payload);

        Assert.True(cache.TryLoad(metadata, null, out var entry));
        var loadedAnimation = Assert.IsType<NifMeshAnimation>(entry.Mesh?.Animation);
        Assert.True(loadedAnimation.FullControllerCycle.HasValue);
        var cycle = loadedAnimation.FullControllerCycle.Value;
        Assert.Equal(1f, cycle.Frequency);
        Assert.Equal(0f, cycle.Phase);
        Assert.Equal(0f, cycle.StartTime);
        Assert.Equal(49.06667f, cycle.StopTime);
        Assert.Equal(NifCycleType.Reverse, cycle.Cycle);
        Assert.Equal([0], Assert.IsType<int[]>(cycle.TrackIndices));
        Assert.Equal(47.4f, loadedAnimation.ClipStart);
        Assert.Equal(49.06667f, loadedAnimation.ClipStop);
        Assert.True(loadedAnimation.ClipLoops);
    }

    [Fact]
    public void StoreAndTryLoad_RoundTripsStarfieldConstantLerpState()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var source = Assert.Single(CreatePayload().Submeshes);
        var expected = new StarfieldMaterialColorRenderState(
            StarfieldMaterialColorRenderMode.ConstantLerp,
            new Vector4(0.05140095f, 0.21378447f, 0.52255344f, 0.4f));
        var payload = new ReferenceDecodedMeshPayload12(
        [
            source with
            {
                DiffuseTexturePath = @"materials\test\constant_lerp.mat",
                StarfieldMaterialColor = expected
            }
        ]);

        cache.Store(metadata, null, "cdb-identity", payload);

        Assert.True(cache.TryLoad(metadata, null, "cdb-identity", out var entry));
        var loaded = Assert.Single(Assert.IsType<ReferenceDecodedMeshPayload12>(entry.Mesh).Submeshes);
        Assert.Equal(expected, loaded.StarfieldMaterialColor);
        Assert.Equal(0.4f, loaded.StarfieldMaterialColor.LinearTint.W);
    }

    [Fact]
    public void StoreAndTryLoad_RoundTripsStarfieldVertexLerpStateAndRawWeight()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var source = Assert.Single(CreatePayload().Submeshes);
        var vertices = (GpuMeshUploader.GpuVertex[])source.Vertices.Clone();
        vertices[0].VertexColorRgba = 0x2B4D331Au;
        var expected = new StarfieldMaterialColorRenderState(
            StarfieldMaterialColorRenderMode.VertexLerp,
            Vector4.Zero);
        var payload = new ReferenceDecodedMeshPayload12(
        [
            source with
            {
                Vertices = vertices,
                DiffuseTexturePath = @"materials\test\vertex_lerp.mat",
                StarfieldMaterialColor = expected
            }
        ]);

        cache.Store(metadata, null, "cdb-vertex-lerp", payload);

        Assert.True(cache.TryLoad(metadata, null, "cdb-vertex-lerp", out var entry));
        var loaded = Assert.Single(Assert.IsType<ReferenceDecodedMeshPayload12>(entry.Mesh).Submeshes);
        Assert.Equal(expected, loaded.StarfieldMaterialColor);
        Assert.True(loaded.StarfieldMaterialColor.IsVertexLerp);
        Assert.Equal(vertices[0].VertexColorRgba, loaded.Vertices[0].VertexColorRgba);
        Assert.Equal(0x2B / 255f, loaded.Vertices[0].VertexColor.W);
    }

    [Fact]
    public void StoreAndTryLoad_RoundTripsStarfieldWaterSurfaceSentinel()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var source = Assert.Single(CreatePayload().Submeshes);
        var payload = new ReferenceDecodedMeshPayload12(
        [
            source with
            {
                DiffuseTexturePath = RenderableSubmesh.WaterSurfaceTexturePath,
                AlphaRenderMode = NifAlphaRenderMode.Blend,
                AlphaBlend = true,
                AlphaTest = false,
                MaterialAlpha = 0.5f,
                StarfieldMaterialAlpha = default
            }
        ]);

        cache.Store(metadata, null, "cdb-water-route", payload);

        Assert.True(cache.TryLoad(metadata, null, "cdb-water-route", out var entry));
        var loaded = Assert.Single(Assert.IsType<ReferenceDecodedMeshPayload12>(entry.Mesh).Submeshes);
        Assert.Equal(RenderableSubmesh.WaterSurfaceTexturePath, loaded.DiffuseTexturePath);
        Assert.Equal(NifAlphaRenderMode.Blend, loaded.AlphaRenderMode);
        Assert.True(loaded.AlphaBlend);
        Assert.False(loaded.AlphaTest);
        Assert.Equal(0.5f, loaded.MaterialAlpha);
        Assert.Equal(default, loaded.StarfieldMaterialAlpha);
    }

    [Fact]
    public void StoreAndTryLoad_RoundTripsInactiveBgsmEmissionAsZeroWithoutGlowMap()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var source = Assert.Single(CreatePayload().Submeshes) with
        {
            BgsmGlowMapTexturePath = null,
            BgsmEmissionColor = Vector3.Zero
        };

        cache.Store(metadata, null, new ReferenceDecodedMeshPayload12([source]));

        Assert.True(cache.TryLoad(metadata, null, out var entry));
        var loaded = Assert.Single(Assert.IsType<ReferenceDecodedMeshPayload12>(entry.Mesh).Submeshes);
        Assert.Null(loaded.BgsmGlowMapTexturePath);
        Assert.Equal(Vector3.Zero, loaded.BgsmEmissionColor);
    }

    [Fact]
    public void StoreAndTryLoad_RoundTripsStarfieldAlphaSettingsState()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var source = Assert.Single(CreatePayload().Submeshes);
        var expected = new StarfieldMaterialAlphaRenderState(
            StarfieldMaterialAlphaRenderMode.Layer0OpacityCutout,
            0.37f);
        var payload = new ReferenceDecodedMeshPayload12(
        [
            source with
            {
                DiffuseTexturePath = @"materials\test\cutout.mat",
                AlphaRenderMode = NifAlphaRenderMode.Cutout,
                AlphaTest = true,
                AlphaTestThreshold = expected.AlphaTestThreshold,
                AlphaTestFunction = 4,
                StarfieldMaterialAlpha = expected
            }
        ]);

        cache.Store(metadata, null, "cdb-identity", payload);

        Assert.True(cache.TryLoad(metadata, null, "cdb-identity", out var entry));
        var loaded = Assert.Single(Assert.IsType<ReferenceDecodedMeshPayload12>(entry.Mesh).Submeshes);
        Assert.Equal(expected, loaded.StarfieldMaterialAlpha);
        Assert.False(loaded.StarfieldMaterialColor.IsConstantLerp);
    }

    /// <summary>
    ///     SF-LAYERS Part B, test 19: a three-layer stack record, its base-layer fallback states (modes 3 and 4) and a
    ///     refused stack's text round-trip field by field, constants and their absence included. Near misses: a reader
    ///     that dropped the record or the refusal (null back), one that read a null constant as a value or a value as
    ///     null, and one that stored the merge input without Mask or out of order (the layout pin).
    /// </summary>
    [Fact]
    public void StoreAndTryLoad_RoundTripsTheStarfieldLayerStackRecordFieldByField()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var draw = CreateStarfieldThreeLayerDraw();
        var payload = CreateStarfieldLayerStackPayload(draw);

        cache.Store(metadata, null, "cdb-layer-stack", payload);

        Assert.True(cache.TryLoad(metadata, null, "cdb-layer-stack", out var entry));
        var loaded = Assert.IsType<ReferenceDecodedMeshPayload12>(entry.Mesh).Submeshes;
        Assert.Equal(3, loaded.Count);

        // The drawn stack under constant Multiply.
        AssertStarfieldLayerStackEqual(draw, loaded[0].StarfieldLayers);
        Assert.Null(loaded[0].StarfieldLayerRefusal);
        Assert.Equal(payload.Submeshes[0].StarfieldMaterialColor, loaded[0].StarfieldMaterialColor);
        Assert.True(loaded[0].StarfieldMaterialColor.IsConstantMultiply);
        Assert.Equal(payload.Submeshes[0].Vertices[0].VertexColorRgba, loaded[0].Vertices[0].VertexColorRgba);

        // The values U18 fixes, read back.
        var layers = Assert.IsType<StarfieldLayerStackDraw>(loaded[0].StarfieldLayers).Layers;
        var blenders = loaded[0].StarfieldLayers!.Blenders;
        Assert.Null(layers[0].ColorConstant);
        Assert.Null(layers[0].NormalConstant);
        Assert.Equal(0xFF000000u, layers[1].ColorConstant);
        Assert.Equal(0x0000CE32u, layers[1].NormalConstant);
        Assert.Equal((sbyte)50, unchecked((sbyte)(layers[1].NormalConstant!.Value & 0xFF)));
        Assert.Equal((sbyte)-50, unchecked((sbyte)((layers[1].NormalConstant!.Value >> 8) & 0xFF)));
        Assert.Equal(0xFFFFFFFFu, layers[2].ColorConstant);
        Assert.Null(layers[2].NormalConstant);
        Assert.Equal(@"textures\sf\l2_normal.dds", layers[2].Normal.TexturePath);
        Assert.Equal(0.0999755859375f, layers[1].UvTransform.Z);
        Assert.Equal(0xFFBF4080u, blenders[0].MaskConstant);
        Assert.Equal(0.5019608f, blenders[0].Input.Mask);
        Assert.Equal(0xFFFFFFFFu, blenders[1].MaskConstant);
        Assert.Equal(1f, blenders[1].Input.Mask);

        // The refused stack: no record, its text.
        Assert.Null(loaded[1].StarfieldLayers);
        Assert.Equal("uv-second-set: test", loaded[1].StarfieldLayerRefusal);

        // The same record under vertex Multiply.
        AssertStarfieldLayerStackEqual(draw, loaded[2].StarfieldLayers);
        Assert.Equal(
            new StarfieldMaterialColorRenderState(StarfieldMaterialColorRenderMode.VertexMultiply, Vector4.Zero),
            loaded[2].StarfieldMaterialColor);
        Assert.Null(loaded[2].StarfieldLayerRefusal);
    }

    /// <summary>
    ///     SF-LAYERS part-b2 test 13: a draw whose layer 2 and blender 0 sample UV channel Two round-trips with both
    ///     flags set and every other element's clear (one byte each, closing the layer and the blender, v108). Near
    ///     misses: a cache that dropped the byte on both sides reads the flags back false (the per-element asserts),
    ///     and the same draw with both flags false is not equal to what was read. Layer 2 is chosen so the expected
    ///     [false, false, true] matches no other bool of the fixture's layers (review D1): a writer that filled the
    ///     byte from Clamp or TintFromVertex ([false, true, false]) or TintLerp ([true, false, true]) fails, as a
    ///     blender byte filled from Clamp ([false, true]) does.
    /// </summary>
    [Fact]
    public void StoreAndTryLoad_RoundTripsTheChannelTwoFlags()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var plain = CreateStarfieldThreeLayerDraw();
        var layers = plain.Layers.ToArray();
        layers[2] = layers[2] with { SamplesSecondUv = true };
        var blenders = plain.Blenders.ToArray();
        blenders[0] = blenders[0] with { SamplesSecondUv = true };
        var draw = plain with { Layers = layers, Blenders = blenders };

        cache.Store(metadata, null, "cdb-layer-stack", CreateStarfieldLayerStackPayload(draw));

        Assert.True(cache.TryLoad(metadata, null, "cdb-layer-stack", out var entry));
        var loaded = Assert.IsType<ReferenceDecodedMeshPayload12>(entry.Mesh).Submeshes;
        AssertStarfieldLayerStackEqual(draw, loaded[0].StarfieldLayers);
        var read = Assert.IsType<StarfieldLayerStackDraw>(loaded[0].StarfieldLayers);
        Assert.Equal(new[] { false, false, true }, read.Layers.Select(layer => layer.SamplesSecondUv).ToArray());
        Assert.Equal(new[] { true, false }, read.Blenders.Select(blender => blender.SamplesSecondUv).ToArray());
        Assert.NotEqual(plain.Layers[2], read.Layers[2]);
        Assert.NotEqual(plain.Blenders[0], read.Blenders[0]);
        AssertStarfieldLayerStackEqual(draw, loaded[2].StarfieldLayers);
    }

    /// <summary>
    ///     Test 19's layout pin: the merge input is stored as its eight members in declaration order, Mask third (after
    ///     Operator and Flags, before Intensity and Channels). A writer that left Mask out or moved it still round-trips
    ///     through its own reader, so only the bytes can tell.
    /// </summary>
    [Fact]
    public void Store_WritesTheMergeInputInDeclarationOrderWithMaskThird()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        cache.Store(metadata, null, "cdb-layer-stack", CreateSingleStarfieldLayerStackPayload());
        var bytes = File.ReadAllBytes(cache.GetCachePath(metadata, null, "cdb-layer-stack"));

        // Blender 0's Intensity is the only 0.6875f in the file.
        var intensity = BitConverter.GetBytes(StarfieldBlender0Intensity);
        var offset = bytes.AsSpan().IndexOf(intensity);
        Assert.True(offset >= 12);
        Assert.Equal(-1, bytes.AsSpan(offset + intensity.Length).IndexOf(intensity));

        Assert.Equal((int)StarfieldMergeOperator.Linear,
            BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset - 12, sizeof(int))));
        Assert.Equal(3u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset - 8, sizeof(uint))));
        Assert.Equal(0.5019608f, BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(offset - 4, sizeof(float))));
        Assert.Equal(0x3Bu, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset + 4, sizeof(uint))));
        Assert.Equal(0.33f, BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(offset + 8, sizeof(float))));
        Assert.Equal(0.44f, BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(offset + 12, sizeof(float))));
        Assert.Equal(2, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset + 16, sizeof(int))));
    }

    /// <summary>
    ///     Test 19's near misses: layer 1's ColorConstant presence byte rewritten to 0 (the reader then takes the
    ///     constant's bytes as the next fields and meets 0xFF where a presence byte must be) or to 2, a truncated record,
    ///     and a file stamped with the predecessor decoder version are misses that delete the file. Control: the
    ///     unmodified bytes load.
    /// </summary>
    [Fact]
    public void TryLoad_ACorruptStarfieldLayerStackRecordReturnsMissAndDeletesFile()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        cache.Store(metadata, null, "cdb-layer-stack", CreateSingleStarfieldLayerStackPayload());
        var path = cache.GetCachePath(metadata, null, "cdb-layer-stack");
        var original = File.ReadAllBytes(path);

        // Layer 1's NormalIntensity is the only 0.3125f in the file; after it come the UV transform (16 bytes) and the
        // clamp byte, then ColorConstant's presence byte and its uint32 (0xFF000000: 00 00 00 FF).
        var sentinel = BitConverter.GetBytes(StarfieldLayer1NormalIntensity);
        var intensityOffset = original.AsSpan().IndexOf(sentinel);
        Assert.True(intensityOffset >= 0);
        Assert.Equal(-1, original.AsSpan(intensityOffset + sentinel.Length).IndexOf(sentinel));
        var presenceOffset = intensityOffset + sizeof(float) + 4 * sizeof(float) + 1;
        Assert.Equal(1, original[presenceOffset]);
        Assert.Equal(0xFF000000u,
            BinaryPrimitives.ReadUInt32LittleEndian(original.AsSpan(presenceOffset + 1, sizeof(uint))));

        Assert.True(cache.TryLoad(metadata, null, "cdb-layer-stack", out _));

        foreach (var presence in new byte[] { 0, 2 })
        {
            var corrupt = (byte[])original.Clone();
            corrupt[presenceOffset] = presence;
            File.WriteAllBytes(path, corrupt);

            Assert.False(cache.TryLoad(metadata, null, "cdb-layer-stack", out _));
            Assert.False(File.Exists(path));
        }

        File.WriteAllBytes(path, original[..(presenceOffset + 3)]);
        Assert.False(cache.TryLoad(metadata, null, "cdb-layer-stack", out _));
        Assert.False(File.Exists(path));

        var predecessor = (byte[])original.Clone();
        BinaryPrimitives.WriteInt32LittleEndian(
            predecessor.AsSpan(12, sizeof(int)),
            ReferenceDecodedMeshDiskCache12.DecoderVersion - 1);
        File.WriteAllBytes(path, predecessor);
        Assert.False(cache.TryLoad(metadata, null, "cdb-layer-stack", out _));
        Assert.False(File.Exists(path));
    }

    /// <summary>
    ///     The base-layer fallback states a stack candidate can carry (B17): constant Multiply with W 1 and a vertex
    ///     Multiply with no constant publish; a constant Multiply with another W or a vertex Multiply with a tint is not
    ///     a state the policy writes and does not publish. Near miss: a validator that still refused modes 3 and 4.
    /// </summary>
    [Fact]
    public void Store_AStarfieldMultiplyStateOutsideTheFallbackDoesNotPublishFile()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var source = Assert.Single(CreatePayload().Submeshes);
        StarfieldMaterialColorRenderState[] invalid =
        [
            new(StarfieldMaterialColorRenderMode.ConstantMultiply, new Vector4(13f / 255f, 55f / 255f, 133f / 255f, 0.4f)),
            new(StarfieldMaterialColorRenderMode.ConstantMultiply, new Vector4(1.5f, 1f, 1f, 1f)),
            new(StarfieldMaterialColorRenderMode.VertexMultiply, new Vector4(0f, 0f, 0f, 1f))
        ];

        foreach (var state in invalid)
        {
            cache.Store(metadata, null, new ReferenceDecodedMeshPayload12([source with { StarfieldMaterialColor = state }]));
            Assert.False(File.Exists(cache.GetCachePath(metadata)));
        }

        StarfieldMaterialColorRenderState[] valid =
        [
            new(StarfieldMaterialColorRenderMode.ConstantMultiply, Vector4.One),
            new(StarfieldMaterialColorRenderMode.VertexMultiply, Vector4.Zero)
        ];
        foreach (var state in valid)
        {
            cache.Store(metadata, null, new ReferenceDecodedMeshPayload12([source with { StarfieldMaterialColor = state }]));
            Assert.True(cache.TryLoad(metadata, null, out var entry));
            Assert.Equal(state,
                Assert.Single(Assert.IsType<ReferenceDecodedMeshPayload12>(entry.Mesh).Submeshes).StarfieldMaterialColor);
        }
    }

    [Fact]
    public void StoreAndTryLoad_RoundTripsClassicParallaxWithoutViolatingTextureIndexUnion()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var payload = CreatePayload();
        var source = Assert.Single(payload.Submeshes);
        payload = payload with
        {
            Submeshes =
            [
                source with
                {
                    ClassicEnvironmentMapTexturePath = null,
                    ClassicEnvironmentMaskTexturePath = null,
                    ClassicEnvironmentMapScale = 0f,
                    ClassicEnvironmentMapUsesWindowReflection = false,
                    ClassicParallaxHeightMapTexturePath =
                    "textures\\landscape\\RubblePile05_p.dds"
                }
            ]
        };

        cache.Store(metadata, null, payload);

        Assert.True(cache.TryLoad(metadata, null, out var entry));
        var loaded = Assert.Single(Assert.IsType<ReferenceDecodedMeshPayload12>(entry.Mesh).Submeshes);
        Assert.Null(loaded.ClassicEnvironmentMapTexturePath);
        Assert.Null(loaded.ClassicEnvironmentMaskTexturePath);
        Assert.Equal(
            "textures\\landscape\\RubblePile05_p.dds",
            loaded.ClassicParallaxHeightMapTexturePath);
    }

    [Fact]
    public void StoreAndTryLoad_RoundTripsNegativePayload()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(null, 1000, false);

        cache.Store(metadata, null, null);

        Assert.True(cache.TryLoad(metadata, null, out var entry));
        Assert.True(entry.IsNegative);
        Assert.Null(entry.Mesh);
    }

    [Fact]
    public void StoreAndTryLoad_RoundTripsQuietParticleSourceProvenanceWithoutCloudGeometry()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var payload = CreatePayload() with { ContainsParticleSource = true };

        cache.Store(metadata, null, payload);

        Assert.True(cache.TryLoad(metadata, null, out var entry));
        Assert.False(entry.IsNegative);
        var loaded = Assert.IsType<ReferenceDecodedMeshPayload12>(entry.Mesh);
        Assert.True(loaded.ContainsParticleSource);
        Assert.False(Assert.Single(loaded.Submeshes).IsParticleCloud);
    }

    [Fact]
    public void StoreAndTryLoad_RoundTripsAuthoredNoncollidableWithoutCollisionArrays()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var payload = CreatePayload() with
        {
            CollisionProvenance = HavokCollisionProvenance.AuthoredNoncollidable
        };

        cache.Store(metadata, null, payload);

        Assert.True(cache.TryLoad(metadata, null, out var entry));
        var loaded = Assert.IsType<ReferenceDecodedMeshPayload12>(entry.Mesh);
        Assert.Equal(HavokCollisionProvenance.AuthoredNoncollidable, loaded.CollisionProvenance);
        Assert.Null(loaded.CollisionPositions);
        Assert.Null(loaded.CollisionTriangles);
    }

    [Fact]
    public void StoreAndTryLoad_RoundTripsAuthoredMeshProvenanceAndSoup()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        Vector3[] positions = [Vector3.Zero, Vector3.UnitX, Vector3.UnitY];
        int[] triangles = [0, 1, 2];
        var payload = CreatePayload() with
        {
            CollisionProvenance = HavokCollisionProvenance.AuthoredMesh,
            CollisionPositions = positions,
            CollisionTriangles = triangles
        };

        cache.Store(metadata, null, payload);

        Assert.True(cache.TryLoad(metadata, null, out var entry));
        var loaded = Assert.IsType<ReferenceDecodedMeshPayload12>(entry.Mesh);
        Assert.Equal(HavokCollisionProvenance.AuthoredMesh, loaded.CollisionProvenance);
        Assert.Equal(positions, loaded.CollisionPositions);
        Assert.Equal(triangles, loaded.CollisionTriangles);
    }

    [Fact]
    public void StoreAndTryLoad_RoundTripsCollisionOnlyAuthoredNoncollidablePayload()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var payload = CreatePayload() with
        {
            Submeshes = [],
            CollisionProvenance = HavokCollisionProvenance.AuthoredNoncollidable
        };

        cache.Store(metadata, null, payload);

        Assert.True(cache.TryLoad(metadata, null, out var entry));
        Assert.False(entry.IsNegative);
        var loaded = Assert.IsType<ReferenceDecodedMeshPayload12>(entry.Mesh);
        Assert.Empty(loaded.Submeshes);
        Assert.Equal(HavokCollisionProvenance.AuthoredNoncollidable, loaded.CollisionProvenance);
        Assert.Null(loaded.CollisionPositions);
        Assert.Null(loaded.CollisionTriangles);
    }

    [Fact]
    public void StoreAndTryLoad_RoundTripsCollisionOnlyAuthoredMeshPayload()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        Vector3[] positions = [Vector3.Zero, Vector3.UnitX, Vector3.UnitY];
        int[] triangles = [0, 1, 2];
        var payload = CreatePayload() with
        {
            Submeshes = [],
            CollisionProvenance = HavokCollisionProvenance.AuthoredMesh,
            CollisionPositions = positions,
            CollisionTriangles = triangles
        };

        cache.Store(metadata, null, payload);

        Assert.True(cache.TryLoad(metadata, null, out var entry));
        Assert.False(entry.IsNegative);
        var loaded = Assert.IsType<ReferenceDecodedMeshPayload12>(entry.Mesh);
        Assert.Empty(loaded.Submeshes);
        Assert.Equal(HavokCollisionProvenance.AuthoredMesh, loaded.CollisionProvenance);
        Assert.Equal(positions, loaded.CollisionPositions);
        Assert.Equal(triangles, loaded.CollisionTriangles);
    }

    [Fact]
    public void Store_EmptyRenderWithAbsentCollisionDoesNotPublishPositiveFile()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);

        cache.Store(metadata, null, CreatePayload() with { Submeshes = [] });

        Assert.False(File.Exists(cache.GetCachePath(metadata)));
    }

    [Fact]
    public void Store_InvalidAuthoredCollisionPayloadsDoNotPublishFile()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        ReferenceDecodedMeshPayload12[] invalidPayloads =
        [
            CreatePayload() with
            {
                CollisionProvenance = HavokCollisionProvenance.AuthoredMesh,
                CollisionPositions = [new Vector3(float.NaN, 0f, 0f), Vector3.UnitX, Vector3.UnitY],
                CollisionTriangles = [0, 1, 2]
            },
            CreatePayload() with
            {
                CollisionProvenance = HavokCollisionProvenance.AuthoredMesh,
                CollisionPositions = [Vector3.Zero, Vector3.UnitX, Vector3.UnitY],
                CollisionTriangles = [0, 1, 3]
            },
            CreatePayload() with
            {
                CollisionProvenance = HavokCollisionProvenance.AuthoredMesh,
                CollisionPositions = [Vector3.Zero, Vector3.UnitX, Vector3.UnitY],
                CollisionTriangles = [0, 1, 2, 0]
            }
        ];

        foreach (var payload in invalidPayloads)
        {
            cache.Store(metadata, null, payload);
            Assert.False(File.Exists(cache.GetCachePath(metadata)));
        }
    }

    [Theory]
    [InlineData(73)] // v74 TES3 placed-water classification invalidated this predecessor.
    [InlineData(74)] // v75 FO4 refraction-shape retention invalidated this predecessor.
    [InlineData(78)] // v79 NiTextureEffect sphere-map marker invalidated this predecessor.
    [InlineData(80)] // v81 Starfield CDB color policy invalidated this predecessor.
    [InlineData(81)] // v82 Starfield constant-Lerp render state invalidated this predecessor.
    [InlineData(83)] // v84 rejects Starfield flipbook layers from static AlphaSettings cutout.
    [InlineData(84)] // v85 carries Starfield root-material two-sided state into decoded submeshes.
    [InlineData(85)] // v86 appends regular BGSM lit-emission state.
    [InlineData(86)] // v87 classifies Starfield ShaderRoute::Water onto the water sentinel.
    [InlineData(87)] // v88 retains Starfield vertex-Lerp RGBA + render mode.
    [InlineData(93)] // v94 persists TREE_ANIM alpha provenance and raw wind weights.
    [InlineData(94)] // v95 persists the exact reverse-controller track subset.
    [InlineData(95)] // Missing PC Oblivion authored tangent-extra bases.
    [InlineData(97)] // Missing independent TES4 actor-hair LayerMap path.
    [InlineData(98)] // Missing authored quadratic Vector3 animation tangents.
    [InlineData(99)] // Persisted the tail-less Starfield .mesh shapes as decode failures.
    [InlineData(100)] // Lit TES4 lighting-mode-0 shapes, single-sided legacy stencils, no billboard node frame.
    [InlineData(101)] // Missing the FO3/FNV NoLighting identity the per-family fog toggles key on.
    [InlineData(102)] // TES4 hosts without their FlameNode flames; flipbooks that never cycle.
    [InlineData(103)] // Highlighted Morrowind shapes, vertex-tinted (0, 1) shapes, no AvoidNode geometry.
    [InlineData(104)] // Per-slot block fallbacks and no Fallout 4 lighting constant (FO4-MATERIALS).
    [InlineData(105)] // No Starfield layer-stack record or refusal, the policy stream on stack candidates (SF-LAYERS B).
    [InlineData(106)] // Fallout 4 near-only mesh LOD pieces dropped and the box-copy rule applied (FO4-MESHLOD).
    [InlineData(107)] // Refusals the game reads otherwise; no channel-Two byte (SF-LAYERS part-b2).
    [InlineData(108)] // Plants held back at shader-model: and no wind note (SF-PLANTS-STILL).
    [InlineData(109)] // Fallout 76 inline FaceGen and other BS155 materials rendered on the white fallback.
    [InlineData(110)] // No rig or rigid track for TES3 controllers on nameless nodes (MW-XBOX-NAMELESS-ANIM).
    public void TryLoad_PredecessorEntryReturnsMissAndDeletesFile(int staleDecoderVersion)
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        cache.Store(metadata, null, CreatePayload());
        var path = cache.GetCachePath(metadata);
        var bytes = File.ReadAllBytes(path);
        BinaryPrimitives.WriteInt32LittleEndian(
            bytes.AsSpan(12, sizeof(int)),
            staleDecoderVersion);
        File.WriteAllBytes(path, bytes);

        Assert.False(cache.TryLoad(metadata, null, out _));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void TryLoad_InvalidCollisionProvenanceReturnsMissAndDeletesFile()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        cache.Store(metadata, null, CreatePayload());
        var path = cache.GetCachePath(metadata);
        var bytes = File.ReadAllBytes(path);
        var provenanceOffset = FindPayloadOffset(bytes);
        bytes[provenanceOffset] = byte.MaxValue;
        File.WriteAllBytes(path, bytes);

        Assert.False(cache.TryLoad(metadata, null, out _));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void TryLoad_AuthoredNoneWithCollisionArraysReturnsMissAndDeletesFile()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var payload = CreatePayload() with
        {
            CollisionProvenance = HavokCollisionProvenance.AuthoredMesh,
            CollisionPositions = [Vector3.Zero, Vector3.UnitX, Vector3.UnitY],
            CollisionTriangles = [0, 1, 2]
        };
        cache.Store(metadata, null, payload);
        var path = cache.GetCachePath(metadata);
        var bytes = File.ReadAllBytes(path);
        bytes[FindPayloadOffset(bytes)] = (byte)HavokCollisionProvenance.AuthoredNoncollidable;
        File.WriteAllBytes(path, bytes);

        Assert.False(cache.TryLoad(metadata, null, out _));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void Store_AbsentProvenanceWithCollisionArraysDoesNotPublishFile()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        var payload = CreatePayload() with
        {
            CollisionPositions = [Vector3.Zero, Vector3.UnitX, Vector3.UnitY],
            CollisionTriangles = [0, 1, 2]
        };

        cache.Store(metadata, null, payload);

        Assert.False(File.Exists(cache.GetCachePath(metadata)));
    }

    [Fact]
    public void TryLoad_InvalidatesWhenSourceMetadataChanges()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var original = CreateMetadata(64, 1000);
        var changed = CreateMetadata(65, 1000);

        cache.Store(original, null, CreatePayload());

        Assert.True(cache.TryLoad(original, null, out _));
        Assert.False(cache.TryLoad(changed, null, out _));
    }

    [Fact]
    public void TryLoad_InvalidatesWhenStarfieldMaterialDatabaseIdentityChanges()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        const string firstCdbIdentity =
            "sourceIndex=0\nsourcePath=C:\\Games\\Starfield\\Data\\Starfield - Materials.ba2\nsourceLength=1000\n";
        const string changedCdbIdentity =
            "sourceIndex=0\nsourcePath=C:\\Games\\Starfield\\Data\\Starfield - Materials.ba2\nsourceLength=1001\n";

        cache.Store(metadata, null, firstCdbIdentity, CreatePayload());

        Assert.True(cache.TryLoad(metadata, null, firstCdbIdentity, out _));
        Assert.False(cache.TryLoad(metadata, null, changedCdbIdentity, out _));
        Assert.NotEqual(
            cache.GetCachePath(metadata, null, firstCdbIdentity),
            cache.GetCachePath(metadata, null, changedCdbIdentity));

        // The optional dependency must not churn the established keys of games with no Starfield CDB.
        Assert.Equal(cache.GetCachePath(metadata), cache.GetCachePath(metadata, null, null));
    }

    /// <summary>
    ///     A mesh served from an archive of the New Vegas PlayStation 3 install (a fake one: EBOOT.BIN as a PS3 SELF,
    ///     the master at PS3_GAME\USRDIR\DATA) keys its packed-color order, so a PS3 entry stored under the earlier
    ///     X360 reading is never served. Control: the same record under a fake Xbox 360 install, and with no archive,
    ///     has no such line, and the PS3 key differs from the Xbox 360 key by that line and the archive path alone, so
    ///     every other key stays byte-identical.
    /// </summary>
    [Fact]
    public void KeyText_NamesThePs3ColorOrder_OnlyForAnArchiveOfThePs3Install()
    {
        using var tempDir = new TempDirectory();
        var ps3Root = Path.Combine(tempDir.Path, "ps3");
        FakeInstall.Program(ps3Root, @"PS3_GAME\USRDIR\EBOOT.BIN", ExecutableFormat.Ps3Self);
        FakeInstall.Master(ps3Root, @"PS3_GAME\USRDIR\DATA\FalloutNV.esm", BethesdaGame.FalloutNewVegas);
        var x360Root = Path.Combine(tempDir.Path, "x360");
        FakeInstall.Program(x360Root, "default.xex", ExecutableFormat.Xex);
        FakeInstall.Master(x360Root, @"Data\FalloutNV.esm", BethesdaGame.FalloutNewVegas);
        var ps3Archive = FakeInstall.PathOf(ps3Root, @"PS3_GAME\USRDIR\DATA\FALLOUT - MESHES.BSA");
        var x360Archive = FakeInstall.PathOf(x360Root, @"Data\Fallout - Meshes.bsa");

        var ps3Key = ReferenceDecodedMeshDiskCache12.BuildKeyText(
            CreateMetadata(64, 1000) with { ArchivePath = ps3Archive }, null, null);
        var x360Key = ReferenceDecodedMeshDiskCache12.BuildKeyText(
            CreateMetadata(64, 1000) with { ArchivePath = x360Archive }, null, null);
        var noArchiveKey = ReferenceDecodedMeshDiskCache12.BuildKeyText(CreateMetadata(64, 1000, false), null, null);

        Assert.Contains("\npackedColorOrder=A,G,B,R\n", ps3Key, StringComparison.Ordinal);
        Assert.DoesNotContain("packedColorOrder", x360Key, StringComparison.Ordinal);
        Assert.DoesNotContain("packedColorOrder", noArchiveKey, StringComparison.Ordinal);
        Assert.Equal(x360Key,
            ps3Key.Replace("packedColorOrder=A,G,B,R\n", "", StringComparison.Ordinal)
                .Replace(ps3Archive, x360Archive, StringComparison.Ordinal));
    }

    [Fact]
    public void TryLoad_CorruptedCacheReturnsMissAndDeletesFile()
    {
        using var tempDir = new TempDirectory();
        var cache = new ReferenceDecodedMeshDiskCache12(tempDir.Path);
        var metadata = CreateMetadata(64, 1000);
        cache.Store(metadata, null, CreatePayload());
        var path = cache.GetCachePath(metadata);
        File.WriteAllBytes(path, [0x42, 0x61, 0x64]);

        Assert.False(cache.TryLoad(metadata, null, out _));
        Assert.False(File.Exists(path));
    }

    // Test 19's sentinels: each value occurs once in a one-submesh stack payload, so the tests can find the bytes.
    private const float StarfieldLayer1NormalIntensity = 0.3125f;
    private const float StarfieldBlender0Intensity = 0.6875f;

    /// <summary>
    ///     Test 19's three-layer draw (RESOLUTIONS U18): layer 1 an absent color on a texture set (0xFF000000) and a
    ///     normal replacement (0x0000CE32, bytes 50 and -50); layer 2 an absent color without a texture set (0xFFFFFFFF)
    ///     whose NORMAL is the path entry, so its NormalConstant is null; blender 0 a replacement mask (0xFFBF4080, merge
    ///     input Mask 0.5019608), blender 1 an absent mask (0xFFFFFFFF, Mask 1); layer 1's UV offset holds h(0.1).
    /// </summary>
    private static StarfieldLayerStackDraw CreateStarfieldThreeLayerDraw()
    {
        StarfieldDrawLayer[] layers =
        [
            new StarfieldDrawLayer(
                new StarfieldMaterialSlot(@"textures\sf\base_color.dds", null),
                new StarfieldMaterialSlot(@"textures\sf\base_normal.dds", null),
                TintLerp: true,
                TintFromVertex: false,
                TintRgba8: 0x66854020u,
                NormalIntensity: 1f,
                UvTransform: new Vector4(1f, 1f, 0f, 0f),
                Clamp: false,
                ColorConstant: null,
                NormalConstant: null),
            new StarfieldDrawLayer(
                new StarfieldMaterialSlot(null, null),
                new StarfieldMaterialSlot(null, 0xFFFF4CB2u),
                TintLerp: false,
                TintFromVertex: true,
                TintRgba8: 0u,
                NormalIntensity: StarfieldLayer1NormalIntensity,
                UvTransform: new Vector4((float)(Half)2.2f, (float)(Half)2.2f, (float)(Half)0.1f, 0f),
                Clamp: true,
                ColorConstant: 0xFF000000u,
                NormalConstant: 0x0000CE32u),
            new StarfieldDrawLayer(
                new StarfieldMaterialSlot(null, null),
                new StarfieldMaterialSlot(@"textures\sf\l2_normal.dds", null),
                TintLerp: true,
                TintFromVertex: false,
                TintRgba8: 0x40C08020u,
                NormalIntensity: 0.75f,
                UvTransform: new Vector4(4f, 4f, 0.5f, 0.5f),
                Clamp: false,
                ColorConstant: 0xFFFFFFFFu,
                NormalConstant: null)
        ];
        StarfieldDrawBlender[] blenders =
        [
            new StarfieldDrawBlender(
                new StarfieldMergeBlenderInput(
                    StarfieldMergeOperator.Linear, 3u, 0.5019608f, StarfieldBlender0Intensity, 0x3Bu, 0.33f, 0.44f, 2),
                new StarfieldMaterialSlot(null, 0xFFBF4080u),
                0xFFBF4080u,
                new Vector4(1f, 1f, 0f, 0.25f),
                false),
            new StarfieldDrawBlender(
                new StarfieldMergeBlenderInput(StarfieldMergeOperator.Additive, 1u, 1f, 1f, 0x3Bu, 0f, 0f, 0),
                default,
                0xFFFFFFFFu,
                new Vector4(1f, 1f, 0f, 0f),
                true)
        ];
        return new StarfieldLayerStackDraw(
            3,
            layers,
            blenders,
            ["absent-color: game constant (black on a texture set)", "linear-merge: loaded-texture view Inferred"]);
    }

    /// <summary>
    ///     Three submeshes: the stack under constant Multiply (its vertex holding raw COLOR with alpha 0x40), a refused
    ///     stack with no record, and the same stack under vertex Multiply.
    /// </summary>
    private static ReferenceDecodedMeshPayload12 CreateStarfieldLayerStackPayload(StarfieldLayerStackDraw draw)
    {
        var source = Assert.Single(CreatePayload().Submeshes);
        var vertices = (GpuMeshUploader.GpuVertex[])source.Vertices.Clone();
        vertices[0].VertexColorRgba = 0x401E140Au;
        var stack = source with
        {
            Vertices = vertices,
            DiffuseTexturePath = @"materials\test\stack.mat",
            StarfieldMaterialColor = new StarfieldMaterialColorRenderState(
                StarfieldMaterialColorRenderMode.ConstantMultiply,
                new Vector4(13f / 255f, 55f / 255f, 133f / 255f, 1f)),
            StarfieldLayers = draw
        };
        return new ReferenceDecodedMeshPayload12(
        [
            stack,
            source with { StarfieldLayerRefusal = "uv-second-set: test" },
            stack with
            {
                StarfieldMaterialColor = new StarfieldMaterialColorRenderState(
                    StarfieldMaterialColorRenderMode.VertexMultiply,
                    Vector4.Zero)
            }
        ]);
    }

    private static ReferenceDecodedMeshPayload12 CreateSingleStarfieldLayerStackPayload()
    {
        var payload = CreateStarfieldLayerStackPayload(CreateStarfieldThreeLayerDraw());
        return payload with { Submeshes = [payload.Submeshes[0]] };
    }

    // Field by field: StarfieldLayerStackDraw is a record class whose lists compare by reference.
    private static void AssertStarfieldLayerStackEqual(StarfieldLayerStackDraw expected, StarfieldLayerStackDraw? actual)
    {
        Assert.NotNull(actual);
        Assert.NotSame(expected, actual);
        Assert.Equal(expected.DrawnCount, actual.DrawnCount);
        Assert.Equal(expected.Layers.Count, actual.Layers.Count);
        for (var i = 0; i < expected.Layers.Count; i++)
        {
            var e = expected.Layers[i];
            var a = actual.Layers[i];
            Assert.Equal(e.Color.TexturePath, a.Color.TexturePath);
            Assert.Equal(e.Color.ReplacementRgba, a.Color.ReplacementRgba);
            Assert.Equal(e.Normal.TexturePath, a.Normal.TexturePath);
            Assert.Equal(e.Normal.ReplacementRgba, a.Normal.ReplacementRgba);
            Assert.Equal(e.TintLerp, a.TintLerp);
            Assert.Equal(e.TintFromVertex, a.TintFromVertex);
            Assert.Equal(e.TintRgba8, a.TintRgba8);
            Assert.Equal(e.NormalIntensity, a.NormalIntensity);
            Assert.Equal(e.UvTransform, a.UvTransform);
            Assert.Equal(e.Clamp, a.Clamp);
            Assert.Equal(e.ColorConstant, a.ColorConstant);
            Assert.Equal(e.NormalConstant, a.NormalConstant);
            Assert.Equal(e.SamplesSecondUv, a.SamplesSecondUv);
            // A member added to the record later and left out of the cache fails here.
            Assert.Equal(e, a);
        }

        Assert.Equal(expected.Blenders.Count, actual.Blenders.Count);
        for (var i = 0; i < expected.Blenders.Count; i++)
        {
            var e = expected.Blenders[i];
            var a = actual.Blenders[i];
            Assert.Equal(e.Input.Operator, a.Input.Operator);
            Assert.Equal(e.Input.Flags, a.Input.Flags);
            Assert.Equal(e.Input.Mask, a.Input.Mask);
            Assert.Equal(e.Input.Intensity, a.Input.Intensity);
            Assert.Equal(e.Input.Channels, a.Input.Channels);
            Assert.Equal(e.Input.Position, a.Input.Position);
            Assert.Equal(e.Input.Contrast, a.Input.Contrast);
            Assert.Equal(e.Input.VertexChannel, a.Input.VertexChannel);
            Assert.Equal(e.Mask.TexturePath, a.Mask.TexturePath);
            Assert.Equal(e.Mask.ReplacementRgba, a.Mask.ReplacementRgba);
            Assert.Equal(e.MaskConstant, a.MaskConstant);
            Assert.Equal(e.UvTransform, a.UvTransform);
            Assert.Equal(e.Clamp, a.Clamp);
            Assert.Equal(e.SamplesSecondUv, a.SamplesSecondUv);
            Assert.Equal(e, a);
        }

        Assert.Equal(expected.Notes, actual.Notes);
    }

    private static MeshArchiveLookupMetadata CreateMetadata(
        uint? fileRawSize,
        long archiveTicks,
        bool found = true)
    {
        return new MeshArchiveLookupMetadata(
            "meshes\\clutter\\crate.nif",
            found,
            $"archive-set:{archiveTicks}",
            found ? "C:\\Games\\FalloutNV\\Data\\Meshes.bsa" : null,
            found ? 123_456L : null,
            found ? archiveTicks : null,
            found ? 0x0123456789ABCDEFUL : null,
            fileRawSize,
            fileRawSize,
            found ? 2048U : null);
    }

    private static int FindPayloadOffset(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, false);
        using var reader = new BinaryReader(stream);
        _ = reader.ReadBytes(8); // magic
        _ = reader.ReadInt32(); // container version
        _ = reader.ReadInt32(); // decoder version
        var keyLength = reader.ReadInt32();
        _ = reader.ReadBytes(keyLength);
        Assert.False(reader.ReadBoolean()); // positive entry
        return checked((int)stream.Position);
    }

    private static ReferenceDecodedMeshPayload12 CreatePayload()
    {
        var vertex = new GpuMeshUploader.GpuVertex
        {
            Position = new Vector3(10, 20, 30),
            Normal = new Vector3(0, 0, 1),
            TexCoord = new Vector2(0.25f, 0.75f),
            // Byte-derived on purpose. Vertex colour is stored as R8G8B8A8_UNORM, which is bit-exact
            // for the b/255 values every real NIF supplies but quantizes an arbitrary float — 0.1f
            // came back as 26/255. Do not "simplify" these back to round decimals; the fixture would
            // then be asserting a precision the format never promised.
            VertexColor = new Vector4(26f / 255f, 51f / 255f, 77f / 255f, 43f / 255f),
            Tangent = new Vector3(1, 0, 0),
            Bitangent = new Vector3(0, 1, 0)
        };

        return new ReferenceDecodedMeshPayload12([
            new ReferenceDecodedSubmeshPayload12(
                [vertex],
                [0, 1, 2],
                "textures\\foo.dds",
                "textures\\foo_n.dds",
                true,
                NifAlphaRenderMode.Blend,
                true,
                true,
                0.5f,
                6,
                7,
                8,
                0.9f,
                true,
                false,
                new Vector3(1, 2, 3),
                4.5f,
                true,
                IsLeafBillboard: true,
                IsDecal: true,
                EffectTint: new Vector3(0.478f, 0.478f, 0.478f),
                EffectFalloffParams: new Vector4(0.98481f, 0.17365f, 1f, 0f),
                HasEffectFalloff: true,
                ClampTextureU: true,
                ClampTextureV: false,
                SoftParticleFalloffDepth: 321f,
                MaterialAlphaController: new NifMaterialAlphaController(
                    17,
                    "sStorm03:0",
                    NifKeyInterpolation.Linear,
                    [
                        new NifFloatKey(0f, 0f),
                        new NifFloatKey(2.3333f, 0.5f),
                        new NifFloatKey(45f, 0f)
                    ],
                    null,
                    new NifAlphaControllerClock(1f, 0f, 0f, 45f, NifCycleType.Loop),
                    new NifAlphaControllerClock(1f, 0f, 0f, 45f, NifCycleType.Loop)),
                PhysicsLiteSway: new PhysicsLiteSwayDescriptor(
                    19,
                    new Vector3(-55.7041f, 0.05523f, -19.1407f),
                    -Vector3.UnitY,
                    -MathF.PI / 2f,
                    MathF.PI / 2f,
                    0.35f,
                    0.18f),
                IsLighting30: true,
                Lighting30GlowMapTexturePath: "textures\\foo_g.dds",
                Lighting30EmissionColor: new Vector3(0.25f, 0.5f, 0.75f),
                Lighting30EmissionMultiplier: 2.5f,
                BgsmGlowMapTexturePath: "textures\\foo_g.dds",
                BgsmEmissionColor: new Vector3(0.125f, 0.25f, 0.375f),
                IsTallGrass: true,
                ClassicEnvironmentMapTexturePath: "textures\\effects\\chrome_e.dds",
                ClassicEnvironmentMaskTexturePath: "textures\\foo_m.dds",
                ClassicEnvironmentMapScale: 1.25f,
                ClassicEnvironmentMapUsesWindowReflection: true,
                ClassicEnvironmentMapIsSphereMap: true,
                ClassicBasicShaderMode: FnvClassicBasicShaderMode.Sls1013VertexColor,
                SourceBlockIndex: 41,
                BillboardMode: NifBillboardMode.AlwaysFaceCenter,
                EngineZWriteOff: true,
                DepthTestOff: true,
                UsesExternalEmittance: true,
                ExternalEmittanceInfluence: 0.625f,
                IsTreeAnimation: true)
        ]);
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Directory.CreateDirectory(Path);
        }

        public string Path { get; } = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(),
            "ReferenceDecodedMeshDiskCache12Tests_" + Guid.NewGuid().ToString("N"));

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, true);
            }
        }
    }
}
