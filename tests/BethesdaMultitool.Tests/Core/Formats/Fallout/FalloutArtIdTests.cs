using BethesdaMultitool.Core.Formats.Fallout;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout;

/// <summary>
///     The critter file name <see cref="FalloutArtId.FileNamesFor" /> builds, against the rule read off the Fallout CD's
///     <c>FALLOUTW.EXE</c> (<c>FUN_00418a78</c> letters, <c>FUN_00418b8c</c> <c>art_get_name</c>; the Fallout 2 CD's
///     <c>FALLOUT2.EXE</c> <c>FUN_00419314</c> and <c>FUN_00419428</c> are the same): the WEAPON or series letter first,
///     the animation letter second, and a rotation field r naming <c>.fr&lt;r - 1&gt;</c>. Synthetic art ids and list
///     entries only; the expected names are the shape the CD's <c>CRITTER.DAT</c> ships (<c>NAGHULDA.FRM</c>,
///     <c>NAGHULGA.FRM</c>, <c>NAGHULJA.FRM</c> for the weapon codes 1, 4 and 7 the HALLDED zombies carry;
///     <c>NAGHULRF.FRM</c> for animation 0x35; <c>NAGHULBA.FR0</c>-<c>.FR5</c> for 0x14). Only
///     <see cref="FalloutArtId.FileNamesFor" /> is called, so this file compiles against the rule it replaces too.
/// </summary>
public sealed class FalloutArtIdTests
{
    /// <summary>
    ///     A standing critter holding a weapon is named weapon letter FIRST (<c>'c' + weapon</c>), animation letter
    ///     second. ⚠ Near miss: the earlier rule put the animation letter first and <c>'a' + weapon</c> second, which
    ///     names an UNARMED animation that most critters ship (<c>ratab.frm</c>, animation 1, for weapon 1), so 98 of the
    ///     Fallout CD's placed critters and 9 of Fallout 2's were drawn from it and counted as found.
    /// </summary>
    [Theory]
    [InlineData(0x01001000u, "ratda.frm")]
    [InlineData(0x01004000u, "ratga.frm")]
    [InlineData(0x01007000u, "ratja.frm")]
    [InlineData(0x0100A000u, "ratma.frm")]
    [InlineData(0x01011000u, "ratdb.frm")]
    public void ArmedAnimations0And1_PutTheWeaponLetterFirst(uint fid, string expected)
    {
        Assert.Equal([expected], FalloutArtId.FileNamesFor(fid, "rat").ToArray());
    }

    /// <summary>
    ///     The animation letter is the SECOND letter, and the weapon letter replaces the first only where the game
    ///     writes it: animations 0 and 1, the armed series 0x26-0x2F and 0x0D (<c>e</c> armed, <c>an</c> unarmed); 0x12
    ///     has its own pairs; every other code keeps <c>a</c> first whatever the weapon.
    /// </summary>
    [Theory]
    [InlineData(0x01024000u, "ratac.frm")]
    [InlineData(0x010D0000u, "ratan.frm")]
    [InlineData(0x010D3000u, "ratfe.frm")]
    [InlineData(0x01120000u, "ratas.frm")]
    [InlineData(0x01121000u, "ratdm.frm")]
    [InlineData(0x01122000u, "ratas.frm")]
    [InlineData(0x01124000u, "ratgm.frm")]
    [InlineData(0x01131000u, "ratat.frm")]
    [InlineData(0x01261000u, "ratdc.frm")]
    [InlineData(0x012F7000u, "ratjl.frm")]
    public void TheAnimationLetterIsSecond(uint fid, string expected)
    {
        Assert.Equal([expected], FalloutArtId.FileNamesFor(fid, "rat").ToArray());
    }

    /// <summary>
    ///     Animation codes above 0x12 have names of their own: the b series <c>ba</c>-<c>bp</c>, <c>ch</c> and
    ///     <c>cj</c>, the r series <c>ra</c>-<c>rp</c> and 0x40 <c>na</c>. ⚠ Near miss: the earlier rule named only
    ///     <c>rataa</c> for all of them, so the 39 and 75 r-series critters the two CDs' maps place were drawn standing.
    /// </summary>
    [Theory]
    [InlineData(0x01140000u, "ratba.frm")]
    [InlineData(0x01230000u, "ratbp.frm")]
    [InlineData(0x01240000u, "ratch.frm")]
    [InlineData(0x01250000u, "ratcj.frm")]
    [InlineData(0x01300000u, "ratra.frm")]
    [InlineData(0x01350000u, "ratrf.frm")]
    [InlineData(0x013F0000u, "ratrp.frm")]
    [InlineData(0x01400000u, "ratna.frm")]
    public void AnimationsAbove0x12_HaveTheirOwnLetters(uint fid, string expected)
    {
        Assert.Equal([expected], FalloutArtId.FileNamesFor(fid, "rat").ToArray());
    }

    /// <summary>
    ///     A rotation field r names <c>.fr&lt;r - 1&gt;</c>: <c>art_get_name</c> prints <c>r + 0x2F</c>, and <c>art_id</c>
    ///     stores the object's rotation plus one, so field 1 is <c>.fr0</c>. ⚠ Near miss: field 4 read as <c>.fr4</c>
    ///     draws the next direction clockwise.
    /// </summary>
    [Theory]
    [InlineData(0x11140000u, "ratba.fr0")]
    [InlineData(0x41140000u, "ratba.fr3")]
    [InlineData(0x61140000u, "ratba.fr5")]
    public void ARotationField_NamesTheDirectionBeforeIt(uint fid, string expected)
    {
        Assert.Equal([expected], FalloutArtId.FileNamesFor(fid, "rat").ToArray());
    }

    /// <summary>
    ///     Where the game returns no name, none is given and no standing file stands in: a weapon code above 10, and the
    ///     armed series 0x26-0x2F unarmed.
    /// </summary>
    [Theory]
    [InlineData(0x0100B000u)]
    [InlineData(0x0100F000u)]
    [InlineData(0x01260000u)]
    [InlineData(0x012F0000u)]
    public void NoGameName_NamesNoFile(uint fid)
    {
        Assert.Empty(FalloutArtId.FileNamesFor(fid, "rat").ToArray());
    }

    /// <summary>
    ///     Control: the standing, unarmed critter, which every prototype (312 and 483 on the two CDs) and most placed
    ///     critters (820 of 1,095 and 2,074 of 2,451) carry, still names <c>&lt;base&gt;aa.frm</c> first, from a Fallout
    ///     2 entry with its comma fields too; a tile's entry is used as is.
    /// </summary>
    [Fact]
    public void UnarmedStandingCritter_IsUnchanged()
    {
        Assert.Equal("rataa.frm", FalloutArtId.FileNamesFor(0x01000000, "rat").First());
        Assert.Equal("hapowraa.frm", FalloutArtId.FileNamesFor(0x01000001, "hapowr,21,1").First());
        Assert.Equal(["floor02.frm"], FalloutArtId.FileNamesFor(0x04000002, "floor02.frm").ToArray());
    }
}
