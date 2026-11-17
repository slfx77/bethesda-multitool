// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>
///     MODEL-PREVIEWS (design 3.3, 6.1 tests 1 to 5): the raw-NIF preview light is ours, one rig for every game, and
///     shows a mid-gray texel at or above its own value on every face the default views see. The display curve is a
///     CPU twin written here from the shaders as read (reference.frag.hlsl: shade = ambient + key * saturate(N.L);
///     tonemap.frag.hlsl GammaAces: decode 2.2, Narkowicz ACES at exposure 1, encode 1 / 2.2), so the expected values
///     are independent of the policy under test.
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
        Assert.Equal(0.6f, rig.KeyStrength);
        Assert.Equal(0.7f, rig.AmbientStrength);
    }

    /// <summary>
    ///     The display value of a mid texel (0.5) on each face in view stays within [128, 192]: top 179.6, north 152.8,
    ///     west 132.0 (design light_rig arithmetic, recomputed for key 0.6 and ambient 0.7). Near miss: today's rig
    ///     shows west 41.8 and north 87.9, both below 128.
    /// </summary>
    /// <param name="face">0 top (+Z), 1 north (+Y), 2 west (-X).</param>
    /// <param name="expected">The display value of the mid texel on that face.</param>
    [Theory]
    [InlineData(0, 179.6)]
    [InlineData(1, 152.8)]
    [InlineData(2, 132.0)]
    public void ModelRigShowsAMidTexelAtOrAboveItsOwnValueOnEveryFaceInView(int face, double expected)
    {
        var rig = BethesdaViewerPreviewLightPolicy.Resolve(BethesdaViewerScenePurpose.RawNif, false);
        var normal = face switch
        {
            0 => Top,
            1 => North,
            _ => West
        };
        var shown = Display(0.5 * Shade(normal, rig));
        Assert.InRange(shown, 128.0, 192.0);
        Assert.Equal(expected, shown, 0.1);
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
        Assert.Equal("preview-light/v2:key(-0.35,0.6,1)x0.6+ambient0.7",
            BethesdaViewerPreviewLightPolicy.ModelRigToken);
        Assert.Equal(Vector3.Normalize(new Vector3(-0.35f, 0.6f, 1f)),
            BethesdaViewerPreviewLightPolicy.ModelKeyDirection);
        Assert.Equal(0.6f, BethesdaViewerPreviewLightPolicy.ModelKeyStrength);
        Assert.Equal(0.7f, BethesdaViewerPreviewLightPolicy.ModelAmbientStrength);
    }

    /// <summary>The reference shader's lit term: ambient plus key times the clamped cosine.</summary>
    private static double Shade(Vector3 normal, BethesdaViewerPreviewLightRig rig) =>
        rig.AmbientStrength + (rig.KeyStrength * Math.Max(0.0, Vector3.Dot(normal, rig.KeyDirection)));

    /// <summary>GammaAces as read: decode 2.2, Narkowicz ACES, clamp, encode 1 / 2.2, in 8-bit units.</summary>
    internal static double Display(double scene)
    {
        var linear = Math.Pow(Math.Max(scene, 0.0), 2.2);
        var mapped = Math.Clamp(Aces(linear), 0.0, 1.0);
        return 255.0 * Math.Pow(mapped, 1.0 / 2.2);
    }

    private static double Aces(double x) => x * ((2.51 * x) + 0.03) / ((x * ((2.43 * x) + 0.59)) + 0.14);
}
