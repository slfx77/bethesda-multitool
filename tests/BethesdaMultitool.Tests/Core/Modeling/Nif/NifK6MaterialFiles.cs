using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Hand-laid Fallout 4 material files (version 2) for the cut-2 package K6 material tests, written field by field
///     from the BGSM and BGEM v2 layouts, not through BMT's parser: the 63-byte common header (magic, version, tile
///     flags, UV offset and scale, Alpha, the blend enable byte and the two u32 blend functions, the alpha-test
///     threshold and enable bytes, z-write, z-test, SSR and wetness SSR bytes, decal, two-sided, decal-no-fade,
///     non-occluder, refraction, refraction falloff, refraction power, then (version below 10) the environment-mapping
///     enable byte and mask scale, and the greyscale-to-palette byte), the texture paths (u32 length counting the NUL,
///     the bytes, the NUL), then the lighting or effect tail. Every retail Fallout 4 material file tiles under this
///     layout (TestOutput/cut2-k6-fallout4-reader-20261012/receipts/k6-material-census.json, 9,635 of 9,635).
/// </summary>
internal static class NifK6MaterialFiles
{
    /// <summary>The material path the lighting tests name (resolved under materials\).</summary>
    public const string LightingPath = @"materials\k6\shape.bgsm";

    /// <summary>The material path the effect tests name.</summary>
    public const string EffectPath = @"materials\k6\fx.bgem";

    /// <summary>The material file's diffuse path (stored path 0).</summary>
    public const string Diffuse = @"k6\mat_d.dds";

    /// <summary>The material file's normal path (stored path 1).</summary>
    public const string Normal = @"k6\mat_n.dds";

    /// <summary>The material file's smooth/spec path (stored path 2).</summary>
    public const string SmoothSpec = @"k6\mat_s.dds";

    /// <summary>The material file's glow path (stored path 5).</summary>
    public const string Glow = @"k6\mat_g.dds";

    /// <summary>
    ///     A BGSM v2: the common header from <paramref name="header" />, nine texture paths (Diffuse, Normal,
    ///     SmoothSpec, Greyscale, Envmap, Glow, InnerLayer, Wrinkles, Displacement), then the lighting tail:
    ///     EnableEditorAlphaRef, RimLighting, RimPower, BackLightPower, SubsurfaceLighting, SubsurfaceLightingRolloff
    ///     (15 bytes), SpecularEnabled, Specular Color, Specular Mult, Smoothness, FresnelPower, the six wetness
    ///     floats, the root material string, AnisoLighting, EmitEnabled, Emittance Color (stored only when EmitEnabled
    ///     is set), Emittance Mult, eight flag bytes (ModelSpaceNormals, then ExternalEmittance through
    ///     AssumeShadowmask), Glowmap (45 bytes before the end), the environment-window and eye bytes, Hair, Hair Tint
    ///     Color, Tree, Facegen, SkinTint, Tessellate, five tessellation floats, Grayscale to Palette Scale (5 bytes
    ///     before the end) and SkewSpecularAlpha.
    /// </summary>
    public static byte[] Bgsm(NifK6MaterialHeader header, string[]? textures = null, bool specular = true,
        (float R, float G, float B) specularColor = default, float specularMult = 3f, float smoothness = 0.75f,
        bool emit = false, (float R, float G, float B) emitColor = default, float emitMult = 0f, bool glowmap = false,
        bool modelSpace = false, bool facegen = false, bool skinTint = false)
    {
        textures ??= [Diffuse, Normal, SmoothSpec, "", "", "", "", "", ""];
        var bytes = new List<byte>();
        bytes.AddRange(Header(header, "BGSM"u8));
        foreach (var path in textures)
        {
            Text(bytes, path);
        }

        bytes.AddRange(new byte[15]);
        bytes.Add(specular ? (byte)1 : (byte)0);
        Floats(bytes, specularColor.R, specularColor.G, specularColor.B, specularMult, smoothness);
        Floats(bytes, 5f, -1f, -1f, -1f, -1f, -1f, -1f);
        Text(bytes, "");
        bytes.Add(0);
        bytes.Add(emit ? (byte)1 : (byte)0);
        if (emit)
        {
            Floats(bytes, emitColor.R, emitColor.G, emitColor.B);
        }

        Floats(bytes, emitMult);
        bytes.Add(modelSpace ? (byte)1 : (byte)0);
        bytes.AddRange(new byte[7]);
        bytes.Add(glowmap ? (byte)1 : (byte)0);
        bytes.AddRange(new byte[3]);
        Floats(bytes, 1f, 1f, 1f);
        bytes.AddRange([0, facegen ? (byte)1 : (byte)0, skinTint ? (byte)1 : (byte)0, 0]);
        Floats(bytes, 0f, 0f, 0f, 0f, 0f);
        Floats(bytes, 1f);
        bytes.Add(0);
        return [.. bytes];
    }

