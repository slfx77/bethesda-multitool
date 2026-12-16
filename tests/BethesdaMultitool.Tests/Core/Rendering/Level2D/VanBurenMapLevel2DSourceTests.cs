using System.Numerics;
using BethesdaMultitool.Core.Formats.VanBuren;
using BethesdaMultitool.Core.Rendering.Level2D;
using BethesdaMultitool.Tests.Core.Worlds.VanBuren;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Rendering.Level2D;

/// <summary>
///     Which way up the plan of a Van Buren map opened from its archive lies. Until December 15, 2026 the grid's first
///     row was drawn at the top, which put every level upside down; the developers' area maps settle it
///     (<see cref="VanBurenWorldRetailTests" />).
/// </summary>
public sealed class VanBurenMapLevel2DSourceTests
{
    private const int Cells = 16;
    private const int Scale = 4;

    /// <summary>
    ///     The grid's first row is the bottom one, and a thing placed near the level's low corner is drawn near the
    ///     bottom too. ⚠ Near miss: the grid turned but the things left, which takes every placement off its floor.
    /// </summary>
    [Fact]
    public void Plan_PutsTheFirstRowAtTheBottom_AndThingsOnTheirCells()
    {
        // The low corner's four by four cells are blocked; the thing stands in their middle, at cell (2, 2).
        var source = Source(Cells, static (x, y) => x < 4 && y < 4 ? VanBurenWalkGrid.Blocked : (byte)1,
            new Vector3(11, 0, 21));

        var floor = source.Render(Level2DLayer.Floor)!.Value;
        var plan = source.Render(Level2DLayer.Overlay)!.Value;

        Assert.Equal((Cells * Scale, Cells * Scale), (floor.Width, floor.Height));
        Assert.Equal(VanBurenMapLevel2DSource.ColourFor(VanBurenWalkGrid.Blocked), At(floor, 8, 55));
        Assert.Equal(VanBurenMapLevel2DSource.ColourFor(1), At(floor, 8, 8));
        Assert.NotEqual(Dimmed(At(floor, 8, 56)), At(plan, 8, 56));
        Assert.Equal(Dimmed(At(floor, 8, 8)), At(plan, 8, 8));
    }

    /// <summary>
    ///     A grid with fewer rows than its scene lies at the scene's low edge, so the rows it lacks are the picture's
    ///     top ones.
    /// </summary>
    [Fact]
    public void Plan_LeavesTheRowsAShortGridLacksEmptyAtTheTop()
    {
        var floor = Source(Cells - 4, static (_, _) => 1, new Vector3(11, 0, 21)).Render(Level2DLayer.Floor)!.Value;

        Assert.Equal(VanBurenMapLevel2DSource.ColourFor(1), At(floor, 30, Cells * Scale - 1));
        Assert.Equal(VanBurenMapLevel2DSource.ColourFor(1), At(floor, 30, 4 * Scale));
        Assert.NotEqual(VanBurenMapLevel2DSource.ColourFor(1), At(floor, 30, 4 * Scale - 1));
    }

    private static VanBurenMapLevel2DSource Source(int rows, Func<int, int, byte> cell, Vector3 thing)
    {
        var map = VanBurenMapFile.Parse(VanBurenWorldTestData.Map("Room", (0, 0, 0),
            VanBurenWorldTestData.Entity("Chair.USE", thing)), "Room");
        var grid = VanBurenWalkGrid.Parse(VanBurenWorldTestData.Grid(Cells, rows, cell), "Room");
        return new VanBurenMapLevel2DSource(new VanBurenMapLevel(map, grid, "Room", "Room", Cells, Cells, 0.5f,
            new VanBurenVector3(10, 0, 20), new VanBurenVector3(18, 4, 28), "test"), Scale);
    }

    private static (byte R, byte G, byte B) At(Level2DRender picture, int column, int row)
    {
        var at = (row * picture.Width + column) * 4;
        return (picture.Rgba[at], picture.Rgba[at + 1], picture.Rgba[at + 2]);
    }

    private static (byte R, byte G, byte B) Dimmed((byte R, byte G, byte B) color)
    {
        return ((byte)(color.R / 3), (byte)(color.G / 3), (byte)(color.B / 3));
    }
}
