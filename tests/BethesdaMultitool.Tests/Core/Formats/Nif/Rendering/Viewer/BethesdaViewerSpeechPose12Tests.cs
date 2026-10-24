using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.FaceGen.Tri;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Media.Audio.Lip;
using BethesdaMultitool.Tests.Core.Actors.Dialogue;
using BethesdaMultitool.Tests.Core.Media.Audio.Lip;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

public sealed class BethesdaViewerSpeechPose12Tests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SpeechRebuildsBumpVectorsBeforeDynamicDqsOrLinearSkinning(bool nonuniformScale)
    {
        var fixture = Create();
        var decoded = BethesdaViewerSceneDecoder12.Decode(fixture.Scene);
        var source = decoded.MeshParts[0].Submesh;
        Assert.True(source.HasBump);
        Assert.NotEqual(Vector4.One, source.Vertices[0].VertexColor);
        var local = (GpuMeshUploader.GpuVertex[])source.Vertices.Clone();
        var speech = new BethesdaViewerSpeechPartPose12(source.Vertices, source.Indices, fixture.Binding);
        var frame = fixture.Rig.EvaluateForSource(SpeechRigFixture.Sample(("Aah", 1)), 7,
            TestContext.Current.CancellationToken);
        speech.Apply(frame, local);
        // Raising only corner0 to y=1 gives area-weighted normal(1,2,1)/sqrt6 at corner0.
        Close(Vector3.Normalize(new Vector3(1, 2, 1)), local[0].Normal);
        Close(new Vector3(0, 1, 0), local[0].Position);
        Assert.InRange(MathF.Abs(Vector3.Dot(local[0].Normal, local[0].Tangent)), 0, 0.00001f);
        Assert.InRange(local[0].Tangent.Length(), 0.99999f, 1.00001f);
        Assert.InRange(local[0].Bitangent.Length(), 0.99999f, 1.00001f);
        Assert.True(local[0].Bitangent.Z > 0);
        Assert.Equal(source.Vertices[0].TexCoord, local[0].TexCoord);
        Assert.Equal(source.Vertices[0].VertexColor, local[0].VertexColor);

        var skin = new BethesdaViewerSkinPose12(decoded.MeshParts[0].Skin!, source.Vertices, decoded.Nodes.Count);
        var scale = nonuniformScale ? Matrix4x4.CreateScale(2, 1, 1) : Matrix4x4.Identity;
        Matrix4x4[] worlds = [Matrix4x4.Identity, scale * Matrix4x4.CreateTranslation(10, 0, 0)];
        skin.Pose(worlds, local);
        Close(new Vector3(10, 1, 0), local[0].Position);
        Close(new Vector3(nonuniformScale ? 12 : 11, 0, 0), local[1].Position);

        // Same paused facial frame, but a different body-node pose: cached local speech must skin afresh.
        speech.Apply(frame, local);
        worlds[1] = scale * Matrix4x4.CreateTranslation(20, 0, 0);
        skin.Pose(worlds, local);
        Close(new Vector3(20, 1, 0), local[0].Position);
        Assert.True(float.IsFinite(local[0].Normal.X + local[0].Tangent.Y + local[0].Bitangent.Z));
        Close(Vector3.Zero, source.Vertices[0].Position);
    }

    [Fact]
    public void NeutralResetRestoresAuthoredBumpVectorsWithoutAccumulatedPose()
    {
        var fixture = Create();
        var decoded = BethesdaViewerSceneDecoder12.Decode(fixture.Scene);
        var source = decoded.MeshParts[0].Submesh;
        var speech = new BethesdaViewerSpeechPartPose12(source.Vertices, source.Indices, fixture.Binding);
        var vertices = (GpuMeshUploader.GpuVertex[])source.Vertices.Clone();
        speech.Apply(fixture.Rig.EvaluateForSource(SpeechRigFixture.Sample(("Aah", 1)), 7,
            TestContext.Current.CancellationToken), vertices);
        Assert.NotEqual(source.Vertices[0].Position, vertices[0].Position);
        speech.Apply(fixture.Rig.EvaluateForSource(new float[33], 7, TestContext.Current.CancellationToken), vertices);
        for (var vertex = 0; vertex < vertices.Length; vertex++)
        {
            Assert.Equal(source.Vertices[vertex].Position, vertices[vertex].Position);
            Assert.Equal(source.Vertices[vertex].Normal, vertices[vertex].Normal);
            Assert.Equal(source.Vertices[vertex].Tangent, vertices[vertex].Tangent);
            Assert.Equal(source.Vertices[vertex].Bitangent, vertices[vertex].Bitangent);
        }
    }

    [Fact]
    public void ExistingAudioClockPausesSeeksAndPermanentlyDetachesRetiredSource()
    {
        var fixture = Create();
        var playback = Playback(fixture.Rig);
        TimeSpan? position = TimeSpan.FromMilliseconds(50);
        var speech = new BethesdaViewerSpeechPose12(BethesdaViewerSceneDecoder12.Decode(fixture.Scene), playback,
            new Dictionary<int, ActorSpeechGeometryBinding> { [0] = fixture.Binding }, () => position);
        Assert.True(speech.TrySample(out var first));
        Assert.NotNull(first);
        Assert.Equal(1f, first.GetPose(ActorSpeechPartKind.Head).Span[0].Y);
        Assert.True(speech.TrySample(out var paused));
        Assert.Same(first, paused); // A paused frame does not allocate/evaluate a fresh full actor pose.
        position = TimeSpan.FromSeconds(2);
        Assert.True(speech.TrySample(out var tail));
        Assert.Equal(0f, tail!.GetPose(ActorSpeechPartKind.Head).Span[0].Y);
        position = TimeSpan.FromMilliseconds(50);
        Assert.True(speech.TrySample(out var seek));
        Assert.Equal(first.Weights.ToArray(), seek!.Weights.ToArray());
        position = null;
        Assert.False(speech.TrySample(out _));
        Assert.False(speech.IsAttached);
        Assert.Equal(0, playback.CompletedSteps);
        position = TimeSpan.FromMilliseconds(50);
        Assert.False(speech.TrySample(out _));
    }

    [Fact]
    public void NativeAttachmentRechecksActualDestinationAndPreparedRig()
    {
        var fixture = Create();
        var decoded = BethesdaViewerSceneDecoder12.Decode(fixture.Scene);
        var bindings = new Dictionary<int, ActorSpeechGeometryBinding> { [0] = fixture.Binding };
        var playback = Playback(fixture.Rig);
        decoded.MeshParts[0].Submesh.Vertices[0].Position = new Vector3(99);
        Assert.Throws<InvalidDataException>(() => new BethesdaViewerSpeechPose12(decoded, playback, bindings,
            () => TimeSpan.Zero));
        var untouched = BethesdaViewerSceneDecoder12.Decode(fixture.Scene);
        Assert.Throws<InvalidOperationException>(() => new BethesdaViewerSpeechPose12(untouched, Playback(Create().Rig),
            bindings, () => TimeSpan.Zero));
    }

    [Fact]
    public void SpeechAndBodyAreStitchedOnlyAfterTheyReachTheSameSceneSpace()
    {
        var fixture = Create();
        var bodyNode = fixture.Scene.AddNode("Neck", 0, Matrix4x4.Identity,
            Matrix4x4.CreateTranslation(20, 0, 0), BethesdaViewerNodeRole.Attachment);
        fixture.Scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "Neck", NodeIndex = bodyNode,
            Submesh = new RenderableSubmesh { Positions = [0, 0, 0, 1, 0, 0, 0, 0, 1], Triangles = [0, 1, 2] }
        });
        fixture.Scene.BoundaryStitchGroups.Add(new BethesdaViewerBoundaryStitchGroup
        {
            Vertices = [new(0, 0), new(1, 0)]
        });
        var decoded = BethesdaViewerSceneDecoder12.Decode(fixture.Scene);
        var head = decoded.MeshParts[0].Submesh;
        var headVertices = (GpuMeshUploader.GpuVertex[])head.Vertices.Clone();
        var bodyVertices = (GpuMeshUploader.GpuVertex[])decoded.MeshParts[1].Submesh.Vertices.Clone();
        new BethesdaViewerSpeechPartPose12(head.Vertices, head.Indices, fixture.Binding).Apply(
            fixture.Rig.EvaluateForSource(SpeechRigFixture.Sample(("Aah", 1)), 7, TestContext.Current.CancellationToken),
            headVertices);
        new BethesdaViewerSkinPose12(decoded.MeshParts[0].Skin!, head.Vertices, decoded.Nodes.Count).Pose(
            [Matrix4x4.Identity, Matrix4x4.CreateTranslation(10, 0, 0), Matrix4x4.CreateTranslation(20, 0, 0)], headVertices);
        BethesdaViewerScenePoseMaterializer12.TransformRigid(bodyVertices, Matrix4x4.CreateTranslation(20, 0, 0));
        BethesdaViewerScenePoseMaterializer12.ApplyBoundaryStitchGroups(decoded, [headVertices, bodyVertices],
            [true, true], warnings: null);
        // Scene-space seam average is ((10,1,0)+(20,0,0))/2. Averaging locals first would leave a split seam.
        Close(new Vector3(15, 0.5f, 0), headVertices[0].Position);
        Close(headVertices[0].Position, bodyVertices[0].Position);
    }

    private static ActorSpeechPlayback Playback(ActorSpeechRig rig)
    {
        var delay = SpeechDelayResolver.Resolve([new GameSettingSource("original", [new GameSettingRecord
        {
            EditorId = "fSpeechDelay", FloatValue = 0, ValueType = GameSettingType.Float
        }])], TestContext.Current.CancellationToken);
        return new ActorSpeechPlayback(7, LipSpeechFixture.FirstChannel(0, 1, 1), delay, rig, 30,
            TestContext.Current.CancellationToken);
    }

    private static (BethesdaViewerScene Scene, ActorSpeechRig Rig, ActorSpeechGeometryBinding Binding) Create()
    {
        var nif = SpeechRigFixture.HeadNif();
        var rig = ActorSpeechRig.Create([SpeechRigFixture.Head(nif: nif, tri: RaisedCornerTri())],
            FaceGenMorphNamePolicy.Fallout3NewVegasEeCompatibility, TestContext.Current.CancellationToken);
        var scene = new BethesdaViewerScene("original actor", BethesdaViewerScenePurpose.NpcAppearance);
        var joint = scene.AddNode("Body", 0, Matrix4x4.Identity, Matrix4x4.Identity, BethesdaViewerNodeRole.Skeleton);
        scene.MeshParts.Add(new BethesdaViewerMeshPart
        {
            Name = "Head", Submesh = new RenderableSubmesh
            {
                Positions = [0, 0, 0, 1, 0, 0, 1, 0, 1, 0, 0, 1], Triangles = [0, 1, 2, 0, 2, 3],
                Normals = [0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0], UVs = [0, 0, 1, 0, 1, 1, 0, 1],
                Tangents = [1, 0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0],
                Bitangents = [0, 0, 1, 0, 0, 1, 0, 0, 1, 0, 0, 1], NormalMapTexturePath = "normal.dds",
                UseVertexColors = true, IsFaceGen = true, TintColor = (0.5f, 0.75f, 0.25f),
                VertexColors = [30, 70, 90, 200, 40, 80, 100, 210, 50, 90, 110, 220, 60, 100, 120, 230]
            },
            Skin = new BethesdaViewerSkinBinding
            {
                JointNodeIndices = [joint], InverseBindMatrices = [Matrix4x4.Identity],
                PerVertexInfluences = [[(0, 1f)], [(0, 1f)], [(0, 1f)], [(0, 1f)]]
            }
        });
        var binding = ActorSpeechGeometryBinding.Create(rig, 7, ActorSpeechPartKind.Head, nif, "synthetic::head.nif", 3,
            SpeechRigFixture.HeadRest, [0, 1, 2, 0, 2, 3], [0, 1, 2, 3], TestContext.Current.CancellationToken);
        return (scene, rig, binding);
    }

    /// <summary>Literal FRTRI003: one Aah differential raises only vertex0 by one unit, making the quad nonplanar.</summary>
    private static byte[] RaisedCornerTri()
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write("FRTRI003"u8);
        int[] counts = [4, 2, 0, 0, 0, 0, 0, 1, 0, 0];
        foreach (var count in counts)
        {
            writer.Write(count);
        }
        writer.Write(new byte[16]);
        foreach (var vertex in SpeechRigFixture.HeadRest)
        {
            writer.Write(vertex.X); writer.Write(vertex.Y); writer.Write(vertex.Z);
        }
        int[] triangles = [0, 1, 2, 0, 2, 3];
        foreach (var index in triangles)
        {
            writer.Write(index);
        }
        writer.Write(4); writer.Write("Aah\0"u8); writer.Write(0.25f);
        for (var vertex = 0; vertex < 4; vertex++)
        {
            writer.Write((short)0); writer.Write((short)(vertex == 0 ? 4 : 0)); writer.Write((short)0);
        }
        return stream.ToArray();
    }

    private static void Close(Vector3 expected, Vector3 actual) => Assert.InRange(Vector3.Distance(expected, actual), 0, 0.00001f);
}
