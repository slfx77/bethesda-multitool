using System.Numerics;
using BethesdaMultitool.Core.Worlds.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     The sky's camera words from the viewer's camera (<see cref="RedguardSkyCamera" />): the document frame is RG.EXE's
///     native frame under Q = diag(1, -1, -1), A &gt; 0 looks down and a growing B turns right ([V] "A &gt; 0 LOOKS DOWN"),
///     2,048 units a turn, masked to 11 bits.
/// </summary>
public sealed class RedguardSkyCameraTests
{
    /// <summary>22.5 degrees, 128 units.</summary>
    private static readonly float Eighth = MathF.PI / 8;

    /// <summary>The start pose faces the map's top (document -Z): A = 0, B = 0, the golden frames' camera.</summary>
    [Fact]
    public void StartPose_IsZeroZero()
    {
        Assert.Equal((0, 0), RedguardSkyCamera.Angles(RedguardWorldFrame.MapUp));
        Assert.Equal((0, 0), RedguardSkyCamera.Angles(RedguardWorldFrame.MapUp * 1000));
    }

    /// <summary>Looking down 22.5 degrees is A = 128; looking up is -128, masked to 1,920.</summary>
    [Fact]
    public void LookingDown_IsAPositivePitch()
    {
        Assert.Equal((128, 0), RedguardSkyCamera.Angles(new Vector3(0, -MathF.Sin(Eighth), -MathF.Cos(Eighth))));
        Assert.Equal((1920, 0), RedguardSkyCamera.Angles(new Vector3(0, MathF.Sin(Eighth), -MathF.Cos(Eighth))));
    }

    /// <summary>
    ///     Turning right (toward document +X, native +x) is B = 512, left 1,536, and facing the map's bottom (document +Z)
    ///     1,024.
    /// </summary>
    [Fact]
    public void TurningRight_IsAPositiveYaw()
    {
        Assert.Equal((0, 512), RedguardSkyCamera.Angles(Vector3.UnitX));
        Assert.Equal((0, 1536), RedguardSkyCamera.Angles(-Vector3.UnitX));
        Assert.Equal((0, 1024), RedguardSkyCamera.Angles(Vector3.UnitZ));
        var right = new Vector3(MathF.Sin(Eighth), 0, -MathF.Cos(Eighth));
        Assert.Equal((0, 128), RedguardSkyCamera.Angles(right));
    }

    /// <summary>A unit is rounded to the nearest (0.4 units reads 0, 0.6 reads 1, -0.6 reads 2,047).</summary>
    [Fact]
    public void Units_RoundToTheNearest()
    {
        Assert.Equal(0, RedguardSkyCamera.Angles(Yawed(0.4)).Yaw);
        Assert.Equal(1, RedguardSkyCamera.Angles(Yawed(0.6)).Yaw);
        Assert.Equal(2047, RedguardSkyCamera.Angles(Yawed(-0.6)).Yaw);
    }

    /// <summary>A zero or non-finite direction is refused.</summary>
    [Fact]
    public void ADegenerateDirection_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => RedguardSkyCamera.Angles(Vector3.Zero));
        Assert.Throws<ArgumentException>(() => RedguardSkyCamera.Angles(new Vector3(float.NaN, 0, 1)));
    }

    /// <summary>The document forward of a yaw of <paramref name="units" /> (2,048 a turn) at zero pitch.</summary>
    private static Vector3 Yawed(double units)
    {
        var radians = units * Math.PI / 1024;
        return new Vector3((float)Math.Sin(radians), 0, -(float)Math.Cos(radians));
    }
}
