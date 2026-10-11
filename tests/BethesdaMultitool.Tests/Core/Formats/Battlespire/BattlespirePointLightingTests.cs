using System.Numerics;
using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     GAME.EXE's point lights on synthetic faces (lighting doc sections 7 to 9, plan slice B10), each rule against its
///     near miss: a placement lists a light whose sphere reaches its own (sub_af582) in the mesh's frame; a face registers,
///     in list order and up to five, a light whose sphere reaches the face's, whose distance from the plane is below r and
///     that lies in front (sub_8d071, sub_89354); the face's light is L_face + trunc(sum) with the second and third d^2
///     exchanged when five are registered (sub_afa80, sub_afe67); a flat adds trunc(term) per light with d^2 &lt; r^2.
/// </summary>
public sealed class BattlespirePointLightingTests
{
    private static readonly int[] FirstFiveLights = [0, 1, 2, 3, 4];

    /// <summary>A face in the y = 0 plane facing native -y (up): the triangle (0, 0, 0), (2, 0, 0), (0, 0, 2) in BS6 units.</summary>
    private static readonly BattlespireFaceSphere Face = BattlespireFaceSphere.FromPlane(
        [new XnGineMeshPoint(0, 0, 0), new XnGineMeshPoint(512, 0, 0), new XnGineMeshPoint(0, 0, 512)],
        new XnGineMeshPoint(0, -256, 0));

    private static BattlespirePointLight Light(int brightness, int radius, int x = 0, int y = 0, int z = 0)
    {
        return Assert.IsType<BattlespirePointLight>(
            BattlespirePointLight.FromLitd(0, new Bs6Light(1, new Bs6Vector(x, y, z), brightness, radius)));
    }

    private static BattlespireListedLight At(BattlespirePointLight light, float x, float y, float z)
    {
        return new BattlespireListedLight(light, new Vector3(x, y, z));
    }

    private static int RegisterOne(BattlespireListedLight listed)
    {
        Span<int> registered = stackalloc int[BattlespirePointLighting.MaximumRegistered];
        return BattlespirePointLighting.Register([listed], Face, registered);
    }

    /// <summary>
    ///     The face sphere is sub_8826c's: the corners scaled by 1/256, their mean (2/3, 0, 2/3) as the centre and the
    ///     farthest corner's distance as the radius, sqrt((4/3)^2 + (2/3)^2); the normal is scaled, not renormalized.
    /// </summary>
    [Fact]
    public void FaceSphere_IsTheCornerMean_AndTheFarthestCorner()
    {
        var third = 2f / 3f;
        Assert.Equal(new Vector3(third, 0f, third), Face.Center);
        Assert.Equal(Math.Sqrt(20.0 / 9.0), Face.Radius, 5);
        Assert.Equal(new Vector3(0f, -1f, 0f), Face.Normal);
        Assert.Equal(new Vector3(0f, -1.5f, 0f),
            BattlespireFaceSphere.FromPlane([new XnGineMeshPoint(0, 0, 0)], new XnGineMeshPoint(0, -384, 0)).Normal);
    }

    /// <summary>
    ///     A light 1 unit in front of the face centre registers; the same light 1 unit BEHIND it does not (the front test:
    ///     its sphere and the plane distance both pass, so only the front test refuses it).
    /// </summary>
    [Fact]
    public void ALightBehindTheFace_DoesNotRegister()
    {
        var light = Light(4, 16);

        Assert.Equal(1, RegisterOne(At(light, Face.Center.X, -1f, Face.Center.Z)));
        Assert.Equal(0, RegisterOne(At(light, Face.Center.X, 1f, Face.Center.Z)));
    }

    /// <summary>
    ///     A light in front whose sphere reaches the face's but which lies r or more from the face's plane does not register
    ///     (sub_89354: r - |n . d| must be above zero): 16 units in front with r = 16 fails, 15.5 passes. With r + rp
    ///     above the distance, only the plane test refuses the first.
    /// </summary>
    [Fact]
    public void ALightAsFarFromThePlaneAsItsRadius_DoesNotRegister()
    {
        var light = Light(4, 16);

        Assert.Equal(0, RegisterOne(At(light, Face.Center.X, -16f, Face.Center.Z)));
        Assert.Equal(1, RegisterOne(At(light, Face.Center.X, -15.5f, Face.Center.Z)));
        Assert.True((16f + Face.Radius) * (16f + Face.Radius) > 16f * 16f, "the sphere test alone would pass it");
    }

    /// <summary>
    ///     A light in front, near the plane, whose sphere does not reach the face's does not register: 20 units along the
    ///     plane with r = 16 (the plane test alone would pass it, its plane distance is 1).
    /// </summary>
    [Fact]
    public void ALightWhoseSphereMissesTheFace_DoesNotRegister()
    {
        var light = Light(4, 16);

        Assert.Equal(0, RegisterOne(At(light, Face.Center.X + 20f, -1f, Face.Center.Z)));
        Assert.Equal(1, RegisterOne(At(light, Face.Center.X + 16f, -1f, Face.Center.Z)));
    }

    /// <summary>
    ///     Seven valid lights: the face registers the first five in list order and no more (the five-light cap); the
    ///     near miss, no cap, would register seven.
    /// </summary>
    [Fact]
    public void AFaceRegistersAtMostFiveLights_InListOrder()
    {
        var listed = Enumerable.Range(0, 7)
            .Select(k => At(Light(4 + k, 16), Face.Center.X, -1f - k * 0.5f, Face.Center.Z)).ToArray();
        Span<int> registered = stackalloc int[BattlespirePointLighting.MaximumRegistered];

        var count = BattlespirePointLighting.Register(listed, Face, registered);

        Assert.Equal(5, count);
        Assert.Equal(FirstFiveLights, registered[..count].ToArray());
    }

