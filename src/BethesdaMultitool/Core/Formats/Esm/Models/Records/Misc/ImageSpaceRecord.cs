using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

/// <summary>
///     Image Space (IMGS) record. Defines the post-processing parameters (HDR, cinematic
///     color grading, tint, depth of field) applied to a cell or worldspace. Cells reference
///     an IMGS FormID via XCIM; missing the encoder means proto-only IMGS records are
///     stripped and any cell that references them falls back to the engine default — a
///     render-mismatch crash on cell entry for proto-only worldspaces.
/// </summary>
public record ImageSpaceRecord : IReflectedEsmModel
{
    public uint FormId { get; init; }

    public string? EditorId { get; init; }

    /// <summary>
    ///     Classic FO3/FNV HDR parameters. Modern 36-byte HNAM records are deliberately not projected
    ///     through this ordinal contract; use <see cref="ModernHdr" /> for Skyrim/FO4-family records.
    /// </summary>
    public ImageSpaceHdr? Hdr { get; init; }

    /// <summary>
    ///     Full FO3/FNV packed-DNAM data and its source layout. Its presence is the authoritative
    ///     packed-layout provenance; <see cref="Hdr" />, <see cref="Cinematic" /> and
    ///     <see cref="Tint" /> alone may instead have come from the legacy split compatibility layout.
    ///     Those top-level semantic properties remain authoritative for writing so record-level
    ///     <c>with</c> edits cannot be hidden by this parsed provenance snapshot.
    /// </summary>
    public ImageSpaceClassicData? ClassicDnam { get; init; }

    /// <summary>Semantic Skyrim or FO4-family HNAM/legacy-ENAM data, without ordinal aliasing.</summary>
    public ImageSpaceModernHdr? ModernHdr { get; init; }

    /// <summary>Cinematic color grading (CNAM, 12 bytes / 3 floats). Optional.</summary>
    public ImageSpaceCinematic? Cinematic { get; init; }

    /// <summary>Tint color and amount (TNAM, 16 bytes / 4 floats). Optional.</summary>
    public ImageSpaceTint? Tint { get; init; }

    /// <summary>Depth-of-field parameters (DNAM, variable). Optional.</summary>
    public IReadOnlyList<float>? DepthOfField { get; init; }

    /// <summary>Lossless modern DNAM depth-of-field data. <see cref="DepthOfField" /> is its compatibility projection.</summary>
    public ImageSpaceDepthOfField? DepthOfFieldData { get; init; }

    /// <summary>FO4-family TX00 color-grading LUT path. Retained even when the renderer has no LUT binding.</summary>
    public string? LutTexturePath { get; init; }

    /// <summary>
    ///     Fallout 76 sky-light floats of the IMGS HDR block: float 6 Sunlight Scale (byte 24), float 7 Sky Scale
    ///     (byte 28), float 11 (byte 44, from 48 bytes; ENAM only). Fallout76.exe multiplies its sun by float 6, its
    ///     sky colors by float 7 and every sky-cube texel by float 11 (the ENAM mapping Measured against the engine's
    ///     default slot; the loader not found). Read from ENAM, else from FNAM, HNAM or GNAM, which share the prefix
    ///     in the schema: that mapping and the ENAM-first order are Inferred (schema); the game's loader is unread.
    ///     Null for every other game, and for a Fallout 76 record whose HDR subrecord is shorter than 32 bytes.
    /// </summary>
    public ImageSpaceSkyLighting? Fallout76SkyLighting { get; init; }

    public long Offset { get; init; }

    public bool IsBigEndian { get; init; }
}

/// <summary>
///     Classic IMGS HDR values. DNAM carries fourteen common values plus SkinDimmer in the
///     152-byte layout; old 132/148-byte layouts normalize the omitted SkinDimmer to 1.
///     A split 36-byte compatibility HNAM supplies only the first nine values.
/// </summary>
public record ImageSpaceHdr : IReflectedEsmModel
{
    public float EyeAdaptSpeed { get; init; }
    public float BlurRadius { get; init; }
    public float BlurPasses { get; init; }
    public float EmissiveMult { get; init; }
    public float TargetLum { get; init; }
    public float UpperLumClamp { get; init; }
    public float BrightScale { get; init; }
    public float BrightClamp { get; init; }
    public float LumRampNoTex { get; init; }
    public float LumRampMin { get; init; }
    public float LumRampMax { get; init; }
    public float SunlightDimmer { get; init; }
    public float GrassDimmer { get; init; }
    public float TreeDimmer { get; init; }
    public float SkinDimmer { get; init; }
}

