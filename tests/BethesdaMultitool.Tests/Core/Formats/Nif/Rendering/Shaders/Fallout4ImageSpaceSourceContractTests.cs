using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Shaders;

/// <summary>
///     Structural guard for Fallout 4's HDR stage in the post shaders (FO4-NIGHT). The HLSL dispatch order cannot run
///     headless: mode 7 must be tested before the Skyrim (>= 5.5) and modern (>= 2.5) ranges or it silently draws as
///     another game's operator. The arithmetic itself is pinned by <c>Fallout4ImageSpaceReferenceTests</c> and the
///     opt-in GPU and shader-compile tests.
/// </summary>
public sealed class Fallout4ImageSpaceSourceContractTests
{
    private const string TonemapPath =
        "src/BethesdaMultitool/Core/Formats/Nif/Rendering/Gpu/Shaders/Post/tonemap.frag.hlsl";

    private const string BloomPath =
        "src/BethesdaMultitool/Core/Formats/Nif/Rendering/Gpu/Shaders/Post/bloom.frag.hlsl";

    private static string Read(string relativePath)
    {
        return File.ReadAllText(Path.Combine(SourceContract.RepoRoot,
            relativePath.Replace('/', Path.DirectorySeparatorChar)));
    }

    private static string Slice(string source, string start, string end)
    {
        var from = source.IndexOf(start, StringComparison.Ordinal);
        Assert.True(from >= 0, $"'{start}' is missing.");
        var to = source.IndexOf(end, from + start.Length, StringComparison.Ordinal);
        Assert.True(to > from, $"'{end}' does not follow '{start}'.");
        return source[from..to];
    }

    [Fact]
    public void Mode7_DispatchesBeforeTheSkyrimAndModernRanges()
    {
        var shader = Read(TonemapPath);

        var display = Slice(shader, "float4 MapDisplayColor(", "float4 main(");
        var fallout4 = display.IndexOf("if (uParams0.z >= 6.5)", StringComparison.Ordinal);
        var skyrim = display.IndexOf("if (uParams0.z >= 5.5)", StringComparison.Ordinal);
        var modern = display.IndexOf("if (uParams0.z >= 2.5)", StringComparison.Ordinal);
        Assert.True(fallout4 >= 0, "MapDisplayColor has no EngineFallout4 dispatch.");
        Assert.True(skyrim > fallout4, "Mode 7 must dispatch before EngineSkyrim's >= 5.5 test.");
        Assert.True(modern > fallout4, "Mode 7 must dispatch before CreationModern's >= 2.5 test.");
        Assert.Contains("pow(max(hdr.rgb, 0.0), 2.2)", display[fallout4..skyrim], StringComparison.Ordinal);
        Assert.Contains("1.0 / 2.2", display[fallout4..skyrim], StringComparison.Ordinal);

        var adapt = Slice(shader, "float4 mainAdapt(", "float4 mainAvg(");
        var adaptFallout4 = adapt.IndexOf("if (uParams0.z >= 6.5)", StringComparison.Ordinal);
        var adaptSkyrim = adapt.IndexOf("if (uParams0.z >= 5.5)", StringComparison.Ordinal);
        Assert.True(adaptFallout4 >= 0, "mainAdapt has no EngineFallout4 branch.");
        Assert.True(adaptSkyrim > adaptFallout4, "mainAdapt must test mode 7 before the Skyrim lanes.");
        var branch = adapt[adaptFallout4..adaptSkyrim];
        // DR-11: the NaN guard is the intrinsic, not a self-comparison the compiler may fold.
        Assert.Contains("isnan(current)", branch, StringComparison.Ordinal);
        Assert.DoesNotContain("current != current", branch, StringComparison.Ordinal);
        Assert.DoesNotContain("1.0 / 256.0", branch, StringComparison.Ordinal);
    }

    [Fact]
    public void TonemapFunction_KeepsTheReadConstantsAndNoAces()
    {
        var shader = Read(TonemapPath);
        var function = Slice(shader, "float3 ApplyFallout4TonemapCinematic(", "float4 MapDisplayColor(");

        Assert.Contains("float3(0.2125, 0.7154, 0.0721)", function, StringComparison.Ordinal);
        Assert.Contains("+ 0.001", function, StringComparison.Ordinal);
        Assert.Contains("19.375999", function, StringComparison.Ordinal);
        Assert.Contains("0.040856", function, StringComparison.Ordinal);
        Assert.Contains("uParams4.w > 1.0 ? 0.02 : uParams4.w", function, StringComparison.Ordinal);
        Assert.Contains("uParams2.xyz * uParams2.w", function, StringComparison.Ordinal);
        Assert.Contains("- adapted) + adapted", function, StringComparison.Ordinal);
        Assert.DoesNotContain("AcesFilmic", function, StringComparison.Ordinal);
        Assert.DoesNotContain("saturate", function, StringComparison.Ordinal);
        Assert.DoesNotContain("uParams1.y", function, StringComparison.Ordinal);

        // The read order: the lower bound (HDR[5], uParams4.x) first, then the upper (HDR[4], uParams4.y).
        var lower = function.IndexOf("if (exposure < uParams4.x)", StringComparison.Ordinal);
        var upper = function.IndexOf("if (uParams4.y < exposure)", StringComparison.Ordinal);
        Assert.True(lower >= 0 && upper > lower, "The exposure must clamp to HDR[5] before HDR[4].");
    }

    [Fact]
    public void Luminance16_DecodesAndMasksBeforeTheLumaProjection()
    {
        var shader = Read(BloomPath);
        var function = Slice(shader, "float4 mainFallout4Luminance16(", "float4 main(");

        var decode = function.IndexOf("pow(", StringComparison.Ordinal);
        var mask = function.IndexOf("isfinite", StringComparison.Ordinal);
        var luma = function.IndexOf("dot(", StringComparison.Ordinal);
        Assert.True(decode >= 0 && mask > decode && luma > mask,
            "Each tap must be decoded, then masked, then projected to luma.");
        Assert.Contains("uPointSampler", function, StringComparison.Ordinal);
        Assert.Contains("asfloat(0x3D800000u)", function, StringComparison.Ordinal);
        Assert.Contains("float2((float)x - 1.5, (float)y - 1.5)", function, StringComparison.Ordinal);
        Assert.Contains("float3(0.2125, 0.7154, 0.0721)", function, StringComparison.Ordinal);
    }
}
