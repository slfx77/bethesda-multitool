using System.Text;
using BethesdaMultitool.Core.Formats.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Redguard;

/// <summary>
///     <c>[screen] SMK_interlace</c> is read exactly as RG.EXE's integer reader 0x5D9FB reads it. Every expected value
///     here is what RG.EXE's OWN code returned for the same bytes, run under unicorn with only its file calls stubbed
///     (the Smacker presentation package's scratch/ini_model.py and its check of these very literals), so each row
///     separates the game's parse from a plausible INI reader: the FIRST line of the section whose first token is the key
///     decides (a last-wins reader reads 1 where the game reads 0), a section is found at ANY <c>[</c> (a line-start reader
///     misses the one inside a value), the key needs no <c>=</c>, a later <c>[screen]</c> continues the search, a
///     <c>[</c> followed by a digit does not end a section, the keywords and atoi are 0x5DC70's, and the word RG.EXE
///     tests is only the low 16 bits.
/// </summary>
public sealed class RedguardSystemIniSmkInterlaceTests : IDisposable
{
    /// <summary>The retail Disc 1 install's [screen] section as the file spells it (CRLF, a blank line after it).</summary>
    private const string RetailScreen =
        "[screen]\r\ncandle_mode=2\r\ncolour_bits=8\r\nresolution=1\r\nPalette_red=0\r\nPalette_green=0\r\n" +
        "Palette_blue=0\r\nsmk_interlace=1\r\n\r\n[system]\r\ngame_bitmap=system\\powerup.gxa\r\n";

    /// <summary>The Steam depot's [screen] section: smk_interlace=0 and no blank line before [system].</summary>
    private const string SteamScreen =
        "[screen]\r\ncandle_mode=2\r\ncolour_bits=8\r\nresolution=2\r\nPalette_red=0\r\nPalette_green=0\r\n" +
        "Palette_blue=0\r\nsmk_interlace=0\r\n[system]\r\ngame_bitmap=system\\powerup.gxa\r\n";

    private readonly List<string> _directories = [];

    public void Dispose()
    {
        foreach (var directory in _directories)
        {
            try
            {
                Directory.Delete(directory, true);
            }
            catch (IOException)
            {
                // Temp cleanup only.
            }
        }
    }

    /// <summary>The shipped shapes: the retail install and the demo set 1, the Steam depot 0.</summary>
    [Fact]
    public void ShippedSectionsReadTheirValue()
    {
        Assert.Equal(1, Read(RetailScreen));
        Assert.Equal(0, Read(SteamScreen));
        Assert.Equal(0, Read(SteamScreen.Replace("smk_interlace=0\r\n", string.Empty, StringComparison.Ordinal)));
        Assert.Equal(1, Read(SteamScreen.Replace("smk_interlace=0", "smk_interlace=1", StringComparison.Ordinal)));
    }

    /// <summary>Spellings of the key and of the value RG.EXE's reader accepts, each pinned to the game's own result.</summary>
    /// <param name="line">The SMK_interlace line inside an otherwise fixed [screen] section.</param>
    /// <param name="expected">The 32-bit value RG.EXE's 0x5D9FB returned.</param>
    [Theory]
    [InlineData("SMK_INTERLACE=1", 1)]
    [InlineData("SMK_interlace=1", 1)]
    [InlineData("smk_interlace = 1", 1)]
    [InlineData("smk_interlace\t=\t1", 1)]
    [InlineData("    smk_interlace=1", 1)]
    [InlineData("smk_interlace 1", 1)]
    [InlineData("smk_interlace", 0)]
    [InlineData("smk_interlace=", 0)]
    [InlineData("smk_interlace=yes", 1)]
    [InlineData("smk_interlace=YES", 1)]
    [InlineData("smk_interlace=On", 1)]
    [InlineData("smk_interlace=true", 1)]
    [InlineData("smk_interlace=no", 0)]
    [InlineData("smk_interlace=off", 0)]
    [InlineData("smk_interlace=false", 0)]
    [InlineData("smk_interlace=0", 0)]
    [InlineData("smk_interlace=2", 2)]
    [InlineData("smk_interlace=-1", -1)]
    [InlineData("smk_interlace=+1", 1)]
    [InlineData("smk_interlace=++1", 0)]
    [InlineData("smk_interlace=--1", 0)]
    [InlineData("smk_interlace=65536", 65536)]
    [InlineData("smk_interlace=65537", 65537)]
    [InlineData("smk_interlace=4294967296", 0)]
    [InlineData("smk_interlace=0x10", 0)]
    [InlineData("smk_interlace=1abc", 1)]
    [InlineData("smk_interlace=1,0", 1)]
    [InlineData("smk_interlace=yes,no", 0)]
    [InlineData("smk_interlace=( 1", 0)]
    [InlineData("smk_interlace=, 5", 0)]
    [InlineData("smk_interlace=1 ; comment", 1)]
    [InlineData("smk_interlace=1;comment", 1)]
    [InlineData(";smk_interlace=1", 0)]
    [InlineData("smk_interlace_x=1", 0)]
    public void KeyAndValueSpellingsReadAsRgExeDoes(string line, int expected)
    {
        Assert.Equal(expected, Read("[screen]\r\ncandle_mode=2\r\n" + line + "\r\n[system]\r\nfoo=1\r\n"));
    }

