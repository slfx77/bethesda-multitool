using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Water;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Water;

public sealed class ModernWaterPipelineTests
{
    [Theory]
    [InlineData(false, false, 0x001u)]
    [InlineData(true, false, 0x041u)]
    [InlineData(false, true, 0x101u)]
    [InlineData(true, true, 0x141u)]
    public void SelectorUsesOnlyEmpiricallyRecoveredTechniqueBits(
        bool depthLut,
        bool cubemap,
        uint expected)
    {
        Assert.Equal(expected, (uint)ModernWaterPipeline.SelectTechnique(depthLut, cubemap));
    }

    [Fact]
    public void TelemetryNamesTheStandInPerGame()
    {
        Assert.Equal("fo4-standin", ModernWaterPipeline.TelemetryName(BethesdaGame.Fallout4));
        Assert.Equal("fo76-standin", ModernWaterPipeline.TelemetryName(BethesdaGame.Fallout76));
        Assert.Equal("legacy-standin", ModernWaterPipeline.TelemetryName(BethesdaGame.FalloutNewVegas));
    }

    [Fact]
    public void FrameTailStaysRegisterAligned()
    {
        Assert.Equal(64, Marshal.SizeOf<ModernWaterFrameUniforms>());
        Assert.Equal(16,
            Marshal.OffsetOf<ModernWaterFrameUniforms>(nameof(ModernWaterFrameUniforms.TechniqueId)).ToInt32());
        Assert.Equal(32, Marshal.OffsetOf<ModernWaterFrameUniforms>(nameof(ModernWaterFrameUniforms.Params)).ToInt32());
        Assert.Equal(48,
            Marshal.OffsetOf<ModernWaterFrameUniforms>(nameof(ModernWaterFrameUniforms.LightSilt)).ToInt32());
        Assert.Equal(416u, ModernWaterPipeline.FrameUniformByteSize);
    }

    [Fact]
    public void SelectedPipelineSurvivesSnapshotAndProfilerSerialization()
    {
        var stats = new WorldRenderStats
        {
            WaterPipeline = "fo4-standin",
            WaterTechnique = "FnvWater001Reconstructed-opaque-snapshot-main-scene-depth-approx-1x",
            WaterTelemetryUnavailableReason = "selective-depth-map-approximated-by-main-depth"
        };

        var snapshot = stats.Snapshot();
        var fields = RendererProfilerTrace.StatsFields("water.", snapshot);

        Assert.Equal("fo4-standin", snapshot.WaterPipeline);
        Assert.Equal("fo4-standin", Assert.IsType<string>(fields["water.waterPipeline"]));
        Assert.Equal(stats.WaterTechnique, snapshot.WaterTechnique);
        Assert.Equal(stats.WaterTechnique, Assert.IsType<string>(fields["water.waterTechnique"]));
        Assert.Equal(stats.WaterTelemetryUnavailableReason,
            Assert.IsType<string>(fields["water.waterFallbackReason"]));
    }
}