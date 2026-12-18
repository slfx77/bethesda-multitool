// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     MODEL-PREVIEWS (design 3.3, 6.1 tests 1 to 5): the raw-NIF preview light is ours, one rig for every game, and
///     shows a mid-gray texel brighter than the earlier neutral rig on every face the default views see. The display
///     curve is a CPU twin written here from the shaders as read (reference.frag.hlsl: shade = ambient + key *
///     saturate(N.L); tonemap.frag.hlsl mode 0, the plain clamp every standalone scene ends with since the owner ruling
///     of December 17, 2026: saturate, no exposure), so the expected values are independent of the policy under test.
///     Under the clamp the design's aim (a mid texel at or above its own value, 128, on every face) holds on top only.
/// </summary>
public sealed class BethesdaViewerPreviewLightPolicyTests
{
    private static readonly Vector3 Top = new(0f, 0f, 1f);
    private static readonly Vector3 North = new(0f, 1f, 0f);
    private static readonly Vector3 West = new(-1f, 0f, 0f);

    /// <summary>
    ///     Resolve(RawNif) is the model rig: normalize(-0.35, 0.6, 1) (length sqrt(1.4825) = 1.217580), key 0.6,
    ///     ambient 0.7. Near miss: the rig left at today's normalize(0.5, 0.5, 1), 0.6, 0.4.
    /// </summary>
    [Fact]
    public void RawNifTakesTheModelRig()
    {
        var rig = BethesdaViewerPreviewLightPolicy.Resolve(BethesdaViewerScenePurpose.RawNif, false);
        Assert.Equal(-0.287456f, rig.KeyDirection.X, 1e-5f);
        Assert.Equal(0.492781f, rig.KeyDirection.Y, 1e-5f);
        Assert.Equal(0.821302f, rig.KeyDirection.Z, 1e-5f);
        Assert.Equal(0.7f, rig.KeyStrength);
        Assert.Equal(0.84f, rig.AmbientStrength);
    }

    /// <summary>
    ///     The display value of a mid texel (0.5) on each face in view under the plain clamp, 127.5 x shade: top 180.4,
    ///     north 151.1, west 132.8 for key 0.7 and ambient 0.84, each at or above the texel's own 128 as the design asks
    ///     and near what key 0.6 and ambient 0.7 showed under GammaAces (179.6, 152.7, 132.0). Near misses: those old
    ///     values under the clamp (152.1, 126.9, 111.2: north and west below 128) and the earlier neutral rig (top 113.5,
    ///     north 82.2, west 51.0).
    /// </summary>
    /// <param name="face">0 top (+Z), 1 north (+Y), 2 west (-X).</param>
    /// <param name="expected">The display value of the mid texel on that face.</param>
    [Theory]
    [InlineData(0, 180.4)]
    [InlineData(1, 151.1)]
    [InlineData(2, 132.8)]
    public void ModelRigShowsAMidTexelAtOrAboveItsOwnValueOnEveryFaceInView(int face, double expected)
    {
        var rig = BethesdaViewerPreviewLightPolicy.Resolve(BethesdaViewerScenePurpose.RawNif, false);
        var neutral = BethesdaViewerPreviewLightPolicy.Resolve(BethesdaViewerScenePurpose.Unspecified, false);
        var normal = face switch
        {
            0 => Top,
            1 => North,
            _ => West
        };
        var shown = Display(0.5 * Shade(normal, rig));
        Assert.InRange(shown, 128.0, 192.0);
        Assert.Equal(expected, shown, 0.1);
        Assert.True(shown > Display(0.5 * Shade(normal, neutral)) + 25.0,
            $"face {face}: {shown} must clearly exceed the neutral rig's {Display(0.5 * Shade(normal, neutral))}");
    }

    /// <summary>
    ///     Top is brighter than north, north than west, so shape still reads. Near miss: a camera headlight
    ///     (normalize(-1, 1, 1), same strengths) lights the three faces equally (shade 1.046 each).
    /// </summary>
    [Fact]
    public void ModelRigKeepsShapeTopNorthWest()
    {
        var rig = BethesdaViewerPreviewLightPolicy.Resolve(BethesdaViewerScenePurpose.RawNif, false);
        var top = Shade(Top, rig);
        var north = Shade(North, rig);
        var west = Shade(West, rig);
        Assert.True(top > north, $"top {top} must exceed north {north}");
        Assert.True(north > west, $"north {north} must exceed west {west}");
    }

