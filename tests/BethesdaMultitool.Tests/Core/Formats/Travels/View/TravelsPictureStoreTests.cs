using BethesdaMultitool.Core.Formats.Travels.View;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.View;

/// <summary>
///     The picture store on synthetic installs (<see cref="TravelsWorldTestData" /> with the pictures of
///     <see cref="TravelsViewTestPictures.WithPictures" />, the graph of <see cref="TravelsWorldTestData.TwoArmRows" />),
///     as a JAR and as the folder it was unpacked into.
/// </summary>
public sealed class TravelsPictureStoreTests
{
    /// <summary>
    ///     Stormhold's two loose pictures read with the specified sizes; the sheet's transparent entry is alpha 0 at a
    ///     pattern pixel and 255 elsewhere, the floor opaque; the mount is released afterwards. Control: a store that
    ///     keeps the mount open.
    /// </summary>
    /// <param name="folder">Whether the install is the unpacked folder.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Stormhold_ReadsTheLoosePictures(bool folder)
    {
        using var install = Write(StormholdFiles(), folder);
        var pictures = TravelsPictureStore.Read(TravelsViewGame.Stormhold, install.Root);
        var floor = pictures["floor3.png"];
        var sheet = pictures["newwallsnok.png"];
        Assert.Equal((36, 210), (floor.Width, floor.Height));
        Assert.Equal((144, 176), (sheet.Width, sheet.Height));
        Assert.True(sheet.IsTransparent(3, 0));
        Assert.False(sheet.IsTransparent(0, 0));
        Assert.False(floor.IsTransparent(3, 0));
        AssertReleased(Released(install, "newwallsnok.png"));
    }

    /// <summary>
    ///     Dawnstar's five pictures read from <c>imgfiles.lmp</c>'s members with the specified sizes, and the lump is
    ///     released. Control: reading loose names (a JAR mount has none, so every name is missing).
    /// </summary>
    /// <param name="folder">Whether the install is the unpacked folder.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Dawnstar_ReadsTheLumpMembers(bool folder)
    {
        using var install = Write(DawnstarFiles(), folder);
        var pictures = TravelsPictureStore.Read(TravelsViewGame.Dawnstar, install.Root);
        foreach (var spec in TravelsViewGame.Dawnstar.Pictures)
        {
            var picture = pictures[spec.Name];
            Assert.Equal((spec.Width, spec.Height), (picture.Width, picture.Height));
        }

        Assert.True(pictures["wallsi.png"].IsTransparent(3, 0));
        Assert.False(pictures["floorIce.png"].IsTransparent(3, 0));
        AssertReleased(Released(install, TravelsPictureStore.DawnstarPictureLump));
    }

    /// <summary>
    ///     A loose <c>floor3.png</c> of 36 x 20 beside the lump is never read: the store succeeds and floor3.png is the
    ///     lump's 36 x 210. Control: the mounted copy first (the table reader's order) refuses the size.
    /// </summary>
    [Fact]
    public void Dawnstar_NeverReadsALooseCopy()
    {
        var files = DawnstarFiles();
        files["floor3.png"] = TravelsViewTestPictures.Png(36, 20, -1);
        using var install = TravelsWorldTestData.WriteDirectory(files);
        var pictures = TravelsPictureStore.Read(TravelsViewGame.Dawnstar, install.Root);
        Assert.Equal(210, pictures["floor3.png"].Height);
    }

    /// <summary>
    ///     The test install's lump holds <c>icon.png</c> only: the first picture is refused by name. Control: a store
    ///     that skips a missing member gives the picture set's refusal instead.
    /// </summary>
    [Fact]
    public void AMissingPicture_IsRefused()
    {
        using var install = TravelsWorldTestData.DawnstarJar();
        var error = Assert.Throws<InvalidDataException>(
            () => TravelsPictureStore.Read(TravelsViewGame.Dawnstar, install.Root));
        Assert.Equal(
            "Dawnstar draws its view from floor3.png, which the install does not hold (imgfiles.lmp has no member of " +
            "that name).", error.Message);
    }

