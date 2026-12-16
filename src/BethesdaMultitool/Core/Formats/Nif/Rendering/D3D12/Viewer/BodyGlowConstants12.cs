using System.Numerics;
using System.Runtime.InteropServices;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;

/// <summary>What body_glow.hlsli asks for. The order of the bits is the same in both files.</summary>
[Flags]
internal enum BodyGlowFlags
{
    None = 0,
    HasTexture = 1,
    ColorFromStrip = 2,
    OpacityFromStrip = 4,
    AroundBody = 8,
    IgnoresTextureOpacity = 16,
    ModelSpaceNormals = 32,
    TestsPartOpacity = 64,
    TakesPartOpacity = 128
}

/// <summary>The constants of one glow over one part; 256 bytes, as body_glow.hlsli reads them.</summary>
[StructLayout(LayoutKind.Sequential, Size = ByteSize)]
internal struct BodyGlowConstants12
{
    internal const int ByteSize = 256;

    public Matrix4x4 World;
    public Vector4 Edge;
    public Vector4 Fill;
    public Vector4 Shape;
    public Vector4 Uv;
    public uint FillTexture;
    public uint Strip;
    public uint NormalMap;
    public uint PartTexture;
    public Vector4 Origin;
    public BodyGlowFlags Flags;

    /// <summary>The values of a glow at a moment; textures and what depends on the part are the caller's.</summary>
    /// <param name="glow">The glow.</param>
    /// <param name="seconds">The time since the person appeared.</param>
    /// <param name="feet">The height of the lowest point of the person.</param>
    /// <param name="height">The height of the person.</param>
    internal static BodyGlowConstants12 At(BethesdaBodyGlow glow, float seconds, float feet, float height)
    {
        ArgumentNullException.ThrowIfNull(glow);
        var offset = glow.TextureSpeed * seconds;
        // With a strip the red of the color is a row of it, and only the result is strengthened.
        var fill = glow.ColorFromStrip ? glow.FillColor : glow.FillColor * glow.FillStrength;
        return new BodyGlowConstants12
        {
            World = Matrix4x4.Identity,
            Edge = new Vector4(glow.EdgeColor, glow.EdgeOpacity.At(seconds)),
            Fill = new Vector4(fill, glow.FillOpacity.At(seconds)),
            Shape = new Vector4(feet, height > 0f ? 1f / height : 0f, glow.EdgePower, glow.FillStrength),
            Uv = new Vector4(offset.X - MathF.Floor(offset.X), offset.Y - MathF.Floor(offset.Y),
                glow.TextureScale.X, glow.TextureScale.Y),
            Flags = (glow.TexturePath is null ? BodyGlowFlags.None : BodyGlowFlags.HasTexture) |
                    (glow.ColorFromStrip ? BodyGlowFlags.ColorFromStrip : BodyGlowFlags.None) |
                    (glow.OpacityFromStrip ? BodyGlowFlags.OpacityFromStrip : BodyGlowFlags.None) |
                    (glow.WrapsAroundBody ? BodyGlowFlags.AroundBody : BodyGlowFlags.None) |
                    (glow.IgnoresTextureOpacity ? BodyGlowFlags.IgnoresTextureOpacity : BodyGlowFlags.None)
        };
    }
}
