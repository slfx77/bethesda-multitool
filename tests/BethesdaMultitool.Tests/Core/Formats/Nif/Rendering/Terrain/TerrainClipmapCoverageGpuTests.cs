using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Terrain;

/// <summary>
///     The discriminating multisample check of FO76-GROUND-SEAMS (design D5): the grids' REAL pixel program under the
///     grids' real pipeline state on WARP at 4x, drawing level 0 over the file-sample window [64, 96) and level 1
///     after it in one draw, one file sample a pixel with the window's west and south edges 1/16 px before the centers
///     of pixel column 16 and row 16 (window edges at 16.4375 and 48.4375 on the target, multiples of 1/256). Cases A,
///     B, C and the 1x case assert that no pixel keeps a sample at the clear color (resolved alpha exactly 1), that
///     pixels whose 3 x 3 neighborhood lies inside the window show level 0's color and that those whose neighborhood
///     lies outside show level 1's. These expected results of the corrected program do not depend on the sample
///     pattern. The coverage case draws one level-1 quad that ends over the clear background, to tell a coverage mask
///     ANDed with the rasterizer's coverage (design D2 rule 4) from one that replaces it.
///     <para>
///         Expected of today's program (a discard by the pixel center; Inferred, not run): it loses every sample of
///         column 16 and row 16 whose offset toward the window's outside is below -1/16 px. With the standard 4x
///         pattern (1/16 px: (-2, -6), (6, -2), (-6, 2), (2, 6)) that is alpha 0.5 along column 16 (samples 0 and 2),
///         0.5 along row 16 (samples 0 and 1) and 0.25 at their corner (samples 0, 1 and 2), so cases B and C fail.
///         Other mutations, expected: a program that ignores the link shows level 1 inside the window in case C; an
///         inverted mask shows level 1 inside and loses it outside; with the standard pattern the samples kept outside
///         the window are {0, 2} (column 16), {0, 1} (row 16), {0, 1, 2} (the corner) and {1, 3} (column 48), so only
///         the identity numbering of sample index and coverage bit keeps them all, and any other numbering leaves an
///         outside sample at the clear color. What these cases cannot see: whether the mask also gates depth (design D2
///         rule 5), the real vertex program's seam heights, perspective interpolation and a hardware adapter's sample
///         pattern; those rest on the acceptance picture.
///     </para>
/// </summary>
[Trait("Category", TestCategories.Gpu)]
public sealed class TerrainClipmapCoverageGpuTests
{
    // The window's edges on the target: file sample 64 and 96 less the probe's 47.5625.
    private const float WindowLow = 16.4375f;

    private const float WindowHigh = 48.4375f;

    // The coverage case's quad ends here: 2,160 / 256, inside pixel column 8, 1/16 px before its center.
    private const float StripEdge = 8.4375f;

    private const int StripColumn = 8;

    private const float Size = TerrainClipmapCoverageWarpProbe.Size;

    // Within 8-bit rounding (the scene color is 8-bit under FALLOUT_VIEWER_HDR=0) and float16 storage.
    private const float ColorTolerance = 0.004f;

    // Pixels whose 3 x 3 neighborhood lies inside the window (columns and rows 18 to 46) and outside it.
    private const int InteriorPixels = 29 * 29;

    private const int ExteriorPixels = (64 * 64) - (35 * 35);

    /// <summary>Level 0's legacy light: 0.4 + 0.6 x saturate(dot((0, 0, 1), normalize(0.5, 0.5, 1))).</summary>
    private static readonly float Level0Shade = (float)(0.4 + (0.6 * Math.Sqrt(2.0 / 3.0)));

    /// <summary>Level 1's legacy light: its normal (0, 0, -1) gives 0.4.</summary>
    private static readonly float Level1Shade = 0.4f;

    /// <summary>Case C: level 1 is one quad over the whole target (the fractional overlap a link must clip).</summary>
    private static readonly (float X0, float Y0, float X1, float Y1, int Level)[] OverlapQuads =
    [
        (WindowLow, WindowLow, WindowHigh, WindowHigh, 0),
        (0f, 0f, Size, Size, 1)
    ];

    /// <summary>Cases A and B: level 1 is the target less the window (four quads, inner edges on it).</summary>
    private static readonly (float X0, float Y0, float X1, float Y1, int Level)[] ExactHoleQuads =
    [
        (WindowLow, WindowLow, WindowHigh, WindowHigh, 0),
        (0f, 0f, WindowLow, Size, 1),
        (WindowHigh, 0f, Size, Size, 1),
        (WindowLow, 0f, WindowHigh, WindowLow, 1),
        (WindowLow, WindowHigh, WindowHigh, Size, 1)
    ];

    /// <summary>The coverage case: one level-1 quad outside the window, ending over the clear background.</summary>
    private static readonly (float X0, float Y0, float X1, float Y1, int Level)[] StripQuads =
    [
        (0f, 0f, StripEdge, Size, 1)
    ];

    /// <summary>Case C at 4x: the fractional overlap, link written. Expected to fail on today's discard.</summary>
    [Fact]
    public void FractionalOverlap_Linked_KeepsEverySampleAt4x()
    {
        GpuTestGuard.SkipUnlessEnabled();

        AssertDrawn(4, OverlapQuads, 0);
    }

    /// <summary>Case B at 4x: an exact hole, link written. Expected to fail on today's center discard.</summary>
    [Fact]
    public void ExactHole_Linked_KeepsEverySampleAt4x()
    {
        GpuTestGuard.SkipUnlessEnabled();

        AssertDrawn(4, ExactHoleQuads, 0);
    }

