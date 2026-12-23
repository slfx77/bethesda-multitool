// SPDX-License-Identifier: 0BSD

using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Vortice.Direct3D;
using Xunit;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>Compiles a test's own HLSL, whose includes resolve to BMT's embedded headers.</summary>
/// <remarks>BMT's own programs come from the shader pack beside the tests (<see cref="BethesdaShaders" />).</remarks>
internal static class ShaderProbeCompiler
{
    /// <summary>Compiles one probe with the compiler and flags of BMT's shader model 5.1 programs.</summary>
    /// <param name="source">The probe's text.</param>
    /// <param name="name">The name that diagnostics use.</param>
    /// <param name="entryPoint">The entry point.</param>
    /// <param name="profile">The compiler profile, such as <c>cs_5_1</c>.</param>
    /// <param name="definitions">Preprocessor definitions.</param>
    /// <returns>The bytecode.</returns>
    internal static byte[] Compile(string source, string name, string entryPoint, string profile,
        params ShaderMacro[] definitions)
    {
        return ShaderCompiler.CompileSource(new ShaderSource(name, source), entryPoint, profile,
            new EmbeddedShaderSourceProvider(), definitions, cancellationToken: TestContext.Current.CancellationToken);
    }
}
