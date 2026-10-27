using System.Numerics;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds;

/// <summary>
///     The XnGine skies' camera words from the viewer's camera (<see cref="XnGineViewAngles" />): FALL.EXE's sky reads its
///     camera as RG.EXE's does (S4: forward (sin B cos A, sin A, cos B cos A) in the native frame, +X east, +Y down, +Z
///     north; A &gt; 0 looks down, B clockwise from north), and a Daggerfall exterior's document is that frame under
///     Q = diag(1, -1, -1).
/// </summary>
public sealed class XnGineViewAnglesTests
{
    /// <summary>22.5 degrees, 128 units.</summary>
    private static readonly float Eighth = MathF.PI / 8;

    /// <summary>
    ///     ⚑ An exterior's start pose faces north (the map's top, document -Z): A 0, B 0, the golden states' camera; east
    ///     (document +X) is B 512, south 1,024, west 1,536. ⛔ Near miss: a counterclockwise yaw would read east as 1,536.
    /// </summary>
    [Fact]
    public void Daggerfall_StartPoseIsNorth_AndTheYawTurnsClockwise()
    {
        Assert.Equal((0, 0), XnGineViewAngles.Angles(DaggerfallWorldFrame.MapUp));
        Assert.Equal((0, 512), XnGineViewAngles.Angles(Vector3.UnitX));
        Assert.NotEqual(1536, XnGineViewAngles.Angles(Vector3.UnitX).Yaw);
        Assert.Equal((0, 1024), XnGineViewAngles.Angles(-DaggerfallWorldFrame.MapUp));
        Assert.Equal((0, 1536), XnGineViewAngles.Angles(-Vector3.UnitX));
    }

    /// <summary>Looking down 22.5 degrees is A = 128 (A &gt; 0 looks down); looking up is -128, masked to 1,920.</summary>
    [Fact]
    public void LookingDown_IsAPositivePitch()
    {
        Assert.Equal((128, 0), XnGineViewAngles.Angles(new Vector3(0, -MathF.Sin(Eighth), -MathF.Cos(Eighth))));
        Assert.Equal((1920, 0), XnGineViewAngles.Angles(new Vector3(0, MathF.Sin(Eighth), -MathF.Cos(Eighth))));
    }

    /// <summary>
    ///     Directions off the axes, each pinned to its literal words (worked from the rule in
    ///     <see cref="XnGineViewAngles" />'s remarks, every raw value at least 0.2 units from a rounding tie): (0.3, -0.4,
    ///     -0.8) is A 143, B 117; (-0.9, 0.2, 0.1) is A 1,977 (-71) and B 1,500 (-548); (0.01, -1, 0.02) is A 505, B 873.
    ///     ⛔ Near misses: B = atan(x / z) without the quadrant reads the last two yaws as 476 and 1,897; a counterclockwise
    ///     yaw reads the three as 1,931, 548 and 1,175; a pitch without Q's Y negation reads the first as 1,905. Redguard's
    ///     camera, which delegates here, keeps its own pinned values (<c>RedguardSkyCameraTests</c>).
    /// </summary>
    [Fact]
    public void ObliqueDirections_GiveTheirWords()
    {
        Assert.Equal((143, 117), XnGineViewAngles.Angles(new Vector3(0.3f, -0.4f, -0.8f)));
        Assert.Equal((1977, 1500), XnGineViewAngles.Angles(new Vector3(-0.9f, 0.2f, 0.1f)));
        Assert.Equal((505, 873), XnGineViewAngles.Angles(new Vector3(0.01f, -1, 0.02f)));
    }

    /// <summary>A zero or non-finite direction is refused.</summary>
    [Fact]
    public void ADegenerateDirection_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => XnGineViewAngles.Angles(Vector3.Zero));
        Assert.Throws<ArgumentException>(() => XnGineViewAngles.Angles(new Vector3(float.NaN, 0, 1)));
    }
}
