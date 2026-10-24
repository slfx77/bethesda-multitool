using System.Numerics;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.FaceGen.Egm;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>Actual full actor assembly plus independent affine, shaped statistical-domain and attachment guards.</summary>
public sealed class ActorSpeechScenePreparationTests
{
    [Fact]
    public void FullCompositionRetainsBodyEquipmentAndCapturesOriginalShapedHeadAndRigidEye()
    {
        using var fixture = new ActorFiles();
        using var meshes = MeshArchiveSet.Open(AssetSourcePlan.FromPaths([fixture.Directory]));
        using var textures = new NifTextureResolver();
        var caches = new NpcCompositionCaches();
        var appearance = new NpcAppearance
        {
            Game = BethesdaGame.FalloutNewVegas, NpcFormId = 0x800,
            SkeletonNifPath = "meshes/skeleton.nif", UpperBodyNifPath = "meshes/body.nif",
            BaseHeadNifPath = "meshes/head.nif", BaseHeadTriPath = "meshes/head.tri",
            LeftEyeNifPath = "meshes/eye.nif", FaceGenSymmetricCoeffs = [0.5f, 0],
            FaceGenAsymmetricCoeffs = [0],
            EquippedItems = [new EquippedItem { BipedFlags = 0x08, MeshPath = "meshes/armor.nif" }]
        };
        var plan = NpcCompositionPlanner.CreatePlan(appearance, meshes, textures, caches,
            new NpcCompositionOptions { BindPose = true });
        Assert.False(plan.Options.HeadOnly);
        Assert.True(plan.Options.IncludeEquipment);
        Assert.True(plan.Options.IncludeWeapon);
        var capture = new ActorSpeechSceneCapture();
        var export = NpcCompositionExportAdapter.BuildNpc(plan, meshes, textures, caches, capture);
        Assert.NotNull(export);
        var scene = BethesdaViewerSceneGlbAdapter.FromGlbScene(export, "selected synthetic actor",
            BethesdaViewerScenePurpose.NpcAppearance, game: BethesdaGame.FalloutNewVegas);
        ActorSpeechShape shape = new(
            [new(0.5f, 0, 0), new(0, 1, 0), new(0, 0, 1.5f), new(2, 0, 0), new(0, 2.5f, 0)],
            "independent five-vertex EGM literal, including statistical suffix");
        var head = new ActorSpeechPartSource(ActorSpeechPartKind.Head, fixture.Head, "synthetic::head.nif",
            SpeechRigFixture.HeadTri(), "synthetic::head.tri", shape: shape);
        var eye = new ActorSpeechPartSource(ActorSpeechPartKind.EyeLeft, fixture.Eye, "synthetic::eye.nif",
            SpeechRigFixture.EyeTri(), "synthetic::eye.tri");
        var rig = ActorSpeechRig.Create([head, eye], FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility,
            TestContext.Current.CancellationToken);
        var prepared = ActorSpeechScenePreparation.Create(scene, rig, 41,
            [new("meshes/head.nif", head), new("meshes/eye.nif", eye)], capture, [],
            TestContext.Current.CancellationToken);
        Assert.Same(scene, prepared.Scene);
        Assert.Equal(4, scene.MeshParts.Count);
        Assert.Equal("meshes/body.nif", scene.MeshParts[0].Submesh.SourceNifPath);
        Assert.Equal("meshes/armor.nif", scene.MeshParts[1].Submesh.SourceNifPath);
        Assert.Equal([2, 3], prepared.Bindings.Keys.Order());
        Assert.Equal(new Vector3(0.5f, 0, 0), rig.Parts[0].RestPose.Span[0]);
        var blink = rig.EvaluateForSource(SpeechRigFixture.Sample(("BlinkLeft", 1)), 41,
            TestContext.Current.CancellationToken);
        // Shaped K=(0,3,.5), shaped TRI v3=(2,.5,1); applying their delta to the NIF rest (2,0,1).
        Assert.Equal(new Vector3(0, 2.5f, 0.5f), prepared.Bindings[2].GetPose(blink,
            TestContext.Current.CancellationToken)[3]);
        var look = rig.EvaluateForSource(SpeechRigFixture.Sample(("LookLeft", 1)), 41,
            TestContext.Current.CancellationToken);
        Assert.Equal(new Vector3(0, 0.25f, 0.25f), prepared.Bindings[3].GetPose(look,
            TestContext.Current.CancellationToken)[0]);
        var neutral = rig.EvaluateForSource(new float[33], 41, TestContext.Current.CancellationToken);
        foreach (var (index, binding) in prepared.Bindings)
        {
            var rest = ActorSpeechScenePreparation.Positions(scene.MeshParts[index].Submesh.Positions);
            Assert.Equal(rest, binding.GetPose(neutral, TestContext.Current.CancellationToken));
            binding.ValidateDestination(rest, scene.MeshParts[index].Submesh.Triangles.Select(value => (int)value).ToArray(),
                TestContext.Current.CancellationToken);
        }
        Assert.Contains(prepared.Issues, issue => issue.Contains("No attached destination", StringComparison.Ordinal));
        Assert.Contains(29, prepared.UnsupportedFacialChannels);
    }

