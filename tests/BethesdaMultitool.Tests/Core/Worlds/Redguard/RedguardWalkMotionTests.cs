using System.Numerics;
using BethesdaMultitool.Core.Worlds.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     Pins Redguard's walk as a scene document carries it (docs/formats/redguard-rg-exe-scape-shading-20261010.md section 5,
///     SYSTEM.INI): every expected value the read figure in world units times 256, the scene documents' native units.
/// </summary>
public sealed class RedguardWalkMotionTests
{
    /// <summary>
    ///     The eye is the camera target, not Cyrus's origin: the origin stands 62 above the feet and SYSTEM.INI's
    ///     <c>target_offset_y=-14000</c> native units (Y down) puts the target 54.6875 above it, 116.6875 above the feet,
    ///     29,872 native units (the origin alone, 15,872, would put the eye at Cyrus's waist, and the World tab's default,
    ///     about 32,772, above his head). Cyrus's two spheres of radius 24 at 42 and 12 above the origin reach 128 above the
    ///     feet, so the body runs from the 50-unit step to 11.3125 above the eye: 6,144, 12,800 and 2,896.
    /// </summary>
    [Fact]
    public void EyeAndBody_AreRgExesInNativeUnits()
    {
        var body = RedguardWalkMotion.Body;

        Assert.Equal(29_872f, body.EyeHeight);
        Assert.Equal(12_800f, body.MaximumStepHeight);
        Assert.Equal(6_144f, body.Radius);
        Assert.Equal(2_896f, body.HeadClearance);
        Assert.Equal(12.8f, body.ContactOffset);
        Assert.Equal(128f * 256, body.EyeHeight + body.HeadClearance);
        Assert.Equal(50f * 256, body.MaximumStepHeight);
    }

    /// <summary>
    ///     The options: unit scale 256, +Y up, the eye 29,872, a floor more than 50 below the feet a fall (12,800), the
    ///     ceiling 11.3125 above the eye (2,896); what RG.EXE's code was not read for keeps the Shared defaults, read as world
    ///     units (walking 100 a second, 25,600; jumping 700, 179,200; gravity 1,500, 384,000).
    /// </summary>
    [Fact]
    public void Options_CarryTheEyeTheFallAndTheDefaults()
    {
        var options = RedguardWalkMotion.Options;

        Assert.Equal(256f, options.UnitScale);
        Assert.Equal(Vector3.UnitY, options.WorldUp);
        Assert.Equal(29_872f, options.EyeHeight);
        Assert.Equal(12_800f, options.FallThreshold);
        Assert.Equal(2_896f, options.CeilingHeadroom);
        Assert.Equal(25_600f, options.WalkSpeed);
        Assert.Equal(179_200f, options.JumpSpeed);
        Assert.Equal(384_000f, options.Gravity);
    }
}
