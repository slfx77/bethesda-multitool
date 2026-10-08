using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels.OblivionMobile;
using BethesdaMultitool.Core.Worlds.OblivionMobile;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionMobile;

/// <summary>
///     The Oblivion mobile map frame (<see cref="OblivionMobileWorldFrame" />): the engine's isometric screen in pixels, with
///     cells as the readout's world, every value hand-computed from <c>((u - v) * 16, (u + v) * 8)</c>.
/// </summary>
public sealed class OblivionMobileWorldFrameTests
{
    /// <summary>
    ///     A cell's diamond: cell (2, 1)'s top vertex is grid corner (2, 1) at (16, 24), its right (3, 1) at (32, 32), its
    ///     bottom (3, 2) at (16, 40), its left (2, 2) at (0, 32); its center (16, 32); its box (0, 24, 32, 16), the
    ///     engine's cell origin. The control: the transposed reading (cell (1, 2)) has its center at (-16, 32).
    /// </summary>
    [Fact]
    public void CellGeometry_FollowsTheEngineProjection()
    {
        Assert.Equal(
            [new MapPoint(16, 24), new MapPoint(32, 32), new MapPoint(16, 40), new MapPoint(0, 32)],
            OblivionMobileWorldFrame.Diamond(2, 1));
        Assert.Equal(new MapPoint(16, 32), OblivionMobileWorldFrame.CellCenter(2, 1));
        Assert.Equal(new MapRectangle(0, 24, 32, 16), OblivionMobileWorldFrame.CellBox(2, 1));
        Assert.Equal((0, 24), OblivionMobileIsometric.CellOrigin(2, 1));
        Assert.Equal(new MapPoint(-16, 32), OblivionMobileWorldFrame.CellCenter(1, 2));
        Assert.Equal((256, 128), OblivionMobileWorldFrame.WorldCorner(2, 1));
    }

    /// <summary>
    ///     <see cref="OblivionMobileWorldFrame.ToCell" /> inverts <see cref="OblivionMobileWorldFrame.FromCell" />; the cell
    ///     under a point is the floor of its cell position, inside the grid only: (16, 32) is cell (2, 1) of a 3 x 2 grid, its
    ///     top vertex (16, 24) belongs to (2, 1) too (a shared edge goes to the higher cell), while (-40, 8) and (16, 41) lie
    ///     off the grid.
    /// </summary>
    [Fact]
    public void CellUnderAPoint_IsTheInverseProjection()
    {
        Assert.Equal((2.5, 1.5), OblivionMobileWorldFrame.ToCell(new MapPoint(16, 32)));
        Assert.Equal((0.75, -0.25), OblivionMobileWorldFrame.ToCell(OblivionMobileWorldFrame.FromCell(0.75, -0.25)));
        Assert.True(OblivionMobileWorldFrame.TryGetCell(new MapPoint(16, 32), 3, 2, out var i, out var j));
        Assert.Equal((2, 1), (i, j));
        Assert.True(OblivionMobileWorldFrame.TryGetCell(new MapPoint(16, 24), 3, 2, out i, out j));
        Assert.Equal((2, 1), (i, j));
        Assert.False(OblivionMobileWorldFrame.TryGetCell(new MapPoint(-40, 8), 3, 2, out _, out _));
        Assert.False(OblivionMobileWorldFrame.TryGetCell(new MapPoint(16, 41), 3, 2, out _, out _));
        Assert.False(OblivionMobileWorldFrame.TryGetCell(new MapPoint(double.NaN, 0), 3, 2, out _, out _));
    }

    /// <summary>
    ///     The grid's box spans every diamond: a 3 x 2 grid covers x -32 (cell (0, 1)'s left) to 48 (cell (2, 0)'s right)
    ///     and y 0 to 40, (-16 H, 0, 16 (W + H), 8 (W + H)).
    /// </summary>
    [Fact]
    public void GridBounds_SpanEveryDiamond()
    {
        Assert.Equal(new MapRectangle(-32, 0, 80, 40), OblivionMobileWorldFrame.GridBounds(3, 2));
        Assert.Equal(new MapRectangle(-16, 0, 32, 16), OblivionMobileWorldFrame.GridBounds(1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => OblivionMobileWorldFrame.GridBounds(0, 2));
    }

    /// <summary>
    ///     The coordinate space: map units are screen pixels, its world is the cells, so the readout of map point (16, 32) is
    ///     (2.5, 1.5, 0), cell (2, 1)'s center, and of (32, 0) is (1, -1, 0); the identity is the level's.
    /// </summary>
    [Fact]
    public void Coordinates_ReadOutCells()
    {
        var coordinates = OblivionMobileWorldFrame.Coordinates("L01_1");

        Assert.Equal("oblivion-mobile/level/l01_1", coordinates.WorldId);
        Assert.Equal(OblivionMobileWorldFrame.Units, coordinates.Units);
        Assert.True(coordinates.TryToWorld(new MapPoint(16, 32), out var center));
        Assert.Equal(new Vector3(2.5f, 1.5f, 0), center);
        Assert.True(coordinates.TryToWorld(new MapPoint(32, 0), out var corner));
        Assert.Equal(new Vector3(1, -1, 0), corner);
        Assert.True(coordinates.TryFromWorld(new Vector3(2.5f, 1.5f, 0), out var back));
        Assert.Equal(new MapPoint(16, 32), back);
    }
}
