using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.SaveGame;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     Synthetic Redguard saves holding their two pictures as RG.EXE writes them: <c>THMB</c>, 256 x 192 palette
///     indices, and <c>SCRN</c>, 640 x 480, drawn in the palette <c>WORLD.INI</c> names for the save's world. The
///     real saves are <see cref="RedguardSavePicturesRetailTests" />.
/// </summary>
public sealed class RedguardSavePicturesTests
{
    private const int World = 2;

    private const string NoPalette =
        "Reader|Picture|No WORLD.INI palette for world 2 beside the save, so the save's pictures are not drawn.";

    private const string BrokenPalette = @"Reader|Picture|3DART\TEST.COL, the palette WORLD.INI names for world 2, " +
                                         "is not a .COL palette, so the save's pictures are not drawn.";

    [Fact]
    public void Parse_ReadsBothPicturesOfTheStoredSizesOnly()
    {
        var save = RedguardSaveGame.Parse(PictureSave(), RedguardSaveGame.FileName);

        Assert.Equal(Thumbnail(), save.Thumbnail);
        Assert.Equal(Screen(), save.Screen);

        // A section of another length is no picture, and a save without them has none.
        var odd = RedguardSaveGame.Parse(RedguardSaveGameTests.Save(("SVGM", RedguardSaveGameTests.Header("Odd", 1)),
            ("THMB", new byte[256 * 191]), ("SCRN", [])), RedguardSaveGame.FileName);
        Assert.Null(odd.Thumbnail);
        Assert.Null(odd.Screen);
    }

    [Fact]
    public void TryRead_DrawsThemInThePaletteWorldIniNamesForTheSavesWorld()
    {
        var install = Directory.CreateTempSubdirectory();
        try
        {
            // The registry names the palette in capitals; the folder and file are lower case, as on a case-blind disk.
            var save = WriteInstall(install.FullName,
                $"world_map[{World}]=MAPS\\ISLAND.rgm\r\nworld_palette[{World}]=3DART\\TEST.COL\r\n" +
                "world_palette[1]=3DART\\OTHER.COL\r\n");

            var details = ClassicSaveDetails.TryRead(save);

            Assert.NotNull(details);
            Assert.DoesNotContain(details.Fields, field => field.Section == "Reader");
            AssertDrawn(details.Picture, RedguardSaveGame.ThumbnailWidth, RedguardSaveGame.ThumbnailHeight,
                Thumbnail());
            AssertDrawn(details.Screen, RedguardSaveGame.ScreenWidth, RedguardSaveGame.ScreenHeight, Screen());
        }
        finally
        {
            install.Delete(recursive: true);
        }
    }

    [Fact]
    public void TryRead_WithoutThePaletteSaysSoAndDrawsNothing()
    {
        var install = Directory.CreateTempSubdirectory();
        try
        {
            // World 1 has a palette; the save's world 2 has none.
            var save = WriteInstall(install.FullName, "world_palette[1]=3DART\\TEST.COL\r\n");

            var details = ClassicSaveDetails.TryRead(save);

            Assert.NotNull(details);
            Assert.Null(details.Picture);
            Assert.Null(details.Screen);
            var reader = Assert.Single(details.Fields, field => field.Section == "Reader");
            Assert.Equal(NoPalette, $"{reader.Section}|{reader.Name}|{reader.Value}");
        }
        finally
        {
            install.Delete(recursive: true);
        }
    }

    [Fact]
    public void TryRead_ABrokenPaletteIsAReaderRowNotAFailure()
    {
        var install = Directory.CreateTempSubdirectory();
        try
        {
            var save = WriteInstall(install.FullName, $"world_palette[{World}]=3DART\\TEST.COL\r\n");
            File.WriteAllBytes(Path.Combine(install.FullName, "3dart", "test.col"), new byte[100]);

            var details = ClassicSaveDetails.TryRead(save);

            Assert.NotNull(details);
            Assert.Null(details.Picture);
            var reader = Assert.Single(details.Fields, field => field.Section == "Reader");
            Assert.Equal(BrokenPalette, $"{reader.Section}|{reader.Name}|{reader.Value}");
        }
        finally
        {
            install.Delete(recursive: true);
        }
    }

    /// <summary>Entry i of the test palette: (i, 255 - i, i / 2), stored as the .COL's 8-bit bytes.</summary>
    private static (byte Red, byte Green, byte Blue) Entry(int index) =>
        ((byte)index, (byte)(255 - index), (byte)(index / 2));

    private static void AssertDrawn(SaveScreenshot? picture, int width, int height, byte[] indices)
    {
        Assert.NotNull(picture);
        Assert.Equal((width, height), (picture.Width, picture.Height));
        // Every pixel, so a row-order, stride or channel slip fails.
        for (var at = 0; at < width * height; at++)
        {
            var (red, green, blue) = Entry(indices[at]);
            if (picture.Rgb[3 * at] != red || picture.Rgb[3 * at + 1] != green || picture.Rgb[3 * at + 2] != blue)
            {
                Assert.Fail(FormattableString.Invariant(
                    $"Pixel ({at % width}, {at / width}) is not entry {indices[at]}."));
            }
        }
    }

    private static byte[] Thumbnail() => Indices(RedguardSaveGame.ThumbnailWidth, RedguardSaveGame.ThumbnailHeight,
        static (x, y) => 16 + ((x + (3 * y)) % 240));

    private static byte[] Screen() => Indices(RedguardSaveGame.ScreenWidth, RedguardSaveGame.ScreenHeight,
        static (x, y) => 16 + (((x * 7) ^ y) % 240));

    private static byte[] Indices(int width, int height, Func<int, int, int> index)
    {
        var bytes = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                bytes[y * width + x] = (byte)index(x, y);
            }
        }

        return bytes;
    }

    private static byte[] PictureSave() => RedguardSaveGameTests.Save(
        ("SVGM", RedguardSaveGameTests.Header("Pictures", World)), ("THMB", Thumbnail()), ("SCRN", Screen()),
        ("SVGF", RedguardSaveGameTests.Flags()));

    /// <summary>
    ///     A data root with <paramref name="worlds" /> as WORLD.INI's <c>[world]</c> lines and a test palette at
    ///     <c>3dart\test.col</c>; returns slot 1's save.
    /// </summary>
    private static string WriteInstall(string root, string worlds)
    {
        File.WriteAllText(Path.Combine(root, RedguardWorldIni.FileName), "[world]\r\nstart_world=0\r\n" + worlds,
            Encoding.Latin1);
        var art = Directory.CreateDirectory(Path.Combine(root, "3dart")).FullName;
        var col = new byte[776];
        BinaryPrimitives.WriteInt32LittleEndian(col, col.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(col.AsSpan(4), 0xB123);
        for (var i = 0; i < 256; i++)
        {
            (col[8 + 3 * i], col[9 + 3 * i], col[10 + 3 * i]) = Entry(i);
        }

        File.WriteAllBytes(Path.Combine(art, "test.col"), col);
        var slot = Directory.CreateDirectory(
            Path.Combine(root, ClassicRedguardSaveFields.SaveFolderName, "SAVEGAME.001")).FullName;
        var path = Path.Combine(slot, RedguardSaveGame.FileName);
        File.WriteAllBytes(path, PictureSave());
        return path;
    }
}
