using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Hand-laid Fallout 76 material files (version 22, the only version the retail Materials archive ships) for the
///     cut-2 package K7 material tests, written field by field from the BGSM and BGEM layouts, not through BMT's
///     parser: the 60-byte common header (magic, version, tile flags, UV offset and scale, Alpha, the blend enable byte
///     and the two u32 blend functions, the alpha-test threshold and enable bytes, z-write, z-test, SSR and wetness SSR
///     bytes, decal, two-sided, decal-no-fade, non-occluder, refraction, refraction falloff, refraction power, then
///     (version 10 and later) the depth-bias byte, the greyscale-to-palette byte and (version 6 and later) the
///     mask-writes byte), the texture paths (u32 length counting the NUL, the bytes, the NUL), then the lighting or
///     effect tail. Every retail Fallout 76 material file tiles under this layout
///     (TestOutput/cut2-k7-fallout76-reader-20261012/receipts/k7-material-census.json).
/// </summary>
internal static class NifK7MaterialFiles
{
    /// <summary>The material path the lighting tests name (resolved under materials\).</summary>
    public const string LightingPath = @"materials\k7\shape.bgsm";

    /// <summary>The material path the effect tests name.</summary>
    public const string EffectPath = @"materials\k7\fx.bgem";

    /// <summary>The material file's diffuse path (stored path 0).</summary>
    public const string Diffuse = @"k7\mat_d.dds";

    /// <summary>The material file's normal path (stored path 1).</summary>
    public const string Normal = @"k7\mat_n.dds";

    /// <summary>The material file's glow path (stored path 4).</summary>
    public const string Glow = @"k7\mat_g.dds";

    /// <summary>The material file's reflectance path (stored path 6, "Specular" in the community layout).</summary>
    public const string Reflectance = @"k7\mat_r.dds";

    /// <summary>The material file's lighting path (stored path 7).</summary>
    public const string Lighting = @"k7\mat_l.dds";

    /// <summary>
    ///     A BGSM v22: the common header from <paramref name="header" />, ten texture paths (Diffuse, Normal, SmoothSpec,
    ///     Greyscale, Glow, Wrinkles, Specular, Lighting, Flow, DistanceFieldAlpha), then the lighting tail:
    ///     EnableEditorAlphaRef, the translucency block (three bytes, a color, two floats), SpecularEnabled, Specular
    ///     Color, Specular Mult, Smoothness, FresnelPower, the five wetness floats (version 10 and later has no env-map
    ///     wetness scale), PBR, CustomPorosity, PorosityValue, the root material string, AnisoLighting, EmitEnabled,
    ///     Emittance Color (stored only when EmitEnabled is set), Emittance Mult, ModelSpaceNormals, ExternalEmittance,
    ///     LumEmittance, the adaptive-emissive byte and three floats, ReceiveShadows, HideSecret, CastShadows,
    ///     DissolveFade, AssumeShadowmask (version 8 and later stores no BackLighting byte before them), Glowmap (24
    ///     bytes before the end), Hair, Hair Tint Color, Tree, Facegen, SkinTint, Tessellate, Grayscale to Palette Scale
    ///     (6 bytes before the end), SkewSpecularAlpha and Terrain (clear; <see cref="WithTerrain" /> sets it).
    /// </summary>
    public static byte[] Bgsm(NifK6MaterialHeader header, string[]? textures = null, bool specular = true,
        (float R, float G, float B) specularColor = default, float specularMult = 3f, float smoothness = 0.75f,
        bool emit = false, (float R, float G, float B) emitColor = default, float emitMult = 0f, bool glowmap = false,
        bool modelSpace = false)
    {
        textures ??= [Diffuse, Normal, "", "", "", "", Reflectance, Lighting, "", ""];
        var bytes = new List<byte>();
        bytes.AddRange(Header(header, "BGSM"u8));
        foreach (var path in textures)
        {
            Text(bytes, path);
        }

        bytes.Add(0);
        bytes.AddRange(new byte[3]);
        Floats(bytes, 1f, 1f, 1f, 0f, 0f);
        bytes.Add(specular ? (byte)1 : (byte)0);
        Floats(bytes, specularColor.R, specularColor.G, specularColor.B, specularMult, smoothness);
        Floats(bytes, 5f, -1f, -1f, -1f, -1f, -1f);
        bytes.Add(1);
        bytes.Add(0);
        Floats(bytes, 0f);
        Text(bytes, "");
        bytes.Add(0);
        bytes.Add(emit ? (byte)1 : (byte)0);
        if (emit)
        {
            Floats(bytes, emitColor.R, emitColor.G, emitColor.B);
        }

        Floats(bytes, emitMult);
        bytes.Add(modelSpace ? (byte)1 : (byte)0);
        bytes.Add(0);
        Floats(bytes, 100f);
        bytes.Add(0);
        Floats(bytes, 13.5f, 2f, 3f);
        bytes.AddRange(new byte[5]);
        bytes.Add(glowmap ? (byte)1 : (byte)0);
        bytes.Add(0);
        Floats(bytes, 1f, 1f, 1f);
        bytes.AddRange(new byte[4]);
        Floats(bytes, 1f);
        bytes.Add(0);
        bytes.Add(0);
        return [.. bytes];
    }

