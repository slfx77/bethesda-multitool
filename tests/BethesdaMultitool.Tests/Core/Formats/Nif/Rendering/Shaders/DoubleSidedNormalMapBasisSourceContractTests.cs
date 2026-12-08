using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Shaders;

public sealed class DoubleSidedNormalMapBasisSourceContractTests
{
    [Fact]
    public void FalloutWorldLeavesUseSampledAlphaAndLightingRoutesKeepTheAuthoredBasis()
    {
        var shader = SourceContract.ReadShaderSource("reference.frag.hlsl");
        var main = SourceContract.Extract(shader,
            "bool fnvActiveAdtBase = UsesFnvActiveAdtBaseLighting(input.vTextureState.z);",
            "if (fallout4Lighting && flipTangentBasis && !fallout4NormalApplied)");

        SourceContract.AssertOrderIgnoringWhitespace(main,
            "bool falloutStandard = (((uint)round(input.vEnvMap.w) >> 2) & 3u) == 2u;",
            "bool falloutLeaf = falloutStandard && input.vTextureState.y > 1.5;",
            "if (falloutLeaf) {",
            "testAlpha = sample.a;",
            "} else if (input.vTextureState.y > 1.5) {",
            "CalculateMaterialTextureLod(",
            "if (!PassAlphaTest(testAlpha, input.vAlphaState.x, input.vAlphaState.y)) discard;",
            "bool falloutAuthoredBasis = (falloutStandard && (IsLighting30Material(input.vTextureState.z) || fnvActiveAdtBase)) || classicFalloutHair;",
            "bool flipTangentBasis = input.vRenderState.x > 0.5 && !input.IsFrontFace && !falloutAuthoredBasis;",
            "if (flipTangentBasis && !fallout4Lighting) { normal = -normal; }",
            "if (flipTangentBasis) normal = -normal;",
            "if (flipTangentBasis && !fallout4Lighting) { B = -B; }");
    }

    [Fact]
    public void ReferenceSpriteAndCpuNormalMapPathsApplyTheSameBackFaceRule()
    {
        var reference = SourceContract.ReadShaderSource("reference.frag.hlsl");
        var classicSkin = SourceContract.ReadShaderSource("reference_classic_skin.frag.hlsl");
        var sprite = SourceContract.ReadShaderSource("skin.frag.hlsl");
        var cpu = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "Rasterization",
            "NifScanlineRasterizer.cs");

        Assert.Equal(3, SourceContract.CountOccurrences(reference, "B = -B;"));
        Assert.Equal(3, SourceContract.CountOccurrences(reference, "bool flipTangentBasis"));
        SourceContract.AssertOrder(
            classicSkin,
            "geometricNormal = -geometricNormal;",
            "bitangent = -bitangent;",
            "mapNormal.y * bitangent");
        SourceContract.AssertOrder(
            sprite,
            "normal = -normal;",
            "B = -B;",
            "float3x3 TBN = float3x3(T, B, N);");
        SourceContract.AssertOrder(
            cpu,
            "nx = -nx;",
            "bx = -bx;",
            "var wnx = tx * mapNx + bx * mapNy + nx * mapNz;");
    }
}
