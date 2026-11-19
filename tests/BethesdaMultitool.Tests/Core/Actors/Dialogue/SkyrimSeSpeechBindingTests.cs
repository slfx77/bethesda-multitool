using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Actors.Dialogue;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Actors.Dialogue;

/// <summary>SE dynamic source coordinates, partition topology and the actual native actor destination remain one domain.</summary>
public sealed class SkyrimSeSpeechBindingTests
{
    [Fact]
    public void AuthoredChildLookupRetainsDynamicShapeAsItsGeometryIdentity()
    {
        var nif = NifK5SkyrimSeFixtures.DynamicScene();
        Assert.Equal((2, 2), ActorSpeechPartSource.FindBakedGeometry(nif, "Body",
            TestContext.Current.CancellationToken));
        Assert.Null(ActorSpeechPartSource.FindBakedGeometry(nif, "body", TestContext.Current.CancellationToken));
    }

    [Fact]
    public void CompleteNativeDestinationKeepsBakedNeutralAndEvaluatesBeforeSkinning()
    {
        var token = TestContext.Current.CancellationToken;
        var nif = NifK5SkyrimSeFixtures.DynamicScene();
        var source = Source(nif);
        var rig = ActorSpeechRig.CreateBakedFace(source, token);
        var part = Assert.Single(rig.Parts);
        Assert.Equal(ActorSpeechPartStatus.Bound, part.Status);
        Assert.Equal(2, part.GeometryBlockIndex);
        var exported = Assert.IsType<GlbScene>(NifExportSceneBuilder.Build(nif, NifParser.Parse(nif)!, "baked.nif"));
        Assert.Single(exported.MeshParts).Submesh.SourceNifPath = "baked.nif";
        var scene = BethesdaViewerSceneGlbAdapter.FromGlbScene(exported, "selected SE actor",
            BethesdaViewerScenePurpose.NpcAppearance, game: BethesdaGame.Skyrim);
        var prepared = ActorSpeechScenePreparation.Create(scene, rig, 23,
            [new("baked.nif", source)], new ActorSpeechSceneCapture(), [], token);
        var binding = Assert.Single(prepared.Bindings).Value;
        var destination = Assert.Single(scene.MeshParts);
        Assert.NotNull(destination.Skin);
        var rest = ActorSpeechScenePreparation.Positions(destination.Submesh.Positions);
        var neutral = binding.GetPose(rig.EvaluateForSource(new float[33], 23, token), token);
        Assert.Equal(rest, neutral);
        Assert.Equal(Vector3.Zero, neutral[0]); // TRI base is deliberately elsewhere.
        var frame = rig.EvaluateForSource(SpeechRigFixture.Sample(("Aah", .5f)), 23, token);
        var posed = binding.GetPose(frame, token);
        Assert.Equal(new Vector3(.25f, -.5f, .75f), posed[0]);
        Assert.Equal(neutral[1..], posed[1..]);
        Assert.Equal(neutral, binding.GetPose(rig.EvaluateForSource(new float[33], 23, token), token));
        Assert.Throws<InvalidOperationException>(() => binding.GetPose(rig.EvaluateForSource(new float[33], 24, token), token));
    }

    [Theory]
    [InlineData("winding")]
    [InlineData("vertex")]
    [InlineData("partition")]
    public void CountsOrOtherSourceBlocksCannotReplaceTheExactExpressionTopology(string scenario)
    {
        var source = Source(NifK5SkyrimSeFixtures.DynamicScene(), scenario);
        var part = Assert.Single(ActorSpeechRig.CreateBakedFace(source, TestContext.Current.CancellationToken).Parts);
        Assert.Equal(ActorSpeechPartStatus.NoGeometryMatch, part.Status);
    }

    [Fact]
    public void CancellationPrecedesDynamicSourceDecoding()
    {
        var token = new CancellationToken(true);
        var error = Assert.Throws<OperationCanceledException>(() =>
            ActorSpeechRig.CreateBakedFace(Source(NifK5SkyrimSeFixtures.DynamicScene()), token));
        Assert.Equal(token, error.CancellationToken);
    }

    private static ActorSpeechPartSource Source(byte[] nif, string? scenario = null) =>
        new(ActorSpeechPartKind.Head, nif, "original::baked.nif", Expression(scenario), "original::expression.tri",
            geometryBlockIndex: scenario == "partition" ? 5 : 2);

    /// <summary>Independent FRTRI003 bytes for the four-vertex/two-partition fixture, in different facet order.</summary>
    private static byte[] Expression(string? scenario)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write("FRTRI003"u8);
        int[] header = [scenario == "vertex" ? 5 : 4, 2, 0, 0, 0, 0, 0, 1, 0, 0];
        foreach (var value in header)
        {
            writer.Write(value);
        }
        writer.Write(new byte[16]);
        for (var vertex = 0; vertex < header[0]; vertex++)
        {
            writer.Write(10f + vertex);
            writer.Write(20f);
            writer.Write(30f);
        }
        int[] triangles = scenario == "winding" ? [1, 2, 3, 0, 2, 1] : [1, 3, 2, 0, 1, 2];
        foreach (var value in triangles)
        {
            writer.Write(value);
        }
        writer.Write(4);
        writer.Write("Aah\0"u8);
        writer.Write(.25f);
        for (var vertex = 0; vertex < header[0]; vertex++)
        {
            writer.Write((short)(vertex == 0 ? 2 : 0));
            writer.Write((short)(vertex == 0 ? -4 : 0));
            writer.Write((short)(vertex == 0 ? 6 : 0));
        }
        return stream.ToArray();
    }
}
