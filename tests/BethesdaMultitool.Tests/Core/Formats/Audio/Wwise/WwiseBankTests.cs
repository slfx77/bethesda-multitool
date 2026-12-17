using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Archives;
using BethesdaMultitool.Core.Formats.Audio.Wwise;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio.Wwise;

/// <summary>
///     Wwise sound banks (<c>.bnk</c>): the chunks, the media index and the archive backend Explore &gt; Assets opens
///     them through. Every bank is built here chunk by chunk (<see cref="WwiseBankBytes" />), with the offsets worked
///     out by hand.
/// </summary>
public sealed class WwiseBankTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-wwise-bank-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>
    ///     A bank's media come in index order, at the offsets the index gives inside the media chunk: the first after
    ///     the 32-byte header chunk, the 32-byte index chunk and the media chunk's own 8 bytes (at 72), the second 32
    ///     bytes after it, past the padding. The events chunk after them is not read.
    /// </summary>
    [Fact]
    public void ABankListsItsMediaInIndexOrder()
    {
        var bank = WwiseBank.Parse(WwiseBankBytes.TwoMedia, "test.bnk");

        Assert.Equal(140u, bank.Version);
        Assert.Collection(bank.Media,
            first => Assert.Equal((0, 30u, 72L, "30.wem"), (first.Index, first.Id, first.FileOffset, first.FileName)),
            second => Assert.Equal((1, 7u, 104L, "7.wem"), (second.Index, second.Id, second.FileOffset,
                second.FileName)));
        Assert.Equal(WwiseBankBytes.Sound, bank.Media[0].Bytes.ToArray());
        Assert.Equal(WwiseBankBytes.PluginData, bank.Media[1].Bytes.ToArray());
    }

    /// <summary>A bank of events alone embeds nothing.</summary>
    [Fact]
    public void ABankOfEventsListsNoMedia()
    {
        var bank = WwiseBank.Parse(WwiseBankBytes.EventsOnly, "events.bnk");

        Assert.Equal(140u, bank.Version);
        Assert.Empty(bank.Media);
    }

    /// <summary>
    ///     The first bytes say whether a bank embeds media: the chunk after the header is the index. A bank of events,
    ///     another file and a head that stops before the second tag do not.
    /// </summary>
    [Fact]
    public void TheHeadShowsWhetherABankEmbedsMedia()
    {
        Assert.True(WwiseBank.HasMedia(WwiseBankBytes.TwoMedia.AsSpan(0, 80)));
        Assert.True(WwiseBank.HasMedia(WwiseBankBytes.TwoMedia.AsSpan(0, 36)));
        Assert.False(WwiseBank.HasMedia(WwiseBankBytes.TwoMedia.AsSpan(0, 35)));
        Assert.False(WwiseBank.HasMedia(WwiseBankBytes.EventsOnly));
        Assert.False(WwiseBank.HasMedia(WwiseBankBytes.Sound));
        Assert.True(WwiseBank.IsBank(WwiseBankBytes.EventsOnly));
        Assert.False(WwiseBank.IsBank(WwiseBankBytes.Sound));
    }

    /// <summary>Each kind of damage is refused, and the message names the file.</summary>
    /// <param name="damage">Which damage.</param>
    /// <param name="words">Words the message holds.</param>
    [Theory]
    [InlineData("not a bank", "is not a Wwise sound bank")]
    [InlineData("chunk past the end", "runs past the end of the file")]
    [InlineData("header cut short", "ends inside a chunk header")]
    [InlineData("index not whole", "is not a whole number of entries")]
    [InlineData("medium past its chunk", "runs past the end of the media chunk")]
    [InlineData("index without media", "holds no media chunk")]
    [InlineData("two indexes", "has two media indexes")]
    public void DamagedBanksAreRefused(string damage, string words)
    {
        var bytes = damage switch
        {
            "not a bank" => WwiseBankBytes.Sound,
            "chunk past the end" => WwiseBankBytes.TwoMedia[..^1],
            "header cut short" => [.. WwiseBankBytes.EventsOnly, (byte)'H', (byte)'I'],
            "index not whole" => WwiseBankBytes.Bank(WwiseBankBytes.Header(),
                WwiseBankBytes.Chunk("DIDX", new byte[13]), WwiseBankBytes.Chunk("DATA", new byte[16])),
            "medium past its chunk" => WwiseBankBytes.Bank(WwiseBankBytes.Header(),
                WwiseBankBytes.Chunk("DIDX", WwiseBankBytes.Entry(1, 8, 9)),
                WwiseBankBytes.Chunk("DATA", new byte[16])),
            "index without media" => WwiseBankBytes.Bank(WwiseBankBytes.Header(),
                WwiseBankBytes.Chunk("DIDX", WwiseBankBytes.Entry(1, 0, 4))),
            _ => WwiseBankBytes.Bank(WwiseBankBytes.Header(), WwiseBankBytes.Chunk("DIDX", []),
                WwiseBankBytes.Chunk("DIDX", []))
        };

        var error = Assert.Throws<InvalidDataException>(() => WwiseBank.Parse(bytes, "broken.bnk"));
        Assert.Contains("broken.bnk", error.Message, StringComparison.Ordinal);
        Assert.Contains(words, error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The archive probe opens a bank by its header chunk, before any probe that has no magic, and lists each
    ///     medium as <c>&lt;id&gt;.wem</c> at its place in the file; each is handed over as stored. A bank of events
    ///     opens with nothing in it.
    /// </summary>
    [Fact]
    public void TheArchiveProbeOpensABank()
    {
        var path = Path.Combine(_folder, "2858723854.bnk");
        File.WriteAllBytes(path, WwiseBankBytes.TwoMedia);
        using var probed = ArchiveProbe.Open(path);
        var backend = Assert.IsType<WwiseBankBackend>(probed);

        Assert.Equal(("BNK (Wwise sound bank)", "PC", 2, (long?)WwiseBankBytes.TwoMedia.Length),
            (backend.FormatName, backend.PlatformLabel, backend.TotalFiles, backend.ContainerSizeBytes));
        var entries = backend.ListFiles();
        Assert.Equal(["30.wem", "7.wem"], entries.Select(static entry => entry.FullPath));
        Assert.Equal([(".wem", (long)WwiseBankBytes.Sound.Length, 72L), (".wem", 16L, 104L)],
            entries.Select(static entry => (entry.Extension, entry.Size, entry.Offset)));
        Assert.Equal(WwiseBankBytes.Sound, backend.Extract(entries[0]));
        Assert.Equal(WwiseBankBytes.PluginData, backend.Extract(entries[1]));

        var events = Path.Combine(_folder, "events.bnk");
        File.WriteAllBytes(events, WwiseBankBytes.EventsOnly);
        using var probedEvents = ArchiveProbe.Open(events);
        var empty = Assert.IsType<WwiseBankBackend>(probedEvents);
        Assert.Empty(empty.ListFiles());
    }
}

/// <summary>Hand-built banks: chunks of a tag and a little-endian length, laid out as Starfield's banks are.</summary>
internal static class WwiseBankBytes
{
    /// <summary>
    ///     A stand-in for a Wwise sound: 20 bytes that open like a RIFF file, which a bank's reader hands over as they
    ///     are.
    /// </summary>
    public static readonly byte[] Sound = [.. "RIFF"u8, 12, 0, 0, 0, .. "WAVEfmt "u8, 1, 2, 3, 4];

    /// <summary>Plugin data: 16 bytes that are no RIFF file.</summary>
    public static readonly byte[] PluginData = [0, 4, 2, 0, 0, 8, 0, 0, 0x80, 0xBB, 0, 0, 2, 0x31, 0, 0];

    /// <summary>
    ///     Header (32 bytes), index of two (8 + 24), media (8 + 20 + 12 padding + 16), then events (8 + 4). The sound
    ///     starts at 32 + 32 + 8 = 72, the plugin data at 72 + 32 = 104.
    /// </summary>
    public static readonly byte[] TwoMedia = Bank(Header(),
        Chunk("DIDX", [.. Entry(30, 0, Sound.Length), .. Entry(7, 32, PluginData.Length)]),
        Chunk("DATA", [.. Sound, .. new byte[12], .. PluginData]), Chunk("HIRC", [0, 0, 0, 0]));

    /// <summary>A header and an events chunk.</summary>
    public static readonly byte[] EventsOnly = Bank(Header(), Chunk("HIRC", [1, 0, 0, 0]));

    /// <summary>The header chunk: version 140, then 20 more bytes, as Starfield's 24-byte headers.</summary>
    public static byte[] Header()
    {
        var payload = new byte[24];
        BinaryPrimitives.WriteUInt32LittleEndian(payload, 140);
        return Chunk("BKHD", payload);
    }

    /// <summary>A chunk: its tag, its length, its bytes.</summary>
    public static byte[] Chunk(string tag, byte[] payload)
    {
        var chunk = new byte[8 + payload.Length];
        Encoding.ASCII.GetBytes(tag, chunk);
        BinaryPrimitives.WriteUInt32LittleEndian(chunk.AsSpan(4), (uint)payload.Length);
        payload.CopyTo(chunk, 8);
        return chunk;
    }

    /// <summary>An index entry: id, offset into the media chunk's payload, length.</summary>
    public static byte[] Entry(uint id, int offset, int length)
    {
        var entry = new byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(entry, id);
        BinaryPrimitives.WriteInt32LittleEndian(entry.AsSpan(4), offset);
        BinaryPrimitives.WriteInt32LittleEndian(entry.AsSpan(8), length);
        return entry;
    }

    /// <summary>The chunks one after another.</summary>
    public static byte[] Bank(params byte[][] chunks)
    {
        return [.. chunks.SelectMany(static chunk => chunk)];
    }
}
