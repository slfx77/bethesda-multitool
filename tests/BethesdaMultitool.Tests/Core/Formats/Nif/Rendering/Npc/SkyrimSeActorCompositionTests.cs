using System.Numerics;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Discriminates explicit SSE source admission, selected partitions, materials and atomic actor assembly.</summary>
public sealed class SkyrimSeActorCompositionTests
{
    private static readonly ushort[] FirstTriangle = [0, 1, 2];
    private static readonly ushort[] SecondTriangle = [1, 3, 2];
    private static readonly ushort[] AllTriangles = [0, 1, 2, 1, 3, 2];
    private static readonly string[] SkinSlots =
        ["textures/source_d.dds", "textures/source_msn.dds", "textures/source_sk.dds",
            "textures/detail.dds", "", "", "textures/tint.dds", "textures/source_s.dds", ""];

    /// <summary>Full assembly retains the selected endpoint, clothing and whole baked head before any crop.</summary>
    [Fact]
    public void FullActorUsesSelectedPartitionsAndBakedFaceWithoutBaseHeadFallback()
    {
        using var files = new ActorFiles();
        using var meshes = MeshArchiveSet.Open(AssetSourcePlan.FromPaths([files.Directory]));
        using var textures = new NifTextureResolver();
        var caches = new NpcCompositionCaches();
        var plan = NpcCompositionPlanner.CreatePlan(Appearance(), meshes, textures, caches,
            new NpcCompositionOptions { IncludeWeapon = false });
        var scene = Assert.IsType<GlbScene>(NpcCompositionExportAdapter.BuildNpc(plan, meshes, textures, caches));
        Assert.Collection(scene.MeshParts,
            body =>
            {
                Assert.Equal("meshes/body_1.nif", body.Submesh.SourceNifPath);
                Assert.Equal(SecondTriangle, body.Submesh.Triangles);
            },
            clothing =>
            {
                Assert.Equal("meshes/clothing.nif", clothing.Submesh.SourceNifPath);
                Assert.Equal(FirstTriangle, clothing.Submesh.Triangles);
            },
            face =>
            {
                Assert.Equal("meshes/baked.nif", face.Submesh.SourceNifPath);
                Assert.Equal(AllTriangles, face.Submesh.Triangles);
            });
        Assert.All(scene.MeshParts, part =>
        {
            Assert.NotNull(part.Skin);
            var joint = scene.Nodes[Assert.Single(part.Skin.JointNodeIndices)];
            Assert.Equal("Bone_1", joint.Name);
            Assert.Equal("Bone", joint.LookupName);
            Assert.Equal(1, joint.SourceBlockIndex);
            Assert.Equal(GlbNodeKind.Skeleton, joint.Kind);
            Assert.Equal(-1f, Assert.Single(part.Skin.InverseBindMatrices).M43);
            Assert.All(part.Skin.PerVertexInfluences, row => Assert.Equal((0, 1f), Assert.Single(row)));
            Assert.NotNull(part.Submesh.ShaderMetadata!.SkyrimSeActorLighting);
            Assert.Null(part.Submesh.ShaderMetadata.OriginalSkyrimLighting);
        });
        Assert.DoesNotContain(scene.MeshParts, part => part.Submesh.SourceNifPath == "meshes/base-decoy.nif");
        Assert.Empty(caches.EgmFiles);
        Assert.Empty(caches.EgtFiles);
    }

