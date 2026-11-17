using System.Text;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.DiscImage;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Archives;

/// <summary>
///     The archive probe chain's last word: a file no step claims is named in one plain sentence instead of the
///     Gamebryo BSA reader's magic message; a cue sheet whose track file is missing names that file; a file that has
///     the BSA magic keeps the BSA reader's own message; the exception types are the ones the BSA fallback threw.
///     Every file is written here and every expected sentence is a literal, so no check compares the code with itself.
///     The .ima of a floppy length that is no FAT12 volume is FatImageBackendTests.NotFat12_FallsToTheNextProbeStep;
///     the empty file is ArchiveCommandFailureTests.OpeningAnEmptyFile_KeepsTheExceptionTypeCallersCatch.
/// </summary>
public sealed class ArchiveProbeLastWordTests : IDisposable
{
    private const string RawTrack = "  TRACK 01 MODE1/2352";
    private const string FirstIndex = "    INDEX 01 00:00:00";

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("bmt-last-word-");

    public void Dispose()
    {
        _directory.Delete(true);
    }

    /// <summary>
    ///     A text file is named as no archive. Near misses: the BSA fallback's "Invalid BSA magic: expected 'BSA\0',
    ///     got 'Hell'"; a sentence with the full path or without the name.
    /// </summary>
    [Fact]
    public void ATextFile_IsNamedAsNoArchive()
    {
        var path = Write("notes.txt", "Hello, this is plain text."u8.ToArray());

        var error = Assert.Throws<InvalidDataException>(() =>
        {
            using var handle = ArchiveReader.Open(path);
        });

        Assert.Equal("'notes.txt' does not open as any archive or disc image this app reads.", error.Message);
    }

    /// <summary>
    ///     A cue sheet whose one track file is not beside it names that file, the one thing a person can fix. Near
    ///     misses: the old "got 'FILE'"; the general sentence (no reason given where the chain knows one).
    /// </summary>
    [Fact]
    public void ACueWhoseTrackFileIsMissing_NamesIt()
    {
        var cue = WriteLines("game.cue", "FILE \"game (Track 1).bin\" BINARY", RawTrack, FirstIndex);

        var error = Assert.Throws<InvalidDataException>(() =>
        {
            using var handle = ArchiveReader.Open(cue);
        });

        Assert.Equal("'game.cue' names 'game (Track 1).bin', which is not beside it.", error.Message);
        Assert.Equal("game (Track 1).bin", DiscImageBackend.MissingCueFile(cue));
    }

    /// <summary>
    ///     Of two files a sheet names, the one that is missing is named: the data track's file is there, the audio
    ///     track's is not. Near miss: naming the sheet's first FILE line without asking whether it exists.
    /// </summary>
    [Fact]
    public void ACueWithOneOfItsTwoFilesMissing_NamesTheMissingOne()
    {
        Write("disc (Track 1).bin", new byte[2352]);
        var cue = WriteLines("disc.cue", "FILE \"disc (Track 1).bin\" BINARY", RawTrack, FirstIndex,
            "FILE \"disc (Track 2).bin\" BINARY", "  TRACK 02 AUDIO", FirstIndex);

        var error = Assert.Throws<InvalidDataException>(() =>
        {
            using var handle = ArchiveReader.Open(cue);
        });

        Assert.Equal("'disc.cue' names 'disc (Track 2).bin', which is not beside it.", error.Message);
    }

    /// <summary>
    ///     A sheet whose files all exist but that holds no data track (an audio CD) is refused by the disc step for
    ///     that reason, which the chain does not state: it gets the general sentence. Near miss: a missing-file
    ///     reason invented for a sheet whose files are all there.
    /// </summary>
    [Fact]
    public void ACueWhoseFilesAllExist_GetsTheGeneralSentence()
    {
        Write("music.bin", new byte[2352]);
        var cue = WriteLines("music.cue", "FILE \"music.bin\" BINARY", "  TRACK 01 AUDIO", FirstIndex);

        var error = Assert.Throws<InvalidDataException>(() =>
        {
            using var handle = ArchiveReader.Open(cue);
        });

        Assert.Equal("'music.cue' does not open as any archive or disc image this app reads.", error.Message);
        Assert.Null(DiscImageBackend.MissingCueFile(cue));
    }

    /// <summary>
    ///     A sheet naming a file in a folder below it names it as the sheet writes it, folder included; a sheet naming
    ///     a rooted path names that whole path (Path.Combine kept it as written). Near misses: the bare file name
    ///     (the folder dropped); the sheet's own folder left in front of the name; a prefix cut from a rooted path.
    /// </summary>
    [Fact]
    public void ACueNamingAFileBelowItOrARootedPath_NamesItAsWritten()
    {
        var below = WriteLines("below.cue", "FILE \"tracks\\game.bin\" BINARY", RawTrack, FirstIndex);
        // Outside the sheet's folder, so no prefix of the sheet's folder could be cut from it; it does not exist.
        var rooted = Path.Combine(Path.GetTempPath(), "bmt-absent-" + Guid.NewGuid().ToString("N"), "game.bin");
        var elsewhere = WriteLines("rooted.cue", "FILE \"" + rooted + "\" BINARY", RawTrack, FirstIndex);

        Assert.Equal("tracks\\game.bin", DiscImageBackend.MissingCueFile(below));
        Assert.Equal(rooted, DiscImageBackend.MissingCueFile(elsewhere));
        var error = Assert.Throws<InvalidDataException>(() =>
        {
            using var handle = ArchiveReader.Open(below);
        });
        Assert.Equal("'below.cue' names 'tracks\\game.bin', which is not beside it.", error.Message);
    }