    /// <summary>
    ///     A BGEM v22: the common header from <paramref name="header" />, ten texture paths (Base, Grayscale, Envmap,
    ///     Normal, EnvmapMask, Specular, Lighting, Glow, GlassRoughnessScratch, GlassDirtOverlay), the glass byte
    ///     (clear), the environment-mapping byte and mask scale, then BloodEnabled, EffectLightingEnabled,
    ///     FalloffEnabled, FalloffColorEnabled, GrayscaleToPaletteAlpha and SoftEnabled (one byte each), Base Color, Base
    ///     Color Scale, Falloff Start and Stop Angle and Opacity, Lighting Influence, Envmap Min LOD (a byte), Soft Depth,
    ///     Emittance Color, the three adaptive-emissive floats, Glowmap and EffectPbrSpecular.
    /// </summary>
    public static byte[] Bgem(NifK6MaterialHeader header, string[]? textures = null, bool lighting = false,
        bool falloff = true, float[]? baseColor = null, float baseColorScale = 4f, float[]? falloffValues = null)
    {
        textures ??= [@"k7\fxmat_d.dds", "", "", @"k7\fxmat_n.dds", "", "", "", "", "", ""];
        var bytes = new List<byte>();
        bytes.AddRange(Header(header, "BGEM"u8));
        foreach (var path in textures)
        {
            Text(bytes, path);
        }

        bytes.Add(0);
        bytes.Add(0);
        Floats(bytes, 1f);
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
        Floats(bytes, 0f, 0f, 0f);
        Floats(bytes, 13.5f, 2f, 3f);
        bytes.Add(0);
        bytes.Add(0);
        return [.. bytes];
    }

    /// <summary>
    ///     A copy of a <see cref="Bgsm" /> file made a terrain material: its last byte (Terrain) set and the three terrain
    ///     floats (threshold falloff 0.5, tiling distance 341.33, rotation 0) appended, so its glowmap byte sits 36 bytes
    ///     before the end, as on the 150 retail terrain materials.
    /// </summary>
    public static byte[] WithTerrain(byte[] file)
    {
        var bytes = new List<byte>(file);
        bytes[^1] = 1;
        Floats(bytes, 0.5f, 341.33f, 0f);
        return [.. bytes];
    }

    /// <summary>A copy of a material file with the common header's z-write byte (0x2B) cleared.</summary>
    public static byte[] WithoutDepthWrite(byte[] file)
    {
        var copy = (byte[])file.Clone();
        copy[0x2B] = 0;
        return copy;
    }

    /// <summary>The 60-byte common header (see the type remarks).</summary>
    private static byte[] Header(NifK6MaterialHeader header, ReadOnlySpan<byte> magic)
    {
        var bytes = new byte[60];
        magic.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 22);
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
