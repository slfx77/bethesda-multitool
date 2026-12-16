using System.Numerics;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Worlds.VanBuren;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.VanBuren;

/// <summary>The placed lights of a Van Buren scene: what one adds to a vertex, and which a cell names.</summary>
public sealed class VanBurenSceneLightsTests
{
    /// <summary>
    ///     A light straight above a vertex, in each falloff of a range of 10. ⚠ The stored number is one less than the
    ///     one that the game compares, so a reader that takes the program's numbers gives each light its neighbor's.
    /// </summary>
    [Theory]
    [InlineData(0, 4999, 1)]
    [InlineData(0, 5001, 0)]
    [InlineData(1, 5, 0.0952381)]
    [InlineData(1, 10, 0.05)]
    [InlineData(1, 10.1, 0)]
    [InlineData(2, 5, 2)]
    [InlineData(2, 200, 0.05)]
    [InlineData(2, 201, 0)]
    [InlineData(3, 5, 4)]
    [InlineData(3, 40, 0.0625)]
    [InlineData(3, 45, 0)]
    public void ALight_WeakensAsItsRecordSays(int falloff, float distance, float expected)
    {
        var light = Point((VanBurenLightFalloff)falloff, new Vector3(0, distance, 0));

        Assert.Equal(expected, light.At(Vector3.Zero, Vector3.UnitY).X, 5);
    }

    /// <summary>
    ///     What a vertex takes goes with the cosine to its normal, the color and the intensity; the normal's length
    ///     counts, as the game leaves it, and a side that looks away takes nothing.
    /// </summary>
    [Fact]
    public void ALight_FollowsTheNormal()
    {
        var light = Point(VanBurenLightFalloff.None, new Vector3(0, 100, 0)) with
        {
            Color = new Vector3(1, 0.5f, 0.25f),
            Intensity = 2
        };
        var slanted = new Vector3(MathF.Sqrt(0.75f), 0.5f, 0);

        AssertNear(new Vector3(1, 0.5f, 0.25f), light.At(Vector3.Zero, slanted));
        AssertNear(new Vector3(0.5f, 0.25f, 0.125f), light.At(Vector3.Zero, slanted / 2));
        Assert.Equal(Vector3.Zero, light.At(Vector3.Zero, -slanted));
        Assert.Equal(Vector3.Zero, light.At(light.Position, Vector3.UnitY));
    }

    /// <summary>
    ///     A spot light is full within its inner angle and gone at its outer one, both measured from its axis; between
    ///     them it goes with the cosine. ⚠ Taken for whole angles, as Direct3D names them, 30 and 60 degrees would
    ///     leave nothing at 45.
    /// </summary>
    [Theory]
    [InlineData(0, 1)]
    [InlineData(29, 1)]
    [InlineData(45, 0.56580)]
    [InlineData(59, 0.04109)]
    [InlineData(61, 0)]
    public void ASpotLight_EndsAtItsOuterAngle(float degrees, float expected)
    {
        var light = Point(VanBurenLightFalloff.None, new Vector3(0, 10, 0)) with
        {
            Spot = true,
            Direction = new Vector3(0, -3, 0),
            InnerAngle = float.DegreesToRadians(30),
            OuterAngle = float.DegreesToRadians(60)
        };
        var point = new Vector3(10 * MathF.Tan(float.DegreesToRadians(degrees)), 0, 0);

        Assert.Equal(expected, light.At(point, Vector3.Normalize(light.Position - point)).Y, 4);
    }