    /// <summary>
    ///     A sheet written in Windows-1252 whose name has an accent ("Caf" and 0xE9) is decoded as UTF-8, so the name
    ///     reads with U+FFFD and File.Exists misses a file that is beside it: no reason is given, the general
    ///     sentence is. Near miss: "'cafe.cue' names 'Caf(U+FFFD).bin', which is not beside it." for a file
    ///     that exists.
    /// </summary>
    [Fact]
    public void ACueWhoseMissingNameDecodedWithAReplacementCharacter_GetsTheGeneralSentence()
    {
        Write("Café.bin", new byte[2352]);
        var sheet = "FILE \"Café.bin\" BINARY\r\n" + RawTrack + "\r\n" + FirstIndex + "\r\n";
        var cue = Write("cafe.cue", Encoding.Latin1.GetBytes(sheet));

        var error = Assert.Throws<InvalidDataException>(() =>
        {
            using var handle = ArchiveReader.Open(cue);
        });

        Assert.Null(DiscImageBackend.MissingCueFile(cue));
        Assert.Equal("'cafe.cue' does not open as any archive or disc image this app reads.", error.Message);
    }

    /// <summary>
    ///     A ".cue" longer than 1 MiB is not read a second time for a reason, even when its first lines name a missing
    ///     file: the general sentence. The sheet is padded past the bound with REM lines, which the reader skips.
    ///     Near miss: an unbounded re-read, which names 'game.bin'.
    /// </summary>
    [Fact]
    public void ACueLongerThanTheBound_GetsTheGeneralSentence()
    {
        var lines = new List<string> { "FILE \"game.bin\" BINARY", RawTrack, FirstIndex };
        var padding = "REM " + new string('x', 1020);
        while (lines.Count < 1100)
        {
            lines.Add(padding);
        }

        var cue = WriteLines("large.cue", lines.ToArray());

        Assert.True(new FileInfo(cue).Length > (1L << 20), "The padded sheet is not over 1 MiB.");
        Assert.Null(DiscImageBackend.MissingCueFile(cue));
        var error = Assert.Throws<InvalidDataException>(() =>
        {
            using var handle = ArchiveReader.Open(cue);
        });
        Assert.Equal("'large.cue' does not open as any archive or disc image this app reads.", error.Message);
    }

    /// <summary>
    ///     A file of one to three bytes gets the same sentence as the type the BSA fallback's first read threw, an
    ///     <see cref="EndOfStreamException" /> (an <see cref="IOException" />), so a caller that catches only I/O
    ///     errors still does. Near misses: an <see cref="InvalidDataException" />, which is no
    ///     <see cref="IOException" />; the runtime's "Unable to read beyond the end of the stream.".
    /// </summary>
    [Fact]
    public void AFileShorterThanFourBytes_KeepsTheEndOfStreamType()
    {
        var path = Write("tiny.txt", "ab"u8.ToArray());

        var error = Assert.Throws<EndOfStreamException>(() =>
        {
            using var handle = ArchiveReader.Open(path);
        });

        Assert.Equal("'tiny.txt' does not open as any archive or disc image this app reads.", error.Message);
    }

    /// <summary>
    ///     A file WITH the BSA magic and a broken header (version 200) keeps the BSA reader's own message: step 2
    ///     claims it before the last word is reached. Near miss: the last word asked ahead of step 2, or one that
    ///     rewords every refusal.
    /// </summary>
    [Fact]
    public void ABrokenBsa_KeepsTheBsaReadersMessage()
    {
        var bytes = new byte[36];
        Encoding.ASCII.GetBytes("BSA\0").CopyTo(bytes, 0);
        bytes[4] = 200;
        var path = Write("broken.bsa", bytes);

        var error = Assert.Throws<InvalidDataException>(() =>
        {
            using var handle = ArchiveReader.Open(path);
        });

        Assert.Equal("Invalid BSA version: 200 (expected 103-105)", error.Message);
    }

    /// <summary>
    ///     A path with no file behind it still reports the missing file, as the fallback's reader did when it opened
    ///     it. Near miss: a last word that decides from what it knows of the path before opening the file, and so
    ///     calls a missing file "not an archive".
    /// </summary>
    [Fact]
    public void AMissingFile_ReportsTheMissingFile()
    {
        var path = Path.Combine(_directory.FullName, "absent.xyz");

        Assert.Throws<FileNotFoundException>(() =>
        {
            using var handle = ArchiveReader.Open(path);
        });
    }

    private string Write(string name, byte[] bytes)
    {
        var path = Path.Combine(_directory.FullName, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private string WriteLines(string name, params string[] lines)
    {
        var path = Path.Combine(_directory.FullName, name);
        File.WriteAllLines(path, lines);
        return path;
    }
}
