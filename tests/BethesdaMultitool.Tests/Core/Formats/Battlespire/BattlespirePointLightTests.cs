using System.Numerics;
using BethesdaMultitool.Core.Formats.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     A BS6 LITD light as GAME.EXE's creator <c>sub_72c1c</c> records it (lighting doc section 8, plan slice B10):
///     BRIT &lt;= 0 rejected, I clamped to 1,024, r = RADI clamped to 16..1,024, I' = I x 512, r^2 = r x r, and the slope
///     I' / r^2 truncated toward zero, as the x87 divide under GAME.EXE's control word 0x0C7F is.
/// </summary>
public sealed class BattlespirePointLightTests
{
    private static Bs6Light Litd(int brightness, int radius, int x = 3, int y = -4, int z = 5)
    {
        return new Bs6Light(7, new Bs6Vector(x, y, z), brightness, radius);
    }

    /// <summary>A BRIT of 0 or less makes no light; 1 does (the boundary).</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void BrightnessOfZeroOrLess_IsRejected(int brightness)
    {
        Assert.Null(BattlespirePointLight.FromLitd(0, Litd(brightness, 100)));
        Assert.NotNull(BattlespirePointLight.FromLitd(0, Litd(1, 100)));
    }

    /// <summary>
    ///     The record values: I' = min(BRIT, 1,024) x 512 and r = clamp(RADI, 16, 1,024), r^2 = r x r, at POSI as floats,
    ///     with the LITD's ordinal and raw fields kept.
    /// </summary>
    [Theory]
    [InlineData(49, 256, 25_088f, 256f)]
    [InlineData(1_023, 39, 523_776f, 39f)]
    [InlineData(2_000, 5_000, 524_288f, 1_024f)]
    [InlineData(1, 5, 512f, 16f)]
    [InlineData(1, -7, 512f, 16f)]
    public void RecordValues_FollowTheCreator(int brightness, int radius, float intensity, float clampedRadius)
    {
        var light = Assert.IsType<BattlespirePointLight>(BattlespirePointLight.FromLitd(3, Litd(brightness, radius)));

        Assert.Equal(intensity, light.Intensity);
        Assert.Equal(clampedRadius, light.Radius);
        Assert.Equal(clampedRadius * clampedRadius, light.RadiusSquared);
        Assert.Equal(new Vector3(3, -4, 5), light.Position);
        Assert.Equal((3, brightness, radius), (light.Record, light.Brightness, light.RawRadius));
    }

    /// <summary>
    ///     BRIT 1, RADI 17: I' / r^2 = 512 / 289 = 1.77162629757..., whose nearest float32 (1.771626353...) lies ABOVE it;
    ///     the slope is the float below (1.771626234...), the truncated quotient. The near miss, the rounded quotient, is
    ///     refused.
    /// </summary>
    [Fact]
    public void Slope_IsTheTruncatedQuotient()
    {
        var light = Assert.IsType<BattlespirePointLight>(BattlespirePointLight.FromLitd(0, Litd(1, 17)));

        Assert.Equal(1.7716262340545654f, light.Slope);
        Assert.NotEqual(512f / 289f, light.Slope);
        Assert.True((double)light.Slope * 289 <= 512);
        Assert.True((double)MathF.BitIncrement(light.Slope) * 289 > 512);
    }

    /// <summary>An exact quotient stays exact: BRIT 49 over RADI 256 is 25,088 / 65,536 = 0.3828125.</summary>
    [Fact]
    public void ExactQuotient_IsKept()
    {
        var light = Assert.IsType<BattlespirePointLight>(BattlespirePointLight.FromLitd(0, Litd(49, 256)));

        Assert.Equal(0.3828125f, light.Slope);
        Assert.Equal(0.3828125f, BattlespirePointLight.TruncatedQuotient(25_088f, 65_536f));
    }
}
