namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;

/// <summary>
///     The unlit route Oblivion.exe's fixed-function render state gives a TES4 NiVertexColorProperty in lighting
///     mode 0 (design FIRE-1 D-2); see <see cref="NifLegacyEmissiveLightingPolicy" />.
/// </summary>
internal enum NifLegacyEmissiveSource : byte
{
    /// <summary>Not a TES4 lighting-mode-0 shape: the shader-property emissive rules apply.</summary>
    None = 0,

    /// <summary>Source bits 0 or 2: lighting stays on with no lights and zero ambient, so texture x material emissive.</summary>
    MaterialEmissive = 1,

    /// <summary>Source bits 1 or 3: D3DRS_LIGHTING is off, so texture x vertex RGBA.</summary>
    VertexColors = 2
}
