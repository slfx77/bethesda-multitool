using System.Numerics;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Worlds.Battlespire;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     The frame a Battlespire level's map and scene share (<see cref="BattlespireWorldFrame" />): map units are BS6 world
///     units, map (x, y) is world (x, -z), and the document point is (256 x, 256 height, 256 y). Each mapping is pinned
///     against a value worked out by hand from GAME.EXE's rule (RE-27: POSI in world units, Y down, mesh native = 256 x
///     world, displayed right-handed, so the document is the half turn Q = diag(1, -1, -1)), not against another call of
///     the frame.
/// </summary>
public sealed class BattlespireWorldFrameTests
{
    /// <summary>
    ///     POSI (3, 5, 7) is map (3, -7) at height -5 and document 256 Q P = (768, -1,280, -1,792), the translation the scene
    ///     reader's tests work out by hand for the same POSI. The coordinate space maps map (3, -7) to the document plane
    ///     point (768, 0, -1,792) and the document point back to (3, -7); a rival map that kept world z as map y would put
    ///     the point at y = 7, which the round trip refutes.
    /// </summary>
    [Fact]
    public void Position_LandsAtTheScenesTranslation()
    {
        var position = new Bs6Vector(3, 5, 7);

        var point = BattlespireWorldFrame.FromPosition(position);

        Assert.Equal(new MapPoint(3, -7), point);
        Assert.NotEqual(7, point.Y);
        Assert.Equal(-5d, BattlespireWorldFrame.Height(position));
        Assert.Equal(new Vector3(768, -1280, -1792), BattlespireWorldFrame.ToDocument(position));
        var space = BattlespireWorldFrame.Coordinates("battlespire/level/L1");
        Assert.Equal("battlespire/level/L1", space.WorldId);
        Assert.Equal(BattlespireWorldFrame.Units, space.Units);
        Assert.True(space.TryToWorld(point, out var world));
        Assert.Equal(new Vector3(768, 0, -1792), world);
        Assert.True(space.TryFromWorld(new Vector3(768, -1280, -1792), out var back));
        Assert.Equal(point, back);
        Assert.Equal(point, BattlespireWorldFrame.FromDocument(768, -1792));
    }

    /// <summary>
    ///     The top view is not mirrored: map right is document +X (native +x) and map up (map -Y) is document -Z (native +z,
    ///     the engine's forward), and right x up is +Y, toward a viewer looking down, as GAME.EXE's right-handed display of
    ///     its native frame shows it. One unit along native +z moves a position one unit up the map (y decreases), one along
    ///     native +x one unit right; a mirrored map would move the first one unit down.
    /// </summary>
    [Fact]
    public void TopView_IsNotMirrored()
    {
        Assert.Equal(Vector3.UnitX, BattlespireWorldFrame.MapRight);
        Assert.Equal(-Vector3.UnitZ, BattlespireWorldFrame.MapUp);
        Assert.Equal(Vector3.UnitY, BattlespireWorldFrame.WorldUp);
        Assert.Equal(BattlespireWorldFrame.WorldUp,
            Vector3.Cross(BattlespireWorldFrame.MapRight, BattlespireWorldFrame.MapUp));

        var origin = BattlespireWorldFrame.FromPosition(new Bs6Vector(0, 0, 0));
        var forward = BattlespireWorldFrame.FromPosition(new Bs6Vector(0, 0, 1));
        var right = BattlespireWorldFrame.FromPosition(new Bs6Vector(1, 0, 0));

        Assert.Equal(origin.Y - 1, forward.Y);
        Assert.Equal(origin.X, forward.X);
        Assert.Equal(origin.X + 1, right.X);
        Assert.True(BattlespireWorldFrame.Coordinates("battlespire/level/L1")
            .TryToWorld(new MapPoint(0, -1), out var up));
        Assert.Equal(new Vector3(0, 0, -256), up);
    }

    /// <summary>
    ///     A height of zero prints as zero, never "-0": POSI y = 0 has height +0, so the Inspection text of a row on the
    ///     ground reads "x, 0, z".
    /// </summary>
    [Fact]
    public void ZeroHeight_IsPositiveZero()
    {
        var height = BattlespireWorldFrame.Height(new Bs6Vector(1, 0, 2));

        Assert.False(double.IsNegative(height));
        Assert.False(double.IsNegative(BattlespireWorldFrame.FromPosition(new Bs6Vector(1, 2, 0)).Y));
    }

    /// <summary>
    ///     The reference grid has 1,024-unit cells from map (0, 0) with rows growing down the map: map (1,500, -10) is in
    ///     column 1, row -1, and map (-1, 1,024) in column -1, row 1.
    /// </summary>
    [Fact]
    public void Grid_IsAReferenceGridFromTheOrigin()
    {
        var grid = BattlespireWorldFrame.Grid();

        Assert.Equal(new MapPoint(0, 0), grid.Origin);
        Assert.Equal(1024d, grid.CellWidth);
        Assert.Equal(1024d, grid.CellHeight);
        Assert.False(grid.InvertRows);
        Assert.True(grid.TryGetCell(new MapPoint(1500, -10), out var cell));
        Assert.Equal(new MapGridCell(1, -1), cell);
        Assert.True(grid.TryGetCell(new MapPoint(-1, 1024), out var other));
        Assert.Equal(new MapGridCell(-1, 1), other);
    }
}
