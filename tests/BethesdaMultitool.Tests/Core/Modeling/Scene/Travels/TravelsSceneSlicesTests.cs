using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Travels;

/// <summary>The sixth-of-a-cell slices of the game lens (<see cref="TravelsSceneSlices" />).</summary>
public sealed class TravelsSceneSlicesTests
{
    /// <summary>
    ///     A wall one cell long and 140 high (A to B along the floor, A to D up) becomes six slices 24 long, cut only
    ///     along its length; the texture coordinate runs on with them (u 0 to 3 in steps of 0.5), corners in A B C D
    ///     order. Rules out a cut along the height, slices out of order, and u kept whole on every slice.
    /// </summary>
    [Fact]
    public void Wall_IsCutAlongItsLengthOnly()
    {
        var wall = new TravelsSceneQuad(TravelsSceneFaceKind.Wall, 3, 7, TravelsEdge.North,
            new Vector3(0, 0, 0), new Vector3(144, 0, 0), new Vector3(144, 140, 0), new Vector3(0, 140, 0),
            Vector3.UnitZ, new Vector2(0, 1), new Vector2(3, 1), new Vector2(3, 0), new Vector2(0, 0));

        var slices = TravelsSceneSlices.Slice([wall]);

        Assert.Equal(6, slices.Count);
        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(new Vector3(24 * i, 0, 0), slices[i].A);
            Assert.Equal(new Vector3(24 * (i + 1), 140, 0), slices[i].C);
            Assert.Equal(new Vector2(0.5f * i, 1), slices[i].UvA);
            Assert.Equal(new Vector2(0.5f * (i + 1), 0), slices[i].UvC);
            Assert.Equal((3, 7, TravelsEdge.North), (slices[i].X, slices[i].Y, slices[i].Side));
        }
    }

    /// <summary>
    ///     A floor cell (144 by 144) becomes 36 slices whose union is the cell: the first starts at A, the last
    ///     ends at C, and the slices' areas add to the cell's. Rules out a floor cut one way only.
    /// </summary>
    [Fact]
    public void Floor_IsCutBothWays()
    {
        var floor = new TravelsSceneQuad(TravelsSceneFaceKind.Floor, 0, 0, null,
            new Vector3(0, 0, 144), new Vector3(144, 0, 144), new Vector3(144, 0, 0), new Vector3(0, 0, 0),
            Vector3.UnitY, new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0));

        var slices = TravelsSceneSlices.Slice([floor]);

        Assert.Equal(36, slices.Count);
        Assert.Equal(floor.A, slices[0].A);
        Assert.Equal(floor.C, slices[^1].C);
        var area = slices.Sum(static slice => Vector3.Distance(slice.A, slice.B) * Vector3.Distance(slice.A, slice.D));
        Assert.Equal(144f * 144f, area, 1);
    }
}
