using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

public sealed class Fallout4SunStageSourceContractTests
{
    [Fact]
    public void Fallout4DrawsItsScaledDiscBeforeCloudsAndItsUnscaledGlareAfterward()
    {
        var host = SourceContract.ReadAppSource("WorldView3DControl.Atmosphere.cs");
        var branch = SourceContract.Extract(host, "else if (exterior && game == BethesdaGame.Fallout4 && !waterReflection)", "        else");
        SourceContract.AssertOrderIgnoringWhitespace(branch,
            "RenderGeometry(SkyGeometryPass12.AtmosphereAndStars, advanceCloudScroll);",
            "SkyBillboardPass12.AdditiveSunBaseAndMoons, sunDiscColorScale: transform.Scale);",
            "RenderGeometry(SkyGeometryPass12.Clouds, advanceScroll: false);",
            "billboardBasis, SkyBillboardPass12.SunGlare);");
        Assert.Contains("atmo.SunDiscColor.Z) * sunDiscColorScale", host, StringComparison.Ordinal);
        Assert.Contains("fallout4SunMaterial: _data?.Game == BethesdaGame.Fallout4 && pass != SkyBillboardPass12.All",
            host, StringComparison.Ordinal);
    }

    [Fact]
    public void Fallout4SunDiscUsesTheAdditiveDiscWithTextureAlphaRaisedBeforeVisibility()
    {
        var renderer = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering",
            "D3D12", "SkyBillboardRenderer12.cs");
        SourceContract.AssertOrderIgnoringWhitespace(renderer,
            "if (drawAdditiveBase &&", "Draw(_psoAdditive",
            "sunColor, 1f, fallout4SunMaterial ? 2.2f : 1f);");
        var shader = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering",
            "Gpu", "Shaders", "Sky", "sky_billboard.frag.hlsl");
        SourceContract.AssertOrderIgnoringWhitespace(shader,
            "float textureAlpha = saturate(texel.a);", "textureAlpha = pow(textureAlpha, uCamPos.w);",
            "float alpha = textureAlpha * uTint.a * uUpFade.w;");
    }
}
