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

    /// <summary>
    ///     Every wall side of a 35 x 35 map, sliced, keeps its plane EXACTLY (equal bits, no tolerance): a north or
    ///     south side's slices all at its Z, an east or west side's at its X. The blended cut (1 - s) x a + s x b put
    ///     the north wall of row 28 (Z 4,032) at 4,031.9998 for s = 2/6, and the game lens drew its side art there as
    ///     black lines (Stormhold's end walls).
    /// </summary>
    [Fact]
    public void WallSlices_StayInTheirPlaneExactly()
    {
        var moved = new List<string>();
        foreach (var wall in EveryWallSide())
        {
            var acrossZ = wall.Side is TravelsEdge.East or TravelsEdge.West;
            var plane = acrossZ ? wall.A.X : wall.A.Z;
            foreach (var slice in TravelsSceneSlices.Slice([wall]))
            {
                foreach (var corner in new[] { slice.A, slice.B, slice.C, slice.D })
                {
                    var value = acrossZ ? corner.X : corner.Z;
                    if (BitConverter.SingleToInt32Bits(value) != BitConverter.SingleToInt32Bits(plane))
                    {
                        moved.Add(FormattableString.Invariant($"{wall.X},{wall.Y} {wall.Side}: {value:R} not {plane:R}"));
                    }
                }
            }
        }

        Assert.Empty(moved);
    }

    /// <summary>
    ///     A wall's six slices meet end to end with no gap: the first starts at the side's A and D, the last ends at
    ///     its B and C, and each slice's B and C are the next one's A and D, exactly, on every side of a 35 x 35 map.
    ///     A corner-order check (it fails on slice corners B and D swapped), not the plane test: the blended cut passed
    ///     it too, since neighbors share one cut fraction and both forms are exact at 0 and 1.
    /// </summary>
    [Fact]
    public void WallSlices_MeetEndToEndExactly()
    {
        foreach (var wall in EveryWallSide())
        {
            var slices = TravelsSceneSlices.Slice([wall]);
            Assert.Equal(6, slices.Count);
            Assert.Equal((wall.A, wall.D), (slices[0].A, slices[0].D));
            Assert.Equal((wall.B, wall.C), (slices[^1].B, slices[^1].C));
            for (var i = 1; i < slices.Count; i++)
            {
                Assert.Equal((slices[i - 1].B, slices[i - 1].C), (slices[i].A, slices[i].D));
            }
        }
    }

    private static IEnumerable<TravelsSceneQuad> EveryWallSide()
    {
        for (var y = 0; y < 35; y++)
        {
            for (var x = 0; x < 35; x++)
            {
                foreach (var side in new[] { TravelsEdge.North, TravelsEdge.East, TravelsEdge.South, TravelsEdge.West })
                {
                    yield return TravelsSceneGeometry.Side(TravelsSceneFaceKind.Wall, x, y, side, 0f, 140f, 1f);
                }
            }
        }
    }
}
