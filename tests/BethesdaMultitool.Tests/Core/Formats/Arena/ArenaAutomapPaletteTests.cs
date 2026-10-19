using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Core.Worlds.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     AUTOMAP.IMG's palette (<see cref="ArenaAutomapPalette" />), read where ACD.EXE fades it in: at the image + 12 + the
///     header's data length (near miss: after width x height pixel bytes), 6-bit and promoted; refused when it is not a
///     6-bit palette or runs past the file; and read from an install loose first, then GLOBAL.BSA.
/// </summary>
public sealed class ArenaAutomapPaletteTests
{
    /// <summary>
    ///     With a data length of 6 for a 2 x 1 image, the palette starts at 18, not at 14: entry 0x4A reads (10, 18, 53),
    ///     promoted to (40, 73, 215), where reading from 12 + width x height (the near miss) shifts every entry by four bytes.
    /// </summary>
    [Fact]
    public void FromImage_ReadsThePaletteAfterTheDeclaredData()
    {
        var image = ArenaAutomapTestData.Image(dataLength: 6);

        var palette = ArenaAutomapPalette.FromImage(image);

        Assert.Equal(ArenaAutomapTestData.Rgb(0x4A), palette.ColorOf(0x4A));
        Assert.Equal(((byte)40, (byte)73, (byte)215), palette.ColorOf(0x4A));
        Assert.Equal(ArenaAutomapTestData.Vga(0x4A), (palette.Vga6Bit[0x4A * 3], palette.Vga6Bit[0x4A * 3 + 1],
            palette.Vga6Bit[0x4A * 3 + 2]));
        var nearMiss = image.AsSpan(12 + ArenaAutomapTestData.ImageWidth + 0x4A * 3, 3).ToArray();
        Assert.NotEqual(ArenaAutomapTestData.Vga(0x4A), (nearMiss[0], nearMiss[1], nearMiss[2]));
        Assert.Equal((byte)255, palette.Palette.GetEntry(0).A);
        Assert.False(palette.FromArchive);
    }

    /// <summary>
    ///     A file shorter than its header, a palette that runs past the end, and a component of 64 (no 6-bit palette holds
    ///     one) are refused.
    /// </summary>
    [Fact]
    public void FromImage_RefusesWhatIsNotASixBitPalette()
    {
        var image = ArenaAutomapTestData.Image();
        var tooHigh = ArenaAutomapTestData.Image();
        tooHigh[12 + ArenaAutomapTestData.ImageWidth + 100] = 64;

        Assert.Throws<InvalidDataException>(() => ArenaAutomapPalette.FromImage(image.AsSpan(0, 11)));
        Assert.Throws<InvalidDataException>(() => ArenaAutomapPalette.FromImage(image.AsSpan(0, image.Length - 1)));
        Assert.Throws<InvalidDataException>(() => ArenaAutomapPalette.FromImage(tooHigh));
    }

    /// <summary>
    ///     The install is read as the game opens files: a loose AUTOMAP.IMG shadows the archived one (shift 5 against shift
    ///     0 at entry 0x35), the archived one is read when no loose one exists, and without either there is no palette and
    ///     a reason.
    /// </summary>
    [Fact]
    public void TryRead_ReadsLooseFirstThenGlobalBsa()
    {
        using var both = new ArenaWorldTestData.Install();
        both.Write(ArenaAutomapPalette.FileName, ArenaAutomapTestData.Image(shift: 5));
        both.Write(ArenaLevelLibrary.GlobalArchiveName,
            ArenaSceneTestData.GlobalBsa((ArenaAutomapPalette.FileName, ArenaAutomapTestData.Image())));
        using var archived = new ArenaWorldTestData.Install();
        archived.Write(ArenaLevelLibrary.GlobalArchiveName,
            ArenaSceneTestData.GlobalBsa((ArenaAutomapPalette.FileName, ArenaAutomapTestData.Image())));
        using var none = new ArenaWorldTestData.Install();
        byte[] other = [1, 2, 3];
        none.Write(ArenaLevelLibrary.GlobalArchiveName, ArenaSceneTestData.GlobalBsa(("OTHER.IMG", other)));

        using (var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, both.Root))
        {
            var loose = ArenaAutomapPalette.TryRead(library, out var reason);
            Assert.NotNull(loose);
            Assert.Null(reason);
            Assert.False(loose.FromArchive);
            Assert.Equal(ArenaAutomapTestData.Rgb(0x35, 5), loose.ColorOf(0x35));
            Assert.NotEqual(ArenaAutomapTestData.Rgb(0x35), loose.ColorOf(0x35));
        }

        using (var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, archived.Root))
        {
            var fromArchive = ArenaAutomapPalette.TryRead(library, out _);
            Assert.NotNull(fromArchive);
            Assert.True(fromArchive.FromArchive);
            Assert.Equal(ArenaAutomapTestData.Rgb(0x35), fromArchive.ColorOf(0x35));
        }

        using (var library = ArenaLevelLibrary.Open(ArchiveReader.Opener, none.Root))
        {
            Assert.Null(ArenaAutomapPalette.TryRead(library, out var reason));
            Assert.Contains(ArenaAutomapPalette.FileName, reason, StringComparison.Ordinal);
        }
    }
}
