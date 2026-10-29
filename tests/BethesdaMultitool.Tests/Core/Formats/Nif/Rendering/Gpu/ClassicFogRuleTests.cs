using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     Pins the Fallout 3 / New Vegas fog-by-blend-class rule (FNV-SKYFX B1, B2, B4; docs/formats/
///     fnv-moon-and-fog-by-blend-class-20261028.md) and the unchanged rule of every other game. Every expected value is
///     a literal from the verified formulas (the verifier's fog_table_output.txt), never a second call of
///     <see cref="ClassicFogRule.Composite" />; each test also scores a near miss on the same inputs.
/// </summary>
public sealed class ClassicFogRuleTests
{
    private const float OneCode = 1f / 255f;

    /// <summary>The read rule is scoped to Fallout 3 and New Vegas; every other game keeps BMT's generic rule.</summary>
    [Fact]
    public void ResolveFamily_ScopesTheReadRuleToFallout3AndNewVegas()
    {
        foreach (var game in Enum.GetValues<BethesdaGame>())
        {
            var fallout = game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas;
            Assert.Equal(
                fallout ? ClassicFogFamily.FalloutNoLighting : ClassicFogFamily.Generic,
                ClassicFogRule.ResolveFamily(game, isNoLightingShader: true));
            Assert.Equal(
                fallout ? ClassicFogFamily.FalloutStandard : ClassicFogFamily.Generic,
                ClassicFogRule.ResolveFamily(game, isNoLightingShader: false));
        }

        // Near miss: a game-agnostic family would hand Oblivion and Skyrim NoLighting shapes the Fallout toggles.
        Assert.Equal(ClassicFogFamily.Generic, ClassicFogRule.ResolveFamily(BethesdaGame.Oblivion, true));
        Assert.Equal(ClassicFogFamily.Generic, ClassicFogRule.ResolveFamily(BethesdaGame.Skyrim, true));
    }

    /// <summary>The generic code is the blend equation alone, the value the renderer carried before this rule.</summary>
    [Fact]
    public void GenericCode_EqualsTheBlendEquationForEveryPair()
    {
        foreach (var alphaBlend in new[] { false, true })
        {
            for (byte source = 0; source <= 10; source++)
            {
                for (byte destination = 0; destination <= 10; destination++)
                {
                    var equation = NifD3D12BlendMapper.ClassifyOperation(alphaBlend, source, destination);
                    Assert.Equal(
                        (float)equation,
                        ClassicFogRule.EncodeShaderCode(equation, ClassicFogFamily.Generic, alphaBlend, destination));
                }
            }
        }

        // Near miss: a generic encoding that ORs the toggles would turn additive (true, 6, 0) from 1 into 17.
        var additive = NifD3D12BlendMapper.ClassifyOperation(true, 6, 0);
        Assert.Equal(1f, ClassicFogRule.EncodeShaderCode(additive, ClassicFogFamily.Generic, true, 0));
        Assert.NotEqual(17f, ClassicFogRule.EncodeShaderCode(additive, ClassicFogFamily.Generic, true, 0));
    }

    /// <summary>BSShaderNoLighting reads the destination nibble with no blend-enable test (B1, X360 0x82ABDE08).</summary>
    [Theory]
    [InlineData(false, (byte)6, (byte)0, 20f)] // blend off, dst ONE: family 4 + toggle 16 (an alpha-test-only 0x1200 property).
    [InlineData(false, (byte)6, (byte)2, 36f)] // blend off, dst SRC_COLOR: family 4 + toggle 32.
    [InlineData(true, (byte)6, (byte)7, 4f)] // ordinary alpha: no toggle.
    [InlineData(true, (byte)4, (byte)1, 6f)] // (DST_COLOR, ZERO): multiplicative equation 2 kept, no toggle (dst is ZERO).
    [InlineData(true, (byte)6, (byte)10, 5f)] // dst SRC_ALPHA_SATURATE: additive equation 1 kept, no toggle.
    [InlineData(true, (byte)6, (byte)0, 21f)] // additive: equation 1 + family 4 + toggle 16.
    [InlineData(true, (byte)1, (byte)2, 38f)] // (ZERO, SRC_COLOR): equation 2 + family 4 + toggle 32.
    public void NoLighting_TogglesFromTheDestinationNibbleWithoutTheBlendBit(
        bool alphaBlend, byte source, byte destination, float expected)
    {
        var equation = NifD3D12BlendMapper.ClassifyOperation(alphaBlend, source, destination);
        var code = ClassicFogRule.EncodeShaderCode(equation, ClassicFogFamily.FalloutNoLighting, alphaBlend,
            destination);

        Assert.Equal(expected, code);
        if (!alphaBlend && destination == 0)
        {
            // Near miss: a blend-gated reading (HEAD's, and Lighting30's _Opt) gives this shape no toggle.
            var gated = ClassicFogRule.EncodeShaderCode(equation, ClassicFogFamily.FalloutStandard, alphaBlend,
                destination);
            Assert.Equal(0u, (uint)gated & ClassicFogRule.ToggleOne);
            Assert.NotEqual(0u, (uint)code & ClassicFogRule.ToggleOne);
        }
    }

    /// <summary>The non-NoLighting form toggles only under blend enable (B2's _Opt form; stated approximation SA-F1).</summary>
    [Theory]
    [InlineData(false, (byte)6, (byte)0, 8f)]
    [InlineData(false, (byte)6, (byte)2, 8f)]
    [InlineData(true, (byte)6, (byte)0, 25f)]
    [InlineData(true, (byte)6, (byte)2, 40f)]
    [InlineData(true, (byte)1, (byte)2, 42f)]
    [InlineData(true, (byte)4, (byte)1, 10f)]
    [InlineData(true, (byte)6, (byte)10, 9f)]
    public void Standard_TogglesOnlyUnderBlendEnable(bool alphaBlend, byte source, byte destination, float expected)
    {
        var equation = NifD3D12BlendMapper.ClassifyOperation(alphaBlend, source, destination);

        Assert.Equal(expected,
            ClassicFogRule.EncodeShaderCode(equation, ClassicFogFamily.FalloutStandard, alphaBlend, destination));
        // Near miss: Lighting30's non-opt setter (ungated in the designer's reading, confirmed by the design review, not
        // by the verifier) would toggle the blend-off (off, 0) shape; SA-F1 keeps the gate.
        Assert.Equal(8f,
            ClassicFogRule.EncodeShaderCode(NifD3D12BlendOperation.Standard, ClassicFogFamily.FalloutStandard, false, 0));
    }

    /// <summary>BSShaderNoLighting's SRC_COLOR fog is lerp(c, 1, saturate(1.5 f)) (B1).</summary>
    [Fact]
    public void NoLightingMultiplicative_UsesTheOnePointFiveScale()
    {
        var code = NoLightingCode(alphaBlend: true, source: 1, destination: 2);
        var c = new Vector3(0.5f);
        var fog = new Vector3(0.25f);

        AssertClose(new Vector3(1f), ClassicFogRule.Composite(c, fog, 2f / 3f, code));
        // The rules first differ by more than one 8-bit code between f = 0.0156 and 0.0157 (0.25 f at c = 0.5).
        var standard = StandardCode(alphaBlend: true, source: 1, destination: 2);
        Assert.True(Gap(ClassicFogRule.Composite(c, fog, 0.0157f, code),
            ClassicFogRule.Composite(c, fog, 0.0157f, standard)) > OneCode);
        Assert.True(Gap(ClassicFogRule.Composite(c, fog, 0.0156f, code),
            ClassicFogRule.Composite(c, fog, 0.0156f, standard)) < OneCode);
        // Near miss: HEAD's lerp(c, 1, f) reaches 0.8333 at f = 2/3, 42.5 codes short.
        var head = ClassicFogRule.Composite(c, fog, 2f / 3f, (float)NifD3D12BlendOperation.Multiplicative);
        AssertClose(new Vector3(0.8333333f), head);
        Assert.InRange(Gap(ClassicFogRule.Composite(c, fog, 2f / 3f, code), head) * 255f, 42.4f, 42.6f);
    }

    /// <summary>The Lighting30 SM3000-023 group's SRC_COLOR fog has no 1.5 scale (B2).</summary>
    [Fact]
    public void StandardMultiplicative_HasNoScale()
    {
        var code = StandardCode(alphaBlend: true, source: 1, destination: 2);

        AssertClose(new Vector3(0.8333333f), ClassicFogRule.Composite(new Vector3(0.5f), new Vector3(0.25f), 2f / 3f,
            code));
        // Near miss: the NoLighting 1.5 scale would clear the decal to 1.0.
        Assert.True(Gap(new Vector3(1f), ClassicFogRule.Composite(new Vector3(0.5f), new Vector3(0.25f), 2f / 3f,
            code)) > 40f * OneCode);
    }

    /// <summary>Additive fog is lerp(c, 0, f) = c(1 - f) in both Fallout families (B4); fog is not disabled there.</summary>
    [Fact]
    public void Additive_FadesTowardBlackInBothFalloutFamilies()
    {
        var c = new Vector3(1f);
        var fog = new Vector3(175f / 255f);
        foreach (var code in new[] { NoLightingCode(true, 6, 0), StandardCode(true, 6, 0) })
        {
            var result = ClassicFogRule.Composite(c, fog, 0.5f, code);
            AssertClose(new Vector3(0.5f), result);
            // Near miss "fog disabled": 1.0. Near miss "lerp toward F" (SLS's plain fog): 0.843.
            Assert.True(Gap(c, result) > 100f * OneCode);
            Assert.True(Gap(new Vector3(0.8431373f), result) > 80f * OneCode);
        }
    }

    /// <summary>A draw without a toggle lerps toward the fog color in every family (B1, B2, B3).</summary>
    [Fact]
    public void Ordinary_LerpsTowardTheFogColor()
    {
        var c = new Vector3(0.25f);
        var fog = new Vector3(0.75f);
        foreach (var code in new[]
                 {
                     (float)NifD3D12BlendOperation.Standard, NoLightingCode(true, 6, 7), StandardCode(true, 6, 7),
                     StandardCode(false, 6, 0)
                 })
        {
            var result = ClassicFogRule.Composite(c, fog, 0.5f, code);
            AssertClose(new Vector3(0.5f), result);
            // Near miss c(1 - f): 0.125.
            Assert.True(Gap(new Vector3(0.125f), result) > 90f * OneCode);
        }
    }

    /// <summary>The multiplicative equation clamps its source before fog (BMT's output-range rule, kept: SA-F5).</summary>
    [Fact]
    public void MultiplicativeEquation_ClampsBeforeFog()
    {
        var result = ClassicFogRule.Composite(new Vector3(1.2f), new Vector3(0.25f), 0.75f,
            (float)NifD3D12BlendOperation.Multiplicative);

        AssertClose(new Vector3(1f), result);
        // Near miss: an unclamped source gives 1.05.
        Assert.True(Gap(new Vector3(1.05f), result) > 10f * OneCode);
        // (DST_COLOR, ZERO) in the NoLighting family keeps the clamp (equation 2) but fogs ordinarily (no toggle).
        AssertClose(new Vector3(0.625f), ClassicFogRule.Composite(new Vector3(1.2f), new Vector3(0.25f), 0.5f,
            NoLightingCode(true, 4, 1)));
    }

    /// <summary>The family key is the shader property block type, not the emissive route (SA-F0, review D7).</summary>
    [Fact]
    public void NoLightingProperty_IsKeyedOnThePropertyType()
    {
        Assert.True(ClassicFogRule.IsNoLightingShaderProperty(
            new NifShaderTextureMetadata { PropertyType = "BSShaderNoLightingProperty" }));
        Assert.False(ClassicFogRule.IsNoLightingShaderProperty(
            new NifShaderTextureMetadata { PropertyType = "BSShaderPPLightingProperty" }));
        Assert.False(ClassicFogRule.IsNoLightingShaderProperty(
            new NifShaderTextureMetadata { PropertyType = "BSEffectShaderProperty" }));
        Assert.False(ClassicFogRule.IsNoLightingShaderProperty(null));
    }

    private static float NoLightingCode(bool alphaBlend, byte source, byte destination)
    {
        return ClassicFogRule.EncodeShaderCode(
            NifD3D12BlendMapper.ClassifyOperation(alphaBlend, source, destination),
            ClassicFogFamily.FalloutNoLighting,
            alphaBlend,
            destination);
    }

    private static float StandardCode(bool alphaBlend, byte source, byte destination)
    {
        return ClassicFogRule.EncodeShaderCode(
            NifD3D12BlendMapper.ClassifyOperation(alphaBlend, source, destination),
            ClassicFogFamily.FalloutStandard,
            alphaBlend,
            destination);
    }

    private static float Gap(Vector3 expected, Vector3 actual)
    {
        var difference = Vector3.Abs(expected - actual);
        return MathF.Max(difference.X, MathF.Max(difference.Y, difference.Z));
    }

    private static void AssertClose(Vector3 expected, Vector3 actual)
    {
        Assert.True(Gap(expected, actual) <= 1e-5f, $"Expected {expected}, got {actual}.");
    }
}
