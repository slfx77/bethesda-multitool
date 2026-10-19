using System.Numerics;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>A material's color and lighting coefficients as the GE reads them (a world or a clump material).</summary>
/// <param name="Red">The red byte.</param>
/// <param name="Green">The green byte.</param>
/// <param name="Blue">The blue byte.</param>
/// <param name="Alpha">The alpha byte.</param>
/// <param name="Ambient">The ambient coefficient.</param>
/// <param name="Diffuse">The diffuse coefficient.</param>
internal readonly record struct OblivionPspMaterialColor(byte Red, byte Green, byte Blue, byte Alpha, float Ambient,
    float Diffuse)
{
    /// <summary>The color over 255.</summary>
    public Vector4 Color => new(Red / 255f, Green / 255f, Blue / 255f, Alpha / 255f);

    /// <summary>A world material's color and coefficients.</summary>
    /// <param name="material">The material.</param>
    /// <returns>The color.</returns>
    public static OblivionPspMaterialColor Of(RwWorldMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);
        return new OblivionPspMaterialColor(material.Red, material.Green, material.Blue, material.Alpha, material.Ambient,
            material.Diffuse);
    }

    /// <summary>A clump material's color (the RGBA bytes at +4 of its STRUCT) and coefficients.</summary>
    /// <param name="material">The material.</param>
    /// <returns>The color.</returns>
    public static OblivionPspMaterialColor Of(RwClumpMaterial material)
    {
        ArgumentNullException.ThrowIfNull(material);
        var rgba = material.ColorRgba;
        return new OblivionPspMaterialColor((byte)(rgba & 0xFF), (byte)((rgba >> 8) & 0xFF), (byte)((rgba >> 16) & 0xFF),
            (byte)(rgba >> 24), material.Ambient, material.Diffuse);
    }
}

/// <summary>
///     The color the PSP GE gives one vertex of an Oblivion PSP world sector drawn with one material: the lighting output
///     the game's immediate world path sets up, baked into the vertex color, in the GE's 8-bit gamma domain. Placed
///     atomics draw through the same render callback 0x1EAB08 and header 0x1EB004, so <see cref="Shade" /> serves them too,
///     with the GEOMETRY's flags.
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
        var prelit = (worldFlags & RwWorldFlags.Prelit) != 0 && sector.Prelit is { } colors
            ? Prelit(colors, vertex)
            : (Vector4?)null;
        Vector3? normal = (worldFlags & RwWorldFlags.Normals) != 0 && sector.Normals is { } normals
            ? Unit(normals[vertex])
            : null;
        return Shade(worldFlags, prelit, normal, sector.Positions[vertex], OblivionPspMaterialColor.Of(material),
            lights.Ambient, lighting.IsLit, lighting.HardwareLights);
    }

    /// <summary>
    ///     The GE color of one vertex from its inputs (see the type remarks), RGBA in [0, 1], 8-bit gamma domain: the one
    ///     arithmetic of world sectors (world flags) and placed atomics (GEOMETRY flags: the atomic node passes
    ///     <c>[geometry+8]</c> as the render flags, 0x1F20C0, so CMAT is the geometry's prelit bit 0x08 and MOD its 0x40).
    /// </summary>
    /// <param name="flags">The world or geometry flags (0x40 modulates by the material color).</param>
    /// <param name="prelit">The vertex's prelit color over 255, or null when the flags carry none.</param>
    /// <param name="normal">The vertex's unit normal in the lights' space, or null (then no diffuse terms).</param>
    /// <param name="position">The vertex position in the lights' space.</param>
    /// <param name="material">The material's color and coefficients.</param>
    /// <param name="ambient">The accumulated ambient.</param>
    /// <param name="isLit">Whether the lighting is on (the lit branch).</param>
    /// <param name="hardwareLights">The hardware lights.</param>
    /// <returns>The color.</returns>
    public static Vector4 Shade(uint flags, Vector4? prelit, Vector3? normal, Vector3 position,
        OblivionPspMaterialColor material, Vector3 ambient, bool isLit, IReadOnlyList<OblivionPspLight> hardwareLights)
    {
        ArgumentNullException.ThrowIfNull(hardwareLights);
        var modulate = (flags & RwWorldFlags.ModulateMaterialColor) != 0;
        var color = material.Color;
        var vertexColor = prelit ?? Vector4.One;
        if (!isLit)
        {
            return color * vertexColor;
        }

        var factor = modulate ? new Vector3(color.X, color.Y, color.Z) : Vector3.One;
        var emission = TruncatedBytes(255f * (material.Ambient * ambient * factor));
        var diffuse = TruncatedBytes(255f * (material.Diffuse * factor));
        var rgb = (prelit is null ? Vector3.Zero : new Vector3(vertexColor.X, vertexColor.Y, vertexColor.Z)) + emission;
        if (normal is { } unit)
        {
            foreach (var light in hardwareLights)
            {
                rgb += diffuse * light.Color * Lambert(light, unit, position);
            }
        }

        var alpha = (modulate ? color.W : 1f) * (prelit is null ? 1f : vertexColor.W);
        return new Vector4(Vector3.Min(rgb, Vector3.One), alpha);
    }

    /// <summary>A vertex's prelit color over 255 from RGBA bytes, four a vertex.</summary>
    /// <param name="colors">The prelit array.</param>
    /// <param name="vertex">The vertex.</param>
    /// <returns>The color.</returns>
    public static Vector4 Prelit(byte[] colors, int vertex)
    {
        ArgumentNullException.ThrowIfNull(colors);
        return new Vector4(colors[vertex * 4] / 255f, colors[vertex * 4 + 1] / 255f, colors[vertex * 4 + 2] / 255f,
            colors[vertex * 4 + 3] / 255f);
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
