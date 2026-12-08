using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;

/// <summary>Little-endian PC TESWeather table built by InitializeData and Load before Sky samples it.</summary>
internal static class SkyrimWeatherPalette
{
    private const int RowSize = 16;
    private const int RowCount = 17;

    internal static byte[] Initialize()
    {
        var palette = new byte[RowCount * RowSize];
        for (var row = 14; row < RowCount; row++)
            White(palette.AsSpan(row * RowSize, RowSize));
        return palette;
    }

    internal static bool Load(Span<byte> palette, string signature, ReadOnlySpan<byte> payload, int formVersion)
    {
        switch (signature)
        {
            case "NAM0":
                if (payload.Length > palette.Length) return false;
                palette.Clear();
                payload.CopyTo(palette);
                if (payload.Length <= 12 * RowSize)
                    palette.Slice(RowSize, RowSize).CopyTo(palette.Slice(12 * RowSize, RowSize));
                if (formVersion < 36)
                    White(palette.Slice(14 * RowSize, RowSize));
                for (var slot = 0; slot < 4; slot++)
                {
                    var effect = palette.Slice(9 * RowSize + slot * 4, 4);
                    if (BinaryPrimitives.ReadUInt32LittleEndian(effect) == 0)
                        palette.Slice(4 * RowSize + slot * 4, 4).CopyTo(effect);
                }
                break;
            case "NAM2":
            case "NAM3":
                if (payload.Length != RowSize) return false;
                var row = signature == "NAM2" ? 16 : 15;
                payload.CopyTo(palette.Slice(row * RowSize, RowSize));
                break;
        }
        return true;
    }

    private static void White(Span<byte> row)
    {
        for (var offset = 0; offset < row.Length; offset += 4)
            BinaryPrimitives.WriteUInt32LittleEndian(row[offset..], 0x00FFFFFF);
    }
}
