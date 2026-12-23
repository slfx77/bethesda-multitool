using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Vegetation;
using Slfx77.Multitool.WinUI.Direct3D12.Shaders;
using Vortice.Direct3D;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Abstractions;

/// <summary>
///     A per-game vertex+pixel shader pair, returned by a subject's <c>ForGame</c> registry
///     (<see cref="GrassShaderProfile" /> is pair #1).
///     <para>
///         <c>default</c> (<see cref="Enabled" /> = false) means "use the shared path". The fallback
///         is STRUCTURAL rather than a branch at any call site: disabled simply means the existing
///         shared shaders are used, so no draw path needs to know a per-game shader might exist.
///     </para>
///     <para>
///         Water deliberately does NOT use this type — it has no shared-path fallback to degrade to;
///         <c>WaterProfile.PixelShaderFile</c> is its per-game seam.
///     </para>
/// </summary>
/// <param name="Enabled">Whether a recovered per-game shader pair exists.</param>
/// <param name="VertexShaderName">Embedded vertex shader file name.</param>
/// <param name="PixelShaderName">Embedded pixel shader file name.</param>
internal readonly record struct GameShaderPair(
    bool Enabled,
    string? VertexShaderName,
    string? PixelShaderName)
{
    /// <summary>Gets both stages' programs.</summary>
    /// <param name="vertexMacros">Definitions selecting the vertex-stage permutation, or null for none.</param>
    /// <param name="pixelMacros">Definitions selecting the pixel-stage permutation, or null for none.</param>
    /// <returns>Read-only bytecode, or null for a disabled pair, which means the shared shaders.</returns>
    /// <exception cref="ShaderPackException">A program is not listed, or the shader pack is unusable.</exception>
    internal (ReadOnlyMemory<byte> Vs, ReadOnlyMemory<byte> Ps)? GetPrograms(ShaderMacro[]? vertexMacros = null,
        ShaderMacro[]? pixelMacros = null)
    {
        return Enabled
            ? (BethesdaShaders.Get(VertexShaderName!, "main", vertexMacros ?? []),
                BethesdaShaders.Get(PixelShaderName!, "main", pixelMacros ?? []))
            : null;
    }
}
