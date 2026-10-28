using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;

/// <summary>The owner's black substitute for undefined roofs is shared by inspection, preview and conversion.</summary>
public sealed class ArenaSceneRoofTests
{
    /// <summary>Only roof faces use untextured, unlit, opaque black; wall textures and the declared limitation survive.</summary>
    [Theory]
    [InlineData(ModelReadPurpose.Inspection)]
    [InlineData(ModelReadPurpose.Preview)]
    [InlineData(ModelReadPurpose.Conversion)]
    public void UndefinedRoofs_AreBlackWithoutResolvingAnImage(ModelReadPurpose purpose)
    {
        var map = new ArenaSceneTestData.Map(3, 1);
        var level = map.AddLevel(info: null).SetMap1Voxel(0, 0, 0x0202).SetMap1Voxel(2, 0, 0x0202);
        level.Map2 = [0, 0, 0x0003];
        var companions = ArenaSceneTestData.Companions();
        companions[ArenaLevelLibrary.DefaultCityInf] = ArenaSceneTestData.Inf();
        var document = ArenaSceneTestData.Read(map.Build(), companions: companions, purpose: purpose).Document;

        var roof = Assert.Single(document.Materials,
            static material => material.Name == ArenaSceneTextures.UndefinedRoofMaterialName);
        Assert.Equal(new Vector4(0f, 0f, 0f, 1f), roof.BaseColor);
        Assert.Equal(SceneAlphaMode.Opaque, roof.AlphaMode);
        Assert.True(roof.Unlit);
        Assert.Null(roof.Texture);
        var roofPrimitives = document.Meshes.SelectMany(static mesh => mesh.Primitives)
            .Where(p => document.Materials[p.MaterialIndex!.Value] == roof).ToArray();
        Assert.Equal(4, roofPrimitives.Sum(static p => p.Indices.Count / 3));
        Assert.All(roofPrimitives.SelectMany(static p => p.Vertices),
            static v => Assert.Equal(Vector3.UnitY, v.Normal));
        Assert.Equal([100f, 198f], roofPrimitives.SelectMany(static p => p.Vertices)
            .Select(static v => v.Position.Y).Distinct().Order().ToArray());
        Assert.NotNull(Assert.Single(document.Materials, static m => m.Name == "WALL.IMG").Texture);
        Assert.NotNull(Assert.Single(document.Materials, static m => m.Name == "UP.IMG").Texture);
        Assert.DoesNotContain(document.Diagnostics, static d => d.Code == ArenaSceneDiagnostics.TextureUnresolved);
        var limitation = Assert.Single(document.Diagnostics, static d => d.Code == ArenaSceneDiagnostics.GeometryAssumed);
        Assert.Contains("undefined wall and MAP2 roof textures", limitation.Message.Resolve(
            SharedStrings.Create(CultureInfo.InvariantCulture)), StringComparison.Ordinal);
    }
}
