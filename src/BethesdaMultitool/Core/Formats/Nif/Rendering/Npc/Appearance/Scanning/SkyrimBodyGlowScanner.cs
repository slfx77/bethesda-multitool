using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Processing;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;

/// <summary>
///     Reads a Skyrim effect shader (EFSH) as it looks on a person who wears it for good: past the fade at its start, with
///     the last of its three colors. TESV.exe reads the same values in TESEffectShader::ResetEffectShaderData and
///     AnimateEffectShader. The particles of the record are not part of the glow.
/// </summary>
internal static class SkyrimBodyGlowScanner
{
    private const int FlagsOffset = 384;
    private const int ScaleOffset = 388;
    private const uint NoGlow = 0x1;
    private const uint ColorStrip = 0x2;
    private const uint OpacityStrip = 0x4;
    private const uint IgnoreTextureOpacity = 0x40;
    private const uint AroundBody = 0x80;

    /// <summary>The factors of Direct3D 9 (1 to 11) in the numbers of NiAlphaProperty.</summary>
    private static ReadOnlySpan<byte> BlendFactors => [0, 1, 0, 2, 3, 6, 7, 8, 9, 4, 5, 10];

    /// <summary>Reads one record; null for one that only has particles, and for the few with an old, shorter layout.</summary>
    internal static BethesdaBodyGlow? Read(byte[] esmData, bool bigEndian, AnalyzerRecordInfo record)
    {
        if (NpcRecordDataReader.ReadRecordData(esmData, bigEndian, record) is not { } body)
        {
            return null;
        }

        byte[]? values = null;
        string? texture = null;
        string? strip = null;
        foreach (var field in EsmRecordParser.ParseSubrecords(body, bigEndian))
        {
            switch (field.Signature)
            {
                case "DATA":
                    values = field.Data;
                    break;
                case "ICON":
                    texture = TexturePath(field);
                    break;
                case "NAM8":
                    strip = TexturePath(field);
                    break;
            }
        }

        return values is { Length: > ScaleOffset } ? Read(new Values(values, bigEndian), texture, strip) : null;
    }

    private static BethesdaBodyGlow? Read(Values data, string? texture, string? strip)
    {
        var flags = data.Whole(FlagsOffset);
        if ((flags & NoGlow) != 0)
        {
            return null;
        }

        // Three keys of color and strength. With all three at time zero the first one stays.
        var lastTime = Math.Max(Math.Max(data.Number(332), data.Number(336)), data.Number(340));
        var (color, strength) = lastTime > 0f ? (data.Color(316), data.Number(328)) : (data.Color(16), data.Number(320));
        return new BethesdaBodyGlow
        {
            TexturePath = texture,
            StripPath = strip,
            ColorFromStrip = strip is not null && (flags & ColorStrip) != 0,
            OpacityFromStrip = strip is not null && (flags & OpacityStrip) != 0,
            WrapsAroundBody = (flags & AroundBody) != 0,
            IgnoresTextureOpacity = (flags & IgnoreTextureOpacity) != 0,
            FillColor = color,
            FillStrength = strength,
            FillOpacity = data.Opacity(32),
            EdgeColor = data.Color(56),
            EdgeOpacity = data.Opacity(72),
            EdgePower = data.Number(52),
            TextureSpeed = new Vector2(data.Number(44), data.Number(48)),
            TextureScale = new Vector2(data.Number(ScaleOffset), data.Number(ScaleOffset + 4, 1f)),
            SourceBlend = Blend(data.Whole(4)),
            DestinationBlend = Blend(data.Whole(92))
        };
    }

    private static byte Blend(uint factor) => factor < BlendFactors.Length ? BlendFactors[(int)factor] : BlendFactors[0];

    private static string? TexturePath(AnalyzerSubrecordInfo field)
    {
        if (EsmRecordParser.GetSubrecordString(field) is not { Length: > 0 } path)
        {
            return null;
        }

        return path.StartsWith("textures\\", StringComparison.OrdinalIgnoreCase) ? path : "textures\\" + path;
    }

    private readonly record struct Values(byte[] Data, bool BigEndian)
    {
        internal uint Whole(int offset) => BinaryUtils.ReadUInt32(Data, offset, BigEndian);

        internal float Number(int offset, float missing = 0f) =>
            offset + 4 <= Data.Length ? BinaryUtils.ReadFloat(Data, offset, BigEndian) : missing;

        /// <summary>Red, green and blue in this order of bytes, then one unused byte.</summary>
        internal Vector3 Color(int offset) => new Vector3(Data[offset], Data[offset + 1], Data[offset + 2]) / 255f;

        /// <summary>The lasting opacity and, behind it, the size and the pace of its beat.</summary>
        internal BethesdaGlowOpacity Opacity(int offset) => new(Number(offset), Number(offset + 4), Number(offset + 8));
    }
}
