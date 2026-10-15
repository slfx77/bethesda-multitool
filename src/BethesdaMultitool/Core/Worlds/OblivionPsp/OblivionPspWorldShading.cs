using System.Numerics;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     The color the PSP GE gives one vertex of an Oblivion PSP world sector drawn with one material: the lighting output
///     the game's immediate world path sets up, baked into the vertex color, in the GE's 8-bit gamma domain.
/// </summary>
/// <remarks>
///     <para>
///         <b>Registers</b> (read, 2007-1-31; materials verifier REPORT.md section 3.1, rows 7, 8, 21, 23 and 24 CONFIRMED):
///         per object AMC black, ALC white, no specular and CMAT = world flags bit 3, so on a prelit world (0x08) the vertex
///         color (a verbatim copy of the prelit RGBA) is the ambient material. Per mesh, the unlit branch sets ALC to the
///         material color, ALA to its alpha, EMC 0, AMC white and AMA 0xFF with no light on; the lit branch sets
///         EMC = trunc(255 x ambient coefficient x A [x material RGB when the world modulates, 0x40]),
///         DMC = trunc(255 x diffuse coefficient [x material RGB with 0x40]) and ALA = 255 x [material alpha with 0x40].
///         Every live AMA writer stores 0xFF (verifier section 5.3). The GE arithmetic on those registers is public GE
///         semantics (inferred, section 4 item 8):
///     </para>
///     <code>
///     unlit sector:  rgb = M.rgb x P.rgb                 a = M.a x P.a        (P = prelit, or 1 on a greybox world)
///     lit sector:    rgb = min(1, Pp + EMC + sum of DMC x light x lambert)
///                    a   = (M.a with 0x40, else 1) x (P.a on a prelit world, else 1)
///     </code>
///     <para>
///         with Pp the prelit RGB on a prelit world and 0 on a greybox world (no CMAT: the ambient material is black), M the
///         material color over 255. A directional light's lambert is max(0, N . L), L the light frame's at row negated and
///         normalized; a point light's is max(0, N . (p - v) / d) / (1 + 5 d^2 / r^2) (attenuation k0 1, k1 0, k2 5 / r^2 as
///         the light plugin's constructor sets them; the setters have no caller). N is the stored normal over 127,
///         normalized; a world without normals (0x10) gets only Pp + EMC. Spot and soft-spot lights are not shaded (none in
///         retail; their GE setup was not read).
///     </para>
///     <para>
///         <b>Exactness.</b> EMC and DMC are truncated to bytes in float32 as the VFPU code does (for a white material EMC
///         is min(255, the ambient bytes), Rhalta_2's 30), so a lit sector with only an ambient light (every lit prelit zone
///         of 2007-1-31) bakes exact bytes; the unlit product, the lit sum and its clamp, the attenuation, the light vector's
///         normalization and the GE's rounding are inferred, and the diffuse terms are not quantized.
///     </para>
/// </remarks>
internal static class OblivionPspWorldShading
{
    /// <summary>The attenuation's quadratic numerator: k2 = 5 / r^2.</summary>
    public const float QuadraticAttenuation = 5f;

