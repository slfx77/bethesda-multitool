using System.Globalization;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     Runs the Fallout 76 light functions of the shader include on the WARP adapter against numbers worked out apart
///     from the shader: the highlight from the formula in float64, the reflection from the game's own integral.
/// </summary>
[Trait("Category", GpuTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Fallout76LightingWarpTests
{
    private static readonly HighlightRow[] HighlightRows =
    [
        // Seen and lit straight on, then both at 37 degrees: the same surface, a brighter highlight.
        new(Vector3.UnitZ, Vector3.UnitZ, new Vector3(0.04f), 0.4f, new Vector3(0.0752274f)),
        new(new Vector3(0.6f, 0f, 0.8f), new Vector3(-0.6f, 0f, 0.8f), new Vector3(0.04f), 0.4f, new Vector3(0.11381672f)),
        // A smooth colored metal away from its highlight keeps its color.
        new(new Vector3(0.6f, 0f, 0.8f), Vector3.UnitZ, new Vector3(0.9f, 0.6f, 0.3f), 0.8f,
            new Vector3(0.00550013f, 0.00366729f, 0.00183445f)),
        // Nearly along the surface even the dullest one shines.
        new(new Vector3(0.99498744f, 0f, 0.1f), new Vector3(-0.99498744f, 0f, 0.1f), new Vector3(0.02f), 0f,
            new Vector3(0.86920817f))
    ];

    private static readonly ReflectionRow[] ReflectionRows =
    [
        new(0f, 0.3f, 0.62f, 0.0121f),
        new(0f, 1f, 0.6325f, 0.0004f),
        new(0.4f, 0.1f, 0.6328f, 0.0801f),
        new(0.4f, 0.6f, 0.8249f, 0.006f),
        new(0.6f, 0.1f, 0.5238f, 0.1557f),
        new(0.8f, 0.3f, 0.8728f, 0.0696f),
        new(1f, 0.1f, 0.5801f, 0.419f),
        new(1f, 1f, 0.9998f, 0.0002f)
    ];

    /// <summary>DFLight 0002 for one unit of light. Near miss: without its factor for the reflectance every row differs.</summary>
    [Fact]
    public void TheHighlightFollowsTheLightProgram()
    {
        GpuTestGuard.SkipUnlessEnabled();
        var values = Run(HighlightRows.Select(static row =>
            $"float4(Fo76Highlight(float3(0.0, 0.0, 1.0), {V3(row.Light)}, {V3(row.Eye)}, {V3(row.Reflectance)}, " +
            $"Fo76Roughness({F(row.Smoothness)})), 0.0)"));

        for (var i = 0; i < HighlightRows.Length; i++)
        {
            var expected = HighlightRows[i].Expected;
            var actual = new Vector3(values[i * 4], values[i * 4 + 1], values[i * 4 + 2]);
            Assert.True(Vector3.Distance(expected, actual) <= 1e-5f + 2e-4f * expected.Length(),
                $"Row {i}: expected {expected}, WARP {actual}.");
        }
    }

    /// <summary>
    ///     The two weights against the mean of 9,216 samples of DFComposite 0020's integral. The fit is allowed 0.04. Near
    ///     miss: a reflection that does not brighten toward the edge has a second weight of 0 there.
    /// </summary>
    [Fact]
    public void TheReflectionWeightsFollowTheIntegral()
    {
        GpuTestGuard.SkipUnlessEnabled();
        var values = Run(ReflectionRows.Select(static row =>
            $"float4(Fo76ReflectionWeights(Fo76Roughness({F(row.Smoothness)}), {F(row.Facing)}), " +
            $"Fo76ReflectionOcclusion({F(row.Facing)}, 1.0), Fo76ReflectionOcclusion({F(row.Facing)}, 0.5))"));

        for (var i = 0; i < ReflectionRows.Length; i++)
        {
            var row = ReflectionRows[i];
            Assert.InRange(values[i * 4], row.Scale - 0.04f, row.Scale + 0.04f);
            Assert.InRange(values[i * 4 + 1], row.Edge - 0.04f, row.Edge + 0.04f);
            Assert.Equal(1f, values[i * 4 + 2], 5);
            Assert.Equal(Math.Clamp((row.Facing + 0.5f) * (row.Facing + 0.5f) - 0.5f, 0f, 1f), values[i * 4 + 3], 5);
        }
    }

    private static float[] Run(IEnumerable<string> expressions)
    {
        var rows = expressions.ToArray();
        var source = new StringBuilder();
        source.AppendLine("#include \"fo76_lighting.hlsli\"");
        source.AppendLine("RWStructuredBuffer<float4> Output : register(u0);");
        source.AppendLine("[numthreads(1, 1, 1)]");
        source.AppendLine("void main(uint3 id : SV_DispatchThreadID)");
        source.AppendLine("{");
        for (var i = 0; i < rows.Length; i++)
        {
            source.AppendLine(CultureInfo.InvariantCulture, $"    Output[{i}] = {rows[i]};");
        }

        source.AppendLine("}");
        using var probe = new Fallout4LightingWarpProbe(source.ToString(), rows.Length);
        return probe.Capture();
    }

    private static string F(float value) => value.ToString("0.0########", CultureInfo.InvariantCulture);

    private static string V3(Vector3 value) => $"float3({F(value.X)}, {F(value.Y)}, {F(value.Z)})";

    private sealed record HighlightRow(Vector3 Light, Vector3 Eye, Vector3 Reflectance, float Smoothness, Vector3 Expected);

    private sealed record ReflectionRow(float Smoothness, float Facing, float Scale, float Edge);
}
