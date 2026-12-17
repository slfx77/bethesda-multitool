using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Core.Formats.Redguard;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Archives;

/// <summary>
///     Redguard's effect bank opened as an archive (<see cref="RedguardSfxBackend" />), on the synthetic bank of
///     <see cref="RedguardSfxFileTests" />: the sounds' names and order, and each one handed over as a WAV of its own
///     rate and depth. Near miss: the stored record, whose 27-byte header no player reads.
/// </summary>
public sealed class RedguardSfxBackendTests : IDisposable
{
    private static readonly byte[] Deep = [0x10, 0x00, 0xF0, 0xFF, 0x00, 0x40];
    private static readonly byte[] Shallow = [0x80, 0x90, 0x70];

    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-sfx-backend-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>The probe chain opens the bank; a sound's WAV states its record's own rate and depth.</summary>
    [Fact]
    public void Bank_ListsItsSoundsByPositionAndHandsOverWaves()
    {
        var path = Write("MAIN.SFX", RedguardSfxFileTests.Bank(RedguardSfxFile.RetailBanner,
            RedguardSfxFileTests.Sound(22050, 1, Deep), RedguardSfxFileTests.Sound(11025, 0, Shallow)));

        using var reader = ArchiveReader.Open(path);
        var entries = reader.ListFiles();
        var deep = reader.ReadFile("sfx_000.wav")!;
        var shallow = reader.ReadFile("sfx_001.wav")!;

        Assert.Equal("SFX (Redguard)", reader.FormatName);
        Assert.Equal(["sfx_000.wav", "sfx_001.wav"], entries.Select(static entry => entry.FullPath));
        Assert.Equal((22050, 16, 6), Header(deep));
        Assert.Equal((11025, 8, 3), Header(shallow));
        Assert.Equal(Deep, deep.AsSpan(44, 6));
        Assert.Equal(Shallow, shallow.AsSpan(44, 3));
        Assert.Equal([50L, 47L], entries.Select(static entry => entry.Size));
    }

    /// <summary>A bank whose last sound is cut short is claimed, and the reason it does not open is said.</summary>
    [Fact]
    public void TruncatedBank_IsRefusedByItsOwnReader()
    {
        var whole = RedguardSfxFileTests.Bank(RedguardSfxFile.RetailBanner, RedguardSfxFileTests.Sound(22050, 1, Deep));
        var path = Write("CUT.SFX", whole[..^12]);

        Assert.True(RedguardSfxBackend.TryProbe(path));
        Assert.Throws<InvalidDataException>(() => RedguardSfxBackend.Open(path));
    }

    /// <summary>Another file, and one shorter than a chunk header, are not claimed.</summary>
    [Fact]
    public void OtherFiles_AreNotClaimed()
    {
        Assert.False(RedguardSfxBackend.TryProbe(Write("WAVE.SFX", "RIFFxxxxWAVEfmt "u8.ToArray())));
        Assert.False(RedguardSfxBackend.TryProbe(Write("SHORT.SFX", "FXH"u8.ToArray())));
    }

    private static (int Rate, int Bits, int Length) Header(byte[] wave)
    {
        return (BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(24)),
            BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(34)),
            BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(40)));
    }

    private string Write(string name, byte[] bytes)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }
}