    /// <summary>
    ///     One light, BRIT 4 and RADI 16 (I' 2,048, slope 8), at d^2 = 0.375^2 + 0.125^2 = 0.15625 from the sampled point:
    ///     2,048 - 1.25 = 2,046.75, truncated to 2,046 (the near miss, rounding, gives 2,047), plus L_face 1,024 = 3,070.
    ///     Beyond r the light adds nothing (without the range check, 16.5 units off would subtract 130); a light on the
    ///     point at full intensity saturates at 0x3F00.
    /// </summary>
    [Fact]
    public void FaceLight_IsLFacePlusTheTruncatedSum()
    {
        var light = Light(4, 16);
        int[] one = [0];

        Assert.Equal(3070,
            BattlespirePointLighting.Sample([At(light, 0.375f, 0f, 0.125f)], one, Vector3.Zero, 1024));
        Assert.Equal(1024, BattlespirePointLighting.Sample([At(light, 16.5f, 0f, 0f)], one, Vector3.Zero, 1024));
        Assert.Equal(BsiLightRamp.MaximumLight,
            BattlespirePointLighting.Sample([At(Light(1024, 1024), 0f, 0f, 0f)], one, Vector3.Zero, 1024));
    }

    /// <summary>
    ///     Five registered lights: sub_afe67 lacks an <c>fxch</c>, so the second and third exchange their d^2. Light 1
    ///     (BRIT 1,024, RADI 16) sits on the point and light 2 (BRIT 1, RADI 1,024) 20 units off it; the others are out of
    ///     reach. Swapped, light 1 is 20 units off (400 &gt; 256, nothing) and light 2 on the point (512): L = 1,024 + 512 =
    ///     1,536, row 3. The near miss, unswapped, saturates at 0x3F00, row 31; with four lights there is no swap and it
    ///     does.
    /// </summary>
    [Fact]
    public void FiveLights_ExchangeTheSecondAndThirdDistances()
    {
        var far = Light(1, 16);
        BattlespireListedLight[] listed =
        [
            At(far, 100f, 0f, 0f),
            At(Light(1024, 16), 0f, 0f, 0f),
            At(Light(1, 1024), 20f, 0f, 0f),
            At(far, 0f, 100f, 0f),
            At(far, 0f, 0f, 100f)
        ];

        var five = BattlespirePointLighting.Sample(listed, [0, 1, 2, 3, 4], Vector3.Zero, 1024);
        var four = BattlespirePointLighting.Sample(listed, [0, 1, 2, 3], Vector3.Zero, 1024);

        Assert.Equal(1536, five);
        Assert.Equal(3, BsiLightRamp.RowForLight(five));
        Assert.Equal(BsiLightRamp.MaximumLight, four);
    }

    /// <summary>
    ///     A flat adds trunc(I' - slope x d^2) per light with d^2 &lt; r^2: two lights each 2,046.75 add 2,046 twice (4,092;
    ///     the near miss, truncating the sum, gives 4,093), a light beyond its radius adds nothing (without the range check,
    ///     17 units off would subtract 264), and the light saturates at 0x3F00.
    /// </summary>
    [Fact]
    public void FlatLight_TruncatesEachLight_AndCountsOnlyLightsInRange()
    {
        var near = Light(4, 16, 0, 0, 0);
        var position = new Vector3(0.375f, 0f, 0.125f);

        Assert.Equal(1024 + 2 * 2046, BattlespirePointLighting.FlatLight([near, near], position, 1024));
        Assert.Equal(1024, BattlespirePointLighting.FlatLight([Light(4, 16, 17, 0, 0)], Vector3.Zero, 1024));
        Assert.Equal(BsiLightRamp.MaximumLight,
            BattlespirePointLighting.FlatLight([Light(1024, 1024)], Vector3.Zero, 1024));
        Assert.Equal(16128, BattlespirePointLighting.FlatLight([], Vector3.Zero, 16128));
    }

    /// <summary>
    ///     A placement lists a light when |P - O|^2 &lt;= (r + R)^2 and holds it in the mesh's frame, R^T (P - O): a
    ///     placement turned a quarter (ANGS Y 512, R = Ry(-90 deg), so local = (dz, dy, -dx)) at (10, 0, 0) sees a light at
    ///     (15, -1, 2) at (2, -1, -5); 16 + 2 units reach a light 18 away and not one 18.5 away.
    /// </summary>
    [Fact]
    public void APlacementListsALight_InItsOwnFrame()
    {
        var rotation = Bs6SceneUnits.NativeRotation(new Bs6Vector(0, 512, 0));
        var origin = new Vector3(10f, 0f, 0f);

        Assert.True(BattlespirePointLighting.TryList(Light(4, 16, 15, -1, 2), origin, rotation, 2f, out var local));
        Assert.Equal(new Vector3(2f, -1f, -5f), local);
        Assert.True(BattlespirePointLighting.TryList(Light(4, 16, 28, 0, 0), origin, rotation, 2f, out _));
        Assert.False(BattlespirePointLighting.TryList(Light(4, 16, 29, 0, 0), origin, rotation, 2f, out _));
    }
}