    /// <summary>The GE color of one vertex (see the type remarks), RGBA in [0, 1], 8-bit gamma domain.</summary>
    /// <param name="worldFlags">The world flags.</param>
    /// <param name="sector">The sector.</param>
    /// <param name="vertex">The vertex index in the sector.</param>
    /// <param name="material">The triangle's material.</param>
    /// <param name="lights">The zone's lights.</param>
    /// <param name="lighting">The sector's lighting.</param>
    /// <returns>The color.</returns>
    public static Vector4 VertexColor(uint worldFlags, RwWorldSector sector, int vertex, RwWorldMaterial material,
        OblivionPspWorldLights lights, OblivionPspSectorLighting lighting)
    {
        ArgumentNullException.ThrowIfNull(sector);
        ArgumentNullException.ThrowIfNull(material);
        ArgumentNullException.ThrowIfNull(lights);
        ArgumentNullException.ThrowIfNull(lighting);
        var prelit = (worldFlags & RwWorldFlags.Prelit) != 0 ? sector.Prelit : null;
        var modulate = (worldFlags & RwWorldFlags.ModulateMaterialColor) != 0;
        var color = new Vector4(material.Red / 255f, material.Green / 255f, material.Blue / 255f,
            material.Alpha / 255f);
        var vertexColor = prelit is null
            ? Vector4.One
            : new Vector4(prelit[vertex * 4] / 255f, prelit[vertex * 4 + 1] / 255f, prelit[vertex * 4 + 2] / 255f,
                prelit[vertex * 4 + 3] / 255f);
        if (!lighting.IsLit)
        {
            return color * vertexColor;
        }

        var factor = modulate ? new Vector3(color.X, color.Y, color.Z) : Vector3.One;
        var emission = TruncatedBytes(255f * (material.Ambient * lights.Ambient * factor));
        var diffuse = TruncatedBytes(255f * (material.Diffuse * factor));
        var rgb = (prelit is null ? Vector3.Zero : new Vector3(vertexColor.X, vertexColor.Y, vertexColor.Z)) + emission;
        if ((worldFlags & RwWorldFlags.Normals) != 0 && sector.Normals is { } normals &&
            Unit(normals[vertex]) is { } normal)
        {
            foreach (var light in lighting.HardwareLights)
            {
                rgb += diffuse * light.Color * Lambert(light, normal, sector.Positions[vertex]);
            }
        }

        var alpha = (modulate ? color.W : 1f) * (prelit is null ? 1f : vertexColor.W);
        return new Vector4(Vector3.Min(rgb, Vector3.One), alpha);
    }

    /// <summary>A hardware light's lambert term at a vertex (see the type remarks); 0 for an unshaded type.</summary>
    /// <param name="light">The light.</param>
    /// <param name="normal">The unit normal.</param>
    /// <param name="position">The vertex position.</param>
    /// <returns>The term.</returns>
    public static float Lambert(OblivionPspLight light, Vector3 normal, Vector3 position)
    {
        ArgumentNullException.ThrowIfNull(light);
        switch (light.RenderWareType)
        {
            case OblivionPspLight.Directional:
                return Unit(-light.At) is { } toLight ? MathF.Max(0f, Vector3.Dot(normal, toLight)) : 0f;
            case OblivionPspLight.Point:
            {
                var offset = light.Position - position;
                var distance = offset.Length();
                if (distance <= 0f || !float.IsFinite(distance))
                {
                    return 0f;
                }

                var attenuation = 1f / (1f + QuadraticAttenuation * distance * distance / (light.Radius * light.Radius));
                return MathF.Max(0f, Vector3.Dot(normal, offset / distance)) * attenuation;
            }
            default:
                return 0f;
        }
    }

    /// <summary>A vector scaled to unit length, or null when it has none.</summary>
    /// <param name="value">The vector.</param>
    /// <returns>The unit vector, or null.</returns>
    public static Vector3? Unit(Vector3 value)
    {
        var length = value.Length();
        return length > 1e-6f && float.IsFinite(length) ? value / length : null;
    }

    /// <summary>The linear value of an 8-bit-domain component in [0, 1] (the sRGB transfer function).</summary>
    /// <param name="value">The component.</param>
    /// <returns>The linear value.</returns>
    public static float SrgbToLinear(float value)
    {
        var c = (double)Math.Clamp(value, 0f, 1f);
        return (float)(c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4));
    }

    /// <summary>A baked GE color in the document's linear RGB with its alpha.</summary>
    /// <param name="color">The GE color.</param>
    /// <returns>The vertex color.</returns>
    public static Vector4 Linear(Vector4 color)
    {
        return new Vector4(SrgbToLinear(color.X), SrgbToLinear(color.Y), SrgbToLinear(color.Z), color.W);
    }

    /// <summary>A register's bytes, truncated as the VFPU code does, back over 255 (each component divided alone).</summary>
    private static Vector3 TruncatedBytes(Vector3 value)
    {
        return new Vector3(MathF.Truncate(value.X) / 255f, MathF.Truncate(value.Y) / 255f,
            MathF.Truncate(value.Z) / 255f);
    }
}