    /// <summary>
    ///     How the section and the line are found, each pinned to the game's own result. The first row of each pair a
    ///     simpler reader gets wrong: the first matching line wins even when it reads 0 or is empty, a [screen] inside a
    ///     value opens the section, and a [screen] header with a leading space does not.
    /// </summary>
    /// <param name="text">The whole SYSTEM.INI.</param>
    /// <param name="expected">The 32-bit value RG.EXE's 0x5D9FB returned.</param>
    [Theory]
    [InlineData("[screen]\r\ncandle_mode=2\r\nsmk_interlace=0\r\nsmk_interlace=1\r\n[system]\r\nfoo=1\r\n", 0)]
    [InlineData("[screen]\r\ncandle_mode=2\r\nsmk_interlace=\r\nsmk_interlace=1\r\n[system]\r\nfoo=1\r\n", 0)]
    [InlineData("[screen]\ncandle_mode=2\nsmk_interlace=1\n[system]\nfoo=1\n", 1)]
    [InlineData("[SCREEN]\r\nsmk_interlace=1\r\n", 1)]
    [InlineData("[screen ]\r\nsmk_interlace=1\r\n", 1)]
    [InlineData("[ screen]\r\nsmk_interlace=1\r\n", 0)]
    [InlineData("[screen]\r\n[1]\r\nsmk_interlace=1\r\n", 1)]
    [InlineData("[screen]\r\n[other]\r\nsmk_interlace=1\r\n", 0)]
    [InlineData("[screen]\r\ncandle_mode=2\r\n[system]\r\nsmk_interlace=1\r\n", 0)]
    [InlineData("[screen]\r\ncandle_mode=2\r\n[system]\r\nfoo=1\r\n[screen]\r\nsmk_interlace=1\r\n", 1)]
    [InlineData("[system]\r\nfoo=[screen]\r\nsmk_interlace=1\r\n", 1)]
    [InlineData("[system]\r\nfoo=1\r\n", 0)]
    [InlineData("", 0)]
    public void SectionsAndLinesAreFoundAsRgExeFindsThem(string text, int expected)
    {
        Assert.Equal(expected, Read(text));
    }

    /// <summary>A NUL ends the game's image: a key after it is never seen (the control reads it without the NUL).</summary>
    [Fact]
    public void ANulEndsTheFile()
    {
        const string text = "[screen]\r\ncandle_mode=2\r\n\0smk_interlace=1\r\n";

        Assert.Equal(0, Read(text));
        Assert.Equal(1, Read(text.Replace("\0", string.Empty, StringComparison.Ordinal)));
    }

    /// <summary>
    ///     RG.EXE stores the low 16 bits and tests that word: 65536 plays as 0 (line-doubled), 65537 as 1 and -1 as 65535
    ///     (black lines). The near miss, the 32-bit value, would call 65536 non-zero.
    /// </summary>
    [Fact]
    public void OnlyTheLowSixteenBitsAreTheWord()
    {
        Assert.Equal(0, new RedguardSmkInterlace(null, 65536, null).Word);
        Assert.Equal(1, new RedguardSmkInterlace(null, 65537, null).Word);
        Assert.Equal(65535, new RedguardSmkInterlace(null, -1, null).Word);
        Assert.NotEqual(0, new RedguardSmkInterlace(null, 65536, null).Value);
    }

    /// <summary>
    ///     An install's SYSTEM.INI is read at its root with its path kept; without one the setting is the named
    ///     missing-key default 0, with no path.
    /// </summary>
    [Fact]
    public void ReadSmkInterlace_ReadsTheInstallsFileOrTakesTheMissingKeyDefault()
    {
        var root = NewRoot();
        File.WriteAllText(Path.Combine(root, RedguardSystemIni.FileName), RetailScreen, Encoding.Latin1);

        var found = RedguardSystemIni.ReadSmkInterlace(root);
        Assert.Equal(Path.Combine(root, RedguardSystemIni.FileName), found.SystemIniPath);
        Assert.Equal(1, found.Value);
        Assert.Null(found.ReadFailure);

        File.Delete(Path.Combine(root, RedguardSystemIni.FileName));
        var missing = RedguardSystemIni.ReadSmkInterlace(root);
        Assert.Null(missing.SystemIniPath);
        Assert.Equal(RedguardSystemIni.SmkInterlaceWithoutSystemIni, missing.Value);
        Assert.Equal(0, RedguardSystemIni.SmkInterlaceWithoutSystemIni);
        Assert.Equal(missing, RedguardSystemIni.ReadSmkInterlace(null));
    }

    /// <summary>The rtx_filename reader is unchanged by the second key: a SYSTEM.INI holding both reads both.</summary>
    [Fact]
    public void TheTextDatabaseKeyAndTheMovieKeyReadSideBySide()
    {
        const string text = "[screen]\r\nsmk_interlace=1\r\n[system]\r\nrtx_filename=ENGDEMO.RTX\r\n";

        Assert.Equal("ENGDEMO.RTX", RedguardSystemIni.TextDatabaseNameOf(text));
        Assert.Equal(1, Read(text));
    }

    /// <summary>Reads SMK_interlace from text written as the file's Latin-1 bytes.</summary>
    private static int Read(string text) => RedguardSystemIni.SmkInterlaceOf(Encoding.Latin1.GetBytes(text));

    private string NewRoot()
    {
        var directory = Path.Combine(Path.GetTempPath(), "bmt-rgsmk-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _directories.Add(directory);
        return directory;
    }
}