    /// <summary>
    ///     A BGEM v2: the common header from <paramref name="header" />, five texture paths (Base, Grayscale, Envmap,
    ///     Normal, EnvmapMask), then BloodEnabled, EffectLightingEnabled, FalloffEnabled, FalloffColorEnabled,
    ///     GrayscaleToPaletteAlpha and SoftEnabled (one byte each), Base Color, Base Color Scale, Falloff Start and
    ///     Stop Angle and Opacity, Lighting Influence, Envmap Min LOD (a byte) and Soft Depth.
    /// </summary>
    public static byte[] Bgem(NifK6MaterialHeader header, string[]? textures = null, bool lighting = false,
        bool falloff = true, float[]? baseColor = null, float baseColorScale = 4f, float[]? falloffValues = null)
    {
        textures ??= [@"k6\fxmat_d.dds", "", "", @"k6\fxmat_n.dds", ""];
        var bytes = new List<byte>();
        bytes.AddRange(Header(header, "BGEM"u8));
        foreach (var path in textures)
        {
            Text(bytes, path);
        }

        bytes.Add(0);
        bytes.Add(lighting ? (byte)1 : (byte)0);
        bytes.Add(falloff ? (byte)1 : (byte)0);
        bytes.AddRange(new byte[3]);
        Floats(bytes, baseColor ?? [0.5f, 0.25f, 1f]);
        Floats(bytes, baseColorScale);
        Floats(bytes, falloffValues ?? [0.5f, 0.125f, 0.75f, 0.25f]);
        Floats(bytes, 1f);
        bytes.Add(0);
        Floats(bytes, 100f);
        return [.. bytes];
    }

    /// <summary>The 63-byte common header (see the type remarks).</summary>
    private static byte[] Header(NifK6MaterialHeader header, ReadOnlySpan<byte> magic)
    {
        var bytes = new byte[63];
        magic.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), header.TileFlags);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(12), header.UvOffset.U);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(16), header.UvOffset.V);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(20), header.UvScale.U);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(24), header.UvScale.V);
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(28), header.Alpha);
        bytes[32] = header.Blend ? (byte)1 : (byte)0;
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(33), header.SourceBlend);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(37), header.DestinationBlend);
        bytes[41] = header.TestThreshold;
        bytes[42] = header.Test ? (byte)1 : (byte)0;
        bytes[43] = 1;
        bytes[44] = 1;
        bytes[48] = header.TwoSided ? (byte)1 : (byte)0;
        bytes[57] = header.EnvironmentMapping ? (byte)1 : (byte)0;
        BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(58), header.EnvironmentMaskScale);
        return bytes;
    }

    private static void Text(List<byte> bytes, string text)
    {
        var length = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(length, (uint)text.Length + 1);
        bytes.AddRange(length);
        bytes.AddRange(Encoding.ASCII.GetBytes(text));
        bytes.Add(0);
    }

    private static void Floats(List<byte> bytes, params float[] values)
    {
        var buffer = new byte[4];
        foreach (var value in values)
        {
            BinaryPrimitives.WriteSingleLittleEndian(buffer, value);
            bytes.AddRange(buffer);
        }
    }
}
