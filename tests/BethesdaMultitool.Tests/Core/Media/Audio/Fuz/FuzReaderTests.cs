using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Media.Audio.Fuz;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Audio.Fuz;

/// <summary>Byte-level FUZ framing over hand-authored containers; no game asset is needed.</summary>
public sealed class FuzReaderTests
{
    /// <summary>
    ///     The hand-spelled 36-byte container splits at 12 + the declared LIP length: four LIP bytes, then the 20-byte
    ///     RIFF XWMA stream. Every expected value is read off the fixture's literal bytes.
    /// </summary>
    [Fact]
    public void SplitsTheHandAuthoredContainerAtTheDeclaredLipLength()
    {
        var bytes = FuzFixture.Minimal();

        var document = FuzReader.Read(bytes, TestContext.Current.CancellationToken);

        Assert.Equal(1u, document.Version);
        Assert.Equal(12, document.LipOffset);
        Assert.Equal(4, document.LipLength);
        Assert.True(document.HasLip);
        Assert.Equal(new byte[] { 0x01, 0x00, 0x00, 0x00 }, document.Lip.ToArray());
        Assert.Equal(16, document.AudioOffset);
        Assert.Equal(20, document.AudioLength);
        Assert.Equal(FuzFixture.MinimalAudio(), document.Audio.ToArray());
        Assert.Equal("XWMA", document.AudioFormType);
        Assert.Equal(36, document.EncodedSize);
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)), document.SourceHash);
    }

    /// <summary>A zero LIP length (1,068 retail Skyrim - Voices.bsa members) puts the audio directly after the header.</summary>
    [Fact]
    public void EmptyLipPlacesTheAudioRightAfterTheHeader()
    {
        var bytes = FuzFixture.Compose(1, 0, [], FuzFixture.MinimalAudio());

        var document = FuzReader.Read(bytes, TestContext.Current.CancellationToken);

        Assert.False(document.HasLip);
        Assert.Equal(0, document.LipLength);
        Assert.Equal(12, document.AudioOffset);
        Assert.Equal(FuzFixture.MinimalAudio(), document.Audio.ToArray());
    }

    /// <summary>
    ///     LIP bytes that form a complete, exactly tiling RIFF header do not move the boundary. Wrong reading rejected: a
    ///     reader that located the audio by searching for the first "RIFF" would accept this container too (the decoy
    ///     opens at byte 12 and its size word ends at the container's end), but with an empty LIP and a 36-byte audio
    ///     stream; the declared length puts 16 LIP bytes before the 20-byte stream.
    /// </summary>
    [Fact]
    public void DecoyRiffInsideTheLipDoesNotMoveTheBoundary()
    {
        var decoy = FuzFixture.DecoyLip();
        var bytes = FuzFixture.Compose(1, (uint)decoy.Length, decoy, FuzFixture.MinimalAudio());
        Assert.Equal(48, bytes.Length);
        Assert.Equal(bytes.Length - 12, BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(16)) + 8);

        var document = FuzReader.Read(bytes, TestContext.Current.CancellationToken);

        Assert.Equal(decoy, document.Lip.ToArray());
        Assert.Equal(28, document.AudioOffset);
        Assert.Equal(FuzFixture.MinimalAudio(), document.Audio.ToArray());
    }

    /// <summary>Another magic, including the byte-reversed "EZUF" a big-endian writer would produce, is not a FUZ.</summary>
    [Theory]
    [InlineData("FUZZ")]
    [InlineData("EZUF")]
    [InlineData("RIFF")]
    public void RejectsAnotherMagic(string magic)
    {
        var bytes = FuzFixture.Minimal();
        for (var index = 0; index < 4; index++)
        {
            bytes[index] = (byte)magic[index];
        }

        var exception = Assert.Throws<InvalidDataException>(() => FuzReader.Read(bytes, TestContext.Current.CancellationToken));
        Assert.Contains("FUZE", exception.Message, StringComparison.Ordinal);
    }

    /// <summary>Only version 1 was measured; 0, 2 and the byte-swapped 0x01000000 are reported unsupported.</summary>
    [Theory]
    [InlineData(0u)]
    [InlineData(2u)]
    [InlineData(0x01000000u)]
    public void RejectsAnUnmeasuredVersion(uint version)
    {
        var bytes = FuzFixture.Minimal();
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), version);

        Assert.Throws<NotSupportedException>(() => FuzReader.Read(bytes, TestContext.Current.CancellationToken));
    }

    /// <summary>
    ///     A LIP length one past the remaining bytes overruns; the length that consumes every remaining byte leaves no
    ///     audio, which is reported as a missing RIFF stream rather than an empty one.
    /// </summary>
    [Fact]
    public void RejectsALipLengthThatLeavesNoRiffStream()
    {
        var overrun = FuzFixture.Minimal();
        BinaryPrimitives.WriteUInt32LittleEndian(overrun.AsSpan(8), 25);
        var consumed = FuzFixture.Minimal();
        BinaryPrimitives.WriteUInt32LittleEndian(consumed.AsSpan(8), 24);
        var bigEndian = FuzFixture.Minimal();
        BinaryPrimitives.WriteUInt32BigEndian(bigEndian.AsSpan(8), 4);

        var overrunError = Assert.Throws<InvalidDataException>(() => FuzReader.Read(overrun, TestContext.Current.CancellationToken));
        var consumedError = Assert.Throws<InvalidDataException>(() => FuzReader.Read(consumed, TestContext.Current.CancellationToken));
        Assert.Throws<InvalidDataException>(() => FuzReader.Read(bigEndian, TestContext.Current.CancellationToken));

        Assert.Contains("only 24", overrunError.Message, StringComparison.Ordinal);
        Assert.Contains("RIFF", consumedError.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The RIFF size must end exactly at the end of the container (as it does on all 150,830 measured retail members):
    ///     one byte short, one byte long, a trailing byte after an otherwise exact stream, and a non-RIFF stream all fail.
    ///     Control: the unchanged fixture passes, so each failure is the single change it makes.
    /// </summary>
    [Fact]
    public void RejectsAudioThatDoesNotTileTheContainerExactly()
    {
        var shortSize = FuzFixture.Minimal();
        BinaryPrimitives.WriteUInt32LittleEndian(shortSize.AsSpan(20), 11);
        var longSize = FuzFixture.Minimal();
        BinaryPrimitives.WriteUInt32LittleEndian(longSize.AsSpan(20), 13);
        byte[] trailing = [.. FuzFixture.Minimal(), 0x00];
        var notRiff = FuzFixture.Minimal();
        notRiff[16] = (byte)'R';
        notRiff[17] = (byte)'I';
        notRiff[18] = (byte)'F';
        notRiff[19] = (byte)'X';

        Assert.Throws<InvalidDataException>(() => FuzReader.Read(shortSize, TestContext.Current.CancellationToken));
        Assert.Throws<InvalidDataException>(() => FuzReader.Read(longSize, TestContext.Current.CancellationToken));
        Assert.Throws<InvalidDataException>(() => FuzReader.Read(trailing, TestContext.Current.CancellationToken));
        Assert.Throws<InvalidDataException>(() => FuzReader.Read(notRiff, TestContext.Current.CancellationToken));
        Assert.Equal(20, FuzReader.Read(FuzFixture.Minimal(), TestContext.Current.CancellationToken).AudioLength);
    }

    /// <summary>Every prefix shorter than the 12-byte header is truncated, including an empty input.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(11)]
    public void RejectsATruncatedHeader(int length)
    {
        var bytes = FuzFixture.Minimal()[..length];

        Assert.Throws<InvalidDataException>(() => FuzReader.Read(bytes, TestContext.Current.CancellationToken));
    }

    /// <summary>The document owns copies: changing the caller's buffer afterwards does not reach either payload.</summary>
    [Fact]
    public void PayloadsAreCopiesOfTheSource()
    {
        var bytes = FuzFixture.Minimal();
        var document = FuzReader.Read(bytes, TestContext.Current.CancellationToken);

        Array.Clear(bytes);

        Assert.Equal(new byte[] { 0x01, 0x00, 0x00, 0x00 }, document.Lip.ToArray());
        Assert.Equal(FuzFixture.MinimalAudio(), document.Audio.ToArray());
    }

    /// <summary>
    ///     A file read matches the span read; a file over the size bound is refused from its length alone, before any
    ///     byte is read; a canceled token stops a read.
    /// </summary>
    [Fact]
    public async Task FileReadMatchesSpanReadAndIsBounded()
    {
        var directory = Directory.CreateTempSubdirectory("bmt-fuz-reader-");
        try
        {
            var path = Path.Combine(directory.FullName, "line.fuz");
            await File.WriteAllBytesAsync(path, FuzFixture.Minimal(), TestContext.Current.CancellationToken);
            var oversized = Path.Combine(directory.FullName, "oversized.fuz");
            await using (var stream = new FileStream(oversized, FileMode.CreateNew, FileAccess.Write))
            {
                stream.SetLength(FuzReader.MaximumEncodedBytes + 1L);
            }

            var fromFile = await FuzReader.ReadFileAsync(path, TestContext.Current.CancellationToken);
            var fromSpan = FuzReader.Read(FuzFixture.Minimal(), TestContext.Current.CancellationToken);

            Assert.Equal(fromSpan.SourceHash, fromFile.SourceHash);
            Assert.Equal(fromSpan.Lip.ToArray(), fromFile.Lip.ToArray());
            Assert.Equal(fromSpan.Audio.ToArray(), fromFile.Audio.ToArray());
            await Assert.ThrowsAsync<NotSupportedException>(() =>
                FuzReader.ReadFileAsync(oversized, TestContext.Current.CancellationToken));
            using var cancellation = new CancellationTokenSource();
            await cancellation.CancelAsync();
            Assert.Throws<OperationCanceledException>(() => FuzReader.Read(FuzFixture.Minimal(), cancellation.Token));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => FuzReader.ReadFileAsync(path, cancellation.Token));
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
