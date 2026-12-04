using BethesdaMultitool.Core.Imaging;

namespace BethesdaMultitool.Core.Formats.Redguard;

/// <summary>RGB entries RGFX uploads for a selected world and for its startup palette.</summary>
internal static class RedguardFxPalette
{
    internal static bool HasDirectColor(uint key) => (key & 0xffff0000u) == 0xffff0000u;

    // RGFX uses these channel masks for forced direct-color faces even in indexed mode.
    internal static (byte Red, byte Green, byte Blue) DirectColor(uint key) =>
        ((byte)((key & 0x8f00u) >> 8), (byte)((key & 0x07c0u) >> 3), (byte)((key & 0x003eu) << 2));

    internal static int ColorIndex(uint key) => (int)((key >> 8) & 0xff);

    internal static byte[]? DecodeWorldRgb(byte[]? bytes)
    {
        if (bytes is not { Length: Palette.ColFileLength or Palette.RgbByteCount })
        {
            return null;
        }

        var header = bytes.Length == Palette.ColFileLength;
        var source = bytes.AsSpan(header ? 8 : 0);
        var rgb = new byte[Palette.RgbByteCount];
        // The world upload leaves entry zero black and expands the six-bit components of entries 1 through 255.
        for (var channel = 3; channel < rgb.Length; channel++)
        {
            rgb[channel] = header ? (byte)(source[channel] & 0xfc) : unchecked((byte)(source[channel] << 2));
        }

        return rgb;
    }

    internal static byte[]? DecodeStartupRgb(byte[]? bytes) =>
        bytes is { Length: Palette.ColFileLength } ? bytes.AsSpan(8).ToArray() : null;
}