    [Fact]
    public void NoncommutingRigidTransformsProjectDisplacementAndKeepCapturedNeutralExact()
    {
        var nif = SpeechRigFixture.HeadNif();
        var source = SpeechRigFixture.Head(nif: nif);
        var rig = ActorSpeechRig.Create([source], FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility,
            TestContext.Current.CancellationToken);
        var rest = new[] { new Vector3(10, 20, 30), new Vector3(11, 20, 30),
            new Vector3(11, 20, 31), new Vector3(10, 20, 31) };
        int[] triangles = [0, 1, 2, 0, 2, 3];
        Matrix4x4 quarterTurnY = new(0, 0, -1, 0, 0, 1, 0, 0, 1, 0, 0, 0, 0, 0, 0, 1);
        var projection = new ActorSpeechRigidProjection("meshes/head.nif", rig.Parts[0].NifSha256, 3, 4,
            Flat(rest), triangles, Matrix4x4.CreateScale(1, 1, 2), null, null,
            [quarterTurnY, Matrix4x4.CreateScale(3, 1, 1), Matrix4x4.CreateTranslation(4, 5, 6)]);
        var binding = ActorSpeechGeometryBinding.CreateCapturedRigid(rig, 4, source, projection, rest, triangles,
            TestContext.Current.CancellationToken);
        // Aah -0.5z -> initial -1z -> quarter-turn -1x -> scale -3x. Reversing the matrices gives -1x.
        var frame = rig.EvaluateForSource(SpeechRigFixture.Sample(("Aah", 1)), 4,
            TestContext.Current.CancellationToken);
        Assert.Equal(new Vector3(7, 20, 30), binding.GetPose(frame, TestContext.Current.CancellationToken)[0]);
        Assert.Equal(rest, binding.GetPose(rig.EvaluateForSource(new float[33], 4,
            TestContext.Current.CancellationToken), TestContext.Current.CancellationToken));
        rest[0] = new Vector3(900);
        triangles[0] = 3;
        Assert.Equal(new Vector3(7, 20, 30), binding.GetPose(frame, TestContext.Current.CancellationToken)[0]);
    }