    /// <summary>
    ///     A Dawnstar folder without <c>imgfiles.lmp</c> but with the five pictures loose is refused. Control: a store
    ///     that falls back to loose names succeeds.
    /// </summary>
    [Fact]
    public void NoPictureLump_IsRefused()
    {
        var files = DawnstarFiles();
        files.Remove(TravelsPictureStore.DawnstarPictureLump);
        foreach (var spec in TravelsViewGame.Dawnstar.Pictures)
        {
            var entry = -1;
            if (spec.HasTransparency)
            {
                entry = 0;
            }

            files[spec.Name] = TravelsViewTestPictures.Png(spec.Width, spec.Height, entry);
        }

        using var install = TravelsWorldTestData.WriteDirectory(files);
        using var mount = GameFileSystem.OpenGameRoot(GameProfiles.For(BethesdaGame.Dawnstar), install.Root);
        var error = Assert.Throws<InvalidDataException>(() => TravelsPictureStore.Read(TravelsViewGame.Dawnstar, mount));
        Assert.Equal(
            "Dawnstar draws its view from floor3.png, which the install does not hold (it has no imgfiles.lmp).",
            error.Message);
    }

    /// <summary>
    ///     A sheet of 143 x 176 in the JAR is refused from its header. Control: a store that checks no size succeeds.
    /// </summary>
    [Fact]
    public void AnotherSizeInTheInstall_IsRefused()
    {
        var files = StormholdFiles();
        files["newwallsnok.png"] = TravelsViewTestPictures.Png(143, 176, 7);
        using var install = TravelsWorldTestData.WriteJar(files);
        var error = Assert.Throws<InvalidDataException>(
            () => TravelsPictureStore.Read(TravelsViewGame.Stormhold, install.Root));
        Assert.Equal("newwallsnok.png is 143 x 176 pixels; Stormhold draws its view from a 144 x 176 picture.",
            error.Message);
    }

    /// <summary>
    ///     A two-byte <c>floor3.png</c> is refused as no PNG. Control: a store without the header check gives a
    ///     <see cref="NullReferenceException" /> or Magick's own exception, not this <see cref="InvalidDataException" />.
    /// </summary>
    [Fact]
    public void NotAPng_IsRefused()
    {
        var files = StormholdFiles();
        files["floor3.png"] = [0x50, 0x48];
        using var install = TravelsWorldTestData.WriteJar(files);
        var error = Assert.Throws<InvalidDataException>(
            () => TravelsPictureStore.Read(TravelsViewGame.Stormhold, install.Root));
        Assert.Equal("floor3.png does not read as a PNG: its signature or header is missing.", error.Message);
    }

    /// <summary>A Stormhold install's files with its pictures.</summary>
    private static Dictionary<string, byte[]> StormholdFiles()
    {
        return TravelsViewTestPictures.WithPictures(
            TravelsWorldTestData.StormholdFiles(TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows())),
            TravelsViewGame.Stormhold);
    }

    /// <summary>A Dawnstar install's files with its pictures in <c>imgfiles.lmp</c>.</summary>
    private static Dictionary<string, byte[]> DawnstarFiles()
    {
        return TravelsViewTestPictures.WithPictures(
            TravelsWorldTestData.DawnstarFiles(TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows())),
            TravelsViewGame.Dawnstar);
    }

    /// <summary>Writes files as a JAR or a folder.</summary>
    private static TravelsWorldTestData.Install Write(Dictionary<string, byte[]> files, bool folder)
    {
        if (folder)
        {
            return TravelsWorldTestData.WriteDirectory(files);
        }

        return TravelsWorldTestData.WriteJar(files);
    }

    /// <summary>The file whose handle must be released: the JAR, or a file of the folder.</summary>
    private static string Released(TravelsWorldTestData.Install install, string name)
    {
        if (install.IsDirectory)
        {
            return Path.Combine(install.Root, name);
        }

        return install.Root;
    }

    /// <summary>Proves that no handle on the file is left open.</summary>
    private static void AssertReleased(string path)
    {
        using var probe = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.True(probe.Length > 0);
    }
}