    /// <summary>Case A at 4x: an exact hole with no link, what the rule writes at the game's width.</summary>
    [Fact]
    public void ExactHole_Unlinked_KeepsEverySampleAt4x()
    {
        GpuTestGuard.SkipUnlessEnabled();

        AssertDrawn(4, ExactHoleQuads, -1);
    }

    /// <summary>Case C at 1x: the single-sample path keeps today's center test and leaves no pixel uncovered.</summary>
    [Fact]
    public void FractionalOverlap_Linked_KeepsEveryPixelAt1x()
    {
        GpuTestGuard.SkipUnlessEnabled();

        AssertDrawn(1, OverlapQuads, 0);
    }

    /// <summary>
    ///     Design D2 rule 4 at 4x: the program writes SV_Coverage for every pixel (the full mask when unlinked, every
    ///     sample here when linked, since the quad lies wholly outside the window), so the written mask must be ANDed
    ///     with the rasterizer's coverage. Columns 0 to 7 are wholly covered (alpha 1, level 1's shade), column 8 only
    ///     by the samples left of the quad's edge (alpha strictly between 0 and 1), columns 9 to 63 not at all (alpha 0
    ///     and black). Alpha 1 in column 8 means the mask REPLACED the coverage (the invocation wrote samples outside
    ///     its triangle). Alpha 0 in column 8, or a partial column elsewhere, means the sample pattern has no sample
    ///     left of x offset -1/16 or the geometry moved: the case then fails loudly instead of passing for the wrong
    ///     reason.
    ///     Link -1 is what every pixel does at the game's width.
    /// </summary>
    /// <param name="link">Level 1's finer link: 0 (the per-sample path) or -1 (none).</param>
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void CoverageMask_IsAndedWithTheRasterizersCoverage_At4x(int link)
    {
        GpuTestGuard.SkipUnlessEnabled();

        var pixels = Capture(4, StripQuads, link);
        for (var y = 0; y < TerrainClipmapCoverageWarpProbe.Size; y++)
        {
            for (var x = 0; x < TerrainClipmapCoverageWarpProbe.Size; x++)
            {
                var at = ((y * TerrainClipmapCoverageWarpProbe.Size) + x) * 4;
                var alpha = pixels[at + 3];
                if (x < StripColumn)
                {
                    Assert.True(alpha == 1f, $"pixel ({x}, {y}) inside the quad has alpha {alpha}, not 1");
                    AssertShade(Level1Shade, pixels, at, x, y);
                }
                else if (x == StripColumn)
                {
                    Assert.True(alpha > 0f, $"pixel ({x}, {y}) on the quad's edge has alpha {alpha}, not above 0");
                    Assert.True(alpha < 1f, $"pixel ({x}, {y}) on the quad's edge has alpha {alpha}, not below 1");
                }
                else
                {
                    Assert.True(alpha == 0f, $"pixel ({x}, {y}) past the quad has alpha {alpha}, not 0");
                    Assert.True(pixels[at] == 0f && pixels[at + 1] == 0f && pixels[at + 2] == 0f,
                        $"pixel ({x}, {y}) past the quad is not black");
                }
            }
        }
    }

    private static float[] Capture(int samples, (float X0, float Y0, float X1, float Y1, int Level)[] quads, int link)
    {
        using var probe = new TerrainClipmapCoverageWarpProbe(samples, quads, link);
        Assert.True(probe.IsSoftwareAdapter);
        Assert.Equal(samples, probe.SampleCount);
        return probe.Capture();
    }

    private static void AssertDrawn(int samples, (float X0, float Y0, float X1, float Y1, int Level)[] quads,
        int link)
    {
        var pixels = Capture(samples, quads, link);
        var interior = 0;
        var exterior = 0;
        for (var y = 0; y < TerrainClipmapCoverageWarpProbe.Size; y++)
        {
            for (var x = 0; x < TerrainClipmapCoverageWarpProbe.Size; x++)
            {
                var at = ((y * TerrainClipmapCoverageWarpProbe.Size) + x) * 4;
                Assert.True(pixels[at + 3] == 1f,
                    $"pixel ({x}, {y}) keeps a sample at the clear color: alpha {pixels[at + 3]}");
                if (NeighborhoodInside(x) && NeighborhoodInside(y))
                {
                    interior++;
                    AssertShade(Level0Shade, pixels, at, x, y);
                }
                else if (NeighborhoodOutside(x) || NeighborhoodOutside(y))
                {
                    exterior++;
                    AssertShade(Level1Shade, pixels, at, x, y);
                }
            }
        }

        Assert.Equal(InteriorPixels, interior);
        Assert.Equal(ExteriorPixels, exterior);
    }

    // Pixel p covers [p, p + 1); its 3 x 3 neighborhood [p - 1, p + 2).
    private static bool NeighborhoodInside(int pixel)
    {
        return pixel - 1 >= WindowLow && pixel + 2 <= WindowHigh;
    }

    private static bool NeighborhoodOutside(int pixel)
    {
        return pixel + 2 <= WindowLow || pixel - 1 >= WindowHigh;
    }

    private static void AssertShade(float expected, float[] pixels, int at, int x, int y)
    {
        for (var channel = 0; channel < 3; channel++)
        {
            Assert.True(Math.Abs(pixels[at + channel] - expected) <= ColorTolerance,
                $"pixel ({x}, {y}) channel {channel} is {pixels[at + channel]}, not {expected}");
        }
    }
}