    /// <summary>A piece that cannot be prepared is left out with a note and the rest is drawn; without any piece there is no person.</summary>
    /// <param name="failure">What is wrong with the files.</param>
    /// <param name="named">The file that the note names.</param>
    /// <param name="drawn">The files that are drawn.</param>
    [Theory]
    [InlineData("companion", "body_1.nif", "clothing.nif baked.nif")]
    [InlineData("head", "baked.nif", "body_1.nif clothing.nif")]
    [InlineData("profile", "baked.nif", "body_1.nif clothing.nif")]
    [InlineData("all", "baked.nif", "")]
    [InlineData("raw-weight", "body_1.nif", "clothing.nif baked.nif")]
    public void APieceThatFailsIsLeftOutWithANote(string failure, string named, string drawn)
    {
        ArgumentNullException.ThrowIfNull(drawn);
        using var files = new ActorFiles();
        if (failure == "companion")
        {
            File.Delete(Path.Combine(files.Directory, "meshes", "body_0.nif"));
        }
        else if (failure == "head")
        {
            File.Delete(Path.Combine(files.Directory, "meshes", "baked.nif"));
        }
        else if (failure == "profile")
        {
            files.Write("baked.nif", NifK4SkyrimFixtures.SkinnedScene());
        }
        else if (failure == "all")
        {
            foreach (var name in new[] { "body_1.nif", "clothing.nif", "baked.nif" })
            {
                File.Delete(Path.Combine(files.Directory, "meshes", name));
            }
        }
        using var meshes = MeshArchiveSet.Open(AssetSourcePlan.FromPaths([files.Directory]));
        using var textures = new NifTextureResolver();
        var caches = new NpcCompositionCaches();
        var plan = NpcCompositionPlanner.CreatePlan(Appearance(failure == "raw-weight" ? .5f : null),
            meshes, textures, caches, new NpcCompositionOptions { IncludeWeapon = false });
        if (drawn.Length == 0)
        {
            var error = Assert.Throws<NotSupportedException>(() =>
                NpcCompositionExportAdapter.BuildNpc(plan, meshes, textures, caches));
            Assert.Contains(named, error.Message, StringComparison.Ordinal);
            return;
        }
        var scene = Assert.IsType<GlbScene>(NpcCompositionExportAdapter.BuildNpc(plan, meshes, textures, caches));
        Assert.Equal(drawn.Split(' '), scene.MeshParts.Select(part => Path.GetFileName(part.Submesh.SourceNifPath)));
        Assert.Contains(scene.SourceNotes, note => note.Contains(named, StringComparison.Ordinal));
    }

    /// <summary>A bone that the skeleton does not have hangs on the root of the scene, where the piece has it, as a horker's does.</summary>
    [Fact]
    public void ABoneOnlyThePieceHasHangsOnTheRoot()
    {
        using var files = new ActorFiles();
        files.Write("skeleton.nif", NifK5SkyrimSeFixtures.Scene());
        using var meshes = MeshArchiveSet.Open(AssetSourcePlan.FromPaths([files.Directory]));
        using var textures = new NifTextureResolver();
        var caches = new NpcCompositionCaches();
        var plan = NpcCompositionPlanner.CreatePlan(Appearance(), meshes, textures, caches, new NpcCompositionOptions { IncludeWeapon = false });
        var scene = Assert.IsType<GlbScene>(NpcCompositionExportAdapter.BuildNpc(plan, meshes, textures, caches));
        Assert.Equal(3, scene.MeshParts.Count);
        var joint = scene.Nodes[Assert.Single(scene.MeshParts[0].Skin!.JointNodeIndices)];
        Assert.Equal((GlbNodeKind.Attachment, (string?)null), (joint.Kind, joint.LookupName));
        Assert.Equal(GlbScene.RootNodeIndex, joint.ParentIndex);
        Assert.Equal(new Vector3(0, 0, 1), joint.LocalTransform.Translation);
    }

    /// <summary>A piece that breaks off halfway leaves no node, no name and no mesh part behind.</summary>
    [Fact]
    public void AFailedPieceLeavesNothingInTheScene()
    {
        var scene = new GlbScene();
        var kept = scene.AddNode("kept", 0, Matrix4x4.Identity, Matrix4x4.Identity, GlbNodeKind.Skeleton, lookupName: "kept");
        Assert.False(scene.TryAdd("broken", () =>
        {
            scene.AddNode("half", kept, Matrix4x4.Identity, Matrix4x4.Identity, GlbNodeKind.Attachment, lookupName: "half");
            throw new InvalidDataException("the second half is missing");
        }));
        Assert.Equal(2, scene.Nodes.Count);
        Assert.Contains("broken", Assert.Single(scene.SourceNotes), StringComparison.Ordinal);
        Assert.True(scene.TryAdd("whole", () =>
            scene.AddNode("half", kept, Matrix4x4.Identity, Matrix4x4.Identity, GlbNodeKind.Attachment, lookupName: "half")));
        Assert.Equal(3, scene.Nodes.Count);
        Assert.Throws<ArgumentException>(() => scene.TryAdd("mistake", () => throw new ArgumentException("ours")));
    }

