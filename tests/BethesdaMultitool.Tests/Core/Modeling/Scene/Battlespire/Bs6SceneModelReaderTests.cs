using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;

/// <summary>Scene geometry, placement, source retention and pixel-free inspection with independent fixture values.</summary>
public sealed class Bs6SceneModelReaderTests
{
    /// <summary>Repeated placements share one mesh while retaining different transforms and native identities.</summary>
    [Fact]
    public void RepeatedMesh_IsShared_AndQuarterTurnUsesWorldTranslationAndYFlip()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("same");
        builder.AddObject(12, 0, (3, 5, 7), (512, 0, 0));
        builder.AddObject(12, 0, (-2, 0, 11), (0, 0, 0));
        var document = Bs6SceneTestSupport.Read(builder.Build(), new Dictionary<string, byte[]>
        {
            ["same.3D"] = Bs6SceneTestSupport.Mesh(), ["WALL.BSI"] = Bs6SceneTestSupport.Sprite()
        });

        Assert.Single(document.Meshes);
        var roots = document.Nodes.Where(static node => node.Name.StartsWith("object:", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, roots.Length);
        Bs6SceneTestSupport.MatrixMatches(roots[0].LocalTransform,
            [1, 0, 0, 768, 0, 0, 1, -1280, 0, -1, 0, 1792, 0, 0, 0, 1]);
        Assert.Equal(new Vector3(-512, 0, 2816), roots[1].LocalTransform.Translation);
        Assert.Equal(0, document.Nodes[Assert.Single(roots[0].Children)].MeshIndex);
        Assert.Equal(0, document.Nodes[Assert.Single(roots[1].Children)].MeshIndex);
        Assert.Equal(1.0 / 16384, document.Units!.MetersPerUnit);
    }

    /// <summary>Two noncommuting quarter turns reject X/Y reversal, negated angles and a 360-unit turn.</summary>
    [Fact]
    public void MixedAxes_HaveIndependentlyWorkedOutOrder()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("same");
        builder.AddObject(1, 0, (0, 0, 0), (512, 512, 0));
        var document = Bs6SceneTestSupport.Read(builder.Build(), new Dictionary<string, byte[]>
        {
            ["same.3D"] = Bs6SceneTestSupport.Mesh()
        });
        var root = Assert.Single(document.Nodes, static node => node.Name == "object:0");
        Bs6SceneTestSupport.MatrixMatches(root.LocalTransform,
            [0, 0, 1, 0, -1, 0, 0, 0, 0, -1, 0, 0, 0, 0, 0, 1]);
    }

    /// <summary>Flat images stay header-only during info; conversion exercises the codec and retains the same billboard.</summary>
    [Fact]
    public void Flats_AreSharedBillboards_AndInspectionDoesNotDecodePixels()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddFlat(7, "torch", (2, -3, 4)).AddFlat(8, "torch", (8, -3, 4));
        var spy = new XnGineTextureTestSupport.SpyCodec();
        var companions = new Dictionary<string, byte[]> { ["TORCH.BSI"] = Bs6SceneTestSupport.Sprite() };
        var document = Bs6SceneTestSupport.Read(builder.Build(), companions, codec: spy);
        Assert.Equal(0, spy.Calls);
        Assert.Single(document.Meshes);
        Assert.Single(document.Images);
        Assert.Equal(2, document.Nodes.Count(static node => node.Billboard is not null));
        Assert.All(document.Nodes.Where(static node => node.Billboard is not null), static node =>
        {
            Assert.Equal(SceneBillboardAim.CameraPosition, node.Billboard!.Aim);
            Assert.Equal(Vector3.UnitY, node.Billboard.LockedAxis);
        });
        var primitive = Assert.Single(document.Meshes[0].Primitives);
        Assert.Equal(new Vector3(-256, 512, 0), primitive.Vertices[0].Position);
        Assert.Equal(new Vector3(256, 0, 0), primitive.Vertices[2].Position);
        Assert.Equal(new Vector3(512, 768, 1024),
            Assert.Single(document.Nodes, static node => node.Name == "flat:0").LocalTransform.Translation);
        Assert.NotNull(document.Images[0].Source!.Original);
        Assert.Null(document.Images[0].Source!.StandardPayload);

        var converted = Bs6SceneTestSupport.Read(builder.Build(), companions, ModelReadPurpose.Conversion, spy);
        Assert.Equal(1, spy.BsiDecodes);
        Assert.Equal(1, spy.Encodes);
        Assert.NotNull(converted.Images[0].Source!.StandardPayload);
    }

    /// <summary>An out-of-range placement and native-only light survive with exact source values beside good geometry.</summary>
    [Fact]
    public void UnplacedObjectsAndLights_RemainNative_WithoutInventedGeometry()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("same");
        builder.AddObject(3, 0, (1, 2, 3), (0, 0, 0)).AddObject(4, 99, (4, 5, 6), (7, 8, 9));
        builder.AddLight(5, (10, 11, 12), 42, 100);
        var document = Bs6SceneTestSupport.Read(builder.Build(), new Dictionary<string, byte[]>
        {
            ["same.3D"] = Bs6SceneTestSupport.Mesh()
        });
        Assert.Single(document.Nodes.Where(static node => node.Name.StartsWith("object:", StringComparison.Ordinal)));
        using var objects = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == Bs6SceneNativeState.PlacementsKind).PayloadJson);
        var missing = objects.RootElement.GetProperty("placements")[1];
        Assert.Equal(99, missing.GetProperty("idfi").GetInt32());
        Assert.Equal(JsonValueKind.Null, missing.GetProperty("identity").ValueKind);
        using var lights = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == Bs6SceneNativeState.LightsKind).PayloadJson);
        var light = lights.RootElement.GetProperty("lights")[0];
        Assert.Equal(42, light.GetProperty("brightness").GetInt32());
        Assert.Equal(100, light.GetProperty("radius").GetInt32());
        Assert.Contains(document.Diagnostics, static diagnostic => diagnostic.Code == Bs6SceneDiagnostics.PlacementOutOfRange);
    }
}
