using System.Numerics;
using BethesdaMultitool.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Presentation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>The camera terms of the Arena exterior background (<see cref="ArenaSkyCamera" />).</summary>
public sealed class ArenaSkyCameraTests
{
    /// <summary>
    ///     The heading word inverts <see cref="ArenaWorldFrame.HeadingForward" /> on all 512 of the game's headings (0 south,
    ///     0x80 west, 0x100 north, 0x180 east, clockwise); a vertical forward gives 0. ⛔ Near miss: a counterclockwise heading
    ///     (atan2(f.X, f.Z)) reads west, 0x80, as 0x180.
    /// </summary>
    [Fact]
    public void Heading_InvertsHeadingForward()
    {
        for (var heading = 0; heading < 512; heading++)
        {
            Assert.Equal(heading, ArenaSkyCamera.Heading(ArenaWorldFrame.HeadingForward(heading)));
        }

        Assert.Equal(0x100, ArenaSkyCamera.Heading(-Vector3.UnitZ));
        Assert.Equal(0x180, ArenaSkyCamera.Heading(Vector3.UnitX));
        Assert.Equal(0, ArenaSkyCamera.Heading(Vector3.UnitY));
        var west = ArenaWorldFrame.HeadingForward(0x80);
        Assert.Equal(0x180, (int)Math.Round(Math.Atan2(west.X, west.Z) * 256 / Math.PI) & 511);
        Assert.Throws<ArgumentException>(() => ArenaSkyCamera.Heading(new Vector3(float.NaN, 0, 1)));
    }

    /// <summary>
    ///     The shift is 0 for an orthographic lens and for a level perspective camera, positive (the band moves down) when
    ///     looking up, negative looking down, and clamped to -2,048 to 2,047 near the vertical. ⛔ Near miss: an orthographic
    ///     lens's M22 used anyway would shift the band for a pitched orthographic camera.
    /// </summary>
    [Fact]
    public void Shift_IsZeroForAnOrthographicLens_AndClamped()
    {
        var up = Pitched(15);
        var orthographic = new CameraFrame(up, CameraLens.Orthographic(100, 1, 1000), 16f / 9f);

        Assert.Equal(0, ArenaSkyCamera.Shift(orthographic, 1080));
        Assert.NotEqual(0f, orthographic.Projection.M22);
        Assert.Equal(0, ArenaSkyCamera.Shift(Perspective(Pitched(0)), 1080));
        Assert.Equal(251, ArenaSkyCamera.Shift(Perspective(up), 1080));
        Assert.Equal(-251, ArenaSkyCamera.Shift(Perspective(Pitched(-15)), 1080));
        Assert.Equal(ArenaSkyCamera.MaximumShift, ArenaSkyCamera.Shift(Perspective(Pitched(89)), 1080));
        Assert.Equal(ArenaSkyCamera.MinimumShift, ArenaSkyCamera.Shift(Perspective(Pitched(-89)), 1080));
    }

    private static CameraPose Pitched(double degrees)
    {
        var angle = degrees * Math.PI / 180;
        return new CameraPose(Vector3.Zero, new Vector3(0, (float)Math.Sin(angle), (float)-Math.Cos(angle)),
            Vector3.UnitY);
    }

    private static CameraFrame Perspective(CameraPose pose)
    {
        return new CameraFrame(pose, CameraLens.Perspective((float)(Math.PI / 3), 1, 10_000), 1920f / 1080f);
    }
}