    [Theory]
    [InlineData("hash")]
    [InlineData("data")]
    [InlineData("rest")]
    [InlineData("triangles")]
    public void CapturedRigidDestinationCannotAuthorizeAnotherSourceOrLayout(string scenario)
    {
        var source = SpeechRigFixture.Head();
        var rig = ActorSpeechRig.Create([source], FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility,
            TestContext.Current.CancellationToken);
        var rest = SpeechRigFixture.HeadRest.ToArray();
        int[] triangles = [0, 1, 2, 0, 2, 3];
        var projection = new ActorSpeechRigidProjection("head.nif",
            scenario == "hash" ? new string('0', 64) : rig.Parts[0].NifSha256, 3, scenario == "data" ? 2 : 4,
            Flat(rest), triangles, Matrix4x4.Identity, null, null, []);
        if (scenario == "rest")
        {
            rest[0] = new Vector3(5);
        }
        if (scenario == "triangles")
        {
            triangles[0] = 1;
        }
        Assert.Throws<InvalidDataException>(() => ActorSpeechGeometryBinding.CreateCapturedRigid(rig, 1, source,
            projection, rest, triangles, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void SourceReplacementAndCanceledCaptureRefuseWithoutPublishingAnotherBinding()
    {
        var source = SpeechRigFixture.Head();
        var rig = ActorSpeechRig.Create([source], FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility,
            TestContext.Current.CancellationToken);
        var binding = ActorSpeechGeometryBinding.Create(rig, 5, source.Kind, source.NifArray, source.NifLocator, 3,
            SpeechRigFixture.HeadRest, [0, 1, 2, 0, 2, 3], [0, 1, 2, 3], TestContext.Current.CancellationToken);
        var otherRig = ActorSpeechRig.Create([source], FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility,
            TestContext.Current.CancellationToken);
        Assert.Throws<InvalidOperationException>(() => binding.GetPose(otherRig.EvaluateForSource(new float[33], 5,
            TestContext.Current.CancellationToken), TestContext.Current.CancellationToken));
        Assert.Throws<InvalidOperationException>(() => binding.GetPose(rig.EvaluateForSource(new float[33], 6,
            TestContext.Current.CancellationToken), TestContext.Current.CancellationToken));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        var scene = new BethesdaViewerScene("not published", BethesdaViewerScenePurpose.NpcAppearance);
        var error = Assert.Throws<OperationCanceledException>(() => ActorSpeechScenePreparation.Create(scene, rig, 5,
            [new("head.nif", source)], new ActorSpeechSceneCapture(), [], canceled.Token));
        Assert.Equal(canceled.Token, error.CancellationToken);
        Assert.Empty(scene.SourceNotes);
    }

    private static float[] Flat(Vector3[] positions) => positions.SelectMany(position =>
        new[] { position.X, position.Y, position.Z }).ToArray();

    private sealed class ActorFiles : IDisposable
    {
        internal string Directory { get; } = Path.Combine(Path.GetTempPath(), "bmt-speech-actor-" + Guid.NewGuid().ToString("N"));
        internal byte[] Head { get; } = SkinnedQuad();
        internal byte[] Eye { get; } = RigidEye();

        internal ActorFiles()
        {
            System.IO.Directory.CreateDirectory(Path.Combine(Directory, "meshes"));
            Write("head.nif", Head);
            Write("body.nif", Head);
            Write("armor.nif", Head);
            Write("head.tri", SpeechRigFixture.HeadTri());
            Write("head.egm", EgmFixture.Create());
            Write("eye.nif", Eye);
            Write("eye.tri", SpeechRigFixture.EyeTri());
            var skeleton = new NifTestFileBuilder(false, 34);
            var root = skeleton.AddString("Root");
            var bone = skeleton.AddString("Bip01 Head");
            skeleton.AddBlock("NiNode", writer => NifTestBlockLayouts.Node(writer, 34, root, [1]));
            skeleton.AddBlock("NiNode", writer => NifTestBlockLayouts.Node(writer, 34, bone, []));
            Write("skeleton.nif", skeleton.Build());
        }

        private void Write(string name, byte[] bytes) => File.WriteAllBytes(Path.Combine(Directory, "meshes", name), bytes);
        public void Dispose() => System.IO.Directory.Delete(Directory, recursive: true);

        private static byte[] SkinnedQuad()
        {
            var builder = new NifTestFileBuilder(false, 34);
            var root = builder.AddString("Root");
            var bone = builder.AddString("Bip01 Head");
            var shape = builder.AddString("Face");
            builder.AddBlock("NiNode", writer => NifTestBlockLayouts.Node(writer, 34, root, [1, 2]));
            builder.AddBlock("NiNode", writer => NifTestBlockLayouts.Node(writer, 34, bone, []));
            builder.AddBlock("NiTriShape", writer => NifTestBlockLayouts.GeometryShape(writer, 34, shape, 3, 4,
                properties: [6]));
            builder.AddBlock("NiTriShapeData", writer =>
            {
                NifTestBlockLayouts.GeometryData(writer, new NifTestGeometryStreams
                {
                    Vertices = [0, 0, 0, 1, 0, 0, 1, 0, 1, 0, 0, 1],
                    Normals = [0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0]
                });
                NifTestBlockLayouts.TriShapeDataTail(writer, [0, 1, 2, 0, 2, 3]);
            });
            builder.AddBlock("NiSkinInstance", writer => NifTestBlockLayouts.SkinInstance(writer, 5, -1, 0, [1]));
            builder.AddBlock("NiSkinData", writer => NifTestBlockLayouts.SkinData(writer,
                NifTestBlockLayouts.Identity, (0, 0, 0), 1, true,
                [new NifTestSkinBone { Weights = [(0, 1), (1, 1), (2, 1), (3, 1)] }]));
            AddShader(builder, 7);
            return builder.Build();
        }

        private static byte[] RigidEye()
        {
            var builder = new NifTestFileBuilder(false, 34);
            var root = builder.AddString("Root");
            var eye = builder.AddString("Eye");
            builder.AddBlock("NiNode", writer => NifTestBlockLayouts.Node(writer, 34, root, [1]));
            builder.AddBlock("NiTriShape", writer => NifTestBlockLayouts.GeometryShape(writer, 34, eye, 2,
                properties: [3]));
            builder.AddBlock("NiTriShapeData", writer =>
            {
                NifTestBlockLayouts.GeometryData(writer, new NifTestGeometryStreams
                {
                    Vertices = [0.25f, 0.25f, 0.25f, 0.75f, 0.25f, 0.25f, 0.5f, 0.25f, 0.75f],
                    Normals = [0, 1, 0, 0, 1, 0, 0, 1, 0]
                });
                NifTestBlockLayouts.TriShapeDataTail(writer, [0, 1, 2]);
            });
            AddShader(builder, 4);
            return builder.Build();
        }

        private static void AddShader(NifTestFileBuilder builder, int textureSet)
        {
            // BS34 shapes without a texture-source property are correctly excluded as nonvisual helpers.
            builder.AddBlock("BSShaderPPLightingProperty", writer => NifTestBlockLayouts.PerPixelLightingProperty(
                writer, 34, 0x80000000u, 1u, 1f, 3, textureSet));
            builder.AddBlock("BSShaderTextureSet", writer => NifTestBlockLayouts.TextureSet(writer, "textures/synthetic.dds"));
        }
    }
}
