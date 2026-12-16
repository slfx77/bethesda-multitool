using System.Numerics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

public sealed class BethesdaViewerSceneDecoder12Tests
{
    [Fact]
    public void DecodePreservesSceneGraphResourcesSkinsNpcSemanticsSkyWaterAndSeams()
    {
        var scene = new BethesdaViewerScene(
            "assembled-npc",
            BethesdaViewerScenePurpose.NpcAppearance,
            new BethesdaViewerBounds(new Vector3(-1f), new Vector3(2f)),
            BethesdaGame.Fallout76,
            [@"C:\Game\Data\Textures.ba2", @"C:\Game\Data\Fallout76.ba2"]);
        var skeletonNode = scene.AddNode(
            "Spine_1",
            BethesdaViewerScene.RootNodeIndex,
            Matrix4x4.CreateTranslation(1f, 2f, 3f),
            Matrix4x4.CreateTranslation(4f, 5f, 6f),
            BethesdaViewerNodeRole.Skeleton,
            "Spine");
        var shaderMetadata = new NifShaderTextureMetadata
        {
            PropertyType = "BSLightingShaderProperty",
            MaterialPath = @"materials\actors\body.bgsm"
        };
        var bindPose = new[] { 10f, 11f, 12f, 13f, 14f, 15f, 16f, 17f, 18f };
        var npc = new RenderableSubmesh
        {
            ShapeName = "Face",
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Triangles = [0, 1, 2],
            DiffuseTexturePath = @"textures\facegen_egt\npc.dds",
            ShaderMetadata = shaderMetadata,
            UseVertexColors = true,
            UseVertexAlphaForOpacity = false,
            MaterialDiffuse = (0.2f, 0.3f, 0.4f),
            IsEyeEnvmap = true,
            EnvMapScale = 0.75f,
            RenderOrder = 7,
            TintColor = (0.25f, 0.5f, 0.75f),
            IsFaceGen = true,
            SubsurfaceColor = (0.8f, 0.35f, 0.2f),
            AnimatedEmissiveColor = (0.1f, 0.2f, 0.3f),
            EmissiveColor = (0.4f, 0.5f, 0.6f),
            BindPosePositions = bindPose,
            SourceNifPath = @"meshes\actors\head.nif"
        };
        var jointIndices = new[] { skeletonNode };
        var inverseBinds = new[] { Matrix4x4.CreateTranslation(-4f, -5f, -6f) };
        (int BoneIdx, float Weight)[][] influences = [[(0, 1f)], [(0, 1f)], [(0, 1f)]];
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "Face",
            NodeIndex = skeletonNode,
            Submesh = npc,
            Skin = new BethesdaViewerSkinBinding
            {
                JointNodeIndices = jointIndices,
                InverseBindMatrices = inverseBinds,
                PerVertexInfluences = influences
            }
        });
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "Sky",
            NodeIndex = BethesdaViewerScene.RootNodeIndex,
            Submesh = Triangle(@"textures\sky\stars.dds", SkyObjectType.Stars)
        });
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "Water",
            NodeIndex = BethesdaViewerScene.RootNodeIndex,
            Submesh = Triangle(RenderableSubmesh.WaterSurfaceTexturePath)
        });
        var rotationKeys = new[] { new BethesdaViewerQuaternionKey(0f, Quaternion.Identity) };
        var morphNames = new[] { "BlinkLeft" };
        var morphWeights = new[] { 0.25f };
        var animation = new BethesdaViewerAnimationClip(
            "Idle",
            0f,
            1f,
            true,
            [
                new BethesdaViewerNodeAnimationTrack(
                    skeletonNode,
                    1f,
                    0f,
                    BethesdaViewerKeyInterpolation.Linear,
                    rotationKeys,
                    BethesdaViewerKeyInterpolation.Linear,
                    [],
                    BethesdaViewerKeyInterpolation.Linear,
                    [])
            ],
            [
                new BethesdaViewerMorphWeightTrack(
                    0,
                    morphNames,
                    1f,
                    0f,
                    BethesdaViewerKeyInterpolation.Linear,
                    [new BethesdaViewerMorphWeightKey(0f, morphWeights)])
            ],
            [new BethesdaViewerTextKey(0.5f, "middle")]);
        animation = animation with { PingPongs = true };
        scene.AnimationClips.Add(animation);
        var stitchVertices = new[]
        {
            new BethesdaViewerMeshVertexIndex(0, 0),
            new BethesdaViewerMeshVertexIndex(1, 0)
        };
        scene.BoundaryStitchGroups.Add(new BethesdaViewerBoundaryStitchGroup
        {
            Vertices = stitchVertices
        });
        scene.AddGeneratedTexture(
            @"textures\facegen_egt\npc.dds",
            new DecodedTexture
            {
                MipLevels =
                [
                    new DecodedTextureMipLevel
                    {
                        Width = 1,
                        Height = 1,
                        Pixels = [10, 20, 30, 255]
                    }
                ]
            });
        Assert.True(scene.TryGetGeneratedTexture(@"textures\facegen_egt\npc.dds", out var sceneTexture));

        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);

        Assert.Equal(BethesdaViewerScene.CurrentContractVersion, decoded.ContractVersion);
        Assert.Equal(scene.SourceLabel, decoded.SourceLabel);
        Assert.Equal(BethesdaViewerScenePurpose.NpcAppearance, decoded.Purpose);
        Assert.Equal(BethesdaGame.Fallout76, decoded.Game);
        Assert.Equal(scene.Bounds, decoded.Bounds);
        Assert.Equal(scene.TextureSourcePaths.ToArray(), decoded.TextureSourcePaths.ToArray());
        Assert.NotSame(scene.TextureSourcePaths, decoded.TextureSourcePaths);
        Assert.Equal(scene.Nodes.Count, decoded.Nodes.Count);
        Assert.Equal(scene.Nodes[skeletonNode].LocalTransform, decoded.Nodes[skeletonNode].LocalTransform);
        Assert.Equal(scene.Nodes[skeletonNode].WorldTransform, decoded.Nodes[skeletonNode].WorldTransform);
        Assert.Equal("Spine", decoded.Nodes[skeletonNode].LookupName);
        Assert.Equal(scene.MeshParts.Count, decoded.MeshParts.Count);
        Assert.Equal(scene.MeshParts.Count, decoded.Mesh.Submeshes.Count);
        Assert.Same(decoded.MeshParts[0].Submesh, decoded.Mesh.Submeshes[0]);

        var decodedNpc = decoded.MeshParts[0];
        Assert.Equal(skeletonNode, decodedNpc.NodeIndex);
        Assert.Equal(npc.ShapeName, decodedNpc.NativeSemantics.ShapeName);
        Assert.Same(shaderMetadata, decodedNpc.NativeSemantics.ShaderMetadata);
        Assert.True(decodedNpc.NativeSemantics.UseVertexColors);
        Assert.False(decodedNpc.NativeSemantics.UseVertexAlphaForOpacity);
        Assert.True(decodedNpc.NativeSemantics.IsEyeEnvmap);
        Assert.Equal(npc.EnvMapScale, decodedNpc.NativeSemantics.EyeEnvironmentMapScale);
        Assert.Equal(npc.RenderOrder, decodedNpc.NativeSemantics.RenderOrder);
        Assert.Equal(npc.TintColor, decodedNpc.NativeSemantics.TintColor);
        Assert.True(decodedNpc.NativeSemantics.IsFaceGen);
        Assert.Equal(npc.SubsurfaceColor, decodedNpc.NativeSemantics.SubsurfaceColor);
        Assert.Equal(npc.SourceNifPath, decodedNpc.NativeSemantics.SourceNifPath);
        Assert.NotNull(decodedNpc.NativeSemantics.BindPosePositions);
        Assert.Equal(bindPose, decodedNpc.NativeSemantics.BindPosePositions);
        Assert.NotSame(bindPose, decodedNpc.NativeSemantics.BindPosePositions);

        Assert.NotSame(jointIndices, decodedNpc.Skin!.JointNodeIndices);
        Assert.NotSame(inverseBinds, decodedNpc.Skin.InverseBindMatrices);
        Assert.NotSame(influences, decodedNpc.Skin.PerVertexInfluences);
        Assert.Equal(jointIndices, decodedNpc.Skin.JointNodeIndices);
        Assert.Equal(inverseBinds, decodedNpc.Skin.InverseBindMatrices);
        Assert.Equal(influences[0], decodedNpc.Skin.PerVertexInfluences[0]);

        Assert.Equal(SkyObjectType.Stars, decoded.MeshParts[1].NativeSemantics.SkyType);
        Assert.Null(decoded.MeshParts[1].NativeSemantics.AuthoredSkyVertexColors);
        Assert.Equal(
            RenderableSubmesh.WaterSurfaceTexturePath,
            decoded.MeshParts[2].Submesh.DiffuseTexturePath);
        Assert.Single(decoded.AnimationClips);
        Assert.NotSame(animation, decoded.AnimationClips[0]);
        Assert.True(decoded.AnimationClips[0].PingPongs);
        Assert.Equal(skeletonNode, decoded.AnimationClips[0].NodeTracks[0].NodeIndex);
        Assert.NotSame(rotationKeys, decoded.AnimationClips[0].NodeTracks[0].RotationKeys);
        Assert.Equal(rotationKeys, decoded.AnimationClips[0].NodeTracks[0].RotationKeys);
        Assert.Equal(0, decoded.AnimationClips[0].MorphWeightTracks[0].MeshPartIndex);
        Assert.NotSame(morphNames, decoded.AnimationClips[0].MorphWeightTracks[0].TargetNames);
        Assert.NotSame(
            morphWeights,
            decoded.AnimationClips[0].MorphWeightTracks[0].Keys[0].Weights);
        Assert.Equal(
            morphWeights,
            decoded.AnimationClips[0].MorphWeightTracks[0].Keys[0].Weights);
        Assert.Single(decoded.BoundaryStitchGroups);
        Assert.NotSame(stitchVertices, decoded.BoundaryStitchGroups[0].Vertices);
        Assert.Equal(stitchVertices, decoded.BoundaryStitchGroups[0].Vertices);
        Assert.Single(decoded.GeneratedTextures);
        Assert.Same(sceneTexture, decoded.GeneratedTextures[@"textures\facegen_egt\npc.dds"]);
    }

    [Fact]
    public void DecodePreservesCubicAnimationPoseAndOwnsAllControlPointArrays()
    {
        // Four clamped cubic control points are a Bezier curve. At its midpoint these
        // channels have weights 1/8, 3/8, 3/8, 1/8, not linear endpoint interpolation.
        Vector3[] translations = [Vector3.Zero, new(8f, 0f, 0f), new(8f, 0f, 0f), Vector3.Zero];
        Quaternion[] rotations = [Quaternion.Identity, new(0f, 0f, 1f, 0f), new(0f, 0f, 1f, 0f), Quaternion.Identity];
        float[] scales = [1f, 3f, 3f, 1f];
        var transform = new NifBsplineTransformData(
            2f, 4f, new Vector3(4f, 5f, 6f), Quaternion.Identity, 1.5f,
            translations, rotations, scales);
        var scene = new BethesdaViewerScene("cubic-animation", BethesdaViewerScenePurpose.RawNif);
        var clip = new BethesdaViewerAnimationClip(
            "Cubic",
            0f,
            5f,
            false,
            [
                new BethesdaViewerNodeAnimationTrack(
                    BethesdaViewerScene.RootNodeIndex,
                    2f,
                    1f,
                    BethesdaViewerKeyInterpolation.Constant,
                    [],
                    BethesdaViewerKeyInterpolation.Constant,
                    [],
                    BethesdaViewerKeyInterpolation.Constant,
                    [],
                    BsplineTransform: transform)
            ],
            [],
            []);
        scene.AnimationClips.Add(clip);

        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);

        var snapshotClip = Assert.Single(decoded.AnimationClips);
        var snapshotTrack = Assert.Single(snapshotClip.NodeTracks);
        var snapshot = Assert.IsType<NifBsplineTransformData>(snapshotTrack.BsplineTransform);
        Assert.NotSame(transform, snapshot);
        Assert.NotSame(translations, snapshot.TranslationControlPoints);
        Assert.NotSame(rotations, snapshot.RotationControlPoints);
        Assert.NotSame(scales, snapshot.ScaleControlPoints);
        Assert.Equal(transform.StartTime, snapshot.StartTime);
        Assert.Equal(transform.StopTime, snapshot.StopTime);
        Assert.Equal(transform.DefaultTranslation, snapshot.DefaultTranslation);
        Assert.Equal(transform.DefaultRotation, snapshot.DefaultRotation);
        Assert.Equal(transform.DefaultScale, snapshot.DefaultScale);
        var restLocals = decoded.Nodes.Select(static node => node.LocalTransform).ToArray();
        var parents = decoded.Nodes.Select(static node => node.ParentIndex).ToArray();
        var sourceEvaluator = new BethesdaViewerAnimationPoseEvaluator(restLocals, parents, clip);
        var snapshotEvaluator = new BethesdaViewerAnimationPoseEvaluator(restLocals, parents, snapshotClip);
        var sourceWorlds = new Matrix4x4[decoded.Nodes.Count];
        var snapshotWorlds = new Matrix4x4[decoded.Nodes.Count];

        // The retained track clock maps 1 second to the spline midpoint at 3 seconds.
        sourceEvaluator.EvaluateNodeWorlds(1f, sourceWorlds);
        snapshotEvaluator.EvaluateNodeWorlds(1f, snapshotWorlds);

        Assert.Equal(sourceWorlds, snapshotWorlds);
        var expectedPose = snapshotWorlds[BethesdaViewerScene.RootNodeIndex];
        Assert.True(Matrix4x4.Decompose(expectedPose, out var scale, out var rotation, out var translation));
        Assert.Equal(new Vector3(6f, 0f, 0f), translation);
        Assert.InRange(Vector3.Distance(new Vector3(2.5f), scale), 0f, 1e-5f);
        var expectedRotation = Quaternion.Normalize(new Quaternion(0f, 0f, 0.75f, 0.25f));
        Assert.InRange(MathF.Abs(Quaternion.Dot(expectedRotation, rotation)), 0.99999f, 1.00001f);

        Array.Fill(translations, new Vector3(100f));
        Array.Fill(rotations, Quaternion.Identity);
        Array.Fill(scales, 10f);
        sourceEvaluator.EvaluateNodeWorlds(1f, sourceWorlds);
        snapshotEvaluator.EvaluateNodeWorlds(1f, snapshotWorlds);

        Assert.NotEqual(expectedPose, sourceWorlds[BethesdaViewerScene.RootNodeIndex]);
        Assert.Equal(expectedPose, snapshotWorlds[BethesdaViewerScene.RootNodeIndex]);
    }

    [Fact]
    public void DecodeSnapshotsRawSkyBlendWeightsButNeverPromotesNpcSkyTags()
    {
        var colors = new byte[]
        {
            255, 0, 0, 64,
            0, 255, 0, 128,
            0, 0, 255, 255
        };
        var scene = new BethesdaViewerScene(
            "raw-atmosphere",
            BethesdaViewerScenePurpose.RawNif);
        var sky = Triangle(string.Empty, SkyObjectType.Sky, colors);
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "Atmosphere",
            NodeIndex = BethesdaViewerScene.RootNodeIndex,
            Submesh = sky
        });

        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);

        var snapshot = decoded.MeshParts[0].NativeSemantics.AuthoredSkyVertexColors;
        Assert.NotNull(snapshot);
        Assert.Equal(colors, snapshot);
        Assert.NotSame(colors, snapshot);
        colors[0] = 0;
        Assert.Equal(255, snapshot[0]);
    }

    [Fact]
    public void DecodeDropsMalformedOptionalAnimationWithoutDroppingGeometry()
    {
        var scene = new BethesdaViewerScene("malformed-animation", BethesdaViewerScenePurpose.RawNif);
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "Triangle",
            NodeIndex = BethesdaViewerScene.RootNodeIndex,
            Submesh = Triangle(string.Empty)
        });
        scene.AnimationClips.Add(new BethesdaViewerAnimationClip(
            "Broken",
            -float.MaxValue,
            float.MaxValue,
            true,
            [],
            [],
            []));

        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);

        Assert.Single(decoded.MeshParts);
        Assert.Empty(decoded.AnimationClips);
    }

    [Fact]
    public void DecodeOwnsFlipbookArraysAndPreservesPlaybackThroughPoseMaterialization()
    {
        var source = Triangle(@"textures\stored.dds");
        source.Flipbook = new NifFlipbook(
            [@"textures\frame0.dds", @"textures\frame1.dds", @"textures\frame2.dds"],
            new NifFlipControllerPlayback(0x8, 1f, 0.25f, 0f, 3f, NifKeyInterpolation.Constant,
                [new NifFloatKey(0f, 0f), new NifFloatKey(1f, 1f), new NifFloatKey(2f, 2f),
                    new NifFloatKey(3f, 2f)], null, 3));
        var scene = new BethesdaViewerScene("flipbook", BethesdaViewerScenePurpose.RawNif,
            game: BethesdaGame.Oblivion);
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "card",
            NodeIndex = BethesdaViewerScene.RootNodeIndex,
            Submesh = source
        });

        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);
        var part = Assert.Single(decoded.MeshParts).Submesh;
        var snapshot = Assert.IsType<NifFlipbook>(part.Flipbook);
        Assert.NotSame(source.Flipbook, snapshot);
        Assert.NotSame(source.Flipbook.FramePaths, snapshot.FramePaths);
        Assert.NotSame(source.Flipbook.Playback.Keys, snapshot.Playback.Keys);
        Assert.Equal(source.Flipbook.FramePaths, snapshot.FramePaths);
        Assert.Equal(source.Flipbook.Playback.Keys, snapshot.Playback.Keys);
        Assert.Equal(source.DiffuseTexturePath, part.DiffuseTexturePath);
        Assert.Equal(-1, part.FlameAttachmentOrdinal);

        source.Flipbook.FramePaths[0] = "changed.dds";
        source.Flipbook.Playback.Keys[0] = new NifFloatKey(0f, 2f);
        Assert.Equal(@"textures\frame0.dds", snapshot.FramePaths[0]);
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);
        var presented = Assert.IsType<NifFlipbook>(Assert.Single(posed.Mesh.Submeshes).Flipbook);
        Assert.Equal([0, 1, 2, 0], new[] { 0.0, 0.75, 1.75, 2.75 }
            .Select(clock => presented.ResolveFrame(clock, true, -1, 0)));
        Assert.Equal(@"textures\stored.dds", Assert.Single(posed.Mesh.Submeshes).DiffuseTexturePath);
        Assert.Equal(3, Assert.Single(posed.Mesh.Submeshes).Vertices.Length);
    }

    /// <summary>A scene part states its reflection only in its shader block, as the export extractor leaves it.</summary>
    [Theory]
    [InlineData("BSShaderPPLightingProperty", 0x80u, 0.5f, null, true, false, false)]
    [InlineData("BSShaderPPLightingProperty", 0x200080u, 0.5f, null, true, true, false)]
    [InlineData("BSShaderPPLightingProperty", 0u, 0.5f, null, false, false, false)]
    [InlineData("BSShaderPPLightingProperty", 0x20080u, 0.5f, null, false, false, false)]
    [InlineData("BSLightingShaderProperty", 0x80u, null, 0.5f, true, false, true)]
    [InlineData("BSLightingShaderProperty", 0x80u, null, null, false, false, false)]
    public void DecodeBindsTheClassicReflectionOfThePartsMaterial(
        string property, uint flags, float? falloutScale, float? skyrimScale, bool reflects, bool window, bool takesLight)
    {
        const string cube = @"textures\cubemaps\steel_e.dds";
        const string mask = @"textures\armor\steel_m.dds";
        var source = new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Triangles = [0, 1, 2],
            ShaderMetadata = new NifShaderTextureMetadata
            {
                PropertyType = property,
                ShaderFlags = flags,
                EnvMapScale = falloutScale,
                SkyrimEnvironmentMapScale = skyrimScale,
                TextureSlots = [@"textures\armor\steel.dds", null, null, null, cube, mask]
            }
        };
        var scene = new BethesdaViewerScene("reflection", BethesdaViewerScenePurpose.RawNif);
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "plate",
            NodeIndex = BethesdaViewerScene.RootNodeIndex,
            Submesh = source
        });

        var part = Assert.Single(BethesdaViewerSceneDecoder12.Decode(scene).MeshParts).Submesh;

        Assert.Equal(reflects ? cube : null, part.ClassicEnvironmentMapTexturePath);
        Assert.Equal(reflects ? mask : null, part.ClassicEnvironmentMaskTexturePath);
        Assert.Equal(reflects ? 0.5f : 0f, part.ClassicEnvironmentMapScale);
        Assert.Equal(window, part.ClassicEnvironmentMapUsesWindowReflection);
        Assert.Equal(takesLight, part.ClassicEnvironmentMapTakesLight);
        Assert.Null(source.ClassicEnvironmentMapTexturePath);
    }

    /// <summary>A shape that only bends the picture behind it keeps its place in the list and draws nothing.</summary>
    [Theory]
    [InlineData("BSShaderPPLightingProperty", 0x8000u, null, "textures/effects/fxwhite.dds", false)]
    [InlineData("BSShaderPPLightingProperty", 0x10000u, null, "textures/effects/fxwhite.dds", false)]
    [InlineData("BSLightingShaderProperty", 0x8000u, null, "textures/effects/haze.dds", false)]
    [InlineData("BSShaderPPLightingProperty", 0x80u, null, "textures/effects/fxwhite.dds", true)]
    [InlineData("BSLightingShaderProperty", 0x10000u, "materials/props/bottle.bgsm", "textures/props/bottle_d.dds", true)]
    public void DecodeLeavesOutShapesThatOnlyBendThePicture(
        string property, uint flags, string? material, string diffuse, bool draws)
    {
        var scene = new BethesdaViewerScene("haze", BethesdaViewerScenePurpose.RawNif);
        foreach (var metadata in new NifShaderTextureMetadata?[]
                 {
                     new() { PropertyType = property, ShaderFlags = flags, MaterialPath = material },
                     null
                 })
        {
            scene.MeshParts.Add(new BethesdaViewerMeshPart
            {
                Name = "part",
                NodeIndex = BethesdaViewerScene.RootNodeIndex,
                Submesh = new RenderableSubmesh
                {
                    Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
                    Triangles = [0, 1, 2],
                    DiffuseTexturePath = diffuse,
                    ShaderMetadata = metadata
                }
            });
        }

        var parts = BethesdaViewerSceneDecoder12.Decode(scene).MeshParts;

        Assert.Equal([draws ? 3 : 0, 3], parts.Select(part => part.Submesh.Indices.Length));
    }

    // vertexColors flows through the initializer because UseVertexColors / VertexColors are
    // init-only on RenderableSubmesh — a submesh's colour state is fixed at construction.
    private static RenderableSubmesh Triangle(
        string diffuse, SkyObjectType? skyType = null, byte[]? vertexColors = null)
    {
        return new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Triangles = [0, 1, 2],
            DiffuseTexturePath = diffuse,
            SkyType = skyType,
            UseVertexColors = vertexColors is not null,
            VertexColors = vertexColors
        };
    }
}