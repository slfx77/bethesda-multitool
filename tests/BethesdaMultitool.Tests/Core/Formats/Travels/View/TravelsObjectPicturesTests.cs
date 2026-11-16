using BethesdaMultitool.Core.Formats.Travels.Stormhold;
using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.View;

/// <summary>
///     The object picture store: the <c>.cus</c> widening of Stormhold's pictures and where Dawnstar's are read from,
///     over synthetic files written byte by byte (<see cref="TravelsObjectTestPictures" />).
/// </summary>
public sealed class TravelsObjectPicturesTests
{
    // A 3 x 1 .cus: key color 0x0123, palette slot 0 = 0x0F00, slot 1 = 0x00F0, slot 2 = 0x0123 (the key's only
    // match); the three pixels index 0, 2, 1.
    private static readonly ushort[] KeyAtSlotTwo = [0x0F00, 0x00F0, 0x0123];

    private static readonly byte[] SlotsZeroTwoOne = [0, 2, 1];

    private static readonly string[] ChestMid = ["chestmidclosed.png"];

    private static readonly string[] ChestMidAndBanditMid = ["chestmidclosed.png", "ban_male_mid.png"];

    private static readonly (string Name, int Width, int Height)[] ChestMidPicture = [("chestmidclosed.png", 27, 23)];

    /// <summary>
    ///     The key color equals palette slot 2 only, slot 0 another color: the pixel of slot 2 is transparent and the
    ///     pixels of slots 0 and 1 are opaque, each 4-bit channel times 17 (0xF gives 255). <c>FromCus</c> reads the
    ///     parser's transparent slot (StormholdCusImage: the FIRST palette slot equal to the key color). Control (the
    ///     trap of CLAUDE.md's Travels row, slot 0 taken as the transparent slot): pixel 0 would be transparent and
    ///     pixel 1 opaque (17, 34, 51).
    /// </summary>
    [Fact]
    public void FromCus_TheKeySlotIsTransparent()
    {
        var bytes = TravelsObjectTestPictures.Cus(3, 1, true, 0x0123, KeyAtSlotTwo, SlotsZeroTwoOne);
        var picture = TravelsObjectPictures.FromCus(StormholdCusImage.Parse(bytes, "test.cus"));

        Assert.Equal("test.cus", picture.Name);
        Assert.Equal((3, 1), (picture.Width, picture.Height));
        Assert.Equal(TravelsObjectTestPictures.Expected(255, 0, 0), picture.Rgba[..4].ToArray());
        Assert.Equal(0, picture.Rgba[7]);
        Assert.True(picture.IsTransparent(1, 0));
        Assert.Equal(TravelsObjectTestPictures.Expected(0, 255, 0), picture.Rgba[8..12].ToArray());
    }

    /// <summary>
    ///     Dawnstar reads an object picture from <c>imgfiles.lmp</c>'s members only: an install whose lump lacks
    ///     <c>chestmidclosed.png</c> but which holds a loose copy is refused with the exact text; with the member in the
    ///     lump the picture reads at its size. Control: a store that falls back to the loose file reads the first
    ///     install.
    /// </summary>
    [Fact]
    public void Read_DawnstarReadsTheLumpMemberOnly()
    {
        var files = TravelsWorldTestData.DawnstarFiles(TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows()));
        files["chestmidclosed.png"] = TravelsViewTestPictures.Png(27, 23, 0);
        using (var loose = TravelsWorldTestData.WriteDirectory(files))
        {
            var error = Assert.Throws<InvalidDataException>(() =>
                TravelsObjectPictures.Read(TravelsViewGame.Dawnstar, loose.Root, ChestMid));
            Assert.Equal(
                "Dawnstar draws its objects from chestmidclosed.png, which the install does not hold (imgfiles.lmp " +
                "has no member of that name).", error.Message);
        }

        var member = TravelsObjectTestPictures.WithObjectPictures(
            TravelsWorldTestData.DawnstarFiles(TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows())),
            TravelsViewGame.Dawnstar, ChestMidPicture);
        using var install = TravelsWorldTestData.WriteDirectory(member);
        var picture = TravelsObjectPictures.Read(TravelsViewGame.Dawnstar, install.Root, ChestMid)["chestmidclosed.png"];
        Assert.Equal((27, 23), (picture.Width, picture.Height));
    }

    /// <summary>
    ///     Only the named pictures are read: a lump that holds a chest picture and no monster picture serves a plan that
    ///     names the chest alone, and holds exactly that name. Control: naming a monster picture too is refused (a
    ///     store that read every picture of the art table would refuse the first call as well).
    /// </summary>
    [Fact]
    public void Read_ReadsOnlyTheNamedPictures()
    {
        var files = TravelsObjectTestPictures.WithObjectPictures(
            TravelsWorldTestData.DawnstarFiles(TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows())),
            TravelsViewGame.Dawnstar, ChestMidPicture);
        using var install = TravelsWorldTestData.WriteDirectory(files);

        var pictures = TravelsObjectPictures.Read(TravelsViewGame.Dawnstar, install.Root, ChestMid);

        Assert.Equal(ChestMid, pictures.Names);
        var error = Assert.Throws<InvalidDataException>(() =>
            TravelsObjectPictures.Read(TravelsViewGame.Dawnstar, install.Root, ChestMidAndBanditMid));
        Assert.Equal(
            "Dawnstar draws its objects from ban_male_mid.png, which the install does not hold (imgfiles.lmp has no " +
            "member of that name).", error.Message);
    }
}
