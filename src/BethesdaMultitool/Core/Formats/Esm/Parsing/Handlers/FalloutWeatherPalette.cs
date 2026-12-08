using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;

/// <summary>TESWeather's ten loaded colour rows, including the four-band New Vegas conversion.</summary>
internal static class FalloutWeatherPalette
{
    private const int Categories = 10;
    private const int Fallout3Row = 4 * sizeof(uint);
    private const int NewVegasRow = 6 * sizeof(uint);

    internal static byte[]? Initialize(BethesdaGame game, bool bigEndian) => game switch
    {
        BethesdaGame.Fallout3 when !bigEndian => new byte[Categories * Fallout3Row],
        BethesdaGame.FalloutNewVegas => new byte[Categories * NewVegasRow],
        _ => null
    };

    internal static void Load(Span<byte> palette, ReadOnlySpan<byte> stored)
    {
        if (stored.Length == palette.Length)
        {
            stored.CopyTo(palette);
            return;
        }

        // Fallout 3 ignores sizes other than 160. New Vegas also accepts 160 as four slots per live row.
        // High Noon and Midnight retain their previous values, initially zero.
        if (palette.Length == Categories * NewVegasRow && stored.Length == Categories * Fallout3Row)
            for (var row = 0; row < Categories; row++)
                stored.Slice(row * Fallout3Row, Fallout3Row).CopyTo(palette[(row * NewVegasRow)..]);
    }
}
