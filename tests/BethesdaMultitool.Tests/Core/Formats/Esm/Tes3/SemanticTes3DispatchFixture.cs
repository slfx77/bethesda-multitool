using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Tes3;

/// <summary>
///     Builds two independently specified TES3 float records with four-byte subrecord sizes, written from the
///     documented layout (16-byte record header, 8-byte subrecord header) rather than by a production writer.
/// </summary>
internal static class SemanticTes3DispatchFixture
{
    /// <summary>Returns source bytes and exact descriptors without invoking a production scanner.</summary>
    internal static (byte[] Bytes, EsmRecordScanResult Scan) Create()
    {
        var first = FloatSetting("fDispatchFirst", -1.25f);
        var second = FloatSetting("fDispatchSecond", 7.5f);
        var bytes = new byte[first.Length + second.Length];
        first.CopyTo(bytes, 0);
        second.CopyTo(bytes, first.Length);
        var scan = new EsmRecordScanResult
        {
            IsTes3 = true,
            Game = BethesdaGame.Morrowind,
            MainRecords =
            [
                new DetectedMainRecord("GMST", (uint)(first.Length - 16), 0, 0x101, 0, false) { HeaderSize = 16 },
                new DetectedMainRecord("GMST", (uint)(second.Length - 16), 0, 0x102, first.Length, false)
                {
                    HeaderSize = 16
                }
            ]
        };
        return (bytes, scan);
    }

    /// <summary>Prepends the TES3 header record (a 300-byte HEDR) that the real file analyzer reads.</summary>
    internal static byte[] Plugin()
    {
        var (records, _) = Create();
        var hedr = new byte[300];
        BinaryPrimitives.WriteSingleLittleEndian(hedr, 1.3f);
        BinaryPrimitives.WriteInt32LittleEndian(hedr.AsSpan(296), 2);
        var header = Record("TES3", ("HEDR", hedr));
        var bytes = new byte[header.Length + records.Length];
        header.CopyTo(bytes, 0);
        records.CopyTo(bytes, header.Length);
        return bytes;
    }

    /// <summary>
    ///     Writes <see cref="Plugin" /> to a new file in <paramref name="directory" /> and returns its path.
    /// </summary>
    internal static async Task<string> WritePluginAsync(
        string directory, string fileName, CancellationToken cancellationToken)
    {
        var path = Path.Combine(directory, fileName);
        await File.WriteAllBytesAsync(path, Plugin(), cancellationToken);
        return path;
    }

    /// <summary>Opens the file exclusively, which succeeds only once every mapping and reader released it.</summary>
    internal static void AssertReleased(string path, long expectedLength)
    {
        using var exclusive = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.Equal(expectedLength, exclusive.Length);
    }

    /// <summary>Writes the exact source floating-point value without a semantic writer.</summary>
    private static byte[] FloatSetting(string name, float value)
    {
        var data = new byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(data, value);
        return Record("GMST", ("NAME", Encoding.ASCII.GetBytes(name + "\0")), ("FLTV", data));
    }

    /// <summary>Writes the sixteen-byte TES3 header and eight-byte subrecord headers.</summary>
    private static byte[] Record(string signature, params (string Signature, byte[] Bytes)[] subrecords)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, true);
        writer.Write(Encoding.ASCII.GetBytes(signature));
        writer.Write(subrecords.Sum(static item => 8 + item.Bytes.Length));
        writer.Write(0u);
        writer.Write(0u);
        foreach (var (subrecord, bytes) in subrecords)
        {
            writer.Write(Encoding.ASCII.GetBytes(subrecord));
            writer.Write(bytes.Length);
            writer.Write(bytes);
        }

        writer.Flush();
        return stream.ToArray();
    }
}