    /// <summary>Partition-local indices must be mapped once before selecting a nonidentity second partition.</summary>
    [Fact]
    public void BipedSelectionUsesRetainedSsePartitionMapsAndMaterials()
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var part = Assert.Single(NifExportExtractor.Extract(bytes, info).MeshParts);
        var skin = new TextureSetRecord { FormId = 11 };
        var body = Part("body.nif", 1u << 8, 0, skin);
        var clothing = Part("clothing.nif", 4, 1, new TextureSetRecord { FormId = 12 });
        var state = new OriginalSkyrimBipedState([body, clothing]);
        var selected = Assert.Single(state.SelectPartitions(bytes, info, part.Submesh, body, part.Skin));
        Assert.Equal(SecondTriangle, selected.Triangles);
        Assert.Same(skin, selected.TextureSet);
        Assert.Equal(AllTriangles, part.Submesh.Triangles);
        Assert.Throws<InvalidDataException>(() => state.SelectPartitions(bytes, info, part.Submesh, body));
    }

    /// <summary>A triangle with two equal corners draws nothing; it does not cost a dragon its body, whichever list keeps it.</summary>
    [Fact]
    public void ACollapsedTriangleIsLeftOut()
    {
        ushort[] withCollapsed = [0, 1, 2, 1, 1, 3, 1, 3, 2];
        Assert.Equal(AllTriangles, OriginalSkyrimBipedState.SelectTriangles(withCollapsed, 4,
            [FirstTriangle, SecondTriangle], [true, true]));
        Assert.Equal(SecondTriangle, OriginalSkyrimBipedState.SelectTriangles(AllTriangles, 4,
            [FirstTriangle, [3, 1, 3, 1, 3, 2]], [false, true]));
        Assert.Throws<InvalidDataException>(() => OriginalSkyrimBipedState.SelectTriangles(withCollapsed, 4,
            [FirstTriangle], [true]));
    }

    /// <summary>A body may be one glowing effect surface, as a wisp's is; it has no lighting values to prepare.</summary>
    [Fact]
    public void AnEffectSurfaceNeedsNoLightingValues()
    {
        var bytes = NifK5SkyrimSeFixtures.EffectScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var mesh = new RenderableSubmesh { Positions = [0, 0, 0, 1, 0, 0, 0, 1, 0], Triangles = FirstTriangle, SourceBlockIndex = 1 };
        Assert.Same(mesh, new SkyrimSeActorMaterial(bytes, info).Prepare(mesh));
    }

    /// <summary>The typed partition snapshot owns maps, palettes, triangles and influence buffers.</summary>
    [Fact]
    public void PartitionSnapshotDoesNotAliasTheRetainedSourceBuffers()
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var source = Assert.Single(NifExportExtractor.Extract(bytes, info).MeshParts).Skin!.SourcePartitions![1];
        var copy = source.Snapshot();
        Assert.Equal(1, copy.Ordinal);
        Assert.Equal(source.VertexMap, copy.VertexMap);
        Assert.Equal(source.Triangles!.Indices, copy.Triangles!.Indices);
        source.Triangles.Indices[0] = 2;
        Assert.Equal(0, copy.Triangles.Indices[0]);
        Assert.NotSame(source.Bones, copy.Bones);
        Assert.NotSame(source.VertexMap, copy.VertexMap);
        Assert.NotSame(source.Weights, copy.Weights);
        Assert.NotSame(source.BoneIndices, copy.BoneIndices);
    }

    /// <summary>Selected source textures and QNAM enter an explicitly marked SSE carrier, never original-TESV metadata.</summary>
    [Fact]
    public void SseSkinUsesActualTxstAndRetainsAnExplicitSourceProfile()
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene(shader: SkinShader());
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var source = Assert.Single(NifExportExtractor.Extract(bytes, info).MeshParts).Submesh;
        var prepared = new SkyrimSeActorMaterial(bytes, info).Prepare(source);
        var selected = new TextureSetRecord
        {
            FormId = 15,
            Flags = 4,
            DiffuseTexture = "selected_d.dds",
            NormalTexture = "selected_msn.dds",
            GlowTexture = "selected_sk.dds",
            Texture07 = "selected_s.dds"
        };
        OriginalSkyrimSkinMaterialPolicy.Apply(prepared, selected, new Vector3(.5f), SkyrimActorSourceProfile.SkyrimSpecialEdition);
        var skin = Assert.IsType<OriginalSkyrimSkinMaterial>(prepared.OriginalSkyrimSkin);
        Assert.Equal(SkyrimActorSourceProfile.SkyrimSpecialEdition, skin.SourceProfile);
        Assert.False(skin.IsFacegenHead);
        Assert.Equal(new Vector3(0.49803924560546875f), skin.TintColor);
        Assert.Equal(@"textures\selected_d.dds", skin.DiffuseTexturePath);
        Assert.Equal(@"textures\selected_msn.dds", skin.NormalTexturePath);
        Assert.Equal(@"textures\selected_sk.dds", skin.SubsurfaceTexturePath);
        Assert.Equal(@"textures\selected_s.dds", skin.SpecularTexturePath);
        Assert.Equal(new Vector4(1.25f, .625f, 2.5f, 40f), skin.Specular);
        Assert.Equal(.3f, skin.SoftLightingRolloff);
        Assert.Null(prepared.NormalMapTexturePath);
        Assert.Null(prepared.ShaderMetadata!.OriginalSkyrimLighting);
        Assert.Null(source.ShaderMetadata!.SkyrimSeActorLighting);
        Assert.Null(source.OriginalSkyrimSkin);
        Assert.Throws<NotSupportedException>(() => OriginalSkyrimSkinMaterialPolicy.Apply(source,
            selected, Vector3.One, SkyrimActorSourceProfile.SkyrimSpecialEdition));
    }

    /// <summary>Baked FaceGen retains source detail/tint lanes and ignores body QNAM instead of regenerating a head.</summary>
    [Fact]
    public void BakedHeadKeepsAuthoredOverlayAndStrictLightingValues()
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene(shader: SkinShader(),
            attributes: NifK5SkyrimSeFixtures.UvBit | NifK5SkyrimSeFixtures.NormalBit |
                NifK5SkyrimSeFixtures.TangentBit | NifK5SkyrimSeFixtures.SkinnedBit | NifK5SkyrimSeFixtures.FullPrecisionBit,
            shapeType: "BSDynamicTriShape");
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var source = Assert.Single(NifExportExtractor.Extract(bytes, info).MeshParts).Submesh;
        var prepared = new SkyrimSeActorMaterial(bytes, info).Prepare(source);
        OriginalSkyrimSkinMaterialPolicy.Apply(prepared, null, new Vector3(float.NaN), SkyrimActorSourceProfile.SkyrimSpecialEdition);
        var skin = Assert.IsType<OriginalSkyrimSkinMaterial>(prepared.OriginalSkyrimSkin);
        Assert.True(skin.IsFacegenHead);
        Assert.Equal(Vector3.One, skin.TintColor);
        Assert.Equal(@"textures\detail.dds", skin.DetailTexturePath);
        Assert.Equal(@"textures\tint.dds", skin.TintTexturePath);
        Assert.Equal(@"textures\source_d.dds", skin.DiffuseTexturePath);
        Assert.Equal(SkyrimActorSourceProfile.SkyrimSpecialEdition, skin.SourceProfile);
    }

    /// <summary>Unsupported source lighting still refuses rather than converting into an ordinary material.</summary>
    /// <param name="invalidRolloff">Whether the authored failure is a nonfinite scalar instead of a projected program.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnsupportedSseSkinDoesNotPublishAMaterial(bool invalidRolloff)
    {
        var shader = SkinShader() with
        {
            Flags1 = SkinShader().Flags1 | (invalidRolloff ? 0u : 1u << 23),
            LightingEffect1 = invalidRolloff ? float.NaN : .3f
        };
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene(shader: shader);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var source = Assert.Single(NifExportExtractor.Extract(bytes, info).MeshParts).Submesh;
        var prepared = new SkyrimSeActorMaterial(bytes, info).Prepare(source);
        Assert.Throws<NotSupportedException>(() => OriginalSkyrimSkinMaterialPolicy.Apply(prepared,
            null, Vector3.One, SkyrimActorSourceProfile.SkyrimSpecialEdition));
        Assert.Null(prepared.OriginalSkyrimSkin);
    }

    /// <summary>Only explicit SSE actor preparation admits the source hair tint to the native scene carrier.</summary>
    /// <param name="actorPrepared">Whether the source has passed the actor-only typed material preparation.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SseHairTintNeedsExplicitActorPreparation(bool actorPrepared)
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene(shader: new NifK4Lighting
        {
            ShaderType = 6,
            Flags1 = 1u << 18,
            TypeFields = [.2f, .4f, .6f]
        });
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var source = Assert.Single(NifExportExtractor.Extract(bytes, info).MeshParts).Submesh;
        var prepared = actorPrepared ? new SkyrimSeActorMaterial(bytes, info).Prepare(source) : source;
        var scene = new BethesdaViewerScene("SSE hair source", BethesdaViewerScenePurpose.NpcAppearance,
            game: BethesdaGame.Skyrim);
        scene.MeshParts.Add(new BethesdaViewerMeshPart { Name = "hair", NodeIndex = 0, Submesh = prepared });
        var decoded = Assert.Single(BethesdaViewerSceneDecoder12.Decode(scene).MeshParts).Submesh;
        Assert.Equal(actorPrepared ? new Vector3(.2f, .4f, .6f) : (Vector3?)null, decoded.OriginalSkyrimHairTint);
        Assert.Null(prepared.ShaderMetadata!.OriginalSkyrimHairTint);
        Assert.Null(prepared.ShaderMetadata.OriginalSkyrimLighting);
        Assert.Null(source.ShaderMetadata!.SkyrimSeActorLighting);
    }

    /// <summary>Creates distinct typed shader values and every authored skin texture lane.</summary>
    /// <returns>An independent K5 fixture specification.</returns>
    private static NifK4Lighting SkinShader() => new()
    {
        ShaderType = 4,
        Flags1 = (1u << 10) | (1u << 12) | 1u,
        Flags2 = 1u << 25,
        Slots = (string[])SkinSlots.Clone()
    };

    /// <summary>Creates a selected source armature without changing endpoint or material ownership.</summary>
    /// <param name="path">Authored source path.</param>
    /// <param name="slots">Actual addon/armor slots.</param>
    /// <param name="priority">Authored selected-sex priority.</param>
    /// <param name="texture">Actual selected TXST, if any.</param>
    /// <param name="companion">Required authored endpoint companion.</param>
    /// <param name="weight">Interior weight whose original authored value is unavailable.</param>
    /// <returns>A detached source item.</returns>
    private static EquippedItem Part(string path, uint slots, byte priority, TextureSetRecord? texture = null,
        string? companion = null, float? weight = null) => new()
        {
            BipedFlags = slots,
            MeshPath = path,
            SkyrimArmature = new OriginalSkyrimArmature(1, 2, slots, slots, priority, 2,
            path, companion, priority == 0, true, texture, weight)
        };

    /// <summary>Creates a full actor plan with actual body, clothing and a baked-head/base-head discriminator.</summary>
    /// <param name="weight">An interior value without its original authored weight, or an exact endpoint.</param>
    /// <returns>The selected source appearance.</returns>
    private static NpcAppearance Appearance(float? weight = null) => new()
    {
        Game = BethesdaGame.Skyrim,
        NpcFormId = 0x800,
        SkeletonNifPath = "meshes/skeleton.nif",
        FaceGenNifPath = "meshes/baked.nif",
        BaseHeadNifPath = "meshes/base-decoy.nif",
        HeadPartNifPaths = ["meshes/base-decoy.nif"],
        SkinParts = [Part("meshes/body_1.nif", 1u << 8, 0, companion: "meshes/body_0.nif", weight: weight)],
        EquippedItems = [Part("meshes/clothing.nif", 4, 1)]
    };

    /// <summary>Owns only the synthetic actor files created by one test.</summary>
    private sealed class ActorFiles : IDisposable
    {
        internal string Directory { get; } = Path.Combine(Path.GetTempPath(), "bmt-sse-actor-" + Guid.NewGuid().ToString("N"));

        /// <summary>Writes an exact BS100 skeleton and required source components.</summary>
        internal ActorFiles()
        {
            System.IO.Directory.CreateDirectory(Path.Combine(Directory, "meshes"));
            Write("skeleton.nif", NifK5SkyrimSeFixtures.SkinnedScene());
            Write("body_1.nif", NifK5SkyrimSeFixtures.SkinnedScene());
            Write("body_0.nif", NifK5SkyrimSeFixtures.SkinnedScene());
            Write("clothing.nif", NifK5SkyrimSeFixtures.SkinnedScene());
            Write("baked.nif", NifK5SkyrimSeFixtures.DynamicScene());
            Write("base-decoy.nif", NifK5SkyrimSeFixtures.Scene());
        }

        /// <summary>Writes one test-owned model.</summary>
        /// <param name="name">The synthetic leaf name.</param>
        /// <param name="bytes">The independent fixture bytes.</param>
        internal void Write(string name, byte[] bytes) => File.WriteAllBytes(Path.Combine(Directory, "meshes", name), bytes);

        /// <summary>Deletes only the test-owned synthetic directory.</summary>
        public void Dispose() => System.IO.Directory.Delete(Directory, recursive: true);
    }
}
