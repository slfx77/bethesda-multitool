using BethesdaMultitool.Core.Formats.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     Pins <see cref="ArenaPaletteRouting" />: which screen palette lights an Arena image that has
///     none of its own. The routes themselves were measured on the retail install (see the class
///     documentation and <c>ArenaSpritePaletteRetailTests</c>); these vectors pin the NAME rules,
///     including the near misses that must stay on PAL.COL: the in-game portrait sets, the scroll
///     page that carries the palette, and names one digit off a routed family.
/// </summary>
public sealed class ArenaPaletteRoutingTests
{
    [Theory]
    [InlineData("0ARGHELM.IMG", ArenaPaletteRouting.CharacterSheetPaletteFileName)]
    [InlineData("1ARGHELM.IMG", ArenaPaletteRouting.CharacterSheetPaletteFileName)]
    [InlineData("FPANTS.IMG", ArenaPaletteRouting.CharacterSheetPaletteFileName)]
    [InlineData("mpants.img", ArenaPaletteRouting.CharacterSheetPaletteFileName)]
    [InlineData("MRSHIRT.IMG", ArenaPaletteRouting.CharacterSheetPaletteFileName)]
    [InlineData("FLIZ2.IMG", ArenaPaletteRouting.CharacterSheetPaletteFileName)]
    [InlineData("0EQUIP.CIF", ArenaPaletteRouting.CharacterSheetPaletteFileName)]
    [InlineData("CHARSTAT.IMG", ArenaPaletteRouting.CharacterSheetPaletteFileName)]
    [InlineData("UPDOWN.IMG", ArenaPaletteRouting.CharacterSheetPaletteFileName)]
    [InlineData("FACES10.CIF", ArenaPaletteRouting.CharacterSheetPaletteFileName)]
    [InlineData("FACES17.CIF", ArenaPaletteRouting.CharacterSheetPaletteFileName)]
    [InlineData("FACESF10.CIF", ArenaPaletteRouting.CharacterSheetPaletteFileName)]
    [InlineData("facesf17.cif", ArenaPaletteRouting.CharacterSheetPaletteFileName)]
    [InlineData("FORM1.IMG", ArenaPaletteRouting.SpellmakerPaletteImage)]
    [InlineData("FORM15.IMG", ArenaPaletteRouting.SpellmakerPaletteImage)]
    [InlineData("FORM4A.IMG", ArenaPaletteRouting.SpellmakerPaletteImage)]
    [InlineData("INTRO01.IMG", ArenaPaletteRouting.ScrollPaletteImage)]
    [InlineData("INTRO09.IMG", ArenaPaletteRouting.ScrollPaletteImage)]
    [InlineData("SCROLL01.IMG", ArenaPaletteRouting.ScrollPaletteImage)]
    [InlineData("SCROLL02.IMG", ArenaPaletteRouting.ScrollPaletteImage)]
    [InlineData("INTRO1.IMG", ArenaPaletteRouting.ParchmentPaletteImage)]
    [InlineData("INTRO7.IMG", ArenaPaletteRouting.ParchmentPaletteImage)]
    public void RoutedImages_NameTheirScreensPaletteFirst(string fileName, string expected)
    {
        var candidates = ArenaPaletteRouting.GetPaletteCandidates(fileName);

        Assert.NotEmpty(candidates);
        Assert.Equal(expected, candidates[0]);
    }

    [Theory]
    [InlineData("NOAK1.IMG")]
    [InlineData("NGRAVE1.IMG")]
    [InlineData("GHOST1.CFA")]
    [InlineData("FACES00.CIF")]
    [InlineData("FACES07.CIF")]
    [InlineData("FACESF00.CIF")]
    [InlineData("FACES18.CIF")]
    [InlineData("FACES1.CIF")]
    [InlineData("PLATE.CIF")]
    [InlineData("SCROLL03.IMG")]
    [InlineData("SCROLL1.IMG")]
    [InlineData("INTRO8.IMG")]
    [InlineData("INTRO10.IMG")]
    [InlineData("INTRO.FLC")]
    [InlineData("FORM.IMG")]
    [InlineData("FORMA.IMG")]
    [InlineData("FORM1.CIF")]
    [InlineData("FORMX.IMG")]
    [InlineData("PAL.COL")]
    public void UnroutedImages_StayOnTheDefaultPalette(string fileName)
    {
        // The FACES0n/FACESF0n sets are the SAME faces as FACES1n, laid out for the in-game
        // portrait and lit by PAL.COL; SCROLL03.IMG carries the scroll palette itself.
        Assert.Empty(ArenaPaletteRouting.GetPaletteCandidates(fileName));
    }

    [Fact]
    public void ScrollPages_FallBackToHistoryImg_WhoseEmbeddedPaletteIsTheSame()
    {
        // The archive copy of SCROLL03.IMG has no palette (only the loose patched copy does), so
        // the second candidate is what an archive-only source resolves.
        Assert.Equal(
            new[] { ArenaPaletteRouting.ScrollPaletteImage, ArenaPaletteRouting.ScrollPaletteFallbackImage },
            ArenaPaletteRouting.GetPaletteCandidates("INTRO05.IMG"));
    }

    [Theory]
    [InlineData(@"ARENA\FPANTS.IMG")]
    [InlineData("ARENA/FPANTS.IMG")]
    [InlineData(@"C:\Games\ARENA\fpants.IMG")]
    public void PathPrefixes_AreIgnored(string path)
    {
        Assert.Equal(
            new[] { ArenaPaletteRouting.CharacterSheetPaletteFileName }, ArenaPaletteRouting.GetPaletteCandidates(path));
    }

    [Fact]
    public void NullName_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => ArenaPaletteRouting.GetPaletteCandidates(null!));
    }
}