    /// <summary>
    ///     Creatures, world references, classic meshes, classic levels, unspecified scenes and unqualified actors keep
    ///     the earlier neutral rig. Near miss: the new rig applied to every purpose would change stored creature tiles
    ///     under unchanged keys.
    /// </summary>
    /// <param name="purpose">A purpose other than a raw NIF.</param>
    [Theory]
    [InlineData(BethesdaViewerScenePurpose.CreatureAppearance)]
    [InlineData(BethesdaViewerScenePurpose.WorldReference)]
    [InlineData(BethesdaViewerScenePurpose.ClassicMesh)]
    [InlineData(BethesdaViewerScenePurpose.ClassicLevel)]
    [InlineData(BethesdaViewerScenePurpose.Unspecified)]
    [InlineData(BethesdaViewerScenePurpose.NpcAppearance)]
    internal void OtherPurposesKeepTheirRigs(BethesdaViewerScenePurpose purpose)
    {
        var rig = BethesdaViewerPreviewLightPolicy.Resolve(purpose, false);
        var neutral = Vector3.Normalize(new Vector3(0.5f, 0.5f, 1f));
        Assert.Equal(neutral, rig.KeyDirection);
        Assert.Equal(0.6f, rig.KeyStrength);
        Assert.Equal(0.4f, rig.AmbientStrength);
    }

    /// <summary>
    ///     A qualified actor takes the studio rig whatever the purpose. Near miss: the model rig winning over the actor
    ///     binding would change actor portraits and their stored tiles.
    /// </summary>
    /// <param name="purpose">Any purpose.</param>
    [Theory]
    [InlineData(BethesdaViewerScenePurpose.NpcAppearance)]
    [InlineData(BethesdaViewerScenePurpose.RawNif)]
    [InlineData(BethesdaViewerScenePurpose.CreatureAppearance)]
    internal void QualifiedActorsKeepTheStudioRig(BethesdaViewerScenePurpose purpose)
    {
        var rig = BethesdaViewerPreviewLightPolicy.Resolve(purpose, true);
        Assert.Equal(Vector3.Normalize(new Vector3(0.25f, 1f, 0.35f)), rig.KeyDirection);
        Assert.Equal(0.6f, rig.KeyStrength);
        Assert.Equal(0.5f, rig.AmbientStrength);
    }

    /// <summary>
    ///     The tile rule spells the rig, and the rig is built from the spelled values. Near miss: the rig changed
    ///     without the token would serve stored tiles drawn with the old light.
    /// </summary>
    [Fact]
    public void RuleTokenSpellsTheModelRig()
    {
        Assert.Equal("preview-light/v3:key(-0.35,0.6,1)x0.7+ambient0.84",
            BethesdaViewerPreviewLightPolicy.ModelRigToken);
        Assert.Equal(Vector3.Normalize(new Vector3(-0.35f, 0.6f, 1f)),
            BethesdaViewerPreviewLightPolicy.ModelKeyDirection);
        Assert.Equal(0.7f, BethesdaViewerPreviewLightPolicy.ModelKeyStrength);
        Assert.Equal(0.84f, BethesdaViewerPreviewLightPolicy.ModelAmbientStrength);
    }

    /// <summary>The reference shader's lit term: ambient plus key times the clamped cosine.</summary>
    private static double Shade(Vector3 normal, BethesdaViewerPreviewLightRig rig) =>
        rig.AmbientStrength + (rig.KeyStrength * Math.Max(0.0, Vector3.Dot(normal, rig.KeyDirection)));

    /// <summary>
    ///     The plain clamp as read (tonemap.frag.hlsl mode 0: saturate(hdr.rgb), no exposure), in 8-bit units.
    /// </summary>
    internal static double Display(double scene) => 255.0 * Math.Clamp(scene, 0.0, 1.0);
}
