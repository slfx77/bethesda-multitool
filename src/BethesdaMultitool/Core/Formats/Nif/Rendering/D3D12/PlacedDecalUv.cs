using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Materials;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>Where the picture of a placed decal is in its textures.</summary>
/// <param name="Surface">The scale (X, Y) and offset (Z, W) that give the place in the color and bump textures.</param>
/// <param name="Opacity">The same for the opacity texture.</param>
/// <param name="OpacityClamps">Whether the opacity texture's edge goes on outside of it. Otherwise it repeats.</param>
internal sealed record PlacedDecalUv(Vector4 Surface, Vector4 Opacity, bool OpacityClamps)
{
    /// <summary>The places that a Starfield material gives.</summary>
    /// <param name="material">The material.</param>
    internal static PlacedDecalUv Of(StarfieldDecalMaterial material)
    {
        return new PlacedDecalUv(
            Of(material.SurfaceUv),
            Of(material.OpacityUv),
            material.OpacityUv.AddressMode != StarfieldMaterialTextureAddressMode.Wrap);
    }

    /// <summary>One quarter of a texture.</summary>
    /// <param name="quarter">1 top left, 2 top right, 3 bottom left, 4 bottom right, or 0 for the whole texture.</param>
    internal static Vector4 OfQuarter(int quarter)
    {
        return quarter == 0
            ? new Vector4(1f, 1f, 0f, 0f)
            : new Vector4(0.5f, 0.5f, ((quarter - 1) & 1) * 0.5f, ((quarter - 1) >> 1) * 0.5f);
    }

    private static Vector4 Of(StarfieldMaterialUvStream stream)
    {
        return new Vector4(stream.Scale, stream.Offset.X, stream.Offset.Y);
    }
}
