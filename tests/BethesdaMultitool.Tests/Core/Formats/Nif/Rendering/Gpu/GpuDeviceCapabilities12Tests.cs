using System.Globalization;
using System.Text.RegularExpressions;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Gpu;

/// <summary>The device capability line logged at creation (renderer design v3, R0 instrument 1).</summary>
[Trait("Category", GpuTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class GpuDeviceCapabilities12Tests
{
    private static readonly Regex CapabilityLine = new(
        @"^shaderModel=(?<major>\d+)\.\d+ bindingTier=Tier[123] waveOps=(True|False) waveLanes=\d+-\d+ meshShaderTier=\w+$");

    /// <summary>WARP answers every query: a shader model of 6.0 or newer, a binding tier, wave lanes and a mesh tier.</summary>
    [Fact]
    public void WarpReportsEveryCapability()
    {
        GpuTestGuard.SkipUnlessEnabled();
        using var gpu = GpuDevice12.Create(adapterPolicy: GpuAdapterPolicy.WarpOnly);
        Assert.NotNull(gpu);

        var line = GpuDeviceCapabilities12.Describe(gpu.Device);

        var match = CapabilityLine.Match(line);
        Assert.True(match.Success, line);
        Assert.True(int.Parse(match.Groups["major"].Value, CultureInfo.InvariantCulture) >= 6, line);
        Assert.DoesNotContain("unknown", line, StringComparison.Ordinal);
    }
}
