using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;

/// <summary>
///     The legacy renderer's Morrowind fixed-function rules (MW-K8 R1 to R3, <see cref="NifTes3FixedFunctionPolicy" />):
///     the vertex-color routes of Morrowind.exe's apply 0x6bb200, the NiZBufferProperty bits of SetState 0x6b82a0 in the
///     transparency stream, and the specular gate.
/// </summary>
public sealed class NifTes3FixedFunctionPolicyTests
{
    /// <summary>
    ///     The route table: no property and (2, 1) keep the draw, (0, 1) ignores the vertex RGB and alpha, (1, 0) is the
    ///     unlit vertex-color route; the pairs no retail shape stores keep the draw. -1 stands for no property.
    /// </summary>
    [Theory]
    [InlineData(-1, -1, false, true, true)]
    [InlineData(0, 1, false, false, false)]
    [InlineData(1, 0, true, true, true)]
    [InlineData(2, 1, false, true, true)]
    [InlineData(1, 1, false, true, true)]
    [InlineData(0, 0, false, true, true)]
    [InlineData(2, 0, false, true, true)]
    [InlineData(3, 1, false, true, true)]
    public void VertexColorRouteFollowsTheApply(int vertexMode, int lightingMode, bool unlitVertexColors, bool rgb,
        bool alpha)
    {
        NifRenderPropertyReader.VertexColorPropertyInfo? property = vertexMode < 0
            ? null
            : new NifRenderPropertyReader.VertexColorPropertyInfo(7, 0, (uint)vertexMode, (uint)lightingMode);
        var route = NifTes3FixedFunctionPolicy.VertexColorRoute(property);
        Assert.Equal(unlitVertexColors ? NifLegacyEmissiveSource.VertexColors : NifLegacyEmissiveSource.None,
            route.Source);
        Assert.Equal(rgb, route.UseRgb);
        Assert.Equal(alpha, route.UseAlpha);
    }

    /// <summary>
    ///     Near miss: the TES4 policy at 4.0.0.2 routes nothing (it is TES4-era only) and at 20.0.0.5 returns None for
    ///     (0, 1), which keeps the vertex colors; routing a Morrowind shape through it would leave (1, 0) lit and (0, 1)
    ///     tinted.
    /// </summary>
    [Fact]
    public void Tes4PolicyIsNotTheMorrowindRoute()
    {
        var unlit = new NifRenderPropertyReader.VertexColorPropertyInfo(7, 0, 1, 0);
        var ignore = new NifRenderPropertyReader.VertexColorPropertyInfo(7, 0, 0, 1);
        Assert.Equal(NifLegacyEmissiveSource.None,
            NifLegacyEmissiveLightingPolicy.Resolve(NifVersions.NetImmerse4002, null, unlit));
        Assert.Equal(NifLegacyEmissiveSource.VertexColors, NifTes3FixedFunctionPolicy.VertexColorRoute(unlit).Source);
        Assert.Equal(NifLegacyEmissiveSource.None,
            NifLegacyEmissiveLightingPolicy.Resolve(NifVersions.Gamebryo20005, null, ignore));
        Assert.False(NifTes3FixedFunctionPolicy.VertexColorRoute(ignore).UseRgb);
    }

    /// <summary>
    ///     ZWRITEENABLE is Flags bit 1; only Flags 0 (ALWAYS, no write) is a disabled test. Near miss: "bit 0 clear is a
    ///     disabled test" would call Flags 2 test-off, though it still writes.
    /// </summary>
    [Theory]
    [InlineData((ushort)0, true, true)]
    [InlineData((ushort)1, true, false)]
    [InlineData((ushort)2, false, false)]
    [InlineData((ushort)3, false, false)]
    public void ZBufferBits(ushort flags, bool writeOff, bool testOff)
    {
        Assert.Equal(writeOff, NifTes3FixedFunctionPolicy.ZWriteOff(flags));
        Assert.Equal(testOff, NifTes3FixedFunctionPolicy.DepthTestOff(flags));
        if (flags == 2)
        {
            // The near miss reads bit 0 clear as test-off; Flags 2 has bit 0 clear and still writes.
            Assert.True((flags & 1) == 0);
            Assert.False(NifTes3FixedFunctionPolicy.DepthTestOff(flags));
        }
    }

    /// <summary>
    ///     A blended, alpha-tested cutout (threshold 128) writes depth under the legacy rule; a Morrowind Flags-1 property
    ///     turns the write off, Flags 3 keeps the legacy result, Flags 0 disables the test and Flags 2 does not.
    ///     Control: without the property the classification is the legacy one, unchanged.
    /// </summary>
    [Theory]
    [InlineData(null, false, false)]
    [InlineData((ushort)1, true, false)]
    [InlineData((ushort)3, false, false)]
    [InlineData((ushort)0, true, true)]
    [InlineData((ushort)2, false, false)]
    public void TransparencyStreamTakesTheZBufferBits(ushort? flags, bool engineZWriteOff, bool depthTestOff)
    {
        var state = NifAlphaClassifier.Classify(Cutout(flags), null);
        Assert.True(state.DepthWritingBlend);
        Assert.Equal(engineZWriteOff, state.EngineZWriteOff);
        Assert.Equal(depthTestOff, state.DepthTestOff);
    }

    /// <summary>A plain blend keeps the viewer-safety write-off whatever the property says (Flags 3 included).</summary>
    [Fact]
    public void PlainBlendKeepsTheViewerSafetyWriteOff()
    {
        var submesh = Cutout(3);
        submesh.HasAlphaTest = false;
        Assert.True(NifAlphaClassifier.Classify(submesh, null).EngineZWriteOff);
    }

    /// <summary>
    ///     R3: a Morrowind shape never enters the specular branch. Control: the same submesh with the gate cleared is
    ///     enabled by its specular color and glossiness, so the gate, not the color, decides.
    /// </summary>
    [Fact]
    public void EngineSpecularOffClosesTheSpecularGate()
    {
        var submesh = new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Triangles = [0, 1, 2],
            SpecularColor = (0.5f, 0.5f, 0.5f),
            MaterialGlossiness = 10f,
            EngineSpecularOff = true
        };
        Assert.False(NifSpecularPolicy.IsEnabled(submesh));
        submesh.EngineSpecularOff = false;
        Assert.True(NifSpecularPolicy.IsEnabled(submesh));
    }

    /// <summary>Only the 4.0.0.2 version takes the rules.</summary>
    [Fact]
    public void AppliesToNetImmerse4002Only()
    {
        Assert.True(NifTes3FixedFunctionPolicy.Applies(NifVersions.NetImmerse4002));
        Assert.False(NifTes3FixedFunctionPolicy.Applies(NifVersions.NetImmerse4220));
        Assert.False(NifTes3FixedFunctionPolicy.Applies(NifVersions.Gamebryo20005));
    }

    private static RenderableSubmesh Cutout(ushort? flags)
    {
        return new RenderableSubmesh
        {
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Triangles = [0, 1, 2],
            ShapeName = "Shape",
            HasAlphaBlend = true,
            HasAlphaTest = true,
            AlphaTestThreshold = 128,
            Tes3ZBufferFlags = flags
        };
    }
}
