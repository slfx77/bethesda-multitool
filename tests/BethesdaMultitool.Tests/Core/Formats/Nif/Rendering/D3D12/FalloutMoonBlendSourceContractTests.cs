using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     The sky billboard renderer and its pixel shader are Windows-only and GPU-bound, so these pins hold them to the
///     moon rule SkyMoonProfile states (FNV-SKYFX R-M1, R-M2): the moons take the PSO the profile's
///     <c>MoonBlend</c> selects (FO3/FNV additive, SRC_ALPHA / ONE), the pixel alpha is the texel alpha times the
///     visibility with no exponent, and the FALLOUT_VIEWER_MOON_HALO taste knob is gone. SkyMoonProfileTests pins the
///     CPU statement of the same draw; FnvSunRenderPassOrderTests keeps pinning the sun passes.
/// </summary>
public sealed class FalloutMoonBlendSourceContractTests
{
    [Fact]
    public void MoonDraws_SelectThePsoByTheProfileBlend()
    {
        var source = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "SkyBillboardRenderer12.cs");
        var render = SourceContract.Extract(source, "public void Render(", "private void Draw(");
        var moons = render[render.IndexOf("// Moon(s) (night)", StringComparison.Ordinal)..];

        Assert.Contains("SkyMoonBlend moonBlend = SkyMoonBlend.AlphaComposite,", render, StringComparison.Ordinal);
        Assert.Contains(
            "var moonPso = moonBlend == SkyMoonBlend.Additive ? _psoAdditive : _psoAlpha;", moons,
            StringComparison.Ordinal);
        Assert.Equal(2, SourceContract.CountOccurrences(moons, "Draw(moonPso,"));
        // Near miss: HEAD's moon draw, INV_SRC_ALPHA with the 2.2 halo exponent.
        Assert.DoesNotContain("Draw(_psoAlpha, viewProj, camPos, camRight, camUp, moonDir", moons,
            StringComparison.Ordinal);
        Assert.DoesNotContain("glowExp", source, StringComparison.Ordinal);
        Assert.DoesNotContain("MoonGlowExponent", source, StringComparison.Ordinal);
        Assert.DoesNotContain("FALLOUT_VIEWER_MOON_HALO", source, StringComparison.Ordinal);
    }

    [Fact]
    public void BillboardPixel_AppliesTheProfileExponentBeforeVisibility()
    {
        var shader = SourceContract.ReadShaderSource("sky_billboard.frag.hlsl");

        SourceContract.AssertOrderIgnoringWhitespace(shader,
            "float textureAlpha = saturate(texel.a);",
            "if (uCamPos.w != 1.0)",
            "textureAlpha = pow(textureAlpha, uCamPos.w);",
            "float alpha = textureAlpha * uTint.a * uUpFade.w;");
        Assert.DoesNotContain("glowExp", shader, StringComparison.Ordinal);
    }

    [Fact]
    public void Host_PassesTheProfileBlendBeforeThePass()
    {
        var source = SourceContract.ReadAppSource("WorldView3DControl.Atmosphere.cs");
        var billboards = SourceContract.Extract(source, "private void RenderSkyBillboards(", "private float? GmstFloat(");

        SourceContract.AssertOrderIgnoringWhitespace(billboards,
            "_skyBillboards.Render(viewProj, camPos, camRight, camUp,",
            "secundaDir, secundaFade, moonTint, secundaTex, moon2Half,",
            "moonProfile.MoonBlend,",
            "pass, moonProfile.TextureAlphaExponent,");
    }
}
