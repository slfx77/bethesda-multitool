using System.Numerics;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>
///     How a program that multiplies one texture by one vertex color draws a triangle group of a <c>B3D</c> model: the
///     pass, whose alpha it reads, and where the doubling of a <c>_2X</c> shader goes.
/// </summary>
/// <remarks>
///     ⚑ Such a program has no doubling, and neither a stored color nor a stored texel passes 1. The double goes where
///     it is not clamped away: into the vertex colors while none passes half, else into the texture by twice the
///     group's brightest channel, with the colors divided by that channel. Against the game's own product over the
///     retail models that is wrong by 0.008 of full scale on average, where clamping the doubled texture is wrong by
///     0.178 (VB-MODEL-PREVIEW oracle/bright.py). A <c>BASE_LM</c> row's second doubling belongs to its light map,
///     which no model holds: it is left out with the map.
/// </remarks>
/// <param name="Shader">What the group's shader name says.</param>
/// <param name="Blended">Whether the group is mixed with what lies behind it.</param>
/// <param name="Additive">Whether a blended group adds its light instead of covering (<c>ADD</c>).</param>
/// <param name="TextureGain">What the texture's colors are multiplied by.</param>
/// <param name="ColorScale">What the vertex colors are multiplied by.</param>
internal readonly record struct VanBurenModelSurface(
    VanBurenShader Shader,
    bool Blended,
    bool Additive,
    float TextureGain,
    float ColorScale)
{
    /// <summary>
    ///     Whether a pixel is drawn or left out by its alpha (<see cref="VanBurenShader.OpaqueAlphaReference" />).
    /// </summary>
    public bool Tested => Shader.AlphaTested && !Blended;

    /// <summary>Whether the texture's alpha counts; if not, the texture is bound without it.</summary>
    public bool ReadsTextureAlpha => (Blended || Tested) &&
                                     Shader.Alpha is VanBurenAlphaSource.Texture or VanBurenAlphaSource.Product;

    /// <summary>Whether the vertex color's alpha counts; if not, it is written as 1.</summary>
    public bool ReadsVertexAlpha => (Blended || Tested) &&
                                    Shader.Alpha is VanBurenAlphaSource.Vertex or VanBurenAlphaSource.Product;

    /// <summary>The surface of one group.</summary>
    /// <param name="mesh">The mesh it belongs to.</param>
    /// <param name="group">The group.</param>
    /// <param name="textured">Whether its picture was found; without one the doubling stays in the colors.</param>
    public static VanBurenModelSurface Of(VanBurenB3DMesh mesh, VanBurenB3DGroup group, bool textured)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(group);
        var shader = VanBurenShader.Of(group.Shader);
        var scale = MathF.Min(shader.Scale, 2);
        var additive = group.BlendState.Equals("ADD", StringComparison.OrdinalIgnoreCase);
        var blended = additive || group.BlendState.Equals("ALPHABLEND", StringComparison.OrdinalIgnoreCase);
        var brightest = group.Indices.Length == 0 ? 0 : group.Indices.Max(at => Brightest(mesh.Vertices[at].Colour));
        return scale > 1 && textured && brightest > 0.5f
            ? new VanBurenModelSurface(shader, blended, additive, scale * brightest, 1f / brightest)
            : new VanBurenModelSurface(shader, blended, additive, 1f, scale);
    }

    /// <summary>A vertex color as it is written: scaled, clamped, its alpha kept only where it counts.</summary>
    /// <param name="stored">The stored color.</param>
    public Vector4 Color(Vector4 stored)
    {
        return Vector4.Clamp(new Vector4(stored.AsVector3() * ColorScale, ReadsVertexAlpha ? stored.W : 1f),
            Vector4.Zero, Vector4.One);
    }

    /// <summary>A value from 0 to 1 as a byte, halves away from zero.</summary>
    /// <param name="unit">The value; one outside is clamped.</param>
    public static byte ToByte(float unit)
    {
        return (byte)MathF.Round(Math.Clamp(unit, 0f, 1f) * 255f, MidpointRounding.AwayFromZero);
    }

    private static float Brightest(Vector4 color)
    {
        return MathF.Max(color.X, MathF.Max(color.Y, color.Z));
    }
}
