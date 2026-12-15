using BethesdaMultitool.Core.Carving;
using BethesdaMultitool.Core.Formats;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Carving;

/// <summary>
///     The carver reserves each carved file's name with an empty file before writing it
///     (CarveExtractor.BuildOutputPath). A file converted on the way (XMA to WAV, DDX to DDS, a NIF's endian
///     conversion) is written to its converter's folder instead, and its reservation used to stay behind empty: a carve
///     of Fallout_Release_Beta.xex2.dmp left 130 empty .xma files in audio beside the 130 WAV files the manifest named.
/// </summary>
public sealed class CarveWriterReservationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"CarveWriterReservationTests_{Guid.NewGuid():N}");

    public CarveWriterReservationTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    [Fact]
    public async Task AConvertedFile_LeavesNoEmptyReservationBehind()
    {
        CarveEntry? entry = null;
        var writer = new CarveWriter(Converters(succeeds: true), true, false, e => entry = e);
        var reserved = Reserve("audio", "0060021D.xma");

        await writer.WriteFileAsync(new WriteFileParams(reserved, [1, 2, 3, 4], 0x0060021D, "xma", 4, null, null));

        Assert.NotNull(entry);
        Assert.Equal("0060021D.wav", entry.Filename);
        Assert.Equal([9, 9], await File.ReadAllBytesAsync(Path.Combine(_root, "audio_wav", "0060021D.wav"), Token));
        Assert.False(File.Exists(reserved), "The empty reservation of a converted file is still in the output.");
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_root, "audio")));
    }

    [Fact]
    public async Task AFileWhoseConversionFails_IsWrittenIntoItsReservation()
    {
        CarveEntry? entry = null;
        var writer = new CarveWriter(Converters(succeeds: false), true, false, e => entry = e);
        var reserved = Reserve("audio", "007600ED.xma");

        await writer.WriteFileAsync(new WriteFileParams(reserved, [1, 2, 3, 4], 0x007600ED, "xma", 4, null, null));

        Assert.NotNull(entry);
        Assert.Equal("007600ED.xma", entry.Filename);
        Assert.Equal([1, 2, 3, 4], await File.ReadAllBytesAsync(reserved, Token));
        Assert.False(Directory.Exists(Path.Combine(_root, "audio_wav")));
    }

    [Fact]
    public async Task AFileWithContentAtTheReservedName_IsNeverDeleted()
    {
        var writer = new CarveWriter(Converters(succeeds: true), true, false, _ => { });
        var reserved = Reserve("audio", "00766151.xma");
        await File.WriteAllBytesAsync(reserved, [7], Token);

        await writer.WriteFileAsync(new WriteFileParams(reserved, [1, 2, 3, 4], 0x00766151, "xma", 4, null, null));

        Assert.Equal([7], await File.ReadAllBytesAsync(reserved, Token));
        Assert.True(File.Exists(Path.Combine(_root, "audio_wav", "00766151.wav")));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static Dictionary<string, IFileConverter> Converters(bool succeeds) =>
        new() { ["xma"] = new WaveConverter(succeeds) };

    /// <summary>Creates the empty file the extractor reserves a carved file's name with.</summary>
    private string Reserve(string folder, string name)
    {
        var directory = Path.Combine(_root, folder);
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name);
        using (new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
        }

        return path;
    }

    /// <summary>Stands in for the XMA converter: its output goes to audio_wav as .wav.</summary>
    private sealed class WaveConverter(bool succeeds) : IFileConverter
    {
        public string TargetExtension => ".wav";
        public string TargetFolder => "audio_wav";
        public bool IsInitialized => true;
        public int ConvertedCount => 0;
        public int FailedCount => 0;

        public bool CanConvert(string signatureId, IReadOnlyDictionary<string, object>? metadata) => true;

        public Task<ConversionResult> ConvertAsync(byte[] data, IReadOnlyDictionary<string, object>? metadata = null) =>
            Task.FromResult(succeeds
                ? new ConversionResult { Success = true, OutputData = [9, 9] }
                : ConversionResult.Failure("stand-in failure"));

        public bool Initialize(bool verbose = false, Dictionary<string, object>? options = null) => true;
    }
}