/// <summary>
///     Semantic modern IMGS HDR block. The generated Skyrim and Fallout 4 schemas are authoritative:
///     positions 1/4/5/8 change meaning between the two families. Nullable fields were not present in
///     the legacy packed ENAM layout and therefore remain absent instead of receiving invented defaults.
/// </summary>
public sealed record ImageSpaceModernHdr : IReflectedEsmModel
{
    public ImageSpaceModernFamily Family { get; init; }
    public bool IsLegacyPackedEnam { get; init; }
    public float EyeAdaptSpeed { get; init; }
    public float BloomThreshold { get; init; }
    public float BloomScale { get; init; }
    public float SunlightScale { get; init; }
    public float SkyScale { get; init; }

    // Skyrim semantics.
    public float? BloomBlurRadius { get; init; }
    public float? ReceiveBloomThreshold { get; init; }
    public float? White { get; init; }
    public float? EyeAdaptStrength { get; init; }

    // FO4/FO76 semantics. Packed ENAM has one combined Min/Max value, surfaced in both fields.
    public float? TonemapE { get; init; }
    public float? AutoExposureMax { get; init; }
    public float? AutoExposureMin { get; init; }
    public float? MiddleGray { get; init; }
}

/// <summary>Fallout 76 IMGS floats 6, 7 and 11. SkyEmittanceScale is BMT's name; xEdit lists the float as unknown.</summary>
public sealed record ImageSpaceSkyLighting : IReflectedEsmModel
{
    public float SunlightScale { get; init; }
    public float SkyScale { get; init; }
    public float? SkyEmittanceScale { get; init; }
}

/// <summary>Legacy packed modern ENAM: seven HDR values followed by cinematic and tint values.</summary>
public sealed record ImageSpacePackedData(
    ImageSpaceModernHdr Hdr,
    ImageSpaceCinematic Cinematic,
    ImageSpaceTint Tint) : IReflectedEsmModel;

/// <summary>
///     Modern IMGS DNAM. Bytes 12..13 are authored padding and bytes 14..15 are a U16 sky/blur
///     radius, so treating this payload as a float array loses data. FO4-family records append two
///     vignette floats. RawData preserves any future trailing bytes.
/// </summary>
public sealed record ImageSpaceDepthOfField : IReflectedEsmModel
{
    public float Strength { get; init; }
    public float Distance { get; init; }
    public float Range { get; init; }
    public byte Unused0 { get; init; }
    public byte Unused1 { get; init; }
    public ushort SkyBlurRadius { get; init; }
    public float? VignetteRadius { get; init; }
    public float? VignetteStrength { get; init; }
    public byte[] RawData { get; init; } = [];
}

/// <summary>
///     IMGS cinematic block. Skyrim-style CNAM carries 3 floats (Saturation/Brightness/Contrast);
///     the FO3/FNV DNAM cinematic block additionally authors the contrast pivot ("Avg Lum Value",
///     applied as <c>Contrast·(Brightness·c − pivot) + pivot</c> in the engine's HDR blend-in shader).
/// </summary>
public record ImageSpaceCinematic : IReflectedEsmModel
{
    /// <summary>
    ///     Whether the source layout contains the FO3/FNV terminal flag-bearing dword.
    ///     Classic 148/152-byte DNAM records store it at source offset 144/148 respectively;
    ///     132-byte DNAM and Creation-era CNAM do not. The shipped classic pixel shaders do not
    ///     consume these flags.
    /// </summary>
    public bool HasExplicitFlags { get; init; } = true;

    /// <summary>
    ///     FO3/FNV cinematic enable mask: bit 0 Saturation, bit 1 Contrast, bit 2 Tint,
    ///     bit 3 Brightness. High bits in the source dword are non-semantic and remain preserved in
    ///     <see cref="ImageSpaceClassicData.PostBodyWords" /> rather than projected into this enum.
    ///     Consult <see cref="HasExplicitFlags" /> because Skyrim-style CNAM has no stored mask.
    ///     This is source metadata, not a switch in the recovered shipped classic composite shader.
    /// </summary>
    public ImageSpaceCinematicFlags Flags { get; init; } = ImageSpaceCinematicFlags.All;

