using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     The display palette of one HTBL row (<see cref="BsiDisplayPalette.FromLightRampRow" />, plan slice B10) on a
///     synthetic ramp built by the retail rule (row r channel c = floor(H_c x (r + 1) / 32), H = HICL &gt;&gt; 1, 2,517 of
///     2,517 retail images): slot t is word t / 2 of the row, read x555 and widened (v &lt;&lt; 3) | (v &gt;&gt; 2). Row 31
///     must be the HICL display palette entry for entry (the control that the lit rule is the existing palette rule), and
///     row 0 must not be.
/// </summary>
public sealed class BsiLightRampPaletteTests
{
    /// <summary>128 distinct x555 colours with every channel above 7, so low rows are not all black.</summary>
    private static ushort Colour(int k)
    {
        return (ushort)((((k & 15) + 16) << 10) | ((((k * 7) & 15) + 8) << 5) | (((k / 8) & 15) + 12));
    }

    private static int Ramp(int channel, int row)
    {
        return channel * (row + 1) / 32;
    }

    private static byte Widen(int value)
    {
        return (byte)((value << 3) | (value >> 2));
    }

    private static byte[] HighColor()
    {
        var chunk = new byte[256];
        for (var k = 0; k < 128; k++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(chunk.AsSpan(k * 2), (ushort)(Colour(k) << 1));
        }

        return chunk;
    }

    private static BsiLightRamp LightRamp()
    {
        var chunk = new byte[8192];
        for (var row = 0; row < 32; row++)
        {
            for (var k = 0; k < 128; k++)
            {
                var colour = Colour(k);
                var word = (Ramp((colour >> 10) & 31, row) << 10) | (Ramp((colour >> 5) & 31, row) << 5) |
                           Ramp(colour & 31, row);
                BinaryPrimitives.WriteUInt16LittleEndian(chunk.AsSpan((row * 128 + k) * 2), (ushort)word);
            }
        }

        return Assert.IsType<BsiLightRamp>(BsiLightRamp.TryRead(chunk));
    }

    /// <summary>Row 31 of a ramp built by the retail rule is the HICL palette, entry for entry.</summary>
    [Fact]
    public void Row31_IsTheHighColorPalette()
    {
        var lit = BsiDisplayPalette.FromLightRampRow(LightRamp(), 31);
        var unlit = BsiDisplayPalette.FromHighColor(HighColor());

        Assert.Equal(unlit.Rgba.ToArray(), lit.Rgba.ToArray());
    }

    /// <summary>
    ///     Row r slot t, independently: floor(H_c (r + 1) / 32) widened, with slot 2k + 1 repeating 2k. Row 0 is near black
    ///     (every channel below 32 times 1 / 32 is 0), so it differs from row 31 (the control).
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(15)]
    [InlineData(30)]
    public void Row_IsTheRampedHighColor(int row)
    {
        var palette = BsiDisplayPalette.FromLightRampRow(LightRamp(), row);

        for (var t = 0; t < 256; t++)
        {
            var colour = Colour(t >> 1);
            var expected = (Widen(Ramp((colour >> 10) & 31, row)), Widen(Ramp((colour >> 5) & 31, row)),
                Widen(Ramp(colour & 31, row)), (byte)255);
            Assert.Equal(expected, palette.GetEntry(t));
        }

        Assert.NotEqual(BsiDisplayPalette.FromHighColor(HighColor()).Rgba.ToArray(), palette.Rgba.ToArray());
    }

    /// <summary>Row 0 of these colours is black, and the first entry of row 15 is worked out by hand: (16, 8, 12) -> (8, 4, 6).</summary>
    [Fact]
    public void Rows_AreWorkedOutByHand()
    {
        var ramp = LightRamp();

        Assert.All(Enumerable.Range(0, 256), slot =>
            Assert.Equal(((byte)0, (byte)0, (byte)0, (byte)255), BsiDisplayPalette.FromLightRampRow(ramp, 0).GetEntry(slot)));
        Assert.Equal(((byte)66, (byte)33, (byte)49, (byte)255), BsiDisplayPalette.FromLightRampRow(ramp, 15).GetEntry(0));
    }

    /// <summary>A row outside 0..31 is refused.</summary>
    [Fact]
    public void Row_OutsideTheTable_IsRefused()
    {
        var ramp = LightRamp();

        Assert.Throws<ArgumentOutOfRangeException>(() => BsiDisplayPalette.FromLightRampRow(ramp, 32));
        Assert.Throws<ArgumentOutOfRangeException>(() => BsiDisplayPalette.FromLightRampRow(ramp, -1));
    }
}
