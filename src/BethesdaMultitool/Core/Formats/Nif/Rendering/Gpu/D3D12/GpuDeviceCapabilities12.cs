using System.Globalization;
using Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;

/// <summary>
///     Reads what a created device reports beyond its feature level: the highest shader model, the resource binding
///     tier, wave operations with their lane counts, and the mesh-shader tier. Renderer design v3, R0 instrument 1:
///     <see cref="GpuDevice12" /> logs it once at creation so the owner's machines show what they support before the
///     first port; nothing reads it back and no behaviour depends on it.
/// </summary>
internal static class GpuDeviceCapabilities12
{
    /// <summary>Shader models from the newest this binding names down to the renderer's 5.1.</summary>
    private static readonly ShaderModel[] ShaderModelsNewestFirst =
    [
        ShaderModel.Model6_9, ShaderModel.Model6_8, ShaderModel.Model6_7, ShaderModel.Model6_6,
        ShaderModel.Model6_5, ShaderModel.Model6_4, ShaderModel.Model6_3, ShaderModel.Model6_2,
        ShaderModel.Model6_1, ShaderModel.Model6_0, ShaderModel.Model5_1
    ];

    /// <summary>Describes the device in one line of <c>name=value</c> pairs.</summary>
    /// <param name="device">The created device.</param>
    /// <returns>For example <c>shaderModel=6.7 bindingTier=Tier3 waveOps=True waveLanes=32-32 meshShaderTier=Tier1</c>.</returns>
    internal static string Describe(ID3D12Device device)
    {
        var options = default(FeatureDataD3D12Options);
        var options1 = default(FeatureDataD3D12Options1);
        var options7 = default(FeatureDataD3D12Options7);
        var binding = device.CheckFeatureSupport(Feature.Options, ref options)
            ? options.ResourceBindingTier.ToString()
            : "unknown";
        var wave = device.CheckFeatureSupport(Feature.Options1, ref options1)
            ? string.Create(CultureInfo.InvariantCulture,
                $"waveOps={options1.WaveOps} waveLanes={options1.WaveLaneCountMin}-{options1.WaveLaneCountMax}")
            : "waveOps=unknown waveLanes=unknown";
        // Options7 is unknown to runtimes older than Windows 10 2004; the query then fails without harm.
        var mesh = device.CheckFeatureSupport(Feature.Options7, ref options7)
            ? options7.MeshShaderTier.ToString()
            : "unknown";
        return $"shaderModel={HighestShaderModel(device)} bindingTier={binding} {wave} meshShaderTier={mesh}";
    }

    /// <summary>
    ///     Asks for each shader model from the newest down: a runtime that does not know the asked model refuses the
    ///     query instead of lowering it, so the first accepted answer is the device's highest.
    /// </summary>
    private static string HighestShaderModel(ID3D12Device device)
    {
        foreach (var asked in ShaderModelsNewestFirst)
        {
            var data = new FeatureDataShaderModel { HighestShaderModel = asked };
            if (device.CheckFeatureSupport(Feature.ShaderModel, ref data))
            {
                var value = (int)data.HighestShaderModel;
                return string.Create(CultureInfo.InvariantCulture, $"{value >> 4}.{value & 0xF}");
            }
        }

        return "unknown";
    }
}
