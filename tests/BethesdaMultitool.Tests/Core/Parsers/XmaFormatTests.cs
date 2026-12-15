using BethesdaMultitool.Core.Formats.Xma;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Parsers;

/// <summary>
///     Tests for XmaFormat.
/// </summary>
public class XmaFormatTests
{
    private readonly XmaFormat _parser = new();

    #region Magic Bytes Tests

    [Theory]
    [InlineData(true, (ushort)0x0165)] // XMA2 chunk variant
    [InlineData(false, (ushort)0x0165)] // fmt chunk + XMA format tag
    [InlineData(false, (ushort)0x0166)] // fmt chunk + XMA2 format tag
    public void ParseHeader_ValidRiffWaveXma_ReturnsXmaResult(bool useXma2Chunk, ushort formatTag)
    {
        var data = CreateXmaHeader(useXma2Chunk, formatTag);

        var result = _parser.Parse(data);

        Assert.NotNull(result);
        Assert.Equal("XMA", result.Format);
    }

    [Fact]
    public void ParseHeader_InvalidMagic_ReturnsNull()
    {
        // Arrange
        var data = new byte[64];
        "XXXX"u8.CopyTo(data.AsSpan(0));

        // Act
        var result = _parser.Parse(data);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void ParseHeader_RiffButNotWave_ReturnsNull()
    {
        // Arrange - RIFF but AVI format instead of WAVE
        var data = new byte[64];
        "RIFF"u8.CopyTo(data.AsSpan(0));
        WriteUInt32Le(data, 4, 1000);
        "AVI "u8.CopyTo(data.AsSpan(8));

        // Act
        var result = _parser.Parse(data);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void ParseHeader_RiffWave_ButNotXma_ReturnsNull()
    {
        // Arrange - RIFF WAVE with PCM format (not XMA)
        var data = CreateXmaHeader(false, 0x0001); // PCM

        // Act
        var result = _parser.Parse(data);

        // Assert
        Assert.Null(result);
    }

    #endregion

    #region Size Tests

    [Fact]
    public void ParseHeader_ReturnsCorrectFileSize()
    {
        // Arrange - RIFF size of 5000 means total file size of 5008 (size + 8)
        var data = CreateXmaHeader(riffSize: 5000);

        // Act
        var result = _parser.Parse(data);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(5008, result.EstimatedSize);
    }

    [Fact]
    public void Parse_ChunksAfterTheAudio_BelongToTheFile()
    {
        // XMA1 keeps its seek chunk after the audio; a carve that stops at the audio's end loses it.
        var file = CreateXma1File();

        var result = _parser.Parse([.. file, .. new byte[256]]);

        Assert.NotNull(result);
        Assert.Equal(file.Length, result.EstimatedSize);
    }

    [Fact]
    public void Parse_AnotherFileInsideTheDeclaredSize_EndsAtTheAudio()
    {
        var file = CreateXma1File();
        "DDS "u8.CopyTo(file.AsSpan(Xma1AudioEnd));

        var result = _parser.Parse(file);

        Assert.NotNull(result);
        Assert.Equal(Xma1AudioEnd, result.EstimatedSize);
    }

    [Fact]
    public void Parse_DeclaredSizePastTheBytesInView_EndsAtTheAudio()
    {
        var file = CreateXma1File();

        var result = _parser.Parse(file.AsSpan(0, file.Length - 1));

        Assert.NotNull(result);
        Assert.Equal(Xma1AudioEnd, result.EstimatedSize);
    }

    [Fact]
    public void Parse_DamagedAudioSize_EndsWhereTheRiffDoes()
    {
        var file = CreateXma1File();
        WriteUInt32Le(file, Xma1DataChunk + 4, 0x46000800); // one damaged byte: 0x00000800 was stored

        var result = _parser.Parse([.. file, .. new byte[256]]);

        Assert.NotNull(result);
        Assert.Equal(file.Length, result.EstimatedSize);
    }

    [Theory]
    [InlineData(20u)] // size < 44 is invalid
    [InlineData(150u * 1024 * 1024)] // size > 100MB is invalid
    public void ParseHeader_InvalidSize_ReturnsNull(uint riffSize)
    {
        var data = CreateXmaHeader(riffSize: riffSize);

        var result = _parser.Parse(data);

        Assert.Null(result);
    }

    #endregion

    #region Metadata Tests

    [Fact]
    public void ParseHeader_SetsIsXmaMetadata()
    {
        // Arrange
        var data = CreateXmaHeader();

        // Act
        var result = _parser.Parse(data);

        // Assert
        Assert.NotNull(result);
        Assert.True((bool)result.Metadata["isXma"]);
    }

    [Fact]
    public void ParseHeader_WithFmtChunk_IncludesFormatTag()
    {
        // Arrange
        var data = CreateXmaHeader(false);

        // Act
        var result = _parser.Parse(data);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(0x0165, result.Metadata["formatTag"]);
    }

    #endregion

    #region Helper Methods

    private const int Xma1DataChunk = 12 + 8 + 32;
    private const int Xma1AudioEnd = Xma1DataChunk + 8 + 2048;

    /// <summary>One packet of XMA1 as the New Vegas dumps hold it: fmt, data, then a 12-byte seek chunk.</summary>
    private static byte[] CreateXma1File()
    {
        var file = new byte[Xma1AudioEnd + 8 + 12];
        "RIFF"u8.CopyTo(file);
        WriteUInt32Le(file, 4, (uint)file.Length - 8);
        "WAVEfmt "u8.CopyTo(file.AsSpan(8));
        WriteUInt32Le(file, 16, 32);
        WriteUInt16Le(file, 20, 0x0165);
        "data"u8.CopyTo(file.AsSpan(Xma1DataChunk));
        WriteUInt32Le(file, Xma1DataChunk + 4, 2048);
        "seek"u8.CopyTo(file.AsSpan(Xma1AudioEnd));
        WriteUInt32Le(file, Xma1AudioEnd + 4, 12);
        return file;
    }

    private static byte[] CreateXmaHeader(
        bool useXma2Chunk = true,
        ushort formatTag = 0x0165,
        uint riffSize = 10000)
    {
        var data = new byte[256];

        // RIFF header
        "RIFF"u8.CopyTo(data.AsSpan(0));
        WriteUInt32Le(data, 4, riffSize);
        "WAVE"u8.CopyTo(data.AsSpan(8));

        var chunkOffset = 12;

        if (useXma2Chunk)
        {
            // XMA2 chunk
            "XMA2"u8.CopyTo(data.AsSpan(chunkOffset));
            WriteUInt32Le(data, chunkOffset + 4, 32); // chunk size
            chunkOffset += 40;
        }
        else
        {
            // fmt chunk with XMA format tag
            "fmt "u8.CopyTo(data.AsSpan(chunkOffset));
            WriteUInt32Le(data, chunkOffset + 4, 16); // chunk size
            WriteUInt16Le(data, chunkOffset + 8, formatTag);
            chunkOffset += 24;
        }

        // data chunk
        "data"u8.CopyTo(data.AsSpan(chunkOffset));
        WriteUInt32Le(data, chunkOffset + 4, riffSize - (uint)chunkOffset);

        return data;
    }

    private static void WriteUInt32Le(byte[] data, int offset, uint value)
    {
        data[offset] = (byte)(value & 0xFF);
        data[offset + 1] = (byte)((value >> 8) & 0xFF);
        data[offset + 2] = (byte)((value >> 16) & 0xFF);
        data[offset + 3] = (byte)((value >> 24) & 0xFF);
    }

    private static void WriteUInt16Le(byte[] data, int offset, ushort value)
    {
        data[offset] = (byte)(value & 0xFF);
        data[offset + 1] = (byte)((value >> 8) & 0xFF);
    }

    #endregion
}