    /// <summary>
    ///     A cell lies half a unit from the next, its row counted from the HIGH Z edge and both to the nearest line.
    ///     ⚠ Near miss: counted from the low edge, the point (1, 3) would ask row 6 and find nothing.
    /// </summary>
    [Fact]
    public void ACell_NamesItsLights()
    {
        var geometry = VanBurenSceneGeometry.Parse(Scene().Build(), "level");
        var grid = geometry.LightGrid!;

        Assert.Equal([1], grid.At(new Vector3(0, 0, 3.9f)));
        Assert.Equal([0, 1], grid.At(new Vector3(0.5f, 9, 3.9f)));
        Assert.Empty(grid.At(new Vector3(1, 0, 3.9f)));
        Assert.Equal([2, 0], grid.At(new Vector3(1, 0, 3)));
        Assert.Equal([2, 0], grid.At(new Vector3(1.2f, 0, 2.8f)));
        Assert.Empty(grid.At(new Vector3(1.3f, 0, 3)));
        // The 33rd cell has an entry of its own; the last half unit of a row counts as the next row's first cell.
        Assert.Equal([1, 2], grid.At(new Vector3(0, 0, 2)));
        Assert.Equal([1, 2], grid.At(new Vector3(3.9f, 0, 2.5f)));
        foreach (var outside in (Vector3[])[new(-0.1f, 0, 3), new(4, 0, 3), new(1, 0, -0.1f), new(1, 0, 4)])
        {
            Assert.Empty(grid.At(outside));
        }

        Assert.Equal([geometry.Lights[2], geometry.Lights[0]], geometry.LightsAt(new Vector3(1, 0, 3)));
    }

    /// <summary>A table cut short is an error, and so is a cell that names a light the scene does not hold.</summary>
    [Fact]
    public void ABrokenGrid_IsRefused()
    {
        Assert.False(VanBurenSceneGeometry.TryParse(Scene(8).Build(), "cut", out _, out var error));
        Assert.Contains("LVL0", error, StringComparison.Ordinal);
        var cells = VanBurenSceneGeometry.Parse(Scene(16).Build(), "no lists");
        Assert.Throws<InvalidDataException>(() => cells.LightsAt(new Vector3(0, 0, 3.9f)));
        var scene = Scene();
        scene.Lights.RemoveAt(2);
        var geometry = VanBurenSceneGeometry.Parse(scene.Build(), "level");

        Assert.Single(geometry.LightsAt(new Vector3(0, 0, 3.9f)));
        Assert.Throws<InvalidDataException>(() => geometry.LightsAt(new Vector3(1, 0, 3)));
    }

    /// <summary>
    ///     Where an object stands turns its normals with it: a yaw of 90 degrees takes +Z to +X, toward the light.
    ///     The sum may pass white, since only its product with the vertex color is held to it.
    /// </summary>
    [Fact]
    public void AVertex_IsLitWhereItStands()
    {
        var light = Point(VanBurenLightFalloff.None, new Vector3(1000, 2, 3)) with { Color = new Vector3(1, 0.5f, 0) };
        var place = VanBurenWorldSceneBuilder.Place(new VanBurenVector3(1, 2, 3),
            new VanBurenVector3(MathF.PI / 2, 0, 0));
        var vertex = new VanBurenVertexLight(new Vector3(0.4f), [light, light], place);

        AssertNear(new Vector3(2.4f, 1.4f, 0.4f), vertex.At(Vector3.Zero, Vector3.UnitZ));
        AssertNear(new Vector3(0.4f), vertex.At(Vector3.Zero, Vector3.UnitX));
        AssertNear(new Vector3(0.4f), (vertex with { Placed = [] }).At(Vector3.Zero, Vector3.UnitZ));
        Assert.Equal(Vector3.One, VanBurenVertexLight.White.At(Vector3.One, Vector3.UnitY));
    }

    private static VanBurenSceneLight Point(VanBurenLightFalloff falloff, Vector3 position)
    {
        return new VanBurenSceneLight(false, falloff, Vector3.One, position, new Vector3(float.NaN), 1, 10, 0, 0);
    }

    /// <summary>Eight by eight cells, four of which name lights of the three.</summary>
    private static VanBurenTestScene Scene(int? tableLength = null)
    {
        var scene = new VanBurenTestScene { LightTableLength = tableLength };
        scene.AddFloor((0, 0, 1, 1), 0, (scene.AddMaterial("BASE_2X"), 0, 0));
        scene.Lights.AddRange(Enumerable.Range(1, 3)
            .Select(static height => Point(VanBurenLightFalloff.None, new Vector3(0, height, 0))));
        scene.LightCells.Add(0, [1]);
        scene.LightCells.Add(1, [0, 1]);
        scene.LightCells.Add(2 * 8 + 2, [2, 0]);
        scene.LightCells.Add(4 * 8, [1, 2]);
        return scene;
    }

    private static void AssertNear(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) < 1e-4, $"{actual} is not {expected}");
    }
}