    public float Saturation { get; init; }
    public float Brightness { get; init; }
    public float Contrast { get; init; }

    /// <summary>Contrast pivot (FO3/FNV DNAM "Avg Lum Value"; 0.5 = neutral midpoint).</summary>
    public float ContrastAvgLum { get; init; } = 0.5f;
}

[Flags]
public enum ImageSpaceCinematicFlags : byte
{
    None = 0,
    Saturation = 1 << 0,
    Contrast = 1 << 1,
    Tint = 1 << 2,
    Brightness = 1 << 3,
    All = Saturation | Contrast | Tint | Brightness
}

/// <summary>IMGS TNAM payload (16 bytes, 4 LE floats: Amount, Red, Green, Blue).</summary>
public record ImageSpaceTint : IReflectedEsmModel
{
    public float Amount { get; init; }
    public float Red { get; init; }
    public float Green { get; init; }
    public float Blue { get; init; }
}

/// <summary>
///     Semantic projection of one FO3/FNV 132/148/152-byte on-disk IMGS DNAM payload.
///     <para>
///         No reliable authored on-disk fade block has been established. Although the normalized
///         engine parameter storage names four post-body dwords as cinematic fade RGBA, retail DNAM
///         tails contain values inconsistent with an authored float block. They remain opaque here.
///     </para>
///     <para>
///         The source layout is retained as provenance, but writers canonicalize new form-version-15
///         records to 152 bytes. <see cref="PostBodyWords" /> retains the source-endian-decoded opaque
///         dword lanes after the semantic body: one word for a 132-byte source, or five words for a
///         148/152-byte source.
///     </para>
/// </summary>
public sealed record ImageSpaceClassicData : IReflectedEsmModel
{
    public required ImageSpaceClassicDnamLayout SourceLayout { get; init; }

    /// <summary>
    ///     Parse-time semantic snapshots kept with the classic-only auxiliary blocks. The top-level
    ///     <see cref="ImageSpaceRecord.Hdr" />, <see cref="ImageSpaceRecord.Cinematic" /> and
    ///     <see cref="ImageSpaceRecord.Tint" /> properties are authoritative for writing.
    /// </summary>
    public required ImageSpaceHdr Hdr { get; init; }

    public required ImageSpaceClassicBloom Bloom { get; init; }
    public required ImageSpaceClassicGetHit GetHit { get; init; }
    public required ImageSpaceClassicNightEye NightEye { get; init; }
    public required ImageSpaceCinematic Cinematic { get; init; }
    public required ImageSpaceTint Tint { get; init; }

    /// <summary>
    ///     Source-endian-decoded dword lanes after Tint.Amount. Length is one for
    ///     <see cref="ImageSpaceClassicDnamLayout.Dnam132" /> and five for the 148/152-byte layouts.
    ///     In the latter layouts the final word contains cinematic-enable flags in its low nibble.
    /// </summary>
    public required uint[] PostBodyWords { get; init; }
}

/// <summary>Exact packed-DNAM byte layout found in the source FO3/FNV record.</summary>
public enum ImageSpaceClassicDnamLayout
{
    Dnam132 = 132,
    Dnam148 = 148,
    Dnam152 = 152
}

/// <summary>Classic packed-DNAM Bloom block (three floats).</summary>
public sealed record ImageSpaceClassicBloom(
    float BlurRadius,
    float AlphaAddInterior,
    float AlphaAddExterior) : IReflectedEsmModel;

/// <summary>Classic packed-DNAM Get Hit block (three floats).</summary>
public sealed record ImageSpaceClassicGetHit(
    float BlurRadius,
    float BlurDampingConstant,
    float DampingConstant) : IReflectedEsmModel;

/// <summary>Classic packed-DNAM Night Eye block (RGB plus brightness).</summary>
public sealed record ImageSpaceClassicNightEye(
    float Red,
    float Green,
    float Blue,
    float Brightness) : IReflectedEsmModel;
