using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

public sealed class SkyrimSunStageSourceContractTests
{
    [Fact]
    public void OrdinarySkyrimSubmitsDiscAndMoonsBeforeCloudsAndGlareAfterward()
    {
        var host = SourceContract.ReadAppSource("WorldView3DControl.Atmosphere.cs");
        var branch = SourceContract.Extract(host, "else if (exterior && (game == BethesdaGame.Oblivion || (game == BethesdaGame.Skyrim && !waterReflection)))", "        else");
        SourceContract.AssertOrder(branch,
            "RenderGeometry(SkyGeometryPass12.AtmosphereAndStars, advanceCloudScroll);",
            "billboardBasis, SkyBillboardPass12.AdditiveSunBaseAndMoons);",
            "RenderGeometry(SkyGeometryPass12.Clouds, advanceScroll: false);",
            "billboardBasis, SkyBillboardPass12.SunGlare);");
        Assert.DoesNotContain("SkyGeometryPass12.All", branch, StringComparison.Ordinal);
    }

    [Fact]
    public void GeometryOverrideUsesTheAdditiveDiscAndExcludesMoonsFromLateGlare()
    {
        var renderer = SourceContract.ReadSource("src", "BethesdaMultitool", "Core", "Formats", "Nif",
            "Rendering", "D3D12", "SkyBillboardRenderer12.cs");
        SourceContract.AssertOrder(renderer,
            "var drawAdditiveBase = pass is SkyBillboardPass12.All or SkyBillboardPass12.AdditiveSunBaseAndMoons;",
            "var drawAdditiveGlare = pass is SkyBillboardPass12.All or SkyBillboardPass12.SunGlare;",
            "if (drawAdditiveGlare &&", "Draw(_psoAdditive", "sunGlareHalfSize, sunGlareFade, sunGlareTex",
            "if (drawAdditiveBase &&", "Draw(_psoAdditive", "sunDiscHalfSize, sunFade, sunDiscTex");
        SourceContract.AssertContainsIgnoringWhitespace(
            "var renderMoons = pass is SkyBillboardPass12.All or SkyBillboardPass12.SunGlareAndMoons"
            + " or SkyBillboardPass12.AdditiveSunBaseAndMoons;", renderer);
    }
}
