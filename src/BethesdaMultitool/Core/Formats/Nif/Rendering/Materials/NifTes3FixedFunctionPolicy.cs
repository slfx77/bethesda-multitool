using BethesdaMultitool.Core.Formats.Nif.Parser;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;

/// <summary>
///     The fixed-function render state Morrowind.exe gives a NetImmerse 4.0.0.2 shape, as BMT's legacy renderer draws it
///     (MW-K8; docs/formats/morrowind-fixed-function-20261028.md). Morrowind.exe = the Steam 2026-6-15 build, plain x86
///     PE, base 0x400000.
///     <para>
///         R1, depth (verifier K8-1a CONFIRMED, Read and emulated over 32 cases): SetState 0x6b82a0 sets ZWRITEENABLE
///         from Flags bit 1 and ZFUNC from Flags bit 0: the property's function while it is set (TestFunc 3 =
///         LESSEQUAL at 4.0.0.2, K8-1b's confirmed part), ALWAYS while it is clear; ZENABLE is never written from a
///         property. So a write-off property is <see cref="ZWriteOff" />, and only Flags 0 (ALWAYS with no write) equals
///         a disabled test (<see cref="DepthTestOff" />). The legacy renderer reads them in its transparency stream only
///         (<see cref="Inspection.NifAlphaClassifier" />); its opaque pass keeps writing depth (a stated scope choice).
///     </para>
///     <para>
///         R2, vertex colors (K8-2a CONFIRMED; the rows of K8-2b, a PARTIAL verdict whose emulated rows the verifier
///         confirmed, so a stated approximation): the apply 0x6bb200 takes ambient and diffuse from the material for
///         Vertex Mode 0 (vertex colors ignored) and turns lighting off for Lighting Mode 0 with Vertex Mode 1 (the
///         vertex color shows unlit). A shape with no NiVertexColorProperty keeps BMT's draw, vertex colors as ambient
///         and diffuse, lit: the game attaches its 'worldRoot vertexColorProperty' (2, 1) above every placed reference
///         (design D-1, read by the designer and the design review, not verified: Inferred).
///     </para>
///     <para>
///         R3, specular (K8-3's confirmed rule, a stated approximation): SetState reads specular only from the static
///         default NiSpecularProperty (Flags 0), so no 4.0.0.2 shape draws a highlight (<see cref="Applies" /> sets
///         <see cref="RenderableSubmesh.EngineSpecularOff" />).
///     </para>
/// </summary>
internal static class NifTes3FixedFunctionPolicy
{
    /// <summary>True for a NetImmerse 4.0.0.2 stream, the only version these rules were read for.</summary>
    internal static bool Applies(uint binaryVersion)
    {
        return binaryVersion == NifVersions.NetImmerse4002;
    }

    /// <summary>
    ///     The route an effective NiVertexColorProperty (or none) gives a 4.0.0.2 shape with no shader metadata: the
    ///     legacy emissive source (<see cref="NifLegacyEmissiveSource.VertexColors" /> draws the vertex color unlit with
    ///     a white glow, as the TES4 lighting-mode-0 route does), and whether the vertex RGB and alpha reach the surface.
    ///     (0, 1) ignores both; (1, 0) is the unlit vertex-color route; none, (2, 1) and the pairs no retail shape stores
    ///     ((1, 1), (0, 0), (2, 0)) keep BMT's draw; an out-of-range value keeps it too (no retail case).
    /// </summary>
    internal static (NifLegacyEmissiveSource Source, bool UseRgb, bool UseAlpha) VertexColorRoute(
        NifRenderPropertyReader.VertexColorPropertyInfo? property)
    {
        return property switch
        {
            { SourceVertexMode: 0, LightingMode: 1 } => (NifLegacyEmissiveSource.None, false, false),
            { SourceVertexMode: 1, LightingMode: 0 } => (NifLegacyEmissiveSource.VertexColors, true, true),
            _ => (NifLegacyEmissiveSource.None, true, true)
        };
    }

    /// <summary>True when the property's Flags bit 1 (ZWRITEENABLE) is clear.</summary>
    internal static bool ZWriteOff(ushort flags)
    {
        return (flags & 0x2) == 0;
    }

    /// <summary>
    ///     True when the property compares with ALWAYS and writes nothing (Flags bits 0 and 1 both clear), which draws
    ///     exactly as a disabled depth test. Flags 2 (ALWAYS with the write on) is not: it still writes.
    /// </summary>
    internal static bool DepthTestOff(ushort flags)
    {
        return (flags & 0x3) == 0;
    }
}
