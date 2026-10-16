using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     PAL.RAW (<see cref="DaggerfallPalRaw" />): 768 bytes of 6-bit components, promoted <c>(v &lt;&lt; 2) | (v &gt;&gt; 4)</c>
///     (near miss: copied as 8-bit, four times too dark), every entry opaque; another length or a component above 63 is
///     refused.
/// </summary>
public sealed class DaggerfallPalRawTests
{
    /// <summary>
    ///     Entry 0xC7 stored (21, 29, 12) is (85, 117, 48), the retail tavern color; read as 8-bit it would stay (21, 29, 12).
    ///     Entry 0 is opaque (the town automap never draws index 0, and PAL.RAW keys nothing).
    /// </summary>
    [Fact]
    public void Parse_PromotesSixBitComponents()
    {
        var file = new byte[DaggerfallPalRaw.Length];
        file[0xC7 * 3] = 21;
        file[0xC7 * 3 + 1] = 29;
        file[0xC7 * 3 + 2] = 12;
        file[0xFF * 3] = 63;

        var palette = DaggerfallPalRaw.Parse(file);

        Assert.Equal(((byte)85, (byte)117, (byte)48, (byte)255), palette.GetEntry(0xC7));
        Assert.Equal((byte)255, palette.GetEntry(0xFF).R);
        Assert.Equal((byte)255, palette.GetEntry(0).A);
    }

    /// <summary>A file of 767 or 776 bytes (an ART_PAL.COL's length) and a component of 64 are refused.</summary>
    [Fact]
    public void Parse_RefusesAnythingButASixBitPalette()
    {
        var tooHigh = new byte[DaggerfallPalRaw.Length];
        tooHigh[500] = 64;

        Assert.Throws<InvalidDataException>(() => DaggerfallPalRaw.Parse(new byte[767]));
        Assert.Throws<InvalidDataException>(() => DaggerfallPalRaw.Parse(new byte[776]));
        Assert.Throws<InvalidDataException>(() => DaggerfallPalRaw.Parse(tooHigh));
    }
}
