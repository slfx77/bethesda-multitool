using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Imaging;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     Vectors for <see cref="ArenaSkySprites" />: which files are the moons, and how their sky entry
///     draws. The retail pins (the moons' pixel census and DAYTIME.COL's night window) live in
///     <c>ArenaSpritePaletteRetailTests</c>; the decode route is covered by
///     <c>ArenaSpriteDecodeBytesTests</c>.
/// </summary>
public sealed class ArenaSkySpritesTests
{
    [Theory]
    [InlineData("MOON01.DFA", true)]
    [InlineData("moon02.dfa", true)]
    [InlineData(@"ARENA\MOON01.DFA", true)]
    [InlineData("global-bsa/MOON02.DFA", true)]
    [InlineData("MOON03.DFA", false)]
    [InlineData("MOON01.IMG", false)]
    [InlineData("XMOON01.DFA", false)]
    [InlineData("SUN.IMG", false)]
    public void IsMoon_MatchesTheTwoMoonFilesByName(string name, bool expected)
    {
        Assert.Equal(expected, ArenaSkySprites.IsMoon(name));
    }

    [Fact]
    public void WithNightSky_RewritesOnlyTheSkyEntry_AsDaytimeColsNightBlue()
    {
        var rgb = new byte[Palette.RgbByteCount];
        rgb[4 * 3] = 170;
        rgb[5 * 3 + 1] = 99;
        var palette = Palette.FromRgb8(rgb).WithTransparentIndex(0);

        var night = ArenaSkySprites.WithNightSky(palette);

        // Entry 4 was PAL.COL's red (170, 0, 0); the moon's dark side shows the sky instead.
        Assert.Equal((0, 0, 34, 255), ToTuple(night.GetEntry(ArenaSkySprites.MoonSkyEntry)));
        Assert.Equal(ToTuple(palette.GetEntry(0)), ToTuple(night.GetEntry(0)));
        Assert.Equal(ToTuple(palette.GetEntry(3)), ToTuple(night.GetEntry(3)));
        Assert.Equal(ToTuple(palette.GetEntry(5)), ToTuple(night.GetEntry(5)));

        // The source palette is not modified.
        Assert.Equal((170, 0, 0, 255), ToTuple(palette.GetEntry(4)));
    }

    private static (int R, int G, int B, int A) ToTuple((byte R, byte G, byte B, byte A) entry)
    {
        return (entry.R, entry.G, entry.B, entry.A);
    }
}
